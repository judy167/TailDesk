using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

// A single view with separate navigation and acceptance actions for directories.
partial class Desk {
 string browsePath;
 class Choice {
  public string FileName{get;set;}
  public string FullPath{get;set;}
  public string Kind{get;set;}
  public string Modified{get;set;}
  public bool IsFolder{get;set;}
  public override string ToString(){return FileName;}
 }
 static Choice[] ChoicesIn(string path){
  var entries=new List<Choice>();
  foreach(var f in new DirectoryInfo(path).EnumerateFileSystemInfos()){
   try{
    var attrs=f.Attributes;
    if((attrs&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;
    bool dir=(attrs&FileAttributes.Directory)!=0;
    entries.Add(new Choice{FileName=f.Name,FullPath=f.FullName,IsFolder=dir,
     Kind=dir?"文件夹":Size(((FileInfo)f).Length),Modified=f.LastWriteTime.ToString("yyyy-MM-dd  HH:mm")});
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  return entries.OrderByDescending(f=>f.IsFolder).ThenBy(f=>f.FileName,StringComparer.CurrentCultureIgnoreCase).ToArray();
 }
 static GridViewColumn Column(string title,string property,double width){
  return new GridViewColumn{Header=title,Width=width,DisplayMemberBinding=new System.Windows.Data.Binding(property)};
 }
 void Pick(){
  if(busy||dialog)return;
  if(history)Tab(false);
  var device=peers.FirstOrDefault(x=>x.ID==selected&&x.Ready);
  var box=new Window{Owner=win,Title="选择文件和文件夹",Width=740,Height=492,MinWidth=510,MinHeight=345,
   WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Color("#FAF9FA"),FontFamily=win.FontFamily,
   FontSize=13,ShowInTaskbar=false};
  box.Resources=win.Resources;
  var layout=new DockPanel{Margin=new Thickness(14)};box.Content=layout;
  var bar=new DockPanel{Margin=Gap(0,0,0,10)};DockPanel.SetDock(bar,Dock.Top);layout.Children.Add(bar);
  var up=Small("上一级",null);bar.Children.Add(up);
  var address=new TextBox{Padding=Gap(9,5,9,5),VerticalContentAlignment=VerticalAlignment.Center,Margin=Gap(8,0,0,0),BorderBrush=Color("#DCDADC")};
  bar.Children.Add(address);
  var foot=new DockPanel{Margin=Gap(0,11,0,0)};DockPanel.SetDock(foot,Dock.Bottom);layout.Children.Add(foot);
  var accept=Small(device==null?"添加附件":"发送给 "+device.Name,null);accept.Background=Color("#302E33");accept.Foreground=Brushes.White;
  accept.Padding=Gap(16,7,16,7);DockPanel.SetDock(accept,Dock.Right);foot.Children.Add(accept);
  var dismiss=Small("取消",()=>box.DialogResult=false);dismiss.IsCancel=true;DockPanel.SetDock(dismiss,Dock.Right);foot.Children.Add(dismiss);
  var note=Label("",12,"#635F64");foot.Children.Add(note);
  var places=new StackPanel{Width=96,Margin=Gap(0,0,12,0)};
  layout.Children.Add(new ScrollViewer{Content=places,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
  var grid=new GridView{AllowsColumnReorder=false};
  var name=new GridViewColumn{Header="名称",Width=270,CellTemplate=(DataTemplate)win.Resources["choice"]};
  grid.Columns.Add(name);grid.Columns.Add(Column("修改日期","Modified",150));grid.Columns.Add(Column("类型 / 大小","Kind",98));
  var list=new ListView{View=grid,SelectionMode=SelectionMode.Extended,BorderBrush=Color("#E5E3E5"),Padding=new Thickness(3)};
  list.ItemContainerStyle=(Style)win.Resources["choiceRow"];
  list.SizeChanged+=(s,e)=>name.Width=Math.Max(170,list.ActualWidth-284);
  layout.Children.Add(list);
  string currentPath=null;int generation=0;string[] paths=null;
  const string hint="双击进入文件夹，按住 Ctrl 可多选";
  Action<string> visit=async path=>{
   int request=++generation;
   accept.IsEnabled=list.IsEnabled=false;note.Text="正在读取…";
   try{
    string full=Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
    var rows=await Task.Run(()=>ChoicesIn(full));
    if(request!=generation)return;
    currentPath=full;address.Text=full;list.ItemsSource=rows;note.Text=hint;
    if(rows.Length>0)list.ScrollIntoView(rows[0]);
   }catch{if(request==generation){note.Text="无法打开此目录";address.Text=currentPath??path;}}
   finally{if(request==generation){list.IsEnabled=true;accept.IsEnabled=list.SelectedItems.Count>0;list.Focus();}}
  };
  Action<string,string> place=(title,path)=>{
   var b=Small(title,()=>visit(path));b.HorizontalContentAlignment=HorizontalAlignment.Left;b.ToolTip=path;places.Children.Add(b);
  };
  place("桌面",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
  place("下载",folder);place("文档",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));place("收件",inbox);
  foreach(string drive in Environment.GetLogicalDrives())place(drive,drive);
  up.Click+=(s,e)=>{if(currentPath!=null){var parent=Directory.GetParent(currentPath);if(parent!=null)visit(parent.FullName);}};
  Action confirm=()=>{
   if(!list.IsEnabled||list.SelectedItems.Count==0)return;
   paths=list.SelectedItems.Cast<Choice>().Select(c=>c.FullPath).ToArray();
   browsePath=currentPath;box.DialogResult=true;
  };
  accept.Click+=(s,e)=>confirm();
  list.SelectionChanged+=(s,e)=>{
   int n=list.SelectedItems.Count;
   accept.IsEnabled=n!=0&&list.IsEnabled;note.Text=n==0?hint:"已选 "+n+" 项 · 文件夹将打包成 ZIP";
  };
  Action<Choice> open=choice=>{if(choice.IsFolder)visit(choice.FullPath);else confirm();};
  list.MouseDoubleClick+=(s,e)=>{
   var row=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListViewItem;
   if(row==null||e.ChangedButton!=MouseButton.Left)return;
   e.Handled=true;
   var choice=(Choice)row.Content;
   open(choice);
  };
  box.PreviewKeyDown+=(s,e)=>{
   if(e.Key==Key.L&&Keyboard.Modifiers==ModifierKeys.Control){address.Focus();address.SelectAll();e.Handled=true;}
   if(e.Key==Key.Back&&list.IsKeyboardFocusWithin){up.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;}
   if(e.Key!=Key.Enter)return;
   if(address.IsKeyboardFocusWithin){e.Handled=true;visit(address.Text);}
   else if(list.IsKeyboardFocusWithin){e.Handled=true;confirm();}
  };
  box.Loaded+=(s,e)=>visit(browsePath??folder);
#if TEST
  if(testing)ExercisePicker(box,list,accept,open);
#endif
  dialog=true;
  try{
   if(box.ShowDialog()!=true||paths==null)return;
   int before=items.Count;Add(paths);
   if(device!=null&&device.ID==selected&&items.Count==before+paths.Length&&B("Send").IsEnabled)Send();
  }finally{dialog=false;}
 }
}
