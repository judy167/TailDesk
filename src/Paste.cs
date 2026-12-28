using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Com=System.Runtime.InteropServices.ComTypes;

partial class Desk {
 readonly HashSet<Item> temporary=new HashSet<Item>(),copiedTemps=new HashSet<Item>();
 static bool HasVirtual(IDataObject data){
  return data.GetDataPresent("FileGroupDescriptorW",false)||data.GetDataPresent("FileGroupDescriptor",false);
 }
 bool Accepts(IDataObject data){
  try{return !busy&&data!=null&&(data.GetDataPresent(DataFormats.FileDrop)||data.GetDataPresent(DataFormats.UnicodeText)
   ||data.GetDataPresent(DataFormats.Bitmap)||data.GetDataPresent("PNG",false)||data.GetDataPresent("image/png",false)
   ||HasVirtual(data)||data.GetDataPresent("FileNameW",false));}catch{return false;}
 }
 void PasteClipboard(bool textOnly){
  if(busy)return;
  try{
   var data=Clipboard.GetDataObject();
   if(textOnly&&data!=null){PasteText(data);return;}
   if(!Accepts(data)){Note("剪贴板中没有可用的文件、图片或文字");return;}
   Insert(data);
  }catch{Note("无法粘贴，请重新复制后重试");}
 }
 void PasteText(IDataObject data){
  string text=data.GetData(DataFormats.UnicodeText) as string;
  if(string.IsNullOrEmpty(text))return;
  ClearMarks();
  int pos=draft.SelectionStart;
  draft.SelectedText=text;
  draft.CaretIndex=Math.Min(draft.Text.Length,pos+text.Length);
  if(!testing)draft.Focus();
 }
 void Insert(IDataObject data){
  if(!Accepts(data))return;
  if(history)Tab(false);
  // A single copied file may also advertise text, a bitmap and a shell descriptor.
  if(data.GetDataPresent(DataFormats.FileDrop)){
   var files=data.GetData(DataFormats.FileDrop) as string[];
   if(files!=null&&files.Length!=0){Add(files);return;}
  }
  if(data.GetDataPresent("FileNameW",false)){
   var paths=data.GetData("FileNameW",false) as string[];
   if(paths!=null&&paths.Length>0){Add(paths);return;}
  }
  if(HasVirtual(data)){
   try{if(ImportVirtual(data))return;}catch{Note("无法读取虚拟附件，请先保存到本机再粘贴");return;}
  }
  bool hasText=data.GetDataPresent(DataFormats.UnicodeText);
  // Spreadsheet selections can include a bitmap preview of the copied cells.
  if(hasText&&(data.GetDataPresent("Biff8",false)||data.GetDataPresent("Biff12",false)||data.GetDataPresent(DataFormats.CommaSeparatedValue,false))){
   PasteText(data);return;
  }
  BitmapSource picture=null;
  foreach(var format in new[]{"PNG","image/png"}){
   if(!data.GetDataPresent(format,false))continue;
   try{
    object value=data.GetData(format,false);
    var stream=value as Stream;
    if(value is byte[])stream=new MemoryStream((byte[])value,false);
    if(stream==null)continue;
    if(stream.CanSeek)stream.Position=0;
    var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
    picture=decoder.Frames[0];break;
   }catch{}
  }
  if(picture==null&&data.GetDataPresent(DataFormats.Bitmap)){
   var value=data.GetData(DataFormats.Bitmap);
   picture=value as BitmapSource;
   var bitmap=value as System.Drawing.Bitmap;
   if(picture==null&&bitmap!=null){
    using(var stream=new MemoryStream()){
     bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Png);stream.Position=0;
     picture=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
    }
   }
  }
  if(picture!=null){
   var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(picture));
   var captured=DateTime.Now;
   string name="截图-"+captured.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,4)+".png";
   var it=Stage(name,s=>encoder.Save(s));it.Captured=captured;
   try{
    var thumb=new BitmapImage();thumb.BeginInit();thumb.CacheOption=BitmapCacheOption.OnLoad;
    thumb.DecodePixelWidth=72;thumb.UriSource=new Uri(it.File);thumb.EndInit();thumb.Freeze();
    it.Thumbnail=thumb;
   }catch{}
   Enqueue(it);Added(0);return;
  }
  if(hasText)PasteText(data);else Note("此应用未提供可读取的文件内容");
 }
 // Stage only content that has no original filesystem path. Never delete source files.
 Item Stage(string name,Action<Stream> write){
  if(!Plain(name)||Path.GetFileName(name)!=name)throw new IOException("文件名无效");
  var dir=Path.Combine(Scratch(),"paste-"+Guid.NewGuid().ToString("N"));
  var path=Path.Combine(dir,name);
  Directory.CreateDirectory(dir);
  try{
   using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))write(file);
   var it=Attachment(path);it.TempDir=dir;return it;
  }catch{try{File.Delete(path);Directory.Delete(dir,false);}catch{}throw;}
 }
 void ReleaseTemp(Item it,bool closing){
  if(it.TempDir==null||!temporary.Contains(it)||(!closing&&copiedTemps.Contains(it)))return;
  try{
   if((File.GetAttributes(it.TempDir)&FileAttributes.ReparsePoint)!=0)return;
   File.Delete(it.File);Directory.Delete(it.TempDir,false);temporary.Remove(it);
  }catch{}
 }
 void SweepTemps(){
  foreach(var it in temporary.ToArray())if(!items.Contains(it))ReleaseTemp(it,false);
 }
 // Shell virtual files have a descriptor table and one indexed FileContents per entry.
 [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref Com.STGMEDIUM medium);
 [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
 [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
 [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr handle);
 static void ReadMedium(Com.IDataObject source,string format,int index,Stream target,long expected){
  var request=new Com.FORMATETC{cfFormat=unchecked((short)DataFormats.GetDataFormat(format).Id),
   dwAspect=Com.DVASPECT.DVASPECT_CONTENT,lindex=index,
   tymed=index<0?Com.TYMED.TYMED_HGLOBAL:Com.TYMED.TYMED_ISTREAM|Com.TYMED.TYMED_HGLOBAL};
  Com.STGMEDIUM medium;
  source.GetData(ref request,out medium);
  try{
   byte[] buffer=new byte[65536];
   if(medium.tymed==Com.TYMED.TYMED_HGLOBAL){
    long size=(long)GlobalSize(medium.unionmember).ToUInt64();
    if(index<0&&size>16*1024*1024)throw new IOException();
    if(expected>=0){if(size<expected)throw new EndOfStreamException();size=expected;}
    if(size==0)return;
    IntPtr start=GlobalLock(medium.unionmember);
    if(start==IntPtr.Zero)throw new IOException();
    try{
     for(long offset=0;offset<size;){
      int n=(int)Math.Min(buffer.Length,size-offset);
      Marshal.Copy(new IntPtr(start.ToInt64()+offset),buffer,0,n);target.Write(buffer,0,n);offset+=n;
     }
    }finally{GlobalUnlock(medium.unionmember);}
   }else if(medium.tymed==Com.TYMED.TYMED_ISTREAM&&index>=0){
    var stream=(Com.IStream)Marshal.GetObjectForIUnknown(medium.unionmember);
    IntPtr count=Marshal.AllocCoTaskMem(4);
    try{
     while(true){
      Marshal.WriteInt32(count,0);stream.Read(buffer,buffer.Length,count);
      int n=Marshal.ReadInt32(count);if(n==0)break;
      if(n<0||n>buffer.Length||(expected>=0&&target.Position+n>expected))throw new IOException();
      target.Write(buffer,0,n);
     }
    }finally{Marshal.FreeCoTaskMem(count);if(Marshal.IsComObject(stream))Marshal.ReleaseComObject(stream);}
   }else throw new IOException();
   if(expected>=0&&target.Position!=expected)throw new EndOfStreamException();
  }finally{ReleaseStgMedium(ref medium);}
 }
 bool ImportVirtual(IDataObject data){
  var source=data as Com.IDataObject;if(source==null)return false;
  bool wide=data.GetDataPresent("FileGroupDescriptorW",false);
  using(var table=new MemoryStream()){
   ReadMedium(source,wide?"FileGroupDescriptorW":"FileGroupDescriptor",-1,table,-1);
   return ImportDescriptors(table.ToArray(),wide,(i,output,size)=>ReadMedium(source,"FileContents",i,output,size));
  }
 }
 bool ImportDescriptors(byte[] table,bool wide,Action<int,Stream,long> read){
  int stride=wide?592:332;
  if(table.Length<4)throw new IOException();
  uint count=BitConverter.ToUInt32(table,0);
  if(count==0||count>(table.Length-4)/stride)throw new IOException();
  int skipped=0;
  for(int i=0;i<count;i++){
   int offset=4+i*stride;
   int flags=BitConverter.ToInt32(table,offset);
   string name=(wide?Encoding.Unicode:Encoding.Default).GetString(table,offset+72,stride-72).Split('\0')[0];
   if((flags&4)!=0&&(BitConverter.ToInt32(table,offset+36)&16)!=0){skipped++;continue;}
   long size=(flags&64)==0?-1:((long)BitConverter.ToUInt32(table,offset+64)<<32)|BitConverter.ToUInt32(table,offset+68);
   try{
    int index=i;var it=Stage(name,stream=>read(index,stream,size));Enqueue(it);
   }catch{skipped++;}
  }
  Added(0);
  if(skipped>0)Note("跳过 "+skipped+" 个无法读取的虚拟附件，请先另存到本机");
  return true;
 }
}
