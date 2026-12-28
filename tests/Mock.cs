using System;
using System.IO;
using System.Text;
using System.Threading;
class Mock {
 public static int Main(string[] args) {
  Console.OutputEncoding=new UTF8Encoding(false);
  if(args.Length==2&&args[0]=="status"){
   string mode=Environment.GetEnvironmentVariable("TAILDESK_DIRECT");
   if(!string.IsNullOrEmpty(mode)){
    string self=mode=="rx"?"2":"1",other=self=="1"?"2":"1";
    Console.WriteLine(("{'BackendState':'Running','Self':{'UserID':123,'ID':'p"+self+"','TailscaleIPs':['127.0.0."+self+"']},'Peer':{'other':{'HostName':'Studio-PC','UserID':123,'ID':'p"+other+"','Online':true,'OS':'windows','TaildropTarget':1,'TailscaleIPs':['127.0.0."+other+"']}}}").Replace('\'','"'));
    return 0;
   }
   Console.WriteLine("{\"BackendState\":\"Running\",\"Self\":{\"HostName\":\"Laptop\",\"ID\":\"self\"},\"Peer\":{\"p1\":{\"HostName\":\"Studio-PC\",\"ID\":\"p1\",\"Online\":true,\"OS\":\"windows\",\"TaildropTarget\":1,\"TailscaleIPs\":[\"100.64.0.10\"]}}}");
   return 0;
  }
  if(args.Length>=2&&args[0]=="debug"){
   Console.WriteLine("{\n  \"Version\":\"test\"\n}");
   Thread.Sleep(100);
   if(Environment.GetEnvironmentVariable("TAILDESK_RX")=="1"){
    var target=Path.GetFullPath("rx-inbox/示例资料.zip");
    if(File.Exists(target))File.Delete(target);
    File.Copy("wire.zip",target);
    Console.WriteLine("{\n  \"IncomingFiles\":[{\"Name\":\"示例资料.zip\",\"PartialPath\":\"示例资料.zip.p1.partial\",\"Started\":\"event2\",\"Received\":"+new FileInfo(target).Length+",\"Done\":true}]\n}");
    Thread.Sleep(15000);return 0;
   }
   Console.WriteLine("{\n  \"IncomingFiles\":[{\"Name\":\"样例.txt\",\"Started\":\"event1\",\"Received\":8,\"Done\":true}]\n}");
   for(int i=0;i<300&&!File.Exists("start-progress");i++)Thread.Sleep(25);
   if(File.Exists("start-progress")){
    var name=Uri.EscapeDataString("素材 + 进度.bin");
    foreach(var sent in new[]{0,262144,786432}){
     Console.WriteLine("{\n  \"OutgoingFiles\":[{\"ID\":\"one\",\"PeerID\":\"p1\",\"Name\":\""+name+"\",\"Sent\":"+sent+",\"DeclaredSize\":1048576}]\n}");
     Thread.Sleep(100);
    }
   }
   Thread.Sleep(10000); return 0;
  }
  if(args.Length<4||args[0]!="file"||args[1]!="cp"||(args[args.Length-1]!="100.64.0.10:"&&args[args.Length-1]!="127.0.0.2:"))return 2;
  if(args[2].StartsWith("--name=")){
   if(!args[2].EndsWith(".txt")||!args[2].StartsWith("--name=消息-")||args[3]!="-"||args.Length!=5)return 3;
   using(var sr=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))return sr.ReadToEnd()=="第一行\r\n剪贴板 & = !"?0:4;
  }
  if(args.Length==4&&args[2].EndsWith("mixed.zip"))return File.Exists(args[2])?0:5;
  if(args.Length!=4)return 5; if(args[2].EndsWith("示例资料.zip")){File.Copy(args[2],"wire.zip",true);return 0;}
  if(args[2].EndsWith(".png")){
   var png=File.ReadAllBytes(args[2]);return png.Length>16&&png[0]==137&&png[1]==80?0:10;
  }
  if(args[2].EndsWith("Mock.cs")){ Console.Error.WriteLine("simulated error");return 9;}
  if(args[2].EndsWith("素材 + 进度.bin")){
   File.WriteAllText("start-progress","ok");
   for(int i=0;i<240&&!File.Exists("finish-progress");i++)Thread.Sleep(25);
   return File.Exists("finish-progress")?0:5;
  }
  if(args[2].EndsWith("Main.xaml")){Thread.Sleep(6000);return 12;}
  return File.ReadAllText(args[2])=="测试内容"?0:6;
 }
}
