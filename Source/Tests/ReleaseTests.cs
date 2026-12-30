using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using ThorAssetLibrary;
class ReleaseTests {
 static byte[] Record(string name){
  using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
   w.Write(Encoding.ASCII.GetBytes("COL3"));w.Write(28u);var n=new byte[24];Encoding.ASCII.GetBytes(name).CopyTo(n,0);w.Write(n);w.Write(1234);return m.ToArray();
  }
 }
 static byte[] Chunk(uint type,byte[] data){using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){w.Write(type);w.Write((uint)data.Length);w.Write(0u);w.Write(data);return m.ToArray();}}
 public static void Run(Action<bool,string> check){
  long now=0;var activity=new BackgroundAiActivity(()=>now);
  now=999;check(!activity.IsQuiet(1000),"initial activity delays background AI");
  now=1000;check(activity.IsQuiet(1000),"background AI resumes after idle interval");
  activity.Touch();check(!activity.IsQuiet(350),"new activity interrupts background AI");
  using(var cancellation=new CancellationTokenSource()){cancellation.Cancel();bool cancelled=false;try{activity.WaitForQuiet(cancellation.Token,350);}catch(OperationCanceledException){cancelled=true;}check(cancelled,"background AI wait observes cancellation");}
  now=1350;activity.WaitForQuiet(CancellationToken.None,350);check(activity.IsQuiet(350),"background AI resumes after renewed activity");

  string cacheFixture=Path.Combine(Path.GetTempPath(),"gta-cache-test-"+Guid.NewGuid().ToString("N"));
  try{
   string thumbs=Path.Combine(cacheFixture,"Cache","Texture thumbnails");Directory.CreateDirectory(thumbs);File.WriteAllBytes(Path.Combine(thumbs,"old.png"),new byte[120]);File.WriteAllBytes(Path.Combine(thumbs,"keep.txt"),new byte[20]);
   string old=Path.Combine(cacheFixture,"Data","Model thumbnails v33");Directory.CreateDirectory(old);File.WriteAllBytes(Path.Combine(old,"old.png"),new byte[45]);string ai=Path.Combine(cacheFixture,"Data","SmartSearch");Directory.CreateDirectory(ai);File.WriteAllBytes(Path.Combine(ai,"vectors.bin"),new byte[250]);
   var usage=CacheStorage.Read(cacheFixture,CancellationToken.None);check(usage.CacheBytes==185&&usage.AIData==250&&usage.Total==435,"cache breakdown counts legacy thumbnails, separates AI data");
   check(CacheStorage.PruneThumbnails(cacheFixture,false,CancellationToken.None)==45&&!File.Exists(Path.Combine(old,"old.png")),"obsolete thumbnail versions are pruned");
   check(CacheStorage.Prune(thumbs,0,0,CancellationToken.None)==120&&File.Exists(Path.Combine(thumbs,"keep.txt"))&&File.Exists(Path.Combine(ai,"vectors.bin")),"thumbnail cleanup touches only PNG caches and preserves AI");
   string source=Path.Combine(cacheFixture,"original.img");File.WriteAllText(source,"source");
   string catalogs=Path.Combine(cacheFixture,"Cache","Direct archive catalogs");Directory.CreateDirectory(catalogs);
   string active=Path.Combine(catalogs,"active"),unused=Path.Combine(catalogs,"unused"),unknown=Path.Combine(catalogs,"unknown");foreach(var d in new[]{active,unused,unknown})Directory.CreateDirectory(d);
   ArchiveBrowseCache.Complete(active,source,"test",true);ArchiveBrowseCache.Complete(unused,source,"test",true);
   check(CacheStorage.UnusedCatalogs(cacheFixture,new[]{Path.Combine(active,"favorite.png")}).SequenceEqual(new[]{unused}),"unused archive detection protects nested references and unknown folders");
   CacheStorage.DeleteUnused(cacheFixture,new[]{active,unused,unknown},new[]{active},CancellationToken.None);
   check(Directory.Exists(active)&&Directory.Exists(unknown)&&!Directory.Exists(unused)&&File.Exists(source),"explicit archive cleanup preserves active roots, unknown folders and original source");
   string legacy=Path.Combine(cacheFixture,"Cache","Archive libraries");
   string legacyUnused=Path.Combine(legacy,"old GTA"),legacyActive=Path.Combine(legacy,"active GTA"),legacyMissing=Path.Combine(legacy,"missing GTA"),legacyUnknown=Path.Combine(legacy,"unknown");
   foreach(var d in new[]{legacyUnused,legacyActive,legacyMissing,legacyUnknown})Directory.CreateDirectory(d);
   ArchiveBrowseCache.Complete(legacyUnused,source,"test",true);ArchiveBrowseCache.Complete(legacyActive,source,"test",true);ArchiveBrowseCache.Complete(legacyMissing,source+".missing","test",true);
   File.WriteAllBytes(Path.Combine(legacyUnused,"extract.txd"),new byte[4096]);
   var legacyUsage=CacheStorage.Read(cacheFixture,CancellationToken.None);
   check(legacyUsage.LegacyArchives>=4096&&legacyUsage.Folders["Archive libraries"]==legacyUsage.LegacyArchives&&legacyUsage.OtherCache==0,"legacy extracted archives separately classified and counted");
   var protectedPaths=new[]{active,Path.Combine(legacyActive,"project.dff")};
   check(CacheStorage.UnusedCatalogs(cacheFixture,protectedPaths).SequenceEqual(new[]{legacyUnused})&&CacheStorage.IsLegacyArchive(legacyUnused),"legacy cleanup lists only unused marked roots with available originals");
   CacheStorage.DeleteUnused(cacheFixture,new[]{legacyUnused,legacyActive,legacyMissing,legacyUnknown},protectedPaths,CancellationToken.None);
   check(!Directory.Exists(legacyUnused)&&Directory.Exists(legacyActive)&&Directory.Exists(legacyMissing)&&Directory.Exists(legacyUnknown)&&File.Exists(source),"legacy cleanup preserves active project references, unmarked and missing-original roots");
   check(ToolbarGeometry.ModelCategoryHeight(900,156)==ToolbarGeometry.ModelCategoryHeight(900,84)-72,"category panel adjusts to expanded folder list");
  }finally{Directory.Delete(cacheFixture,true);}
  var unified=new LibraryData{LastRawTestPath="ghost"};unified.Folders.Add("textures");unified.ModelFolders.Add("models");unified.ModelFolders.Add("TEXTURES");
  BrowserDefaults.NormalizeFolders(unified);
  check(unified.Folders.SequenceEqual(new[]{"textures","models"})&&unified.ModelFolders.SequenceEqual(unified.Folders)&&unified.LastRawTestPath==null,"legacy folders unified; implicit ghost path not registered");
  BrowserDefaults.RegisterFolder(unified,"test");unified.LastRawTestPath="test";unified.Assets.Add(new Asset{Path=Path.Combine("test","a.png")});
  check(BrowserDefaults.UnregisterFolder(unified,"TEST")&&unified.LastRawTestPath==null&&unified.Assets.Count==0&&!unified.ModelFolders.Contains("test")&&!unified.Folders.Contains("test"),"remove source from both workspaces and clear legacy auto-registration");
  string compact=Path.Combine(Path.GetTempPath(),"gab-compact-"+Guid.NewGuid().ToString("N")+".bin");
  try{
   var d=new LibraryData{TileSize=128,LastGtaRoot="game",AIEnabled=false};d.Folders.Add("root");d.FavoriteTextures.Add("root/a.png");d.Collections.Add(new AssetCollection{Name="project"});
   for(int i=0;i<80000;i++)d.Assets.Add(new Asset{Path="root/a"+i+".png",Width=256,Height=128,Bytes=42,Modified=8,Format="PNG",Transparent=true,Hash=new string('a',64),Thumb="thumb",BaseHash=new string('b',64),PixelHash=i%2==0?null:new string('c',64),AiHash=new string('d',64),SeamlessAxesV2=i%2==0?(int?)null:3,LodSource=i%2==0?null:"lod"});
   var clock=System.Diagnostics.Stopwatch.StartNew();
   LibraryBinaryIndex.Write(compact,d,x=>System.Text.Json.JsonSerializer.Serialize(x));double writeMs=clock.Elapsed.TotalMilliseconds;clock.Restart();
   var copy=LibraryBinaryIndex.Read(compact,x=>System.Text.Json.JsonSerializer.Deserialize<LibraryData>(x));double readMs=clock.Elapsed.TotalMilliseconds;
   check(copy.Assets.Count==d.Assets.Count&&copy.Assets[0].PixelHash==null&&copy.Assets[1].PixelHash==d.Assets[1].PixelHash&&copy.Assets[1].AiHash==d.Assets[1].AiHash&&copy.Assets[1].SeamlessAxesV2==3&&copy.Assets[0].SeamlessAxesV2==null&&copy.Assets[1].LodSource=="lod"&&copy.Assets[0].Transparent&&copy.Assets[0].Width==256&&copy.Assets[0].Bytes==42,"compact index retains exact texture metadata and AI aliases");
   check(copy.TileSize==128&&copy.Folders.Single()=="root"&&copy.FavoriteTextures.Single()=="root/a.png"&&copy.Collections.Single().Name=="project"&&!copy.AIEnabled,"compact index preserves preferences and projects");
   var live=new LibraryData();live.ApplyLoaded(copy);check(object.ReferenceEquals(live.Assets,copy.Assets)&&live.Folders.SequenceEqual(copy.Folders),"apply background-loaded data to existing shared workspace state");
   File.AppendAllText(compact,"corruption");bool rejected=false;try{LibraryBinaryIndex.Read(compact,x=>System.Text.Json.JsonSerializer.Deserialize<LibraryData>(x));}catch(InvalidDataException){rejected=true;}check(rejected,"compact index rejects corrupt trailing data");
   Console.WriteLine("Synthetic compact index: 80,000 rows, write "+writeMs.ToString("0")+" ms, read "+readMs.ToString("0")+" ms (Linux, not Windows startup)");
  }finally{if(File.Exists(compact))File.Delete(compact);}
  var oldAi=new LibraryData{SearchQuality="CLIP",StrongMode=true,AdvancedModels=true,AdvancedTextures=true,AIEnabled=false,Gpu=false};oldAi.Folders.Add("assets");oldAi.FavoriteModels.Add("car.dff");oldAi.UseNormalAi();
  check(oldAi.SearchQuality=="High Quality"&&!oldAi.StrongMode&&!oldAi.AdvancedModels&&!oldAi.AdvancedTextures&&!oldAi.AIEnabled&&!oldAi.Gpu&&oldAi.Folders.Single()=="assets"&&oldAi.FavoriteModels.Single()=="car.dff","Normal-only migration preserves data, AI enable and GPU preferences");
  Asset A(string name)=>new Asset{Path=name,Format="PNG"};
  var sand=new HybridTextureSearch("sand");
  check(new[]{"des_sand01.png","sandgrass.png","des_dirt2sand.png","sandy_ground.png","beachsand.png","sandblend.png"}.All(n=>sand.Strong(A(n))),"hybrid sand retains credible direct and blend name matches");
  check(new[]{"sandwich.png","sandstone.png","sandbag.png","sandpaper.png","sandals.png","sand_wall.png","sand_logo.png","concrete.png","grass1.png"}.All(n=>!sand.Strong(A(n))),"hybrid sand rejects misleading material, object and unrelated names");
  var visual=A("unknown_ground.png");var fallback=A("des_sand01.png");var excluded=A("sandwich.png");
  var merged=sand.Merge(new[]{visual},new[]{visual,fallback,excluded},new[]{visual,fallback,excluded},CancellationToken.None);
  check(merged.SequenceEqual(new[]{visual,fallback}),"hybrid search preserves visual order, deduplicates and adds filename recall");
  check(new HybridTextureSearch("grass").Strong(A("grassdeadbrn.png"))&&new HybridTextureSearch("dirt").Strong(A("des_dirt2grass.png"))&&!new HybridTextureSearch("road").Strong(A("road.png")),"ground recall with road calibration protection");
  check(new HybridTextureSearch("road").Verified(A("road_01.png"))&&!new HybridTextureSearch("road").Verified(A("pylon.png")),"road filename recall requires verified visual evidence");
  check(!new HybridTextureSearch("white shoes").Strong(A("white shoes.png"))&&!new HybridTextureSearch("red brick").Verified(A("red_brick.png"))&&!new HybridTextureSearch("text").Strong(A("text.png")),"protected color, shoe and OCR searches do not receive filename-only rescues");
  var wall=new HybridTextureSearch("wall");
  var wallExamples=new[]{"HS2_2Wall4.png","HS2_3Wall10.png","HS2_wall5.png","HS3_wall7.png","HS4_Wall8.png","HSV_3wall5.png","HSV_wall4.png","kitchen-wall1.png","LAbluewall.png","wallpaper_03.png","walltile01.png"}.Select(A).ToArray();
  check(wallExamples.All(wall.Strong),"generic wall search rescues GTA interior wallpaper tile and concatenated wall filenames");
  check(new[]{"wallclock.png","wall_light.png","wall_sign.png","firewall.png","wallposter.png","wallace.png","swallow.png","floor_tile.png","wall_shadow.png"}.All(n=>!wall.Strong(A(n))&&!wall.Verified(A(n))),"wall filename rescue excludes lookalike names and wall-mounted objects");
  var wallpaper=new HybridTextureSearch("wallpaper");
  check(wallpaper.Strong(A("room_wallpaper01.png"))&&!wallpaper.Strong(A("HS2_wall1.png"))&&!new HybridTextureSearch("blue wall").Strong(A("blue_wall.png"))&&!new HybridTextureSearch("brick wall").Strong(A("brickwall.png")),"wallpaper filename rescue is specific; color and brick searches retain visual gates");
  var priorWall=A("visual_wall_surface.png");
  var wallMerged=wall.Merge(new[]{priorWall},new Asset[0],wallExamples.Concat(new[]{priorWall,A("wallclock.png")}),CancellationToken.None);
  check(wallMerged.Count==wallExamples.Length+1&&wallMerged[0]==priorWall&&wallExamples.All(wallMerged.Contains),"missing unindexed wall names appended without disrupting visual ranking");
  var wallPlan=SearchRanking.Plan("wall");
  check(wallPlan.Positive.Any(x=>x.Contains("wallpaper"))&&wallPlan.StrictMaterial&&wallPlan.Positive.Length==wallPlan.Weights.Length&&SearchRanking.Plan("wallpaper").StrictMaterial,"wall and wallpaper prompts distinguish decorated walls from unrelated surfaces");
  check(ResultFacets.GroundDefinitions("wall").Any(x=>x.Label=="Wallpaper")&&ResultFacets.GroundDefinitions("wall").Any(x=>x.Label=="Tiled walls"),"wall facets cover wallpaper and tiled walls");
  var wallNamed=A("HS2_2Wall4.png");var wallAlias=A("unknown.png");wallNamed.Hash=wallAlias.Hash="sharedwall";
  check(AssetSearch.Filter(new[]{wallAlias,wallNamed},"",null,new HashSet<string>(),new HashSet<string>(),0,true,hybridQuery:"wall").Single()==wallNamed,"duplicate group keeps wall-named representative");
  check(new HybridTextureSearch("wood").Verified(A("old_wood_01.png"))&&!new HybridTextureSearch("wood").Verified(A("woodpecker.png")),"general verified names use complete words");
  var alias=A(Path.Combine("textures","unknown.png"));alias.Hash="same";fallback.Hash="same";fallback.Path=Path.Combine("textures","des_sand01.png");
  var dup=AssetSearch.Filter(new[]{alias,fallback},"",null,new HashSet<string>(),new HashSet<string>(),0,true,hybridQuery:"sand");
  check(dup.Count==1&&dup[0]==fallback,"identical texture grouping prefers meaningful filename for hybrid query");
  check(AssetSearch.Filter(new[]{alias,fallback},"",null,new HashSet<string>(),new HashSet<string>{"JPG"},0,true,hybridQuery:"sand").Count==0,"filename evidence never overrides active filters");
  string recoveryDir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(recoveryDir);
  try{
   string index=Path.Combine(recoveryDir,"library.json"),temp=index+".tmp";
   string Parse(string text){if(text=="bad")throw new InvalidDataException("bad index");if(text=="future")throw new NotSupportedException("future schema");return text;}
   bool recovered;
   check(LibraryIndexRecovery.Read(index,Parse,()=>"fresh",out recovered)=="fresh"&&!recovered,"new install starts with empty index and no recovery");
   File.WriteAllText(index,"current");File.WriteAllText(index+".bak","previous");
   check(LibraryIndexRecovery.Read(index,Parse,()=>"fresh",out recovered)=="current"&&!recovered,"valid primary takes precedence over backup");
   File.WriteAllText(index,"bad");
   check(LibraryIndexRecovery.Read(index,Parse,()=>"fresh",out recovered)=="previous"&&recovered,"damaged primary restores previous valid index");
   File.WriteAllText(temp,"restored");LibraryIndexRecovery.Commit(temp,index,recovered);
   check(File.ReadAllText(index)=="restored"&&File.ReadAllText(index+".bak")=="previous"&&Directory.GetFiles(recoveryDir,"library.json.damaged-*").Select(File.ReadAllText).Single()=="bad","recovery save keeps valid backup and quarantines original bad index");
   File.WriteAllText(temp,"next");LibraryIndexRecovery.Commit(temp,index,false);
   check(File.ReadAllText(index)=="next"&&File.ReadAllText(index+".bak")=="restored","ordinary saves continue rotating backup");
   File.Delete(index);
   check(LibraryIndexRecovery.Read(index,Parse,()=>"fresh",out recovered)=="restored"&&recovered,"missing primary recovers backup instead of empty database");
   File.WriteAllText(index,"future");bool future=false;try{LibraryIndexRecovery.Read(index,Parse,()=>"fresh",out recovered);}catch(NotSupportedException){future=true;}
   check(future,"newer schema does not silently revert to an old backup");
   File.WriteAllText(index,"bad");File.WriteAllText(index+".bak","bad");bool fail=false;try{LibraryIndexRecovery.Read(index,Parse,()=>"fresh",out recovered);}catch(InvalidDataException){fail=true;}
   check(fail,"two damaged databases fail without overwriting user data");
  }finally{Directory.Delete(recoveryDir,true);}
  var cached=new ModelEntry{Path="asset.dff",SourceSize=100,SourceTicks=1000,VisualKey="verified"};
  check(LibraryIndexRecovery.ReuseModelVisual(cached,false,key=>key=="verified"),"warm model index reuses verified visual key");
  check(!LibraryIndexRecovery.ReuseModelVisual(cached,true,key=>true),"explicit Rescan always checks model dependencies");
  check(!LibraryIndexRecovery.ReuseModelVisual(cached,false,key=>false),"missing vectors still require indexing");
  cached.SourceTicks=0;check(!LibraryIndexRecovery.ReuseModelVisual(cached,false,key=>true),"legacy unstamped catalog entry is verified");
  int Grey(int x)=>unchecked((int)0xff000000)|(x<<16)|(x<<8)|x;
  check(!SeamlessRules.Eligible("root/Skins/Textures/bald.png")&&SeamlessRules.Eligible("root/World models/Textures/road.png"),"seamless excludes character atlases");
  check(SeamlessRules.Detect(64,64,(x,y)=>x==63&&y>=20&&y<28?Grey(240):Grey(100))!=3,"localized seam mismatch cannot be averaged away");
  check(SeamlessRules.Detect(16,16,(x,y)=>Grey(120))==3,"seamless both axes");
  check(SeamlessRules.Detect(16,16,(x,y)=>x==0||x==15||y==0||y==15?0:Grey(120))==0,"transparent empty cutout borders do not imply a seamless tile");
  check(SeamlessRules.Detect(16,16,(x,y)=>Grey(y*16))==1,"seamless horizontal only");
  check(SeamlessRules.Detect(16,16,(x,y)=>Grey(x*16))==2,"seamless vertical only");
  check(SeamlessRules.Detect(16,16,(x,y)=>Grey((x+y)*8))==0,"seamless neither axis");
  check(SeamlessRules.Matches(null,0)&&!SeamlessRules.Matches(null,1)&&!SeamlessRules.Matches(0,1),"seamless filter keeps unchecked assets only in all textures");
  check(new[]{1,2,3}.All(x=>SeamlessRules.Matches(x,1))&&!SeamlessRules.Matches(0,1),"any seamless direction filter");
  check(SeamlessRules.Matches(3,2)&&!SeamlessRules.Matches(1,2)&&!SeamlessRules.Matches(2,2),"both direction filter");
  check(SeamlessRules.Matches(1,3)&&!SeamlessRules.Matches(3,3)&&SeamlessRules.Matches(2,4)&&!SeamlessRules.Matches(3,4),"one-direction filters are exact");

  string cacheDir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(cacheDir);
  try{
   string img=Path.Combine(cacheDir,"test.img");File.WriteAllBytes(img,new byte[]{1,2,3});
   string parent=Path.Combine(cacheDir,"cache");Directory.CreateDirectory(parent);
   string stamp=ArchiveBrowseCache.Fingerprint(img,true,CancellationToken.None);
   string dest=ArchiveBrowseCache.NewCache(parent,img,true);Directory.CreateDirectory(dest);
   check(ArchiveBrowseCache.Find(parent,img,stamp,true)==null,"partial archive cache is not reused");
   File.WriteAllText(Path.Combine(dest,GtaPngTest.Marker),"finished");File.WriteAllText(Path.Combine(dest,"Asset associations.tsv"),"header");
   ArchiveBrowseCache.Complete(dest,img,stamp,true);
   check(ArchiveBrowseCache.Find(parent,img,stamp,true)==dest&&ArchiveBrowseCache.Source(dest)==img,"finished archive cache reuses canonical source");
   File.AppendAllText(img,"changed");string changed=ArchiveBrowseCache.Fingerprint(img,true,CancellationToken.None);
   check(stamp!=changed&&ArchiveBrowseCache.Find(parent,img,changed,true)==null,"changed archive does not reuse stale cache");
   check(ArchiveBrowseCache.NewCache(parent,img,true)!=dest,"new cache revision does not overwrite previous files");
   string directParent=Path.Combine(cacheDir,"Cache","Direct archive catalogs");
   string direct=ArchiveBrowseCache.NewCache(directParent,img,true);Directory.CreateDirectory(direct);
   new ArchiveIO.Builder(direct).Finish();ArchiveBrowseCache.Complete(direct,img,changed,true);
   File.WriteAllText(Path.Combine(direct,"Asset associations.tsv"),"header");
   File.WriteAllText(Path.Combine(direct,"test.dff"),"materialized file");
   check(ArchiveBrowseCache.Remember(cacheDir,direct),"direct archive catalog recovery metadata saved outside Cache");
   string recovery=Path.Combine(cacheDir,"Data","Archive catalog recovery",Path.GetFileName(direct));
   check(!File.Exists(Path.Combine(recovery,"test.dff"))&&!ArchiveBrowseCache.Remember(cacheDir,dest),"recovery excludes materialized game assets and non-direct folders");
   Directory.Delete(Path.Combine(cacheDir,"Cache"),true);
   check(ArchiveBrowseCache.Restore(cacheDir,direct,CancellationToken.None)&&ArchiveIO.IsCatalog(direct)&&ArchiveBrowseCache.Source(direct)==img&&File.Exists(Path.Combine(direct,"Asset associations.tsv")),"deleted cache restores catalog and associated metadata at identical virtual paths");
   Directory.Delete(Path.Combine(cacheDir,"Cache"),true);
   File.AppendAllText(img,"new source");
   check(!ArchiveBrowseCache.Restore(cacheDir,direct,CancellationToken.None)&&!Directory.Exists(direct),"changed source does not restore stale catalog");
   ArchiveBrowseCache.Forget(cacheDir,direct);
   check(!Directory.Exists(recovery)&&File.Exists(img),"forgetting recovery removes only copied metadata, preserves original");

  }finally{Directory.Delete(cacheDir,true);}
  string root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try{
   var oldRoot=Path.Combine(root,"old");var newRoot=Path.Combine(root,"new");Directory.CreateDirectory(newRoot);
   var data=new LibraryData();data.Folders.Add(oldRoot);data.ModelFolders.Add(oldRoot);data.FavoriteModels.Add(Path.Combine(oldRoot,"dff","a.dff"));data.FavoriteTextures.Add(Path.Combine(root,"older","x.png"));data.Collections.Add(new AssetCollection{Textures=new System.Collections.Generic.List<string>{Path.Combine(oldRoot,"a.png")}});data.Assets.Add(new Asset{Path=Path.Combine(oldRoot,"a.png"),Hash="abc"});
   check(LibraryRelocation.Apply(data,oldRoot,newRoot)&&data.Folders.Single()==newRoot&&data.FavoriteModels[0]==Path.Combine(newRoot,"dff","a.dff")&&data.Collections[0].Textures[0]==Path.Combine(newRoot,"a.png")&&data.Assets[0].Hash=="abc","relocation remaps model, texture, favorites and project paths");
   check(data.FavoriteTextures[0]==Path.Combine(root,"older","x.png"),"relocation respects directory boundary");
   var a=Record("building_a");var b=Record("building_b");string col=Path.Combine(root,"archive.col");File.WriteAllBytes(col,a.Concat(b).ToArray());
   using(var fs=File.OpenRead(col)){
    var rows=CollisionArchive.Read(fs,col,0,fs.Length,null,CancellationToken.None);
    check(rows.Count==2&&rows[1].Offset==a.Length,"multi-record collision archive offsets");
    string output=Path.Combine(root,"single.col");CollisionArchive.Copy(rows[1],output,CancellationToken.None);
    check(File.ReadAllBytes(output).SequenceEqual(b),"extract selected record only");
   }
   using(var bad=new MemoryStream(b.Take(b.Length-1).ToArray()))check(CollisionArchive.Read(bad,"bad",0,bad.Length,null,CancellationToken.None).Count==0,"truncated collision rejected");
   string dff=Path.Combine(root,"building_b.dff");File.WriteAllBytes(dff,Chunk(0x10,Chunk(3,Chunk(0x0253F2FA,b))));
   check(CollisionArchive.Embedded(dff,CancellationToken.None).Single().Name=="building_b","embedded RenderWare collision");
   File.WriteAllBytes(dff,Chunk(0x10,new byte[0]));
   check(CollisionArchive.Find(dff,null,new[]{root},CancellationToken.None).All(r=>r.Name=="building_b")&&CollisionArchive.Find(dff,null,new[]{root},CancellationToken.None).Count==2,"external collision exact name matches");
   var td=Path.Combine(root,"Texture dictionaries");Directory.CreateDirectory(td);
   string folderA=Path.Combine(root,"Textures","a"),folderB=Path.Combine(root,"Textures","b");Directory.CreateDirectory(folderA);Directory.CreateDirectory(folderB);
   string pa=Path.Combine(folderA,"same.png"),pb=Path.Combine(folderB,"same.png");File.WriteAllBytes(pa,new byte[]{1});File.WriteAllBytes(pb,new byte[]{2});
   var model=new ModelEntry{Path=dff,TextureDictionaries=new[]{Path.Combine(td,"a.txd"),Path.Combine(td,"b.txd")}};
   check(ModelMaterialLinks.Resolve(model,"same")==pa&&ModelMaterialLinks.Uses(model,pa,new[]{"same"})&&!ModelMaterialLinks.Uses(model,pb,new[]{"same"}),"same texture name in unrelated dictionary is not a match");
   check(ModelMaterialLinks.Resolve(model,"same",model.TextureDictionaries[1])==pb,"explicit texture variant selects its own dictionary");
  }finally{Directory.Delete(root,true);}
 }
}
