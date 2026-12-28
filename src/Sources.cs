using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Desk {
 // Availability is transient. Keep the archive untouched when a drive is
 // disconnected, a file moves, or a temporary clipboard attachment expires.
 readonly HashSet<Entry> availableFiles=new HashSet<Entry>();
 readonly DispatcherTimer sourceTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
 bool checkingSources,checkAllAgain;
 void WatchSources(){
  sourceTimer.Tick+=(s,e)=>{if(!history)CheckSources(false);};
  win.IsVisibleChanged+=(s,e)=>{
   if(win.IsVisible)sourceTimer.Start();else sourceTimer.Stop();
  };
 }
 void SourceUnavailable(Entry item){
  if(!availableFiles.Remove(item))return;
  expanded.Remove(item);
  previews[item]=new Preview{Missing=true};
  if(win.IsVisible&&!history)DrawCards();
 }
 async void CheckSources(bool all=true){
  if(exit)return;
  if(checkingSources){checkAllAgain|=all;return;}
  // Revalidate history on reveal. While visible, only poll loaded cards.
  var entries=all?mem.Items.Where(e=>e.Ok&&e.Body==null&&!string.IsNullOrEmpty(e.File)).ToArray()
                 :conversation.Children.OfType<FileTile>().Select(t=>(Entry)t.Tag).ToArray();
  if(entries.Length==0)return;
  checkingSources=true;
  string directory=inbox;
  try{
   var found=await FolderOperation(()=>entries.Select(e=>e.In?CanRead(e):SameSource(e)).ToArray());
   if(exit||directory!=inbox)return;
   bool changed=false;
   var retained=new HashSet<Entry>(mem.Items);
   for(int i=0;i<entries.Length;i++){
    var e=entries[i];
    if(!retained.Contains(e)||found[i]==availableFiles.Contains(e))continue;
    if(found[i])availableFiles.Add(e);
    else{availableFiles.Remove(e);expanded.Remove(e);}
    previews.Remove(e);changed=true;
   }
   if(changed&&win.IsVisible&&!history)DrawCards();
  }catch(TimeoutException){/* A slow volume cannot establish that the source is gone. */}
  finally{
   checkingSources=false;
   if(checkAllAgain){checkAllAgain=false;CheckSources();}
  }
 }
}
