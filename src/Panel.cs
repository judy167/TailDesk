using System.Text;using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using System.Runtime.InteropServices;

partial class Desk {
 const int KeyId=0x2412;
 IntPtr hwnd;
 bool hot,dialog;
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint m,uint k);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int hgt,uint flags);
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int i);
 [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr h,int i,int v);
 static void ToolWindow(IntPtr handle){
  SetWindowLong(handle,-20,(GetWindowLong(handle,-20)|0x80)&~0x40000);
 }
 IntPtr Messages(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled){
  if(message==0x312&&w.ToInt32()==KeyId){handled=true;if(!dialog&&win.IsEnabled)TogglePanel();}
  // Let WPF process WM_DPICHANGED before repositioning the panel.
  if(message==0x02E0||message==0x7e||message==0x1a)SchedulePlacement();
  return IntPtr.Zero;
 }
 [StructLayout(LayoutKind.Sequential)]
 struct ScreenRect {public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)]
 struct ScreenInfo {public int Size;public ScreenRect Bounds,Work;public uint Flags;}
 [StructLayout(LayoutKind.Sequential)]
 struct ScreenPoint {public int X,Y;}
 [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(ScreenPoint point,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr monitor,ref ScreenInfo info);
 [DllImport("shcore.dll")]static extern int GetDpiForMonitor(IntPtr monitor,int mode,out uint x,out uint y);
 bool placementPending;
 void SchedulePlacement(){
  if(placementPending||exit)return;
  placementPending=true;
  win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
   placementPending=false;
   if(!exit&&win.IsVisible)Place();
  }));
 }
 void Place(){
  // Work area and HWND position use physical pixels. WPF height uses DIPs.
  var monitor=MonitorFromPoint(new ScreenPoint(),1);
  var screen=new ScreenInfo{Size=Marshal.SizeOf(typeof(ScreenInfo))};
  uint dpiX,dpiY;
  if(!GetMonitorInfo(monitor,ref screen)||GetDpiForMonitor(monitor,0,out dpiX,out dpiY)!=0||dpiX==0||dpiY==0){
   var area=SystemParameters.WorkArea;
   win.Left=area.Right-win.Width-4;win.Top=area.Top+5;win.MaxHeight=Math.Max(140,area.Height-8);
   return;
  }
  var work=screen.Work;
  win.MaxHeight=Math.Max(140,(work.Bottom-work.Top)*96.0/dpiY-8);
  int left=work.Right-(int)Math.Ceiling((win.Width+4)*dpiX/96.0);
  int top=work.Top+(int)Math.Round(5*dpiY/96.0);
  SetWindowPos(hwnd,IntPtr.Zero,left,top,0,0,0x15);
 }
 void WindowDpiChanged(object sender,DpiChangedEventArgs e){
  // Image raises the same routed event on its first layout. Rebuilding
  // the cards for that event creates a fresh Image and loops indefinitely.
  if(e.OriginalSource!=win)return;
  if(e.OldDpi.DpiScaleX==e.NewDpi.DpiScaleX&&e.OldDpi.DpiScaleY==e.NewDpi.DpiScaleY)return;
  Ui(()=>{if(!exit&&win.IsVisible&&!history)DrawCards();});
 }
 void Hook(){
  hwnd=new WindowInteropHelper(win).EnsureHandle();ToolWindow(hwnd);
  HwndSource.FromHwnd(hwnd).AddHook(Messages);
  win.IsVisibleChanged+=(s,e)=>{if(win.IsVisible)SchedulePlacement();};
  win.DpiChanged+=WindowDpiChanged;
  hot=RegisterHotKey(hwnd,KeyId,0x4002,0x32);
  if(!hot)throw new InvalidOperationException("无法注册全局快捷键，请释放 Ctrl + 2 后重启 TailDesk。");
 }
 void TogglePanel(){if(win.IsVisible)Hide();else Show();}
 void Hide(){win.Hide();win.Topmost=false;}
 void RaisePanel(){
  // A native picker stays above the panel until its own finally restores Topmost.
  if(dialog||choosingInbox)return;
  win.Topmost=true;
  // HWND_TOPMOST with SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE.
  if(hwnd!=IntPtr.Zero)SetWindowPos(hwnd,new IntPtr(-1),0,0,0,0,0x0013);
 }
 void Show(bool activate=true){
  if(!testing)Place();
  Tab(false);
  // Prevent Windows from restoring focus to a previously focused editor
  // during a passive reveal. Restore click-to-focus as soon as it is shown.
  const int noActivate=0x08000000;
  bool passive=!activate&&hwnd!=IntPtr.Zero&&(GetWindowLong(hwnd,-20)&noActivate)==0;
  if(passive)SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|noActivate);
  try{win.Show();RaisePanel();}
  finally{if(passive)SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)&~noActivate);}
  if(activate&&!testing){
   win.Activate();
   if(marked.Count==0)draft.Focus();else Get<WrapPanel>("Queue").Focus();
   Soon();
  }
 }
 TextBox draft;
 void Drag(bool on){
  T("DropTitle").Text=on?"松开添加到队列":"输入消息，粘贴文件或截图";
  Get<Border>("EditorRim").BorderBrush=Color(on?"#BE5165":"#1E24161D");
 }
 void Tab(bool log){
  history=log;B("Clean").Content="清空记录";
  Get<Border>("Zone").Visibility=Vis(!log);
  if(!log&&!busy)Footer();
  else if(!log&&meter!=null)PaintProgress();
  B("Compose").Visibility=B("Clean").Visibility=Vis(log);
  S("History").Visibility=Vis(log);S("Cards").Visibility=Vis(!log);
  if(log){B("Latest").Visibility=Visibility.Collapsed;DrawLog();Get<ScrollViewer>("Flow").ScrollToTop();}
  else{limit=18;DrawCards();ToLatest();CheckSources();}
 }
 void Toggle(){
  T("Connection").Text=!File.Exists(cli)&&!testing?"未安装":!ready?"离线":!watching?"重连中":"";
 }
 Button Small(string title,Action action){
  var b=new Button{Content=title,FontSize=12,Padding=Gap(8,5,8,5),Background=Color("#0C2D2026"),Margin=new Thickness(2)};
  if(action!=null)b.Click+=(s,e)=>action();return b;
 }
 static string PhoneLabel(Peer p){
  return PhonePlatform(p.OS);
 }
 static string PhonePlatform(string os){
  if(string.Equals(os,"android",StringComparison.OrdinalIgnoreCase))return "安卓";
  if(string.Equals(os,"ios",StringComparison.OrdinalIgnoreCase))return "iOS";
  return null;
 }
 // Limit filtering to the strip; keep offline identities for receipts and the API.
 static bool ShowInStrip(Peer p){
  return p.Online && (PhoneLabel(p)!="iOS" || p.Ready);
 }
 static FrameworkElement StripIcon(Peer p,Brush ink){
  var phone=PhoneLabel(p);
  var name=(p.Name??"").ToLowerInvariant().Replace('-', ' ').Replace('_',' ');
  // Apple global navigation glyph (apple.com), drawn locally without a web request.
  if(phone=="iOS")return new System.Windows.Shapes.Path{Tag="apple",Width=15,Height=18,Fill=ink,Stretch=Stretch.Uniform,
   Data=Geometry.Parse("m13.0729 17.6825a3.61 3.61 0 0 0 -1.7248 3.0365 3.5132 3.5132 0 0 0 2.1379 3.2223 8.394 8.394 0 0 1 -1.0948 2.2618c-.6816.9812-1.3943 1.9623-2.4787 1.9623s-1.3633-.63-2.613-.63c-1.2187 0-1.6525.6507-2.644.6507s-1.6834-.9089-2.4787-2.0243a9.7842 9.7842 0 0 1 -1.6628-5.2776c0-3.0984 2.014-4.7405 3.9969-4.7405 1.0535 0 1.9314.6919 2.5924.6919.63 0 1.6112-.7333 2.8092-.7333a3.7579 3.7579 0 0 1 3.1604 1.5802zm-3.7284-2.8918a3.5615 3.5615 0 0 0 .8469-2.22 1.5353 1.5353 0 0 0 -.031-.32 3.5686 3.5686 0 0 0 -2.3445 1.2084 3.4629 3.4629 0 0 0 -.8779 2.1585 1.419 1.419 0 0 0 .031.2892 1.19 1.19 0 0 0 .2169.0207 3.0935 3.0935 0 0 0 2.1586-1.1368z")};
  if(phone=="安卓"&&(name.Contains("xiaomi pad")||name.Contains("mi pad")||name.Contains("小米平板"))){
   var mark=new Grid{Tag="mi",Width=20,Height=20};
   mark.Children.Add(new Border{CornerRadius=new CornerRadius(6),Margin=new Thickness(1),Background=Color("#FF6900")});
   mark.Children.Add(new System.Windows.Shapes.Path{Stroke=Brushes.White,StrokeThickness=1.45,Data=Geometry.Parse("M4.8 13.6V6.8h4.4q2.6 0 2.6 2.6v4.2 M8.3 9.4v4.2 M15 6.1v7.5")});
   return mark;
  }
  if(phone!=null){var label=Label(phone,12,"#59565E");label.Foreground=ink;return label;}
  if(name.Contains("notebook")||name.Contains("laptop")||name.Contains("macbook")||name.Contains("笔记本")){
   var laptop=new Grid{Tag="notebook",Width=24,Height=20};
   laptop.Children.Add(new System.Windows.Shapes.Path{Stroke=ink,StrokeThickness=1.35,Data=Geometry.Parse("M3.4 14.4V4.3Q3.4 3 4.7 3h14.6q1.3 0 1.3 1.3v10.1Z")});
   laptop.Children.Add(new System.Windows.Shapes.Path{Fill=ink,Data=Geometry.Parse("M.5 15.5h9l0.7 0.7h3.6l.7-.7h9Q23 17.6 20 17.6H4Q1 17.6.5 15.5Z")});
   return laptop;
  }
  return MonitorIcon(ink,18);
 }
 void DrawPeers(){
  var list=S("Devices");list.Children.Clear();
  if(!peers.Any(ShowInStrip)){
   var t=Label(!File.Exists(cli)?"请安装 Tailscale 并登录":ready?"暂时没有接收设备":"请连接 Tailscale",12,"#625A5F");t.Margin=Gap(5,6,0,0);list.Children.Add(t);
  }
  foreach(var p in peers.Where(ShowInStrip)){
   bool chosen=p.ID==selected;
   var phone=PhoneLabel(p);var palette=DeviceColors(p.ID);
   string state=p.Ready?"在线":p.Online?"不可用":"离线";
   var b=new Button{Tag=p,Height=32,Width=(phone==null?54:62)+(chosen?17:0),Padding=Gap(0,0,0,0),Margin=Gap(0,0,5,0),
    HorizontalContentAlignment=HorizontalAlignment.Center,Background=palette.Tint,
    BorderThickness=new Thickness(0),
    ToolTip=p.Name+" · "+p.OS+" · "+state+(p.Ready?" · "+p.IP:"")};
   ToolTipService.SetInitialShowDelay(b,180);
   var ink=palette.Ink;
   var pan=new DockPanel{LastChildFill=false};
   pan.Children.Add(new System.Windows.Shapes.Ellipse{Width=8,Height=8,Margin=Gap(0,0,6,0),Fill=Color(p.Online?"#178550":"#DA424B")});
   pan.Children.Add(StripIcon(p,ink));
   if(chosen)pan.Children.Add(new Border{Margin=Gap(5,0,0,0),VerticalAlignment=VerticalAlignment.Center,
    Child=new System.Windows.Shapes.Path{Width=12,Height=12,Stroke=ink,StrokeThickness=1.8,
     StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
     Data=Geometry.Parse("M1.5,6 L4.5,9 L10.5,2.5")}});
   b.Content=pan;
   System.Windows.Automation.AutomationProperties.SetName(b,p.Name+" "+state+(chosen?" 已选择":""));
   b.Click+=(s,e)=>{if(busy||!p.Ready)return;selected=p.ID;lastNote="";DrawPeers();Footer();};
   list.Children.Add(b);
  }
 }
 void Note(string text){
  if(meter!=null&&meter.Complete)ResetProgress();
  lastNote=text??"";
  if(!busy&&draft!=null)Footer();
 }
 bool HasDraft(){return !string.IsNullOrWhiteSpace(draft.Text);}
 void Footer(){
  if(meter!=null&&meter.Complete&&lastNote=="")ResetProgress();
  var p=peers.FirstOrDefault(x=>x.Ready&&x.ID==selected);
  bool exists=HasDraft()||items.Count>0;
  B("Send").IsEnabled=exists&&p!=null&&ready;
  var action=p==null?"先选择一台在线设备":"发送全部内容给 "+p.Name+"  ·  Enter 发送，Shift + Enter 换行";
  B("Send").ToolTip=lastNote==""?action:action+"\n"+lastNote;
 }
 int noteVersion;
 async void ClearSuccess(string note){
  int version=++noteVersion;
  await System.Threading.Tasks.Task.Delay(5000);
  if(!exit&&version==noteVersion&&lastNote==note){lastNote="";Footer();}
 }
 Item retryText;
 void QueueDraft(){
  if(HasDraft()){
   var body=draft.Text.TrimStart();
   items.Insert(0,retryText!=null&&Encoding.UTF8.GetString(retryText.Bytes)==body?retryText:TextItem(body));
  }
  retryText=null;
  draft.Clear();
 }
 void DrawLog(){
  var list=S("History");list.Children.Clear();B("Clean").IsEnabled=mem.Items.Any(e=>!e.Pending);
  Get<Border>("Reader").Visibility=Visibility.Visible;B("Earlier").Visibility=Visibility.Collapsed;
  T("LogName").Text="传输记录";T("LogName").Cursor=null;T("LogName").ToolTip=null;
  if(mem.Items.Count==0)list.Children.Add(Label("还没有传输记录",12,"#625B60"));
  foreach(var ent in mem.Items){
   if(ent.Body!=null){var message=MessageRow(ent);message.Margin=Gap(0,0,0,6);list.Children.Add(message);continue;}
   string detail=ent.When.ToLocalTime().ToString("MM-dd HH:mm")+" · "+(ent.Ok?Size(ent.Size):ent.Message);
   bool preview=ent.In&&InConversation(ent);
   Action click=()=>{if(preview){Tab(false);ShowEntry(ent);}else Explore(ent.File??folder);};
   var row=Row(ent.Name,detail,ent.Ok?(ent.In?"\uE896":"\uE898"):"\uE7BA","#50464B","#14A59A9F",preview?"预览":"定位",ent.File??folder,ent.In||ent.File!=null?click:null,true);
   row.Tag=ent;row.Background=Brushes.White;row.Resources[SenderKey]=SenderColors(ent).Ink;row.CornerRadius=new CornerRadius(13);
   row.Margin=Gap(0,0,0,6);row.Padding=Gap(8,7,8,7);list.Children.Add(row);
  }
 }
 bool Record(Entry entry){
  if(entry.EntryId==null)entry.EntryId=Guid.NewGuid().ToString("N");
  entry.Pending=entry.In&&entry.Body==null;mem.Items.Insert(0,entry);
  // Live transfers have just opened or archived the source successfully.
  if(entry.Ok&&entry.Body==null&&!string.IsNullOrEmpty(entry.File))availableFiles.Add(entry);
  foreach(var old in mem.Items.Where(x=>!x.Pending).Skip(200).ToArray())mem.Items.Remove(old);
  TrimPreviews();
  ColorSlot(entry.DeviceId);RememberSender(entry);
  bool saved=Save();
  if(!saved&&entry.Body!=null){mem.Items.Remove(entry);return false;}
  if(entry.In&&!exit&&!win.IsVisible){
   // Show rebuilds the conversation including this entry. Don't append it twice.
   Show(false);
  }else if(win.IsVisible){
   if(entry.In&&!exit)RaisePanel();
   if(history)DrawLog();
   else if(InConversation(entry))AppendConversation(entry);
  }
  return saved;
 }
}
