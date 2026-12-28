using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

partial class Desk {
 sealed class WebLink {
  public int Start;
  public string Text;
  public Uri Target;
 }
 // Keep the exact displayed substring for copying. Only navigation gets a
 // default scheme. Never treat a file path or a custom protocol as a URL.
 static readonly Regex linkPattern=new Regex(
  @"(?<![a-z0-9_@./\\-])(?:https?://|www\.|(?:[a-z0-9-]{1,63}\.)+(?:com|net|org|cn|io|dev|co|me|app|ai|edu|gov|cc|tv|xyz|info|tech|site|cloud|uk|jp|de)(?![a-z0-9_-]|\.[a-z0-9]))" +
  @"(?:(?![,;](?:https?://|www\.))[^\s<>""'《》「」『』“”‘’【】、。，；！？：…（）\x00-\x1F])*",
  RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
 static string TrimLink(string raw){
  int parentheses=0,brackets=0;
  foreach(char c in raw){
   if(c=='(')parentheses++;else if(c==')')parentheses--;
   else if(c=='[')brackets++;else if(c==']')brackets--;
  }
  int n=raw.Length;
  while(n>0){
   char c=raw[n-1];
   if(c==')'&&parentheses<0)parentheses++;
   else if(c==']'&&brackets<0)brackets++;
   else if(".,;:!?}\u0060".IndexOf(c)<0)break;
   n--;
  }
  return raw.Substring(0,n);
 }
 static List<WebLink> FindLinks(string body){
  var result=new List<WebLink>();
  try{
   foreach(Match match in linkPattern.Matches(body)){
    if(match.Length>8192)continue;
    string raw=TrimLink(match.Value);
    if(raw.IndexOfAny(new[]{'\\','\u202E','\u202D','\u200B','\u2066','\u2067','\u2068','\u2069'})>=0)continue;
    string address=raw.StartsWith("http://",StringComparison.OrdinalIgnoreCase)||raw.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?raw:"https://"+raw;
    Uri uri;
    if(!Uri.TryCreate(address,UriKind.Absolute,out uri)||string.IsNullOrEmpty(uri.Host)||uri.UserInfo.Length!=0||
      (uri.Scheme!=Uri.UriSchemeHttps&&uri.Scheme!=Uri.UriSchemeHttp)||uri.Host.Equals("www.",StringComparison.OrdinalIgnoreCase))continue;
    result.Add(new WebLink{Start=match.Index,Text=raw,Target=uri});
   }
  }catch(RegexMatchTimeoutException){result.Clear();}
  return result;
 }
 static bool SingleLink(string value){
  if(value.Length==0||value.Length>8192||value.IndexOfAny(new[]{' ','\t','\r','\n'})>=0)return false;
  var links=FindLinks(value);
  return links.Count==1&&links[0].Text.Length==value.Length;
 }
#if TEST
 string testCopy,testOpen;
#endif
 void OpenWebLink(WebLink link){
  try{
#if TEST
   if(testing){testOpen=link.Target.AbsoluteUri;return;}
#endif
   using(Process.Start(new ProcessStartInfo(link.Target.AbsoluteUri){UseShellExecute=true,ErrorDialog=false})){}
  }catch{Note("无法打开默认浏览器，可右键复制链接");}
 }
 async void CopyMessage(string value,Button button){
  if(string.IsNullOrEmpty(value))return;
  bool copied=false;
  try{
#if TEST
   if(testing)testCopy=value;
   else
#endif
   Clipboard.SetText(value,TextDataFormat.UnicodeText);
   copied=true;
  }catch{Note("剪贴板暂时不可用，请重试");}
  bool icon=button.Style==win.Resources["square"];
  var token=new object();button.Tag=token;
  button.ToolTip=copied?"已复制":"复制失败";
  button.Content=icon?(copied?"\uE73E":"\uE783"):button.ToolTip;
  await Task.Delay(1200);
  if(button.Tag!=token)return;
  button.Content=icon?"\uE8C8":"复制";button.ToolTip=icon?"复制整条消息":"复制完整正文";button.Tag=null;
 }
 Button MessageCopyButton(string body){
  var button=new Button{Style=(Style)win.Resources["square"],Width=23,Height=22,Padding=new Thickness(0),
   Margin=Gap(5,-3,-5,-3),Content="\uE8C8",FontSize=12,Foreground=Color("#636B70"),ToolTip="复制整条消息",
   HorizontalContentAlignment=HorizontalAlignment.Center,Focusable=false};
  AutomationProperties.SetName(button,"复制整条消息");
  button.Click+=(s,e)=>CopyMessage(body,button);
  return button;
 }
 static WebLink LinkAt(DependencyObject source){
  for(var node=source as FrameworkContentElement;node!=null;node=node.Parent as FrameworkContentElement){
   var link=node as Hyperlink;
   if(link!=null)return link.Tag as WebLink;
  }
  return null;
 }
 static string SelectedText(TextBoxBase box,string body){
  var plain=box as TextBox;
  if(plain!=null)return plain.SelectionLength==0?body:plain.SelectedText;
  var rich=(RichTextBox)box;
  if(rich.Selection.IsEmpty)return body;
  string selected=rich.Selection.Text;
  return selected==new TextRange(rich.Document.ContentStart,rich.Document.ContentEnd).Text?body:selected;
 }
 TextBoxBase MessageText(string body,Button copy,List<WebLink> links=null){
  if(links==null)links=FindLinks(body);
  TextBoxBase box;
  if(links.Count==0){
   box=new TextBox{Text=body,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true};
  }else{
   var paragraph=new Paragraph{Margin=new Thickness(0),LineHeight=21,TextAlignment=TextAlignment.Left};
   int i=0;
   foreach(var link in links){
    if(i<link.Start)paragraph.Inlines.Add(new Run(body.Substring(i,link.Start-i)));
    var url=new Hyperlink(new Run(link.Text)){Tag=link,Foreground=Color("#216588"),Cursor=Cursors.Hand,
     TextDecorations=TextDecorations.Underline,ToolTip="单击打开 · 右键复制链接\n"+link.Target.Host};
    url.Click+=(s,e)=>{e.Handled=true;OpenWebLink(link);};
    paragraph.Inlines.Add(url);i=link.Start+link.Text.Length;
   }
   if(i<body.Length)paragraph.Inlines.Add(new Run(body.Substring(i)));
   var document=new FlowDocument(paragraph){PagePadding=new Thickness(0),TextAlignment=TextAlignment.Left};
   box=new RichTextBox(document){IsDocumentEnabled=true};
  }
  box.IsReadOnly=true;box.IsUndoEnabled=false;box.BorderThickness=new Thickness(0);
  box.Background=Brushes.Transparent;box.Padding=new Thickness(0);box.FontSize=14;
  box.Foreground=Color("#252428");box.MaxHeight=280;
  box.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;box.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
  box.PreviewMouseWheel+=(s,e)=>{
   if(e.Delta>0&&box.VerticalOffset>0||e.Delta<0&&box.VerticalOffset+box.ViewportHeight<box.ExtentHeight){
    box.ScrollToVerticalOffset(box.VerticalOffset-e.Delta);e.Handled=true;
   }
  };
  ContextMenuService.SetIsEnabled(box,false);
  box.PreviewMouseRightButtonDown+=(s,e)=>e.Handled=true;
  box.PreviewMouseRightButtonUp+=(s,e)=>{
   e.Handled=true;var link=LinkAt(e.OriginalSource as DependencyObject);
   CopyMessage(link==null?SelectedText(box,body):link.Text,copy);
  };
  box.PreviewKeyDown+=(s,e)=>{
   if(e.Key==Key.C&&Keyboard.Modifiers==ModifierKeys.Control){
    e.Handled=true;CopyMessage(SelectedText(box,body),copy);
   }
  };
  return box;
 }
}
