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
   var representatives=result.GroupBy(a=>string.IsNullOrEmpty(a.Hash)?"path:"+a.Path:"hash:"+a.DuplicateHash()).Select(g=>g.OrderBy(a=>!plan.WantsLod&&SearchRanking.IsLod(a)).ThenBy(a=>!plan.WantsMap&&SearchRanking.IsRadar(a)).ThenByDescending(a=>hybrid!=null&&hybrid.Strong(a)).ThenByDescending(a=>hybrid!=null&&hybrid.Verified(a)).First()).ToList();
   return representatives.GroupBy(a=>a.PixelHash==null?"native:"+(a.DuplicateHash()??a.Path):"pixel:"+a.PixelHash).Select(g=>g.First()).ToList();
  }
 }
}
