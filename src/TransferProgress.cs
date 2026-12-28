using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// One Taildrop request. All observations and UI updates run on the dispatcher.
sealed class TransferMeter {
 readonly string peer,name;
 readonly DateTime started=DateTime.UtcNow;
 readonly Stopwatch clock=Stopwatch.StartNew();
 string id;
 double lastChange,rate;
 public long Total{get;private set;}
 public long Sent{get;private set;}
 public bool Complete{get;private set;}
 public double Elapsed{get{return clock.Elapsed.TotalSeconds;}}
 public double Percent{get{return Complete?100:Total<=0?0:Math.Min(99.9,100.0*Sent/Total);}}
 public TransferMeter(string peerId,string fileName,long length){
  peer=peerId;name=fileName;Total=length;
 }
 bool Matches(Part part){
  if(part==null||part.Finished||part.PeerID!=peer||string.IsNullOrEmpty(part.Name))return false;
  if(id!=null&&part.ID!=id)return false;
  // Single-file PUT notifications can carry a URL-escaped path segment.
  // A literal '+' in a filename is not a space. Decode once only.
  if(part.Name!=name&&Uri.UnescapeDataString(part.Name)!=name)return false;
  DateTime stamp;
  return string.IsNullOrEmpty(part.Started)||
   (DateTime.TryParse(part.Started,CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal,out stamp)
    &&stamp.ToUniversalTime()>=started.AddMilliseconds(-100));
 }
 public bool Update(Part[] files){return Update(files,Elapsed);}
 public bool Update(Part[] files,double now){
  if(Complete)return false;
  // The bus lists older transfers first. Bind to one ID even at zero bytes.
  for(int i=files.Length-1;i>=0;i--){
   var part=files[i];
   if(!Matches(part))continue;
   if(!string.IsNullOrEmpty(part.ID))id=part.ID;
   if(part.DeclaredSize>0&&Sent==0)Total=part.DeclaredSize;
   long bytes=Math.Min(Total,part.Sent);
   if(bytes<=Sent)return false;
   var interval=now-lastChange;
   rate=(bytes-Sent)/Math.Max(.001,interval);
   lastChange=now;Sent=bytes;
   return true;
  }
  return false;
 }
 public long Speed(double now){
  return !Complete&&now-lastChange>=2.5?0:(long)rate;
 }
 public void Finish(){
  clock.Stop();Sent=Total;Complete=true;
  rate=Total/Math.Max(.001,Elapsed);
 }
}

partial class Desk {
 TransferMeter meter;
 DispatcherTimer progressTimer;
 void StartProgress(Item wire,Peer peer){
  meter=new TransferMeter(peer.ID,wire.Name,wire.Size);
  Note("正在发送 "+sendLabel);
  Get<ProgressBar>("Progress").Visibility=Visibility.Visible;
  S("TransferStats").Visibility=Visibility.Visible;
  PaintProgress();
  if(progressTimer==null){
   progressTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
   progressTimer.Tick+=(s,e)=>{if(meter!=null&&win.IsVisible)PaintProgress();};
  }
  progressTimer.Start();
 }
 void PaintProgress(){
  var bar=Get<ProgressBar>("Progress");
  bar.Value=meter.Percent;
  string percent=Math.Floor(meter.Percent).ToString("0")+"%";
  string speed=Size(meter.Speed(meter.Elapsed))+"/s";
  if(!meter.Complete&&meter.Sent==0&&meter.Total>0&&meter.Elapsed>3){
   speed="等待进度";
  }
  if(T("Percent").Text!=percent)T("Percent").Text=percent;
  if(T("Speed").Text!=speed)T("Speed").Text=speed;
  string tip=sendLabel+"\n"+Size(meter.Sent)+" / "+Size(meter.Total)+(meter.Complete?"  ·  平均速度":"  ·  当前速度");
  if(!Equals(bar.ToolTip,tip))S("TransferStats").ToolTip=bar.ToolTip=tip;
 }
 async void CompleteProgress(){
  if(meter==null)return;
  progressTimer.Stop();
  var done=meter;
  done.Finish();PaintProgress();
  await Task.Delay(1500);
  if(!exit&&meter==done)ResetProgress();
 }
 void ResetProgress(){
  if(progressTimer!=null)progressTimer.Stop();
  meter=null;
  var bar=Get<ProgressBar>("Progress");bar.Value=0;bar.ToolTip=null;
  bar.Visibility=S("TransferStats").Visibility=Visibility.Collapsed;
  S("TransferStats").ToolTip=null;
  T("Percent").Text=T("Speed").Text="";
 }
}
