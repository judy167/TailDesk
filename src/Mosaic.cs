using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

// Consecutive files share two columns. Dates, messages and expanded previews
// clear both columns, so a file never moves across a message boundary.
sealed class Mosaic:Panel {
 const double Gap=8;
 readonly HashSet<Entry> expanded;
 public Mosaic(HashSet<Entry> expanded){this.expanded=expanded;}
 bool Compact(int index){
  if(index<0||index>=InternalChildren.Count)return false;
  var entry=((FrameworkElement)InternalChildren[index]).Tag as Entry;
  return entry!=null&&entry.Body==null&&!expanded.Contains(entry);
 }
 double LayoutTiles(double width,bool arrange){
  double left=0,right=0;
  double col=Math.Floor((width-Gap)/2);
  for(int i=0;i<InternalChildren.Count;i++){
   var child=(FrameworkElement)InternalChildren[i];
   var entry=child.Tag as Entry;
   bool pair=width>=295&&Compact(i)&&(Compact(i-1)||Compact(i+1));
   bool onRight=pair&&(right<left||right==left&&!entry.In);
   double x=onRight?col+Gap:0;
   double y=pair?Math.Min(left,right):Math.Max(left,right);
   double w=pair?col:width;
   if(!pair&&Compact(i)){
    // Keep an isolated file aligned with the sender's chat bubbles.
    w=Math.Min(width,262);
    x=entry.In?0:width-w;
   }
   if(arrange)child.Arrange(new Rect(x,y,w,child.DesiredSize.Height));
   else child.Measure(new Size(w,double.PositiveInfinity));
   // Each bubble already carries its own bottom margin.
   double bottom=y+child.DesiredSize.Height;
   if(!onRight)left=bottom;
   if(!pair||onRight)right=bottom;
  }
  return Math.Max(left,right);
 }
 protected override Size MeasureOverride(Size available){
  double width=double.IsInfinity(available.Width)?340:available.Width;
  return new Size(width,LayoutTiles(width,false));
 }
 protected override Size ArrangeOverride(Size size){
  LayoutTiles(size.Width,true);
  return size;
 }
}
