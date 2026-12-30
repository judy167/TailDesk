using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using Path=System.IO.Path;
using P=System.Diagnostics.Process;

class Peer {
 public long UserID; public string ID,HostName,DNSName,OS;
 public string[] TailscaleIPs;
 public bool Online;
 public int TaildropTarget;
 public string Name {get{return string.IsNullOrWhiteSpace(HostName)?(DNSName??IP).Split('.')[0]:HostName;}}
 public string IP {get{return (TailscaleIPs??new string[0]).FirstOrDefault(a=>a.Contains("."))??"";}}
 public bool Ready {get{return Online && TaildropTarget==1 && IP!="";}}
}
class State { public string BackendState; public Peer Self; public Dictionary<string,Peer> Peer; }
class Part { public string ID,Name,PartialPath,FinalPath,Started,PeerID; public long Sent,DeclaredSize,Received; public bool Done,Finished; }
class Notice { public Part[] IncomingFiles,OutgoingFiles; }
class Entry {public string Name,File,Device,DeviceId,ColorHint,SenderName,SenderOS,Message,EntryId,Body; public DateTime When; public bool In,Ok,Pending,Folder; public long Size;}
class Item {
 public Guid Token;
 public string Name,File,TempDir;
 public bool Folder;
 public DateTime? Captured;
 public bool Shot {get{return Captured.HasValue;}}
 public byte[] Bytes;
 public long Size;
 public ImageSource Thumbnail;
}
class Memory {
 public string Directory;
 public List<Entry> Items=new List<Entry>();
 public Dictionary<string,int> DeviceColors=new Dictionary<string,int>();
}
partial class Desk {
 static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
 static string cli=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Tailscale","tailscale.exe");
 static readonly string store=File.Exists(Path.Combine(root,"TailDesk.local.json"))?Path.Combine(root,"TailDesk.local.json"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TailDesk","TailDesk.local.json");
 static string folder=Environment.ExpandEnvironmentVariables(Convert.ToString(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders","{374DE290-123F-4565-9164-39C4925E467B}", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"))));
 static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=32000000};}
 static Mutex mutex;
 static bool testing=false;
 static Application app;
 Window win;

 Memory mem=new Memory();
 List<Item> items=new List<Item>();
 List<Peer> peers=new List<Peer>();
 Dictionary<string,DateTime> seen=new Dictionary<string,DateTime>();
 DispatcherTimer refresh=new DispatcherTimer();
 string selected="",lastPeers="",lastNote="";
 bool busy,stopping,checking,watching,history,ready,initial=true;
 volatile bool cancel;
 volatile bool exit;

 P observer,transfer;
 readonly object sync=new object();
 Item current;
 Peer destination;
 string sendLabel;

 [STAThread] public static int Main(string[] args) {
  if(args.Contains("--mcp")||args.Contains("--api"))return ApiClient(args.Contains("--mcp"));
#if TEST
  testing=args.Contains("--test")||args.Contains("--rx-test");
  if(testing)AppDomain.CurrentDomain.UnhandledException+=(sender,e)=>{
   File.WriteAllText(Path.Combine(root,args.Contains("--rx-test")?"rx-crash-error.txt":"crash-error.txt"),e.ExceptionObject.ToString());
  };
#endif
  bool first;
  mutex=new Mutex(true,"Local\\TailDesk_CN_v1"+(testing?(args.Contains("--rx-test")?"RxTest":"Test"):""),out first);
  if(!first)return 0;
  try{
   app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher)); var d=new Desk();
   d.Init();
#if TEST
   if(testing){
    // Pump and close WPF just as in the desktop process, including queued COM cleanup.
    Exception failure=null;
    app.Dispatcher.BeginInvoke(new Action(()=>{
     try{if(args.Contains("--rx-test"))d.ReceiveTest();else d.Test();}
     catch(Exception ex){failure=ex;}
     finally{d.Shutdown();app.Shutdown();}
    }));
    app.Run();
    if(failure!=null)throw new Exception("Integration test failed",failure);
    GC.Collect();GC.WaitForPendingFinalizers();
    return 0;
   }
