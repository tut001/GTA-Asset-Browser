using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
namespace ThorAssetLibrary {
 public sealed class VisionDescription {
  public string Kind {get;set;} public string Description {get;set;}
  public string[] Tags {get;set;} public string[] Materials {get;set;} public string[] Colors {get;set;}
 }
 internal static class AdvancedVisionRanking {
  static readonly Dictionary<string,string> Aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
   {"rocks","rock"},{"boulder","rock"},{"boulders","rock"},{"stone","rock"},{"stones","rock"},{"grassy","grass"},{"grasses","grass"},{"sandy","sand"},{"wooden","wood"},{"metallic","metal"},{"pavement","sidewalk"},{"sidewalks","sidewalk"},{"footpath","sidewalk"},{"roads","road"},{"roadway","road"},{"streets","road"},{"street","road"},{"fences","fence"},{"chairs","chair"},{"walls","wall"},{"cars","car"},{"vehicles","vehicle"},{"dirty","dirt"},{"soil","dirt"},{"earthen","dirt"},{"asphalt","asphalt"},{"tarmac","asphalt"}
  };
  static readonly HashSet<string> Ignore=new HashSet<string>(new[]{"a","an","the","of","with","and","texture","model","asset","made","from"},StringComparer.OrdinalIgnoreCase);
  static string Canon(string x)=>Aliases.TryGetValue(x,out var v)?v:x;
  static string[] Words(string value)=>Regex.Matches((value??"").ToLowerInvariant(),@"[a-z0-9]+").Cast<Match>().Select(m=>Canon(m.Value)).Where(x=>!Ignore.Contains(x)).Distinct().ToArray();
  internal static int Score(VisionDescription item,string query){
   if(item==null)return 0;var terms=Words(query);if(terms.Length==0)return 0;
   var primary=new HashSet<string>(Words(item.Kind));var tags=new HashSet<string>(Words(string.Join(" ",(item.Tags??new string[0]).Concat(item.Materials??new string[0]).Concat(item.Colors??new string[0]))));
   if(terms.Any(x=>!primary.Contains(x)&&!tags.Contains(x)))return 0;
   return terms.Sum(x=>primary.Contains(x)?3:1);
  }
  internal static string Summary(VisionDescription item)=>item==null?"Not analyzed yet.":(item.Kind??"")+"\r\n"+(item.Description??"")+"\r\n\r\nTags: "+string.Join(", ",item.Tags??new string[0])+"\r\nMaterials: "+string.Join(", ",item.Materials??new string[0])+"\r\nColors: "+string.Join(", ",item.Colors??new string[0]);
 }
}
