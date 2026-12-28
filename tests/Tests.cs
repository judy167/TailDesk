#if TEST
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
partial class Desk {
 Entry Example(string name,string sample,string text,string deviceId="p1"){
  var file=Path.Combine(inbox,name);
  if(text!=null)File.WriteAllText(file,text,new UTF8Encoding(false));else File.Copy(Path.Combine(root,sample),file,true);
  var e=new Entry{In=true,Ok=true,When=DateTime.Now,File=file,Name=name,Device=DeviceName(deviceId),DeviceId=deviceId,Size=new FileInfo(file).Length};
  Record(e);return e;
 }
 System.Collections.Generic.List<Peer> DemoPeers(){
  return new System.Collections.Generic.List<Peer>{
   new Peer{ID="p3",HostName="Phone",OS="android",Online=true,TaildropTarget=1,TailscaleIPs=new[]{"100.64.0.12"}},
   new Peer{ID="p1",HostName="Studio-PC",OS="windows",Online=true,TaildropTarget=1,TailscaleIPs=new[]{"100.64.0.10"}},
   new Peer{ID="p2",HostName="iPhone",OS="iOS",Online=true,TaildropTarget=1,TailscaleIPs=new[]{"100.64.0.11"}}
  };
 }
 static System.Windows.Media.Brush DisplayedInk(Border tile){
  var body=(StackPanel)tile.Child;
  return ((DockPanel)body.Children[0]).Children.OfType<TextBlock>().Last().Foreground;
 }
 void TestColorMapping(){
  Check(new[]{localColors,DeviceColors("p1"),DeviceColors("p2"),DeviceColors("p3")}.Select(x=>x.Ink.ToString()).Distinct().Count()==4,"self and three peers have different inks");
  Check(DemoPeers().All(p=>SenderColors(new Entry{In=false,DeviceId=p.ID})==localColors),"outgoing color ignores destination");
  var old=mem;
  int slot=ColorSlot("p1");
  mem=Json().Deserialize<Memory>(Json().Serialize(old));
  Check(ColorSlot("p1")==slot&&ColorSlot("p2")!=slot,"device assignments survive restart");
  var all=Enumerable.Range(1,64).Select(n=>DeviceColors("p"+n)).Concat(new[]{localColors}).ToArray();
  Check(all.Select(x=>x.Ink.ToString()).Distinct().Count()==65&&all.Select(x=>x.Tint.ToString()).Distinct().Count()==65,"separate labels and fills for 64 peers plus self");
  mem=Json().Deserialize<Memory>(Json().Serialize(mem));
  colors.RemoveRange(8,colors.Count-8);
  Check(DeviceColors("p64").Tint.ToString()==all[63].Tint.ToString()&&DeviceColors("p1")==all[0],"added devices keep colors after reload");
  mem=old;
  Check(SenderColors(new Entry{In=true,Body="text",EntryId="p1-"+Guid.NewGuid().ToString("N")})==DeviceColors("p1"),"legacy text sender key");
  Check(SenderColors(new Entry{In=true,Device="Studio-PC"})==DeviceColors("p1"),"legacy file with unique peer name");
  Check(SenderColors(new Entry{In=true})==unknownColors,"missing sender stays neutral");
  var receipt=new Entry{In=true};
  var key=FileKey("demo.zip",42);
  MatchFileColor(key,"p2",null);
  MatchFileColor(key,null,receipt);
  Check(SenderColors(receipt)==DeviceColors("p2")&&receipt.DeviceId==null,"hint before file");
  MatchFileColor(key,"p3",null);
  Check(SenderColors(receipt)==unknownColors,"conflicting hints stay neutral");
  var direct=new Entry{In=true,DeviceId="p1"};
  var second=FileKey("other.zip",42);
  MatchFileColor(second,"p2",null);MatchFileColor(second,"p1",direct);
  Check(SenderColors(direct)==DeviceColors("p1")&&direct.ColorHint==null,"native sender takes priority");
  peers.Reverse();DrawPeers();CheckDeviceStrip();
  peers.Reverse();DrawPeers();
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
  Example("示例工具.exe",null,"demo","p3");
  var code=Example("站点.json",null,"{\r\n  \"city\": \"青岛\",\r\n  \"stop\": \"栈桥\",\r\n  \"time\": \"15:00\"\r\n}");
  var bundle=Path.Combine(root,"资料包.zip");
  using(var stream=File.Create(bundle))
  using(var zip=new System.IO.Compression.ZipArchive(stream,System.IO.Compression.ZipArchiveMode.Create)){
   zip.CreateEntry("相册/灯塔.png");zip.CreateEntry("地图.pdf");zip.CreateEntry("行程.txt");
  }
  RecordSent(Attachment(bundle),new Peer{ID="p2",OS="iOS",HostName="iPhone"},null);
  var package=mem.Items[0];
  Example("集合地点备忘.txt",null,"南门出口见，记得带上相机。","p3");
  Until(()=>running.Count==0);
  win.MaxHeight=1018;win.UpdateLayout();
  var tiles=conversation.Children.OfType<FileTile>().ToArray();
  Check(tiles.Length==5&&tiles[0].ActualWidth>tiles[1].ActualWidth+15&&tiles[0].ActualHeight>tiles[1].ActualHeight,"content determines file dimensions");
  Check(tiles.Select(t=>DisplayedInk(t).ToString()).Distinct().Count()==3&&tiles.All(t=>t.Background==System.Windows.Media.Brushes.White&&DisplayedInk(t)==SenderColors((Entry)t.Tag).Ink),"mixed device file colors");
  double left=0,right=0;
  for(int i=0;i<tiles.Length;i++){
   var pos=tiles[i].TranslatePoint(new Point(),conversation);
   if(i==0)left=right=pos.Y;
   bool onLeft=left<=right;
   Check(onLeft?Math.Abs(pos.X)<1:pos.X>100,"next file fills the shorter column with left tie break");
   Check(Math.Abs(pos.Y-Math.Min(left,right))<=1,"exact eight DIP vertical gap independent of neighbour");
   if(onLeft)left=pos.Y+tiles[i].ActualHeight+8;
   else right=pos.Y+tiles[i].ActualHeight+8;
  }
  Check(tiles[2].TranslatePoint(new Point(),conversation).Y<tiles[0].TranslatePoint(new Point(),conversation).Y+tiles[0].ActualHeight,"third file fills the first gap");
  Check(!((StackPanel)tiles[0].Child).Children.OfType<Button>().Any(b=>Equals(b.Content,"展开")),"no expand control on sent text files");
  Expand(sent);Check(!expanded.Contains(sent),"sent previews cannot expand");
  Check(previews[sent].Text==plan&&((StackPanel)tiles[0].Child).Children.OfType<TextBlock>().Any(x=>x.Text.Contains("车站集合")),"sent Markdown shows actual content");
  Check(previews[package].Text.Contains("地图.pdf")&&!previews[package].CopyText,"ZIP lists names without changing file copy");
  Check(previews[code].Text.Contains("青岛")&&!previews[code].CopyText,"code preview keeps file semantics");
  foreach(var tile in tiles){
   var rect=new Rect(tile.TranslatePoint(new Point(),conversation),tile.RenderSize);
   Check(rect.Left>=-1&&rect.Right<=conversation.ActualWidth+1,"file stays inside wall");
   foreach(var other in tiles.Where(x=>x!=tile))
    Check(!rect.IntersectsWith(new Rect(other.TranslatePoint(new Point(),conversation),other.RenderSize)),"no file overlap");
  }
  var savedPeers=peers;var savedSelection=selected;
  peers=DemoPeers();
  selected="p1";DrawPeers();TestColorMapping();win.UpdateLayout();
  Snapshot("11-mosaic",(FrameworkElement)win.Content);
  peers=savedPeers;selected=savedSelection;DrawPeers();
  File.WriteAllText(notes,"changed after sending");
  previews.Remove(sent);UpdateFileRow(sent);Until(()=>running.Count==0);
  Check(previews[sent].Missing&&previews[sent].Text==null,"changed file not shown as original");
  Check(!InConversation(sent)&&mem.Items.Contains(sent)&&!conversation.Children.OfType<FileTile>().Any(x=>x.Tag==sent),"missing original kept in history only");
  Until(()=>!checkingSources);
  int pending=mem.Items.Count(x=>x.Pending&&InConversation(x));
  string moved=code.File+".moved";
  File.Move(code.File,moved);File.Delete(package.File);
  CheckSources(false);Until(()=>!checkingSources);
  Check(!InConversation(package)&&!InConversation(code)&&mem.Items.Contains(code)&&mem.Items.Contains(package),"cached sent and received files removed from wall only");
  Check(mem.Items.Count(x=>x.Pending&&InConversation(x))==pending-1&&T("LogName").Text.Contains((pending-1)+" 个文件"),"missing receipt excluded from pending count");
  File.Move(moved,code.File);
  availableFiles.Clear();DrawCards();
  Check(!conversation.Children.OfType<FileTile>().Any(),"unverified file paths are not displayed on startup");
  CheckSources();Until(()=>!checkingSources&&running.Count==0);
  Check(InConversation(code)&&previews[code].Text.Contains("青岛"),"restored receipt returns on recheck");
  win.MaxHeight=826;
  mem.Items.Clear();TrimPreviews();DrawCards();
  var paper=Example("项目备忘.pdf","sample.pdf",null);
  var note=Example("会议.txt",null,"周四下午 3 点，在二楼会议室见。");
  string message="修改后的数据已经放进表格，麻烦帮我核对一下最后两列。";
  var arrived=Path.Combine(folder,"消息-01.txt");File.WriteAllText(arrived,message,new UTF8Encoding(false));
  var done=new Part{Name=Path.GetFileName(arrived),Received=new FileInfo(arrived).Length,DeclaredSize=-1,Started="event-text",Done=true,FinalPath=arrived,PartialPath="消息-01.txt.p1.partial"};
  var evt=new Notice{IncomingFiles=new[]{done}};Handle(evt);done.FinalPath=null;Handle(evt);
  Until(()=>archiving==0&&running.Count==0);
  Check(mem.Items.Count==3&&mem.Items[0].Ok&&previews[mem.Items[0]].Text==message,"text receive and deduplication");
  Check(mem.Items[0].DeviceId=="p1"&&mem.Items[0].Device=="Studio-PC","sender resolved from partial path");
  Until(()=>running.Count==0);
#if NO_DESKTOP_PDF
  Check(previews[paper].Image==null&&CanRead(paper),"PDF file usable without the desktop renderer");
#else
  Check(previews[paper].Image!=null,"OS PDF page");CheckStaticThumbnail(paper);
#endif
  Check(previews[note].CopyText&&DragPayload(note,previews[note]).GetText()=="周四下午 3 点，在二楼会议室见。","Unicode copy payload");
  Check(DragPayload(paper,previews[paper]).GetFileDropList()[0]==paper.File,"file clipboard payload");
  Check(win.Topmost,"receipt pin");
  win.UpdateLayout();Snapshot("02-cards",(FrameworkElement)win.Content);
  var files=conversation.Children.OfType<Border>().ToArray();
  var firstPos=files[0].TranslatePoint(new Point(),conversation);
  var secondPos=files[1].TranslatePoint(new Point(),conversation);
  var next=files[2].TranslatePoint(new Point(),conversation);
  Check(Math.Abs(firstPos.Y-secondPos.Y)<1&&secondPos.X>=firstPos.X+files[0].ActualWidth+7,"two columns of files");
  int shorter=files[0].DesiredSize.Height<=files[1].DesiredSize.Height?0:1;
  Check(Math.Abs(next.Y-firstPos.Y-files[shorter].DesiredSize.Height)<1&&next.X==(shorter==0?firstPos.X:secondPos.X),"next file starts immediately below shorter tile");
  Expand(note);win.UpdateLayout();
  var wide=conversation.Children.OfType<Border>().Single(b=>b.Tag==note);
  Check(wide.ActualWidth>=conversation.ActualWidth-1,"expanded preview spans both columns");
  Ack(note);Check(!note.Pending&&File.Exists(note.File)&&win.Topmost,"ack keeps file and pin");
  var compact=conversation.Children.OfType<FileTile>().Single(b=>b.Tag==note);
  CheckDetails(compact,"PC","Studio-PC");
  Check(((StackPanel)compact.Child).Children.OfType<TextBlock>().Any(x=>x.Text.Contains("周四下午")),"acknowledged file keeps a short excerpt");
  var pic=Example("封面.png","sample.png",null);
  var big=Example("长消息.txt",null,string.Concat(Enumerable.Repeat("请看附件中的第二页，周三前确认。",35)));
  Until(()=>running.Count==0);Check(previews[pic].Image!=null,"image");
  CheckStaticThumbnail(pic);
  Ack(pic);CheckStaticThumbnail(pic);
  Expand(pic);CheckStaticThumbnail(pic);
  Check(DragPayload(pic,previews[pic]).GetFileDropList()[0]==pic.File,"received thumbnail keeps its drag payload");
  Expand(big);win.UpdateLayout();Snapshot("long",(FrameworkElement)win.Content);
  for(int i=0;i<10;i++)Example("note"+i+".txt",null,"已收到第 "+i+" 组数据。");
  Until(()=>running.Count==0);win.UpdateLayout();
  Check(win.ActualHeight<=win.MaxHeight+1&&Get<ScrollViewer>("Flow").ScrollableHeight>0,"overflow");
  var scroll=Get<ScrollViewer>("Flow");
  var scrollbar=(System.Windows.Controls.Primitives.ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar",scroll);
  var grip=(System.Windows.Controls.Primitives.Thumb)scrollbar.Template.FindName("grip",scrollbar);
  Check(grip!=null&&grip.ActualHeight>0&&grip.ActualWidth>=9&&((Border)grip.Template.FindName("rail",grip)).Width<=3,"thin vertical thumb retains drag area");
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
