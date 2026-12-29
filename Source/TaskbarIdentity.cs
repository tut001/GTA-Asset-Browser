using System;
using System.Runtime.InteropServices;
namespace ThorAssetLibrary {
 static class TaskbarIdentity {
  internal const string Id="Thor.GTAAssetBrowser.Release1";
  [StructLayout(LayoutKind.Sequential)] struct Key {internal Guid format;internal uint id;}
  [StructLayout(LayoutKind.Sequential)] struct Value {internal ushort type,reserved1,reserved2,reserved3;internal IntPtr text,extra;}
  [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IPropertyStore {
   [PreserveSig] int GetCount(out uint count);
   [PreserveSig] int GetAt(uint n,out Key key);
   [PreserveSig] int GetValue(ref Key key,out Value value);
   [PreserveSig] int SetValue(ref Key key,ref Value value);
   [PreserveSig] int Commit();
  }
  [DllImport("shell32.dll")]static extern int SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IPropertyStore store);
  static void Set(IPropertyStore store,uint id,string text){
   var key=new Key{format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),id=id};
   var value=new Value{type=(ushort)(text==null?0:31),text=text==null?IntPtr.Zero:Marshal.StringToCoTaskMemUni(text)};
   try{store.SetValue(ref key,ref value);}finally{if(value.text!=IntPtr.Zero)Marshal.FreeCoTaskMem(value.text);}
  }
  internal static void Apply(IntPtr hwnd,string exe,bool clear=false){
   IPropertyStore store=null;try{
    var iid=typeof(IPropertyStore).GUID;if(SHGetPropertyStoreForWindow(hwnd,ref iid,out store)!=0||store==null)return;
    Set(store,2,clear?null:"\""+exe+"\"");Set(store,3,clear?null:exe+",0");Set(store,4,clear?null:"GTA Asset Browser");Set(store,5,clear?null:Id);
   }catch(COMException){}catch(EntryPointNotFoundException){}finally{if(store!=null)Marshal.ReleaseComObject(store);}
  }
 }
}
