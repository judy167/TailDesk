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
  Snapshot("04-attachments",(FrameworkElement)win.Content);
  items.Clear();draft.Clear();DrawQueue();
  var ai=Task.Run(()=>CallLocal(new Map{{"name","send"},{"device","p1"},{"path",dir}}));Until(()=>ai.IsCompleted);
  Check((string)ai.Result["state"]=="awaiting_confirmation","AI awaiting");
  var ticket=aiDraft;
  Snapshot("05-confirm",(FrameworkElement)win.Content);
  Answer(ticket,false);Check(ticket.State=="declined"&&!busy,"decline");
  var read=Task.Run(()=>CallLocal(new Map{{"name","read_received"},{"id",t.EntryId}}));Until(()=>read.IsCompleted);
  Check((string)read.Result["preview"]==previews[t].Text,"AI reading");
  var invalid=Task.Run(()=>CallLocal(new Map{{"name","read_received"},{"id",Path.Combine(root,"Tests.cs")}}));Until(()=>invalid.IsCompleted);
  Check(invalid.Result.ContainsKey("error"),"arbitrary path rejected");
  Prepare("p1",Attachment(dir));ticket=aiDraft;Answer(ticket,true);
  Until(()=>!busy&&!checking&&ticket.State!="sending");
  Check(ticket.State=="sent"&&items.Count==0,"fake transport ZIP "+ticket.Detail);
  Check(!Directory.EnumerateFileSystemEntries(Scratch()).Any(),"clean temporary ZIP");
  var rx=new ProcessStartInfo(Path.Combine(root,"Test.exe"),"--rx-test"){UseShellExecute=false,WorkingDirectory=root,CreateNoWindow=true};
  using(var test=Process.Start(rx)){Until(()=>test.HasExited);Check(test.ExitCode==0,"Windows receive process");}
 }
 void ReceiveTest(){
  folder=Path.Combine(root,"rx-inbox");inbox=Path.Combine(root,"rx-files");
  Directory.CreateDirectory(folder);Directory.CreateDirectory(inbox);
  ObserveFolder();cli=Path.Combine(root,"Mock.exe");
  Load(ReadState());
  win.WindowStartupLocation=WindowStartupLocation.Manual;win.Top=-5000;win.Left=-5000;win.ShowActivated=false;win.ShowInTaskbar=false;win.Show();
  var session=new Thread(Watch){IsBackground=true};session.Start();
  Until(()=>mem.Items.Any(x=>x.Ok)&&running.Count==0);
  var e=mem.Items[0];Check(Kind(e.Name)=="压缩包"&&File.Exists(e.File)&&win.Topmost,"receive zip");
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
