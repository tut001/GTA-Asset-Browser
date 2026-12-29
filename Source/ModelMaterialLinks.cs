using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
namespace ThorAssetLibrary {
 internal static class ModelMaterialLinks {
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  internal static IEnumerable<string> Folders(ModelEntry model,string preferred=null){
   var emitted=new HashSet<string>(CI);
   foreach(var txd in preferred==null?model.TextureDictionaries:new[]{preferred}){
    if(string.IsNullOrEmpty(txd))continue;var parent=Directory.GetParent(txd);
    if(parent?.Parent!=null&&CI.Equals(parent.Name,"Texture dictionaries")){
     var folder=Path.Combine(parent.Parent.FullName,"Textures",Path.GetFileNameWithoutExtension(txd));if(emitted.Add(folder))yield return folder;
    }
   }
   if(preferred==null)foreach(var folder in model.TextureFolders)if(!string.IsNullOrEmpty(folder)&&emitted.Add(folder))yield return folder;
  }
  internal static string Resolve(ModelEntry model,string material,string preferred=null){
   if(!GtaArchive.SafeName(material))return null;
   foreach(var dir in Folders(model,preferred))foreach(var ext in new[]{".png",".jpg",".jpeg",".bmp",".webp"}){string path=Path.Combine(dir,material+ext);if(ArchiveIO.Exists(path))return path;}
   return null;
  }
  internal static bool Possible(ModelEntry model,string texture){string folder=Path.GetDirectoryName(texture);return Folders(model).Any(x=>CI.Equals(x,folder));}
  internal static bool Uses(ModelEntry model,string path,IEnumerable<string> names){
   if(!Possible(model,path))return false;
   string name=Path.GetFileNameWithoutExtension(path);
   if(names.Contains(name,CI)&&CI.Equals(Resolve(model,name),path))return true;
   // Clothes may swap their single placeholder material via clothes.dat.
   return model.PlayerPart&&model.TextureDictionaries.Any(t=>CI.Equals(Path.GetFileNameWithoutExtension(t),name)&&CI.Equals(Resolve(model,name,t),path));
  }
 }
}
