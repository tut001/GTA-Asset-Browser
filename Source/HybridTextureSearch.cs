using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class HybridTextureSearch {
  static readonly Regex GroundConflict=new Regex(@"sign|logo|shirt|shoe|matt?ress|wall|roof|vehicle|skin|decal|shadow|ceil|carpet",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  static readonly Regex SandConflict=new Regex(@"sandstone|sandwich|sandpaper|sandbag|sandals?|sandcastle|sandblast|sandman",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  static readonly Regex Sand=new Regex(@"sand(?:y|s)?(?:$|[^a-z]|grass|dirt|soil|rock|grs|gravel|blend|beach|ground|desert|path)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  static readonly Regex Grass=new Regex(@"grass(?:y|es)?(?:$|[^a-z]|dirt|sand|soil|rock|blend|ground|path|dead|dry|type|brown|green|patch)|(?:^|[^a-z])(?:lawn|turf)(?:$|[^a-z])",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  static readonly Regex Dirt=new Regex(@"(?:dirt|soil|mud)(?:$|[^a-z]|grass|sand|rock|blend|ground|path)|(?:^|[^a-z])(?:dirt|soil)(?:dirty)?",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  static readonly Regex Sidewalk=new Regex(@"sidewalks?|footpath|walkway|(?:^|[^a-z])(?:curb|kerb)(?:$|[^a-z])",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  // GTA interior wall names often concatenate the word, a room prefix and a
  // numeric variant (HS2_2Wall4, Labluewall). Do not require a leading boundary.
  static readonly Regex WallMaterial=new Regex(@"wall(?:s)?(?:$|[^a-z]|paper|tile|brick|plaster|paint|concrete|stone|wood|panel|stucco|board|blend|grunge)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  static readonly Regex WallConflict=new Regex(@"(?:firewall|wallace|wallaby|wall[_-]?(?:clock|light|lamp|sign|logo|shadow|switch|socket|poster|picture|painting|phone|vent|fan|shelf|decal|graffiti)|(?:sign|logo|shadow|decal)[_-]?wall)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  static readonly Regex Wallpaper=new Regex(@"wallpaper(?:s)?(?:$|[^a-z])",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  internal static bool GenericWall(string q)=>q=="wall"||q=="walls"||q=="wall texture"||q=="wall textures";
  internal static bool WallpaperQuery(string q)=>q=="wallpaper"||q=="wallpapers"||q=="wallpaper texture"||q=="wallpaper textures";
  readonly string query;
  readonly Regex[] words;
  readonly bool protectedQuery,roadQuery;
  internal HybridTextureSearch(string query){
   this.query=(query??"").Trim().ToLowerInvariant();
   var plan=SearchRanking.Plan(this.query);roadQuery=plan.Road;
   protectedQuery=plan.OcrOnly||plan.WantsLod||plan.WantsMap||RankingCalibration.WhiteShoe(this.query)||plan.Colors.Length>0;
   words=Regex.Matches(this.query,@"[a-z0-9]+").Cast<Match>().Select(m=>m.Value).Where(t=>t.Length>=3&&t!="the"&&t!="and"&&t!="texture"&&t!="textures").Distinct().Select(t=>new Regex(@"(?:^|[^a-z])"+Regex.Escape(t)+@"(?:s)?(?:$|[^a-z])",RegexOptions.IgnoreCase)).ToArray();
  }
  string Name(Asset a)=>Path.GetFileNameWithoutExtension(a.Path??"");
  // Strong metadata may rescue missed ground textures, including known blend names.
  // Never interpret sand-related objects or materials such as sandstone as loose sand.
  internal bool Strong(Asset a){
   if(protectedQuery||query.Length<3)return false;
   string n=Name(a);
   if(GenericWall(query))return !WallConflict.IsMatch(n)&&WallMaterial.IsMatch(n);
   if(WallpaperQuery(query))return !WallConflict.IsMatch(n)&&Wallpaper.IsMatch(n);
   switch(query){
    case "sand":case "sandy":return !GroundConflict.IsMatch(n)&&!SandConflict.IsMatch(n)&&Sand.IsMatch(n);
    case "grass":case "grassy":return !GroundConflict.IsMatch(n)&&Grass.IsMatch(n);
    case "dirt":case "soil":case "mud":return !GroundConflict.IsMatch(n)&&Dirt.IsMatch(n);
    case "sidewalk":case "sidewalks":case "footpath":case "walkway":return !GroundConflict.IsMatch(n)&&Sidewalk.IsMatch(n);
   }
   // Exact filenames, not arbitrary substrings: retain the calibrated road and
   // white-shoe paths, and require visual evidence for road/compound queries.
   if(roadQuery)return false;
   return string.Equals(n,query,StringComparison.OrdinalIgnoreCase)||string.Equals(Path.GetFileName(a.Path),query,StringComparison.OrdinalIgnoreCase);
  }
  // Verified visual candidates may have fallen below the relative ranking cutoff.
  internal bool Verified(Asset a){
   if(protectedQuery||words.Length==0)return false;
   if(Strong(a))return true;
   if(GenericWall(query)||WallpaperQuery(query))return false;
   string n=Name(a);
   if(query=="sand"||query=="sandy")return !GroundConflict.IsMatch(n)&&!SandConflict.IsMatch(n)&&Sand.IsMatch(n);
   if(query=="grass"||query=="grassy"||query=="dirt"||query=="soil"||query=="mud"||query=="sidewalk"||query=="sidewalks"||query=="footpath"||query=="walkway")return false;
   return words.All(p=>p.IsMatch(n));
  }
  internal List<Asset> Merge(IEnumerable<Asset> ranked,IEnumerable<Asset> verified,IEnumerable<Asset> eligible,CancellationToken token){
   var output=new List<Asset>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   void Add(IEnumerable<Asset> items){foreach(var a in items){token.ThrowIfCancellationRequested();if(seen.Add(a.Path))output.Add(a);}}
   Add(ranked);Add(verified.Where(Verified));Add(eligible.Where(Strong).OrderBy(a=>a.Path,StringComparer.OrdinalIgnoreCase));return output;
  }
 }
}
