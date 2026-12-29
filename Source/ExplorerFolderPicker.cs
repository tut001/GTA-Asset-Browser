using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 static class ExplorerFolderPicker {
  [ComImport,Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class FileOpenDialog {}
  [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IFileDialog {
   [PreserveSig] int Show(IntPtr owner);
   void SetFileTypes(uint count,IntPtr specs);void SetFileTypeIndex(uint index);void GetFileTypeIndex(out uint index);
   void Advise(IntPtr events,out uint cookie);void Unadvise(uint cookie);
   void SetOptions(uint options);void GetOptions(out uint options);
   void SetDefaultFolder(IShellItem item);void SetFolder(IShellItem item);void GetFolder(out IShellItem item);
   void GetCurrentSelection(out IShellItem item);void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string name);
   void GetFileName(out IntPtr name);void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
   void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string label);void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)]string label);
   void GetResult(out IShellItem item);void AddPlace(IShellItem item,uint location);void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)]string ext);
   void Close(int hr);void SetClientGuid(ref Guid guid);void ClearClientData();void SetFilter(IntPtr filter);
  }
  [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IShellItem {
   void BindToHandler(IntPtr bind,ref Guid handler,ref Guid iid,out IntPtr result);void GetParent(out IShellItem parent);
   void GetDisplayName(uint kind,out IntPtr name);void GetAttributes(uint mask,out uint attributes);void Compare(IShellItem item,uint hint,out int order);
  }
  [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)]static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,out IShellItem item);
  internal static string Choose(IWin32Window owner,string title,string initial=null){
   IFileDialog dialog=null;IShellItem folder=null,result=null;IntPtr name=IntPtr.Zero;
   try{
    dialog=(IFileDialog)new FileOpenDialog();dialog.GetOptions(out uint options);
    dialog.SetOptions(options|0x20u|0x40u|0x800u|0x8u);dialog.SetTitle(title);dialog.SetOkButtonLabel("Select folder");
    if(!string.IsNullOrEmpty(initial)&&Directory.Exists(initial)){
     Guid iid=typeof(IShellItem).GUID;if(SHCreateItemFromParsingName(initial,IntPtr.Zero,ref iid,out folder)==0)dialog.SetFolder(folder);
    }
    int hr=dialog.Show(owner==null?IntPtr.Zero:owner.Handle);if(hr==unchecked((int)0x800704C7))return null;Marshal.ThrowExceptionForHR(hr);
    dialog.GetResult(out result);result.GetDisplayName(0x80058000u,out name);return Marshal.PtrToStringUni(name);
   }catch(COMException ex){MessageBox.Show(owner,"The Windows folder picker could not open.\n\n"+ex.Message,"Select folder");return null;}
   finally{if(name!=IntPtr.Zero)Marshal.FreeCoTaskMem(name);if(result!=null)Marshal.ReleaseComObject(result);if(folder!=null)Marshal.ReleaseComObject(folder);if(dialog!=null)Marshal.ReleaseComObject(dialog);}
  }
 }
}
