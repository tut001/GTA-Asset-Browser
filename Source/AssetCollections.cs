using System;
using System.Collections.Generic;
using System.Linq;
namespace ThorAssetLibrary {
 public sealed class AssetCollection {
  public string Id{get;set;}=Guid.NewGuid().ToString("N");public string Name{get;set;}
  public List<string> Textures{get;set;}=new List<string>();public List<string> Models{get;set;}=new List<string>();
  public List<string> Paths(bool models)=>models?(Models??(Models=new List<string>())):(Textures??(Textures=new List<string>()));
 }
 internal sealed class ProjectMember {internal string Path;internal bool IsModel;}
 internal static class AssetCollections {
  internal static IEnumerable<ProjectMember> Members(AssetCollection c){if(c==null)yield break;foreach(bool models in new[]{false,true})foreach(string path in c.Paths(models).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))yield return new ProjectMember{Path=path,IsModel=models};}
  internal static AssetCollection Get(LibraryData data,string id)=>data.Collections?.FirstOrDefault(c=>c!=null&&c.Id==id);
  internal static string Name(LibraryData data,string id)=>Get(data,id)?.Name;
  internal static bool ValidName(LibraryData data,string name,string existing=null)=>!string.IsNullOrWhiteSpace(name)&&name.Trim().Length<=64&&!(data.Collections??new List<AssetCollection>()).Any(c=>c!=null&&c.Id!=existing&&string.Equals(c.Name,name.Trim(),StringComparison.OrdinalIgnoreCase));
  internal static void Add(AssetCollection collection,bool models,IEnumerable<string> paths){var target=collection.Paths(models);var seen=new HashSet<string>(target,StringComparer.OrdinalIgnoreCase);foreach(var path in paths)if(!string.IsNullOrEmpty(path)&&seen.Add(path))target.Add(path);}
  internal static void Remove(AssetCollection collection,bool models,IEnumerable<string> paths){var gone=new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);collection.Paths(models).RemoveAll(gone.Contains);}
 }
}
