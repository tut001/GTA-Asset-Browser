using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
namespace ThorAssetLibrary {
 public sealed class SearchPlan {
  public string[] Positive, Negative;
  public float[] Weights;
  public bool WantsLod,WantsMap,WantsText;
  public bool Surface, Brick, Road, Detail, OcrOnly, StrictMaterial, PreserveCalibration;
  public int[] Colors;
 }
 public static class SearchRanking {
  static bool Has(string s,string pattern)=>Regex.IsMatch(s,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  // A fixed bank of mutually competing material concepts provides a
  // rejection test beyond nearest-neighbour similarity. Only activate when
  // a material family is recognized; do not contrast a query against itself.
  static readonly string[][] MaterialFamilies={
   new[]{"sand|sandy|beach|dune","clean fine-grained desert sand or beach sand, flat sand texture"},
   new[]{"dirt|soil|mud|earth","bare soil, muddy earth or dirt ground"},
   new[]{"grass|grassy|lawn|turf","grass blades or grassy lawn ground"},
   new[]{"vegetation|foliage|leaves|moss","tree foliage, leaves or shrub vegetation"},
   new[]{"sidewalk|sidewalks|footpath|walkway|curb|kerb|paving","pedestrian sidewalk, concrete paving slabs or curb edge"},
   new[]{"concrete|cement","poured concrete or cement surface"},
   new[]{"asphalt|road|tarmac","asphalt pavement or road surface"},
   new[]{"rock|stone|slate|marble|granite|gravel","rock, gravel or coarse natural stone material"},
   new[]{"wood|wooden|timber|plank|boards","wood grain or wooden plank surface"},
   new[]{"metal|steel|iron|rust|aluminium|aluminum","metal plate or metallic surface"},
   new[]{"fabric|cloth|carpet|leather|textile","cloth, carpet, fabric or leather textile"},
   new[]{"brick|brickwork|bricks","small brick masonry pattern"},
   new[]{"wall|walls|plaster|paint|painted|stucco|wallpaper|wallpapers","painted plaster or stucco wall"},
   new[]{"tile|tiles|ceramic","ceramic tile surface with regular joints"},
   new[]{"floor|floors|flooring","an interior floor material surface"},
   new[]{"ceiling|ceilings|ceil","an architectural ceiling tile or panel surface"},
   new[]{"roof|roofs|roofing","a rooftop or roofing tile texture"},
   new[]{"glass|window|windows","architectural glass or window panes"},
   new[]{"water|ocean|lake","water surface or rippling water"},
   new[]{"snow|ice","snow or ice surface"}
  };
  static void AddMaterialContrast(SearchPlan p,string q){
   var matched=MaterialFamilies.Where(x=>Has(q,@"\b("+x[0]+@")\b")).ToArray();
   if(matched.Length==0)return;
   p.StrictMaterial=true;
   bool sidewalk=Has(q,@"\b(sidewalks?|footpath|walkway|curb|kerb|paving)\b");
   bool wall=Has(q,@"\b(walls?|plaster|stucco|wallpapers?)\b");
   bool genericWall=HybridTextureSearch.GenericWall(q),wallpaper=HybridTextureSearch.WallpaperQuery(q);
   bool architectural=wall||Has(q,@"\b(floor|floors|flooring|ceiling|ceilings|ceil|roof|roofs|roofing)\b");
   bool grass=Has(q,@"\b(grass|grassy|lawn|turf)\b");
   bool dirt=Has(q,@"\b(dirt|soil|mud|earth)\b");
   if(Has(q,@"\b(sand|sandy|beach|dune)\b"))p.Positive=new[]{q,"a seamless texture of fine beach sand or desert sand","a sandy ground texture including natural sand blended with sparse grass, soil or small stones"};
   else if(sidewalk)p.Positive=new[]{q,"a top down pedestrian sidewalk texture with paving slabs and joints","a concrete or worn stone footpath, paved pedestrian walkway, curb edge or sidewalk blending into a street"};
   else if(wallpaper)p.Positive=new[]{q,"a seamless room wallpaper texture with floral, ornamental or striped repeating pattern","a decorative interior wall covering with wallpaper border or wainscoting"};
   else if(genericWall)p.Positive=new[]{q,"a flat interior or exterior wall surface material, plaster, brick, tiles or cladding","a decorative room wallpaper texture, patterned wall covering or painted wall with border and wainscoting"};
   else if(wall)p.Positive=new[]{q,"a vertical building wall surface texture of plaster, brick or cladding","a close-up architectural wall material with no floor or ground"};
   else if(grass)p.Positive=new[]{q,"a seamless close-up ground texture of grass blades or turf","a top down grassy lawn or grassy terrain texture"};
   else if(dirt)p.Positive=new[]{q,"a top down texture of bare soil and earthy dirt ground","a close-up brown muddy earth or dry soil ground texture"};
   p.Weights=new[]{.20f,.45f,.35f};
   // A sidewalk may be concrete/brick/stone; a wall may be made of
   // almost any material. Contrast by use, not incompatible material labels.
   bool Compatible(string[] family)=>sidewalk&&Has(family[0],"concrete|rock|brick|tile")||architectural&&Has(family[0],"concrete|brick|rock|wood|metal|tile|plaster")||(genericWall||wallpaper)&&Has(family[0],"fabric|cloth");
   p.Negative=p.Negative.Concat(MaterialFamilies.Except(matched).Where(x=>!Compatible(x)).Select(x=>x[1])).Concat(new[]{"a game character clothing or body part texture atlas","a vehicle body panel or vehicle texture atlas","a furniture object texture atlas"}).ToArray();
   if(sidewalk)p.Negative=p.Negative.Concat(new[]{"an indoor ceramic floor or carpet texture","a vertical building wall surface","a motorway road with traffic lane markings"}).ToArray();
   if(wall)p.Negative=p.Negative.Concat(new[]{"an indoor floor surface or ceiling seen from above","a terrain ground surface texture"}).ToArray();

  }
  internal static bool VerifyMaterial(SearchPlan p,float positive,float negative,bool broad){
   if(!p.StrictMaterial)return true;float margin=positive-negative;if(positive<.045f)return false;
   return margin>=(p.PreserveCalibration?(broad?-.020f:-.008f):(broad?-.008f:.012f));
  }
  internal static bool VerifiedRelevance(float score,float best,bool multi,bool broad,bool strict){
   if(strict)return score>=best-(broad?.068f:multi?.037f:.046f);
   return score>=best-(broad?.105f:multi?.046f:.065f);
  }
  public static SearchPlan Plan(string q){
   q=(q??"").Trim().ToLowerInvariant();
   bool map=Has(q,@"\b(radar|minimap|map|maps|cartographic)\b"),lod=Has(q,@"\b(lod|lods|low detail)\b");
   bool text=Has(q,@"\b(text|lettering|letters|words|sign|signs|signage|poster|label|logo|graffiti|writing|typography|billboard|advertisement)\b");
   bool brick=Has(q,@"\b(brick|bricks|brickwork|brick wall)\b");
   bool glass=Has(q,@"\b(glass|window|windows|glazing)\b")&&!Has(q,@"\b(wine|drinking|bottle|cup|shard|broken bottle|eyeglasses)\b");
   bool road=Has(q,@"\b(road|roads|asphalt|tarmac|street|highway|carpark|parking|pavement)\b")&&!Has(q,@"\b(sidewalk|footpath|walkway|curb|kerb|paving slab|pedestrian)\b");
   bool detail=Has(q,@"\b(shoe|shoes|sneaker|sneakers|boot|boots|footwear|trainer|trainers|shirt|shirts|trousers|pants|jacket|hat|cap|gloves|belt|face|eyes|hair|watch|wheel|wheels|tire|tyre|headlight|taillight)\b");
   var p=new SearchPlan{Detail=detail&&!map&&!text&&!lod&&!road&&!brick,WantsMap=map,WantsLod=lod,WantsText=text,Surface=!map&&!text&&!lod,Brick=brick&&!map&&!text&&!lod,Road=road&&!brick&&!map&&!text&&!lod,OcrOnly=Has(q,@"^(text|visible text|letters|words|lettering|writing|printed text|readable text)$"),Colors=ColorTerms(q)};
   if(!p.Surface)p.Colors=new int[0];
   if(!p.Surface){
    p.Positive=new[]{q,"a game texture showing "+q};p.Weights=new[]{.65f,.35f};p.Negative=new string[0];return p;
   }
   if(brick){
    p.PreserveCalibration=true;p.StrictMaterial=true;p.Positive=new[]{q,"a game texture of "+q,"close-up of a brick wall made of small staggered masonry bricks"};
    p.Weights=new[]{.30f,.30f,.40f};
    p.Negative=new[]{"a smooth painted plaster wall with no bricks","a surface made of large square ceramic tiles","a wall of large concrete blocks","horizontal wooden boards or metal cladding","a rough natural stone surface with no brick pattern"};
   }else if(glass){
    p.PreserveCalibration=true;p.StrictMaterial=true;p.Positive=new[]{q,"a flat architectural "+q+" material texture","a close-up texture of "+q+" window panes, glazing or reflective building windows"};
    p.Weights=new[]{.15f,.45f,.40f};
    p.Negative=new[]{"a printed sign with the word glass","a drinking glass or glass object isolated on a background","a map or minimap graphic"};
   }else if(road){
    p.PreserveCalibration=true;p.StrictMaterial=true;p.Positive=new[]{q,"a flat top-down "+q+" surface for motor vehicles","asphalt road texture with painted traffic lane markings","unmarked asphalt driving surface texture","an unpaved dirt road surface for vehicle traffic"};
    p.Weights=new[]{.10f,.30f,.20f,.20f,.20f};
    p.Negative=new[]{"a pedestrian sidewalk of concrete slabs and paving stones","a narrow concrete walkway bordered by green grass","loose gravel stones, rocks or bare ground surface","a distant aerial road layout, map or miniature street with grass","a concrete wall or floor with painted warning stripes","a printed road sign or text graphic","a photograph or painting of a bridge or street scene viewed in perspective","a metal guardrail or roadside barrier","a rubber tire tread texture","a metal grille, fence or wire mesh","a sheet of industrial metal with ridges or grooves","a railway track or steel rail texture","a building wall, roof or dirty concrete floor","a vehicle body panel, shadow or black smudge decal","a wooden plank texture","a casino roulette table or fabric texture"};
   }else if(p.Detail){
    p.PreserveCalibration=true;p.StrictMaterial=true;p.Positive=new[]{q,"a close-up game texture of "+q,"a character or object UV texture atlas containing "+q};
    p.Weights=new[]{.30f,.45f,.25f};
    var n=new List<string>{"a texture atlas of unrelated body parts or materials","a plain surface with no identifiable object"};
    if(Has(q,@"\b(shoe|shoes|sneaker|sneakers|boot|boots|footwear|trainer|trainers)\b")){
     n.Add("a shirt, trousers, bare skin or face with no shoes");n.Add("a sneaker sole or tread without the upper shoe");
     if(p.Colors.Contains(0))n.Add("black or dark brown shoes");
     else if(p.Colors.Contains(2))n.Add("white or light colored shoes");
    }
    p.Negative=n.ToArray();p.Colors=new int[0]; // object color must refer to the object rather than the whole atlas

   }else{
    p.Positive=new[]{q,"a flat close-up "+q+" surface material texture","a game texture of "+q};
    p.Weights=new[]{.25f,.45f,.30f};
    p.Negative=new[]{"a printed sign or label with words","a stylized map or minimap graphic"};AddMaterialContrast(p,q);
   }
   return p;
  }
  static readonly string[] ColorNames={"white","grey","black","red","orange","yellow","green","blue","purple","pink","brown","beige"};
  public static int[] ColorTerms(string query){
   var s=(query??"").ToLowerInvariant();
   // Only standalone words; do not match e.g. 'blackboard' or 'redwood'.
   return ColorNames.Select((c,i)=>new{c,i}).Where(x=>Has(s,@"\b"+(x.c=="grey"?"(?:grey|gray)":x.c)+@"\b")).Select(x=>x.i).ToArray();
  }
  public static bool ColorMatches(float[] pixel,int[] wanted,bool broad){
   if(wanted==null||wanted.Length==0)return true;
   if(pixel==null||pixel.Length!=ColorNames.Length)return false;
   foreach(int i in wanted){
    float threshold=i==0?.45f:(i==1?.36f:.25f);
    if(wanted.Length>1)threshold*=.60f;
    if(broad)threshold*=.65f;
    if(pixel[i]<threshold)return false;
   }
   return true;
  }
  public static float ColorBonus(float[] pixel,int[] wanted){
   if(pixel==null||wanted.Length==0)return 0;
   return .025f*wanted.Average(i=>pixel[i]);
  }
  public static bool WithinRelevance(float score,float best,bool multi,bool broad){
   if(broad)return true;
   return score>=best-(multi?.046f:.065f);
  }
  public static bool MaterialMatches(SearchPlan p,float positive,float negative,bool broad){
   return (!p.Brick&&!p.Road)||positive>=negative+(p.Road?(broad?.0f:.030f):(broad?-.030f:-.022f));
  }

  static readonly Regex RoadName=new Regex(@"(?:road|asphalt|tarmac|freeway|highway|carpark|junction|roadway|runway|street|(?:^|_)tar(?:_|\d|$))",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  static readonly Regex NonRoadName=new Regex(@"(?:sidewalk|footpath|walkway|pavement|curb|kerb|grass|guardrail|railtrack|fence|tyre|tire|grille|gravel|roulette|painting|shadow|drainage|wood|wall|roof|(?:^|_)lod)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  internal static readonly string[] RoadExtraNegatives={"a metal electricity transmission pylon cross brace or lattice on transparent background","a patterned indoor floor tile or stair step texture","a mattress or striped fabric upholstery","a close-up concrete or plaster building wall","loose coarse gravel railway ballast or rocky ground","a strip of grass or a grass to dirt terrain blend"};
  static readonly Regex StrongNonRoad=new Regex(@"(?:pylon|matress|mattress|floor|corridor|stairs?|wall|ceil|roof|rail|steel|galvanis|rock|grass|terrazzo|trolley)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
  internal static bool RoadTailMatch(Asset a,float road,float negative,float extraNegative,bool broad){
   string name=Name(a);bool conflict=StrongNonRoad.IsMatch(name)&&!RoadName.IsMatch(name);
   if(conflict&&road-extraNegative<(broad?.025f:.045f))return false;
   return road-Math.Max(negative,extraNegative)>=(broad?-.008f:.012f);
  }
  public static float RoadEvidence(Asset a,float bestRoad,float negative,bool broad,out bool accepted){
   string name=Name(a);bool contrary=NonRoadName.IsMatch(name),hint=RoadName.IsMatch(name)&&!contrary;
   float margin=bestRoad-negative;
   accepted=bestRoad>=(hint?.065f:broad?.100f:.140f)&&margin>=(contrary?.050f:hint?(broad?-.006f:.004f):(broad?-.008f:.018f));
   // Positive filename evidence aids borderline material matches, never rescues a strong visual mismatch.
   return bestRoad*.55f+margin*.80f+(hint?.030f:0)-(contrary?.045f:0);
  }
  public static bool RoadRelevance(float score,float best,bool broad)=>score>=Math.Max(broad?.025f:.050f,best-(broad?.075f:.052f));
  public static float DetailEvidence(float objectScore,float atlasScore,float negative,bool region){
   float signal=region?objectScore:Math.Max(objectScore,atlasScore);
   return signal-.55f*Math.Max(0,negative-signal+.008f);
  }
  // Filename evidence only reorders results that already passed visual/color
  // relevance. The calibrated material/object search families stay unchanged.
  internal static string VisualQuery(string query)=>string.Equals((query??"").Trim(),"ceil",StringComparison.OrdinalIgnoreCase)?"ceiling":query;
  // Conservative recall path for simple ground queries. Strong filename
  // evidence complements the visual rank, without changing calibrated road.
  internal static bool GroundFilenameEvidence(Asset a,string query){
   string q=(query??"").Trim().ToLowerInvariant(),n=Name(a).ToLowerInvariant();
   if(q!="grass"&&q!="dirt")return false;
   if(Has(n,@"(?:sign|logo|shirt|shoe|matress|mattress|wall|roof|vehicle|skin|decal|shadow)"))return false;
   return q=="grass"?Has(n,@"(?:grass|grassy|lawn|turf)"):Has(n,@"(?:dirt|soil|mud)(?:[^a-z]|$)|(?:^|_)dirt|(?:^|_)soil");
  }
  internal static bool FilenamePriorityAllowed(SearchPlan p,string query){
   return !p.Road&&!p.Brick&&!p.Detail&&!p.OcrOnly&&!p.WantsLod&&!p.WantsMap
    &&!Has(query??"",@"\b(road|roads|asphalt|tarmac|street|highway|carpark|parking|pavement|glass|window|windows|glazing)\b")
    &&!RankingCalibration.WhiteShoe(query);
  }
  internal static float FilenameBonus(Asset a,string query,SearchPlan p){
   var rule=FilenamePriority(query,p);return rule==null?0:rule(a);
  }
  internal static Func<Asset,float> FilenamePriority(string query,SearchPlan p){
   if(!FilenamePriorityAllowed(p,query))return null;
   var terms=Regex.Matches((query??"").ToLowerInvariant(),@"[a-z0-9]+").Cast<Match>().Select(m=>m.Value)
    .Where(x=>x.Length>=3&&x!="the"&&x!="and"&&x!="for"&&x!="with"&&x!="texture"&&x!="textures").Distinct().ToArray();
   if(terms.Length==0)return null;
   var patterns=terms.Select(term=>new Regex(@"(?:^|[^a-z])"+Regex.Escape(term)+@"(?:[^a-z]|$|s(?:[^a-z]|$))",RegexOptions.CultureInvariant)).ToArray();
   return a=>{
    string name=Name(a).ToLowerInvariant();int strong=0,weak=0;
    for(int i=0;i<terms.Length;i++){
     string term=terms[i];
     if(term=="ceiling"||term=="ceil"){if(name.Contains("ceil"))strong++;continue;}
     if(patterns[i].IsMatch(name))strong++;
     else if(name.Contains(term)){if(term.Length>=5)strong++;else weak++;}
    }
    if(strong==terms.Length)return .045f;
    if(strong+weak==terms.Length)return .020f;
    // A partial multiword match is weak evidence.
    return (strong+weak)==0?0:.008f*(strong+weak)/terms.Length;
   };
  }
  static string Name(Asset a)=>Path.GetFileNameWithoutExtension(a.Path??"");
  static readonly Regex RadarName=new Regex(@"^(?:radar|minimap)(?:[_\-]?\d+|[_\-].+)?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
  // GTA texture names can place LOD anywhere, including before an arbitrary suffix.
  // Resolution is never sufficient evidence; only the filename stem is checked.
  public static bool IsLod(Asset a)=>!string.IsNullOrEmpty(a.LodSource)||Name(a).IndexOf("lod",StringComparison.OrdinalIgnoreCase)>=0;
  public static bool IsRadar(Asset a){string name=Name(a);return (name.StartsWith("radar",StringComparison.OrdinalIgnoreCase)||name.StartsWith("minimap",StringComparison.OrdinalIgnoreCase))&&RadarName.IsMatch(name);}
  public static bool Eligible(Asset a,SearchPlan p,bool hideLod,bool hideRadar){
   return !(hideLod&&IsLod(a))&&!(hideRadar&&IsRadar(a))&&(!p.WantsLod||IsLod(a))&&(!p.WantsMap||!Has(p.Positive[0],@"^radar(?:\s*\d+)?$")||IsRadar(a));
  }
  public static float Score(Asset a,SearchPlan p,float[] pos,float[] neg){
   float score=0;for(int i=0;i<pos.Length;i++)score+=pos[i]*p.Weights[i];
   return Adjust(a,p,score,neg.Length==0?float.NegativeInfinity:neg.Max());
  }
  public static float Adjust(Asset a,SearchPlan p,float score,float strongest){
   if(!float.IsNegativeInfinity(strongest))score-=.14f*strongest+.65f*Math.Max(0,strongest-score+.02f);
   if(p.Surface){if(!p.WantsLod&&IsLod(a))score-=.045f;if(!p.WantsMap&&IsRadar(a))score-=.12f;}
   return score;
  }
 }
}
