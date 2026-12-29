using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ThorAssetLibrary;
static class LodTests {
 public static void Run(Action<bool,string> check){
  var token=CancellationToken.None;
  var rows=new[]{"inst","1, near, 0, 0, 0, 0, 0, 0, 0, 1, 2","malformed","2, unnamedfar, 0, 0, 0, 0, 0, 0, 0, 1, -1","3, unrelated, 0, 0, 0, 0, 0, 0, 0, 1, -1","4, badref, 0, 0, 0, 0, 0, 0, 0, 1, 400","5, streamfar, 0, 0, 0, 0, 0, 0, 0, 1, -1","end"};
  var targets=GtaLodContext.ParseTextIplTargets(rows,token);
  check(targets.SetEquals(new[]{"unnamedfar"}),"text IPL LOD reference resolves instance ordinal, not -1 or model ID");
  var temp=Path.Combine(Path.GetTempPath(),"thor_lod_"+Guid.NewGuid().ToString("N"));
  try{
   string root=Path.Combine(temp,"GTA SA Assets");Directory.CreateDirectory(root);
   string cat="World models";string models=Path.Combine(cat,"Models"),dicts=Path.Combine(cat,"Texture dictionaries");
   string D(string model,string dict)=>string.Join("\t",new[]{"DFF","gta3.img",model+".dff",cat,dict,Path.Combine(models,model+".dff")});
   string T(string dict,string actual)=>string.Join("\t",new[]{"TXD","gta3.img",dict+".txd",cat,dict,Path.Combine(dicts,actual+".txd")});
   File.WriteAllLines(Path.Combine(root,"Asset associations.tsv"),new[]{"Type\tArchive\tAsset\tCategory\tTexture dictionary\tRelative extracted path",D("lodbuilding","atlas"),D("lodroad","mix"),D("ordinary","mix"),D("unnamedfar","faratlas"),D("normal","normaldict"),D("streamfar","streamatlas"),T("streamatlas","streamatlas"),T("roadLOD","roadLOD"),T("atlas","atlas_2"),T("mix","mix"),T("faratlas","faratlas"),T("normaldict","normaldict"),T("unknown","unknown")});
   var src=Path.Combine(temp,"game");Directory.CreateDirectory(Path.Combine(src,"data"));File.WriteAllLines(Path.Combine(src,"data","foo.ipl"),rows);File.WriteAllText(Path.Combine(src,"data","gta.dat"),"IPL data/foo.ipl");
   Directory.CreateDirectory(Path.Combine(src,"models"));
   var binary=new byte[2048];
   System.Text.Encoding.ASCII.GetBytes("bnry").CopyTo(binary,0);
   BitConverter.GetBytes(3).CopyTo(binary,4);BitConverter.GetBytes(76).CopyTo(binary,28);
   BitConverter.GetBytes(5).CopyTo(binary,76+36);BitConverter.GetBytes(-1).CopyTo(binary,76+40+36);BitConverter.GetBytes(999).CopyTo(binary,76+80+36);
   using(var stream=File.Create(Path.Combine(src,"models","gta3.img")))using(var writer=new BinaryWriter(stream)){
    writer.Write(System.Text.Encoding.ASCII.GetBytes("VER2"));writer.Write(1);writer.Write(1);writer.Write((ushort)1);writer.Write((ushort)0);
    var name=new byte[24];System.Text.Encoding.ASCII.GetBytes("foo_stream0.ipl").CopyTo(name,0);writer.Write(name);
    stream.Position=2048;writer.Write(binary);
   }
   check(GtaLodContext.ReadGameIplTargets(src,token).SetEquals(new[]{"unnamedfar","streamfar"}),"binary IPL resolves target in parent text IPL, rejects invalid and -1");
   var parent=new List<Tuple<string,int>>{Tuple.Create("target",-1)};
   var broken=(byte[])binary.Clone();BitConverter.GetBytes(4000).CopyTo(broken,28);
   check(GtaLodContext.ParseBinaryIplTargets(broken,broken.Length,parent,token).Count==0,"binary IPL rejects invalid instance offset");
   string P(string dict,string tex)=>Path.Combine(root,cat,"Textures",dict,tex);
   var unlinked=new GtaLodContext(src,Path.Combine(temp,"other"));
   check(unlinked.ForPath(P("faratlas","asfnsjm99.png"))==null,"original game IPL only trusted for matching generated root");
   var context=new GtaLodContext(src,root);
   check(context.ForPath(P("roadLOD","des_dirttrack1.png"))!=null,"named LOD TXD hides unnamed texture");
   check(context.ForPath(P("atlas_2","asfnsjm95.png"))!=null,"LOD-only DFF association resolves actual renamed TXD folder");
   check(context.ForPath(P("faratlas","asfnsjm99.png"))!=null,"existing export uses original GTA text IPL evidence");
   check(context.ForPath(P("mix","asfnsjm9a.png"))==null,"mixed LOD and regular models do not hide shared dictionary");
   check(context.ForPath(P("normaldict","small32.png"))==null&&context.ForPath(P("unknown","tiny16.png"))==null,"ordinary and unknown dictionaries not guessed by resolution");
   check(context.ForPath(Path.Combine(temp,"customLOD.txd","texture.png"))!=null,"named TXD folder support outside generated library");
   check(context.ForPath(Path.Combine(temp,"Unrelated LOD folder","texture.png"))==null,"unrelated folder name alone does not hide assets");
   GtaLodContext.SaveIplModels(root,new[]{Path.Combine(src,"data","foo.ipl")},token);
   File.Delete(Path.Combine(root,"LOD streaming models.txt"));
   check(new GtaLodContext(src,root).ForPath(P("streamatlas","atlas.png"))!=null,"existing text-only sidecar does not suppress streamed IPL evidence");
   check(new GtaLodContext(src,root,scanArchives:false).ForPath(P("streamatlas","atlas.png"))!=null,"rescanned stream associations survive restart without IMG reads");
   GtaLodContext.SaveIplModels(root,new[]{Path.Combine(src,"data","foo.ipl")},token,src);
   File.Delete(Path.Combine(root,"LOD streaming models.txt"));
   var portable=new GtaLodContext();
   check(portable.ForPath(P("streamatlas","atlas.png"))!=null,"new portable sidecar retains streamed IPL LOD targets");
   check(portable.ForPath(P("faratlas","asfnsjm99.png"))!=null,"portable LOD sidecar works without original GTA installation");
   string file=P("atlas_2","asfnsjm95.png");Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllBytes(file,new byte[]{1});
   var regular=P("normaldict","small32.png");Directory.CreateDirectory(Path.GetDirectoryName(regular));File.WriteAllBytes(regular,new byte[]{2});
   var store=new Store(Path.Combine(temp,"app"));var scan=store.Discover(new List<string>{root},new List<Asset>(),token,(_,__)=>{});
   foreach(var a in scan.Assets){a.Width=a.Height=32;a.Hash=a.Path;}
   var filtered=AssetSearch.Filter(scan.Assets,"",null,new HashSet<string>{"32 × 32"},new HashSet<string>(),0,false,true,true);
   check(filtered.Count==1&&filtered[0].Path==regular,"resolution-only filtering uses inherited LOD classification");
   var reused=store.Discover(new List<string>{root},scan.Assets,token,(_,__)=>{});
   check(reused.Reused==2&&reused.Assets.Count(SearchRanking.IsLod)==1,"rescan preserves metadata and refreshes TXD context without hashing");
  }finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
 }
}
