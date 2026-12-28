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
    return await Preview.Read(item.File,width);
   });
  }
  catch{p=new Preview();}
  finally{loading.Release();running.Remove(item);}
  if(exit)return;
  if(!mem.Items.Contains(item)||item.In&&!item.Pending&&!expanded.Contains(item))return;
  previews[item]=p;
  if(!history&&win.IsVisible)UpdateFileRow(item);
 }
 void Ack(Entry item){
  item.Pending=false;previews.Remove(item);expanded.Remove(item);Save();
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
  if(!folded&&exists&&(item.In||(!item.Folder&&(kind=="图片"||kind=="PDF")))){
   int width=Math.Min(972,(int)Math.Ceiling((open?324:232)*VisualTreeHelper.GetDpi(win).DpiScaleX));
   if(!got||p!=null&&p.Image!=null&&p.RequestedWidth<width)Fetch(item,width);
  }
  var body=new StackPanel();
  var bubble=Bubble(item,body);
  bubble.HorizontalAlignment=HorizontalAlignment.Stretch;
  bubble.MaxWidth=double.PositiveInfinity;
  bubble.Padding=Gap(9,8,9,9);
  bool plain=p!=null&&p.CopyText;
  var file=new DockPanel{Margin=Gap(0,3,0,1)};
  bool miniPage=kind=="PDF"&&!folded&&!open&&p!=null&&p.Image!=null;
  if(miniPage){
   var page=new Image{Source=p.Image,Stretch=Stretch.Uniform,Width=40,Height=52,Cursor=Cursors.Hand,ToolTip="放大首页"};
   page.MouseLeftButtonUp+=(s,e)=>Expand(item);
   file.Children.Add(new Border{Child=page,Padding=new Thickness(1),Background=Brushes.White,Margin=Gap(0,0,9,0),
    BorderBrush=Color("#182B2730"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4)});
  }else{
   var icon=Badge(new Item{Name=item.Name});icon.Margin=Gap(0,0,9,0);icon.VerticalAlignment=VerticalAlignment.Center;
   file.Children.Add(icon);
  }
  var details=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var name=Label(item.Name,13,"#29272B",true);name.ToolTip=item.Name;
  name.TextWrapping=TextWrapping.Wrap;name.MaxHeight=40;
  details.Children.Add(name);
  string detail=(item.Folder?"文件夹 · ZIP":kind)+"  ·  "+Size(item.Size);
  var metadata=new WrapPanel{Margin=Gap(0,2,0,0)};
  var info=Label(detail,11,"#6B696D");info.TextWrapping=TextWrapping.Wrap;metadata.Children.Add(info);
  if(!item.In||!item.Pending){
   info.Margin=Gap(0,0,6,0);
   metadata.Children.Add(Label(item.In?"已收到":"已发送",11,"#6B696D"));
  }
  details.Children.Add(metadata);
  file.Children.Add(details);body.Children.Add(file);
  if(folded){
   file.ToolTip="点击展开文件";file.Background=Brushes.Transparent;file.Cursor=Cursors.Hand;
   file.MouseLeftButtonUp+=(s,e)=>Expand(item);return bubble;
  }
  if(exists){
   name.Cursor=Cursors.Hand;name.ToolTip=item.Name+"\n在资源管理器中定位";
   name.MouseLeftButtonUp+=(s,e)=>Explore(item.File);
  }else if(item.In||hasFile){
   var msg=Label(!item.Ok?item.Message??"未能定位文件":item.In?"文件已移动或不在当前目录":"原文件已移动或更改",12,"#975339");
   msg.TextWrapping=TextWrapping.Wrap;msg.Margin=Gap(0,5,0,1);body.Children.Add(msg);
  }
  if(!miniPage&&p!=null&&p.Image!=null){
   var image=new Image{Source=p.Image,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
    MaxHeight=open?375:146,Margin=Gap(0,7,0,2),Cursor=Cursors.Hand,ToolTip=open?"收起预览":"放大预览"};
   image.MouseLeftButtonUp+=(s,e)=>Expand(item);body.Children.Add(image);
  }
  var copy=Small("复制",null);
  if(p!=null&&!string.IsNullOrWhiteSpace(p.Text)){
   string snippet=p.Text.Length>16000?p.Text.Substring(0,16000)+"…":p.Text;
   var links=plain?FindLinks(snippet):null;
   // A truncated URL at the preview boundary must not become a different target.
   if(links!=null&&p.Text.Length>16000)links.RemoveAll(l=>l.Start+l.Text.Length>=16000);
   if(links!=null&&links.Count!=0){
    var linked=MessageText(snippet,copy,links);
    linked.FontSize=13;linked.Margin=Gap(0,6,0,2);linked.MaxHeight=160;
    body.Children.Add(linked);
   }else{
    var text=Label(snippet,13,"#474449");text.TextWrapping=TextWrapping.Wrap;text.LineHeight=19;text.Margin=Gap(0,6,0,2);
    text.Measure(new Size(open?274:124,double.PositiveInfinity));
    bool longText=text.DesiredSize.Height>84;
    if(longText&&open)body.Children.Add(new ScrollViewer{Content=text,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=240});
    else{text.MaxHeight=84;body.Children.Add(text);}
    if(longText||open){
     var more=Small(open?"收起":"展开",()=>Expand(item));more.Padding=Gap(1,1,1,1);
     more.Background=Brushes.Transparent;more.HorizontalAlignment=HorizontalAlignment.Left;body.Children.Add(more);
    }
   }
  }
  var actions=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=Gap(-2,5,-2,-2)};
  if(item.In){
   var ack=Small(item.Pending?"收到":"收起",()=>Ack(item));
   ack.ToolTip="收起预览，保留文件和这条消息";actions.Children.Add(ack);
   if(exists){
    var launch=Small("打开",()=>OpenEntry(item));launch.IsEnabled=got;launch.ToolTip="用默认应用打开";actions.Children.Add(launch);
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
    b.Padding=Gap(1,4,1,4);b.FontSize=12;b.MinHeight=27;b.Background=Color(item.In?"#F1F0F2":"#CCD0E3DD");
   }
   body.Children.Add(actions);
  }
  return bubble;
 }
 void Expand(Entry entry){if(!expanded.Add(entry))expanded.Remove(entry);UpdateFileRow(entry);}
}
