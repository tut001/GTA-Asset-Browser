using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
namespace ThorAssetLibrary {
 internal static class GroundSearchUpgrade {
  internal static bool PrioritizeMarked(string query)=>Regex.IsMatch((query??"").Trim(),@"^(roads?|asphalt|tarmac|streets?)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  internal static bool SidewalkQuery(string query)=>Regex.IsMatch((query??"").Trim(),@"^(sidewalks?|footpaths?|walkways?|paving|curbs?|kerbs?)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  internal static readonly string[] MarkingPrompts={
   "a flat overhead game road texture of gray asphalt with a narrow solid yellow painted edge line",
   "a seamless asphalt road texture with white or yellow continuous or dashed painted vehicle lane lines",
   "a top down flat asphalt road intersection with white painted crossing and traffic lines",
   "a plain gray unmarked asphalt road surface with no painted lines",
   "an unpaved dirt road without painted lane markings",
   "a striped indoor floor, parking wall or other non-road painted striped surface"
  };
  internal static float MarkingContrast(float[] scores){
   if(scores==null||scores.Length!=6)return float.NegativeInfinity;
   return Math.Max(scores[0],Math.Max(scores[1],scores[2]))-Math.Max(scores[3],Math.Max(scores[4],scores[5]));
  }
  // Promote only already accepted matches. A positive margin indicates stripes are
  // more likely to be lane paint than plain asphalt/dirt or non-road striping.
  internal static List<T> MarkedFirst<T>(IEnumerable<T> ordered,Func<T,float> margin){
   return ordered.Select((item,index)=>new{item,index,signal=margin(item)}).OrderByDescending(x=>x.signal>=.008f?2:x.signal>=-.004f?1:0).ThenBy(x=>x.index).Select(x=>x.item).ToList();
  }
  internal static readonly string[] SidewalkPrompts={
   "a flat overhead pedestrian sidewalk of weathered rectangular concrete paving slabs with joints",
   "a pedestrian walkway paved with small brick pavers, cobblestones or concrete paving blocks",
   "a sidewalk concrete curb edge beside an asphalt street, overhead game texture",
   "a plain worn concrete pedestrian footpath texture",
   "a vertical exterior building facade or wall texture",
   "an indoor ceramic floor, tiled carpet or stairway texture",
   "a marked asphalt driving road for motor vehicles",
   "a loose gravel dirt ground or grass terrain texture"
  };
  internal static bool SidewalkEvidence(float positive,float negative,float referenceMargin,bool broad){
   // Competing reference evidence is only a veto if the text is also weak.
   // Preserve sidewalks made of concrete or brick, which naturally overlap other classes.
   float margin=positive-negative;
   if(referenceMargin>=-.012f)return margin>=(broad?-.030f:-.020f);
   return margin>=(broad?-.008f:.012f)&&!(referenceMargin<(broad?-.14f:-.075f)&&margin<(broad?.0f:.018f));
  }
  internal static bool SidewalkReferenceRescue(float similarity,float referenceMargin,float originalPositive,float originalMargin,float sidewalkMargin,bool broad){
   // Recall only with agreement from the reference bank and independently worded prompts.
   return similarity>=(broad?.76f:.78f)&&referenceMargin>=(broad?.008f:.022f)&&originalPositive>=.075f&&originalMargin>=(broad?-.035f:-.018f)&&sidewalkMargin>=(broad?-.025f:-.018f);
  }
 }
}
