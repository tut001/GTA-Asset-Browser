using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class ResultFacets {
  internal const string Other="Other textures";
  internal sealed class Definition {
   public string Label;public string[] Prompts;
   public Definition(string label,params string[] prompts){Label=label;Prompts=prompts;}
  }
  internal static readonly Definition[] Visual={
   new Definition("Building textures","a game building exterior facade texture","a building facade texture atlas with windows and architectural details"),
   new Definition("Skin textures","a game character clothing and face UV texture atlas","a game character skin texture showing body parts and clothing"),
   new Definition("Vehicle textures","a vehicle body panel and car texture atlas","a game vehicle paint and vehicle details texture"),
   new Definition("Walls","a wall surface material texture","a brick plaster or concrete wall texture"),
   new Definition("Decals & logos","a standalone graphic decal or logo texture","an isolated emblem insignia or sticker texture"),
   new Definition("Signs","a signboard lettering texture","a storefront business sign or road sign texture"),
   new Definition("Roads & ground","a paved road asphalt texture with road markings","a dirt terrain or ground surface texture"),
   new Definition("Doors & windows","a door or window architectural texture","a window glass or door panel texture"),
   new Definition("Ceilings","a game ceiling surface texture","an interior ceiling tile or ceiling panel texture"),
   new Definition("Floors","a floor tile or floor surface material texture","a wooden or tiled interior floor texture"),
   new Definition("Furniture","a piece of furniture texture atlas","a furniture fabric wood and upholstery texture"),
   new Definition("Vegetation","a foliage grass leaves or tree bark texture","a plant or tree texture atlas"),
   new Definition("Weapons","a game weapon or gun texture atlas","a weapon equipment surface texture")
  };
  internal static readonly string[] Prompts=Visual.SelectMany(d=>d.Prompts).Concat(new[]{"a miscellaneous game texture with no recognizable object or material category"}).ToArray();
  readonly Dictionary<string,HashSet<string>> memberships=new Dictionary<string,HashSet<string>>(StringComparer.OrdinalIgnoreCase);
  readonly Dictionary<string,int> counts=new Dictionary<string,int>(StringComparer.Ordinal);
  internal string[] Labels=>counts.OrderByDescending(x=>x.Key!=Other).ThenByDescending(x=>x.Value).ThenBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key).ToArray();
  internal int Count(string label)=>counts.TryGetValue(label,out int count)?count:0;
  internal bool Matches(Asset asset,ICollection<string> labels)=>labels.Count==0||(memberships.TryGetValue(asset.Path,out var set)&&labels.Any(set.Contains));
  internal static ResultFacets FromDescriptions(IEnumerable<Asset> source,Func<Asset,string> label){
   var f=new ResultFacets();var rows=source.Select(a=>new{Asset=a,Label=(label(a)??"").Trim().ToLowerInvariant()}).Where(x=>x.Label.Length>0).ToArray();
   foreach(var group in rows.GroupBy(x=>x.Label).OrderByDescending(g=>g.Count()).Take(12)){var name=char.ToUpperInvariant(group.Key[0])+group.Key.Substring(1);f.counts[name]=group.Count();foreach(var row in group)f.memberships[row.Asset.Path]=new HashSet<string>(new[]{name},StringComparer.Ordinal);}
   return f;
  }
  internal static HashSet<string> Metadata(Asset a){
   var labels=new HashSet<string>(StringComparer.Ordinal);
   var segments=(a.Path??"").Split(new[]{'/', '\\'},StringSplitOptions.RemoveEmptyEntries);
   bool has(string p)=>segments.Take(Math.Max(0,segments.Length-1)).Any(x=>string.Equals(x,p,StringComparison.OrdinalIgnoreCase));
   if(has("Skins")||has("Character skins")||has("Peds"))labels.Add("Skin textures");
   if(has("Vehicles")||has("Cars")||has("Motorcycles")||has("Planes")||has("Helicopters")||has("Boats"))labels.Add("Vehicle textures");
   if(has("World models"))labels.Add("World model textures");
   if(has("Interior models")||has("Interiors"))labels.Add("Interior textures");
   if(has("Furniture"))labels.Add("Furniture");
   if(has("Weapons"))labels.Add("Weapons");
   if(has("Buildings")||has("Building textures"))labels.Add("Building textures");
   string stem=segments.Length==0?"":Path.GetFileNameWithoutExtension(segments[segments.Length-1]);
   bool word(string p)=>Regex.IsMatch(stem,@"(?:^|[^a-z])(?:"+p+@")(?:[^a-z]|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   if(word("walls?"))labels.Add("Walls");
   if(word("decals?|logos?|badges?|stickers?"))labels.Add("Decals & logos");
   if(word("signs?|signboard"))labels.Add("Signs");
   if(word("doors?|windows?"))labels.Add("Doors & windows");
   if(word("roads?|asphalt|pavement|ground"))labels.Add("Roads & ground");
   if(word("floors?"))labels.Add("Floors");
   if(word("ceil|ceils|ceiling|ceilings"))labels.Add("Ceilings");
   if(word("building|facade"))labels.Add("Building textures");
   if(word("foliage|vegetation|leaves|grass|tree"))labels.Add("Vegetation");
   return labels;
  }
  internal static IEnumerable<string> VisualLabels(float[] scores,bool low){
   if(scores==null||scores.Length!=Prompts.Length)yield break;
   var category=new float[Visual.Length];int k=0;
   for(int c=0;c<category.Length;c++){float s=float.NegativeInfinity;for(int p=0;p<Visual[c].Prompts.Length;p++)s=Math.Max(s,scores[k++]);category[c]=s;}
   float best=category.Max(),neutral=scores[scores.Length-1];
   // Approximate zero-shot facets, never used to reject search results unless selected.
   float floor=low?.038f:.065f;
   if(best<floor||best<neutral+.005f)yield break;
   foreach(int i in Enumerable.Range(0,category.Length).OrderByDescending(i=>category[i]).Take(2))
    if(category[i]>=floor&&category[i]>=best-.020f&&category[i]>=neutral+.005f)yield return Visual[i].Label;
  }
  // Query-specific facets are intentionally independent of archive provenance.
  // A texture borrowed by an interior model is not therefore a sidewalk subtype.
  internal static Definition[] GroundDefinitions(string query){
   string q=(query??"").ToLowerInvariant();
   bool Has(string pattern)=>Regex.IsMatch(q,@"\b("+pattern+@")\b");
   if(Has("sidewalks?|footpath|walkway|curb|kerb|paving"))return new[]{
    new Definition("Paving slabs","a pedestrian walkway of rectangular concrete paving slabs with joints"),
    new Definition("Concrete sidewalks","a smooth concrete pedestrian sidewalk surface"),
    new Definition("Curbs & edges","a sidewalk curb edge or border strip beside a road"),
    new Definition("Brick paving","a pedestrian path paved with small brick or cobblestones")};
   if(Has("roads?|asphalt|tarmac|street|highway|carpark|parking"))return new[]{
    new Definition("Marked roads","an asphalt driving road texture with painted lane markings"),
    new Definition("Unmarked roads","a plain unmarked asphalt road surface"),
    new Definition("Dirt roads","an unpaved dirt road track"),
    new Definition("Crossings & junctions","a road intersection or painted pedestrian crossing texture")};
   if(Has("grass|grassy|lawn|turf"))return new[]{
    new Definition("Green grass","uniform green grassy turf ground"),
    new Definition("Dry grass","dry brown or yellow grass ground"),
    new Definition("Grass & dirt","patchy grass mixed with exposed earth")};
   if(Has("sand|sandy|beach|dune"))return new[]{
    new Definition("Plain sand","a seamless uniform sand material with no vegetation"),
    new Definition("Sand & grass","a sandy ground texture blended with grass or vegetation"),
    new Definition("Sand & dirt","a blend of sand and darker earth or soil"),
    new Definition("Sand & stone","sand blended with small stones or exposed rocky ground")};
   if(Has("dirt|soil|mud|earth"))return new[]{
    new Definition("Sand","a fine grained sandy ground material"),
    new Definition("Dry soil","dry bare dirt or dusty soil"),
    new Definition("Mud","wet muddy earth"),
    new Definition("Gravel & stones","ground covered with small gravel stones")};
   if(Has("wall|walls|plaster|stucco|wallpaper|wallpapers"))return new[]{
    new Definition("Brick walls","a vertical masonry brick wall texture"),
    new Definition("Concrete walls","a vertical bare concrete wall texture"),
    new Definition("Painted & plaster walls","a painted plaster or stucco wall surface"),
    new Definition("Stone walls","a wall constructed from stone masonry"),
    new Definition("Cladding","a wall clad with metal or wooden panels"),
    new Definition("Wallpaper","a decorative patterned or floral interior wallpaper texture or wallpaper with borders"),
    new Definition("Tiled walls","a ceramic square or rectangular tile material used on bathroom and kitchen walls")};
   if(Has("floor|floors|flooring"))return new[]{
    new Definition("Floor tiles","a tiled floor texture with joints"),
    new Definition("Wood flooring","a wooden plank or parquet floor"),
    new Definition("Carpet","an indoor carpet floor texture"),
    new Definition("Concrete floors","a concrete floor surface")};
   if(Has("ceiling|ceilings|ceil"))return new[]{
    new Definition("Ceiling tiles","suspended ceiling tiles or panels"),
    new Definition("Plaster ceilings","a smooth plaster ceiling"),
    new Definition("Wood ceilings","a wood plank ceiling")};
   if(Has("woods?|wooden|timber|planks?"))return new[]{
    new Definition("Wood grain","a plain natural wood grain or veneer texture"),
    new Definition("Wood planks","wooden boards and plank seams"),
    new Definition("Painted wood","painted or stained weathered wooden boards"),
    new Definition("Bark","rough tree bark texture")};
   if(Has("metal|metallic|steel|iron"))return new[]{
    new Definition("Smooth metal","smooth metal sheet or plate"),
    new Definition("Rusty metal","metal surface with rust and wear"),
    new Definition("Corrugated metal","corrugated ridged sheet metal"),
    new Definition("Metal grates","metal mesh or perforated grate")};
   if(Has("rocks?|stone|stones"))return new[]{
    new Definition("Rock surfaces","natural uneven rocky surface"),
    new Definition("Pebbles & gravel","loose small stones or gravel"),
    new Definition("Stone masonry","built stone block masonry"),
    new Definition("Mossy rock","rock surface with moss or vegetation")};
   return null;
  }
  internal static ResultFacets BuildGround(IEnumerable<Asset> results,Definition[] defs,Func<Asset,float[]> scores,bool low,CancellationToken token){
   var f=new ResultFacets();
   foreach(var a in results){token.ThrowIfCancellationRequested();var labels=new HashSet<string>(StringComparer.Ordinal);var v=scores?.Invoke(a);
    if(v!=null&&v.Length==defs.Length+1){int best=0;for(int i=1;i<defs.Length;i++)if(v[i]>v[best])best=i;if(v[best]>=(low?.045f:.075f)&&v[best]>=v[defs.Length]+.006f)labels.Add(defs[best].Label);}
    if(f.memberships.ContainsKey(a.Path))continue;f.memberships[a.Path]=labels;
    foreach(var l in labels){f.counts.TryGetValue(l,out int n);f.counts[l]=n+1;}
   }return f;
  }
  internal static ResultFacets Build(IEnumerable<Asset> results,Func<Asset,float[]> scores,bool low,CancellationToken token,string query=null){
   var defs=GroundDefinitions(query);if(defs!=null)return BuildGround(results,defs,null,low,token);
   var f=new ResultFacets();
   foreach(var a in results){token.ThrowIfCancellationRequested();var labels=Metadata(a);
    // Strong atlas provenance is preferable to a wall-like patch inside an atlas.
    if(scores!=null&&!labels.Contains("Skin textures")&&!labels.Contains("Vehicle textures")&&!labels.Contains("Weapons"))
     labels.UnionWith(VisualLabels(scores(a),low));
    if(labels.Count==0)labels.Add(Other);
    if(f.memberships.ContainsKey(a.Path))continue;
    f.memberships[a.Path]=labels;
    foreach(var l in labels){f.counts.TryGetValue(l,out int n);f.counts[l]=n+1;}
   }
   return f;
  }
 }
}
