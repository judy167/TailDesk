using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

sealed class FileTile:Border {
 public int PreviewWeight;
}

// Each uninterrupted group of files has two independent column bottoms.
// Never round the shorter column up to its neighbour, even for a small gap.
sealed class Mosaic:Panel {
 const double Gap=8;
 readonly HashSet<Entry> expanded;
 public Mosaic(HashSet<Entry> expanded){this.expanded=expanded;}
 FileTile Compact(int index){
  if(index>=InternalChildren.Count)return null;
  var tile=InternalChildren[index] as FileTile;
  return tile!=null&&!expanded.Contains((Entry)tile.Tag)?tile:null;
 }
 static double Place(UIElement tile,double x,double y,double width,bool arrange){
  if(arrange)tile.Arrange(new Rect(x,y,width,tile.DesiredSize.Height));
  else tile.Measure(new Size(width,double.PositiveInfinity));
  return tile.DesiredSize.Height;
 }
 double LayoutTiles(double width,bool arrange){
  double top=0;
  for(int i=0;i<InternalChildren.Count;){
   var first=Compact(i);
   var second=width>=295&&first!=null?Compact(i+1):null;
   if(second==null){
    double w=first==null?width:Math.Min(width,first.PreviewWeight>=2?292:238);
    top+=Place(InternalChildren[i++],0,top,w,arrange);
    continue;
   }
   // Keep the column boundary fixed until a date, message or expanded
   // receipt. The 8 DIP bottom margin is already in each tile's DesiredSize.
   double usable=width-Gap;
   int a=first.PreviewWeight,b=second.PreviewWeight;
   double narrow=Math.Max(138,Math.Floor(usable*(a==b ? .44 : .41)));
   double split=a>=b?usable-narrow:narrow;
   double left=top,right=top;
   FileTile tile;
   while((tile=Compact(i))!=null){
    if(left<=right)left+=Place(tile,0,left,split,arrange);
    else right+=Place(tile,split+Gap,right,usable-split,arrange);
    i++;
   }
   top=Math.Max(left,right);
  }
  return top;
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
