using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
namespace ThorAssetLibrary {
 public static class BrowserDefaults {
  public static readonly Size DefaultWindowSize=new Size(1024,650);
  public const int LibraryIndex=-1,Alpha=0;
  public const bool HideIdentical=true,HideRadar=true;
  public static double PixelFit(int width,int height,int imageWidth,int imageHeight){
   if(width<=0||height<=0||imageWidth<=0||imageHeight<=0)return 0;
   double scale=Math.Min((double)width/imageWidth,(double)height/imageHeight);
   return scale>=1?Math.Max(1,Math.Floor(scale)):scale;
  }
  public static Size RestoreWindowSize(int width,int height,Size minimum,Size workingArea,Size fallback){
   if(width<=0||height<=0){width=fallback.Width;height=fallback.Height;}
   return new Size(Math.Max(minimum.Width,Math.Min(width,workingArea.Width)),
                   Math.Max(minimum.Height,Math.Min(height,workingArea.Height)));
  }
  public static void RememberWindowSize(LibraryData data,Size normalSize,bool? maximized){
   if(normalSize.Width>0&&normalSize.Height>0){data.WindowWidth=normalSize.Width;data.WindowHeight=normalSize.Height;}
   if(maximized.HasValue)data.WindowMaximized=maximized.Value;
  }
  // One explicit source registry for both workspaces. The old last-generation
  // hint is never an implicit source, so a deleted folder cannot reappear.
  internal static void NormalizeFolders(LibraryData data){
   data.Folders=(data.Folders??new List<string>()).Concat(data.ModelFolders??new List<string>()).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
   data.ModelFolders=new List<string>(data.Folders);
   if(!data.Folders.Contains(data.LastRawTestPath,StringComparer.OrdinalIgnoreCase))data.LastRawTestPath=null;
  }
  internal static bool RegisterFolder(LibraryData data,string root){
   bool added=!data.Folders.Contains(root,StringComparer.OrdinalIgnoreCase);
   if(added)data.Folders.Add(root);
   if(!data.ModelFolders.Contains(root,StringComparer.OrdinalIgnoreCase))data.ModelFolders.Add(root);
   return added;
  }
  internal static bool UnregisterFolder(LibraryData data,string root){
   bool removed=data.Folders.RemoveAll(x=>string.Equals(x,root,StringComparison.OrdinalIgnoreCase))>0;
   removed|=data.ModelFolders.RemoveAll(x=>string.Equals(x,root,StringComparison.OrdinalIgnoreCase))>0;
   if(string.Equals(root,data.LastRawTestPath,StringComparison.OrdinalIgnoreCase)){data.LastRawTestPath=null;removed=true;}
   data.Assets.RemoveAll(a=>Under(a.Path,root)&&!data.Folders.Any(f=>Under(a.Path,f)));
   return removed;
  }
  public static string LibraryAt(IList<string> folders,int index){return index>=0&&index<folders.Count?folders[index]:null;}
  public static bool Under(string path,string folder){
   if(string.IsNullOrEmpty(path)||string.IsNullOrEmpty(folder))return false;
   return path.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
  }
  public static List<Asset> Unassigned(LibraryData data){return data.Assets.Where(a=>!data.Folders.Any(f=>Under(a.Path,f))).ToList();}
  // Restore only an explicitly known previous root that covers orphaned indexed files.
  public static int RecoverRoots(LibraryData data,IEnumerable<string> previous){
   var orphan=Unassigned(data);int count=0;if(orphan.Count==0||previous==null)return 0;
   foreach(string root in previous){
    if(string.IsNullOrEmpty(root)||data.Folders.Contains(root,StringComparer.OrdinalIgnoreCase))continue;
    if(orphan.Any(a=>Under(a.Path,root))){data.Folders.Add(root);count++;orphan.RemoveAll(a=>Under(a.Path,root));}
   }
   return count;
  }
 }
 public sealed class BareAltState {
  bool pressed,chord;
  public void Reset(){pressed=chord=false;}
  // Return true only for the release of a solitary Alt press, never Alt shortcuts.
  public bool Key(bool down,int virtualKey,bool ctrl){
   bool alt=virtualKey==0x12||virtualKey==0xA4||virtualKey==0xA5;
   if(down){
    if(alt){if(!pressed){pressed=true;chord=ctrl;}else if(ctrl)chord=true;}
    else if(pressed)chord=true;
    return false;
   }
   if(!alt)return false;
   bool consume=pressed&&!chord&&!ctrl;Reset();return consume;
  }
 }
}
