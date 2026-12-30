#if TEST
using System;
using System.Text;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Diagnostics;
using System.IO.Compression;
using System.Linq;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Desk{
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr window);
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 void CheckReminder(){
  Check(hwnd!=IntPtr.Zero&&win.IsVisible&&win.Topmost&&!history,"visible pinned conversation");
  int style=GetWindowLong(hwnd,-20);
  Check((style&8)!=0&&(style&0x08000000)==0,"native topmost and clickable after reveal");
  Check(GetForegroundWindow()!=hwnd,"notification did not take foreground");
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out ScreenRect rect);
 void CheckDeviceStrip(){
  win.UpdateLayout();
  var strip=Get<ScrollViewer>("DeviceScroll");
  var buttons=S("Devices").Children.OfType<Button>().ToArray();
  var visible=peers.Where(ShowInStrip).ToArray();
  Check(buttons.Length==visible.Length&&strip.ScrollableWidth==0&&strip.ComputedHorizontalScrollBarVisibility!=Visibility.Visible,"three devices fit without scrolling");
  Check(buttons.Select(b=>b.Background.ToString()).Distinct().Count()==visible.Length,"distinct device colors");
  for(int i=0;i<buttons.Length;i++){
   var button=buttons[i];var peer=visible[i];Check(button.Tag as Peer==peer,"button identity follows filtering");
   var panel=(DockPanel)button.Content;
   Check(button.Background==DeviceColors(peer.ID).Tint&&button.BorderThickness.Left==0&&panel.Children.OfType<Border>().Count()==(selected==peer.ID?1:0),"selection preserves peer tint");
   if(peer.ID=="p2")Check(panel.Children.OfType<System.Windows.Shapes.Path>().Single().Fill==DeviceColors(peer.ID).Ink,"Apple mark uses device ink");
   double left=button.TranslatePoint(new Point(),strip).X;
   Check(left>=-1&&left+button.ActualWidth<=strip.ViewportWidth+1,"device fully visible");
   Check(button.ToolTip.ToString().Contains(peer.Name)&&System.Windows.Automation.AutomationProperties.GetName(button).Contains(peer.Name),"hostname available on hover and to screen readers");
   var dot=panel.Children.OfType<System.Windows.Shapes.Ellipse>().Single();
   Check((dot.Fill.ToString()=="#FFDA424B")==!peer.Online,"device status dot");
   if(peer.ID=="p1")Check(panel.Children.OfType<System.Windows.Shapes.Path>().Count()==1&&!panel.Children.OfType<TextBlock>().Any(),"desktop icon only");
   else if(peer.ID=="p2")Check(panel.Children.OfType<System.Windows.Shapes.Path>().Single().Tag as string=="apple","Apple device mark");
   else Check(panel.Children.OfType<TextBlock>().Single().Text=="安卓"&&panel.Children.Count==(selected==peer.ID?3:2),"phone platform only");
  }
 }
 void TestDisplayScaling(){
  // Use a transparent, non-activating window to exercise real monitor transitions.
  win.ShowActivated=false;win.Opacity=0;win.ShowInTaskbar=false;
  hwnd=new System.Windows.Interop.WindowInteropHelper(win).EnsureHandle();
  win.DpiChanged+=WindowDpiChanged;
  win.Show();
  foreach(var screen in System.Windows.Forms.Screen.AllScreens.OrderBy(x=>x.Primary)){
   var area=screen.WorkingArea;
   var center=new ScreenPoint{X=area.Left+area.Width/2,Y=area.Top+area.Height/2};
   uint dx,dy;
   Check(GetDpiForMonitor(MonitorFromPoint(center,1),0,out dx,out dy)==0,"monitor DPI");
   if(screen.Primary)Place();
   else SetWindowPos(hwnd,IntPtr.Zero,center.X-(int)(win.Width*dx/192),center.Y-60,0,0,0x15);
   var delay=Stopwatch.StartNew();Until(()=>delay.ElapsedMilliseconds>250);
   win.UpdateLayout();
   CheckDeviceStrip();
   ScreenRect rect;Check(GetWindowRect(hwnd,out rect),"native bounds");
   var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(win);
   string report=string.Format("Primary={0} monitor={1} window={2} WPF={3} left={4} top={5} pixels={6}x{7}",
    screen.Primary,dx,GetDpiForWindow(hwnd),dpi.PixelsPerInchX,rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top);
   File.AppendAllText(Path.Combine(root,"display.txt"),report+Environment.NewLine);
   Check(GetDpiForWindow(hwnd)==dx&&Math.Abs(dpi.PixelsPerInchX-dx)<0.1,"native scale "+report);
   Check(Math.Abs(rect.Right-rect.Left-win.Width*dx/96.0)<=1,"physical width "+report);
   if(screen.Primary)Check(Math.Abs(area.Right-rect.Right-4*dx/96.0)<=1&&Math.Abs(rect.Top-area.Top-5*dy/96.0)<=1,"work area anchor "+report);
  }
  win.Hide();win.Left=win.Top=-3500;win.Opacity=1;
 }
 void TestPaste(){
  items.Clear();draft.Clear();DrawQueue();
  var paths=new System.Collections.Specialized.StringCollection();
  var library=Path.Combine(root,"mixed");
  Directory.CreateDirectory(library);
  foreach(string name in new[]{"周会纪要.pdf","项目资料.xlsx","声音.wav","无扩展名","安装.exe","脚本.py","备份.zip","内容.verylongtype","数据.bin"}){
   string file=Path.Combine(library,name);File.WriteAllText(file,"测试内容");paths.Add(file);
  }
  paths.Add(library);
  var data=new DataObject();data.SetFileDropList(paths);data.SetText("not an extra message");
  Insert(data);Insert(data);
  Check(items.Count==paths.Count&&draft.Text==""&&items.Last().Folder,"arbitrary mixed files, no duplicate fallback");
  var mod=System.Windows.Input.ModifierKeys.Control;
  SelectItem(items[0],mod);SelectItem(items[2],mod);
  Check(marked.Count==2&&MarkedData().GetFileDropList()[1]==items[2].File,"copy nonadjacent items");
  SelectItem(items[5],System.Windows.Input.ModifierKeys.Shift);
  Check(marked.Count==4,"range selection");
  Check(win.FindName("SelectAll")==null,"no select-all step");
  RemoveItems(marked.ToArray());Check(items.Count==6&&File.Exists(paths[2]),"remove only marked, keep source");
  RemoveItems(items.ToArray());
  var text=new DataObject();text.SetText("https://example.com/notes");
  Insert(text);Check(T("LinkMark").Visibility==Visibility.Visible,"URL stays editable");
  var bitmap=new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.Combine(root,"sample.png")));
  var image=new DataObject();image.SetImage(bitmap);
  Check(Accepts(image),"bitmap recognized");Insert(image);
  Check(items.Count==1&&items[0].Shot&&items[0].TempDir!=null,"screenshot staged");
  SelectItem(items[0],mod);
  var copied=MarkedData();
  Check(copied.ContainsImage()&&copied.GetFileDropList().Count==1,"screenshot copies as image and file");
  ClearMarks();
  var png=new DataObject();png.SetData("PNG",new MemoryStream(File.ReadAllBytes(Path.Combine(root,"sample.png"))),false);
  Insert(png);Check(items.Count==2&&items[1].Shot,"raw PNG recognized");
  string shot=items[1].File;RemoveItems(new[]{items[1]});Check(!File.Exists(shot),"removed screenshot cleaned");
  var descriptors=new byte[4+592*3];descriptors[0]=3;
  var names=new[]{"行程表.xlsx","预算.pdf","..\\bad.exe"};
  for(int i=0;i<3;i++)Encoding.Unicode.GetBytes(names[i]).CopyTo(descriptors,4+592*i+72);
  ImportDescriptors(descriptors,true,(index,s,size)=>{var bytes=Encoding.UTF8.GetBytes("测试内容");s.Write(bytes,0,bytes.Length);});
  Check(items.Count==3&&items[1].Name==names[0]&&items[2].Name==names[1]&&temporary.Count==3,"virtual files and path safety");
  Add(new[]{library});
  Until(()=>items[0].Thumbnail!=null);win.UpdateLayout();
  Snapshot("07-paste",(FrameworkElement)win.Content);
  SelectItem(items[0],mod);SelectItem(items[2],mod);
  Snapshot("08-select",(FrameworkElement)win.Content);
  string sent=items[0].File;
  draft.Clear();SelectItem(items[0],mod);SelectItem(items[2],mod);
  Send();Until(()=>!busy&&!checking);
  Check(items.Count==0&&!File.Exists(sent)&&lastNote.StartsWith("已成功发送 4 项"),"all attachments sent despite partial selection "+lastNote);
  Check(mem.Items.Any(x=>x.Folder&&x.Ok&&!x.In&&x.Name=="mixed.zip")&&mem.Items.Any(x=>!x.In&&x.Ok&&x.File==null&&x.Name.EndsWith(".png")),"sent ZIP and screenshot retained in history");
  Check(!mem.Items.Any(x=>x.Body==null&&x.File==null&&InConversation(x)),"temporary files without an original stay out of conversation");
  RemoveItems(items.ToArray());draft.Clear();Check(temporary.Count==0,"temporary cleanup");
 }
 DataObject testFileCopy;
 void CheckFileCopy(Entry file){
  var tile=conversation.Children.OfType<FileTile>().Single(b=>b.Tag==file);
  var controls=((StackPanel)tile.Child).Children.OfType<UniformGrid>().Single();
  var button=controls.Children.OfType<Button>().Single(b=>Equals(b.Content,"复制"));
  string previous=testCopy,body=draft.Text,device=selected;
  int count=items.Count,records=mem.Items.Count;
  testFileCopy=null;
  button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(testFileCopy!=null&&testFileCopy.ContainsFileDropList()&&testFileCopy.GetFileDropList()[0]==file.File&&!testFileCopy.ContainsText(),"file copy provides only the file, including text documents");
  Check(testCopy==previous&&!busy&&draft.Text==body&&items.Count==count&&mem.Items.Count==records&&selected==device,"copy never sends or edits a draft");
  Insert(testFileCopy);
  Check(items.Count==count+1&&items.Last().File==file.File&&draft.Text==body&&!busy,"paste as attachment, not message");
  RemoveItems(new[]{items.Last()});
 }
 void CheckDetails(FileTile tile,string platform,string sender){
  win.UpdateLayout();
  var item=(Entry)tile.Tag;
  var body=(StackPanel)tile.Child;
  var line=(DockPanel)tile.SenderBadge.Parent;
  var size=line.Children.OfType<TextBlock>().Single();
  var badge=tile.SenderBadge;
  Check(size.Text.EndsWith(" KB")&&badge.ToolTip.ToString().Contains(sender),"file size and sender tooltip "+platform);
  int position=body.Children.IndexOf(line);
  var buttons=body.Children.OfType<UniformGrid>().SingleOrDefault();
  Check(position==body.Children.Count-(buttons==null?1:2),"details last, before file actions");
  Check(badge.TranslatePoint(new Point(badge.ActualWidth,0),line).X>=line.ActualWidth-1&&size.TranslatePoint(new Point(),line).X<1,"size left sender right");
  if(platform=="PC"){
   var icon=badge.Child as System.Windows.Shapes.Path;
   Check(icon!=null&&icon.Stroke==DisplayedInk(tile),"desktop icon and type share sender color");
  }else{
   var phone=badge.Child as TextBlock;
   Check(phone!=null&&phone.Text==platform&&phone.Foreground==DisplayedInk(tile),"mobile label and type share sender color");
  }
  if(!item.In){
   var locate=buttons.Children.OfType<Button>().Single(b=>Equals(b.Content,"定位"));
   Check(locate.Background.ToString()=="#FF2F2A2E"&&locate.Foreground==System.Windows.Media.Brushes.White,"locate matches receipt button");
  }
 }
 void CheckStaticThumbnail(Entry item){
  win.UpdateLayout();
  var tile=conversation.Children.OfType<FileTile>().Single(b=>b.Tag==item);
  var image=((StackPanel)tile.Child).Children.OfType<Image>().Single();
  var size=tile.RenderSize;
  var pos=tile.TranslatePoint(new Point(),conversation);
  bool wasOpen=expanded.Contains(item);
  image.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent});
  win.UpdateLayout();
  Check(image.Cursor==null&&image.ToolTip==null&&!tile.FullWidth,"thumbnail has no zoom affordance");
  Check(conversation.Children.Contains(tile)&&wasOpen==expanded.Contains(item)&&tile.RenderSize==size&&tile.TranslatePoint(new Point(),conversation)==pos,"thumbnail click preserves card geometry");
 }
 void CheckEditorBottom(){
  win.UpdateLayout();
  var editor=Get<Border>("EditorRim");
  var pane=S("SendPane");
  double bottom=editor.TranslatePoint(new Point(0,editor.ActualHeight),pane).Y;
  Check(win.FindName("Info")==null&&Math.Abs(pane.ActualHeight-bottom)<1,"no status row or reserved space below editor");
 }
 void TestProgress(Peer peer,Item file){
  var bar=Get<ProgressBar>("Progress");
  sendLabel="1/1  ·  "+peer.Name;
  StartProgress(file,peer);
  Check(!bar.IsIndeterminate&&bar.Value==0&&T("Percent").Text=="0%","stationary until bytes are reported");
  var update=new Part{ID="active",PeerID=peer.ID,Name=Uri.EscapeDataString(file.Name),Sent=6,Started=DateTime.UtcNow.ToString("o")};
  Handle(new Notice{OutgoingFiles=new[]{update}});
  Check(Math.Abs(bar.Value-50)<.01&&T("Percent").Text=="50%"&&bar.ToolTip.ToString().Contains(peer.Name),"escaped file name and independent labels");
  update.ID="another";update.Sent=11;Handle(new Notice{OutgoingFiles=new[]{update}});
  update.ID="active";update.Sent=2;Handle(new Notice{OutgoingFiles=new[]{update}});
  Check(bar.Value==50,"concurrent or older samples cannot advance or rewind the bar");
  ResetProgress();
  const long mb=1024*1024;
  var sample=new Item{Name="旅行素材 + 100%.zip",Size=100*mb,File=file.File};
  items[0]=current=sample;busy=true;B("Send").Content="\uE71A";draft.IsEnabled=false;DrawQueue();
  StartProgress(sample,peer);
  update.Name=Uri.EscapeDataString(sample.Name);update.Sent=40*mb;
  update.Started=DateTime.UtcNow.AddMinutes(-5).ToString("o");
  Check(!meter.Update(new[]{update},1),"old same-name transfer ignored");
  update.Started=DateTime.UtcNow.ToString("o");
  meter.Update(new[]{update},2);update.Sent=64*mb;meter.Update(new[]{update},4);PaintProgress();
  Check(meter.Speed(4)==12*mb&&meter.Speed(7)==0&&T("Speed").Text=="12 MB/s","recent byte delta, stalled rate");
  win.UpdateLayout();
  var indicator=(FrameworkElement)bar.Template.FindName("PART_Indicator",bar);
  Check(Math.Abs(indicator.ActualWidth/bar.ActualWidth-.64)<.01&&!bar.IsIndeterminate,"physical fill matches bytes");
  Check(T("Speed").TranslatePoint(new Point(T("Speed").ActualWidth,0),win).X>win.ActualWidth-40,"speed at right edge");
  Snapshot("09-progress",(FrameworkElement)win.Content);
  sendLabel="12/12  ·  A-very-long-destination-device-name";PaintProgress();
  win.UpdateLayout();
  CheckEditorBottom();
  Check(bar.TranslatePoint(new Point(0,bar.ActualHeight),Get<Border>("EditorRim")).Y<=0,"progress above editor");
  Check(bar.ActualWidth>80&&T("Speed").ActualWidth>=72&&T("Percent").ActualWidth>20,"long peer names leave space for stats");
  update.Sent=100*mb;meter.Update(new[]{update},5);PaintProgress();
  Check(bar.Value<100,"wait for CLI success");
  CompleteProgress();Check(bar.Value==100&&T("Percent").Text=="100%","confirmed completion");
  ResetProgress();Check(!progressTimer.IsEnabled&&bar.Visibility==Visibility.Collapsed,"timer stopped");
  items[0]=file;busy=false;current=null;lastNote="";B("Send").Content="\uE74A";draft.IsEnabled=true;DrawQueue();
 }
 void TestWatchProgress(){
  items.Clear();
  string path=Path.Combine(root,"素材 + 进度.bin");
  using(var file=File.Create(path))file.SetLength(1048576);
  Add(new[]{path});Send();
  Until(()=>!busy||T("Percent").Text=="75%");
  Check(busy&&T("Speed").Text.EndsWith("/s")&&Get<ProgressBar>("Progress").ToolTip.ToString().Contains("1/1"),"CLI progress via watch-ipn");
  File.WriteAllText(Path.Combine(root,"finish-progress"),"ok");
  Until(()=>!busy&&!checking);
  Check(items.Count==0&&lastNote.StartsWith("已成功发送"),"short file completion");
  CheckEditorBottom();
 }
 void TestFolderAccess(){
  var ui=Thread.CurrentThread.ManagedThreadId;
  var picker=RunPicker(()=>Thread.CurrentThread.ManagedThreadId!=ui&&Thread.CurrentThread.GetApartmentState()==ApartmentState.STA);
  Until(()=>picker.IsCompleted);Check(picker.Result,"native picker on a dedicated STA");
  var blocked=new ManualResetEventSlim();
  bool tick=false;
  var slow=FolderOperation(()=>{blocked.Wait(2500);return "late";},150);
  Ui(()=>tick=true);
  try{
   Until(()=>slow.IsCompleted);
   Check(tick&&slow.IsFaulted&&slow.Exception.InnerException is TimeoutException,"stalled directory does not block dispatcher");
  }finally{blocked.Set();}
  var missing=FolderOperation(()=>CheckInbox(Path.Combine(root,"missing-inbox")));
  Until(()=>missing.IsCompleted);Check(missing.IsFaulted&&missing.Exception.InnerException is IOException,"unavailable folder");
  var retry=FolderOperation(()=>ExplorerArgument(null,inbox));
  Until(()=>retry.IsCompleted);Check(retry.Result==Quote(inbox),"directory retry after timeout");
 }
 void TestLinks(){
  const string first="https://example.com/doc?a=1&b=2#top";
  const string second="www.example.org/地图_(东站)";
  const string body="车站地图："+first+"。\r\n备用地址（"+second+"）";
  var links=FindLinks(body);
  Check(links.Count==2&&links[0].Text==first&&links[1].Text==second&&links[1].Target.Scheme=="https","mixed Chinese URL boundaries");
  Check(SingleLink("example.com")&&SingleLink("HTTP://localhost:4567/a")&&SingleLink("https://[::1]/a")&&!SingleLink("报告.pdf"),"single URL and host");
  Check(FindLinks("file:///C:/a.exe javascript:alert(1) ftp://example.com user@example.com https://user@example.org").Count==0,"ignore non-web addresses and credentials");
  Check(FindLinks("https://example.com/a_(b)).").Single().Text=="https://example.com/a_(b)","balanced parentheses");
  Check(FindLinks("https://example.org/a,b,https://example.com/c").Count==2,"adjacent addresses");
  var original=mem.Items.ToArray();mem.Items.Clear();DrawCards();
  Hide();
  string previousDraft=draft.Text;draft.Text="未发草稿";
  Record(new Entry{In=true,Ok=true,Name="文字",Device="Studio-PC",DeviceId="p1",When=DateTime.Now,Body=body});
  CheckReminder();
  Check(draft.Text=="未发草稿","incoming text preserves draft");
  draft.Text=previousDraft;
  RecordSent(TextItem("收到，八点半见。"),new Peer{HostName="Studio-PC",ID="p1",OS="windows"},null);
  win.UpdateLayout();
  var rows=conversation.Children.OfType<Border>().ToArray();
  var panel=(StackPanel)rows[0].Child;
  var copy=((DockPanel)panel.Children[0]).Children.OfType<Button>().Single();
  Check(((DockPanel)panel.Children[0]).Children.OfType<TextBlock>().Single().Text==((Entry)rows[0].Tag).When.ToLocalTime().ToString("HH:mm"),"message header shows only time and copy");
  var box=panel.Children.OfType<RichTextBox>().Single();
  var paragraph=(Paragraph)box.Document.Blocks.FirstBlock;
  var urls=paragraph.Inlines.OfType<Hyperlink>().ToArray();
  Check(box.IsReadOnly&&urls.Length==2&&testOpen==null&&testCopy==null,"render without opening or copying");
  Snapshot("10-links",(FrameworkElement)win.Content);
  var run=(Run)urls[1].Inlines.FirstInline;
  Check(LinkAt(run).Text==second,"copy targets individual hyperlink");
  run.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){RoutedEvent=Mouse.PreviewMouseUpEvent});
  Check(testCopy==second&&testOpen==null,"right click copies one URL without opening");
  urls[1].RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
  Check(testOpen==links[1].Target.AbsoluteUri,"activate only clicked URL");
  copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(testCopy==body,"copy exact original whitespace and query");
  box.Selection.Select(urls[0].ContentStart,urls[0].ContentEnd);
  Check(SelectedText(box,body)==first,"copy partial rich selection");
  var plain=(StackPanel)rows[1].Child;
  ((DockPanel)plain.Children[0]).Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Check(testCopy=="收到，八点半见。","copy outgoing plain text");
  TogglePanel();
  Check(!win.IsVisible&&!win.Topmost,"hotkey dismisses alert");
  var file=Example("链接.txt",null,body);
  CheckReminder();
  Check(conversation.Children.OfType<Border>().Count()==3,"file reopens panel once");
  Until(()=>running.Count==0);
  Check(((StackPanel)conversation.Children.OfType<Border>().Last().Child).Children.OfType<RichTextBox>().Any(),"text file link preview");
  CheckFileCopy(file);
  Ack(file);
  mem.Items.Clear();mem.Items.AddRange(original);DrawCards();
 }
 void TestRelease(){
  TestLinks();
  TestFolderAccess();
  Check(SenderId(new Part{Name="test.a.png",PartialPath=@"C:\temp\test.a.png.n12345CNTRL.partial"})=="n12345CNTRL","Taildrop stable sender id");
  Check(SenderId(new Part{Name="test.a.png",PartialPath="test.a.png.partial"})==null&&SenderId(new Part{Name="test.a.png",PartialPath="test.png.p1.partial"})==null,"unattributed transfers never guessed");
  Check(CardTime(new Entry{In=true},"#70696D").ToolTip==null,"no reply action on unidentified sender");
  var now=DateTime.UtcNow;
  Track(null,new RenamedEventArgs(WatcherChangeTypes.Renamed,folder,"demo (1).jpg","demo.jpg.p1.partial"));
  Check(RenameHint("demo.jpg","demo (1).jpg",now)=="p1"&&RenameHint("demo.jpg","demo (1).jpg",now)==null,"exact rename hint consumed once");
  Track(null,new RenamedEventArgs(WatcherChangeTypes.Renamed,folder,"demo.jpg","demo.jpg.unlisted.partial"));
  Check(RenameHint("demo.jpg","demo.jpg",now)==null,"unknown sender never guessed from renamed file");
  TestPaste();
  items.Clear();draft.Clear();DrawQueue();lastNote="";
  Check(PeerUpdate("{\"PeerChangedPatch\":[{\"Online\":true}]}")&&!PeerUpdate("{\"PeerChangedPatch\":[{\"Endpoints\":[]}]}"),"event filter");
  StartBridge();
  var req=Task.Run(()=>CallLocal(new Map{{"name","devices"}}));Until(()=>req.IsCompleted);
  Check(req.Result.ContainsKey("devices"),"local bridge");
  string dir=Path.Combine(root,"示例资料");
  Directory.CreateDirectory(Path.Combine(dir,"空目录"));
  Directory.CreateDirectory(Path.Combine(dir,"附件"));
  File.WriteAllText(Path.Combine(dir,"附件","中文 演示.txt"),"测试内容",new UTF8Encoding(false));
  // Use fresh files because the PDF renderer may retain a read-only mapping.
  var savedPeers=peers;peers=DemoPeers();DrawPeers();
  var p=Example("行程备忘.pdf","sample.pdf",null,"p2");
  var t=Example("集合地点.txt",null,"我在东站南门等你。","p3");
  Until(()=>running.Count==0);
  Insert(DragPayload(p,previews[p]));Insert(DragPayload(t,previews[t]));
  var folders=new DataObject();folders.SetFileDropList(new System.Collections.Specialized.StringCollection{dir});
  Insert(folders);
  Check(items.Count==2&&items[1].Folder&&draft.Text==previews[t].Text,"drop and paste both types");
  Check(Get<WrapPanel>("Queue").Children.Count>=2,"attachment chips");
  mem.Items.RemoveAll(x=>!x.Pending);
  TrimPreviews();
  var desktop=new Peer{ID="p1",HostName="Studio-PC",OS="windows"};
  var sentFile=Path.Combine(root,"路线图.png");
  File.Copy(Path.Combine(root,"sample.png"),sentFile,true);
  RecordSent(Attachment(sentFile),desktop,null);
  var outgoingFile=mem.Items[0];
  Example("出行清单.pdf","sample.pdf",null);
  Record(new Entry{In=true,Ok=true,Name="文字",Device="Studio-PC",DeviceId="p1",When=DateTime.Now,Body="清单更新好了，明天几点出发？"});
  RecordSent(TextItem("八点半，车站见。"),desktop,null);
  Until(()=>running.Count==0);
  var bubbles=conversation.Children.OfType<Border>().Reverse().ToArray();
  Check(bubbles[0].HorizontalAlignment==HorizontalAlignment.Right&&bubbles[1].HorizontalAlignment==HorizontalAlignment.Left,"conversation alignment");
  Check(bubbles.Skip(2).All(b=>b.Background==System.Windows.Media.Brushes.White),"all files stay white");
  Check(bubbles[3].Tag==outgoingFile&&bubbles[0].Background==localColors.Tint&&DisplayedInk(bubbles[3])==localColors.Ink,"own text and files have a reserved ink");
  Check(bubbles[1].Background==DeviceColors("p1").Tint&&DisplayedInk(bubbles[2])==DeviceColors("p1").Ink,"incoming text and file label match sender");
  Check(DisplayedInk(bubbles[4])==DeviceColors("p3").Ink&&DisplayedInk(bubbles[5])==DeviceColors("p2").Ink,"files match other devices");
  foreach(var tile in bubbles.Skip(2)){
   var item=(Entry)tile.Tag;
   var head=(DockPanel)((StackPanel)tile.Child).Children[0];
   Check(head.Children.OfType<TextBlock>().Select(x=>x.Text).SequenceEqual(new[]{item.When.ToLocalTime().ToString("HH:mm"),Kind(item.Name)}),"only type and time on file cards");
  }
  var ambiguous=(FileTile)bubbles[5];
  string savedId=p.DeviceId,savedName=p.Device;
  p.DeviceId=p.Device=null;
  RefreshTints();CheckDetails(ambiguous,"未知","未记录");
  Check(DisplayedInk(ambiguous)==unknownColors.Ink,"no target-based guess");
  var token=FileKey(p.Name,p.Size);
  MatchFileColor(token,null,p);MatchFileColor(token,"p2",null);
  CheckDetails(ambiguous,"iOS","iPhone");
  Check(p.DeviceId==null&&DisplayedInk(ambiguous)==DeviceColors("p2").Ink,"late sender colors both labels without changing reply routing");
  MatchFileColor(token,"p1",null);CheckDetails(ambiguous,"未知","未记录");
  p.DeviceId=savedId;p.Device=savedName;RefreshTints();
  CheckDetails((FileTile)bubbles[5],"iOS","iPhone");
  CheckDetails((FileTile)bubbles[4],"安卓","Phone");
  CheckDetails((FileTile)bubbles[3],"PC","本机");
  CheckDetails((FileTile)bubbles[2],"PC","Studio-PC");
  CheckStaticThumbnail(outgoingFile);
  Check(outgoingFile.Device=="Studio-PC"&&!CanRead(outgoingFile)&&SameSource(outgoingFile),"outgoing file separated from inbox");
  selected="";ReplyTo(outgoingFile);Check(selected=="p1"&&draft.Text==previews[t].Text&&items.Count==2,"reply selects destination, preserves draft");
  // Let the image's initial DPI notification bubble to the real window
  // handler. A static inbox must retain its visual tree after layout.
  var cards=conversation;var original=cards.Children.OfType<Border>().First();
  win.UpdateLayout();
  var settled=Stopwatch.StartNew();
  Until(()=>settled.ElapsedMilliseconds>=300||cards.Children.OfType<Border>().First()!=original);
  Check(cards.Children.OfType<Border>().First()==original,"image preview must not rebuild an idle conversation");
  win.MaxHeight=1018;ToLatest();win.UpdateLayout();
  Snapshot("04-attachments",(FrameworkElement)win.Content);
  peers=savedPeers;DrawPeers();
  var originalDraft=draft.Text;var count=items.Count;
  Reuse(outgoingFile);Until(()=>items.Count==count+1);
  Check(!busy&&draft.Text==originalDraft&&items.Last().File==sentFile,"add original without sending");
  RemoveItems(new[]{items.Last()});
  win.MaxHeight=826;
  Hide();
  var ai=Task.Run(()=>CallLocal(new Map{{"name","send"},{"device","p1"},{"path",dir}}));Until(()=>ai.IsCompleted);
  Check((string)ai.Result["state"]=="sending","AI immediate send");
  var ticket=tickets.First();
  Until(()=>ticket.State!="sending");
  Check(ticket.State=="sent"&&items.Count==2&&draft.Text==previews[t].Text&&!win.IsVisible,"silent ZIP preserves user draft "+ticket.Detail);
  var read=Task.Run(()=>CallLocal(new Map{{"name","read_received"},{"id",t.EntryId}}));Until(()=>read.IsCompleted);
  Check((string)read.Result["preview"]==previews[t].Text,"AI reading");
  var invalid=Task.Run(()=>CallLocal(new Map{{"name","read_received"},{"id",Path.Combine(root,"Tests.cs")}}));Until(()=>invalid.IsCompleted);
  Check(invalid.Result.ContainsKey("error"),"arbitrary path rejected");
  items.Clear();draft.Text=" \r\n\t";QueueDraft();Check(items.Count==0&&!HasDraft(),"skip blank");
  Check(!Directory.EnumerateFileSystemEntries(Scratch()).Any(),"clean temporary ZIP");
  File.Copy(Path.Combine(root,"wire.zip"),Path.Combine(root,"saved.zip"),true);
  string browsePath=Path.Combine(root,"picker");
  string library=Path.Combine(browsePath,"资料库");
  Directory.CreateDirectory(Path.Combine(library,"示例资料"));
  File.WriteAllText(Path.Combine(library,"清单.txt"),"测试内容");
  var paths=new[]{Path.Combine(library,"示例资料"),Path.Combine(library,"清单.txt")};
  var pickerDevice=peers.First(x=>x.ID==selected);
  draft.Text="保留原来的草稿";
  Add(new[]{Path.Combine(root,"mixed","数据.bin")});
  int records=mem.Items.Count;
  AcceptPaths(paths.Select(TryAttachment).ToArray(),pickerDevice,true);
  Check(!busy&&items.Count==3&&items[1].Folder&&draft.Text=="保留原来的草稿"&&mem.Items.Count==records,"confirm adds to existing draft without sending");
  RemoveItems(items.ToArray());draft.Clear();
  AcceptPaths(paths.Select(TryAttachment).ToArray(),pickerDevice,false);
  Check(busy,"mixed native selection sends immediately");
  Until(()=>!busy&&!checking);
  Check(items.Count==0&&lastNote.StartsWith("已成功发送"),"picker mixed folder + file");
  File.Copy(Path.Combine(root,"saved.zip"),Path.Combine(root,"wire.zip"),true);
  var rx=new ProcessStartInfo(Path.Combine(root,"Test.exe"),"--rx-test"){UseShellExecute=false,WorkingDirectory=root,CreateNoWindow=true};
  Environment.SetEnvironmentVariable("TAILDESK_DIRECT","tx");
  rx.EnvironmentVariables["TAILDESK_DIRECT"]="rx";
  cancel=false;Load(ReadState());selected="p2";DrawQueue();
  var state=ReadState();state.Self.UserID++;
  Check(Trusted(state,"127.0.0.1","127.0.0.2")==null,"different owner refused");
  Check(!TailAddress("0.0.0.0")&&!TailAddress("192.168.0.1"),"no LAN listener");
  using(var test=Process.Start(rx)){
   Until(()=>File.Exists(Path.Combine(root,"ready"))||test.HasExited);
   Check(!test.HasExited,"receiver ready");
   var message=TextItem("  https://example.com/test?q=123");
   var device=peers.First();
   var twice=Task.Run(()=>Transfer(message,device)??Transfer(message,device));
   Until(()=>twice.IsCompleted);Check(twice.Result==null,"direct message and dedup "+twice.Result);
   var mixed=Task.Run(()=>CallLocal(new Map{{"name","send"},{"device","p2"},{"text","  \n  你好 🌲\r\n  第二行 "},{"path",dir}}));
   Until(()=>mixed.IsCompleted&&apiWorker==null);
   Check(mixed.Result.ContainsKey("job")&&tickets.First().State=="sent"&&!win.IsVisible,"silent mixed send "+tickets.First().Detail);
   var sent=mem.Items.First(x=>!x.In&&x.Body!=null);
   Check(!sent.Pending&&sent.Body=="你好 🌲\r\n  第二行 ","silent delivered text in conversation");
   var privateRead=Task.Run(()=>CallLocal(new Map{{"name","read_received"},{"id",sent.EntryId}}));Until(()=>privateRead.IsCompleted);
   Check(privateRead.Result.ContainsKey("error"),"outgoing messages excluded from received API");
   Show();draft.Text=" \r\n  正文与文件一起发送";
   Add(new[]{Path.Combine(dir,"附件","中文 演示.txt"),Path.Combine(root,"mixed","数据.bin")});
   SelectItem(items[1],System.Windows.Input.ModifierKeys.Control);
   Check(marked.Count==1&&items.Count==2,"partially marked mixed batch");
   Check(!ComposerEnter(System.Windows.Input.ModifierKeys.Shift)&&!busy,"shift enter stays in draft");
   Check(ComposerEnter(System.Windows.Input.ModifierKeys.None)&&busy,"enter sends");Until(()=>!busy&&!checking);
   Check(lastNote.StartsWith("已成功发送 3 项")&&items.Count==0&&draft.Text=="","mixed UI batch "+lastNote);
   Until(()=>test.HasExited);
   Check(test.ExitCode==0,"Windows receive process");
   Check(mem.Items.Count(x=>!x.In&&x.Body=="正文与文件一起发送")==1&&mem.Items.Count(x=>x.In&&x.Body=="已收到，回程见！")==1,"Windows two-way delivery");
   var rows=conversation.Children.OfType<Border>().Where(b=>((Entry)b.Tag).Body!=null).ToArray();
   Check(rows.Any(b=>b.HorizontalAlignment==HorizontalAlignment.Right)&&rows.Any(b=>b.HorizontalAlignment==HorizontalAlignment.Left),"visible two-way conversation");
   Until(()=>lastNote=="");
  }
  draft.Text="  offline";Send();Until(()=>!busy&&!checking);
  Check(draft.Text=="offline"&&items.Count==0&&lastNote.Contains("文字未送达"),"unavailable peer retains draft without TXT");
  Check(!mem.Items.Any(x=>x.Body=="offline"),"failed text excluded from conversation");
 }
 void ReceiveTest(){
  folder=Path.Combine(root,"rx-inbox");inbox=Path.Combine(root,"rx-files");
  Directory.CreateDirectory(folder);Directory.CreateDirectory(inbox);
  ObserveFolder();cli=Path.Combine(root,"Mock.exe");
  Load(ReadState());
  win.WindowStartupLocation=WindowStartupLocation.Manual;win.Top=-5000;win.Left=-5000;win.ShowActivated=false;win.ShowInTaskbar=false;
  hwnd=new System.Windows.Interop.WindowInteropHelper(win).EnsureHandle();
  ToolWindow(hwnd);
  Check(!win.IsVisible,"receiver starts hidden");
  var session=new Thread(Watch){IsBackground=true};session.Start();
  Check(listener!=null,"message listener");File.WriteAllText(Path.Combine(root,"ready"),"ok");
  try{Until(()=>mem.Items.Count>=4);}catch{throw new Exception("receive timed out: "+string.Join(",",mem.Items.Select(x=>x.Name)));}
  CheckReminder();
  var text=mem.Items.Where(x=>x.Body!=null).ToArray();
  Check(text.Length==3&&text[2].Body=="https://example.com/test?q=123"&&text[1].Body=="你好 🌲\r\n  第二行 "&&text[0].Body=="正文与文件一起发送","exact text and URL order");
  Check(text.All(x=>!x.Pending&&x.File==null)&&Directory.GetFiles(inbox).Length==1&&Directory.GetDirectories(inbox).Length==0,"no text files or categories");
  var result=Json().Serialize(HandleRequest(new Request{name="read_received",id=text[1].EntryId}));
  Check(result.Contains("第二行"),"AI reads message");
  Until(()=>running.Count==0);
  Check(conversation.Children.OfType<Border>().Count(b=>((Entry)b.Tag).Body!=null&&((StackPanel)b.Child).Children.OfType<TextBoxBase>().Any()&&((StackPanel)b.Child).Children.Count==2)==3,"selectable text rows with header copy");
  Check(conversation.Children.OfType<Border>().Any(b=>((StackPanel)b.Child).Children.OfType<RichTextBox>().Any()),"received URL is clickable");
  var e=mem.Items.First(x=>x.File!=null);Check(Kind(e.Name)=="压缩包"&&File.Exists(e.File)&&win.Topmost,"receive zip");
  Until(()=>e.ColorHint=="p1");
  Check(e.DeviceId==null&&e.Device==null&&SenderColors(e)==DeviceColors("p1"),"Windows color hint without Taildrop sender is visual only");
  Check(mem.Items.Count==4&&DisplayedInk(conversation.Children.OfType<FileTile>().Single())==DeviceColors("p1").Ink,"file matches text and device without another message");
  using(var f=File.OpenRead(e.File))using(var zip=new ZipArchive(f,ZipArchiveMode.Read)){
   Check(zip.GetEntry("示例资料/空目录/")!=null,"empty folder");
   using(var reader=new StreamReader(zip.GetEntry("示例资料/附件/中文 演示.txt").Open()))Check(reader.ReadToEnd()=="测试内容","exact zip contents");
  }
  Insert(DragPayload(e,previews[e]));Check(items.Count==1&&items[0].File==e.File,"Windows forward");
  Snapshot("06-receiver",(FrameworkElement)win.Content);
  RemoveItems(items.ToArray());selected="p1";draft.Text="已收到，回程见！";
  Send();Until(()=>!busy&&!checking);
  Check(mem.Items.Any(x=>!x.In&&x.Body=="已收到，回程见！"),"reply visible on receiver");
  Shutdown();session.Join(600);win.Close();
 }
}
#endif
