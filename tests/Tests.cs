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
  Example("使用说明.txt",null,"TailDesk 3.3.5 · Windows\r\n\r\n粘贴和多选\r\n选择文件后，点击确认加入输入框。继续输入消息后按回车发送。");
  Example("面板使用与实测.html",null,"<!doctype html><html lang=\"zh-CN\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>TailDesk</title></html>");
  Example("示例配置.json",null,"{\"Directory\":\"Downloads\",\"Items\":[{\"Name\":\"出行清单.pdf\",\"Size\":20338,\"Preview\":true,\"Time\":\"22:11\"}]}");
  Example("示例工具.exe",null,"demo");
  Example("示例清单.md",null,"# 文件清单\r\n\r\n- 旅行计划\r\n- 车站地图");
  Until(()=>running.Count==0);
  win.UpdateLayout();Snapshot("11-mosaic",(FrameworkElement)win.Content);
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
