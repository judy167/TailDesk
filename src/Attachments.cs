using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Diagnostics;
using System.Text;
using Path=System.IO.Path;

partial class Desk {
 void UpdateFolderTip(){
  B("Folder").ToolTip=string.IsNullOrEmpty(mem.Directory)?"设置收件目录":"打开 "+inbox+"\n右键更换收件目录";
 }
 bool choosingInbox;
 static async Task<T> FolderOperation<T>(Func<T> operation,int timeout=3500){
  // Windows I/O may finish after timeout. Discard its result on the UI thread.
  var work=Task.Run(operation);
  if(await Task.WhenAny(work,Task.Delay(timeout))!=work){
   ObserveFailure(work);
   throw new TimeoutException();
  }
  return await work;
 }
 static void ObserveFailure(Task work){
  work.ContinueWith(t=>t.Exception.Handle(e=>true),TaskContinuationOptions.OnlyOnFaulted);
 }
 static string CheckInbox(string path){
  var dir=Path.GetFullPath(path);
  if((File.GetAttributes(dir)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)throw new IOException();
  return dir;
 }
 async void ChooseInbox(){
  if(dialog)return;
  if(choosingInbox){Note("收件目录选择窗口已打开，可按 Alt + Tab 切换");return;}
  choosingInbox=true;win.Topmost=false;
  try{
   // Start at the profile, never at the possibly unavailable old inbox.
   // An independent window leaves the panel usable even if Explorer stalls.
   var paths=await RunPicker(()=>new AttachmentDialog().Show(IntPtr.Zero,null,
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile,Environment.SpecialFolderOption.DoNotVerify),true));
   if(exit||paths==null||paths.Length!=1)return;
   string dir=await FolderOperation(()=>CheckInbox(paths[0]));
   if(exit)return;
   var old=mem.Directory;mem.Directory=dir;
   if(!Save()){mem.Directory=old;return;}
   inbox=dir;UpdateFolderTip();Note("已设置收件目录 · "+dir);
   if(win.IsVisible&&!history){DrawCards();CheckSources();}
  }catch(TimeoutException){Note("目录响应超时，请重新选择收件目录");}
  catch{Note("无法使用此目录，请选择普通文件夹");}
  finally{choosingInbox=false;if(!exit&&!dialog&&win.IsVisible)win.Topmost=true;}
 }
 static Item Attachment(string path){
  if(string.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path))throw new IOException("需要绝对路径");
  path=Path.GetFullPath(path);
  var a=File.GetAttributes(path);
  if((a&FileAttributes.ReparsePoint)!=0)throw new IOException("不支持链接，请选择原文件");
  if((a&FileAttributes.Directory)!=0){
   var di=new DirectoryInfo(path);
   if(di.Parent==null)throw new IOException("请选择具体文件夹");
   return new Item{File=di.FullName.TrimEnd('\\'),Name=di.Name+".zip",Folder=true};
  }
  var f=new FileInfo(path);return new Item{File=f.FullName,Name=f.Name,Size=f.Length};
 }
 static string Scratch(){
  string baseDir=Path.GetDirectoryName(store);
  if(testing)baseDir=root;
  return Path.Combine(baseDir,"zip-work");
 }
 void Pack(Item it,string dest){
  string top=Path.GetFullPath(it.File).TrimEnd('\\');
  string prefix=top+"\\";
  if(Path.GetFullPath(dest).StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException("请单独选择子文件夹，压缩目录包含工作区");
  byte[] buffer=new byte[131072];
  using(var raw=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072))
  using(var archive=new ZipArchive(raw,ZipArchiveMode.Create,false,Encoding.UTF8)){
   var dirs=new Stack<string>();dirs.Push(top);
   while(dirs.Count>0){
    if(cancel||exit)throw new OperationCanceledException();
    var dir=dirs.Pop();
    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("目录中有链接，请移除后重试");
    string dirName=Path.GetFileName(top)+"/"+(dir==top?"":dir.Substring(prefix.Length).Replace('\\','/')+"/");
    archive.CreateEntry(dirName);
    foreach(string file in Directory.EnumerateFileSystemEntries(dir)){
     if(cancel||exit)throw new OperationCanceledException();
     var attrs=File.GetAttributes(file);
     if((attrs&FileAttributes.ReparsePoint)!=0)throw new IOException("遇到链接，已停止打包："+Path.GetFileName(file));
     if((attrs&FileAttributes.Directory)!=0){dirs.Push(file);continue;}
     var entry=archive.CreateEntry(dirName+Path.GetFileName(file),CompressionLevel.Fastest);
     var stamp=File.GetLastWriteTime(file);if(stamp.Year>=1980&&stamp.Year<2107)entry.LastWriteTime=stamp;
     using(var source=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,buffer.Length,FileOptions.SequentialScan))
     using(var target=entry.Open()){
      int read;while((read=source.Read(buffer,0,buffer.Length))>0){if(cancel||exit)throw new OperationCanceledException();target.Write(buffer,0,read);}
     }
    }
   }
  }
  it.Size=new FileInfo(dest).Length;
 }
 string Transfer(Item it,Peer peer){
  if(it.Bytes!=null)return SendText(it,peer);
  if(!it.Folder)return Copy(it,peer);
  string work=Path.Combine(Scratch(),Guid.NewGuid().ToString("N"));
  string zip=Path.Combine(work,it.Name);
  try{
   Directory.CreateDirectory(work);
   Pack(it,zip);
   if(cancel||exit)return "已取消";
   return Copy(new Item{Name=it.Name,File=zip,Size=it.Size},peer);
  }catch(OperationCanceledException){return "已取消";}
  catch(Exception ex){return "打包失败 · "+ex.GetBaseException().Message;}
  finally{
   try{if(File.Exists(zip))File.Delete(zip);Directory.Delete(work,false);}catch{}
  }
 }
 void AttachDrag(Border card,Entry item,Preview preview){
  Point begin=new Point();bool armed=false;
  card.PreviewMouseLeftButtonDown+=(s,e)=>{
   armed=false;var obj=e.OriginalSource as DependencyObject;
   while(obj!=null&&obj!=card){
    if(obj is Button||obj is System.Windows.Controls.Primitives.ScrollBar||obj is RichTextBox||obj is System.Windows.Documents.FlowDocument)return;
    var content=obj as FrameworkContentElement;
    if(content!=null){obj=content.Parent;continue;}
    if(!(obj is Visual))break;obj=VisualTreeHelper.GetParent(obj);
   }
   armed=true;begin=e.GetPosition(card);
  };
  card.PreviewMouseLeftButtonUp+=(s,e)=>armed=false;
  card.PreviewMouseMove+=(s,e)=>{
   if(!armed||busy||e.LeftButton!=MouseButtonState.Pressed)return;
   var now=e.GetPosition(card);
   if(Math.Abs(now.X-begin.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(now.Y-begin.Y)<SystemParameters.MinimumVerticalDragDistance)return;
   armed=false;
   try{DragDrop.DoDragDrop(card,DragPayload(item,preview),DragDropEffects.Copy);}
   catch{Note("无法拖动，文件可能已移动");}
   finally{Drag(false);}
  };
 }
 static bool IsDocument(string path){
  const string allowed=".txt .md .log .json .xml .csv .yaml .yml .html .htm .pdf .doc .docx .ppt .pptx .xls .xlsx .ods .odt .odp .wps .et .dps .rtf .epub .png .jpg .jpeg .avif .heic .bmp .tif .tiff .gif .webp .svg .mov .mp4 .avi .mkv .mpg .mp3 .m4a .wav .flac .ogg .zip .7z .gz .rar .tar .bz2 .xz .psd .ai .srt .webm .tsv .dat .dwg .dxf .stl .obj .step .stp .blend .m4v .mkv .wmv .webp .heif .dng .raw .epub .mobi .azw3 .xps .ofd .pages .numbers .key .wps .avif .ps .eps .wpd .fig .mdx .rtf .pptm .pptx .ppsx .xltx .xlsb .docm .xlsx .xlsm .xps .ts .avi .m4b .mpeg .3gp .opus .amr .aiff .midi .mid .wma .aac .cab .zst .bz2 .tgz .ini .yml .toml .tex .vtt .markdown .lrc .ass";
  return allowed.Split(' ').Contains(Path.GetExtension(path).ToLowerInvariant());
 }
 async void OpenEntry(Entry e){
  try{
   if(!await FolderOperation(()=>CanRead(e))||!InInbox(e)){Note("找不到这份收件");return;}
  }catch{Note("文件暂时无法访问，请检查收件目录");return;}
  if(exit)return;
  if(!IsDocument(e.File)){Explore(e.File);Note("此类型仅定位文件，避免直接运行程序或脚本");return;}
  try{Process.Start(new ProcessStartInfo(e.File){Verb="open",UseShellExecute=true,ErrorDialog=false});}
  catch{Note("没有可用的默认应用，已定位文件");Explore(e.File);}
 }
}
