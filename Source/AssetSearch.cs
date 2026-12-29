using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
namespace ThorAssetLibrary {
 public static class AssetSearch {
  public static string[] Resolutions(IEnumerable<Asset> assets){
   return assets.Where(a=>a.Width>0&&a.Height>0).Select(a=>new{a.Width,a.Height}).Distinct()
    .OrderBy(a=>a.Width==a.Height?0:1).ThenByDescending(a=>a.Width).ThenByDescending(a=>a.Height)
    .Select(a=>a.Width+" × "+a.Height).ToArray();
  }
  public static List<Asset> Filter(IEnumerable<Asset> assets,string query,string folder,HashSet<string> dims,HashSet<string> formats,int alpha,bool hideDuplicates,bool hideLod=false,bool hideRadar=false,SearchPlan plan=null,string hybridQuery=null){
   plan=plan??SearchRanking.Plan(query);
   var terms=(query??"").Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
   string prefix=folder==null?null:folder.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
   var result=assets.Where(a=>(prefix==null||a.Path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
    &&terms.All(t=>Path.GetFileName(a.Path).IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0)
    &&(dims.Count==0||dims.Contains(a.Width+" × "+a.Height))
    &&(formats.Count==0||formats.Contains(a.Format))
    &&(alpha==0||(a.IsAnalyzed()&&a.Transparent==(alpha==1)))
    &&SearchRanking.Eligible(a,plan,hideLod,hideRadar)).ToList();
   var hybrid=string.IsNullOrWhiteSpace(hybridQuery)?null:new HybridTextureSearch(hybridQuery);
   if(!hideDuplicates)return result;
   var representatives=new List<Asset>();var byKey=new Dictionary<string,int>(StringComparer.Ordinal);
   bool Prefer(Asset a,Asset b){
    if(!plan.WantsLod){bool al=SearchRanking.IsLod(a),bl=SearchRanking.IsLod(b);if(al!=bl)return !al;}
    if(!plan.WantsMap){bool ar=SearchRanking.IsRadar(a),br=SearchRanking.IsRadar(b);if(ar!=br)return !ar;}
    if(hybrid!=null){bool x=hybrid.Strong(a),y=hybrid.Strong(b);if(x!=y)return x;x=hybrid.Verified(a);y=hybrid.Verified(b);if(x!=y)return x;}
    return false;
   }
   foreach(var a in result){string key=string.IsNullOrEmpty(a.Hash)?"path:"+a.Path:a.DuplicateHash();if(!byKey.TryGetValue(key,out int index)){byKey[key]=representatives.Count;representatives.Add(a);}else if(Prefer(a,representatives[index]))representatives[index]=a;}
   var pixels=new HashSet<string>(StringComparer.Ordinal);return representatives.Where(a=>a.PixelHash==null||pixels.Add(a.PixelHash)).ToList();
  }
 }
}
