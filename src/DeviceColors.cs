using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Media;

partial class Desk {
 static readonly string[] devicePalette={
  "#DCEBFC","#FBE4D4","#D8EFE4","#E9E1FA","#F8E0EA","#F6EFCF","#D6EEF2","#E5EFD4"
 };
 readonly Dictionary<int,Brush> swatches=new Dictionary<int,Brush>();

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
 Brush DeviceTint(string id){
  int slot=ColorSlot(id);
  if(slot<0)return Brushes.White;
  Brush tint;
  if(swatches.TryGetValue(slot,out tint))return tint;
  if(slot<devicePalette.Length)tint=Color(devicePalette[slot]);
  else{
   // Additional devices get distinct low-saturation shades.
   double hue=slot*2.39996323;
   Func<double,byte> channel=offset=>(byte)Math.Round(229+19*Math.Cos(hue+offset));
   tint=new SolidColorBrush(System.Windows.Media.Color.FromRgb(channel(0),channel(2.0944),channel(4.1888)));
  }
  tint.Freeze();swatches[slot]=tint;return tint;
 }
 Brush EntryTint(Entry item){
  if(!string.IsNullOrWhiteSpace(item.DeviceId))return DeviceTint(item.DeviceId);
  if(item.In&&item.Body==null&&!string.IsNullOrEmpty(item.ColorHint))return DeviceTint(item.ColorHint);
  // Older direct text receipts include the stable peer ID before the GUID.
  string key=item.EntryId;
  Guid token;
  if(item.In&&item.Body!=null&&key!=null&&key.Length>33&&key[key.Length-33]=='-'&&
     Guid.TryParseExact(key.Substring(key.Length-32),"N",out token))
   return DeviceTint(key.Substring(0,key.Length-33));
  // Legacy names are only a visual hint. Never change reply routing or
  // assign a sender to an unlabelled file based on the selected peer.
  if(!string.IsNullOrWhiteSpace(item.Device)){
   var matches=peers.Where(p=>string.Equals(p.Name,item.Device,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
   if(matches.Length==1)return DeviceTint(matches[0].ID);
  }
  return Brushes.White;
 }
 void RefreshTints(){
  if(!win.IsVisible)return;
  var rows=history?S("History").Children:conversation.Children;
  foreach(var tile in rows.OfType<Border>()){
   var item=tile.Tag as Entry;
   if(item!=null&&string.IsNullOrEmpty(item.DeviceId))tile.Background=EntryTint(item);
  }
 }
}
