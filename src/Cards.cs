using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

class Mosaic:Panel {
 const double space=8;
 double ArrangeTiles(double width,bool arrange){
  double left=0,right=0;
  double col=Math.Floor((width-space)/2);
  var tiles=InternalChildren.Cast<FrameworkElement>().ToList();
  for(int i=0;i<tiles.Count;i++){
   FrameworkElement child=tiles[i];
   bool full=(bool)child.Tag||width<295;
   if(!full&&i+2<tiles.Count&&!(bool)tiles[i+1].Tag&&!(bool)tiles[i+2].Tag&&(i+3==tiles.Count||(bool)tiles[i+3].Tag)&&Math.Abs(right-left)<6){
    if(!arrange){tiles[i+1].Measure(new Size(col,double.PositiveInfinity));tiles[i+2].Measure(new Size(col,double.PositiveInfinity));}
    if(tiles[i+2].DesiredSize.Height>tiles[i+1].DesiredSize.Height+36){
     var tmp=tiles[i+1];tiles[i+1]=tiles[i+2];tiles[i+2]=tmp;
    }
   }
   double x=full||left<=right?0:col+space,y=full?Math.Max(left,right):Math.Min(left,right);
   double w=full?width:col;
   if(arrange)child.Arrange(new Rect(x,y,w,child.DesiredSize.Height));
   else child.Measure(new Size(w,double.PositiveInfinity));
   double bottom=y+child.DesiredSize.Height+space;
   if(full||x==0)left=bottom;
   if(full||x!=0)right=bottom;
  }
  return Math.Max(0,Math.Max(left,right)-space);
 }
 protected override Size MeasureOverride(Size available){
  double width=double.IsInfinity(available.Width)?340:Math.Max(0,available.Width);
  return new Size(width,ArrangeTiles(width,false));
 }
 protected override Size ArrangeOverride(Size finalSize){ArrangeTiles(finalSize.Width,true);return finalSize;}
}
partial class Desk {
 readonly Dictionary<Entry,Preview> previews=new Dictionary<Entry,Preview>();
 readonly HashSet<Entry> running=new HashSet<Entry>(),expanded=new HashSet<Entry>();
 readonly SemaphoreSlim loading=new SemaphoreSlim(2);
 int limit=18;
 async void Fetch(Entry item,int width){
  if(!running.Add(item))return;
  await loading.WaitAsync();
  Preview p;
  try{p=await Task.Run(()=>Preview.Read(item.File,width));}
  catch{p=new Preview();}
  finally{loading.Release();running.Remove(item);}
  if(exit||!item.Pending)return;
  if(!mem.Items.Contains(item))return;
  previews[item]=p;
  if(!history&&win.IsVisible)DrawCards();
 }
 void Ack(Entry item){
  item.Pending=false;previews.Remove(item);expanded.Remove(item);Save();DrawCards();
 }
 static bool CanRead(Entry item){return InInbox(item)&&File.Exists(item.File);}
 static bool InInbox(Entry item){
  if(!item.Ok||string.IsNullOrEmpty(item.File))return false;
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
 static Border MessageRow(Entry item){
  var panel=new StackPanel();
  var head=Label((item.In?"":"我 → ")+item.Device+"  ·  "+item.When.ToLocalTime().ToString("HH:mm"),11,item.In?"#706C72":"#4E6463");
  head.TextAlignment=item.In?TextAlignment.Left:TextAlignment.Right;
  head.ToolTip=item.Device;
  head.Margin=Gap(2,0,0,3);panel.Children.Add(head);
  var text=new TextBox{Text=item.Body,IsReadOnly=true,IsUndoEnabled=false,AcceptsReturn=true,
   BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),
   TextWrapping=TextWrapping.Wrap,FontSize=14,Foreground=Color("#252428"),MaxHeight=280,
   VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  text.PreviewMouseWheel+=(s,e)=>{
   if(e.Delta>0&&text.VerticalOffset>0||e.Delta<0&&text.VerticalOffset+text.ViewportHeight<text.ExtentHeight){
    text.ScrollToVerticalOffset(text.VerticalOffset-e.Delta);e.Handled=true;
   }
  };
  panel.Children.Add(text);
  return new Border{Tag=true,Child=panel,Background=Color(item.In?"#F5FFFFFF":"#FFE1EFEB"),
   HorizontalAlignment=item.In?HorizontalAlignment.Left:HorizontalAlignment.Right,MaxWidth=284,
   Padding=Gap(11,8,11,9),CornerRadius=item.In?new CornerRadius(15,15,15,4):new CornerRadius(15,15,4,15)};
 }
 void DrawCards(){
  if(history)return;
  var list=S("Cards");list.Children.Clear();
  var entries=mem.Items.Where(x=>(x.In&&x.Pending)||(x.Ok&&x.Body!=null)).ToList();
  Get<Border>("Reader").Visibility=Vis(entries.Count>0);
  T("LogName").Text=(entries.Any(e=>e.Body!=null)?"消息与收件  ":"收件  ")+entries.Count;
  B("Earlier").Visibility=Vis(entries.Count>limit);
  var grid=new Mosaic();list.Children.Add(grid);
  foreach(var item in entries.Take(limit)){
   if(item.Body!=null){grid.Children.Add(MessageRow(item));continue;}
   Preview p;bool got=previews.TryGetValue(item,out p);
   bool exists=InInbox(item)&&(!got||!p.Missing);
   if(!exists)p=null;
   int logicalWidth=entries.Count==1||expanded.Contains(item)?324:148;
   int width=Math.Min(972,Math.Max(440,(int)Math.Ceiling(logicalWidth*VisualTreeHelper.GetDpi(win).DpiScaleX)));
   if(exists&&(!got||(p.Image!=null&&p.RequestedWidth<width)))Fetch(item,width);
   var card=Card(item,p,exists,got,entries.Count==1);grid.Children.Add(card);
  }
 }
 Border Card(Entry item,Preview p,bool exists,bool got,bool single){
  bool plain=p!=null&&p.CopyText,hasText=p!=null&&!string.IsNullOrWhiteSpace(p.Text);
  bool open=expanded.Contains(item);
  bool full=single||open;
  var outer=new Border{CornerRadius=new CornerRadius(16),BorderBrush=Color("#140F0810"),BorderThickness=new Thickness(1),Padding=Gap(10,9,10,9),Background=Color("#F6FFFFFF"),Tag=full};
  var content=new StackPanel();outer.Child=content;
  var head=new DockPanel{Margin=Gap(0,0,0,6)};content.Children.Add(head);
  var clock=Label(item.When.ToLocalTime().ToString("HH:mm"),11,"#70696D");DockPanel.SetDock(clock,Dock.Right);head.Children.Add(clock);
  var kind=Label(Kind(item.Name),11,exists?"#913D51":"#9B4A31",true);head.Children.Add(kind);
  if(!exists){
   var msg=Label(item.Ok?"文件已移动":item.Message??"未能定位文件",12,"#943F36");msg.TextWrapping=TextWrapping.Wrap;content.Children.Add(msg);
   head.ToolTip="查看文件夹";head.Background=Brushes.Transparent;head.Cursor=Cursors.Hand;head.MouseLeftButtonUp+=(s,e)=>Explore(item.Ok?inbox:folder);
  }
  if(p!=null&&p.Image!=null){
   var image=new Image{Source=p.Image,Stretch=Stretch.Uniform,MaxHeight=open?405:Kind(item.Name)=="PDF"?(single?100:73.5):single?200:147,Margin=Gap(0,1,0,6),Cursor=Cursors.Hand,ToolTip=open?"收起预览":"放大预览"};
   image.MouseLeftButtonUp+=(s,e)=>Expand(item);content.Children.Add(image);
  }
  {
   var name=Label(item.Name,13,"#282528",true);name.TextWrapping=TextWrapping.Wrap;name.MaxHeight=40;name.ToolTip=item.Name;
   content.Children.Add(name);
   var size=Label(Size(item.Size),11,"#686166");size.Margin=Gap(0,3,0,3);content.Children.Add(size);
  }
  if(hasText){
   string snippet=p.Text;
   if(snippet.Length>16000)snippet=snippet.Substring(0,16000)+"…";
   var body=Label(snippet,plain?14:12,plain?"#282428":"#534B50");
   body.TextWrapping=TextWrapping.Wrap;body.LineHeight=plain?21:18;body.Margin=Gap(0,1,0,4);
   double lines=full?125:103;
   body.Measure(new Size(full?287:127,double.PositiveInfinity));
   bool longText=body.DesiredSize.Height>lines;
   if(longText&&open)content.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=260});
   else{body.MaxHeight=lines;content.Children.Add(body);}
   if(longText||open){var more=Small(open?"收起":"展开",()=>Expand(item));more.Padding=Gap(2,1,2,1);more.Background=Brushes.Transparent;more.Foreground=Color("#8C394D");more.HorizontalAlignment=HorizontalAlignment.Left;content.Children.Add(more);}
  }
  if(exists){
   head.Cursor=Cursors.Hand;head.ToolTip="在文件夹中定位 "+item.Name;head.Background=Brushes.Transparent;head.MouseLeftButtonUp+=(s,e)=>Explore(item.File);
   if(!plain){
    var fileName=content.Children.OfType<TextBlock>().FirstOrDefault();
    if(fileName!=null){fileName.Cursor=Cursors.Hand;fileName.MouseLeftButtonUp+=(s,e)=>Explore(item.File);fileName.ToolTip="定位 "+item.Name;}
   }
  }
  var actions=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=Gap(-2,4,-2,-2)};
  var ack=Small("收到",()=>Ack(item));ack.ToolTip="收起这条提醒，保留文件和记录";
  var copy=Small("复制",null);copy.Click+=(s,e)=>CopyCard(item,p,copy);copy.ToolTip=plain?"复制完整正文":"复制文件，可粘贴到资源管理器";
  copy.IsEnabled=exists&&got;
  copy.Background=Color("#ECE8EA");copy.Foreground=Color("#272325");
  ack.Background=Color("#2F2A2E");ack.Foreground=Brushes.White;
  var launch=Small("打开",()=>OpenEntry(item));launch.IsEnabled=exists&&got;launch.ToolTip="使用系统默认应用打开";
  foreach(var b in new[]{ack,launch,copy}){b.Padding=Gap(1,6,1,6);b.FontSize=12;b.MinHeight=31;actions.Children.Add(b);}
  content.Children.Add(actions);
  if(exists&&got)AttachDrag(outer,item,p);
  return outer;
 }
 void Expand(Entry entry){if(!expanded.Add(entry))expanded.Remove(entry);DrawCards();}
}
