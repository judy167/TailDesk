#if TEST
using System;
using System.Text;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.IO.Compression;
using System.Linq;
using Map=System.Collections.Generic.Dictionary<string,object>;

partial class Desk{
 bool pickerDone;
 void ExercisePicker(Window box,ListView list,Button button,Action<Choice> open){
  box.WindowStartupLocation=WindowStartupLocation.Manual;box.Left=box.Top=-4500;box.ShowActivated=false;
  var clock=Stopwatch.StartNew();
  var tick=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
  int step=0;
  tick.Tick+=(s,e)=>{
   if(clock.Elapsed.TotalSeconds>6){tick.Stop();box.DialogResult=false;return;}
   if(!list.IsEnabled)return;
   if(step==0){
    var dir=list.Items.Cast<Choice>().FirstOrDefault(x=>x.FileName=="资料库");
    if(dir==null)return;
    step++;open(dir);return;
   }
   if(list.Items.Count!=2)return;
   list.SelectAll();
   if(!button.IsEnabled)return;
   tick.Stop();pickerDone=list.SelectedItems.Cast<Choice>().Count(c=>c.IsFolder)==1;
   Snapshot("05-picker",(FrameworkElement)box.Content);
   button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  };
  box.Loaded+=(s,e)=>tick.Start();
 }
 void TestRelease(){
  items.Clear();draft.Clear();DrawQueue();lastNote="";
  Check(PeerUpdate("{\"PeerChangedPatch\":[{\"Online\":true}]}")&&!PeerUpdate("{\"PeerChangedPatch\":[{\"Endpoints\":[]}]}"),"event filter");
  StartBridge();
  var req=Task.Run(()=>CallLocal(new Map{{"name","devices"}}));Until(()=>req.IsCompleted);
  Check(req.Result.ContainsKey("devices"),"local bridge");
  string dir=Path.Combine(root,"示例资料");
  Directory.CreateDirectory(Path.Combine(dir,"空目录"));
  Directory.CreateDirectory(Path.Combine(dir,"附件"));
  File.WriteAllText(Path.Combine(dir,"附件","中文 演示.txt"),"测试内容",new UTF8Encoding(false));
  var p=Example("项目备忘.pdf","sample.pdf",null);
  var t=Example("转发测试.txt",null,"这条消息可以拖回输入框。");
  Until(()=>running.Count==0);
  Insert(Payload(p,previews[p]));Insert(Payload(t,previews[t]));
  var folders=new DataObject();folders.SetFileDropList(new System.Collections.Specialized.StringCollection{dir});
  Insert(folders);
  Check(items.Count==2&&items[1].Folder&&draft.Text==previews[t].Text,"drop and paste both types");
  Check(Get<WrapPanel>("Queue").Children.Count>=2,"attachment chips");
  Example("封面.png","sample.png",null);
  Example("出行清单.pdf","sample.pdf",null);
  Record(new Entry{In=true,Ok=true,Name="文字",Device="Studio-PC",When=DateTime.Now,Body="出行清单更新了，出发前记得看一下。\r\nhttps://example.com/trip"});
  Until(()=>running.Count==0);
  Snapshot("04-attachments",(FrameworkElement)win.Content);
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
  browsePath=Path.Combine(root,"picker");
  string library=Path.Combine(browsePath,"资料库");
  Directory.CreateDirectory(Path.Combine(library,"示例资料"));
  File.WriteAllText(Path.Combine(library,"清单.txt"),"测试内容");
  Pick();Check(pickerDone&&busy,"picker navigation, multi-select and immediate send");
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
   Show();draft.Text=" \r\n  正文与文件一起发送";
   Add(new[]{Path.Combine(dir,"附件","中文 演示.txt")});
   Check(!ComposerEnter(System.Windows.Input.ModifierKeys.Shift)&&!busy,"shift enter stays in draft");
   Check(ComposerEnter(System.Windows.Input.ModifierKeys.None)&&busy,"enter sends");Until(()=>!busy&&!checking);
   Check(lastNote.StartsWith("已成功发送")&&items.Count==0&&draft.Text=="","mixed UI batch "+lastNote);
   Until(()=>test.HasExited);
   Check(test.ExitCode==0,"Windows receive process");
   Until(()=>lastNote=="");
  }
  draft.Text="  offline";Send();Until(()=>!busy&&!checking);
  Check(draft.Text=="offline"&&items.Count==0&&lastNote.Contains("文字未送达"),"unavailable peer retains draft without TXT");
 }
 void ReceiveTest(){
  folder=Path.Combine(root,"rx-inbox");inbox=Path.Combine(root,"rx-files");
  Directory.CreateDirectory(folder);Directory.CreateDirectory(inbox);
  ObserveFolder();cli=Path.Combine(root,"Mock.exe");
  Load(ReadState());
  win.WindowStartupLocation=WindowStartupLocation.Manual;win.Top=-5000;win.Left=-5000;win.ShowActivated=false;win.ShowInTaskbar=false;
  var session=new Thread(Watch){IsBackground=true};session.Start();
  Check(listener!=null,"message listener");File.WriteAllText(Path.Combine(root,"ready"),"ok");
  try{Until(()=>mem.Items.Count>=4);}catch{throw new Exception("receive timed out: "+string.Join(",",mem.Items.Select(x=>x.Name)));}
  Check(!win.IsVisible&&!win.Topmost&&running.Count==0,"hidden on receipt");
  var text=mem.Items.Where(x=>x.Body!=null).ToArray();
  Check(text.Length==3&&text[2].Body=="https://example.com/test?q=123"&&text[1].Body=="你好 🌲\r\n  第二行 "&&text[0].Body=="正文与文件一起发送","exact text and URL order");
  Check(text.All(x=>!x.Pending&&x.File==null)&&Directory.GetFiles(inbox).Length==1&&Directory.GetDirectories(inbox).Length==0,"no text files or categories");
  var result=Json().Serialize(HandleRequest(new Request{name="read_received",id=text[1].EntryId}));
  Check(result.Contains("第二行"),"AI reads message");
  TogglePanel();Until(()=>running.Count==0);
  var mosaic=(Mosaic)S("Cards").Children[0];
  Check(mosaic.Children.OfType<Border>().Count(b=>(bool)b.Tag&&((StackPanel)b.Child).Children.OfType<TextBox>().Any()&&((StackPanel)b.Child).Children.Count==2)==3,"full text rows without buttons");
  var e=mem.Items.First(x=>x.File!=null);Check(Kind(e.Name)=="压缩包"&&File.Exists(e.File)&&win.Topmost,"receive zip");
  using(var f=File.OpenRead(e.File))using(var zip=new ZipArchive(f,ZipArchiveMode.Read)){
   Check(zip.GetEntry("示例资料/空目录/")!=null,"empty folder");
   using(var reader=new StreamReader(zip.GetEntry("示例资料/附件/中文 演示.txt").Open()))Check(reader.ReadToEnd()=="测试内容","exact zip contents");
  }
  Insert(Payload(e,previews[e]));Check(items.Count==1&&items[0].File==e.File,"Windows forward");
  Snapshot("06-receiver",(FrameworkElement)win.Content);
  Shutdown();session.Join(600);win.Close();
 }
}
#endif
