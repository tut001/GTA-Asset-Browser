using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using ThorAssetLibrary;
static class GtaTests {
 static void WriteChunk(BinaryWriter w,uint id,byte[] payload){w.Write(id);w.Write(payload.Length);w.Write(0x1803ffffu);w.Write(payload);}
 static byte[] Chunk(uint id,byte[] data){using var m=new MemoryStream();using var w=new BinaryWriter(m);WriteChunk(w,id,data);return m.ToArray();}
 static void Entry(BinaryWriter w,string name,uint sector=1,ushort sectors=1){w.Write(sector);w.Write(sectors);w.Write((ushort)0);var n=new byte[24];Encoding.ASCII.GetBytes(name).CopyTo(n,0);w.Write(n);}
 public static void Run(Action<bool,string> check){
  // The chosen provider must preserve the exact digest across repeated hashing.
  using(var sha=AssetFingerprint.Create()){
   string expected="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
   var abc=Encoding.ASCII.GetBytes("abc");
   bool equal=true;
   for(int i=0;i<256;i++){
    sha.Initialize();equal &= BitConverter.ToString(sha.ComputeHash(abc)).Replace("-","").ToLowerInvariant()==expected;
    sha.Initialize();sha.TransformBlock(abc,0,1,abc,0);sha.TransformFinalBlock(abc,1,2);
    equal &= BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant()==expected;
   }
   check(equal,"local fingerprint provider repeated whole/streaming SHA-256 equivalence");
  }
  byte[] PsdFixture(bool rle,bool alpha){
   using var stream=new MemoryStream();using var writer=new BinaryWriter(stream);
   void B16(int n){writer.Write((byte)(n>>8));writer.Write((byte)n);}
   void B32(int n){B16(n>>16);B16(n);}
   writer.Write(Encoding.ASCII.GetBytes("8BPS"));B16(1);writer.Write(new byte[6]);B16(alpha?4:3);B32(1);B32(2);B16(8);B16(3);B32(0);B32(0);
   if(alpha){B32(6);B32(2);B16(-1);}else B32(0);
   B16(rle?1:0);var planes=new[]{new byte[]{255,0},new byte[]{0,255},new byte[]{0,0},new byte[]{128,255}};
   if(rle)for(int c=0;c<(alpha?4:3);c++)B16(3);
   for(int c=0;c<(alpha?4:3);c++){if(rle)writer.Write((byte)1);writer.Write(planes[c]);}
   return stream.ToArray();
  }
  foreach(bool rle in new[]{false,true})foreach(bool alpha in new[]{false,true}){
   var map=PsdComposite.Decode(new MemoryStream(PsdFixture(rle,alpha)),CancellationToken.None);
   check(map.Width==2&&map.Height==1&&(uint)map.Pixels[0]==(alpha?0x80ff0000u:0xffff0000u)&&(uint)map.Pixels[1]==0xff00ff00u,"PSD merged RGB pixels and transparency "+rle+"/"+alpha);
  }
  foreach(bool predicted in new[]{false,true}){
   var raw=PsdFixture(false,false);int start=raw.Length-6;raw[start-1]=(byte)(predicted?3:2);var data=raw.Skip(start).ToArray();
   if(predicted)for(int i=1;i<data.Length;i+=2)data[i]=unchecked((byte)(data[i]-data[i-1]));
   using var zipOut=new MemoryStream();zipOut.Write(raw,0,start);zipOut.WriteByte(0x78);zipOut.WriteByte(0x9c);
   using(var zip=new System.IO.Compression.DeflateStream(zipOut,System.IO.Compression.CompressionLevel.Optimal,true))zip.Write(data,0,data.Length);
   var decoded=PsdComposite.Decode(new MemoryStream(zipOut.ToArray()),CancellationToken.None);
   check((uint)decoded.Pixels[0]==0xffff0000u&&(uint)decoded.Pixels[1]==0xff00ff00u,"PSD ZIP composite "+predicted);
  }
  var raw16=PsdFixture(false,false);raw16[23]=16; // bit depth low byte
  var wide=raw16.Take(raw16.Length-6).Concat(raw16.Skip(raw16.Length-6).SelectMany(v=>new[]{v,(byte)0})).ToArray();
  var map16=PsdComposite.Decode(new MemoryStream(wide),CancellationToken.None);check((uint)map16.Pixels[0]==0xffff0000u,"PSD 16-bit composite");
  bool psdRejected=false;try{var bytes=PsdFixture(true,false);PsdComposite.Decode(new MemoryStream(bytes.Take(bytes.Length-1).ToArray()),CancellationToken.None);}catch(EndOfStreamException){psdRejected=true;}check(psdRejected,"truncated live PSD save rejected");
  var originalMap=new ModelTexture{Width=1,Height=1,Pixels=new[]{123}};
  var replacementMap=new ModelTexture{Width=1,Height=1,Pixels=new[]{456}};
  var geom=new ModelRenderData{TextureNames=new[]{"paint","glass"},TextureMaps=new[]{originalMap,originalMap}};
  var changed=geom.WithOverrides(new System.Collections.Generic.Dictionary<string,ModelTexture>(StringComparer.OrdinalIgnoreCase){{"PAINT",replacementMap}});
  check(geom.TextureMaps[0]==originalMap&&changed.TextureMaps[0]==replacementMap&&changed.TextureMaps[1]==originalMap,"shader override copies material map references and preserves original textures");
  var parallelResults=new bool[8];
  System.Threading.Tasks.Parallel.For(0,parallelResults.Length,i=>{using(var hash=AssetFingerprint.Create())parallelResults[i]=Enumerable.Range(0,200).All(_=>BitConverter.ToString(hash.ComputeHash(Encoding.ASCII.GetBytes("abc"))).Replace("-","").ToLowerInvariant()=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");});
  check(parallelResults.All(x=>x),"parallel local fingerprints each own a separate SHA-256 context");

  using var m=new MemoryStream(new byte[4096]);using var w=new BinaryWriter(m);w.Write(Encoding.ASCII.GetBytes("VER2"));w.Write(2u);Entry(w,"road.dff");Entry(w,"../bad.dff");m.Position=2048;WriteChunk(w,0x10,new byte[]{1,2,3,4});m.Position=0;
  var entries=GtaArchive.ReadDirectory(m);check(entries.Count==1&&entries[0].Offset==2048&&entries[0].Size==2048,"VER2 directory and unsafe filename rejection");
  check(GtaArchive.ReadEntry(m,entries[0],CancellationToken.None).Length==16,"remove zero sector padding from valid RW chunk");
  byte[] reused=new byte[4096];reused[3000]=99;var original=reused;int used=GtaArchive.ReadEntryInto(m,entries[0],CancellationToken.None,ref reused);
  check(used==16&&object.ReferenceEquals(reused,original)&&reused[3000]==99,"bounded buffer reused and stale bytes outside entry ignored");
  var migrated=new LibraryData{ExtractionSafetyInitialized=true,AIEnabled=false};migrated.RestoreExtractionAIPreference();check(migrated.AIEnabled,"diagnostic build AI default restored");
  migrated.AIEnabled=false;migrated.RestoreExtractionAIPreference();check(!migrated.AIEnabled,"subsequent explicit AI disable is preserved");
  var fresh=new LibraryData();fresh.RestoreExtractionAIPreference();check(fresh.AIEnabled,"new installation AI enabled by default");
  var oldDiagnostic=new LibraryData{ExtractionAIPreferenceRestored=true,AIEnabled=false};
  oldDiagnostic.RepairExtractionAIResume();check(oldDiagnostic.AIEnabled,"one-time repair of diagnostic AI preference");
  oldDiagnostic.AIEnabled=false;oldDiagnostic.RepairExtractionAIResume();check(!oldDiagnostic.AIEnabled,"repair respects later explicit AI disable");
  var enabled=new LibraryData{AIEnabled=true};bool resume=enabled.CaptureAIResume(true);enabled.AIEnabled=false;enabled.ApplyAIResume(resume);
  check(enabled.AIEnabled,"restore captured active AI after temporary pause");
  var disabled=new LibraryData{AIEnabled=false};disabled.ApplyAIResume(disabled.CaptureAIResume(false));check(!disabled.AIEnabled,"intentional disabled AI state survives extraction");
  var placement=new LibraryData();var normal=new System.Drawing.Size(1107,735);
  BrowserDefaults.RememberWindowSize(placement,normal,false);
  var min=new System.Drawing.Size(940,600);var work=new System.Drawing.Size(1920,1080);var fallback=BrowserDefaults.DefaultWindowSize;
  check(BrowserDefaults.RestoreWindowSize(placement.WindowWidth,placement.WindowHeight,min,work,fallback)==normal,"floating window size retained");
  BrowserDefaults.RememberWindowSize(placement,normal,true);check(placement.WindowMaximized&&placement.WindowWidth==1107&&placement.WindowHeight==735,"maximized state preserves restore bounds");
  BrowserDefaults.RememberWindowSize(placement,System.Drawing.Size.Empty,null);check(placement.WindowMaximized&&placement.WindowWidth==1107,"minimized state does not overwrite placement");
  check(BrowserDefaults.RestoreWindowSize(4000,3000,min,work,fallback)==work,"window clamped to available work area");
  check(BrowserDefaults.RestoreWindowSize(0,0,min,work,fallback)==fallback,"missing preference uses default size");
  bool refused=false;try{GtaArchive.ReadDirectory(new MemoryStream(new byte[10]));}catch(InvalidDataException){refused=true;}check(refused,"invalid archive rejected");
  var models=GtaArchive.ParseIde(new[]{"cars","1, car, cartex, car, a, b, c, normal","2, bike, biketex, bike","3, plane, ptex, plane","4, train, trtex, train","5, truck, tt, car, a, b, c, truck","end","peds","6, skin, skintex","end","objs","7, chair, chairs","end"},true);
  check(models.Count==7&&models[1].Category=="Vehicles/Motorcycles"&&models[2].Category=="Vehicles/Planes"&&models[3].Category=="Vehicles/Trains"&&models[4].Category=="Vehicles/Trucks"&&models[5].Category=="Skins"&&models[6].Category=="Interior models"&&models[6].Texture=="chairs","IDE association and category mapping");
  var block=new byte[]{0,248,0,0,0,0,0,0};var red=GtaTxd.DecodeBlocks(block,0,8,4,4,0x31545844);check(red.Length==64&&Enumerable.Range(0,16).All(i=>red[i*4]==0&&red[i*4+1]==0&&red[i*4+2]==255&&red[i*4+3]==255),"DXT1 red 4x4");
  var d3=Enumerable.Repeat((byte)0x88,8).Concat(block).ToArray();check(GtaTxd.DecodeBlocks(d3,0,16,3,2,0x33545844).Where((b,i)=>i%4==3).All(b=>b==136),"DXT3 partial block alpha");
  var d5=new byte[]{255,0,73,146,36,73,146,36}.Concat(block).ToArray();check(GtaTxd.DecodeBlocks(d5,0,16,4,4,0x35545844).Where((b,i)=>i%4==3).All(b=>b==0),"DXT5 alpha indices");
  using var n=new MemoryStream();using var nw=new BinaryWriter(n);nw.Write(9u);nw.Write(0u);var name=new byte[32];Encoding.ASCII.GetBytes("red").CopyTo(name,0);nw.Write(name);nw.Write(new byte[32]);nw.Write(0u);nw.Write(0x31545844u);nw.Write((ushort)4);nw.Write((ushort)4);nw.Write((byte)16);nw.Write((byte)1);nw.Write((byte)4);nw.Write((byte)8);nw.Write(8u);nw.Write(block);
  var native=Chunk(0x15,Chunk(1,n.ToArray()));var txd=Chunk(0x16,native);var textures=GtaTxd.Decode(txd,_=>{},CancellationToken.None).ToArray();
  check(textures.Length==1&&textures[0].Name=="red"&&textures[0].Width==4&&textures[0].Bgra.SequenceEqual(red),"TXD native chunk extraction");
  var inventory=GtaTxd.Inventory(Chunk(0x16,Enumerable.Range(0,128).SelectMany(_=>native).ToArray()),12+native.Length*128,CancellationToken.None);
  check(inventory.Count==128&&inventory.Select(x=>x.Hash).Distinct().Count()==1&&inventory.Select(x=>x.BaseHash).Distinct().Count()==1&&inventory.All(x=>x.BaseHash?.Length==64),"multi-texture TXD inventory keeps fingerprints independent across finalization");
  var firstNative=n.ToArray();var withMips=firstNative.Concat(new byte[]{8,0,0,0,1,2,3,4,5,6,7,8}).ToArray();withMips[85]=2;
  var changedNative=(byte[])firstNative.Clone();changedNative[92]=255;
  using(var sha=AssetFingerprint.Create()){
   var baseA=GtaTxd.BaseFingerprint(firstNative,0,firstNative.Length,sha);
   var baseB=GtaTxd.BaseFingerprint(withMips,0,withMips.Length,sha);
   var baseC=GtaTxd.BaseFingerprint(changedNative,0,changedNative.Length,sha);
   check(baseA!=null&&baseA==baseB&&baseA!=baseC,"duplicate identity ignores lower mipmaps, preserves different top-level raster");
   check(GtaTxd.PixelFingerprint(GtaTxd.DecodeNative(firstNative))==GtaTxd.PixelFingerprint(GtaTxd.DecodeNative(withMips)),"decoded pixel fingerprint ignores mipmaps");
   var a1=new Asset{Path="road1.png",Width=4,Height=4,Hash=new string('a',64),BaseHash=baseA};
   var a2=new Asset{Path="road2.png",Width=4,Height=4,Hash=new string('b',64),BaseHash=baseB};
   var a3=new Asset{Path="road3.png",Width=4,Height=4,Hash=new string('c',64),BaseHash=baseC};
   var all=new[]{a1,a2,a3};var empty=new System.Collections.Generic.HashSet<string>();
   check(AssetSearch.Filter(all,"",null,empty,empty,0,true).Count==2&&AssetSearch.Filter(all,"",null,empty,empty,0,false).Count==3,"Hide identical removes equivalent base images, not different pixels");
   AiIndexPlan.ReuseEquivalent(all,key=>key==a2.Hash);
   check(a1.SearchHash()==a2.Hash&&a3.SearchHash()==a3.Hash&&AiIndexPlan.Select(all,false,false).Count==2,"reuse existing AI vector for equivalent mip variants");
  }
  string mountedTemp=Path.Combine(Path.GetTempPath(),"direct-img-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(mountedTemp);
  try{
   string img=Path.Combine(mountedTemp,"assets.img"),catalog=Path.Combine(mountedTemp,"catalog");
   using(var stream=new FileStream(img,FileMode.CreateNew,FileAccess.Write))using(var writer=new BinaryWriter(stream)){
    stream.SetLength(6144);writer.Write(Encoding.ASCII.GetBytes("VER2"));writer.Write(2u);Entry(writer,"red.txd",1);Entry(writer,"red.dff",2);
    stream.Position=2048;writer.Write(txd);stream.Position=4096;WriteChunk(writer,0x10,new byte[]{1,2,3,4});
   }
   var originalBytes=File.ReadAllBytes(img);int progressN=0,progressTotal=0;
   var result=GtaImport.Generate(img,catalog,CancellationToken.None,(label,count,total)=>{progressN=count;progressTotal=total;},null,true,true,true);
   check(result.Models==1&&result.Dictionaries==1&&result.Textures==1&&progressN==2&&progressTotal==2,"direct IMG catalog builds real progress and assets");
   check(Directory.GetFiles(catalog,"*.dff",SearchOption.AllDirectories).Length==0&&Directory.GetFiles(catalog,"*.txd",SearchOption.AllDirectories).Length==0&&Directory.GetFiles(catalog,"*.png",SearchOption.AllDirectories).Length==0,"direct IMG browse writes no asset payloads");
   check(File.ReadAllBytes(img).SequenceEqual(originalBytes)&&ArchiveIO.Register(catalog),"direct catalog source read-only and registered");
   var a=ArchiveIO.Textures(catalog).Single();check(a.IsAnalyzed()&&a.Width==4&&a.Height==4&&a.Hash.Length==64&&!File.Exists(a.Path),"texture metadata from native header and compressed bytes");
   check(ArchiveIO.Texture(a.Path).Bgra.SequenceEqual(red),"lazy native texture decode matches original decoder");
   var store=new Store(Path.Combine(mountedTemp,"app"));var scan=store.Discover(new System.Collections.Generic.List<string>{catalog},new System.Collections.Generic.List<Asset>(),CancellationToken.None,(count,path)=>{});
   check(scan.Assets.Count==1&&scan.Assets[0].IsAnalyzed(),"mounted textures skip filesystem metadata pass");
   var model=ModelCatalog.Scan(new[]{catalog},CancellationToken.None).Single();
   check(model.Name=="red"&&model.TextureDictionaries.Length==1&&ArchiveIO.Exists(model.TxdPath),"virtual model catalog resolves same-name dictionary");
   using(var data=ArchiveIO.OpenRead(model.Path))check(data.Length==16,"lazy DFF read trims archive sector padding");
   var copied=ArchiveIO.Materialize(model.Path);check(File.Exists(copied)&&File.ReadAllBytes(copied).Length==16,"explicit file copy materializes only selected DFF");
   check(Directory.GetFiles(catalog,"*.png",SearchOption.AllDirectories).Length==0,"model copy does not extract PNGs");
   File.AppendAllText(img,"changed");bool stale=false;try{ArchiveIO.Texture(a.Path);}catch(IOException){stale=true;}check(stale,"changed archive source rejected until refresh");
  }finally{ArchiveIO.CloseReaders();Directory.Delete(mountedTemp,true);}
  byte[] Pal4(int paletteSize,bool unpacked){using var stream=new MemoryStream();using var pw=new BinaryWriter(stream);pw.Write(9u);pw.Write(0u);pw.Write(name);pw.Write(new byte[32]);pw.Write(0x4000u);pw.Write(41u);pw.Write((ushort)4);pw.Write((ushort)1);pw.Write((byte)(unpacked?8:4));pw.Write((byte)1);pw.Write((byte)4);pw.Write((byte)0);var pal=new byte[paletteSize];pal[4]=255;pal[7]=255;pal[9]=255;pal[11]=255;pw.Write(pal);var mip=unpacked?new byte[]{1,2,1,2}:new byte[]{0x21,0x21};pw.Write((uint)mip.Length);pw.Write(mip);return Chunk(0x16,Chunk(0x15,Chunk(1,stream.ToArray())));}
  foreach(var variant in new[]{Tuple.Create(128,false),Tuple.Create(64,true)}){var pal=GtaTxd.Decode(Pal4(variant.Item1,variant.Item2),_=>{},CancellationToken.None).Single();check(pal.Bgra.SequenceEqual(new byte[]{0,0,255,255,0,255,0,255,0,0,255,255,0,255,0,255}),"PAL4 native texture decodes palette and indexed pixels ("+variant.Item1+")");}
  int warnings=0;var bad=Chunk(0x15,Chunk(1,new byte[2]));var mixed=Chunk(0x16,bad.Concat(native).ToArray());
  check(GtaTxd.Decode(mixed,_=>warnings++,CancellationToken.None).Count()==1&&warnings==1,"unsupported native texture does not stop following textures");
  check(GtaArchive.SafePart("CON")=="_CON","reserved Windows filename sanitized");
  using var cancel=new CancellationTokenSource();var budget=new ExtractionBudget(cancel.Token,false);
  var clock=System.Diagnostics.Stopwatch.StartNew();
  check(budget.Reserve()&&budget.Reserve()&&budget.Count==2&&clock.ElapsedMilliseconds>=budget.IntervalMs-10,"raw write budget enforces minimum interval");
  long simulated=0;var interruptible=new ExtractionBudget(cancel.Token,false,null,()=>simulated,ms=>{if(simulated==0)simulated+=ms;else cancel.Cancel();});
  interruptible.Reserve();interruptible.Reserve();bool stopped=false;try{interruptible.Reserve();}catch(OperationCanceledException){stopped=true;}
  check(stopped&&interruptible.Count==2,"cancellation interrupts wait without reserving output");
  check(ExtractionBudget.RawIntervalMs==25&&ExtractionBudget.PngIntervalMs==8,"v0.17 speed increases but preserves nonzero pacing");
  long t=0;var rateBudget=new ExtractionBudget(CancellationToken.None,false,null,()=>t,ms=>t+=ms);
  check(rateBudget.Reserve(),"first write reservation immediate");
  t+=1000;check(rateBudget.Reserve()&&t==1000&&rateBudget.Reserve()&&t==1025,"slow operation does not allow catch-up write burst");
  t=0;var rawBudget=new ExtractionBudget(CancellationToken.None,false,null,()=>t,ms=>t+=ms);
  for(int i=0;i<ExtractionBudget.RawFiles;i++)if(!rawBudget.Reserve(1))throw new Exception("Raw slot unexpectedly rejected");
  check(!rawBudget.Reserve()&&rawBudget.Count==2000&&t==(ExtractionBudget.RawFiles-1)*ExtractionBudget.RawIntervalMs,"raw cap and pacing simulated");
  t=0;var pngBudget=new ExtractionBudget(CancellationToken.None,true,null,()=>t,ms=>t+=ms);
  for(int i=0;i<ExtractionBudget.PngFiles;i++)if(!pngBudget.Reserve(1))throw new Exception("PNG slot unexpectedly rejected");
  check(!pngBudget.Reserve()&&pngBudget.Count==4000&&t==(ExtractionBudget.PngFiles-1)*ExtractionBudget.PngIntervalMs,"PNG cap and pacing simulated");
  t=0;var byteBudget=new ExtractionBudget(CancellationToken.None,true,null,()=>t,ms=>t+=ms);
  check(!byteBudget.Reserve(ExtractionBudget.MaxEstimatedBytes+1)&&byteBudget.Reserve(ExtractionBudget.MaxEstimatedBytes)&&!byteBudget.Reserve(1),"byte budget prevents oversized batch");
  t=0;var timeout=new ExtractionBudget(CancellationToken.None,false,null,()=>t,ms=>t+=ms);t=ExtractionBudget.TrialSeconds*1000L;
  check(!timeout.Reserve()&&timeout.Count==0,"deadline prevents writes");
  check(ExtractionBudget.MaxEstimatedBytes==1024L*1024*1024&&ExtractionBudget.TrialSeconds==180,"larger trial remains bounded by cumulative bytes and wall time");
  t=0;var crossing=new ExtractionBudget(CancellationToken.None,false,null,()=>t,ms=>t+=ms);
  t=ExtractionBudget.TrialSeconds*1000L-10;check(crossing.Reserve()&&!crossing.Reserve()&&crossing.Count==1,"pacing cannot reserve another write after deadline");
  t=0;var fullRaw=new ExtractionBudget(CancellationToken.None,false,null,()=>t,ms=>t+=ms,true);
  for(int i=0;i<2001;i++)if(!fullRaw.Reserve(1024*1024))throw new Exception("Full raw budget rejected output");
  check(fullRaw.Count==2001&&fullRaw.EstimatedBytes>ExtractionBudget.MaxEstimatedBytes&&t==2000/ExtractionBudget.FullRawBatch*ExtractionBudget.FullPauseMs,"full raw permits over pilot file/byte limits with batch pauses");
  t=200000;var fullPng=new ExtractionBudget(CancellationToken.None,true,null,()=>t,ms=>t+=ms,true);t+=200000;
  for(int i=0;i<4001;i++)if(!fullPng.Reserve())throw new Exception("Full PNG budget rejected output");
  check(!fullPng.Exhausted&&fullPng.Count==4001&&t==400000+4000/ExtractionBudget.FullPngBatch*ExtractionBudget.FullPauseMs,"full PNG permits over pilot file/time limits with batch pauses");
  using(var fullCancel=new CancellationTokenSource()){t=0;var fb=new ExtractionBudget(fullCancel.Token,false,null,()=>t,ms=>fullCancel.Cancel(),true);
   for(int i=0;i<ExtractionBudget.FullRawBatch;i++)fb.Reserve();bool cancelled=false;try{fb.Reserve();}catch(OperationCanceledException){cancelled=true;}
   check(cancelled&&fb.Count==ExtractionBudget.FullRawBatch,"full extraction cancellation aborts next batch reservation");}
  var dir=Path.Combine(Path.GetTempPath(),"thor-stages-"+Guid.NewGuid().ToString("N"));
  try{
   var game=Path.Combine(dir,"game");Directory.CreateDirectory(Path.Combine(game,"models"));var img=Path.Combine(game,"models","gta3.img");
   using(var fixture=new MemoryStream(new byte[6144]))using(var fw=new BinaryWriter(fixture)){
    fw.Write(Encoding.ASCII.GetBytes("VER2"));fw.Write(2u);Entry(fw,"road.dff",1);Entry(fw,"road.txd",2);
    fixture.Position=2048;WriteChunk(fw,0x10,new byte[]{1,2,3,4});fixture.Position=4096;fw.Write(txd);File.WriteAllBytes(img,fixture.ToArray());
   }
   string externalImg=Path.Combine(dir,"custom.img");File.Copy(img,externalImg);
   string externalOutput=GtaImport.NewOutput(dir,true,externalImg);var externalRaw=GtaImport.Generate(externalImg,externalOutput,CancellationToken.None,(_,_,_)=>{},null,true,true);
   check(externalRaw.Models==1&&externalRaw.Dictionaries==1&&File.Exists(Path.Combine(externalOutput,"Uncategorized","Models","road.dff")),"external IMG extracts without a GTA installation");
   check(Path.GetFileName(externalOutput)=="custom Assets"&&GtaImport.NewOutput(dir,true,externalImg)!=externalOutput,"external IMG generates distinct named folders");
   File.WriteAllText(Path.Combine(externalOutput,GtaPngTest.Marker),"complete");
   var externalPng=GtaPngTest.Generate(externalOutput,GtaPngTest.NewOutput(externalOutput,true),CancellationToken.None,(_,_,_)=>{},(tex,path)=>File.WriteAllBytes(path,new byte[]{1}),null,true);
   check(externalPng.Textures==1&&Directory.EnumerateFiles(externalOutput,"*.png",SearchOption.AllDirectories).Count()==1,"external IMG TXD conversion into same folder");
   string invalidImg=Path.Combine(dir,"invalid.img");File.WriteAllText(invalidImg,"not an IMG");bool invalidRejected=false;try{GtaImport.Generate(invalidImg,GtaImport.NewOutput(dir,true,invalidImg),CancellationToken.None,(_,_,_)=>{},null,true,true);}catch(IOException){invalidRejected=true;}
   check(invalidRejected,"malformed external IMG rejected");
   var stoppedOut=GtaImport.NewOutput(dir);bool pressureStopped=false;
   try{GtaImport.Generate(game,stoppedOut,CancellationToken.None,(_,_,_)=>{},_=>{throw new InvalidOperationException("test pressure");});}
   catch(InvalidOperationException){pressureStopped=true;}
   check(pressureStopped&&!Directory.EnumerateFiles(stoppedOut,"*.dff",SearchOption.AllDirectories).Any()&&!Directory.EnumerateFiles(stoppedOut,"*.txd",SearchOption.AllDirectories).Any(),"raw pressure abort before writing");
   var rawOut=GtaImport.NewOutput(dir);var generated=GtaImport.Generate(game,rawOut,CancellationToken.None,(_,_,_)=>{});
   check(generated.Models==1&&generated.Dictionaries==1&&generated.Textures==0&&generated.Warnings==0&&!Directory.EnumerateFiles(rawOut,"*.png",SearchOption.AllDirectories).Any(),"stage 1 extracts raw assets only");
   check(!GtaPngTest.ValidSource(rawOut),"stage 2 requires completed stage 1 marker");
   File.WriteAllText(Path.Combine(rawOut,GtaPngTest.Marker),"test complete");
   var listed=GtaPngTest.ManifestTxdPaths(rawOut).ToArray();check(listed.Length==1&&File.ReadAllBytes(listed[0]).SequenceEqual(txd),"manifest selects correct unchanged TXD");
   File.AppendAllText(Path.Combine(rawOut,"Asset associations.tsv"),"TXD\tgame\tx.txd\tUncategorized\tx\t../outside.txd"+Environment.NewLine);
   check(GtaPngTest.ManifestTxdPaths(rawOut).Count()==1,"manifest excludes traversal");
   var stoppedPng=GtaPngTest.NewOutput(rawOut);pressureStopped=false;bool wrotePng=false;
   try{GtaPngTest.Generate(rawOut,stoppedPng,CancellationToken.None,(_,_,_)=>{},(tex,path)=>{wrotePng=true;},_=>{throw new InvalidOperationException("test pressure");});}
   catch(InvalidOperationException){pressureStopped=true;}
   check(pressureStopped&&!wrotePng,"PNG pressure abort before writing");
   var pngOut=GtaPngTest.NewOutput(rawOut);bool validPixels=false;
   var converted=GtaPngTest.Generate(rawOut,pngOut,CancellationToken.None,(_,_,_)=>{},(tex,path)=>{validPixels=tex.Bgra.SequenceEqual(red);File.WriteAllBytes(path,new byte[]{1});});
   check(converted.Textures==1&&validPixels&&Directory.EnumerateFiles(pngOut,"*.png",SearchOption.AllDirectories).Count()==1,"stage 2 decodes only listed TXD and calls PNG writer");
   check(File.ReadAllBytes(listed[0]).SequenceEqual(txd)&&File.Exists(Path.Combine(pngOut,"Import timings.txt")),"stage 2 preserves raw TXD and writes separate report");
   // Bounded synthetic fixture: real archive writes, fake PNG encoding, more than old pilot limits.
   byte[] bigTxd=Chunk(0x16,Enumerable.Range(0,4001).SelectMany(i=>{var copy=(byte[])native.Clone();Encoding.ASCII.GetBytes("tex"+i).CopyTo(copy,32);return copy;}).ToArray());
   int dffCount=2001,entryCount=dffCount+1;uint dffSector=(uint)((8+entryCount*32+2047)/2048),txdSector=dffSector+1;ushort txdSectors=(ushort)((bigTxd.Length+2047)/2048);
   using(var fixture=new MemoryStream(new byte[(txdSector+txdSectors)*2048]))using(var fw=new BinaryWriter(fixture)){
    fw.Write(Encoding.ASCII.GetBytes("VER2"));fw.Write((uint)entryCount);
    for(int i=0;i<dffCount;i++)Entry(fw,"model"+i+".dff",dffSector);
    Entry(fw,"big.txd",txdSector,txdSectors);fixture.Position=dffSector*2048;WriteChunk(fw,0x10,new byte[]{1,2,3,4});fixture.Position=txdSector*2048;fw.Write(bigTxd);File.WriteAllBytes(img,fixture.ToArray());
   }
   using(var fixture=new MemoryStream(new byte[4096]))using(var fw=new BinaryWriter(fixture)){
    fw.Write(Encoding.ASCII.GetBytes("VER2"));fw.Write(1u);Entry(fw,"inside.dff");fixture.Position=2048;WriteChunk(fw,0x10,new byte[]{1,2,3,4});File.WriteAllBytes(Path.Combine(game,"models","gta_int.img"),fixture.ToArray());
   }
   var fullOut=GtaImport.NewOutput(dir,true);var fullResult=GtaImport.Generate(game,fullOut,CancellationToken.None,(_,_,_)=>{},null,true);
   check(fullResult.Models==2002&&fullResult.Dictionaries==1&&fullResult.Warnings==0&&File.Exists(Path.Combine(fullOut,"Interior models","Models","inside.dff")),"full raw extracts over pilot cap and reaches second archive");
   File.WriteAllText(Path.Combine(fullOut,GtaPngTest.Marker),"complete");
   var fullReports=GtaPngTest.NewOutput(fullOut,true);int writes=0;bool correctPath=true;
   var fullDecoded=GtaPngTest.Generate(fullOut,fullReports,CancellationToken.None,(_,_,_)=>{},(tex,path)=>{writes++;correctPath &= path.StartsWith(Path.Combine(fullOut,"Uncategorized","Textures","big")+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&tex.Bgra.SequenceEqual(red);File.WriteAllBytes(path,new byte[]{1});},null,true);
   check(fullDecoded.Textures==4001&&writes==4001&&fullDecoded.Warnings==0&&correctPath,"full PNG extracts over pilot cap into matching asset category");
   check(File.Exists(Path.Combine(fullReports,"Import timings.txt"))&&!Directory.EnumerateFiles(fullReports,"*.png",SearchOption.AllDirectories).Any(),"full PNG reports separated from textures");

  }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
  int tooLarge=0;check(!GtaTxd.Decode(txd,_=>tooLarge++,CancellationToken.None,2).Any()&&tooLarge==1,"pilot decoder refuses textures above configured dimension");
 }
}
