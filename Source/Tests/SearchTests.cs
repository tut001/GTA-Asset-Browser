using System.Threading;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThorAssetLibrary;
class SearchTests {
 static void Check(bool flag,string name){if(!flag)throw new Exception(name);Console.WriteLine("PASS "+name);}
 static void Main(){
  Check(PortableVisionPlan.Tier("High Quality",false)=="Normal"&&PortableVisionPlan.Tier("CLIP",false)=="Light"&&PortableVisionPlan.Tier("CLIP",true)=="Strong"&&PortableVisionPlan.StandardQuality("Normal")=="High Quality","three model tiers preserve existing Normal/Light engine keys");
  Check(PortableVisionPlan.FullBytes(true)-PortableVisionPlan.FullBytes(false)==PortableVisionPlan.Vulkan.Bytes&&PortableVisionPlan.FullBytes(true)>6600000000L,"Strong download size includes both verified portable runtimes and model projector");
  Check(PortableVisionPlan.Digest.Length==64&&PortableVisionPlan.Digest!=PortableVisionPlan.Weights.Sha,"portable model fingerprint incorporates model, projector, runtime and prompt");
  Check(PortableVisionPlan.RuntimeEntry("llama-server.exe")&&PortableVisionPlan.RuntimeEntry("ggml.dll")&&!PortableVisionPlan.RuntimeEntry("llama-cli.exe")&&!PortableVisionPlan.CrtEntry("mfc140.dll"),"runtime extracts only inference dependencies and license files; no installer");

  Check(GroundSearchUpgrade.PrioritizeMarked("road")&&!GroundSearchUpgrade.PrioritizeMarked("dirt road")&&!GroundSearchUpgrade.PrioritizeMarked("unmarked road"),"painted road priority does not override specific road meaning");
  Check(GroundSearchUpgrade.MarkingContrast(new[]{.20f,.22f,.21f,.14f,.10f,.15f})>.06f&&GroundSearchUpgrade.MarkingContrast(new[]{.14f,.13f,.10f,.17f,.11f,.12f})<0,"marking contrast compares road against unmarked surfaces");
  Check(GroundSearchUpgrade.MarkedFirst(new[]{0,1,2,3},x=>x==2?.019f:x==3?.01f:-.025f).SequenceEqual(new[]{2,3,0,1}),"painted road ordering retains every previously accepted match");
  Check(GroundSearchUpgrade.SidewalkEvidence(.15f,.12f,-.1f,false)&&!GroundSearchUpgrade.SidewalkEvidence(.15f,.145f,-.1f,false)&&GroundSearchUpgrade.SidewalkEvidence(.15f,.145f,-.1f,true),"sidewalk veto requires disagreement with both visual signals and relaxes in broad mode");
  Check(GroundSearchUpgrade.SidewalkEvidence(.15f,.162f,.04f,false)&&!GroundSearchUpgrade.SidewalkEvidence(.15f,.162f,-.04f,false),"reference evidence retains plausible paved sidewalk without ignoring competing categories");
  var navA=new ModelNavigation();navA.Orbit(.3f,.3f);navA.Wheel(120);navA.Pan(2,7);var navB=new ModelNavigation();navB.CopyFrom(navA);Check(navA.Yaw==navB.Yaw&&navA.Pitch==navB.Pitch&&navA.Zoom==navB.Zoom&&navA.PanX==navB.PanX&&navA.PanY==navB.PanY,"linked model view copies camera orientation, zoom and pan");
  int argb=unchecked((int)0x80402010);
  Check(WorkbenchRules.ChannelPixel(argb,TextureChannel.Original)==argb&&WorkbenchRules.ChannelPixel(argb,TextureChannel.RGB)==unchecked((int)0xff402010)&&WorkbenchRules.ChannelPixel(argb,TextureChannel.Alpha)==unchecked((int)0xff808080),"workbench separates RGB and alpha without source changes");
  Check(WorkbenchRules.ChannelPixel(argb,TextureChannel.Red)==unchecked((int)0xff404040)&&WorkbenchRules.ChannelPixel(argb,TextureChannel.Green)==unchecked((int)0xff202020)&&WorkbenchRules.ChannelPixel(argb,TextureChannel.Blue)==unchecked((int)0xff101010),"workbench channel extraction");
  Check(WorkbenchRules.Dimensions(2048,1024,512).Equals(Tuple.Create(512,256))&&WorkbenchRules.Dimensions(64,128,512).Equals(Tuple.Create(64,128))&&WorkbenchRules.Dimensions(1,2048,128).Item1==1,"export preserves aspect ratio, never upscales or creates zero dimension");
  var sampleA=new Asset{Path="a.png"};var sampleB=new Asset{Path="b.png"};var cap=ResultFacets.FromDescriptions(new[]{sampleA,sampleB},a=>a==sampleA?"Sand blend":"Sand dune");
  Check(cap.Count("Sand blend")==1&&cap.Matches(sampleA,new[]{"Sand blend"})&&!cap.Matches(sampleB,new[]{"Sand blend"}),"advanced facets use visual description instead of archive provenance");
  var rng=new Random(18);bool covers=true;for(int z=0;z<1000;z++){float val=(float)(rng.NextDouble()*4-2),slope=(float)(rng.NextDouble()*.2-.1);int low=0,high=200;bool spanOk=ModelRaster.ClipSpan(val,slope,ref low,ref high);for(int x=0;x<201;x++)if(val+slope*x>=0&&(!spanOk||x<low||x>high))covers=false;}Check(covers,"scanline clipping conservatively retains every interior sample");

  var collectionData=new LibraryData();var coll=new AssetCollection{Name="Road project"};collectionData.Collections.Add(coll);
  AssetCollections.Add(coll,false,new[]{"a.png","A.PNG","b.png"});AssetCollections.Add(coll,true,new[]{"c.dff"});
  Check(coll.Paths(false).Count==2&&coll.Paths(true).Count==1&&!AssetCollections.ValidName(collectionData,"road project"),"named collections deduplicate paths and names, distinguish textures and models");
  AssetCollections.Remove(coll,false,new[]{"A.PNG"});Check(coll.Paths(false).SequenceEqual(new[]{"b.png"})&&coll.Paths(true).Count==1,"collection removal leaves other asset types untouched");

  Check(AssetCollections.Members(coll).Select(x=>x.Path).OrderBy(x=>x).SequenceEqual(new[]{"b.png","c.dff"})&&AssetCollections.Members(coll).Count(x=>x.IsModel)==1,"Projects combine both workspaces without duplicate assets");
  var testref=Path.GetTempFileName();try{
   using(var wr=new BinaryWriter(File.Create(testref))){wr.Write(System.Text.Encoding.ASCII.GetBytes("TREF"));wr.Write(1);wr.Write(2);wr.Write(2);foreach(string key in new[]{"road","sand"}){wr.Write((byte)key.Length);wr.Write(System.Text.Encoding.ASCII.GetBytes(key));wr.Write(key=="road"?1f:0f);wr.Write(key=="road"?0f:1f);}}
   var bank=ReferenceMaterialBank.Read(testref,2);Check(bank!=null&&bank.Count==2&&bank.QueryClass("asphalt")=="road"&&bank.QueryClass("sandy")=="sand"&&bank.QueryClass("wooden fence")==null,"material reference pack validates and resolves only simple material queries");
   Check(bank.SupportsBroader("road",new[]{1f,0f},1f)&&!bank.SupportsBroader("road",new[]{0f,1f},1f)&&ReferenceMaterialBank.Read(testref,3)==null,"reference matching rejects competing material and incompatible vector dimensions");
   var fused=ReferenceMaterialBank.Fuse(new[]{0,1,2,3},x=>x==2?1f:x==3?.9f:x==1?.3f:.2f,CancellationToken.None);
   Check(fused.Count==4&&fused[0]==2&&fused.OrderBy(x=>x).SequenceEqual(new[]{0,1,2,3}),"reference ranking can promote a visual match without altering accepted membership");
  }finally{File.Delete(testref);}
  var sandy=new VisionDescription{Kind="sand blend",Tags=new[]{"sand","grass"},Materials=new[]{"sand","grass"},Colors=new[]{"yellow"}};
  var rocky=new VisionDescription{Kind="boulder",Tags=new[]{"moss","rock"},Materials=new[]{"stone"},Colors=new[]{"grey"}};
  Check(AdvancedVisionRanking.Score(sandy,"grassy sand")>0&&AdvancedVisionRanking.Score(sandy,"concrete")==0,"advanced descriptions require every requested concept, include blends");
  Check(AdvancedVisionRanking.Score(rocky,"stone")>0&&AdvancedVisionRanking.Score(rocky,"rock")>0&&AdvancedVisionRanking.Score(rocky,"wooden rock")==0,"advanced search rock and stone aliases with compound material restriction");
  Check(AdvancedVisionRanking.Score(new VisionDescription{Kind="wall",Description="not a road"},"road")==0,"advanced search ignores speculative description text");
  int lo=0,hi=100;Check(ModelRaster.ClipSpan(-.5f,.02f,ref lo,ref hi)&&lo<=25&&lo>=23,"raster scanline clips leading empty pixels");Check(ModelRaster.ClipSpan(1,-.02f,ref lo,ref hi)&&hi>=50&&hi<=52,"raster scanline clips trailing empty pixels");
  lo=0;hi=100;Check(!ModelRaster.ClipSpan(-1,0,ref lo,ref hi),"raster rejects fully exterior scan lines");

  Check(SearchRanking.GroundFilenameEvidence(new Asset{Path="grass4dirty.png"},"grass")&&!SearchRanking.GroundFilenameEvidence(new Asset{Path="grass_wall.png"},"grass")&&!SearchRanking.GroundFilenameEvidence(new Asset{Path="grass4.png"},"road"),"ground filename fallback recovers named grass while rejecting unrelated protected road queries");
  Check(FilenameSearch.Rank(new[]{"a_road.png","road.png","roader.png","other.png"},x=>x,"road").SequenceEqual(new[]{"road.png","roader.png","a_road.png"}),"literal filename ranks exact then prefix then substring");
  Check(!FilenameSearch.Matches("road_red.png","road red")&&FilenameSearch.Matches("ROAD.PNG",".png"),"literal filename is contiguous and case insensitive");
  Check(!SearchRanking.RoadTailMatch(new Asset{Path="des_pylon2.png"},.25f,.2f,.23f,false)&&SearchRanking.RoadTailMatch(new Asset{Path="road1.png"},.25f,.18f,.18f,false),"road tail rejects pylon conflict while retaining road evidence");

  var a=new List<Asset>{
   new Asset{Path=Path.Combine("base","red_brick.png"),Width=128,Height=128,Format="PNG",Hash="a",Transparent=false},
   new Asset{Path=Path.Combine("base","red_brick_copy.png"),Width=128,Height=128,Format="PNG",Hash="a",Transparent=false},
   new Asset{Path=Path.Combine("base","grey_brick.jpg"),Width=256,Height=256,Format="JPG",Hash="b",Transparent=false},
   new Asset{Path=Path.Combine("base","window.png"),Width=128,Height=256,Format="PNG",Hash="c",Transparent=true},
   new Asset{Path=Path.Combine("other","brick.png"),Width=512,Height=512,Format="PNG",Hash="d",Transparent=false}};
  List<Asset> F(string q="",string folder=null,string[] dims=null,string[] fmts=null,int alpha=0,bool dup=false)=>AssetSearch.Filter(a,q,folder,new HashSet<string>(dims??new string[0]),new HashSet<string>(fmts??new string[0]),alpha,dup);
  Check(F().Count==5,"unfiltered");
  Check(F("BRICK red").Count==2,"case insensitive multi-term filename");
  Check(F("brick",dims:new[]{"128 × 128","256 × 256"}).Count==3,"multiple resolutions OR");
  Check(F("brick",dims:new[]{"128 × 128","256 × 256"},fmts:new[]{"JPG"}).Count==1,"categories AND");
  Check(F(alpha:1).Count==1,"transparent pixels filter");
  Check(F(alpha:2).Count==4,"opaque pixels filter");
  Check(F(dup:true).Count==4,"exact duplicate hash grouping");
  Check(F(folder:"base").Count==4,"library filter");
  Check(F("unknown").Count==0,"no matches");
  a.Add(new Asset{Path=Path.Combine("base","pending.png"),Format="PNG"});
  a.Add(new Asset{Path=Path.Combine("base","pending2.png"),Format="PNG"});
  Check(F("pending").Count==2,"discovered assets searchable before metadata");
  Check(F(alpha:2).Count==4,"unknown alpha not treated as opaque");
  Check(F(dup:true).Count==6,"pending assets not grouped together");
  var dimensions=new[]{new Asset{Width=4,Height=4},new Asset{Width=256,Height=64},new Asset{Width=512,Height=512},new Asset{Width=1024,Height=512},new Asset{Width=128,Height=128},new Asset{Width=256,Height=128},new Asset{Width=1024,Height=1024},new Asset{Width=256,Height=256},new Asset{Width=8,Height=8},new Asset{Width=16,Height=16},new Asset{Width=64,Height=64},new Asset{Width=32,Height=32},new Asset{Width=128,Height=128},new Asset()};
  Check(System.Linq.Enumerable.SequenceEqual(AssetSearch.Resolutions(dimensions),new[]{"1024 × 1024","512 × 512","256 × 256","128 × 128","64 × 64","32 × 32","16 × 16","8 × 8","4 × 4","1024 × 512","256 × 128","256 × 64"}),"resolution ordering: square first, descending, then rectangular");
  foreach(int width in new[]{940,1310,1920,2560})foreach(int dpi in new[]{96,120,144,192}){
   var b=ToolbarGeometry.Calculate(width,dpi);
   bool valid=true;for(int i=0;i<b.Length;i++){valid&=b[i].X>=0&&b[i].Right<=width&&b[i].Width>0&&b[i].Y>=0&&b[i].Bottom<ToolbarGeometry.HeaderHeight(width,dpi);if(i>0)valid&=b[i-1].Right<b[i].X;}
   Check(valid,"toolbar no overlap/clipping: "+width+"px, "+dpi+" DPI");
  }
  Check(ToolbarGeometry.Calculate(940,96).Length==4&&ToolbarGeometry.ModelToolbar(940,96).Length==3,"folder action removed from both toolbars");
  Check(ToolbarGeometry.Calculate(940,96)[0].Width>=590&&ToolbarGeometry.ModelToolbar(940,96)[0].Width>=650,"search receives reclaimed folder-button space");
  Check(ToolbarGeometry.ModelCategoryHeight(300)==84&&ToolbarGeometry.ModelCategoryHeight(900)==900-ToolbarGeometry.ModelSidebarFixedHeight,"sidebar category remains usable at small heights and expands on large windows");
  var libraries=new List<string>{"gta3","Single"};
  Check(BrowserDefaults.LibraryAt(libraries,-1)==null,"All libraries is independent of real folders");
  Check(BrowserDefaults.LibraryAt(libraries,0)=="gta3"&&BrowserDefaults.LibraryAt(libraries,1)=="Single","first and second actual libraries not shifted");
  Check(BrowserDefaults.HideIdentical&&BrowserDefaults.Alpha==0&&BrowserDefaults.LibraryIndex==-1,"startup defaults: all libraries and exact duplicates hidden");
  var mixed=new LibraryData{Folders=new List<string>{"Single"},Assets=new List<Asset>{new Asset{Path=Path.Combine("gta3","road.png")},new Asset{Path=Path.Combine("Single","sign.png")}}};
  Check(BrowserDefaults.Unassigned(mixed).Count==1,"detect orphan indexed asset");
  Check(BrowserDefaults.RecoverRoots(mixed,new[]{"gta3","unused"})==1&&mixed.Folders.Contains("gta3")&&!mixed.Folders.Contains("unused"),"recover known missing root only");
  Check(BrowserDefaults.Unassigned(mixed).Count==0,"both roots restored with all indexed files");
  var alt=new BareAltState();
  Check(!alt.Key(true,0x12,false)&&alt.Key(false,0x12,false),"bare Alt only release consumed");
  alt.Key(true,0x12,false);alt.Key(true,0x73,false);Check(!alt.Key(false,0x12,false),"Alt+F4 not consumed");
  alt.Key(true,0x12,false);alt.Key(true,0x20,false);Check(!alt.Key(false,0x12,false),"Alt+Space not consumed");
  alt.Key(true,0xA5,true);Check(!alt.Key(false,0xA5,true),"AltGr not consumed");
  Check(!alt.Key(false,0x12,false),"unmatched Alt release not consumed");
  Check(BrowserDefaults.PixelFit(200,200,16,16)==12,"16x16 preview uses integer magnification");
  Check(BrowserDefaults.PixelFit(208,208,16,16)==13,"16x16 preview at exact fit");
  Check(BrowserDefaults.PixelFit(200,100,512,256)==200.0/512,"large preview fits without stretching");
  var sand=SearchRanking.Plan("sand");Check(sand.StrictMaterial&&sand.Negative.Any(x=>x.Contains("concrete"))&&sand.Negative.Any(x=>x.Contains("carpet"))&&sand.Negative.Any(x=>x.Contains("vegetation")),"sand contrast uses concrete, carpet and foliage negatives");
  Check(SearchRanking.VerifyMaterial(sand,.14f,.10f,false)&&!SearchRanking.VerifyMaterial(sand,.10f,.15f,false)&&!SearchRanking.VerifyMaterial(sand,.10f,.15f,true),"stronger competing material rejected even in broader search");
  Check(!SearchRanking.VerifyMaterial(sand,.10f,.105f,false)&&SearchRanking.VerifyMaterial(sand,.10f,.105f,true),"broader material search relaxes only borderline contrasts");
  Check(!SearchRanking.VerifiedRelevance(.02f,.15f,false,true,true),"broader material results never fill with distant tail");
  Check(new[]{"road","white brick","white shoe","glass","ceiling","floor","roof"}.All(q=>SearchRanking.Plan(q).StrictMaterial),"material and detail search plans opt into contrast gates");
  foreach(string q in new[]{"sidewalk","wall","dirt","grass"}){var plan=SearchRanking.Plan(q);Check(plan.StrictMaterial&&plan.Negative.Any(x=>x.Contains("furniture"))&&!SearchRanking.VerifyMaterial(plan,.10f,.13f,true),"strict "+q+" search rejects stronger unrelated concept even broadly");}
  var sidewalk=ResultFacets.GroundDefinitions("sidewalk");var sidewalkAsset=new Asset{Path="Interior models/Furniture/walk.png"};var ground=ResultFacets.BuildGround(new[]{sidewalkAsset},sidewalk,a=>new[]{.18f,.09f,.07f,.06f,.01f},false,CancellationToken.None);Check(ground.Labels.SequenceEqual(new[]{"Paving slabs"})&&ground.Matches(sidewalkAsset,new[]{"Paving slabs"}),"sidewalk facets use visual subtype instead of archive provenance");
  Check(ResultFacets.Build(new[]{sidewalkAsset},null,false,CancellationToken.None,"sidewalk").Labels.Length==0,"unclassified sidewalk does not show unrelated metadata facets");
  var roadPlan=SearchRanking.Plan("road");
  var glassPlan=SearchRanking.Plan("glass");
  var textPlan=SearchRanking.Plan("text on shop sign");
  var redBrickPlan=SearchRanking.Plan("red brick");
  Check(roadPlan.Positive[1].Contains("surface for motor vehicles")&&roadPlan.Negative.Any(x=>x.Contains("sidewalk")),"road is contextualized as a material and map is contrasted");
  Check(glassPlan.Positive.Any(x=>x.Contains("window panes"))&&glassPlan.Negative.Any(x=>x.Contains("drinking glass")),"glass prioritizes architectural glazing rather than glass objects");
  Check(redBrickPlan.Positive.Take(2).All(x=>x.Contains("red brick"))&&redBrickPlan.Colors.SequenceEqual(new[]{3}),"color and material modifiers preserved");
  Check(!textPlan.Surface&&textPlan.Negative.Length==0,"explicit text searches do not suppress signs");
  var lodNames=new[]{"sjmlodb96.png","LODlastroad.png","vgroad01_lod.png","sfrroad4_LOD.png","24hoursign1_lod.webp","LODplazatile02.png","1linefreewyLOD.webp","2hospital3sfwlod.webp","tarmacLOD_LAn.png","wallLoDcustomsuffix.png"};
  Check(lodNames.All(x=>SearchRanking.IsLod(new Asset{Path=x})),"GTA LOD filename conventions");
  Check(!SearchRanking.IsLod(new Asset{Path="road_32x32.png",Width=32,Height=32}),"small resolution alone does not classify LOD");
  Check(SearchRanking.IsLod(new Asset{Path="melody.png"})&&!SearchRanking.IsLod(new Asset{Path="upload.png"}),"literal case-insensitive LOD substring, including ambiguous filename");
  Check(!SearchRanking.IsLod(new Asset{Path=Path.Combine("LOD archive","road.png")}),"LOD classification ignores parent folder names");
  var radar=new Asset{Path="radar22.png"};var surface=new Asset{Path="road.png"};var lodAsset=new Asset{Path="road_lod.png"};
  Check(SearchRanking.IsRadar(radar)&&!SearchRanking.IsRadar(surface),"radar file detection");
  Check(!SearchRanking.Eligible(lodAsset,roadPlan,true,false)&&SearchRanking.Eligible(lodAsset,roadPlan,false,false),"LOD search filter toggle");
  Check(!SearchRanking.Eligible(radar,roadPlan,false,true)&&SearchRanking.Eligible(radar,roadPlan,false,false),"radar search filter toggle");
  Check(!SearchRanking.Eligible(radar,SearchRanking.Plan("radar"),false,true)&&!SearchRanking.Eligible(lodAsset,SearchRanking.Plan("lod road"),true,false),"explicit queries respect both hide filters");
  Check(SearchRanking.Eligible(lodAsset,SearchRanking.Plan("lod"),false,false)&&!SearchRanking.Eligible(lodAsset,SearchRanking.Plan("lod"),true,false)&&!SearchRanking.Eligible(surface,SearchRanking.Plan("lod"),false,false),"LOD search matches only LOD files");
  var lodFixtures=lodNames.Select((name,i)=>new Asset{Path=Path.Combine("base",name),Width=i%2==0?16:32,Height=i%2==0?16:32,Format="PNG",Hash=i==0?"same":"lod"+i}).ToList();
  lodFixtures.Add(new Asset{Path=Path.Combine("base","small_normal.png"),Width=16,Height=16,Format="PNG",Hash="same"});
  lodFixtures.Add(new Asset{Path=Path.Combine("base","normal32.png"),Width=32,Height=32,Format="PNG",Hash="normal2"});
  lodFixtures.Add(new Asset{Path=Path.Combine("base","radar22.png"),Width=32,Height=32,Format="PNG",Hash="r"});
  List<Asset> LF(string[] dimensions,bool hide,bool dup=false,bool hideRadar=true,SearchPlan plan=null)=>AssetSearch.Filter(lodFixtures,"",null,new HashSet<string>(dimensions),new HashSet<string>(),0,dup,hide,hideRadar,plan);
  Check(LF(new string[0],true).Count==2,"hide LOD/radar applies during unfiltered browsing");
  Check(LF(new[]{"16 × 16"},true).Single().Path.EndsWith("small_normal.png"),"16x16 resolution alone respects hide LOD");
  Check(LF(new[]{"32 × 32"},true).Single().Path.EndsWith("normal32.png"),"32x32 normal texture retained");
  Check(LF(new[]{"16 × 16","32 × 32"},true,true).Count==2,"multiple resolutions and duplicates hide LOD before grouping");
  Check(LF(new[]{"16 × 16"},true,true).Single().Path.EndsWith("small_normal.png"),"eligible normal copy survives identical hidden LOD");
  Check(LF(new string[0],false).Count==lodNames.Length+2,"toggle off restores all LOD names");
  Check(LF(new string[0],true,false,false).Any(SearchRanking.IsRadar),"radar toggle independent of LOD");
  Check(LF(new string[0],true,false,true,SearchRanking.Plan("lod")).Count==0&&LF(new string[0],false,false,true,SearchRanking.Plan("lod")).Count==lodNames.Length,"literal LOD query uses same central filter");
  Check(SearchRanking.Plan("text").OcrOnly&&!SearchRanking.Plan("shop sign").OcrOnly,"standalone text query uses OCR");
  Check(SearchRanking.Plan("white brick").Brick&&SearchRanking.Plan("white brick").Colors.SequenceEqual(new[]{0}),"white brick requires both material and pixel color");
  var whitePixels=new float[12];whitePixels[0]=.8f;
  var beigePixels=new float[12];beigePixels[11]=.85f;
  Check(SearchRanking.ColorMatches(whitePixels,new[]{0},false)&&!SearchRanking.ColorMatches(beigePixels,new[]{0},false),"white pixel gate excludes beige");
  Check(SearchRanking.ColorTerms("redwood").Length==0&&SearchRanking.ColorTerms("gray wall").SequenceEqual(new[]{1}),"color term aliases and full words");
  Check(SearchRanking.ColorTerms("red and white brick").SequenceEqual(new[]{0,3})&&!SearchRanking.ColorMatches(whitePixels,new[]{0,3},false),"multiple color terms must all be present");
  Check(!SearchRanking.WithinRelevance(.05f,.15f,true,false)&&SearchRanking.WithinRelevance(.05f,.15f,true,true),"weak tail is not filled by default, broad mode available");
  Check(!SearchRanking.MaterialMatches(SearchRanking.Plan("brick"),.05f,.13f,false),"brick material contrast rejects stronger non-brick alternative");
  Check(SearchRanking.Score(surface,roadPlan,new[]{.10f,.13f,.14f},new[]{.02f,.03f,.02f})>SearchRanking.Score(radar,roadPlan,new[]{.18f,.10f,.09f},new[]{.20f,.12f,.06f}),"road surface outranks map even with higher raw query similarity");
  Check(SearchRanking.Score(new Asset{Path="window.png"},glassPlan,new[]{.09f,.14f,.15f},new[]{.02f,.03f,.01f})>SearchRanking.Score(new Asset{Path="glass_sign.png"},glassPlan,new[]{.18f,.07f,.06f},new[]{.23f,.01f,.03f}),"window outranks sign with glass text");
  Check(SearchRanking.MaterialMatches(roadPlan,.15f,.10f,false)&&!SearchRanking.MaterialMatches(roadPlan,.12f,.10f,false),"road requires stronger material contrast");
  Check(Enumerable.Range(0,800).Count(i=>SearchRanking.WithinRelevance(.10f,.11f,false,false))==800,"relevance rule has no fixed count ceiling");
  var shoe=SearchRanking.Plan("white shoe");
  Check(shoe.Detail&&shoe.Colors.Length==0&&shoe.Positive.Any(x=>x.Contains("atlas"))&&shoe.Positive.All(x=>x.Contains("white shoe")),"object query preserves color prompt without requiring whole texture to be white");
  Check(!SearchRanking.Plan("white brick").Detail&&SearchRanking.Plan("white brick").Colors.Length==1,"material color gate unchanged");
  bool ok;var roadScore=SearchRanking.RoadEvidence(new Asset{Path="townroad.png"},.12f,.10f,false,out ok);
  Check(ok&&roadScore>.05f,"road name supports positive visual evidence");
  SearchRanking.RoadEvidence(new Asset{Path="townroad.png"},.09f,.14f,false,out ok);Check(!ok,"filename does not rescue visual mismatch");
  SearchRanking.RoadEvidence(new Asset{Path="tyre_tread.png"},.14f,.10f,false,out ok);Check(!ok,"conflicting semantic filename needs stronger evidence");
  SearchRanking.RoadEvidence(new Asset{Path="custom0001.png"},.14f,.09f,false,out ok);Check(ok,"unnamed custom texture can match");
  Check(!SearchRanking.RoadRelevance(.03f,.12f,false)&&!SearchRanking.RoadRelevance(.03f,.12f,true)&&SearchRanking.RoadRelevance(.06f,.12f,true),"road weak tail cut in both normal and broader modes");
  SearchRanking.RoadEvidence(new Asset{Path="unrelated.png"},.08f,.13f,true,out ok);Check(!ok,"broader road rejects strong mismatch");
  Check(SearchRanking.DetailEvidence(.15f,.01f,.04f,true)>SearchRanking.DetailEvidence(.03f,.03f,.04f,false),"local evidence can outrank global atlas score");
  Check(RankingCalibration.WhiteShoe("white shoe")&&RankingCalibration.WhiteShoe("white sneakers")&&!RankingCalibration.WhiteShoe("white shoe sole"),"specialized white shoe query aliases are narrow");
  Check(RankingCalibration.ExactRoad("Roads")&&!RankingCalibration.ExactRoad("road blend"),"learned road classifier does not override blend or modifier searches");
  Check(RankingCalibration.SkinPath(Path.Combine("library","Skins","Texture","cesar.png"))&&!RankingCalibration.SkinPath(Path.Combine("library","misc","texture.png")),"folder context optional; exact skin folder names");
  var head=new RankingHead{weights=new[]{2f,-1f},bias=.25f};Check(Math.Abs(head.Evaluate(new[]{.5f,.5f})-.75f)<.00001f,"linear head inference");
  var job=new LibraryData{LastDetailMode="skin",LastDetailScope="my skins",DetailPaused=true};var restored=System.Text.Json.JsonSerializer.Deserialize<LibraryData>(System.Text.Json.JsonSerializer.Serialize(job));Check(restored.DetailPaused&&restored.LastDetailScope=="my skins"&&restored.LastDetailMode=="skin","pause persists scope and mode across restart");
  var old=System.Text.Json.JsonSerializer.Deserialize<LibraryData>("{}");Check(!old.DetailPaused&&old.LastDetailScope==null,"legacy library settings remain compatible");
  var projected=new RankingCalibration{road=new RankingHead{weights=new[]{1f,2f,3f,4f,5f,6f,7f,8f},bias=.5f}};var projection=projected.RoadProjection(new[]{new[]{1f,2f},new[]{3f,4f}},2);float value=projected.RoadScore(projection[0]*.1f+projection[1]*.2f,2,2,.7f,.3f);
  Check(Math.Abs(value-(.5f+.1f+2*.2f+3*.5f+4*1.1f+5*.5f+6*.7f+7*.3f+8*.4f))<.0001f,"road linear projection equals explicit features");
  Check(BrowserDefaults.HideRadar,"radar hidden by default");
  Check(RankingCalibration.RoadMatch(.88f,1f,.02f,false,false)&&!RankingCalibration.RoadMatch(.7f,3f,.03f,false,false),"strict road reference gate rejects unrelated visual tail");
  Check(RankingCalibration.RoadPriority(.95f,1f)>RankingCalibration.RoadPriority(.85f,4f),"marked reference outranks weaker road texture");
  Check(!RankingCalibration.WhiteShoeMatch(3f,-.05f,false,false),"shoe color contrast rejects dark footwear even when atlas score is high");
  ReleaseTests.Run(Check);
  GtaTests.Run(Check);
  LodTests.Run(Check);
  var indexedAssets=new[]{new Asset{Path="lod_texture.png",Hash="same",Width=32,Height=32},new Asset{Path="ordinary.png",Hash="same",Width=32,Height=32},new Asset{Path="atlas.png",LodSource="LOD TXD",Hash="lod",Width=64,Height=64},new Asset{Path="radar00.png",Hash="radar",Width=64,Height=64},new Asset{Path="unfinished.png",Hash="unfinished"}};
  var indexVisible=AiIndexPlan.Select(indexedAssets,true,true);
  Check(indexVisible.Count==1&&indexVisible[0].Path=="ordinary.png","AI indexes visible copies before deduplication; hidden LOD/radar deferred");
  Check(AiIndexPlan.Select(indexedAssets,false,true).Count==2,"unhiding LODs adds their unique hashes to AI indexing");
  Check(AiIndexPlan.Select(indexedAssets,true,false).Count==2,"unhiding radar adds its unique hashes to AI indexing");
  Check(AiIndexPlan.Select(indexedAssets,false,false).Count==3,"AI can index all analyzed unique files when both filters disabled");
  InteractionTests.Run(Check);
  ModelTests.Run(Check);
  DiscoveryTests.Run(Check);
 }
}
