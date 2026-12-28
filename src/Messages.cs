using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Framed text and optional file color hints. Files stay with Taildrop and the API stays local.
partial class Desk {
 const int MessagePort=49372, MaxMessage=65536;
 static readonly byte[] greeting=Encoding.ASCII.GetBytes("TailDesk/3\n");
 static readonly UTF8Encoding strictUtf8=new UTF8Encoding(false,true);
 TcpListener listener;
 readonly SemaphoreSlim clients=new SemaphoreSlim(4);
 static bool WindowsPeer(Peer peer){return peer!=null&&string.Equals(peer.OS,"windows",StringComparison.OrdinalIgnoreCase);}
 static bool TailAddress(string value){
  IPAddress address;
  if(!IPAddress.TryParse(value,out address)||address.AddressFamily!=AddressFamily.InterNetwork)return false;
#if TEST
  if(testing)return IPAddress.IsLoopback(address);
#endif
  var b=address.GetAddressBytes();
  return b[0]==100&&b[1]>=64&&b[1]<=127;
 }
 static Peer Trusted(State state,string local,string remote){
  if(state==null||state.BackendState!="Running"||state.Self==null||state.Self.IP!=local||
     state.Self.UserID<=0||state.Peer==null||!TailAddress(local)||!TailAddress(remote)||local==remote)return null;
  return state.Peer.Values.FirstOrDefault(p=>WindowsPeer(p)&&p.ID!=state.Self.ID&&p.IP==remote&&
    p.UserID==state.Self.UserID&&p.Ready);
 }
 void Listen(State state){
  var ip=state!=null&&state.BackendState=="Running"&&state.Self!=null?state.Self.IP:"";
  if(listener!=null&&((IPEndPoint)listener.LocalEndpoint).Address.ToString()==ip)return;
  CloseListener();
  if(exit||!TailAddress(ip))return;
  try{
   var server=new TcpListener(IPAddress.Parse(ip),MessagePort);
   server.ExclusiveAddressUse=true;server.Start(8);listener=server;
   AcceptMessages(server,ip);
  }catch(SocketException){Note("文字接收端口不可用，稍后将重试");}
 }
 void CloseListener(){
  var server=listener;listener=null;
  if(server!=null)server.Stop();
 }
 async void AcceptMessages(TcpListener server,string local){
  try{
   while(!exit&&server==listener){
    var socket=await server.AcceptTcpClientAsync();
    var remote=((IPEndPoint)socket.Client.RemoteEndPoint).Address.ToString();
    if(exit||listener!=server||!peers.Any(p=>p.IP==remote&&p.Ready&&WindowsPeer(p))||!clients.Wait(0)){socket.Close();continue;}
    ProcessMessage(socket,local,remote,server);
   }
  }catch(ObjectDisposedException){}catch(SocketException){}
  if(listener==server)CloseListener();
 }
 async void ProcessMessage(TcpClient socket,string local,string remote,TcpListener server){
  try{await Task.Run(()=>{
   using(socket){
    socket.ReceiveTimeout=6000;socket.SendTimeout=5000;
    using(var timeout=new Timer(_=>socket.Close(),null,15000,Timeout.Infinite))
    using(var stream=socket.GetStream()){
     var hello=ReceiveBytes(stream,greeting.Length);
     bool color=hello.SequenceEqual(colorGreeting);
     if(!color&&!hello.SequenceEqual(greeting))return;
     Peer peer=Trusted(ReadState(),local,remote);
     if(peer==null)return;
     stream.Write(hello,0,hello.Length);
     if(color){
      var fileKey=ReceiveBytes(stream,32);
      Ui(()=>{if(!exit&&listener==server)MatchFileColor(fileKey,peer.ID,null);});
      return;
     }
     byte[] id=ReceiveBytes(stream,16);
     int length=BitConverter.ToInt32(ReceiveBytes(stream,4),0);
     if(length<1||length>MaxMessage)return;
     string body=strictUtf8.GetString(ReceiveBytes(stream,length)).TrimStart();
     if(body.Length==0||body.Contains('\0'))return;
     string key=peer.ID+"-"+new Guid(id).ToString("N");
     if(OnUi(()=>{
      if(exit||listener!=server)return false;
      if(mem.Items.Any(e=>e.EntryId==key))return true;
      var receipt=new Entry{EntryId=key,Name="文字",Body=body,Device=peer.Name,DeviceId=peer.ID,When=DateTime.Now,In=true,Ok=true,Size=length};
      return Record(receipt);
     }))stream.Write(id,0,id.Length);
    }
   }
  });}catch(Exception){}finally{socket.Close();clients.Release();}
 }
 static Item TextItem(string text){
  var bytes=strictUtf8.GetBytes(text.TrimStart());
  return new Item{Name="文字",Bytes=bytes,Size=bytes.Length,Token=Guid.NewGuid()};
 }
 void RecordSent(Item item,Peer peer,string error){
  // Only a Windows direct-message acknowledgement confirms a chat delivery.
  string body=error==null&&WindowsPeer(peer)&&item.Bytes!=null?strictUtf8.GetString(item.Bytes):null;
  var entry=new Entry{Name=item.Name,File=item.TempDir==null?item.File:null,Device=peer.Name,DeviceId=peer.ID,
   Folder=item.Folder,Size=item.Size,In=false,Ok=error==null,When=DateTime.Now,Message=error,Body=body};
  if(entry.Ok&&item.TempDir!=null&&item.Thumbnail!=null)
   previews[entry]=new Preview{Image=item.Thumbnail as System.Windows.Media.Imaging.BitmapSource,RequestedWidth=972};
  Record(entry);
  if(entry.Ok&&item.Bytes==null)SendFileColor(peer,item.Name,item.Size);
 }
 string SendText(Item it,Peer peer){
  if(!WindowsPeer(peer)){
   return Copy(new Item{Name="消息-"+it.Token.ToString("N")+".txt",Bytes=it.Bytes,Size=it.Size},peer);
  }
  if(it.Size>MaxMessage)return "单条文字最多 64 KB，请分段发送";
  if(it.Size==0||it.Bytes.Contains((byte)0))return "文字为空或含无效字符";
  bool written=false;
  try{
   var state=ReadState();
   string local=state.Self.IP;
   var target=Trusted(state,local,peer.IP);
   if(target==null||target.ID!=peer.ID)return "请核对两端的 Tailscale 账号和设备状态";
   using(var socket=new TcpClient(new IPEndPoint(IPAddress.Parse(local),0))){
    lock(sync){if(cancel||exit)return "已取消";outbound=socket;}
    try{
     var pending=socket.ConnectAsync(IPAddress.Parse(peer.IP),MessagePort);
     if(!pending.Wait(4500))throw new TimeoutException();
     socket.ReceiveTimeout=10000;socket.SendTimeout=5000;
     using(var stream=socket.GetStream()){
      stream.Write(greeting,0,greeting.Length);
      if(!ReceiveBytes(stream,greeting.Length).SequenceEqual(greeting))throw new IOException();
      byte[] id=it.Token.ToByteArray();
      stream.Write(id,0,id.Length);
      written=true;
      stream.Write(BitConverter.GetBytes(it.Bytes.Length),0,4);stream.Write(it.Bytes,0,it.Bytes.Length);
      if(!ReceiveBytes(stream,16).SequenceEqual(id))throw new IOException();
      return null;
     }
    }finally{lock(sync){outbound=null;}}
   }
  }catch{
   if(cancel||exit)return "已取消";
   return written?"未收到文字回执，请核实对方记录":"文字未送达，请检查对方 TailDesk 3 和 TCP 49372";
  }
 }
 TcpClient outbound;
}
