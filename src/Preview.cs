using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Xml;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

class Preview {
 public string Text;
 public bool CopyText,Missing;
 public BitmapSource Image;
 public int RequestedWidth;
 public static bool IsText(string file){
  return (".txt .md .markdown .log .csv .srt .vtt .json .xml .yaml .yml .html .htm .css .ini .js .py .cs .java .cpp .c .go .rs .tex .rtf .sql .tsv").Split(' ').Contains(Path.GetExtension(file).ToLowerInvariant());
 }
 public static string Decode(byte[] bytes){
  string s;
  if(bytes.Length>=2&&((bytes[0]==255&&bytes[1]==254)||(bytes[0]==254&&bytes[1]==255))){
   using(var r=new StreamReader(new MemoryStream(bytes),Encoding.Unicode,true))s=r.ReadToEnd();
  }else{
   try{s=new UTF8Encoding(false,true).GetString(bytes);}
   catch(DecoderFallbackException){s=Encoding.GetEncoding(54936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetString(bytes);}
  }
  if(s.IndexOf('\0')>=0)return null;
  return s.TrimStart('\uFEFF');
 }
 static BitmapSource ImageOf(Stream stream,int width){
  var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=stream;b.DecodePixelWidth=width;
  b.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;b.EndInit();b.Freeze();return b;
 }
 static async Task Finish(Windows.Foundation.IAsyncInfo op){for(int i=0;i<180&&op.Status==Windows.Foundation.AsyncStatus.Started;i++)await Task.Delay(35);if(op.Status!=Windows.Foundation.AsyncStatus.Completed){op.Cancel();throw new IOException();}}
 static async Task<BitmapSource> FirstPage(string path,int width){
  {
   var open=Windows.Storage.StorageFile.GetFileFromPathAsync(path);await Finish(open);var file=open.GetResults();var load=PdfDocument.LoadFromFileAsync(file);await Finish(load);var document=load.GetResults();
   if(document.PageCount==0)return null;
   using(var page=document.GetPage(0))
   using(var target=new InMemoryRandomAccessStream()){
    var size=page.Size;
    if(size.Width<=0||size.Height<=0||size.Height/size.Width>12)return null;
    var draw=page.RenderToStreamAsync(target,new PdfPageRenderOptions{DestinationWidth=(uint)width});await Finish(draw);draw.GetResults();
    target.Seek(0);using(var r=new DataReader(target)){uint sz=(uint)target.Size;var read=r.LoadAsync(sz);await Finish(read);read.GetResults();var bytes=new byte[sz];r.ReadBytes(bytes);using(var result=new MemoryStream(bytes))return ImageOf(result,width); }
   }
  }
 }
 static string Office(Stream s,string ext){
  using(var zip=new ZipArchive(s,ZipArchiveMode.Read)){
   string key=ext==".docx"?"word/document.xml":ext==".pptx"?"ppt/slides/slide1.xml":"xl/sharedStrings.xml";
   var entry=zip.GetEntry(key);
   if(entry==null||entry.Length>4000000)return null;
   var builder=new StringBuilder();
   using(var z=entry.Open())using(var xml=XmlReader.Create(z,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4000000})){
    while(xml.Read()&&builder.Length<900){
     if(xml.NodeType==XmlNodeType.Element&&xml.LocalName=="t")builder.Append(xml.ReadElementContentAsString()).Append(" ");
    }
   }
   return builder.ToString().Trim();
  }
 }
 static string ZipSummary(Stream source){
  // Only list names from a small archive. Never extract or open its members.
  if(source.Length>8*1024*1024)return null;
  using(var zip=new ZipArchive(source,ZipArchiveMode.Read)){
   var names=zip.Entries.Where(e=>e.Name.Length>0).Take(7)
    .Select(e=>e.Name.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ')).ToArray();
   return string.Join("\n",names.Take(6))+(names.Length>6?"\n…":"");
  }
 }
 public static async Task<Preview> Read(string file,int width=440,bool card=false){
  var result=new Preview{RequestedWidth=width};
  try{
   if(string.IsNullOrEmpty(file)||!File.Exists(file)){result.Missing=true;return result;}
   if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return result;
   using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    var ext=Path.GetExtension(file).ToLowerInvariant();
    if(IsText(file)||card&&(".ts .tsx .jsx .vue .csproj .mjs .h .hpp .cc .kt .swift .ps1 .toml .rs .sh .bat .cmd .php .rb .lua .scala .dart .conf .properties .lrc").Split(' ').Contains(ext)){
     var part=new byte[Math.Min(2097152,fs.Length)];
     int n=0;while(n<part.Length){int k=fs.Read(part,n,part.Length-n);if(k<=0)break;n+=k;}
     if(n==part.Length){
      result.Text=Decode(part);
      result.CopyText=fs.Length==part.Length&&result.Text!=null&&result.Text.Length>0&&new[]{".txt",".md",".markdown",".log",".srt",".vtt"}.Contains(ext);
     }
    }else if(fs.Length<=67108864){
     if(new[]{".png",".jpg",".jpeg",".jfif",".bmp",".webp",".tiff",".gif",".heic"}.Contains(ext))result.Image=ImageOf(fs,width);
#if !NO_DESKTOP_PDF
     else if(ext==".pdf")result.Image=await FirstPage(file,width);
#endif
     else if(card&&ext==".zip")result.Text=ZipSummary(fs);
     else if(new[]{".docx",".pptx",".xlsx"}.Contains(ext))result.Text=Office(fs,ext);
    }
   }
  }catch(Exception){}
  return result;
 }
}
