using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
namespace ThorAssetLibrary {
 internal static class FilenameSearch {
  internal static bool Matches(string path,string query)=>Path.GetFileName(path).IndexOf(query??"",StringComparison.OrdinalIgnoreCase)>=0;
  internal static IEnumerable<T> Rank<T>(IEnumerable<T> items,Func<T,string> path,string query){
   if(string.IsNullOrEmpty(query))return items;
   int Priority(T x){string name=Path.GetFileName(path(x));return name.Equals(query,StringComparison.OrdinalIgnoreCase)?0:Path.GetFileNameWithoutExtension(name).Equals(query,StringComparison.OrdinalIgnoreCase)?1:name.StartsWith(query,StringComparison.OrdinalIgnoreCase)?2:3;}
   return items.Where(x=>Matches(path(x),query)).OrderBy(Priority).ThenBy(x=>Path.GetFileName(path(x)),StringComparer.OrdinalIgnoreCase);
  }
 }
}
