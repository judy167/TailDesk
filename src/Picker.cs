using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;

partial class Desk {
 // Shell extensions can block on disconnected drives. Keep COM and its message
 // loop on a separate STA and marshal only the result back to WPF.
 static Task<T> RunPicker<T>(Func<T> open){
  var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
  var thread=new Thread(()=>{
   try{result.SetResult(open());}catch(Exception ex){result.SetException(ex);}
  }){IsBackground=true};
  thread.SetApartmentState(ApartmentState.STA);thread.Start();
  return result.Task;
 }
 async void Pick(){
  if(busy||dialog)return;
  if(history)Tab(false);
  var device=peers.FirstOrDefault(x=>x.ID==selected&&x.Ready);
  dialog=true;win.Topmost=false;
  try{
   var picker=new AttachmentDialog();
   var owner=new WindowInteropHelper(win).Handle;
   var label=device==null?null:"发送给 "+device.Name;
   var original=items.ToArray();var text=draft.Text;
   var paths=await RunPicker(()=>picker.Show(owner,label));
   if(exit||paths==null||paths.Length==0)return;
   var files=await FolderOperation(()=>paths.Select(TryAttachment).ToArray());
   if(exit||busy)return;
   // A slow drive must not cause a newly edited draft to be sent implicitly.
   AcceptPaths(files,device,picker.AddOnly||text!=draft.Text||!original.SequenceEqual(items)||!win.IsVisible);
  }catch(TimeoutException){Note("附件位置响应超时，请检查磁盘或网络连接");}
  catch(Exception){Note("无法打开系统选择窗口，请重试或拖入文件");}
  finally{dialog=false;if(!exit&&!choosingInbox&&win.IsVisible)win.Topmost=true;}
 }
 void AcceptPaths(Item[] paths,Peer device,bool addOnly){
  int before=items.Count;AddAttachments(paths);
  if(addOnly)return;
  if(device!=null&&device.ID==selected&&items.Count==before+paths.Length&&B("Send").IsEnabled)Send();
 }
}