#endif
   d.Run();
   app.Run();
   return 0;
  }catch(Exception ex){if(testing)File.WriteAllText(Path.Combine(root,args.Contains("--rx-test")?"receiver-error.txt":"error.txt"),ex.ToString());else MessageBox.Show(ex.GetBaseException().Message,"TailDesk 启动失败");return 1;}
  finally{mutex.ReleaseMutex();mutex.Dispose();}
 }
 T Get<T>(string key) where T:class{return (T)win.FindName(key);}
 Button B(string key){return Get<Button>(key);}
 TextBlock T(string key){return Get<TextBlock>(key);}
 StackPanel S(string key){return Get<StackPanel>(key);}
 static Brush Color(string code){return (Brush)new BrushConverter().ConvertFromString(code);}
 static Thickness Gap(double l,double t,double r,double b){return new Thickness(l,t,r,b);}
 static Visibility Vis(bool b){return b?Visibility.Visible:Visibility.Collapsed;}
 static TextBlock Label(string txt,double size,string color,bool bold=false){
  return new TextBlock{Text=txt,FontSize=size,Foreground=Color(color),FontWeight=bold?FontWeights.DemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
 }
 static TextBlock Glyph(string code,double size,string color){var t=Label(code,size,color);t.FontFamily=new FontFamily("Segoe MDL2 Assets");t.HorizontalAlignment=HorizontalAlignment.Center;return t;}
 static Border Icon(string sym,string ink,string bg,double size=36){
  return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(9),Background=Color(bg),VerticalAlignment=VerticalAlignment.Center,Child=Glyph(sym,18,ink),Margin=Gap(0,0,11,0)};
 }
 void Ui(Action a){if(!exit)win.Dispatcher.BeginInvoke(a);}
 void Click(string id,Action a){B(id).Click+=(s,e)=>a();}
 void Init(){
  using(var stream=typeof(Desk).Assembly.GetManifestResourceStream("Main.xaml"))win=(Window)XamlReader.Load(stream);
  using(var stream=typeof(Desk).Assembly.GetManifestResourceStream("app.ico"))win.Icon=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
  if(!testing && File.Exists(store)){
   try{mem=Json().Deserialize<Memory>(File.ReadAllText(store))??new Memory();if(mem.Items==null)mem.Items=new List<Entry>();}
   catch{mem=new Memory();Note("本地记录读取失败");}
  }
  if(mem.DeviceColors==null)mem.DeviceColors=new Dictionary<string,int>();
  draft=Get<TextBox>("Draft");
  if(!testing){
   if(!string.IsNullOrEmpty(mem.Directory)&&Path.IsPathRooted(mem.Directory))inbox=mem.Directory;
   else inbox=Path.Combine(folder,"TailDesk");
   UpdateFolderTip();
  }
  InitComposer();
  InitConversation();
  Click("Pin",Hide);Click("Folder",()=>{if(string.IsNullOrEmpty(mem.Directory))ChooseInbox();else Explore(null);});
  B("Folder").PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;ChooseInbox();};

  Click("Compose",()=>Tab(false));Click("Log",()=>Tab(!history));
  var scroll=Get<ScrollViewer>("DeviceScroll");scroll.PreviewMouseWheel+=(s,e)=>{scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset-e.Delta);e.Handled=true;};
  Click("Clean",()=>{if(!Equals(B("Clean").Content,"确认清空")){B("Clean").Content="确认清空";return;}mem.Items.RemoveAll(x=>!x.Pending);TrimPreviews();conversation.Children.Clear();B("Clean").Content="清空记录";Save();DrawLog();});
  Click("Pick",Pick);
  Click("Send",()=>{if(busy)Stop();else Send();});
  win.PreviewDragOver+=(s,e)=>{bool ok=Accepts(e.Data);e.Effects=ok?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;if(ok){if(history)Tab(false);Drag(true);}};
  win.DragLeave+=(s,e)=>Drag(false);
  win.PreviewDrop+=(s,e)=>{Drag(false);e.Handled=true;try{Insert(e.Data);}catch{Note("无法读取拖入的内容");}};
  win.PreviewKeyDown+=(s,e)=>{
   if(!busy&&!history&&AttachmentKey(e)){e.Handled=true;return;}
   if(e.Key==Key.Escape){e.Handled=true;if(history)Tab(false);else Hide();return;}
   if(busy)return;
   if(e.Key==Key.Enter&&draft.IsKeyboardFocusWithin){
    e.Handled=ComposerEnter(Keyboard.Modifiers);return;
   }
   if(Keyboard.Modifiers!=ModifierKeys.Control)return;
   if(e.Key==Key.O){e.Handled=true;Pick();}
   if(e.Key==Key.V){e.Handled=true;PasteClipboard(false);}
  };
  win.Closing+=(s,e)=>{if(!exit&&!testing){e.Cancel=true;Hide();}};
  Toggle();DrawQueue();
 }
 void Run(){
  app.SessionEnding+=(s,e)=>Shutdown();app.Exit+=(s,e)=>Shutdown();
  Hook();ObserveFolder();WatchSources();
  lastPoll=DateTime.UtcNow;refresh.Interval=TimeSpan.FromMinutes(2);refresh.Tick+=(s,e)=>Refresh();refresh.Start();Refresh();
  StartBridge();
  var th=new Thread(Watch);th.IsBackground=true;th.Start();
 }
 void Quit(){
  if(archiving>0){Note("正在整理收件，请稍后再退出");return;}
  if(busy){Note("请先停止发送再退出");return;}
  Shutdown();app.Shutdown();
 }
 static void End(P p){try{if(p!=null&&!p.HasExited)p.Kill();}catch{}}
 void Shutdown(){
  if(exit)return;exit=true;refresh.Stop();sourceTimer.Stop();StopBridge();CloseListener();lock(sync){End(observer);End(transfer);if(outbound!=null)outbound.Close();}
  if(hot)UnregisterHotKey(hwnd,KeyId);if(downloads!=null)downloads.Dispose();
  foreach(var item in temporary.ToArray())ReleaseTemp(item,true);
 }
 bool Save(){
  if(testing)return true;
  try{Directory.CreateDirectory(Path.GetDirectoryName(store));string temp=store+".tmp";File.WriteAllText(temp,Json().Serialize(mem),Encoding.UTF8);if(File.Exists(store))File.Replace(temp,store,null);else File.Move(temp,store);return true;}
  catch{Note("本地记录未保存，请检查助手目录写入权限");return false;}
 }
 static P Proc(string args,bool input=false){
  return new P{StartInfo=new ProcessStartInfo(cli,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=input,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=root}};
 }
 static State ReadState(){
  using(var p=Proc("status --json")){
   p.Start();p.BeginErrorReadLine();var output=p.StandardOutput.ReadToEndAsync();
   if(!p.WaitForExit(8000)){End(p);throw new Exception("Tailscale 未响应");}
   return Json().Deserialize<State>(output.Result);
  }
 }
 async void Refresh(){
  if(exit)return;if(checking){refreshAgain=true;return;}checking=true;lastPoll=DateTime.UtcNow;
  try{State state=await Task.Run(()=>ReadState());Load(state);}
  catch{Load(null);}
  finally{checking=false;if(refreshAgain){refreshAgain=false;Soon();}}
 }
 void Load(State state){
  ready=state!=null&&state.BackendState=="Running"&&state.Self!=null;
  Toggle();
  if(ready&&!string.IsNullOrWhiteSpace(state.Self.Name))localName=state.Self.Name;
  peers=ready&&state.Peer!=null?state.Peer.Values.Where(p=>p.ID!=null&&p.ID!=state.Self.ID).OrderByDescending(p=>p.Ready).ThenByDescending(p=>p.Online).ThenBy(p=>p.Name).ToList():new List<Peer>();
  int assigned=mem.DeviceColors.Count;
  foreach(var p in peers.OrderBy(x=>x.ID,StringComparer.Ordinal))ColorSlot(p.ID);
  if(mem.DeviceColors.Count!=assigned&&mem.Items.Count>0)Save();
  ResolveDevices();
  Listen(state);
  if(!busy&&!peers.Any(p=>p.ID==selected&&p.Ready))selected="";
  if(!busy&&initial&&selected==""&&peers.Count(p=>p.Ready)==1)selected=peers.First(p=>p.Ready).ID;
  if(ready)initial=false;
  var hash=localName+string.Join("|",peers.Select(p=>p.ID+p.Name+p.OS+p.IP+p.Online+p.TaildropTarget))+ready+selected+busy;
  if(lastPeers!=hash){DrawPeers();RefreshTints();lastPeers=hash;}
  if(!busy)Footer();
 }
 static string Size(long n){
  double x=Math.Max(0,n);string[] units={"B","KB","MB","GB","TB"};int i=0;while(x>=1024&&i<4){i++;x/=1024;}
  return x.ToString(i==0?"0":"0.#")+" "+units[i];
 }
 Border Row(string title,string sub,string glyph,string fg,string bg,string action,string tip,Action click,bool enabled){
  var panel=new DockPanel();
  panel.Children.Add(Icon(glyph,fg,bg,34));
  if(click!=null){
   var b=new Button{Content=action,ToolTip=tip,VerticalAlignment=VerticalAlignment.Center,Padding=Gap(9,5,9,5),FontSize=13,Foreground=Color("#605759"),IsEnabled=enabled,Margin=Gap(8,0,0,0)};
   if(action=="定位"){b.Background=Color("#2F2A2E");b.Foreground=Brushes.White;}
   b.Click+=(s,e)=>click();DockPanel.SetDock(b,Dock.Right);panel.Children.Add(b);
  }
  var center=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
  var name=Label(title,14,"#252225",true);name.SetResourceReference(TextBlock.ForegroundProperty,SenderKey);name.ToolTip=title;center.Children.Add(name);
  var info=Label(sub,12,"#655D62");info.Margin=Gap(0,3,0,0);info.ToolTip=sub;center.Children.Add(info);panel.Children.Add(center);
  return new Border{BorderThickness=Gap(0,0,0,1),BorderBrush=Color("#160F0910"),Padding=Gap(1,8,2,8),Child=panel};
 }
 static string Quote(string s){if(s.Contains("\""))throw new ArgumentException();return "\""+s+"\"";}
 bool openingFolder;
 static string ExplorerArgument(string file,string destination){
  if(file==null){
   Directory.CreateDirectory(destination);
   return Quote(CheckInbox(destination));
  }
  if(File.Exists(file))return "/select,"+Quote(file);
  if(Directory.Exists(file))return Quote(file);
  throw new FileNotFoundException();
 }
 async void Explore(string file){
  if(choosingInbox){Note("收件目录选择窗口已打开，可按 Alt + Tab 切换");return;}
  if(openingFolder)return;
  openingFolder=true;
  string destination=inbox;
  try{
   var check=FolderOperation(()=>ExplorerArgument(file,destination));
   const string waiting="正在访问目录…";
   if(await Task.WhenAny(check,Task.Delay(450))!=check&&!exit&&!busy&&destination==inbox)Note(waiting);
   var arg=await check;
   if(!exit&&lastNote==waiting){lastNote="";Footer();}
   if(exit||choosingInbox||destination!=inbox)return;
   await FolderOperation(()=>{
    using(P.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),arg){UseShellExecute=false})){}
    return true;
   });
  }catch(TimeoutException){if(destination==inbox)Note("目录响应超时，右键文件夹图标可更换收件目录");}
  catch{if(destination==inbox)Note(file==null?"目录无法打开，右键文件夹图标可更换收件目录":"找不到文件或目录");}
  finally{openingFolder=false;}
 }
 static string Arguments(Item it,Peer peer){
  System.Net.IPAddress addr;
  if(!System.Net.IPAddress.TryParse(peer.IP,out addr)||addr.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork)throw new Exception("设备地址不可用");
  return "file cp "+(it.File==null?"--name="+Quote(it.Name)+" -":Quote(it.File))+" "+addr.ToString()+":";
 }
 void Stop(){cancel=true;stopping=true;ResetProgress();B("Send").IsEnabled=false;Note("正在停止…");lock(sync){End(transfer);if(outbound!=null)outbound.Close();}}
 string Copy(Item it,Peer peer){
  try{
   if(it.File!=null){
    var source=new FileInfo(it.File);
    if(!source.Exists)return "找不到源文件";
    it.Size=source.Length;
   }
   using(var p=Proc(Arguments(it,peer),it.Bytes!=null)){
    // Start after compression, using the actual wire name (ZIP or mobile TXT).
    if(win!=null)OnUi(()=>{if(!cancel&&!exit&&current!=null)StartProgress(it,peer);return true;});
    lock(sync){if(cancel||exit)return "已取消";p.Start();transfer=p;}
    try{
     var err=p.StandardError.ReadToEndAsync();p.BeginOutputReadLine();
     if(it.Bytes!=null){p.StandardInput.BaseStream.Write(it.Bytes,0,it.Bytes.Length);p.StandardInput.Close();}
     p.WaitForExit();
     if(p.ExitCode==0)return null;
     if(cancel)return "已取消";
     var reason=err.Result.Trim().Split('\n').Last().Trim();
     return reason==""?"发送失败":reason.Substring(0,Math.Min(280,reason.Length));
    }finally{lock(sync){transfer=null;}End(p);}
   }
  }catch(Exception ex){return cancel?"已取消":ex.GetBaseException().Message;}
 }
 bool ComposerEnter(ModifierKeys modifiers){
  if((modifiers&ModifierKeys.Shift)!=0)return false;
  if(B("Send").IsEnabled)Send();
  return true;
 }
 async void Send(){await SendBatch();}
 async Task SendBatch(){
  if(busy||(!HasDraft()&&items.Count==0))return;
  destination=peers.FirstOrDefault(p=>p.Ready&&p.ID==selected);if(destination==null)return;
  try{QueueDraft();}catch(EncoderFallbackException){Note("文字包含无效字符，请检查后重试");return;}
  marked.Clear();anchor=null;
  var batch=items.ToArray();
  noteVersion++;busy=true;cancel=false;stopping=false;lastNote="";
  B("Send").Content="\uE71A";B("Send").ToolTip="停止发送";B("Pick").IsEnabled=draft.IsEnabled=false;
  ResetProgress();
  int ok=0,bad=0,total=batch.Length;string error="";
  DrawQueue();Note("正在核对接收设备…");
  try{
   var check=await Task.Run(()=>ReadState());
   if(check==null||check.BackendState!="Running"||check.Peer==null||!check.Peer.Values.Any(x=>x.ID==destination.ID&&x.IP==destination.IP&&x.Ready)){lastNote="设备已离线或地址有变，请重新选择后再试";return;}
   foreach(var it in batch){
    if(cancel||exit)break;
    current=it;ResetProgress();
    sendLabel=(ok+bad+1)+"/"+total+"  ·  "+destination.Name;
    Note((it.Folder?"正在压缩 ":"正在发送 ")+sendLabel);DrawQueue();
    string result=await Task.Run(()=>Transfer(it,destination));
    if(exit)return;
    if(result==null){items.Remove(it);marked.Remove(it);ReleaseTemp(it,false);ok++;}else if(!cancel){bad++;error=result;}
    RecordSent(it,destination,result);
    current=null;
   }
   lastNote=cancel?"已停止，已发送 "+ok+" 项":(bad>0?"失败 "+bad+" 项 · "+error:"已成功发送 "+ok+" 项到 "+destination.Name);
   if(!cancel&&bad==0){CompleteProgress();ClearSuccess(lastNote);}
  }catch(Exception ex){lastNote="发送失败  ·  "+ex.GetBaseException().Message;}
  finally{
   if(meter!=null&&!meter.Complete)ResetProgress();
   stopping=false;current=null;destination=null;
   var unsent=items.FirstOrDefault(x=>x.Bytes!=null);
   if(unsent!=null){
    items.Remove(unsent);retryText=unsent;draft.Text=Encoding.UTF8.GetString(unsent.Bytes);draft.CaretIndex=draft.Text.Length;
   }
   busy=false;B("Pick").IsEnabled=draft.IsEnabled=true;B("Send").Content="\uE74A";DrawQueue();DrawPeers();Refresh();
   if(win.IsActive&&!history&&marked.Count==0)draft.Focus();
  }
 }

 bool refreshAgain,scheduled;
 DateTime lastPoll=DateTime.MinValue;
 async void Soon(){
  if(exit||scheduled||testing)return;
  scheduled=true;
  await Task.Delay((int)Math.Max(320,1800-(DateTime.UtcNow-lastPoll).TotalMilliseconds));
  scheduled=false;if(exit)return;
  lastPoll=DateTime.UtcNow;Refresh();
 }
 static bool PeerUpdate(string block){
  return block.Contains("\"PeersChanged\"")||block.Contains("\"PeersRemoved\"")||
   (block.Contains("\"PeerChangedPatch\"")&&(block.Contains("\"Online\"")||block.Contains("\"online\"")))||
   block.Contains("\"SelfChange\"")||block.Contains("\"InitialStatus\"")||
   (block.Contains("\"State\":")&&!block.Contains("\"State\": null"));
 }
 void Watch(){
  while(!exit){
   try{
    using(var p=Proc("debug watch-ipn --initial-outgoing-files --peer-patches --peer-changes")){
     if(testing&&folder.EndsWith("rx-inbox"))p.StartInfo.EnvironmentVariables["TAILDESK_RX"]="1";
     lock(sync){if(exit)return;p.Start();observer=p;}
     try{
      p.BeginErrorReadLine();var data=new StringBuilder();string line;
      while(!exit&&(line=p.StandardOutput.ReadLine())!=null){
       if(line=="{")data.Clear();
       if(line!="{"&&data.Length==0)continue;
       data.AppendLine(line);
       if(data.Length>32000000){data.Clear();continue;}
       if(line!="}")continue;
       string block=data.ToString();data.Clear();
       if(!watching)Ui(()=>{watching=true;Toggle();Soon();});
       if(PeerUpdate(block))Ui(Soon);
       if(block.IndexOf("\"IncomingFiles\"",StringComparison.Ordinal)<0&&block.IndexOf("\"OutgoingFiles\"",StringComparison.Ordinal)<0)continue;
       try{var evt=Json().Deserialize<Notice>(block);if(evt!=null)Ui(()=>Handle(evt));}catch{}
      }
     }finally{lock(sync){observer=null;}End(p);}
    }
   }catch{}
   if(!exit){Ui(()=>{watching=false;Toggle();});Thread.Sleep(5000);}
  }
 }
 void Handle(Notice n){
  if(n.IncomingFiles!=null)foreach(var f in n.IncomingFiles){
   if(f==null||!f.Done||string.IsNullOrWhiteSpace(f.Name))continue;
   try{
    string name=Path.GetFileName(f.Name);
    if(name!=f.Name||name=="."||name==".."||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)continue;
    string key=SenderId(f)+"|"+name+"|"+(string.IsNullOrWhiteSpace(f.Started)?f.FinalPath:f.Started);
    var now=DateTime.UtcNow;
    foreach(var k in seen.Where(x=>(now-x.Value).TotalMinutes>30).Select(x=>x.Key).ToArray())seen.Remove(k);
    if(seen.ContainsKey(key)&&(!string.IsNullOrEmpty(f.Started)||(now-seen[key]).TotalSeconds<3))continue;seen[key]=now;
    Receive(f);
   }catch{}
  }
  if(meter!=null&&n.OutgoingFiles!=null&&!stopping&&meter.Update(n.OutgoingFiles))PaintProgress();
 }
