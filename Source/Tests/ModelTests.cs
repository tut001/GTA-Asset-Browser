using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using ThorAssetLibrary;
static class ModelTests {
 static byte[] Bytes(Action<BinaryWriter> write){using var stream=new MemoryStream();using(var writer=new BinaryWriter(stream,Encoding.ASCII,true))write(writer);return stream.ToArray();}
 static byte[] Chunk(uint type,params byte[][] data)=>Bytes(w=>{w.Write(type);w.Write(data.Sum(x=>x.Length));w.Write(0x1803ffffu);foreach(var d in data)w.Write(d);});
 static byte[] Struct(Action<BinaryWriter> write)=>Chunk(1,Bytes(write));
 static void Point(BinaryWriter w,float x,float y,float z){w.Write(x);w.Write(y);w.Write(z);}
 static byte[] Fixture(bool native=false,bool badIndex=false,bool normals=false,bool vlo=false,string rootName="chassis",bool skinned=false){
  var frame=Chunk(14,Struct(w=>{w.Write(2);for(int i=0;i<2;i++){Point(w,1,0,0);Point(w,0,1,0);Point(w,0,0,1);Point(w,i==0?10:2,0,0);w.Write(i-1);w.Write(0);}}),Chunk(3,Chunk(0x253f2fe,Encoding.ASCII.GetBytes(rootName+"\0"))),Chunk(3,Chunk(0x253f2fe,Encoding.ASCII.GetBytes(vlo?"chassis_vlo\0":"part\0"))));
  var material=Chunk(8,Struct(w=>{w.Write(1);w.Write(-1);}),Chunk(7,Struct(w=>{w.Write(0);w.Write(new byte[]{60,255,0,255});}),Chunk(6,Chunk(2,Encoding.ASCII.GetBytes("sample_texture\0")))));
  var geom=Chunk(15,Struct(w=>{w.Write(native?0x01000004u:0x0001000cu);w.Write(1);w.Write(3);w.Write(1);
   w.Write(new byte[12+24]);w.Write((ushort)1);w.Write((ushort)0);w.Write((ushort)0);w.Write((ushort)(badIndex?8:2));
   Point(w,0,0,0);w.Write(1f);w.Write(1);w.Write(normals?1:0);Point(w,0,0,0);Point(w,1,0,0);Point(w,0,1,0);if(normals){Point(w,0,0,1);Point(w,0,1,0);Point(w,0,0,1);}}),material,skinned?Chunk(3,Chunk(0x116,new byte[0])):Chunk(3));
  var atomic=Chunk(20,Struct(w=>{w.Write(1);w.Write(0);w.Write(4);w.Write(0);}));var header=Struct(w=>{w.Write(vlo?2:1);w.Write(0);w.Write(0);});var geoms=Chunk(26,Struct(w=>w.Write(1)),geom);return vlo?Chunk(16,header,frame,geoms,Chunk(20,Struct(w=>{w.Write(0);w.Write(0);w.Write(4);w.Write(0);})),atomic):Chunk(16,header,frame,geoms,atomic);
 }
 static byte[] ExtrasFixture(bool recognizable=false){
  string[] names={recognizable?"chassis_dummy":"chassis","door_dam","extra1","extra6","extra6_child","chassis_vlo"};
  var frameParts=new System.Collections.Generic.List<byte[]>{Struct(w=>{w.Write(names.Length);for(int i=0;i<names.Length;i++){Point(w,1,0,0);Point(w,0,1,0);Point(w,0,0,1);Point(w,i,0,0);w.Write(i==4?3:i==0?-1:0);w.Write(0);}})};
  foreach(var name in names)frameParts.Add(Chunk(3,Chunk(0x253f2fe,Encoding.ASCII.GetBytes(name+"\0"))));
  var geom=Chunk(15,Struct(w=>{w.Write(0u);w.Write(1);w.Write(3);w.Write(1);w.Write((ushort)1);w.Write((ushort)0);w.Write((ushort)0);w.Write((ushort)2);Point(w,0,0,0);w.Write(1f);w.Write(1);w.Write(0);Point(w,0,0,0);Point(w,1,0,0);Point(w,0,1,0);}));
  var parts=new System.Collections.Generic.List<byte[]>{Struct(w=>{w.Write(names.Length);w.Write(0);w.Write(0);}),Chunk(14,frameParts.ToArray()),Chunk(26,Struct(w=>w.Write(1)),geom)};
  for(int i=0;i<names.Length;i++){int frame=i;parts.Add(Chunk(20,Struct(w=>{w.Write(frame);w.Write(0);w.Write(4);w.Write(0);})));}
  return Chunk(16,parts.ToArray());
 }
 static byte[] SkinnedAxesFixture(){
  int n=48;var ids=new[]{5,43,53,22,32,1};
  var bones=Chunk(0x11e,Bytes(w=>{w.Write(256);w.Write(0);w.Write(ids.Length);w.Write(0);w.Write(36);for(int i=0;i<ids.Length;i++){w.Write(ids[i]);w.Write(i);w.Write(0);}}));
  var frame=Chunk(14,Struct(w=>{w.Write(1);Point(w,1,0,0);Point(w,0,1,0);Point(w,0,0,1);Point(w,0,0,0);w.Write(-1);w.Write(0);}),Chunk(3,bones));
  var centers=new[]{new ModelPoint(1,0,0),new ModelPoint(-1,-.25f,0),new ModelPoint(-1,.25f,0),new ModelPoint(.5f,-1.2f,0),new ModelPoint(.5f,1.2f,0),new ModelPoint(0,0,0)};
  var geom=Chunk(15,Struct(w=>{w.Write(0u);w.Write(n-2);w.Write(n);w.Write(1);for(int i=1;i<n-1;i++){w.Write((ushort)i);w.Write((ushort)0);w.Write((ushort)0);w.Write((ushort)(i+1));}Point(w,0,0,0);w.Write(2f);w.Write(1);w.Write(0);for(int i=0;i<n;i++){var c=centers[i/8];Point(w,c.X,c.Y,c.Z+(i%8)*.02f);}}),
   Chunk(3,Chunk(0x116,Bytes(w=>{w.Write((byte)6);w.Write((byte)6);w.Write((byte)1);w.Write((byte)0);for(int i=0;i<6;i++)w.Write((byte)i);for(int i=0;i<n;i++){w.Write((byte)(i/8));w.Write(new byte[3]);}for(int i=0;i<n;i++){w.Write(1f);w.Write(0f);w.Write(0f);w.Write(0f);}w.Write(new byte[6*64]);}))));
  return Chunk(16,Struct(w=>{w.Write(1);w.Write(0);w.Write(0);}),frame,Chunk(26,Struct(w=>w.Write(1)),geom),Chunk(20,Struct(w=>{w.Write(0);w.Write(0);w.Write(4);w.Write(0);})));
 }
 static ModelData Read(byte[] data,CancellationToken token=default){using var reader=new BinaryReader(new MemoryStream(data));return DffReader.Read(reader,token);}
 static bool Reject(byte[] data){try{Read(data);return false;}catch(InvalidDataException){return true;}}
 public static void Run(Action<bool,string> check){
  var nav=new ModelNavigation();
  check(ModelNavigation.DragMode(false,false)==ModelDrag.Orbit&&ModelNavigation.DragMode(true,false)==ModelDrag.Pan&&ModelNavigation.DragMode(false,true)==ModelDrag.Zoom,"Blender middle-mouse modifier mapping");
  var initialYaw=nav.Yaw;nav.Drag(ModelDrag.Orbit,20,10);check(nav.Yaw!=initialYaw&&nav.Zoom==1&&nav.PanX==0,"orbit changes orientation without pan or zoom");
  var orbitYaw=nav.Yaw;nav.Drag(ModelDrag.Pan,28,-14);check(nav.PanX==28&&nav.PanY==-14&&nav.Yaw==orbitYaw,"Shift middle-mouse pan does not alter orbit");
  nav.Drag(ModelDrag.Zoom,0,-40);check(nav.Zoom>1&&nav.Yaw==orbitYaw,"Ctrl middle-mouse zoom gesture");var beforeWheel=nav.Zoom;nav.Wheel(-120);check(nav.Zoom<beforeWheel,"scroll down zooms out");
  nav.Frame();check(nav.Zoom==1&&nav.PanX==0&&nav.PanY==0&&nav.Yaw==orbitYaw,"frame model resets offsets and zoom while preserving angle");
  ModelPoint Project(ModelPoint p)=>nav.Project(p,(float)Math.Cos(nav.Yaw),(float)Math.Sin(nav.Yaw),(float)Math.Cos(nav.Pitch),(float)Math.Sin(nav.Pitch));
  nav.Axis(ModelAxis.Front,false);var front=Project(new ModelPoint(1,-2,3));check(Math.Abs(front.X-1)<.001f&&Math.Abs(front.Y-3)<.001f&&Math.Abs(front.Z-2)<.001f,"front view is Z-up looking from negative Y");
  nav.Axis(ModelAxis.Right,false);var right=Project(new ModelPoint(2,1,3));check(Math.Abs(right.X-1)<.001f&&Math.Abs(right.Y-3)<.001f&&Math.Abs(right.Z-2)<.001f,"right view is Z-up looking from positive X");
  nav.Axis(ModelAxis.Top,false);var top=Project(new ModelPoint(1,2,3));check(Math.Abs(top.X-1)<.001f&&Math.Abs(top.Y-2)<.001f&&Math.Abs(top.Z-3)<.001f,"top view is XY plane looking down Z");
  nav.Axis(ModelAxis.Top,true);check(nav.Pitch< -1.5f,"Ctrl top view switches to bottom");nav.OrbitStep(0,-1);check(nav.Pitch>=-(float)Math.PI/2,"orbit pitch stays bounded at poles");
  nav.ZoomBy(1e50);check(nav.Zoom==20,"zoom maximum bounded");nav.ZoomBy(1e-50);check(Math.Abs(nav.Zoom-.12f)<.001f,"zoom minimum bounded");
  string catalogRoot=Path.Combine(Path.GetTempPath(),"models");var catalog=new[]{
   new ModelEntry{Path=Path.Combine(catalogRoot,"car.dff"),Category="Vehicles/Cars",Dictionary="car"},
   new ModelEntry{Path=Path.Combine(catalogRoot,"motor.dff"),Category="Vehicles/Motorcycles",Dictionary="motor"},
   new ModelEntry{Path=Path.Combine(catalogRoot,"bike.dff"),Category="Vehicles/Bikes",Dictionary="bike"},
   new ModelEntry{Path=Path.Combine(catalogRoot,"lodmotor.dff"),Category="Vehicles/Motorcycles"},
   new ModelEntry{Path=Path.Combine(catalogRoot+"-other","wall.dff"),Category="World models"}};
  bool switches=true;for(int i=0;i<100;i++){switches &= ModelCatalog.Filter(catalog,"","Vehicles/Motorcycles",null,true).Single().Name=="motor";switches &= ModelCatalog.Filter(catalog,"","Vehicles/Bikes",null,true).Single().Name=="bike";switches &= ModelCatalog.Filter(catalog,"","Vehicles/Cars",null,true).Single().Name=="car";switches &= ModelCatalog.Filter(catalog,"","Missing",null,true).Count==0;switches &= ModelCatalog.Filter(catalog,"",null,null,true).Count==4;}
  check(switches,"100 repeated motorcycle, bike, car, empty and all-category filter transitions");
  check(ModelCatalog.Filter(catalog,"motor","Vehicles/Motorcycles",catalogRoot,false).Count==2,"name/category/library filters compose with LOD toggle");
  check(ModelCatalog.Filter(catalog,"",null,catalogRoot,true).Count==3,"library filter respects directory boundary");
  var standalone=Read(ExtrasFixture(true));check(standalone.IsVehicle&&standalone.Meshes.Count==4&&ModelRenderData.Build(standalone.Variant(),"Uncategorized",6000,CancellationToken.None).Vehicle,"standalone vehicle hierarchy enables vehicle rendering and removes damage and VLO");
  string sharedRoot=Path.Combine(Path.GetTempPath(),"vehicle-catalog-"+Guid.NewGuid().ToString("N"));try{
   var game=Path.Combine(sharedRoot,"game");var models=Path.Combine(game,"models");Directory.CreateDirectory(models);Directory.CreateDirectory(Path.Combine(game,"data"));File.WriteAllBytes(Path.Combine(models,"gta3.img"),new byte[0]);
   File.WriteAllText(Path.Combine(game,"data","vehicles.ide"),"cars\n400, testcar, testcar, car, TESTCAR, TESTCAR, null, normal, 10, 0, 0, -1, 0.7, 0.7, 0\nend\n");
   File.WriteAllBytes(Path.Combine(models,"vehicles.txd"),new byte[1]);
   var assets=Path.Combine(sharedRoot,"assets");Directory.CreateDirectory(assets);File.WriteAllBytes(Path.Combine(assets,"testcar.dff"),ExtrasFixture(true));File.WriteAllBytes(Path.Combine(assets,"testcar.txd"),new byte[1]);
   var resolved=ModelCatalog.Scan(new[]{assets},CancellationToken.None,game).Single();
   check(ModelRenderData.IsVehicle(resolved.Category)&&resolved.TextureDictionaries.Select(Path.GetFileName).SequenceEqual(new[]{"testcar.txd","vehicles.txd"}),"vehicle IDE classification and shared vehicles.txd after model dictionary");
  }finally{Directory.Delete(sharedRoot,true);}
  var withNormals=Read(Fixture(normals:true));check(withNormals.Meshes[0].Normals.Length==3&&withNormals.Meshes[0].Normals[1].Y==1,"DFF stored vertex normals retained");
  check(withNormals.Meshes[0].Colors[0]==0x3cff00,"DFF stored vehicle RGB material code retained");
  using(var reader=new BinaryReader(new MemoryStream(Fixture(vlo:true)))){var noLod=DffReader.Read(reader,CancellationToken.None,true);check(noLod.Meshes.Count==1&&noLod.Meshes[0].Points[0].X==10&&Read(Fixture(vlo:true)).Meshes.Count==2,"vehicle _vlo frame geometry excluded while original normal atomic remains");}
  var car=ModelRenderData.Build(withNormals,"Vehicles/Cars",6000,CancellationToken.None);
  var skin=ModelRenderData.Build(withNormals,"Skins",6000,CancellationToken.None);
  var world=ModelRenderData.Build(withNormals,"World models",6000,CancellationToken.None);
  var weapon=ModelRenderData.Build(withNormals,"Weapons",6000,CancellationToken.None);
  check(Math.Abs(car.Angle.Yaw+Math.PI/2)<.01&&car.Angle.Pitch==0&&car.Lighting==ModelLighting.Smooth,"vehicles use side view and stored normals");
  check(skin.Angle.Yaw==0&&skin.Angle.Pitch==0&&skin.Lighting==ModelLighting.Smooth,"skins use front view with normals");
  check(weapon.Angle.Pitch==0&&world.Lighting==ModelLighting.Unlit&&world.Angle.Pitch>0,"weapons use planar view and world geometry is unlit with scored angle");
  int background=unchecked((int)0xff101010);
  var pixels=ModelRaster.Render(world,new ModelAngle(0,(float)Math.PI/2),64,64,1,0,0,background,CancellationToken.None);
  var transparent=ModelRaster.Render(world,new ModelAngle(0,(float)Math.PI/2),64,64,1,0,0,0,CancellationToken.None);check(transparent.Any(x=>x==0)&&transparent.Any(x=>(x>>24&255)==255),"transparent PNG render has zero alpha background and opaque geometry");
  check(pixels.Any(x=>x!=background)&&pixels.Where(x=>x!=background).Distinct().Count()==1,"unlit model raster is uniform without directional shading");
  var colored=ModelRaster.Render(car,new ModelAngle(0,(float)Math.PI/2),64,64,1,0,0,background,CancellationToken.None,true);
  check(colored.Any(x=>x!=background&&((x>>8)&255)>((x>>16)&255)*2),"vehicle color toggle exposes stored material RGB");
  var neutral=ModelRaster.Render(car,new ModelAngle(0,(float)Math.PI/2),64,64,1,0,0,background,CancellationToken.None,false);
  check(!neutral.Any(x=>x!=background&&((x>>8)&255)>((x>>16)&255)*2)&&neutral.Where(x=>x!=background).Distinct().Count()>2,"neutral vehicle shading interpolates stored normals instead of material codes");
  bool bar=true;foreach(int width in new[]{940,1024,1440,1920})foreach(int dpi in new[]{96,120,144,192}){var controls=ToolbarGeometry.ModelToolbar(width,dpi);bar&=controls.All(r=>r.X>=0&&r.Right<=width&&r.Y>=0&&r.Bottom<=ToolbarGeometry.ModelToolbarHeight(width,dpi));for(int i=1;i<controls.Length;i++)bar&=controls[i-1].Right<controls[i].X;}check(bar,"model toolbar bounds remain separated from content at common window sizes and DPI");
  using(var r=new BinaryReader(new MemoryStream(ExtrasFixture()))){var variants=DffReader.Read(r,CancellationToken.None,true);check(variants.Meshes.Count==4&&variants.Extras.SequenceEqual(new[]{1,6}),"vehicle parser omits _dam and _vlo but retains available extras");check(variants.Variant().Meshes.Count==2&&variants.Variant().Meshes.All(m=>m.Extra==0||m.Extra==1),"default vehicle preview shows first extra only");check(variants.Variant(6).Meshes.Count==3&&variants.Variant(6).Meshes.All(m=>m.Extra==0||m.Extra==6),"selecting extra6 includes its child geometry, not extra1");check(variants.Variant(0).Meshes.Count==1,"base vehicle option hides all extras");}
  using(var r=new BinaryReader(new MemoryStream(ExtrasFixture()))){var fast=DffReader.Read(r,CancellationToken.None,true,true,false);check(fast.Meshes.Count==2&&fast.Extras.SequenceEqual(new[]{1}),"thumbnail path skips damaged, LOD and non-selected extra geometry");}
  using(var r=new BinaryReader(new MemoryStream(Fixture(normals:true)))){var fast=DffReader.Read(r,CancellationToken.None,false,true,false);check(fast.Textures.Length==0&&fast.Meshes[0].Uvs==null&&fast.Meshes[0].Normals.Length==3,"thumbnail fast path skips texture/UV data but retains normals");}
  check(ModelRenderData.LightingFor("Interior models")==ModelLighting.Unlit&&ModelRenderData.LightingFor("Vehicles/Upgrade parts")==ModelLighting.Smooth,"interiors use unlit shading and upgrade parts use normals");
  check(ModelRaster.FixedScale(car,640,420,1)>0&&Math.Abs(ModelRaster.FixedScale(car,640,420,2)-2*ModelRaster.FixedScale(car,640,420,1))<.001,"fixed camera scale depends only on model radius, viewport, and deliberate zoom");
  var tex=new ModelTexture{Width=2,Height=1,Pixels=new[]{unchecked((int)0xffff0000),unchecked((int)0xff00ff00)}};
  check(tex.Sample(1.75f,-1)==unchecked((int)0xff00ff00)&&tex.Sample(-.75f,1)==unchecked((int)0xffff0000),"UV repeat samples source texture correctly");
  int filtered=tex.Sample(.5f,.5f,true);check(((filtered>>16)&255)==128&&((filtered>>8)&255)==128,"high quality preview bilinear texture interpolation");
  var wire=ModelRaster.Render(world,new ModelAngle(0,(float)Math.PI/2),64,64,1,0,0,background,CancellationToken.None,false,true,false,true,false,true);
  check(wire.Any(x=>x==unchecked((int)0xff74dfca))&&wire.Any(x=>x==unchecked((int)0xff29343c)),"wireframe draws visible triangle edges and interior");
  var diffuse=ModelRaster.Render(car,new ModelAngle(0,(float)Math.PI/2),64,64,1,0,0,background,CancellationToken.None,false,true,false,true,true);
  check(diffuse.Where(x=>x!=background).Distinct().Count()==1,"diffuse inspection disables normal lighting");
  check(world.TextureNames.SequenceEqual(new[]{"sample_texture"})&&world.Faces[0].Texture==0&&world.Uvs.Length==3,"material names and first UV set map to raster faces");
  world.TextureMaps=new[]{tex};var textured=ModelRaster.Render(world,new ModelAngle(0,(float)Math.PI/2),64,64,1,0,0,background,CancellationToken.None,false,true,true);
  check(textured.Any(x=>x==unchecked((int)0xffff0000))&&textured.Where(x=>x!=background).All(x=>x==unchecked((int)0xffff0000)),"unlit textured models preserve source RGB");
  tex.Pixels[0]=0;var alpha=ModelRaster.Render(world,new ModelAngle(0,(float)Math.PI/2),64,64,1,0,0,background,CancellationToken.None,false,true,true);check(alpha.All(x=>x==background),"transparent texture cutout does not write depth or color");
  var policeModels=new[]{new ModelEntry{Path="copcarla.dff",Category="Vehicles/Cars"},new ModelEntry{Path="polmav.dff",Category="Vehicles/Helicopters"},new ModelEntry{Path="copbike.dff",Category="Vehicles/Motorcycles"},new ModelEntry{Path="cop.dff",Category="Skins"},new ModelEntry{Path="sedan.dff",Category="Vehicles/Cars"}};
  check(ModelSemanticSearch.Rank(policeModels,"police").Count==4&&ModelSemanticSearch.Rank(policeModels,"police car").Single().Name=="copcarla","model concept search returns police cars, motorcycles, helicopter and skin; car phrase narrows correctly");
  check(ModelSemanticSearch.Rank(policeModels,"law enforcement").Count==4&&ModelSemanticSearch.Rank(policeModels,"patrol unit",new[]{"police"}).Count==4,"police synonym and inferred semantic label yield appropriate models");
  using(var r=new BinaryReader(new MemoryStream(Fixture(vlo:true,rootName:"fat").Concat(Fixture(rootName:"normal")).ToArray()))){var normal=DffReader.Read(r,CancellationToken.None,false,false,true,false,true);check(normal.Meshes.Count==1,"skin multiclump selects explicitly named normal rather than fat clump");}
  var yUp=new ModelData();yUp.Meshes.Add(new ModelMesh{Points=new[]{new ModelPoint(-.2f,0,0),new ModelPoint(.2f,0,0),new ModelPoint(0,2,.1f)},Faces=new[]{new ModelFace(0,1,2)},Textures=new string[0]});
  var upright=ModelRenderData.Build(yUp,"Skins",100,CancellationToken.None);check(upright.Points.Max(p=>p.Z)-upright.Points.Min(p=>p.Z)>.9f,"Y-up skin is restored to upright Z axis");
  var xUp=new ModelData{IsSkin=true};xUp.Meshes.Add(new ModelMesh{Points=new[]{new ModelPoint(0,-.1f,-.2f),new ModelPoint(0,.1f,.2f),new ModelPoint(2,.1f,0)},Normals=new[]{new ModelPoint(0,1,0),new ModelPoint(0,1,0),new ModelPoint(0,1,0)},Faces=new[]{new ModelFace(0,1,2)},Textures=new string[0]});
  var xUpright=ModelRenderData.Build(xUp,"Uncategorized",100,CancellationToken.None);check(xUpright.Points[2].Z>.45f&&xUpright.Normals[2].Y<-.9f&&xUpright.Lighting==ModelLighting.Smooth,"X-up skin turns upright, faces front and rotates normals even when uncategorized");
  var tPose=new ModelData{IsSkin=true};var body=new List<ModelPoint>();
  void Ring(float height,float width,float depth){for(int i=0;i<8;i++){float angle=i*(float)Math.PI/4;body.Add(new ModelPoint(height,(float)Math.Cos(angle)*width,(float)Math.Sin(angle)*depth));}}
  Ring(-1,.30f,.13f);Ring(-.8f,.25f,.10f);Ring(0,.27f,.10f);Ring(.5f,.27f,.12f);Ring(.82f,.12f,.10f);Ring(1,.08f,.08f);
  for(int i=0;i<8;i++){body.Add(new ModelPoint(.5f,-1.12f,.02f*i));body.Add(new ModelPoint(.5f,1.12f,.02f*i));}
  tPose.Meshes.Add(new ModelMesh{Points=body.ToArray(),Faces=Enumerable.Range(1,body.Count-2).Select(i=>new ModelFace(0,i,i+1)).ToArray(),Textures=new string[0]});
  var t=TFixture(tPose);check(t.Points[40].Z>t.Points[0].Z&&t.Points.Max(p=>p.Z)-t.Points.Min(p=>p.Z)>.8f,"skin T pose uses head-to-feet axis rather than arm span");
  ModelRenderData TFixture(ModelData x)=>ModelRenderData.Build(x,"Skins",1000,CancellationToken.None);
  var skeletal=Read(SkinnedAxesFixture());check(skeletal.Meshes[0].CharacterUp.X>.99f&&skeletal.Meshes[0].CharacterSide.Y>.99f,"skin and HAnim bone weights establish head-foot and shoulder axes");
  var oriented=ModelRenderData.Build(skeletal,"Skins",1000,CancellationToken.None);check(oriented.Points[0].Z>oriented.Points[8].Z&&oriented.Points[0].Z>.35f,"skeleton-derived up overrides misleading T-pose width");
  var rockTests=new[]{new ModelEntry{Path="gb_kitchdirt02.dff",Dictionary="gb_dirtycrock01",Category="Interior models"},new ModelEntry{Path="rocketla.dff",Category="Weapons"},new ModelEntry{Path="vrockcafe.dff",Category="World models"},new ModelEntry{Path="dyn_quarryrock02.dff",Category="World models"}};
  check(ModelSemanticSearch.Rank(rockTests,"rock").Single().Name=="dyn_quarryrock02","rock metadata excludes crockery, rockets and music-branded buildings");
  check(ModelSemanticSearch.RejectRelated(.95f,.1f,false)&&ModelSemanticSearch.RejectRelated(.72f,.1f,true)&&!ModelSemanticSearch.RejectRelated(.88f,.91f,true),"negative feedback rejects near copies and similar dictionary peers but respects positive example");
  check(ModelSemanticSearch.ChooseFacet(ModelSemanticSearch.FacetLabels("rock"),new[]{.12f,.25f,.01f})=="Rocky landmass","semantic facets distinguish rock landmass from discrete rock");
  check(ModelSemanticSearch.ChooseFacet(ModelSemanticSearch.FacetLabels("wooden fence"),new[]{.25f,.12f,.01f})=="Wooden fences","fence subtype uses material-specific visual evidence");
  check(ModelSemanticSearch.Canonical("rock")==ModelSemanticSearch.Canonical("Stone")&&ModelSemanticSearch.Canonical("boulders")==ModelSemanticSearch.Canonical("rock"),"rock and stone use identical canonical visual query");
  var model=Read(Fixture());check(model.Vertices==3&&model.Triangles==1,"DFF reader parses PC geometry, prelit colors and UV offsets");
  check(model.Meshes[0].Points[0].X==12&&model.Meshes[0].Points[1].X==13,"DFF atomic applies parent and child frame transforms");
  check(model.Meshes[0].Faces[0].A==0&&model.Meshes[0].Faces[0].B==1&&model.Meshes[0].Faces[0].C==2,"DFF triangle indices follow RenderWare order");
  check(model.Textures.SequenceEqual(new[]{"sample_texture"}),"DFF material texture names are read");
  check(Reject(Fixture(native:true))&&Reject(Fixture(badIndex:true))&&Reject(Fixture().Take(50).ToArray()),"DFF rejects native, invalid index and truncated input safely");
  using(var cancellation=new CancellationTokenSource()){cancellation.Cancel();bool cancelled=false;try{Read(Fixture(),cancellation.Token);}catch(OperationCanceledException){cancelled=true;}check(cancelled,"DFF preview supports cancellation");}
  string root=Path.Combine(Path.GetTempPath(),"thor-model-"+Guid.NewGuid().ToString("N"));
  try{
   string cat=Path.Combine(root,"World models"),models=Path.Combine(cat,"Models"),dicts=Path.Combine(cat,"Texture dictionaries"),texture=Path.Combine(cat,"Textures","building");
   Directory.CreateDirectory(models);Directory.CreateDirectory(dicts);Directory.CreateDirectory(texture);
   File.WriteAllBytes(Path.Combine(models,"house.dff"),Fixture());File.WriteAllBytes(Path.Combine(models,"smallhouse.dff"),Fixture());File.WriteAllText(Path.Combine(dicts,"building.txd"),"synthetic");
   File.WriteAllText(Path.Combine(root,"LOD models.txt"),"smallhouse\n");File.WriteAllLines(Path.Combine(root,"Asset associations.tsv"),new[]{"Type\tArchive\tAsset\tCategory\tTexture dictionary\tRelative extracted path","DFF\tgta3.img\thouse.dff\tWorld models\tbuilding\tWorld models\\Models\\house.dff","TXD\tgta3.img\tbuilding.txd\tWorld models\tbuilding\tWorld models\\Texture dictionaries\\building.txd"});
   string cutscene=Path.Combine(root,"cs_synthetic.dff");File.WriteAllBytes(cutscene,Fixture(skinned:true));
   check(DffReader.HasCharacterSkin(cutscene,CancellationToken.None)&&!DffReader.HasCharacterSkin(Path.Combine(models,"house.dff"),CancellationToken.None),"skin plugin detection distinguishes character from non-skin DFF");
   File.Delete(cutscene);
   var entries=ModelCatalog.Scan(new[]{root,models},CancellationToken.None);var house=entries.Single(x=>x.Name=="house");
   check(entries.Count==2&&house.Category=="World models","model catalog deduplicates overlapping roots and keeps manifest category");
   check(house.TxdPath==Path.Combine(dicts,"building.txd")&&house.TextureFolder==texture,"model catalog resolves generated TXD and PNG folder from manifest");
   check(entries.Single(x=>x.Name=="smallhouse").IsLod&&!house.IsLod,"model catalog respects generated LOD sidecars");
   string game=Path.Combine(root,"game"),upgrades=Path.Combine(game,"data","maps","veh_mods");Directory.CreateDirectory(upgrades);File.WriteAllLines(Path.Combine(upgrades,"veh_mods.ide"),new[]{"objs","1000, house, building, 100, 0","end"});var updated=ModelCatalog.Scan(new[]{root},CancellationToken.None,game).Single(x=>x.Name=="house");check(updated.Category=="Vehicles/Upgrade parts"&&updated.TextureFolder==texture,"existing generated library classifies upgrades using local IDE without moving files");
   var vcat=Path.Combine(root,"Vehicles","Cars");var vm=Path.Combine(vcat,"Models");var vd=Path.Combine(vcat,"Texture dictionaries");var vp=Path.Combine(vcat,"Textures","testcar");Directory.CreateDirectory(vm);Directory.CreateDirectory(vd);Directory.CreateDirectory(vp);
   string carFile=Path.Combine(vm,"testcar.dff"),own=Path.Combine(vd,"testcar.txd"),shared=Path.Combine(vd,"vehiclegeneric.txd");
   File.WriteAllBytes(carFile,Fixture());File.WriteAllText(own,"own");File.WriteAllText(shared,"shared");
   File.AppendAllLines(Path.Combine(root,"Asset associations.tsv"),new[]{"DFF\tgta3.img\ttestcar.dff\tVehicles/Cars\tvehiclegeneric\tVehicles/Cars/Models/testcar.dff","TXD\tgta3.img\ttestcar.txd\tVehicles/Cars\ttestcar\tVehicles/Cars/Texture dictionaries/testcar.txd","TXD\tgta3.img\tvehiclegeneric.txd\tVehicles/Cars\tvehiclegeneric\tVehicles/Cars/Texture dictionaries/vehiclegeneric.txd"});
   var testcar=ModelCatalog.Scan(new[]{root},CancellationToken.None).Single(x=>x.Name=="testcar");check(testcar.TxdPath==own&&testcar.TextureDictionaries.SequenceEqual(new[]{own,shared}),"same-name vehicle TXD precedes generic IDE dictionary");
   string Finger(ModelEntry e)=>ModelVisualCache.Fingerprint(e,new Dictionary<string,string>(),CancellationToken.None);
   var fp=Finger(testcar);string moved=Path.Combine(root,"moved.dff");File.Copy(carFile,moved);var movedEntry=new ModelEntry{Path=moved,Category=testcar.Category,TextureDictionaries=testcar.TextureDictionaries,TextureFolders=testcar.TextureFolders};
   check(fp==Finger(movedEntry),"model visual index fingerprint survives renaming/moving identical DFF");
   File.AppendAllText(moved,"modified");check(fp!=Finger(movedEntry),"modified DFF invalidates model visual fingerprint");
   File.WriteAllText(Path.Combine(vp,"paint.png"),"texture bytes");check(fp!=Finger(testcar),"texture changes invalidate model visual fingerprint");
   File.WriteAllText(Path.Combine(vp,"sample_texture.png"),"sample png");string packageDir=Path.Combine(root,"Export");Directory.CreateDirectory(packageDir);
   string vehicleShared=Path.Combine(vd,"vehicle.txd");File.WriteAllText(vehicleShared,"shared vehicle");testcar.TextureDictionaries=testcar.TextureDictionaries.Concat(new[]{vehicleShared}).ToArray();
   var package=ModelPackageCopy.Copy(new[]{testcar,testcar},packageDir,CancellationToken.None);
   check(!File.Exists(Path.Combine(packageDir,"testcar","vehicle.txd")),"model package skips shared vehicle.txd");
   check(package.Models==1&&package.Files>=4&&File.Exists(Path.Combine(packageDir,"testcar","testcar.dff"))&&File.Exists(Path.Combine(packageDir,"testcar","testcar.txd"))&&File.Exists(Path.Combine(packageDir,"testcar","testcar_Textures","sample_texture.png")),"model package copies selected DFF, TXDs and associated PNGs without duplicate selection");
   check(!Directory.Exists(Path.Combine(packageDir,"testcar","testcar_Textures","testcar")),"model package uses one flat model-prefixed Textures directory");
   var secondPackage=ModelPackageCopy.Copy(new[]{testcar},packageDir,CancellationToken.None);check(secondPackage.Models==1&&Directory.Exists(Path.Combine(packageDir,"testcar_2")),"model package creates a fresh destination instead of overwriting previous export");
   var group=new AssetCollection{Name="Mixed project"};AssetCollections.Add(group,true,new[]{carFile});AssetCollections.Add(group,false,new[]{Path.Combine(vp,"paint.png"),Path.Combine(vp,"sample_texture.png"),Path.Combine(vp,"missing.png")});
   var export1=ProjectPackage.Export(group.Name,AssetCollections.Members(group),new[]{testcar},packageDir,CancellationToken.None,null);
   check(export1.Models==1&&export1.Textures==2&&export1.Txds>=1&&export1.Missing>=1&&File.Exists(Path.Combine(export1.Folder,"Models","testcar","testcar.dff"))&&File.Exists(Path.Combine(export1.Folder,"Textures","paint.png")),"mixed project exports selected textures and model dependencies; reports missing sources");
   var manifest=File.ReadAllText(Path.Combine(export1.Folder,"Project assets.tsv"));check(manifest.Contains("Missing source")&&manifest.Contains("Textures/paint.png")&&!manifest.Contains(root),"project manifest contains relative destinations rather than private original paths");
   var export2=ProjectPackage.Export(group.Name,AssetCollections.Members(group),new[]{testcar},packageDir,CancellationToken.None,null);
   check(export2.Folder!=export1.Folder&&File.Exists(Path.Combine(export1.Folder,"Models","testcar","testcar.dff")),"repeated project export creates new folder without overwriting");
   testcar.TextureDictionaries=testcar.TextureDictionaries.Where(x=>x!=vehicleShared).ToArray();
   string skins=Path.Combine(root,"Skins");Directory.CreateDirectory(Path.Combine(skins,"Models"));Directory.CreateDirectory(Path.Combine(skins,"Texture dictionaries"));string playerModel=Path.Combine(skins,"Models","capback.dff");File.WriteAllBytes(playerModel,Fixture());foreach(string v in new[]{"capblack","capbackwrong","capbackother"})File.WriteAllText(Path.Combine(skins,"Texture dictionaries",v+".txd"),"txd");
   File.AppendAllLines(Path.Combine(root,"Asset associations.tsv"),new[]{"DFF\tplayer.img\tcapback.dff\tSkins\t\tSkins/Models/capback.dff","TXD\tplayer.img\tcapblack.txd\tSkins\tcapblack\tSkins/Texture dictionaries/capblack.txd","TXD\tplayer.img\tcapbackwrong.txd\tSkins\tcapbackwrong\tSkins/Texture dictionaries/capbackwrong.txd","TXD\tplayer.img\tcapbackother.txd\tSkins\tcapbackother\tSkins/Texture dictionaries/capbackother.txd"});
   File.WriteAllText(Path.Combine(game,"data","clothes.dat"),"SETC 0 0 capback capblack\n");var clothing=ModelCatalog.Scan(new[]{root},CancellationToken.None,game).Single(x=>x.Path==playerModel);check(clothing.PlayerPart&&clothing.TextureDictionaries.Select(Path.GetFileNameWithoutExtension).SequenceEqual(new[]{"capblack"}),"CJ clothing uses explicit clothes.dat mapping instead of unrelated filename prefix");
   File.WriteAllText(Path.Combine(game,"data","shopping.dat"),"capbackother LABEL capback 0 respect 0 sexy 0 15\n");var shopping=ModelCatalog.Scan(new[]{root},CancellationToken.None,game).Single(x=>x.Path==playerModel);check(shopping.TextureDictionaries.Select(Path.GetFileNameWithoutExtension).Contains("capbackother"),"local shopping.dat supplies additional verified clothing variants");
   string hashPath=Path.Combine(root,"file-hashes.bin");var initialHashes=new ModelFileHashCache(hashPath);string originalDigest=initialHashes.Hash(carFile,CancellationToken.None);initialHashes.Save();var resumedHashes=new ModelFileHashCache(hashPath);check(resumedHashes.Hash(carFile,CancellationToken.None)==originalDigest,"startup file hash cache reuses verified unchanged digest");File.AppendAllText(carFile,"replaced");check(resumedHashes.Hash(carFile,CancellationToken.None)!=originalDigest,"startup digest cache detects file replacement");
   string playerArchiveDir=Path.Combine(game,"models");Directory.CreateDirectory(playerArchiveDir);string playerArchive=Path.Combine(playerArchiveDir,"player.img");
   using(var stream=File.Create(playerArchive))using(var writer=new BinaryWriter(stream)){writer.Write(System.Text.Encoding.ASCII.GetBytes("VER2"));writer.Write(1u);writer.Write(1u);writer.Write((ushort)1);writer.Write((ushort)1);var nameBytes=new byte[24];System.Text.Encoding.ASCII.GetBytes("bandblack3.txd").CopyTo(nameBytes,0);writer.Write(nameBytes);stream.SetLength(4096);stream.Position=2048;writer.Write(0x16u);writer.Write(4u);writer.Write(0u);writer.Write(42u);}
   var rawTxds=new LocalImgTxdCatalog(game,Path.Combine(root,"resolved"),CancellationToken.None);string recoveredTxd=rawTxds.Resolve("bandblack3",true);check(recoveredTxd!=null&&File.ReadAllBytes(recoveredTxd).Length==16&&rawTxds.Resolve("bandblack",true)==null,"exact TXD extracted from local player.img, with sector padding removed");
   check(PlayerClothingCatalog.Read(game,CancellationToken.None)["baseball"].Contains("bandits"),"baseball clothing resolves named shirt texture instead of generic baseball name");
   string catCache=Path.Combine(root,"catalog.bin");testcar.VisualKey=fp;ModelStartupCache.Save(catCache,"library",new List<ModelEntry>{testcar});var recoveredCatalog=ModelStartupCache.Read(catCache,"library");check(recoveredCatalog.Count==1&&recoveredCatalog[0].Path==carFile&&recoveredCatalog[0].VisualKey==fp&&recoveredCatalog[0].TextureDictionaries.SequenceEqual(testcar.TextureDictionaries),"saved model catalog retains paths, visual key and resolved dictionary order");check(ModelStartupCache.Read(catCache,"different-library")==null,"cached catalog only used for matching library roots");check(ModelStartupCache.Read(catCache,"different-library",true).Single().VisualKey==fp,"changed source registry can recover old visual keys for stamp-checked models");
   string cache=Path.Combine(root,"embeddings","models.model-v1.bin");var visualCache=new ModelVisualCache(cache);var vec=new float[768];vec[0]=1;var vec2=new float[768];vec2[1]=1;visualCache.Put(fp,new[]{vec,vec2});
   check(new ModelVisualCache(cache).Get(fp)[1][1]==1,"visual cache persists both views across restarts");
   var shareFolder=Path.Combine(root,"shared","Shared model indexes");Directory.CreateDirectory(shareFolder);File.Copy(cache,Path.Combine(shareFolder,"pack.model-v1.bin"));check(new ModelVisualCache(Path.Combine(root,"shared","models.model-v1.bin")).Get(fp)[0][0]==1,"portable shared model pack merges by content key");
   using(var f=new FileStream(cache,FileMode.Append))f.WriteByte(0);var recovered=new ModelVisualCache(cache);check(recovered.Get(fp)!=null,"visual cache tolerates interrupted trailing record");
   check(ModelSemanticSearch.Rank(new[]{new ModelEntry{Path="lapd1.dff",Category="Skins"},new ModelEntry{Path="csher.dff",Category="Skins"}},"police").Count==2,"police aliases include patrol officers and sheriff");
   using(var r=new BinaryReader(new MemoryStream(Fixture(normals:true)))){var texThumb=DffReader.Read(r,CancellationToken.None,false,true,false,true);check(texThumb.Textures.Length==1&&texThumb.Meshes[0].Uvs!=null,"textured fast thumbnail path retains UVs and names");}
  }finally{Directory.Delete(root,true);}
 }
}
