using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class Desk {
 int limit=18,unseen;
 bool followLatest=true;
 bool InConversation(Entry e){
  return e.Ok&&(e.Body!=null||availableFiles.Contains(e)&&(!e.In||InInbox(e)));
 }
 void ReplyTo(Entry e){
  if(busy||string.IsNullOrEmpty(e.DeviceId))return;
  var peer=peers.FirstOrDefault(p=>p.ID==e.DeviceId&&p.Ready);
  if(peer==null){Note("这台设备暂时无法接收");return;}
  selected=peer.ID;lastNote="";DrawPeers();Footer();
  var b=S("Devices").Children.OfType<Button>().FirstOrDefault(button=>button.Tag as Peer==peer);
  if(b!=null)b.BringIntoView();
  draft.Focus();draft.CaretIndex=draft.Text.Length;
 }
 TextBlock CardTime(Entry item,string ink){
  var clock=Label(item.When.ToLocalTime().ToString("HH:mm"),11,ink);
  if(!history&&!string.IsNullOrEmpty(item.DeviceId)){
   clock.ToolTip="点击切换回复设备";
   clock.Background=Brushes.Transparent;clock.Cursor=Cursors.Hand;
   clock.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;ReplyTo(item);};
  }
  return clock;
 }
 Border Bubble(Entry item,StackPanel panel,Button copy){
  var header=new DockPanel{Margin=Gap(1,0,1,4)};
  DockPanel.SetDock(copy,Dock.Right);header.Children.Add(copy);
  var clock=CardTime(item,"#655F68");
  clock.HorizontalAlignment=HorizontalAlignment.Left;
  header.Children.Add(clock);panel.Children.Insert(0,header);
  return new Border{Tag=item,Child=panel,Background=SenderColors(item).Tint,
   HorizontalAlignment=item.In?HorizontalAlignment.Left:HorizontalAlignment.Right,MaxWidth=284,
   Margin=Gap(0,0,0,8),Padding=Gap(11,8,11,9),
   CornerRadius=item.In?new CornerRadius(15,15,15,4):new CornerRadius(15,15,4,15)};
 }
 Mosaic conversation;
 void InitConversation(){
  conversation=new Mosaic();
  S("Cards").Children.Add(conversation);
  Click("Earlier",LoadEarlier);Click("Latest",ToLatest);
  T("LogName").MouseLeftButtonUp+=(s,e)=>{
   if(history)return;
   var oldest=mem.Items.LastOrDefault(x=>x.In&&x.Pending&&InConversation(x));
   if(oldest!=null)ShowEntry(oldest);
  };
  var flow=Get<ScrollViewer>("Flow");
  flow.ScrollChanged+=(s,e)=>{
   if(history||e.OriginalSource!=flow)return;
   bool resized=e.ExtentHeightChange!=0||e.ViewportHeightChange!=0;
   if(resized&&followLatest){flow.ScrollToBottom();return;}
   if(!resized||flow.VerticalOffset>=flow.ScrollableHeight-2){
    followLatest=flow.VerticalOffset>=flow.ScrollableHeight-2;
    if(followLatest)unseen=0;
    UpdateLatest();
   }
  };
 }
 void UpdateLatest(){
  B("Latest").Content=unseen==0?"↓ 最新":"↓ "+unseen+" 条新消息";
  B("Latest").Visibility=Vis(!history&&!followLatest);
 }
 void ToLatest(){
  followLatest=true;unseen=0;UpdateLatest();
  Get<ScrollViewer>("Flow").ScrollToBottom();
 }
 void LoadEarlier(){
  var flow=Get<ScrollViewer>("Flow");
  double offset=flow.VerticalOffset,extent=flow.ExtentHeight;
  limit+=18;followLatest=false;DrawCards();CheckSources();
  win.UpdateLayout();
  flow.ScrollToVerticalOffset(offset+Math.Max(0,flow.ExtentHeight-extent));UpdateLatest();
 }
 void ShowEntry(Entry entry){
  if(!InConversation(entry))return;
  limit=Math.Max(limit,mem.Items.Where(InConversation).TakeWhile(x=>x!=entry).Count()+1);
  if(entry.In&&entry.Body==null&&!entry.Pending)expanded.Add(entry);
  followLatest=false;DrawCards();win.UpdateLayout();
  var row=conversation.Children.OfType<Border>().FirstOrDefault(b=>b.Tag==entry);
  if(row!=null)row.BringIntoView();
 }
 static FrameworkElement DayLabel(DateTime when){
  var date=when.ToLocalTime().Date;
  var label=Label(date==DateTime.Today?"今天":date==DateTime.Today.AddDays(-1)?"昨天":date.ToString("yyyy 年 M 月 d 日"),11,"#79757B");
  label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=Gap(0,3,0,9);return label;
 }
 void AppendConversation(Entry entry){
  // Keep existing bubbles alive so incoming messages don't clear text
  // selection or restart preview work while the user reads older messages.
  var list=conversation;
  var rows=list.Children.OfType<Border>().ToList();
  if(!followLatest&&(entry.In||!busy)){
   unseen++;if(rows.Count>=limit)limit++;
   UpdateLatest();
  }else if(!entry.In)ToLatest();
  if(rows.Count==0||rows.Any(row=>!mem.Items.Contains((Entry)row.Tag)))DrawCards();
  else{
   var last=(Entry)rows.Last().Tag;
   if(last.When.ToLocalTime().Date!=entry.When.ToLocalTime().Date)list.Children.Add(DayLabel(entry.When));
   list.Children.Add(entry.Body!=null?MessageRow(entry):FileRow(entry));
   if(rows.Count>=limit){
    list.Children.Remove(rows[0]);
    if(list.Children.Count>1&&list.Children[1] is TextBlock)list.Children.RemoveAt(0);
   }
   ConversationTitle();
  }
  if(followLatest)ToLatest();
 }
 void ConversationTitle(){
  int pending=mem.Items.Count(x=>x.In&&x.Pending&&InConversation(x));
  T("LogName").Text=pending>0?"对话   ·   "+pending+" 个文件待确认":"对话";
  T("LogName").ToolTip=pending>0?"跳到最早的待确认文件":null;
  T("LogName").Cursor=pending>0?Cursors.Hand:null;
  B("Earlier").Visibility=Vis(mem.Items.Count(InConversation)>limit);
 }
 void DrawCards(){
  if(history)return;
  var list=conversation;list.Children.Clear();
  var entries=mem.Items.Where(InConversation).ToList();
  Get<Border>("Reader").Visibility=Vis(entries.Count>0);
  ConversationTitle();
  DateTime last=DateTime.MinValue;
  foreach(var item in entries.Take(limit).Reverse()){
   var day=item.When.ToLocalTime().Date;
   if(day!=last){list.Children.Add(DayLabel(day));last=day;}
   list.Children.Add(item.Body!=null?MessageRow(item):FileRow(item));
  }
 }
 void UpdateFileRow(Entry item){
  var list=conversation;
  var row=list.Children.OfType<Border>().FirstOrDefault(x=>x.Tag==item);
  if(row==null)return;
  if(!InConversation(item)){DrawCards();return;}
  int index=list.Children.IndexOf(row);
  list.Children.RemoveAt(index);list.Children.Insert(index,FileRow(item));
 }
 void TrimPreviews(){
  foreach(var e in previews.Keys.Where(e=>!mem.Items.Contains(e)).ToArray())previews.Remove(e);
  expanded.RemoveWhere(e=>!mem.Items.Contains(e));
  availableFiles.RemoveWhere(e=>!mem.Items.Contains(e));
 }
}
