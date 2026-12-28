using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

partial class Desk {
 readonly Dictionary<Entry,Preview> previews=new Dictionary<Entry,Preview>();
 readonly HashSet<Entry> running=new HashSet<Entry>(),expanded=new HashSet<Entry>();
 readonly SemaphoreSlim loading=new SemaphoreSlim(2);
 async void Fetch(Entry item,int width){
  if(!running.Add(item))return;
  await loading.WaitAsync();
  Preview p;
  try{
   p=await Task.Run(async ()=>{
    if(item.In?!InInbox(item):!SameSource(item))return new Preview{Missing=true};
    var result=await Preview.Read(item.File,width,true);
    // Only the received plain-text copy action needs the complete file body.
    if((!item.In||!result.CopyText)&&result.Text!=null&&result.Text.Length>16001)
     result.Text=result.Text.Substring(0,16001);
    return result;
   });
  }
  catch{p=new Preview();}
  finally{loading.Release();running.Remove(item);}
  if(exit)return;
  if(!mem.Items.Contains(item))return;
  previews[item]=p;
  if(!history&&win.IsVisible)UpdateFileRow(item);
 }
 void Ack(Entry item){
  item.Pending=false;expanded.Remove(item);Save();
  if(item.Ok){UpdateFileRow(item);ConversationTitle();}else DrawCards();
 }
 static bool CanRead(Entry item){return InInbox(item)&&File.Exists(item.File);}
 static bool InInbox(Entry item){
  if(!item.In||!item.Ok||string.IsNullOrEmpty(item.File))return false;
  try{
   var path=Path.GetFullPath(item.File);
   return path.StartsWith(Path.GetFullPath(inbox).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
  }catch{return false;}
 }
 static DataObject Payload(Entry item,Preview p){
  var data=new DataObject();
  if(p!=null&&p.CopyText&&!string.IsNullOrEmpty(p.Text))data.SetText(p.Text,TextDataFormat.UnicodeText);
  else{
   if(!CanRead(item))throw new FileNotFoundException();
   data.SetFileDropList(new System.Collections.Specialized.StringCollection{item.File});
  }
  return data;
 }
 async void CopyCard(Entry item,Preview p,Button b){
  try{
   Clipboard.SetDataObject(Payload(item,p),true);
   b.Content="已复制";b.FontSize=11;b.IsEnabled=false;await Task.Delay(1300);
   b.Content="复制";b.FontSize=12;b.IsEnabled=true;
  }catch{Note("无法复制，请确认文件仍在或稍后再试");}
 }
 Border MessageRow(Entry item){
  var panel=new StackPanel();
  var copy=MessageCopyButton(item.Body);
  panel.Children.Add(MessageText(item.Body,copy));
  return Bubble(item,panel,copy);
 }
 static bool SameSource(Entry item){
  try{
   if(item.In||!item.Ok||!LocalPath(item.File))return false;
   if(item.Folder)return Directory.Exists(item.File);
   var f=new FileInfo(item.File);
   return f.Exists&&f.Length==item.Size&&f.LastWriteTimeUtc<=item.When.ToUniversalTime().AddSeconds(2);
  }catch{return false;}
 }
 async void Reuse(Entry item){
  if(busy)return;
  try{
   var source=await FolderOperation(()=>SameSource(item)?Attachment(item.File):null);
   if(exit||busy)return;
   if(source==null){Note("原文件已移动或更改，请重新选择");return;}
   AddAttachments(new[]{source});
  }catch{Note("暂时无法读取原文件");}
 }
 Border FileRow(Entry item){
  bool open=expanded.Contains(item);
  bool folded=item.In&&!item.Pending&&!open;
  bool hasFile=item.In?InInbox(item):!string.IsNullOrEmpty(item.File);
  var kind=Kind(item.Name);
  Preview p;bool got=previews.TryGetValue(item,out p);
  if(!hasFile&&item.In)p=null;
  bool exists=hasFile&&(p==null||!p.Missing);
  if(exists&&!item.Folder){
   int width=Math.Min(972,(int)Math.Ceiling((open?324:232)*VisualTreeHelper.GetDpi(win).DpiScaleX));
   if(!got||p!=null&&p.Image!=null&&p.RequestedWidth<width)Fetch(item,width);
  }
  var body=new StackPanel();
  var bubble=new FileTile{Tag=item,Child=body,CornerRadius=new CornerRadius(16),
   BorderBrush=Color("#140F0810"),BorderThickness=new Thickness(1),
   Padding=Gap(10,9,10,9),Margin=Gap(0,0,0,8),Background=Brushes.White};
  bubble.Resources[SenderKey]=SenderColors(item).Ink;
  var head=new DockPanel{Margin=Gap(0,0,0,6)};
  var clock=CardTime(item,"#70696D");DockPanel.SetDock(clock,Dock.Right);head.Children.Add(clock);
  var type=Label(item.Folder?"文件夹 · ZIP":kind,11,"#59565E",true);
  type.SetResourceReference(TextBlock.ForegroundProperty,SenderKey);
  head.Children.Add(type);body.Children.Add(head);
  if(p!=null&&p.Image!=null){
   bubble.PreviewWeight=folded||kind=="PDF"?0:p.Image.PixelWidth>=p.Image.PixelHeight?3:2;
   var image=new Image{Source=p.Image,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
    MaxHeight=open?405:folded?62:kind=="PDF"?73.5:194,Margin=Gap(0,1,0,6),Cursor=Cursors.Hand,ToolTip=open?"收起预览":"放大预览"};
   image.MouseLeftButtonUp+=(s,e)=>Expand(item);body.Children.Add(image);
  }
  var name=Label(item.Name,13,"#282528",true);name.ToolTip=item.Name;
  name.TextWrapping=TextWrapping.Wrap;name.MaxHeight=40;body.Children.Add(name);
  var size=Label(Size(item.Size),11,"#686166");size.Margin=Gap(0,3,0,3);body.Children.Add(size);
  if(folded){
   name.ToolTip=item.Name+" · 点击展开文件";name.Background=Brushes.Transparent;name.Cursor=Cursors.Hand;
   name.MouseLeftButtonUp+=(s,e)=>Expand(item);
   if(p!=null&&!string.IsNullOrWhiteSpace(p.Text)){
    string start=p.Text.Substring(0,Math.Min(p.Text.Length,240)).TrimStart();
    var summary=Label(start,12,"#625A60");summary.TextWrapping=TextWrapping.Wrap;
    summary.LineHeight=18;summary.MaxHeight=36;summary.Cursor=Cursors.Hand;
    summary.MouseLeftButtonUp+=(s,e)=>Expand(item);body.Children.Add(summary);
    bubble.PreviewWeight=1;
   }
   return bubble;
  }
  if(exists){
   name.Cursor=Cursors.Hand;name.ToolTip=item.Name+"\n在资源管理器中定位";
   name.MouseLeftButtonUp+=(s,e)=>Explore(item.File);
  }else if(item.In||hasFile){
   var msg=Label(!item.Ok?item.Message??"未能定位文件":item.In?"文件已移动或不在当前目录":"原文件已移动或更改",12,"#975339");
   msg.TextWrapping=TextWrapping.Wrap;msg.Margin=Gap(0,5,0,1);body.Children.Add(msg);
  }
  bool plain=p!=null&&p.CopyText;
  var copy=Small("复制",null);
  if(p!=null&&!string.IsNullOrWhiteSpace(p.Text)){
   int cap=open?16000:640;
   int end=Math.Min(cap,p.Text.Length);
   if(end>0&&char.IsHighSurrogate(p.Text[end-1]))end--;
   bool truncated=end<p.Text.Length;
   string snippet=truncated?p.Text.Substring(0,end)+"…":p.Text;
   var links=plain?FindLinks(snippet):null;
   // A truncated URL at the preview boundary must not become a different target.
   if(links!=null&&truncated)links.RemoveAll(l=>l.Start+l.Text.Length>=end);
   var text=Label(snippet,plain?14:12,plain?"#282428":"#534B50");
   text.TextWrapping=TextWrapping.Wrap;text.LineHeight=plain?21:18;text.Margin=Gap(0,1,0,4);
   double height=plain?126:kind=="代码"?108:90;
   text.Measure(new Size(open?274:116,double.PositiveInfinity));
   bool longText=truncated||text.DesiredSize.Height>height+5;
   bubble.PreviewWeight=longText?3:text.DesiredSize.Height>60?2:1;
   if(links!=null&&links.Count!=0){
    var linked=MessageText(snippet,copy,links);
    linked.Margin=text.Margin;linked.MaxHeight=open?260:height;
    body.Children.Add(linked);
   }else if(longText&&open){
    body.Children.Add(new ScrollViewer{Content=text,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=260});
   }else{text.MaxHeight=height;body.Children.Add(text);}
   if(longText||open){
    var more=Small(open?"收起":"展开",()=>Expand(item));more.Padding=Gap(2,1,2,1);
    more.Background=Brushes.Transparent;more.Foreground=Color("#8C394D");
    more.HorizontalAlignment=HorizontalAlignment.Left;body.Children.Add(more);
   }
  }
  var actions=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=Gap(-2,4,-2,-2)};
  if(item.In){
   var ack=Small(item.Pending?"收到":"收起",()=>Ack(item));
   ack.Background=Color("#2F2A2E");ack.Foreground=Brushes.White;
   ack.ToolTip="收起预览，保留文件和这条消息";actions.Children.Add(ack);
   if(exists){
    var launch=Small("打开",()=>OpenEntry(item));launch.IsEnabled=got;launch.ToolTip="用默认应用打开";actions.Children.Add(launch);
    copy.Background=Color("#ECE8EA");copy.Foreground=Color("#272325");
    copy.Click+=(s,e)=>{if(plain)CopyMessage(p.Text,copy);else CopyCard(item,p,copy);};
    copy.ToolTip=plain?"复制完整正文":"复制文件";copy.IsEnabled=got;actions.Children.Add(copy);
    if(got)AttachDrag(bubble,item,p);
   }else actions.Children.Add(Small("查看目录",()=>Explore(item.Ok?inbox:folder)));
  }else if(hasFile){
   actions.Children.Add(Small("定位",()=>Explore(item.File)));
   if(exists){
    var reuse=Small("再次添加",()=>Reuse(item));reuse.ToolTip=item.Folder?"添加原文件夹，发送时重新打包":"把原文件加入输入框";
    actions.Children.Add(reuse);
   }
  }
  if(actions.Children.Count>0){
   foreach(Button b in actions.Children){
    b.Padding=Gap(1,6,1,6);b.FontSize=12;b.MinHeight=31;
   }
   body.Children.Add(actions);
  }
  return bubble;
 }
 void Expand(Entry entry){if(!expanded.Add(entry))expanded.Remove(entry);UpdateFileRow(entry);}
}