// Windows Common Item Dialog. Leave navigation and file validation to Explorer.
// Handle explicit confirmation of selected directories before the shell browses into them.
[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
sealed class AttachmentDialog:IPickerEvents {
 const uint ForceFileSystem=0x40,AllowMultiSelect=0x200,PathMustExist=0x800,FileMustExist=0x1000,
  NoChangeDir=8,NoRecent=0x02000000,NoDereference=0x00100000;
 const uint KeyDown=0x100,Command=0x111,Destroy=0x82;
 const int AddId=0x5A7B;
 const uint LayoutMessage=0x8000+0x53;
 const int Cancelled=unchecked((int)0x800704C7);
 const uint FileSystemPath=0x80058000;
 IOpenDialog dialog;
 IntPtr window,confirm,send,cancel;
 bool layoutQueued,layoutActive;
 public bool AddOnly {get;private set;}
 string[] accepted;
 readonly Subclass procedure;
 readonly HashSet<IntPtr> attached=new HashSet<IntPtr>();
 public AttachmentDialog(){procedure=Intercept;}
 public string[] Show(IntPtr owner,string label,string start=null,bool foldersOnly=false){
  dialog=(IOpenDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
  uint cookie=0;
  try{
   uint flags;dialog.GetOptions(out flags);
   flags|=ForceFileSystem|PathMustExist|NoChangeDir|NoRecent|NoDereference;
   if(foldersOnly){
    const uint PickFolders=0x20;
    dialog.SetOptions((flags&~(AllowMultiSelect|FileMustExist))|PickFolders);
    dialog.SetTitle("选择收件目录");dialog.SetOkButtonLabel("设为收件目录");
   }else{
    dialog.SetOptions(flags|AllowMultiSelect|FileMustExist);
    AddOnly=string.IsNullOrEmpty(label);
    dialog.SetTitle("选择文件和文件夹");dialog.SetOkButtonLabel(AddOnly?"确认":label);
   }
   if(start!=null){
    var iid=typeof(IPickerItem).GUID;IPickerItem folder;
    SHCreateItemFromParsingName(start,IntPtr.Zero,ref iid,out folder);
    try{dialog.SetFolder(folder);}finally{Marshal.ReleaseComObject(folder);}
   }
   if(!foldersOnly)dialog.Advise(this,out cookie);
   int result=dialog.Show(owner);
   if(result==Cancelled)return accepted;
   Marshal.ThrowExceptionForHR(result);
   IPickerArray files;dialog.GetResults(out files);return Paths(files);
  }finally{
   foreach(var h in attached.ToArray())RemoveWindowSubclass(h,procedure,Id);
   if(cookie!=0)dialog.Unadvise(cookie);
   Marshal.ReleaseComObject(dialog);dialog=null;
   GC.KeepAlive(procedure);
  }
 }
 static string[] Paths(IPickerArray files){
  var paths=new List<string>();
  try{
   uint count;files.GetCount(out count);
   for(uint i=0;i<count;i++){
    IPickerItem item;files.GetItemAt(i,out item);
    try{
     string path;item.GetDisplayName(FileSystemPath,out path);
     if(string.IsNullOrEmpty(path)||!Path.IsPathRooted(path))return null;
     paths.Add(path);
    }finally{Marshal.ReleaseComObject(item);}
   }
   return paths.ToArray();
  }finally{Marshal.ReleaseComObject(files);}
 }
 IPickerArray Selection(){
  // The file-name field can omit directories in a mixed selection.
  IPickerArray selected;
  var sid=typeof(IPickerView).GUID;var iid=sid;IPickerView view;
  try{
   ((IPickerServices)dialog).QueryService(ref sid,ref iid,out view);
   try{
    var array=typeof(IPickerArray).GUID;view.Items(1,ref array,out selected);
    if(selected!=null)return selected;
   }finally{Marshal.ReleaseComObject(view);}
  }catch(COMException){}
  dialog.GetSelectedItems(out selected);return selected;
 }
 bool AcceptSelection(bool queueOnly){
  try{
   var selected=Selection();
   if(selected==null)return false;
   var paths=Paths(selected);
   if(paths==null||paths.Length==0)return false;
   if(!queueOnly&&!paths.Any(Directory.Exists))return false;
   if(queueOnly&&paths.Any(p=>!File.Exists(p)&&!Directory.Exists(p)))return false;
   if(paths.Any(p=>Directory.Exists(p)&&Directory.GetParent(p)==null))return false;
   // End the native dialog outside its current input callback. Its standard
   // result only represents files, so keep the confirmed paths separately.
   if(!PostMessage(window,0x10,IntPtr.Zero,IntPtr.Zero))return false;
   if(queueOnly)AddOnly=true;
   accepted=paths;return true;
  }catch{accepted=null;return false;}
 }
 static readonly UIntPtr Id=new UIntPtr(0x5444);
 delegate IntPtr Subclass(IntPtr h,uint msg,IntPtr w,IntPtr l,UIntPtr id,UIntPtr data);
 delegate bool EnumChild(IntPtr h,IntPtr param);
 [DllImport("comctl32.dll")]static extern bool SetWindowSubclass(IntPtr h,Subclass fn,UIntPtr id,UIntPtr data);
 [DllImport("comctl32.dll")]static extern bool RemoveWindowSubclass(IntPtr h,Subclass fn,UIntPtr id);
 [DllImport("comctl32.dll")]static extern IntPtr DefSubclassProc(IntPtr h,uint msg,IntPtr w,IntPtr l);
 [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr parent,EnumChild callback,IntPtr param);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder buffer,int size);
 [DllImport("user32.dll")]static extern IntPtr GetDlgItem(IntPtr h,int id);
 [DllImport("user32.dll")]static extern IntPtr GetFocus();
 [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
 [DllImport("user32.dll")]static extern short GetKeyState(int key);
 [StructLayout(LayoutKind.Sequential)]
 struct Rect {public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Rect bounds);
 [DllImport("user32.dll")]static extern int MapWindowPoints(IntPtr from,IntPtr to,ref Rect bounds,uint count);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern IntPtr CreateWindowEx(int ex,string type,string caption,int style,int x,int y,int width,int height,IntPtr parent,IntPtr id,IntPtr instance,IntPtr param);
 [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,uint message,IntPtr w,IntPtr l);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
 static extern void SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid id,out IPickerItem item);
 static string ClassOf(IntPtr h){var name=new StringBuilder(128);GetClassName(h,name,name.Capacity);return name.ToString();}
 void Attach(IntPtr h){
  if(h!=IntPtr.Zero&&!attached.Contains(h)&&SetWindowSubclass(h,procedure,Id,UIntPtr.Zero))attached.Add(h);
 }
 void LayoutButtons(){
  if(AddOnly||layoutActive||window==IntPtr.Zero)return;
  layoutActive=true;
  try{
   send=GetDlgItem(window,1);cancel=GetDlgItem(window,2);
   Rect ok,back;
   if(!GetWindowRect(send,out ok)||!GetWindowRect(cancel,out back))return;
   MapWindowPoints(IntPtr.Zero,window,ref ok,2);MapWindowPoints(IntPtr.Zero,window,ref back,2);
   int width=back.Right-back.Left,height=back.Bottom-back.Top;
   if(width<=0||height<=0||back.Left<width*2)return;
   int gap=Math.Max(4,width/8),middle=back.Left-gap-width;
   int sendWidth=Math.Min(ok.Right-ok.Left,middle-gap*2);
   if(sendWidth<=0)return;
   if(confirm==IntPtr.Zero){
    // A standard push button in the native dialog's own tab order.
    confirm=CreateWindowEx(0,"BUTTON","确认",0x40010000,middle,back.Top,width,height,window,new IntPtr(AddId),IntPtr.Zero,IntPtr.Zero);
    if(confirm==IntPtr.Zero)return;
    Attach(send);Attach(cancel);
   }
   SendMessage(confirm,0x30,SendMessage(cancel,0x31,IntPtr.Zero,IntPtr.Zero),IntPtr.Zero);
   SetWindowPos(send,IntPtr.Zero,middle-gap-sendWidth,back.Top,sendWidth,height,0x14);
   SetWindowPos(confirm,send,middle,back.Top,width,height,0x50);
  }finally{layoutActive=false;}
 }
 void QueueLayout(){
  if(!layoutActive&&!layoutQueued&&!AddOnly&&window!=IntPtr.Zero)
   layoutQueued=PostMessage(window,LayoutMessage,IntPtr.Zero,IntPtr.Zero);
 }
 void AttachView(){
  if(window==IntPtr.Zero){
   ((IPickerWindow)dialog).GetWindow(out window);
   if(window==IntPtr.Zero)return;
   Attach(window);
   QueueLayout();
  }
  EnumChildWindows(window,(view,p)=>{
   if(ClassOf(view)=="SHELLDLL_DefView"){
    Attach(view);
    EnumChildWindows(view,(child,q)=>{
     string name=ClassOf(child);
     if(name=="DirectUIHWND"||name=="SysListView32")Attach(child);
     return true;
    },IntPtr.Zero);
   }
   return true;
  },IntPtr.Zero);
 }
 bool ViewFocused(){var focus=GetFocus();return focus!=window&&focus!=send&&focus!=cancel&&attached.Contains(focus);}
 IntPtr Intercept(IntPtr h,uint message,IntPtr w,IntPtr l,UIntPtr id,UIntPtr data){
  if(message==Destroy){attached.Remove(h);RemoveWindowSubclass(h,procedure,id);}
  else if(h==window&&message==LayoutMessage){
   layoutQueued=false;LayoutButtons();return IntPtr.Zero;
  }else if((h==window&&(message==5||message==0x18||message==0x02E0))||
           ((h==send||h==cancel)&&message==0x47)){
   QueueLayout();
  }else if(h==window&&message==Command&&w.ToInt64()==AddId&&l==confirm&&confirm!=IntPtr.Zero){
   AcceptSelection(true);return new IntPtr(1);
  }else if(message==Command&&h==window&&w.ToInt64()==1&&l==GetDlgItem(window,1)&&l!=IntPtr.Zero){
   if(AcceptSelection(false))return new IntPtr(1);
  }else if(message==KeyDown&&w.ToInt64()==13&&ViewFocused()&&GetKeyState(0x12)>=0){
   if(AcceptSelection(false))return IntPtr.Zero;
  }
  return DefSubclassProc(h,message,w,l);
 }
 public int OnFolderChange(IntPtr p){try{AttachView();}catch(COMException){}return 0;}
 public int OnSelectionChange(IntPtr p){if(attached.Count<2)OnFolderChange(p);return 0;}
 public int OnFolderChanging(IntPtr p,IntPtr next){return 0;}
 public int OnFileOk(IntPtr p){return 0;}
 public int OnShareViolation(IntPtr p,IntPtr item,out int response){response=0;return 0;}
 public int OnTypeChange(IntPtr p){return 0;}
 public int OnOverwrite(IntPtr p,IntPtr item,out int response){response=0;return 0;}
}

// The unused entries maintain the native vtable order.
[ComImport,Guid("D57C7288-D4AD-4768-BE02-9D969532D960"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IOpenDialog {
 [PreserveSig]int Show(IntPtr owner);
 void SetFileTypes();void SetFileTypeIndex();void GetFileTypeIndex();
 void Advise(IPickerEvents events,out uint cookie);void Unadvise(uint cookie);
 void SetOptions(uint flags);void GetOptions(out uint flags);
 void SetDefaultFolder();void SetFolder(IPickerItem item);void GetFolder();void GetCurrentSelection();
 void SetFileName();void GetFileName();
 void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
 void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string label);
 void SetFileNameLabel();void GetResult();void AddPlace();void SetDefaultExtension();
 void Close(int hr);void SetClientGuid();void ClearClientData();void SetFilter();
 void GetResults(out IPickerArray items);void GetSelectedItems(out IPickerArray items);
}
[ComImport,Guid("00000114-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPickerWindow {void GetWindow(out IntPtr h);void ContextSensitiveHelp();}
[ComImport,Guid("6D5140C1-7436-11CE-8034-00AA006009FA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPickerServices {void QueryService(ref Guid service,ref Guid iid,out IPickerView view);}
[ComImport,Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPickerView {
 void GetCurrentViewMode();void SetCurrentViewMode();void GetFolder();void Item();void ItemCount();
 void Items(uint flags,ref Guid iid,out IPickerArray array);
}
[ComImport,Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPickerArray {
 void BindToHandler();void GetPropertyStore();void GetPropertyDescriptionList();void GetAttributes();
 void GetCount(out uint count);void GetItemAt(uint index,out IPickerItem item);void EnumItems();
}
[ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPickerItem {
 void BindToHandler();void GetParent();
 void GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)]out string name);
 void GetAttributes();void Compare();
}
[ComVisible(true),Guid("973510DB-7D7F-452B-8975-74A85828D354"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IPickerEvents {
 [PreserveSig]int OnFileOk(IntPtr p);
 [PreserveSig]int OnFolderChanging(IntPtr p,IntPtr next);
 [PreserveSig]int OnFolderChange(IntPtr p);
 [PreserveSig]int OnSelectionChange(IntPtr p);
 [PreserveSig]int OnShareViolation(IntPtr p,IntPtr item,out int response);
 [PreserveSig]int OnTypeChange(IntPtr p);
 [PreserveSig]int OnOverwrite(IntPtr p,IntPtr item,out int response);
}
