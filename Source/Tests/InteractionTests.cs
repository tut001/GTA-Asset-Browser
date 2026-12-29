using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ThorAssetLibrary;
static class InteractionTests {
 public static void Run(Action<bool,string> check){
  int[] Hits(Rectangle area)=>MarqueeSelection.Hits(area,7,3,100,150,10,10,10).ToArray();
  var box=MarqueeSelection.Bounds(new Point(230,180),new Point(5,5));
  check(Hits(box).SequenceEqual(new[]{0,1,2,3,4,5}),"reverse marquee covers intersecting cards in two rows");
  check(Hits(new Rectangle(110,20,10,120)).Length==0,"marquee ignores empty column gutters");
  check(Hits(new Rectangle(5,330,350,140)).SequenceEqual(new[]{6}),"marquee content coordinates work when scrolled; no phantom last-row cards");
  check(Hits(new Rectangle(0,0,9,100)).Length==0,"marquee outside card area selects nothing");
  check(MarqueeSelection.Combine(new[]{"a","b"},new[]{"b","c"},MarqueeMode.Replace).SetEquals(new[]{"b","c"}),"marquee replace selection");
  check(MarqueeSelection.Combine(new[]{"a","b"},new[]{"b","c"},MarqueeMode.Add).SetEquals(new[]{"a","b","c"}),"marquee add selection");
  check(MarqueeSelection.Combine(new[]{"a","b"},new[]{"B","c"},MarqueeMode.Toggle).SetEquals(new[]{"a","c"}),"marquee toggle against original selection, case insensitive");
  var skin=new Asset{Path="GTA/Skins/Textures/cop/texture.png"};
  var wall=new Asset{Path="GTA/World models/Textures/city/police_wall.png"};
  var decal=new Asset{Path="GTA/Other/Textures/police_decal.png"};
  var unknown=new Asset{Path="custom/misc_random.png"};
  var ranked=new[]{wall,skin,decal,unknown};
  var facets=ResultFacets.Build(ranked,null,false,System.Threading.CancellationToken.None);
  check(facets.Count("Skin textures")==1&&facets.Count("Walls")==1&&facets.Count("Decals & logos")==1&&facets.Count("World model textures")==1,"result facets derive exact folders and filename categories");
  check(facets.Count(ResultFacets.Other)==1&&!facets.Labels.Contains("Weapons"),"facets show only categories present and include unclassified textures");
  var narrowed=ranked.Where(a=>facets.Matches(a,new[]{"Decals & logos","Walls"})).ToArray();
  check(narrowed.SequenceEqual(new[]{wall,decal}),"multiple result facets use OR within the group and preserve search rank");
  check(ranked.All(a=>facets.Matches(a,new string[0])),"unchecked dynamic facets never change ranking or omit results");
  var scores=new float[ResultFacets.Prompts.Length];scores[0]=.2f;scores[1]=.19f;scores[6]=.19f;scores[7]=.17f;scores[scores.Length-1]=.04f;
  var visual=ResultFacets.Build(new[]{unknown,skin},a=>scores,false,System.Threading.CancellationToken.None);
  check(visual.Count("Building textures")==1&&visual.Count("Walls")==1&&visual.Count("Skin textures")==1,"visual facets use existing scores and respect strong skin provenance");
  scores[scores.Length-1]=.3f;
  check(!ResultFacets.VisualLabels(scores,false).Any(),"visual facets abstain when miscellaneous texture evidence wins");
  var ceiling=new Asset{Path="whatever/las2ceil_64.png"};var irrelevantName=new Asset{Path="whatever/texture.png"};
  check(SearchRanking.VisualQuery("CEIL")=="ceiling","ceiling abbreviation expands for semantic search");
  check(SearchRanking.FilenameBonus(ceiling,"ceiling",SearchRanking.Plan("ceiling"))>0&&SearchRanking.FilenameBonus(irrelevantName,"ceiling",SearchRanking.Plan("ceiling"))==0,"named ceiling/ceil textures receive relevant filename priority");
  check(SearchRanking.FilenameBonus(ceiling,"ceil",SearchRanking.Plan("ceil"))==SearchRanking.FilenameBonus(ceiling,"ceiling",SearchRanking.Plan("ceiling")),"ceiling aliases match equally in filenames");
  foreach(var q in new[]{"road","road blend","asphalt","white shoe","white brick","glass","windows","visible text"})
   check(!SearchRanking.FilenamePriorityAllowed(SearchRanking.Plan(q),q),"filename preference leaves established "+q+" search unchanged");
  check(SearchRanking.FilenameBonus(new Asset{Path="red_wall.png"},"red wall",SearchRanking.Plan("red wall"))>SearchRanking.FilenameBonus(new Asset{Path="wall.png"},"red wall",SearchRanking.Plan("red wall")),"all query words earn more filename evidence than partial matches");
  var wide=FacetBarLayout.Calculate(600,new[]{55,120,110,130},110,28,7,5);
  check(wide.Chips.Length==4&&wide.Overflow.IsEmpty&&wide.Chips.All(x=>x.Y==7),"wide filter bar uses one row and no overflow");
  var medium=FacetBarLayout.Calculate(250,new[]{55,110,120,100},100,28,7,5);
  check(medium.Chips.Length==4&&medium.Overflow.IsEmpty&&medium.Chips.Select(x=>x.Y).Distinct().Count()==2,"filter bar wraps into two rows");
  var narrow=FacetBarLayout.Calculate(210,new[]{55,110,120,100,100,100,100},95,28,7,5);
  var visible=narrow.Chips.Concat(new[]{narrow.Overflow}).ToArray();
  check(!narrow.Overflow.IsEmpty&&narrow.Chips.Length<7&&visible.Select(x=>x.Y).Distinct().Count()<=2,"many dynamic filters collapse into overflow instead of a third row");
  check(visible.All(x=>x.Left>=7&&x.Right<=203&&x.Bottom<=narrow.Height-7)&&visible.SelectMany((r,i)=>visible.Skip(i+1).Select(q=>!r.IntersectsWith(q))).All(x=>x),"overflow and filter chips stay in bounds and never overlap");
  var tiny=FacetBarLayout.Calculate(80,new[]{55,110,120,100,100,100},95,28,7,5);
  check(!tiny.Overflow.IsEmpty&&tiny.Overflow.Right<=73,"very narrow filter bar clamps overflow width");
  var compact=FacetBarLayout.Calculate(450,new[]{55,110,120,100},140,28,7,5,true);
  check(compact.Chips.Length==0&&!compact.Overflow.IsEmpty&&compact.Height==42,"compact floating window has only one dropdown row");
  var empty=FacetBarLayout.Calculate(400,new int[0],140,28,7,5,true);
  check(empty.Height==0&&empty.Overflow.IsEmpty,"compact layout has no empty filter band");
  int remainder=0;
  check(WheelMath.Rows(60,ref remainder,3)==0&&WheelMath.Rows(60,ref remainder,3)==3,"precision wheel accumulates two half-notch events");
  WheelMath.Rows(80,ref remainder,3);
  check(WheelMath.Rows(-60,ref remainder,3)==0&&WheelMath.Rows(-60,ref remainder,3)==-3,"wheel remainder resets on direction reversal");
  check(WheelMath.PixelTarget(50,100,120,70)==0&&WheelMath.PixelTarget(50,100,-120,70)==100,"hover wheel movement clamps at both scroll boundaries");
  check(!WheelMath.CanMove(0,100,120)&&!WheelMath.CanMove(100,100,-120)&&WheelMath.CanMove(50,100,-120),"inner list at edge allows scroll chaining to parent");
  var temp=Path.Combine(Path.GetTempPath(),"thor_copy_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
  try{
   var dir1=Directory.CreateDirectory(Path.Combine(temp,"one")).FullName;var dir2=Directory.CreateDirectory(Path.Combine(temp,"two")).FullName;
   var dest=Directory.CreateDirectory(Path.Combine(temp,"destination")).FullName;var a=Path.Combine(dir1,"wall.png");var b=Path.Combine(dir2,"wall.png");var c=Path.Combine(dir2,"glass.png");
   File.WriteAllText(a,"one");File.WriteAllText(b,"two");File.WriteAllText(c,"glass");
   check(TextureFolderCopy.HasConflicts(new[]{a,b},dest)&&!TextureFolderCopy.HasConflicts(new[]{a,c},dest),"folder copy detects filename collisions before copying");
   var report=TextureFolderCopy.Copy(new[]{a,b,c},dest,false);
   check(report.Copied==2&&report.Skipped==1&&File.ReadAllText(Path.Combine(dest,"wall.png"))=="one","skip conflicts preserves existing destination file");
   report=TextureFolderCopy.Copy(new[]{b},dest,true);
   check(report.Copied==1&&report.Renamed==1&&File.ReadAllText(Path.Combine(dest,"wall_2.png"))=="two","keep both assigns non-overwriting numbered filename");
   report=TextureFolderCopy.Copy(new[]{Path.Combine(dest,"wall.png"),Path.Combine(dir1,"missing.png")},dest,true);
   check(report.Skipped==1&&report.Errors.Count==1&&!File.Exists(Path.Combine(dest,"wall_3.png")),"copy skips same file and reports unavailable sources");
   check(File.ReadAllText(a)=="one"&&File.ReadAllText(b)=="two"&&File.ReadAllText(c)=="glass","copy never modifies originals");
  }finally{Directory.Delete(temp,true);}
 }
}
