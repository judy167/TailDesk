#if TEST
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
partial class Desk {
 Entry Example(string name,string sample,string text){
  var file=Path.Combine(inbox,name);
  if(text!=null)File.WriteAllText(file,text,new UTF8Encoding(false));else File.Copy(Path.Combine(root,sample),file,true);
  var e=new Entry{In=true,Ok=true,When=DateTime.Now,File=file,Name=name,Device="Studio-PC",DeviceId="p1",Size=new FileInfo(file).Length};
  Record(e);return e;
 }
 void TestCards(){
  Show();win.MaxHeight=826;
  mem.Items.Clear();items.Clear();lastNote="";DrawQueue();DrawCards();
  var peer=new Peer{HostName="Studio-PC",ID="p1",OS="windows"};
  var notes=Path.Combine(root,"出行计划.md");
  const string plan="周五 · 海边散步\r\n\r\n09:30　车站集合\r\n11:00　灯塔看海\r\n13:00　午餐\r\n15:00　去码头\r\n17:30　日落";
  File.WriteAllText(notes,plan,new UTF8Encoding(false));
  RecordSent(Attachment(notes),peer,null);
  var sent=mem.Items[0];
  Example("示例工具.exe",null,"demo");
  var code=Example("站点.json",null,"{\r\n  \"city\": \"青岛\",\r\n  \"stop\": \"栈桥\",\r\n  \"time\": \"15:00\"\r\n}");
  var bundle=Path.Combine(root,"资料包.zip");
  using(var stream=File.Create(bundle))
  using(var zip=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Create)){
   zip.CreateEntry("相册/灯塔.png");zip.CreateEntry("地图.pdf");zip.CreateEntry("行程.txt");
  }
  RecordSent(Attachment(bundle),peer,null);
  var package=mem.Items[0];
  Example("集合地点备忘.txt",null,"南门出口见，记得带上相机。");
  Until(()=>running.Count==0);
  win.MaxHeight=1018;win.UpdateLayout();
  var tiles=conversation.Children.OfType<FileTile>().ToArray();
  Check(tiles.Length==5&&tiles[0].ActualWidth>tiles[1].ActualWidth+15&&tiles[0].ActualHeight>tiles[1].ActualHeight,"content determines file dimensions");
  Check(previews[sent].Text==plan&&((StackPanel)tiles[0].Child).Children.OfType<TextBlock>().Any(x=>x.Text.Contains("车站集合")),"sent Markdown shows actual content");
  Check(previews[package].Text.Contains("地图.pdf")&&!previews[package].CopyText,"ZIP lists names without changing file copy");
  Check(previews[code].Text.Contains("青岛")&&!previews[code].CopyText,"code preview keeps file semantics");
  foreach(var tile in tiles){
   var rect=new Rect(tile.TranslatePoint(new Point(),conversation),tile.RenderSize);
   Check(rect.Left>=-1&&rect.Right<=conversation.ActualWidth+1,"file stays inside wall");
   foreach(var other in tiles.Where(x=>x!=tile))
    Check(!rect.IntersectsWith(new Rect(other.TranslatePoint(new Point(),conversation),other.RenderSize)),"no file overlap");
  }
  Snapshot("11-mosaic",(FrameworkElement)win.Content);
  File.WriteAllText(notes,"changed after sending");
  previews.Remove(sent);UpdateFileRow(sent);Until(()=>running.Count==0);
  Check(previews[sent].Missing&&previews[sent].Text==null,"changed file not shown as original");
  win.MaxHeight=826;
  mem.Items.Clear();TrimPreviews();DrawCards();
  var paper=Example("项目备忘.pdf","sample.pdf",null);
  var note=Example("会议.txt",null,"周四下午 3 点，在二楼会议室见。");
  string message="修改后的数据已经放进表格，麻烦帮我核对一下最后两列。";
  var arrived=Path.Combine(folder,"消息-01.txt");File.WriteAllText(arrived,message,new UTF8Encoding(false));
  var done=new Part{Name=Path.GetFileName(arrived),Received=new FileInfo(arrived).Length,DeclaredSize=-1,Started="event-text",Done=true,FinalPath=arrived};
  var evt=new Notice{IncomingFiles=new[]{done}};Handle(evt);done.FinalPath=null;Handle(evt);
  Until(()=>archiving==0&&running.Count==0);
  Check(mem.Items.Count==3&&mem.Items[0].Ok&&previews[mem.Items[0]].Text==message,"text receive and deduplication");
  Until(()=>running.Count==0);
#if NO_DESKTOP_PDF
  Check(previews[paper].Image==null&&CanRead(paper),"PDF file usable without the desktop renderer");
#else
  Check(previews[paper].Image!=null,"OS PDF page");
#endif
  Check(previews[note].CopyText&&Payload(note,previews[note]).GetText()=="周四下午 3 点，在二楼会议室见。","Unicode copy payload");
  Check(Payload(paper,previews[paper]).GetFileDropList()[0]==paper.File,"file clipboard payload");
  Check(win.Topmost,"receipt pin");
  win.UpdateLayout();Snapshot("02-cards",(FrameworkElement)win.Content);
  var files=conversation.Children.OfType<Border>().ToArray();
  var left=files[0].TranslatePoint(new Point(),conversation);
  var right=files[1].TranslatePoint(new Point(),conversation);
  var next=files[2].TranslatePoint(new Point(),conversation);
  Check(Math.Abs(left.Y-right.Y)<1&&right.X>=left.X+files[0].ActualWidth+7,"two columns of files");
  Check(Math.Abs(next.Y-left.Y-Math.Min(files[0].DesiredSize.Height,files[1].DesiredSize.Height))<1,"next file fills shorter column");
  Expand(note);win.UpdateLayout();
  var wide=conversation.Children.OfType<Border>().Single(b=>b.Tag==note);
  Check(wide.ActualWidth>=conversation.ActualWidth-1,"expanded preview spans both columns");
  Ack(note);Check(!note.Pending&&File.Exists(note.File)&&win.Topmost,"ack keeps file and pin");
  var compact=conversation.Children.OfType<FileTile>().Single(b=>b.Tag==note);
  Check(((StackPanel)compact.Child).Children.OfType<TextBlock>().Any(x=>x.Text.Contains("周四下午")),"acknowledged file keeps a short excerpt");
  var pic=Example("封面.png","sample.png",null);
  var big=Example("长消息.txt",null,string.Concat(Enumerable.Repeat("请看附件中的第二页，周三前确认。",35)));
  Until(()=>running.Count==0);Check(previews[pic].Image!=null,"image");
  Expand(big);win.UpdateLayout();Snapshot("long",(FrameworkElement)win.Content);
  for(int i=0;i<10;i++)Example("note"+i+".txt",null,"已收到第 "+i+" 组数据。");
  Until(()=>running.Count==0);win.UpdateLayout();
  Check(win.ActualHeight<=win.MaxHeight+1&&Get<ScrollViewer>("Flow").ScrollableHeight>0,"overflow");
  Snapshot("03-overflow",(FrameworkElement)win.Content);
  var flow=Get<ScrollViewer>("Flow");
  Until(()=>flow.ScrollableHeight-flow.VerticalOffset<2);
  flow.ScrollToTop();Until(()=>!followLatest&&flow.VerticalOffset<=1);
  var first=conversation.Children.OfType<Border>().First();
  var msg=new Entry{In=true,Ok=true,Name="文字",Body="到了联系我",Device="Studio-PC",DeviceId="p1",When=DateTime.Now};
  Record(msg);win.UpdateLayout();
  var textRow=conversation.Children.OfType<Border>().Last();
  double textY=textRow.TranslatePoint(new Point(),conversation).Y;
  Check(conversation.Children.OfType<Border>().Where(b=>b!=textRow).All(b=>b.TranslatePoint(new Point(),conversation).Y+b.ActualHeight<=textY+1),"message starts below both columns");
  Check(!followLatest&&unseen==1&&flow.VerticalOffset<=1&&B("Latest").IsVisible&&first==conversation.Children.OfType<Border>().First(),"reading older messages keeps position");
  ToLatest();Until(()=>flow.ScrollableHeight-flow.VerticalOffset<2);
  Check(followLatest&&unseen==0&&!B("Latest").IsVisible,"jump to newest");
  for(int i=0;i<6;i++)RecordSent(TextItem("文件 "+i),new Peer{HostName="Studio-PC",ID="p1",OS="windows"},null);
  win.UpdateLayout();
  Check(B("Earlier").IsVisible&&conversation.Children.OfType<Border>().Count()==18,"conversation page limit");
  flow.ScrollToTop();Until(()=>flow.VerticalOffset<=1);
  LoadEarlier();win.UpdateLayout();
  Check(!B("Earlier").IsVisible&&conversation.Children.OfType<Border>().Count()==mem.Items.Count,"load earlier conversation");
  Hide();Check(!win.IsVisible&&!win.Topmost&&big.Pending,"unpin leaves unread");
  foreach(var item in mem.Items.Where(x=>x.Pending).ToArray())Ack(item);
  Check(Get<Border>("Reader").Visibility==Visibility.Visible&&conversation.Children.OfType<Border>().Count()==mem.Items.Count,"acknowledged files remain in conversation");
  mem.Items.Clear();TrimPreviews();DrawCards();
  Check(Get<Border>("Reader").Visibility==Visibility.Collapsed,"empty conversation shrinks");
  Show();draft.Text="  \r\n  今天下午有空吗？";Check(B("Send").IsEnabled,"composer");
  QueueDraft();Check(items.Count==1&&items[0].Name=="文字"&&Encoding.UTF8.GetString(items[0].Bytes)=="今天下午有空吗？","UTF-8 draft");
 }
}
#endif
