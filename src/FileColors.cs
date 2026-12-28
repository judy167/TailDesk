using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

partial class Desk {
 // A separate greeting keeps these optional color hints out of chat on
 // older versions. No path, file bytes or claimed sender ID cross the wire.
 static readonly byte[] colorGreeting=Encoding.ASCII.GetBytes("TailDesk/F\n");
 static byte[] FileKey(string name,long size){
  using(var sha=SHA256.Create())
   return sha.ComputeHash(Encoding.UTF8.GetBytes(name+"\0"+size.ToString(CultureInfo.InvariantCulture)));
 }
 readonly SemaphoreSlim colorSends=new SemaphoreSlim(2);
 async void SendFileColor(Peer peer,string name,long size){
  if(exit||!WindowsPeer(peer)||!TailAddress(peer.IP)||listener==null)return;
  if(!await colorSends.WaitAsync(2000))return;
  try{
   if(exit||listener==null)return;
   string local=((IPEndPoint)listener.LocalEndpoint).Address.ToString();
   await Task.Run(()=>{
    var target=Trusted(ReadState(),local,peer.IP);
    if(exit||target==null||target.ID!=peer.ID)return;
    using(var socket=new TcpClient(new IPEndPoint(IPAddress.Parse(local),0))){
     if(!socket.ConnectAsync(IPAddress.Parse(target.IP),MessagePort).Wait(1800))return;
     socket.ReceiveTimeout=2500;socket.SendTimeout=1500;
     using(var stream=socket.GetStream()){
      stream.Write(colorGreeting,0,colorGreeting.Length);
      if(!ReceiveBytes(stream,colorGreeting.Length).SequenceEqual(colorGreeting))return;
      byte[] key=FileKey(name,size);
      stream.Write(key,0,key.Length);
     }
    }
   });
  }catch(Exception){/* A missing hint must never turn a successful send into a failure. */}
  finally{colorSends.Release();}
 }

 // Only live completions can be matched. Never infer identity for replies,
 // file access, or the API. Conflicting matches revert to neutral.
 sealed class ColorMatch {
  public DateTime Started=DateTime.UtcNow;
  public string PeerId;
  public Entry Receipt;
  public bool Conflict;
 }
 readonly Dictionary<string,ColorMatch> matches=new Dictionary<string,ColorMatch>();
 void MatchFileColor(byte[] key,string peerId,Entry receipt){
  string token=Convert.ToBase64String(key);
  var cutoff=DateTime.UtcNow.AddSeconds(-15);
  foreach(var old in matches.Where(x=>x.Value.Started<cutoff).Select(x=>x.Key).ToArray())matches.Remove(old);
  ColorMatch match;
  if(!matches.TryGetValue(token,out match)){
   if(matches.Count>=128)return;
   matches[token]=match=new ColorMatch();
  }
  if(receipt!=null){
   if(match.Receipt!=null)match.Conflict=true;
   else match.Receipt=receipt;
  }
  if(!string.IsNullOrEmpty(peerId)){
   if(match.PeerId!=null&&match.PeerId!=peerId)match.Conflict=true;
   match.PeerId=peerId;
  }
  var item=match.Receipt;
  if(item==null||!string.IsNullOrEmpty(item.DeviceId))return;
  string hint=match.Conflict?null:match.PeerId;
  if(item.ColorHint==hint)return;
  item.ColorHint=hint;item.SenderName=item.SenderOS=null;RememberSender(item);
  if(mem.Items.Contains(item)){Save();RefreshTints();}
 }
}
