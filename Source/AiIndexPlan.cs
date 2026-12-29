using System;
using System.Collections.Generic;
using System.Linq;
namespace ThorAssetLibrary {
 static class AiIndexPlan {
  // Select visible content BEFORE deduplication: a normal copy may share
  // its bytes with a hidden LOD/radar copy, and must still be searchable.
  internal static List<Asset> Select(IEnumerable<Asset> assets,bool hideLod,bool hideRadar){
   return assets.Where(a=>a.IsAnalyzed()&&!(hideLod&&SearchRanking.IsLod(a))&&!(hideRadar&&SearchRanking.IsRadar(a)))
    .GroupBy(a=>a.Hash,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
  }
 }
}
