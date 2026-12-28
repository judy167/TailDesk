using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

sealed class FileTile:Border {
 public int PreviewWeight;
}

// Adjacent files share one row in chronological order. Messages, dates and
// expanded previews break a pair and have the whole next row to themselves.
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
  for(int i=0;i<InternalChildren.Count;i++){
   var first=Compact(i);
   var second=width>=295&&first!=null?Compact(i+1):null;
   if(second!=null){
    double usable=width-Gap;
    int a=first.PreviewWeight,b=second.PreviewWeight;
    double narrow=Math.Max(138,Math.Floor(usable*(a==b ? .44 : .41)));
    double split=a>=b?usable-narrow:narrow;
    double left=Place(first,0,top,split,arrange);
    double right=Place(second,split+Gap,top,usable-split,arrange);
    top+=Math.Max(left,right);
    i++;
   }else{
    double w=first==null?width:Math.Min(width,first.PreviewWeight>=2?292:238);
    top+=Place(InternalChildren[i],0,top,w,arrange);
   }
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