#if TEST
 void Snapshot(string name,FrameworkElement control){
  control.UpdateLayout();int w=(int)control.ActualWidth+28,h=(int)control.ActualHeight+28;
  var dpi=VisualTreeHelper.GetDpi(control);
  var bmp=new RenderTargetBitmap((int)Math.Ceiling(w*dpi.DpiScaleX),(int)Math.Ceiling(h*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
  var bg=new DrawingVisual();using(var c=bg.RenderOpen())c.DrawRectangle(new LinearGradientBrush(Colors.WhiteSmoke,Colors.Silver,45),null,new Rect(0,0,w,h));bmp.Render(bg);
  bmp.Render(control);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(Path.Combine(root,name+".png")))enc.Save(f);
 }
 void Check(bool ok,string msg){if(!ok)throw new Exception("Test failed: "+msg);}
 void Test(){
  folder=Path.Combine(root,"drop-test");inbox=Path.Combine(root,"archive-test");
  Directory.CreateDirectory(folder);Directory.CreateDirectory(inbox);
  ObserveFolder();
  cli=Path.Combine(root,"Mock.exe");
  var state=ReadState();Check(state!=null&&state.BackendState=="Running","mock daemon");

  var a=new Peer{HostName="Studio-PC",ID="p1",OS="windows",Online=true,TaildropTarget=1,TailscaleIPs=new[]{"100.64.0.10"}};
  var b=new Peer{HostName="iPhone",ID="p2",OS="iOS",Online=false,TaildropTarget=5,TailscaleIPs=new[]{"100.64.0.11"}};
  var c=new Peer{HostName="Android-phone-with-a-long-device-name",ID="p3",OS="Android",Online=true,TaildropTarget=1,TailscaleIPs=new[]{"100.64.0.12"}};
  Load(new State{Self=new Peer{HostName="Laptop"},BackendState="Running",Peer=new Dictionary<string,Peer>{{"1",a},{"2",b},{"3",c}}});
  selected=a.ID;DrawPeers();
  watching=true;Toggle();
  TestDisplayScaling();
  win.WindowStartupLocation=WindowStartupLocation.Manual;win.Top=-3500;win.Left=-3500;win.ShowActivated=false;win.ShowInTaskbar=false;win.Show();
  Check(!T("TitleLabel").IsHitTestVisible&&!T("TitleLabel").Focusable&&win.FindName("Brand")==null&&win.FindName("Settings")==null&&win.FindName("Dot")==null,"static title");
  CheckDeviceStrip();
  win.UpdateLayout();
  double composerHeight=Get<Border>("Zone").ActualHeight;
  Check(!S("Devices").Children.OfType<Button>().Any(x=>x.Tag as Peer==b)&&selected==a.ID&&Get<Border>("Zone").ActualHeight==composerHeight,"offline device hidden without changing target");
  Check(!ShowInStrip(new Peer{OS="iOS",Online=true,TaildropTarget=8}),"non-Taildrop iOS peer is hidden");
  Check(StripIcon(new Peer{OS="android",HostName="Xiaomi Pad 6"},System.Windows.Media.Brushes.Black).Tag as string=="mi","Xiaomi tablet mark");
  Check(StripIcon(new Peer{OS="windows",HostName="work-notebook"},System.Windows.Media.Brushes.Black).Tag as string=="notebook","notebook outline");
  CheckEditorBottom();
  win.MaxHeight=830;Snapshot("01-compose",(FrameworkElement)win.Content);
  b.Online=true;b.TaildropTarget=1;DrawPeers();CheckDeviceStrip();
  foreach(var device in new[]{b,c,a}){
   S("Devices").Children.OfType<Button>().Single(x=>x.Tag as Peer==device).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Check(selected==device.ID,"compact control selects the correct device");
  }
  b.Online=false;b.TaildropTarget=5;peers.Remove(c);DrawPeers();
  string sample=Path.Combine(root,"测试 文件 & 进度.txt");File.WriteAllText(sample,"测试内容");Add(new[]{sample,sample});Check(items.Count==1&&B("Send").IsEnabled,"queue");
  Check(Arguments(items[0],a)=="file cp \""+sample+"\" 100.64.0.10:","quote");
  Check(Arguments(new Item{Name="文字.txt",Bytes=new byte[0]},a)=="file cp --name=\"文字.txt\" - 100.64.0.10:","stdin");
  TestProgress(a,items[0]);
  var inbound=Json().Deserialize<Notice>("{\"IncomingFiles\":[{\"Name\":\"演示文件.txt\",\"Done\":false,\"Received\":12,\"Started\":\"2026-12-28T05:00:00Z\"}]}");
  Handle(inbound);Check(mem.Items.Count==0,"partial file ignored");
  string source=Path.Combine(folder,"演示文件 (1).txt");
  File.WriteAllBytes(source,new byte[12]);
  inbound.IncomingFiles[0].Done=true;inbound.IncomingFiles[0].FinalPath=Path.Combine(folder,"演示文件 (1).txt");Handle(inbound);Handle(inbound);
  Until(()=>archiving==0);
  Check(mem.Items.Count==1&&mem.Items[0].Ok&&File.Exists(mem.Items[0].File)&&!File.Exists(source),"completion and duplicates");
  string first=mem.Items[0].File;
  File.WriteAllBytes(source,new byte[12]);inbound.IncomingFiles[0].Started="two";Handle(inbound);Until(()=>archiving==0);
  Check(mem.Items.Count==2&&mem.Items[0].Ok&&mem.Items[0].File!=first&&File.Exists(first)&&Path.GetDirectoryName(first)==inbox,"collision");
  string old=Path.Combine(folder,"old.pdf");File.WriteAllBytes(old,new byte[1]);Thread.Sleep(120);lock(arrivals)arrivals.Clear();
  File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddHours(-1));File.SetCreationTimeUtc(old,DateTime.UtcNow.AddHours(-1));
  Check(Candidate(new Part{Name="old.pdf",FinalPath=old,Received=1},DateTime.UtcNow)==null&&File.Exists(old),"ignore old files");
  Check(!Plain(@"..\name")&&!Plain("bad:stuff")&&!Plain("aux.txt"),"name guard");
  string[] tests={"a.HEIC","a.mkv","a.wav","a.PDF","a.Docx","a.xlsx","a.pptx","a.txt","a.tar.gz","a.msi","a.py","noext"};
  for(int i=0;i<tests.Length;i++)Check(Kind(tests[i])==kinds[i].Split(' ')[0],"category "+tests[i]);
  string second=Path.Combine(folder,"样例.txt");File.WriteAllBytes(second,new byte[8]);Thread.Sleep(60);
  Check(Candidate(new Part{Name="样例.txt",Received=7},DateTime.UtcNow)==null,"mismatched size");
  Check(Json().Deserialize<Memory>(Json().Serialize(mem)).Items[0].In,"history");
  Tab(true);Snapshot("history",(FrameworkElement)win.Content);
  Tab(false);lastNote="";Footer();Snapshot("queue",(FrameworkElement)win.Content);
  cli=Path.Combine(root,"Mock.exe");
  a=peers.First();a.OS="iOS";items.Add(TextItem("第一行\r\n剪贴板 & = !"));
  Add(new[]{Path.Combine(root,"Mock.cs")});
  Send();Until(()=>!busy&&!checking);
  Check(items.Count==1&&items[0].Name=="Mock.cs"&&mem.Items[0].Message=="simulated error"&&mem.Items[1].Ok&&mem.Items[2].Ok,"real process file and text args, error and retained queue");
  Check(!mem.Items.Any(x=>x.Body!=null),"mobile TXT excluded from conversation");
  items.Clear();Add(new[]{Path.Combine(root,"Main.xaml")});Send();Until(()=>transfer!=null);
  Stop();Until(()=>!busy&&!checking);
  Check(items.Count==1&&mem.Items[0].Message=="已取消","cancel");
  Check(meter==null&&S("TransferStats").Visibility==Visibility.Collapsed,"no stale progress after cancel");
  watching=false;
  var th=new Thread(Watch){IsBackground=true};th.Start();
  Until(()=>watching&&mem.Items[0].In&&mem.Items[0].Name.StartsWith("样例"));
  Check(mem.Items[0].In&&mem.Items[0].Size==8&&mem.Items[0].Ok&&File.Exists(mem.Items[0].File),"monitor");
  TestWatchProgress();
  TestCards();
  TestRelease();
  Shutdown();th.Join(1500);
  win.Close();File.Delete(sample);File.WriteAllText(Path.Combine(root,"passed.txt"),"PASS: isolated Windows integration tests");
 }
 void Until(Func<bool> done){
  var timer=Stopwatch.StartNew();
  while(!done()){
   if(timer.Elapsed.TotalSeconds>9)throw new Exception("timeout: "+lastNote);
   var frame=new DispatcherFrame();
   win.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>frame.Continue=false));
   Dispatcher.PushFrame(frame);Thread.Sleep(15);
  }
 }
#endif
}
