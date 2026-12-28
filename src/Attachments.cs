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
using Forms=System.Windows.Forms;

partial class Desk {
 void UpdateFolderTip(){
  B("Folder").ToolTip=string.IsNullOrEmpty(mem.Directory)?"设置收件目录":"打开 "+inbox+"\n右键更换收件目录";
 }
 void ChooseInbox(){
  using(var picker=new Forms.FolderBrowserDialog{ShowNewFolderButton=true,Description="设置收件目录，所有新文件直接保存到此处",SelectedPath=Directory.Exists(inbox)?inbox:folder}){
   dialog=true;
   try{
    if(picker.ShowDialog(new Owner(hwnd))!=Forms.DialogResult.OK)return;
    string dir=Path.GetFullPath(picker.SelectedPath);
    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
    var old=mem.Directory;mem.Directory=dir;
    if(!Save()){mem.Directory=old;return;}
    inbox=dir;UpdateFolderTip();Note("已设置收件目录 · "+dir);
   }catch{Note("无法使用此目录，请选择普通文件夹");}
   finally{dialog=false;}
  }
 }
 class Owner:Forms.IWin32Window {public IntPtr Handle{get;private set;}public Owner(IntPtr handle){Handle=handle;}}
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
 void Add(IEnumerable<string> paths){
  if(busy)return;
  if(history)Tab(false);int skipped=0;
  foreach(var path in paths){
   try{
    var it=Attachment(path);
    if(items.Any(x=>string.Equals(x.File,it.File,StringComparison.OrdinalIgnoreCase))){skipped++;continue;}
    items.Add(it);
   }catch{skipped++;}
  }
  lastNote=skipped==0?"":"跳过 "+skipped+" 个重复项、链接或不可读取项";DrawQueue();
  if(!testing)draft.Focus();
 }
 void DrawQueue(){
  var list=Get<WrapPanel>("Queue");list.Children.Clear();
  foreach(var it in items){
   var item=it;
   string ext=Path.GetExtension(it.Name).TrimStart('.').ToUpperInvariant();
   string title=it.Bytes!=null?Encoding.UTF8.GetString(it.Bytes):it.Folder?Path.GetFileName(it.File)+"  →  "+it.Name:it.Name;
   string tip=title+(it.Folder?"\n发送时压缩，保留目录结构":"\n"+Size(it.Size))+(it.File==null?"":"\n"+it.File);
   var b=new Border{CornerRadius=new CornerRadius(10),Background=Color(current==it?"#F6DDE2":"#F1EFF0"),Padding=Gap(7,4,2,4),Margin=Gap(0,1,5,3),ToolTip=tip};
   ToolTipService.SetInitialShowDelay(b,160);ToolTipService.SetShowDuration(b,30000);
   var row=new StackPanel{Orientation=Orientation.Horizontal};
   string symbol=it.Folder?"\uE8B7":it.Bytes!=null?"\uE8C8":Kind(it.Name)=="图片"?"\uEB9F":ext=="PDF"?"\uEA90":"\uE7C3";
   var icon=Glyph(symbol,15,ext=="PDF"?"#A74353":"#393437");row.Children.Add(icon);
   var tag=Label(it.Bytes!=null?"文字":ext.Length>0&&ext.Length<=5?ext:"文件",10,"#4F484D",true);tag.Margin=Gap(4,0,3,0);row.Children.Add(tag);
   var x=new Button{Style=(Style)win.Resources["square"],Content="\uE8BB",FontSize=10,Width=21,Height=21,IsEnabled=!busy,ToolTip="移除 "+title};
   System.Windows.Automation.AutomationProperties.SetName(x,"移除 "+title);
   x.Click+=(s,e)=>{items.Remove(item);lastNote="";DrawQueue();};
   row.Children.Add(x);b.Child=row;list.Children.Add(b);
  }
  if(items.Count>1&&!busy)list.Children.Add(Small("清空",()=>{items.Clear();lastNote="";DrawQueue();}));
  Get<ScrollViewer>("Filled").Visibility=Vis(items.Count!=0);
  B("Pick").IsEnabled=!busy;
  if(!busy)Footer();
 }
 static string Scratch(){
  string baseDir=Path.GetDirectoryName(store);
  if(testing)baseDir=root;
  return Path.Combine(baseDir,"zip-work");
 }
 string Pack(Item it,string dest){
  string top=Path.GetFullPath(it.File).TrimEnd('\\');
  string prefix=top+"\\";
  if(Path.GetFullPath(dest).StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException("请单独选择子文件夹，压缩目录包含工作区");
  int count=0;byte[] buffer=new byte[131072];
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
     count++;
    }
   }
  }
  it.Size=new FileInfo(dest).Length;
  return count+" 个文件 · "+Size(it.Size);
 }
 string Transfer(Item it,Peer peer){
  if(it.Bytes!=null)return SendText(it,peer);
  if(!it.Folder)return Copy(it,peer);
  string work=Path.Combine(Scratch(),Guid.NewGuid().ToString("N"));
  string zip=Path.Combine(work,it.Name);
  try{
   Directory.CreateDirectory(work);
   var stats=Pack(it,zip);
   if(cancel||exit)return "已取消";
   if(win!=null)Ui(()=>{if(current==it&&!stopping)Note("正在发送 ZIP · "+stats);});
   return Copy(new Item{Name=it.Name,File=zip,Size=it.Size},peer);
  }catch(OperationCanceledException){return "已取消";}
  catch(Exception ex){return "打包失败 · "+ex.GetBaseException().Message;}
  finally{
   try{if(File.Exists(zip))File.Delete(zip);Directory.Delete(work,false);}catch{}
  }
 }
 bool Accepts(IDataObject data){
  return !busy&&(data.GetDataPresent(DataFormats.FileDrop)||data.GetDataPresent(DataFormats.UnicodeText));
 }
 void Insert(IDataObject data){
  if(!Accepts(data))return;
  if(history)Tab(false);
  if(data.GetDataPresent(DataFormats.FileDrop))Add((string[])data.GetData(DataFormats.FileDrop));
  else{
   var txt=data.GetData(DataFormats.UnicodeText) as string;
   if(string.IsNullOrEmpty(txt))return;
   var pos=draft.SelectionStart;draft.SelectedText=txt;draft.CaretIndex=Math.Min(draft.Text.Length,pos+txt.Length);
   if(!testing)draft.Focus();
  }
 }
 void AttachDrag(Border card,Entry item,Preview preview){
  Point begin=new Point();bool armed=false;
  card.PreviewMouseLeftButtonDown+=(s,e)=>{
   armed=false;var obj=e.OriginalSource as DependencyObject;
   while(obj!=null&&obj!=card){
    if(obj is Button||obj is System.Windows.Controls.Primitives.ScrollBar)return;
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
   try{DragDrop.DoDragDrop(card,Payload(item,preview),DragDropEffects.Copy);}
   catch{Note("无法拖动，文件可能已移动");}
   finally{Drag(false);}
  };
 }
 static bool IsDocument(string path){
  const string allowed=".txt .md .log .json .xml .csv .yaml .yml .html .htm .pdf .doc .docx .ppt .pptx .xls .xlsx .ods .odt .odp .wps .et .dps .rtf .epub .png .jpg .jpeg .avif .heic .bmp .tif .tiff .gif .webp .svg .mov .mp4 .avi .mkv .mpg .mp3 .m4a .wav .flac .ogg .zip .7z .gz .rar .tar .bz2 .xz .psd .ai .srt .webm .tsv .dat .dwg .dxf .stl .obj .step .stp .blend .m4v .mkv .wmv .webp .heif .dng .raw .epub .mobi .azw3 .xps .ofd .pages .numbers .key .wps .avif .ps .eps .wpd .fig .mdx .rtf .pptm .pptx .ppsx .xltx .xlsb .docm .xlsx .xlsm .xps .ts .avi .m4b .mpeg .3gp .opus .amr .aiff .midi .mid .wma .aac .cab .zst .bz2 .tgz .ini .yml .toml .tex .vtt .markdown .lrc .ass";
  return allowed.Split(' ').Contains(Path.GetExtension(path).ToLowerInvariant());
 }
 void OpenEntry(Entry e){
  if(!CanRead(e)){Note("找不到这份收件");return;}
  if(!IsDocument(e.File)){Explore(e.File);Note("此类型仅定位文件，避免直接运行程序或脚本");return;}
  try{Process.Start(new ProcessStartInfo(e.File){Verb="open",UseShellExecute=true,ErrorDialog=false});}
  catch{Note("没有可用的默认应用，已定位文件");Explore(e.File);}
 }
}
