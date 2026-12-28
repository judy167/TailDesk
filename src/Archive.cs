using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

partial class Desk {
 static string inbox;
 static readonly string[] kinds={
  "图片 jpg jpeg jpe jfif png gif bmp webp heic heif avif tiff tif ico svg dng cr2 cr3 nef arw raw raf psd ai eps exr",
  "视频 mp4 m4v mkv mov avi webm wmv flv ts m2ts mpg mpeg 3gp rmvb mts",
  "音频 mp3 m4a m4b wav ogg flac wma aac opus amr aiff ape caf mid midi",
  "PDF pdf",
  "文档 doc docx docm wps dot dotx rtf odt pages epub mobi azw3 djvu ofd xps",
  "表格 xls xlsx xlsm xlsb csv tsv et ods numbers",
  "演示文稿 ppt pptx pps ppsx pptm dps key odp",
  "文本 txt md markdown log srt lrc ass vtt tex",
  "压缩包 7z zip rar gz tgz bz2 xz tar cab zst zipx iso jar",
  "安装包 exe msi apk apks ipa msix appx appxbundle msixbundle dmg pkg deb rpm",
  "代码 c cc cpp h hpp cs java kt js jsx mjs tsx vue css html htm go py ipynb rs rb php ps1 bat cmd sh sql json xml yaml yml toml swift r lua m matlab",
  "其他"
 };
 static string Kind(string name){
  string ext=Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
  foreach(var k in kinds){var parts=k.Split(' ');if(parts.Skip(1).Contains(ext))return parts[0];}
  return "其他";
 }
 FileSystemWatcher downloads;
 readonly Dictionary<string,string> renamedFrom=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,DateTime> arrivals=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
 void ObserveFolder(){
  try{
   downloads=new FileSystemWatcher(folder){NotifyFilter=NotifyFilters.FileName,IncludeSubdirectories=false};
   downloads.Created+=Track;downloads.Renamed+=Track;downloads.EnableRaisingEvents=true;
  }catch{}
 }
 void Track(object sender,FileSystemEventArgs e){
  if(string.IsNullOrEmpty(e.Name))return;
  lock(arrivals){
   var now=DateTime.UtcNow;
   foreach(var k in arrivals.Where(x=>(now-x.Value).TotalSeconds>90).Select(x=>x.Key).ToList()){
    arrivals.Remove(k);renamedFrom.Remove(k);
   }
   if(arrivals.Count>1024){arrivals.Clear();renamedFrom.Clear();}
   arrivals[e.Name]=now;
   var move=e as RenamedEventArgs;
   if(move!=null&&move.OldName!=null&&move.OldName.EndsWith(".partial",StringComparison.Ordinal))
    renamedFrom[e.Name]=move.OldName;
   else renamedFrom.Remove(e.Name);
  }
 }
 static bool Plain(string name){return !string.IsNullOrWhiteSpace(name)&&name==name.Trim()&&name!="."&&name!=".."&&!name.EndsWith(".")&&name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&!Regex.IsMatch(name,@"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)",RegexOptions.IgnoreCase);}
 static bool Related(string actual,string name){
  if(!Plain(actual))return false;
  if(actual.Equals(name,StringComparison.OrdinalIgnoreCase))return true;
  string pattern="^"+Regex.Escape(Path.GetFileNameWithoutExtension(name))+@" ?\([0-9]{1,6}\)"+Regex.Escape(Path.GetExtension(name))+"$";
  return Regex.IsMatch(actual,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
 }
 string Candidate(Part f,DateTime now){
  string direct=null;
  if(!string.IsNullOrWhiteSpace(f.FinalPath)){
   var fp=f.FinalPath;
   if(fp.StartsWith(@"\\?\"))fp=fp.Substring(4);
   if(fp.StartsWith(folder.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)&&
      string.Equals(Path.GetDirectoryName(fp),folder.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)&&Related(Path.GetFileName(fp),f.Name))direct=Path.GetFileName(fp);
  }
  var names=new List<string>();
  if(direct!=null)names.Add(direct);
  lock(arrivals){
   names.AddRange(arrivals.Where(x=>x.Value>=now.AddSeconds(-6)&&Related(x.Key,f.Name)).OrderByDescending(x=>x.Value).Select(x=>x.Key));
  }
  names.Add(f.Name);
  var expected=Math.Max(f.Received,f.DeclaredSize);
  foreach(var name in names.Distinct(StringComparer.OrdinalIgnoreCase)){
   var file=new FileInfo(Path.Combine(folder,name));
   if(!file.Exists||(file.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0||file.Length!=expected)continue;
   bool fresh;
   lock(arrivals){DateTime t;fresh=arrivals.TryGetValue(name,out t)&&t>=now.AddSeconds(-6);}
   if(!fresh&&file.LastWriteTimeUtc<now.AddSeconds(-6)&&file.CreationTimeUtc<now.AddSeconds(-6))continue;
   if(direct==null&&!fresh&&downloads!=null&&downloads.EnableRaisingEvents)continue;
   return file.FullName;
  }
  return null;
 }
 static string ArchiveFile(string source){
  string dir=inbox;
  if(string.Equals(Path.GetDirectoryName(source),dir.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return source;
  Directory.CreateDirectory(dir);
  if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
  string stem=Path.GetFileNameWithoutExtension(source),ext=Path.GetExtension(source);
  using(var file=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.None)){}
  for(int i=0;i<10000;i++){
   var dest=Path.Combine(dir,stem+(i==0?"":" ("+i+")")+ext);
   if(File.Exists(dest)||Directory.Exists(dest))continue;
   try{File.Move(source,dest);return dest;}
   catch(IOException){if(!File.Exists(dest)||!File.Exists(source))throw;}
  }
  throw new IOException("重名文件过多");
 }
 // Taildrop direct mode appends ".<stable node ID>.partial" to the original
 // basename. Never infer a sender from the selected device or from FinalPath.
 static string SenderId(Part part){
  if(!string.IsNullOrWhiteSpace(part.PeerID))return part.PeerID;
  if(string.IsNullOrEmpty(part.PartialPath)||!Plain(part.Name))return null;
  try{
   string leaf=Path.GetFileName(part.PartialPath),prefix=part.Name+".";
   const string end=".partial";
   if(!leaf.StartsWith(prefix,StringComparison.Ordinal)||!leaf.EndsWith(end,StringComparison.Ordinal)||leaf.Length<=prefix.Length+end.Length)return null;
   var id=leaf.Substring(prefix.Length,leaf.Length-prefix.Length-end.Length);
   return Regex.IsMatch(id,@"\A[A-Za-z0-9_-]{1,128}\z")?id:null;
  }catch(ArgumentException){return null;}
 }
 // Some completion events omit the partial path. Accept a local rename
 // only for the exact matched download and a known peer, for display only.
 string RenameHint(string original,string downloaded,DateTime started){
  if(string.IsNullOrEmpty(downloaded)||!Related(downloaded,original))return null;
  DateTime seenAt;string oldName;
  lock(arrivals){
   if(!arrivals.TryGetValue(downloaded,out seenAt)||seenAt<started.AddSeconds(-6)||
      !renamedFrom.TryGetValue(downloaded,out oldName))return null;
   renamedFrom.Remove(downloaded);
  }
  string id=SenderId(new Part{Name=original,PartialPath=oldName});
  return !string.IsNullOrEmpty(id)&&peers.Any(p=>p.ID==id)?id:null;
 }
 string DeviceName(string id){
  var peer=string.IsNullOrEmpty(id)?null:peers.FirstOrDefault(x=>x.ID==id);
  return peer==null?null:peer.Name;
 }
 void ResolveDevices(){
  bool changed=false;
  foreach(var item in mem.Items.Where(x=>string.IsNullOrEmpty(x.Device)&&!string.IsNullOrEmpty(x.DeviceId))){
   item.Device=DeviceName(item.DeviceId);
   if(!string.IsNullOrEmpty(item.Device))changed=true;
  }
  foreach(var item in mem.Items)changed|=RememberSender(item);
  if(!changed)return;
  Save();
  if(win.IsVisible){if(history)DrawLog();else DrawCards();}
 }
 int archiving;
 async void Receive(Part f){
  if(!Plain(f.Name))return;
  var start=DateTime.UtcNow;string path=null,downloaded=null;bool archived=false;
  archiving++;
  try{
   await Task.Run(()=>{
    Thread.Sleep(200);
    for(int i=0;i<(testing?8:60)&&!exit;i++){
     try{
      var src=Candidate(f,start);
      if(src!=null){path=src;downloaded=Path.GetFileName(src);path=ArchiveFile(src);archived=true;return;}
     }catch(IOException){}catch(UnauthorizedAccessException){}catch{break;}
     Thread.Sleep(testing?40:350);
    }
   });
   if(exit)return;
   string name=path==null?f.Name:Path.GetFileName(path);
   long bytes=Math.Max(f.Received,f.DeclaredSize);
   if(!archived&&!File.Exists(path)){
    if(mem.Items.Any(x=>x.In&&x.Ok&&x.Size==bytes&&x.When.ToUniversalTime()>=start.AddSeconds(-6)&&Related(x.Name,f.Name)&&File.Exists(x.File)))return;
    path=null;
   }
   string message=archived?"已保存到收件目录":path!=null?"未归档，文件仍在下载目录":"未能定位，请检查下载目录";
   var sender=SenderId(f);
   var receipt=new Entry{Name=name,File=path,Size=bytes,When=DateTime.Now,In=true,Ok=archived,Message=message,
    DeviceId=sender,Device=DeviceName(sender)};
   MatchFileColor(FileKey(f.Name,bytes),sender??RenameHint(f.Name,downloaded,start),receipt);
   Record(receipt);
  }finally{archiving--;}
 }
}
