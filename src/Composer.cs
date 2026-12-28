using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;

partial class Desk {
 readonly HashSet<Item> marked=new HashSet<Item>();
 Item anchor;
 readonly SemaphoreSlim thumbs=new SemaphoreSlim(2);
 void InitComposer(){
  Click("CopyItems",CopyMarked);
  Click("RemoveItems",()=>RemoveItems(marked.Count>0?marked.ToArray():items.ToArray()));
  draft.PreviewMouseLeftButtonDown+=(s,e)=>ClearMarks();
  draft.GotKeyboardFocus+=(s,e)=>ClearMarks();
  draft.TextChanged+=(s,e)=>{
   T("DropTitle").Visibility=Vis(draft.Text.Length==0);
   Uri uri;string value=draft.Text.Trim();
   bool link=value.Length<8192&&value.IndexOfAny(new[]{' ','\t','\r','\n'})<0&&Uri.TryCreate(value,UriKind.Absolute,out uri)&&(uri.Scheme=="https"||uri.Scheme=="http");
   T("LinkMark").Visibility=Vis(link);draft.Margin=Gap(link?21:0,0,0,0);
   draft.Foreground=Color(link?"#355A78":"#241E22");
   if(!busy){ClearMarks();lastNote="";Footer();}
  };
  // TextBox's built-in Paste is disabled for clipboard data that lacks plain text.
  var menu=new ContextMenu();
  menu.Items.Add(new MenuItem{Header="剪切",Command=ApplicationCommands.Cut,CommandTarget=draft});
  menu.Items.Add(new MenuItem{Header="复制",Command=ApplicationCommands.Copy,CommandTarget=draft});
  var paste=new MenuItem{Header="粘贴",InputGestureText="Ctrl+V"};
  paste.Click+=(s,e)=>PasteClipboard(false);menu.Items.Add(paste);
  draft.ContextMenu=menu;
  DataObject.AddPastingHandler(draft,(s,e)=>{
   if(Accepts(e.SourceDataObject)){e.CancelCommand();try{Insert(e.SourceDataObject);}catch{Note("无法粘贴此内容");}}
  });
 }
 bool AttachmentKey(KeyEventArgs e){
  var mods=Keyboard.Modifiers;
  if(e.Key==Key.Insert&&mods==ModifierKeys.Shift){PasteClipboard(false);return true;}
  if(e.Key==Key.V&&mods==(ModifierKeys.Control|ModifierKeys.Shift)){PasteClipboard(true);return true;}
  if(items.Count==0)return false;
  if(e.Key==Key.Enter&&mods==ModifierKeys.None&&Get<WrapPanel>("Queue").IsKeyboardFocusWithin){
   return ComposerEnter(mods);
  }
  if(marked.Count==0)return false;
  if(mods==ModifierKeys.Control&&e.Key==Key.C){CopyMarked();return true;}
  if(mods!=ModifierKeys.None)return false;
  if(e.Key==Key.Delete||e.Key==Key.Back){RemoveItems(marked.ToArray());return true;}
  if(e.Key==Key.Escape){ClearMarks();draft.Focus();return true;}
  return false;
 }
 void ClearMarks(){
  if(marked.Count==0)return;
  marked.Clear();anchor=null;DrawQueue();
 }
 void SelectItem(Item it,ModifierKeys mods){
  if(busy)return;
  int end=items.IndexOf(it),start=items.IndexOf(anchor);
  if(end<0)return;
  bool range=(mods&ModifierKeys.Shift)!=0&&start>=0;
  bool toggle=(mods&ModifierKeys.Control)!=0;
  bool already=marked.Contains(it)&&(marked.Count==1||toggle);
  if(!toggle)marked.Clear();
  if(range){
   for(int i=Math.Min(start,end);i<=Math.Max(start,end);i++)marked.Add(items[i]);
  }else{
   if(already)marked.Remove(it);else marked.Add(it);
   anchor=it;
  }
  DrawQueue();Get<WrapPanel>("Queue").Focus();
 }
 void RemoveItems(Item[] removing){
  if(busy)return;
  foreach(var it in removing){if(items.Remove(it))ReleaseTemp(it,false);marked.Remove(it);}
  if(!items.Contains(anchor))anchor=null;
  lastNote="";DrawQueue();
  if(marked.Count==0)draft.Focus();
 }
 DataObject MarkedData(){
  var paths=new System.Collections.Specialized.StringCollection();
  foreach(var it in items.Where(marked.Contains)){
   if(it.File==null||(!File.Exists(it.File)&&!Directory.Exists(it.File)))throw new FileNotFoundException();
   paths.Add(it.File);
  }
  var data=new DataObject();data.SetFileDropList(paths);
  if(marked.Count==1&&marked.First().Shot){
   using(var stream=File.OpenRead(paths[0])){
    var image=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
    data.SetImage(image.Frames[0]);
   }
  }
  return data;
 }
 void CopyMarked(){
  if(busy||marked.Count==0)return;
  try{
   Clipboard.SetDataObject(MarkedData(),true);
   copiedTemps.Clear();copiedTemps.UnionWith(marked.Where(i=>i.TempDir!=null));
   SweepTemps();
   Note("已复制 "+marked.Count+" 项");ClearSuccess(lastNote);
  }catch{Note("复制失败，请检查文件是否仍在原处");}
 }
 void Add(IEnumerable<string> paths){
  if(busy)return;
  AddAttachments(paths.Select(TryAttachment));
 }
 static Item TryAttachment(string path){
  try{return Attachment(path);}catch{return null;}
 }
 void AddAttachments(IEnumerable<Item> attachments){
  if(history)Tab(false);
  int skipped=0;
  var known=new HashSet<string>(items.Select(i=>i.File),StringComparer.OrdinalIgnoreCase);
  foreach(var it in attachments){
   try{
    if(it==null||!known.Add(it.File)){skipped++;continue;}
    var cached=temporary.FirstOrDefault(i=>i.File.Equals(it.File,StringComparison.OrdinalIgnoreCase));
    Enqueue(cached??it);
   }catch{skipped++;}
  }
  Added(skipped);
 }
 void Enqueue(Item it){
  items.Add(it);
  if(it.TempDir!=null)temporary.Add(it);
  if(Kind(it.Name)=="图片"&&!it.Folder&&it.Thumbnail==null&&it.Size<=67108864)LoadThumb(it);
 }
 async void LoadThumb(Item it){
  await thumbs.WaitAsync();
  try{
   if(!items.Contains(it)||exit)return;
   var thumb=await Task.Run(()=>{
    using(var stream=new FileStream(it.File,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
     var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
     image.StreamSource=stream;image.DecodePixelWidth=72;image.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
     image.EndInit();image.Freeze();return image;
    }
   });
   it.Thumbnail=thumb;
   if(!exit&&items.Contains(it)){
    foreach(var tile in Get<WrapPanel>("Queue").Children.OfType<Border>())
     if(tile.Tag==it){var row=(StackPanel)tile.Child;row.Children.RemoveAt(0);row.Children.Insert(0,Badge(it));break;}
   }
  }catch{}finally{thumbs.Release();if(!items.Contains(it))ReleaseTemp(it,false);}
 }
 void Added(int skipped){
  marked.Clear();anchor=null;
  lastNote=skipped==0?"":"跳过 "+skipped+" 个重复项、链接或不可读取项";DrawQueue();
  if(!testing)draft.Focus();
  Get<ScrollViewer>("Filled").ScrollToEnd();
 }
 static string Category(Item it){return it.Bytes!=null?"消息":it.Folder?"文件夹":it.Shot?"截图":Kind(it.Name);}
 static FrameworkElement Badge(Item it){
  string type=Category(it),ink="#545861",bg="#E6E8EB",icon="\uE7C3";
  if(it.Thumbnail!=null)return new Border{Width=29,Height=30,CornerRadius=new CornerRadius(6),Background=new ImageBrush(it.Thumbnail){Stretch=Stretch.UniformToFill}};
  switch(type){
   case "PDF":ink="#9D4742";bg="#F3E5E2";icon="\uEA90";break;
   case "图片":case "截图":ink="#466C64";bg="#E1EDE8";icon="\uEB9F";break;
   case "文件夹":ink="#86632A";bg="#F5EBD9";icon="\uE838";break;
   case "压缩包":ink="#82632E";bg="#F1E9DD";icon="\uE7B8";break;
   case "视频":icon="\uE714";ink="#665886";bg="#EBE8F4";break;
   case "音频":icon="\uE8D6";ink="#7E5170";bg="#F0E5ED";break;
   case "表格":icon="\uE80A";ink="#386B56";bg="#E1EDE6";break;
   case "演示文稿":icon="\uE7F4";ink="#8C4F34";bg="#F5E8DE";break;
   case "代码":icon="\uE943";break;
   case "安装包":icon="\uE74C";break;
   case "消息":icon="\uE8C8";break;
   case "文本":case "文档":icon="\uE8A5";ink="#3A6085";bg="#E2EAF3";break;
  }
  return new Border{Width=29,Height=30,CornerRadius=new CornerRadius(7),Background=Color(bg),Child=Glyph(icon,16,ink)};
 }
 void DrawQueue(){
  var list=Get<WrapPanel>("Queue");list.Children.Clear();
  marked.IntersectWith(items);
  if(!items.Contains(anchor))anchor=null;
  foreach(var it in items){
   bool chosen=marked.Contains(it);
   string type=Category(it);
   string title=it.Bytes!=null?"文字消息":it.Folder?Path.GetFileName(it.File):it.Name;
   string ext=Path.GetExtension(title).TrimStart('.').ToUpperInvariant();
   string label=it.Folder?"文件夹 → ZIP":it.Bytes!=null?"文字":it.Shot?"截图":ext.Length==0?"无扩展名":ext;
   string tip=title+"\n"+(it.Folder?"打包为 "+it.Name:type+" · "+Size(it.Size))+(it.TempDir==null&&it.File!=null?"\n"+it.File:"");
   var b=new Border{Tag=it,Width=150,Height=45,CornerRadius=new CornerRadius(11),BorderThickness=new Thickness(1),
    BorderBrush=Color(chosen?"#645F69":"#0A292530"),Background=Color(chosen?"#E7E5EB":current==it?"#E6ECE7":"#F7F6F7"),
    Padding=Gap(5,4,2,4),Margin=Gap(0,0,5,4),ToolTip=tip,Cursor=Cursors.Hand};
   ToolTipService.SetInitialShowDelay(b,180);ToolTipService.SetShowDuration(b,30000);
   var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   row.Children.Add(Badge(it));
   var desc=new StackPanel{Margin=Gap(6,0,1,0),Width=82,VerticalAlignment=VerticalAlignment.Center};
   desc.Children.Add(Label(it.Shot?"截图 "+it.Captured.Value.ToString("HH:mm:ss"):title,12,"#302D33",true));
   desc.Children.Add(Label((it.Shot?"PNG":label)+(it.Folder||it.Bytes!=null?"":" · "+Size(it.Size)),10,"#69646C"));
   row.Children.Add(desc);
   var x=new Button{Style=(Style)win.Resources["square"],Content="\uE8BB",FontSize=10,Width=21,Height=23,IsEnabled=!busy,ToolTip="移除 "+title};
   AutomationProperties.SetName(x,"移除 "+title);
   x.Click+=(s,e)=>RemoveItems(new[]{it});
   row.Children.Add(x);b.Child=row;
   b.MouseLeftButtonDown+=(s,e)=>{if(!busy&&!x.IsMouseOver){e.Handled=true;SelectItem(it,Keyboard.Modifiers);}};
   AutomationProperties.SetName(b,title+(chosen?" 已选":""));
   list.Children.Add(b);
  }
  Get<ScrollViewer>("Filled").Visibility=Vis(items.Count!=0);
  Get<DockPanel>("Tools").Visibility=Vis(!busy&&(items.Count>1||marked.Count!=0));
  T("Count").Text="待发 "+items.Count+" 个附件"+(marked.Count>0?"  ·  已选 "+marked.Count+" 个":"");
  B("CopyItems").Visibility=Vis(marked.Count>0);
  B("RemoveItems").Content=marked.Count>0?"移除":"清空";
  B("RemoveItems").ToolTip=marked.Count>0?"移除所选附件":"清空全部附件";
  B("Pick").IsEnabled=!busy;
  if(!busy)Footer();
 }
}
