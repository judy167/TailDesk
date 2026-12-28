using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Media;

partial class Desk {
 // Local colors never occupy a peer slot. The same hue has a dark type
 // label on white files and a pale fill for text and the device selector.
 const string SenderKey="TailDesk.SenderInk";
 sealed class Palette {
  public readonly Brush Ink,Tint;
  public Palette(Brush ink,Brush tint){Ink=ink;Tint=tint;Ink.Freeze();Tint.Freeze();}
  public Palette(string ink,string tint):this(Color(ink),Color(tint)){}
 }
 static readonly Palette localColors=new Palette("#96365B","#F8E0EA");
 static readonly Palette unknownColors=new Palette("#59565E","#EEEDEF");
 readonly List<Palette> colors=new List<Palette>{
  new Palette("#245B95","#DCEBFC"),new Palette("#98450C","#FBE4D4"),
  new Palette("#14664D","#D8EFE4"),new Palette("#6443A2","#E9E1FA"),
  new Palette("#953D36","#F9DFDC"),new Palette("#76590A","#F6EFCF"),
  new Palette("#006477","#D6EEF2"),new Palette("#4F6323","#E5EFD4")
 };
 static Brush HueBrush(double hue,int floor,int range){
  Func<double,byte> channel=offset=>{
   double k=(hue/60+offset)%6;
   return (byte)Math.Round(floor+range*Math.Max(0,Math.Min(1,Math.Abs(k-3)-1)));
  };
  return new SolidColorBrush(System.Windows.Media.Color.FromRgb(channel(0),channel(4),channel(2)));
 }
 void AddPalette(){
  // Bisect the largest gap on the hue wheel, including our own hue.
  // Generating in slot order keeps the result stable across restarts.
  var hues=colors.Concat(new[]{localColors}).Select(p=>{
   var c=((SolidColorBrush)p.Ink).Color;
   return (double)System.Drawing.Color.FromArgb(c.R,c.G,c.B).GetHue();
  }).OrderBy(h=>h).ToList();
  hues.Add(hues[0]+360);
  double gap=0,hue=0;
  for(int i=1;i<hues.Count;i++){
   double width=hues[i]-hues[i-1];
   if(width>gap){gap=width;hue=(hues[i-1]+width/2)%360;}
  }
  int variation=colors.Count%5;
  colors.Add(new Palette(HueBrush(hue,25+variation*3,83),HueBrush(hue,211+variation*2,34-variation)));
 }
 // Keep the slot independent of the peer's online status, display name and
 // selected state. Preallocate in ID order on a fresh installation.
 int ColorSlot(string id){
  if(string.IsNullOrWhiteSpace(id))return -1;
  var slots=mem.DeviceColors;
  int slot;
  if(slots.TryGetValue(id,out slot)&&slot>=0)return slot;
  slot=slots.Count;
  while(slots.ContainsValue(slot))slot++;
  slots[id]=slot;
  return slot;
 }
 Palette DeviceColors(string id){
  int slot=ColorSlot(id);
  if(slot<0||slot>=mem.DeviceColors.Count)return unknownColors;
  while(colors.Count<=slot)AddPalette();
  return colors[slot];
 }
 Palette SenderColors(Entry item){
  if(!item.In)return localColors;
  return DeviceColors(DisplaySenderId(item));
 }
 string DisplaySenderId(Entry item){
  if(!item.In)return null;
  if(!string.IsNullOrWhiteSpace(item.DeviceId))return item.DeviceId;
  if(item.Body==null&&!string.IsNullOrEmpty(item.ColorHint))return item.ColorHint;
  // Older direct text receipts include the stable peer ID before the GUID.
  string key=item.EntryId;
  Guid token;
  if(item.Body!=null&&key!=null&&key.Length>33&&key[key.Length-33]=='-'&&
     Guid.TryParseExact(key.Substring(key.Length-32),"N",out token))
   return key.Substring(0,key.Length-33);
  // Legacy names are only a visual hint. Never change reply routing or
  // assign a sender to an unlabelled file based on the selected peer.
  if(!string.IsNullOrWhiteSpace(item.Device)){
   var matches=peers.Where(p=>string.Equals(p.Name,item.Device,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
   if(matches.Length==1)return matches[0].ID;
  }
  return null;
 }
 void RefreshTints(){
  if(!win.IsVisible)return;
  var rows=history?S("History").Children:conversation.Children;
  foreach(var tile in rows.OfType<Border>()){
   var item=tile.Tag as Entry;
   if(item!=null){
    if(tile is FileTile)PaintSender((FileTile)tile,item);
    if(item.Body==null)tile.Resources[SenderKey]=SenderColors(item).Ink;
    else tile.Background=SenderColors(item).Tint;
   }
  }
 }
}
