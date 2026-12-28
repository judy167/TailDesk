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
  foreach(var entry in previews.Where(p=>p.Value.Missing).Select(p=>p.Key).ToArray())previews.Remove(entry);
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
  Get<Grid>("SendPane").Visibility=Vis(!log);Get<Border>("Zone").Visibility=Vis(!log);
  if(log)T("Info").Visibility=Visibility.Collapsed;
  else if(!busy)Footer();
  else{T("Info").Visibility=Vis(lastNote!="");if(meter!=null)PaintProgress();}
  B("Compose").Visibility=B("Clean").Visibility=Vis(log);
  S("History").Visibility=Vis(log);S("Cards").Visibility=Vis(!log);
  if(log){B("Latest").Visibility=Visibility.Collapsed;DrawLog();Get<ScrollViewer>("Flow").ScrollToTop();}
  else{limit=18;DrawCards();ToLatest();}
 }
 void Toggle(){
  T("Connection").Text=!File.Exists(cli)&&!testing?"未安装":!ready?"离线":!watching?"重连中":"";
 }
 Button Small(string title,Action action){
  var b=new Button{Content=title,FontSize=12,Padding=Gap(8,5,8,5),Background=Color("#0C2D2026"),Margin=new Thickness(2)};
  if(action!=null)b.Click+=(s,e)=>action();return b;
 }
 static string PhoneLabel(Peer p){
  if(string.Equals(p.OS,"android",StringComparison.OrdinalIgnoreCase))return "安卓";
  if(string.Equals(p.OS,"ios",StringComparison.OrdinalIgnoreCase))return "iOS";
  return null;
 }
 void DrawPeers(){
  var list=S("Devices");list.Children.Clear();
  if(peers.Count==0){
   var t=Label(!File.Exists(cli)?"请安装 Tailscale 并登录":ready?"暂时没有接收设备":"请连接 Tailscale",12,"#625A5F");t.Margin=Gap(5,6,0,0);list.Children.Add(t);
  }
  foreach(var p in peers){
   bool chosen=p.ID==selected;
   var phone=PhoneLabel(p);
   string state=p.Ready?"在线":p.Online?"不可用":"离线";
   var b=new Button{Height=32,Width=phone==null?54:62,Padding=Gap(0,0,0,0),Margin=Gap(0,0,5,0),
    HorizontalContentAlignment=HorizontalAlignment.Center,Background=DeviceTint(p.ID),
    BorderThickness=new Thickness(chosen?2:1),BorderBrush=Color(chosen?"#38343D":"#150D1120"),
    ToolTip=p.Name+" · "+p.OS+" · "+state+(p.Ready?" · "+p.IP:"")};
   ToolTipService.SetInitialShowDelay(b,180);
   string fg=p.Ready?"#26262D":"#645E65";
   var pan=new DockPanel();
   pan.Children.Add(new System.Windows.Shapes.Ellipse{Width=8,Height=8,Margin=Gap(0,0,6,0),Fill=Color(p.Online?"#178550":"#DA424B")});
   if(phone!=null)pan.Children.Add(Label(phone,12,fg,chosen));
   else pan.Children.Add(new System.Windows.Shapes.Path{
    Width=18,Height=16,VerticalAlignment=VerticalAlignment.Center,Stroke=Color(fg),StrokeThickness=1.5,
    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
    Data=Geometry.Parse("M3,1 H15 Q17,1 17,3 V10 Q17,12 15,12 H3 Q1,12 1,10 V3 Q1,1 3,1 Z M9,12 V15 M5,15 H13")});
   b.Content=pan;
   System.Windows.Automation.AutomationProperties.SetName(b,p.Name+" "+state+(chosen?" 已选择":""));
   b.Click+=(s,e)=>{if(busy)return;if(!p.Ready){Note(p.Online?"这台设备不支持 Taildrop":"接收设备离线");return;}selected=p.ID;lastNote="";DrawPeers();Footer();};
   list.Children.Add(b);
  }
 }
 void Note(string text){
  if(meter!=null&&meter.Complete)ResetProgress();
  lastNote=text??"";T("Info").Text=lastNote;T("Info").ToolTip=lastNote;T("Info").Visibility=Vis(lastNote!="");
 }
 bool HasDraft(){return !string.IsNullOrWhiteSpace(draft.Text);}
 void Footer(){
  if(meter!=null&&meter.Complete&&lastNote=="")ResetProgress();
  var p=peers.FirstOrDefault(x=>x.Ready&&x.ID==selected);
  bool exists=HasDraft()||items.Count>0;
  B("Send").IsEnabled=exists&&p!=null&&ready;
  B("Send").ToolTip=p==null?"先选择一台在线设备":"发送全部内容给 "+p.Name+"  ·  Enter 发送，Shift + Enter 换行";
  if(history){T("Info").Visibility=Visibility.Collapsed;return;}
  var hint=exists&&p==null?"请先选择接收设备":HasDraft()&&p!=null&&PhoneLabel(p)!=null?"发送到手机时自动转为 TXT":"";
  string t=lastNote!=""?lastNote:hint;T("Info").Visibility=Vis(t!="");T("Info").Text=t;T("Info").ToolTip=t;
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
   bool preview=ent.In&&ent.File!=null&&ent.Ok;
   Action click=()=>{if(preview){Tab(false);ShowEntry(ent);}else Explore(ent.File??folder);};
   var row=Row(ent.Name,detail,ent.Ok?(ent.In?"\uE896":"\uE898"):"\uE7BA","#50464B","#14A59A9F",preview?"预览":"定位",ent.File??folder,ent.In||ent.File!=null?click:null,true);
   row.Tag=ent;row.Background=EntryTint(ent);row.CornerRadius=new CornerRadius(13);
   row.Margin=Gap(0,0,0,6);row.Padding=Gap(8,7,8,7);list.Children.Add(row);
  }
 }
 bool Record(Entry entry){
  if(entry.EntryId==null)entry.EntryId=Guid.NewGuid().ToString("N");
  entry.Pending=entry.In&&entry.Body==null;mem.Items.Insert(0,entry);
  foreach(var old in mem.Items.Where(x=>!x.Pending).Skip(200).ToArray())mem.Items.Remove(old);
  TrimPreviews();
  ColorSlot(entry.DeviceId);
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
