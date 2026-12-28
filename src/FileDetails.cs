using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

partial class Desk {
 string localName=testing?"Laptop":Environment.MachineName;
 static FrameworkElement MonitorIcon(Brush ink,double width){
  return new System.Windows.Shapes.Path{
   Width=width,Height=width*16/18,VerticalAlignment=VerticalAlignment.Center,Stroke=ink,
   Stretch=Stretch.Uniform,StrokeThickness=width>=18?1.5:1.25,
   StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
   Data=Geometry.Parse("M3,1 H15 Q17,1 17,3 V10 Q17,12 15,12 H3 Q1,12 1,10 V3 Q1,1 3,1 Z M9,12 V15 M5,15 H13")};
 }
 Button PrimaryFileButton(string text,Action click){
  var b=Small(text,click);b.Background=Color("#2F2A2E");b.Foreground=Brushes.White;
  return b;
 }
 // Display-only snapshot for peers which later leave the network. Never
 // replace a file receipt's authenticated device or its reply target.
 bool RememberSender(Entry item){
  if(!item.In||item.Body!=null)return false;
  string id=DisplaySenderId(item);
  var peer=string.IsNullOrEmpty(id)?null:peers.FirstOrDefault(p=>p.ID==id);
  if(peer==null||item.SenderName==peer.Name&&item.SenderOS==peer.OS)return false;
  item.SenderName=peer.Name;item.SenderOS=peer.OS;
  return true;
 }
 void PaintSender(FileTile tile,Entry item){
  var badge=tile.SenderBadge;
  string id=DisplaySenderId(item);
  var peer=string.IsNullOrEmpty(id)?null:peers.FirstOrDefault(p=>p.ID==id);
  var os=!item.In?"Windows":peer!=null?peer.OS:id==null?null:item.SenderOS;
  string name=!item.In?localName:peer!=null?peer.Name:id==null?item.Device:item.SenderName??item.Device;
  var phone=PhonePlatform(os);
  var ink=SenderColors(item).Ink;
  if(phone!=null||string.IsNullOrEmpty(os)){
   var label=Label(phone??"未知",11,"#59565E",true);label.Foreground=ink;
   badge.Child=label;
  }else badge.Child=MonitorIcon(ink,15);
  string detail=string.IsNullOrWhiteSpace(name)?(id??"未记录发送设备"):name;
  if(!item.In)detail="本机 · "+detail;
  else if(!string.IsNullOrEmpty(item.ColorHint)&&string.IsNullOrEmpty(item.DeviceId))detail="匹配来源 · "+detail;
  if(!string.IsNullOrWhiteSpace(os))detail+=" · "+(phone??os);
  badge.ToolTip=detail;
  AutomationProperties.SetName(badge,"发送方 "+detail);
 }
 DockPanel FileDetails(FileTile tile,Entry item){
  var line=new DockPanel{Margin=Gap(0,5,0,2),MinHeight=17};
  var badge=tile.SenderBadge=new Border{Background=Brushes.Transparent,VerticalAlignment=VerticalAlignment.Center,Padding=Gap(5,1,0,1)};
  ToolTipService.SetInitialShowDelay(badge,180);
  PaintSender(tile,item);
  DockPanel.SetDock(badge,Dock.Right);line.Children.Add(badge);
  double kb=Math.Max(0,item.Size)/1024d;
  string text=kb>0&&kb<.01?"<0.01":kb<1?kb.ToString("0.##"):kb.ToString("#,0.#");
  var size=Label(text+" KB",11,"#69636A");
  size.ToolTip=item.Size.ToString("N0")+" 字节";
  line.Children.Add(size);
  return line;
 }
}
