using System;
using System.Collections.Generic;
using System.Linq;
namespace ThorAssetLibrary {
 internal static class ModelSemanticSearch {
  internal static readonly string[] Concepts={"police","fire engine","ambulance","taxi","car","truck","motorcycle","bicycle","airplane","helicopter","boat","train","pedestrian","weapon","building","house","tree","furniture","chair","table","door","window","street furniture","vehicle upgrade","road","sign","traffic light","fence","wall","stairs","garage","shop","interior","bridge"};
  static string Clean(string s)=>(s??"").ToLowerInvariant().Replace('_',' ').Replace('-',' ').Replace('/',' ');
  static bool Has(string value,string[] terms)=>terms.Any(x=>value.IndexOf(x,StringComparison.Ordinal)>=0);
  // Filename fragments are not words: crockery, rocket launchers, and
  // V-Rock branded buildings do not describe natural stone.
  internal static bool RockCue(string text){
   string s=Clean(text);return s.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries).Any(w=>
    (w.Contains("rock")&&!w.Contains("crock")&&!w.Contains("rocket")&&!w.Contains("vrock")&&!w.Contains("rockstar"))||w.Contains("boulder")||w.Contains("stone"));
  }
  internal static bool IsRockSynonym(string q)=>new[]{"rock","rocks","stone","stones","boulder","boulders"}.Contains((q??"").Trim().ToLowerInvariant());
  internal static string Canonical(string q)=>IsRockSynonym(q)?"stone":(q??"").Trim();
  internal static bool RockQuery(string q)=>Clean(q).Split(' ').Any(w=>new[]{"rock","rocks","rocky","stone","stones","boulder","boulders"}.Contains(w));
  internal static bool FenceQuery(string q)=>Clean(q).Split(' ').Any(w=>w=="fence"||w=="fences");
  internal static string[] FacetLabels(string q)=>RockQuery(q)?new[]{"Rocks","Rocky landmass","Other rock results"}:FenceQuery(q)?new[]{"Wooden fences","Metal fences","Other fences"}:Clean(q).Contains("kitchen")?new[]{"Kitchen furniture","Dishes and utensils","Kitchen appliances"}:new[]{"Architecture","Furniture","Nature and vegetation","Terrain and rocks","Street props","Vehicles","Characters","Other objects"};
  internal static string[] FacetPrompts(string q)=>RockQuery(q)?new[]{"an individual rock or boulder, discrete stone object","a large rocky landmass, cliff, rocky terrain or outcrop","a different object not made of natural rock"}:FenceQuery(q)?new[]{"a wooden fence made of timber planks","a metal fence made of wire, iron or steel","a different fence or barrier"}:Clean(q).Contains("kitchen")?new[]{"kitchen furniture, counter, cabinets","dishes, plates, mugs and cutlery","kitchen appliances, oven, refrigerator"}:new[]{"a building or architectural element","a piece of furniture","a tree or natural vegetation","terrain, ground, rock or cliff","a street prop or street furniture","a vehicle","a person or character","a miscellaneous object"};
  internal static string ChooseFacet(string[] labels,float[] scores){if(labels.Length==0||scores.Length!=labels.Length)return null;int best=0;for(int i=1;i<scores.Length;i++)if(scores[i]>scores[best])best=i;return labels[best];}
  internal static bool RejectRelated(float negativeSimilarity,float positiveSimilarity,bool belongsToNegativeFamily)=>negativeSimilarity>=.94f&&negativeSimilarity>positiveSimilarity+.04f||belongsToNegativeFamily&&negativeSimilarity>=.68f&&negativeSimilarity>positiveSimilarity+.05f;
  internal static string[] Tags(ModelEntry m){
   string name=Clean(m.Name),cat=Clean(m.Category),dict=Clean(m.Dictionary),display=Clean(m.DisplayName),s=name+" "+dict+" "+display;var tags=new HashSet<string>();
   void Tag(string tag,params string[] cues){if(Has(s,cues))tags.Add(tag);}
   if(m.Police||(cat.Contains("skins")&&new[]{"lapd","sfpd","lvpd","csher","dsher","copgrl"}.Any(name.StartsWith))||Has(s,new[]{"police","copcar","copbike","polmav","swat","fbi","sheriff"," cop "})||(cat.Contains("skins")&&name.StartsWith("cop"))||name=="cop"||name.StartsWith("police"))tags.Add("police");
   Tag("ambulance","ambulance","ambulan","paramedic");Tag("fire engine","firetruck","firetruk","fire eng","fireman");Tag("taxi","taxi","cabby","cabbie");
   if(cat.Contains("vehicles cars"))tags.Add("car");if(cat.Contains("vehicles trucks")||cat.Contains("vehicles monster trucks"))tags.Add("truck");if(cat.Contains("motorcycle")||cat.Contains("quad bike"))tags.Add("motorcycle");if(cat.Contains("bicycles"))tags.Add("bicycle");if(cat.Contains("planes"))tags.Add("airplane");if(cat.Contains("helicopter"))tags.Add("helicopter");if(cat.Contains("boats"))tags.Add("boat");if(cat.Contains("trains"))tags.Add("train");if(cat.Contains("skins"))tags.Add("pedestrian");if(cat.Contains("weapons"))tags.Add("weapon");if(cat.Contains("upgrade"))tags.Add("vehicle upgrade");if(cat.Contains("interior"))tags.Add("interior");
   if(RockCue(s))tags.Add("rock");Tag("grass","grass","grassy");Tag("moss","moss","lichen");Tag("building","building","bldg","build","tower","apart","office","house","hotel","skyscrap");Tag("house","house","home","bungalow");Tag("tree","tree","palm","pine","oak","bush","plant");Tag("chair","chair","seat","stool","sofa");Tag("table","table","desk");Tag("furniture","chair","seat","stool","sofa","table","desk","cabinet","wardrobe","bed","shelf");Tag("door","door","gate");Tag("window","window","wndw");Tag("street furniture","bench","lamp","bollard","hydrant","bin");Tag("road","road","asphalt","street","highway","freeway");Tag("sign","sign","billboard","banner");Tag("traffic light","trafficlight","traffic light","trf light","traffic signal");Tag("fence","fence","railing","barrier");Tag("wall","wall");Tag("stairs","stair","steps");Tag("garage","garage");Tag("shop","shop","store","market");Tag("bridge","bridge","viaduct");
   return tags.ToArray();
  }
  static string NormalizeQuery(string query){
   string q=(IsRockSynonym(query)?"rock":Clean(query).Trim()).Replace("grassy","grass").Replace("boulders","rock").Replace("stones","rock").Replace("rocks","rock");foreach(var pair in new[]{new[]{"law enforcement","police"},new[]{"cop cars","police car"},new[]{"cop car","police car"},new[]{"motorbike","motorcycle"},new[]{"motorcycles","motorcycle"},new[]{"cars","car"},new[]{"vehicles","vehicle"},new[]{"trucks","truck"},new[]{"helicopters","helicopter"},new[]{"planes","airplane"},new[]{"bikes","bicycle"},new[]{"fire truck","fire engine"},new[]{"pedestrians","pedestrian"},new[]{"weapons","weapon"}})q=q.Replace(pair[0],pair[1]);return q;
  }
  internal static List<ModelEntry> Rank(IEnumerable<ModelEntry> candidates,string query,IEnumerable<string> inferred=null){
   string raw=Clean(query).Trim(),q=NormalizeQuery(query);if(q.Length==0)return candidates.ToList();
   var words=q.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries).Where(x=>x!="a"&&x!="an"&&x!="the"&&x!="model"&&x!="3d"&&x!="of").ToArray();
   if(words.Length==0)return candidates.ToList();var concepts=new HashSet<string>(inferred??new string[0],StringComparer.OrdinalIgnoreCase);
   var ranked=new List<Tuple<ModelEntry,int>>();foreach(var m in candidates){
    string name=Clean(m.Name),dict=Clean(m.Dictionary),display=Clean(m.DisplayName),cat=Clean(m.Category);var tags=m.SemanticTags??(m.SemanticTags=Tags(m));var tagWords=string.Join(" ",tags).Split(' ');
    int score=0;bool all=true;foreach(string word in words){int match=word=="rock"?(RockCue(name)?22:RockCue(display)?20:RockCue(dict)?16:tagWords.Contains(word)?14:0):name.Contains(word)?22:display.Contains(word)?20:dict.Contains(word)?16:tagWords.Contains(word)?14:cat.Contains(word)?9:0;if(match==0){all=false;break;}score+=match;}
    if(all){if(name.Contains(raw))score+=30;if(display.Contains(raw))score+=18;ranked.Add(Tuple.Create(m,score));}
    else if(concepts.Count>0&&tags.Any(concepts.Contains))ranked.Add(Tuple.Create(m,5));
   }return ranked.OrderByDescending(x=>x.Item2).ThenBy(x=>x.Item1.Name,StringComparer.OrdinalIgnoreCase).Select(x=>x.Item1).ToList();
  }
 }
}
