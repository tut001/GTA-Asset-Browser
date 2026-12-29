using System;
using System.Collections.Generic;
using System.Linq;
namespace ThorAssetLibrary {
 static class AiIndexPlan {
  // Reuse a previously indexed full-native fingerprint for equivalent base rasters.
  internal static void ReuseEquivalent(IEnumerable<Asset> assets,Func<string,bool> indexed){
   foreach(var group in assets.Where(a=>a.IsAnalyzed()&&a.BaseHash!=null).GroupBy(a=>a.BaseHash,StringComparer.Ordinal)){
    var key=group.Select(a=>a.SearchHash()).FirstOrDefault(indexed)??group.Select(a=>a.Hash).FirstOrDefault(indexed)??group.First().SearchHash();
    foreach(var a in group)a.AiHash=key==a.Hash?null:key;
   }
  }
  // Select visible content BEFORE deduplication: a normal copy may share
  // its bytes with a hidden LOD/radar copy, and must still be searchable.
  internal static List<Asset> Select(IEnumerable<Asset> assets,bool hideLod,bool hideRadar){
   return assets.Where(a=>a.IsAnalyzed()&&!(hideLod&&SearchRanking.IsLod(a))&&!(hideRadar&&SearchRanking.IsRadar(a)))
    .GroupBy(a=>a.SearchHash(),StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
  }
 }
}
