using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
namespace ThorAssetLibrary {
 internal static class LibraryRelocation {
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  internal static string Remap(string path,string oldRoot,string newRoot){
   if(string.IsNullOrEmpty(path))return path;
   string old=Path.GetFullPath(oldRoot).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
   string full=Path.GetFullPath(path);
   if(CI.Equals(full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar),old))return newRoot;
   string prefix=old+Path.DirectorySeparatorChar;
   return full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)?Path.Combine(newRoot,full.Substring(prefix.Length)):path;
  }
  internal static bool Apply(LibraryData data,string oldRoot,string newRoot){
   var roots=data.Folders.Concat(data.ModelFolders).Concat(new[]{data.LastRawTestPath}).Where(p=>!string.IsNullOrEmpty(p)).ToArray();
   if(!roots.Contains(oldRoot,CI)||roots.Any(p=>CI.Equals(p,newRoot))||!Directory.Exists(newRoot)||CI.Equals(oldRoot,newRoot)||!CI.Equals(Remap(newRoot,oldRoot,newRoot),newRoot))return false;
   void MapList(List<string> paths){var mapped=paths.Select(p=>Remap(p,oldRoot,newRoot)).Distinct(CI).ToArray();paths.Clear();paths.AddRange(mapped);}
   MapList(data.Folders);MapList(data.ModelFolders);MapList(data.FavoriteTextures);MapList(data.FavoriteModels);
   foreach(var project in data.Collections.Where(c=>c!=null)){MapList(project.Paths(false));MapList(project.Paths(true));}
   data.LastRawTestPath=Remap(data.LastRawTestPath,oldRoot,newRoot);
   foreach(var a in data.Assets){string next=Remap(a.Path,oldRoot,newRoot);if(CI.Equals(a.Path,next))continue;a.Path=next;
    // The following rescan verifies size and timestamp before reusing metadata.
   }
   data.Assets=data.Assets.GroupBy(a=>a.Path,CI).Select(g=>g.First()).ToList();
   return true;
  }
 }
}
