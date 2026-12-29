using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
namespace ThorAssetLibrary {
 sealed class SmartSearch : IDisposable {
  public sealed class FileSpec {public string name{get;set;} public string url{get;set;} public string sha256{get;set;} public long size{get;set;} public string kind{get;set;}}
  public sealed class Manifest {public List<FileSpec> Runtime{get;set;} public Dictionary<string,List<FileSpec>> Models{get;set;}}
  public sealed class Reply {public string[] vectors{get;set;} public string device{get;set;} public string error{get;set;} public float[][] colors{get;set;} public string[] recognized{get;set;}public double decode_ms{get;set;}public double inference_ms{get;set;}}
  readonly string scripts,root,runtime,model,cache;
  readonly ModelVisualCache modelCache;readonly Manifest manifest;readonly RankingCalibration calibration;readonly ReferenceMaterialBank materialReferences,materialRankingReferences;readonly string quality;readonly bool gpu;
  public bool DevelopmentFeedback {get;set;}
  readonly object io=new object(), textIO=new object(), textCacheLock=new object(), vectorsLock=new object(),featureLoadLock=new object();
  readonly ConcurrentDictionary<string,float[]> pixelColors=new ConcurrentDictionary<string,float[]>(StringComparer.OrdinalIgnoreCase);
  readonly ConcurrentDictionary<string,string> recognized=new ConcurrentDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  bool colorsLoaded,ocrLoaded;
  public sealed class FeatureRecord {public string hash{get;set;} public float[] colors{get;set;} public string text{get;set;}}
  readonly ConcurrentDictionary<string,float[]> textVectors=new ConcurrentDictionary<string,float[]>(StringComparer.OrdinalIgnoreCase);
  string textDevice="";
  readonly Dictionary<string,float[]> vectors=new Dictionary<string,float[]>(StringComparer.OrdinalIgnoreCase);
  sealed class Channel{public Process Process;public StreamWriter Input;}
  readonly Channel indexChannel=new Channel(),queryChannel=new Channel();
  bool loaded,textCacheLoaded,textWarmed;volatile bool disposed;
  public sealed class TextRecord{public string prompt{get;set;}public string vector{get;set;}}
  const int Dimension=768;
  static JavaScriptSerializer Json()=>new JavaScriptSerializer{MaxJsonLength=int.MaxValue};
  public SmartSearch(string app,string quality,bool gpu){
   this.quality=quality;this.gpu=gpu;scripts=Path.Combine(app,"SmartSearch");root=Path.Combine(app,"Data","SmartSearch");runtime=Path.Combine(root,"Runtime-v1");model=Path.Combine(root,quality=="Low Quality"?"SigLIP-v1":quality=="CLIP"?"CLIP-v1":quality=="SigLIP2 INT8"?"SigLIP2-INT8-v1":"SigLIP2-v1");
   cache=Path.Combine(model,"vectors-v1.bin");modelCache=new ModelVisualCache(Path.Combine(model,"models.model-v1.bin"));manifest=Json().Deserialize<Manifest>(File.ReadAllText(Path.Combine(scripts,"downloads.json")));
   var rankingPath=Path.Combine(scripts,"ranking-v1.json");if(File.Exists(rankingPath))try{var models=Json().Deserialize<Dictionary<string,RankingCalibration>>(File.ReadAllText(rankingPath));models.TryGetValue(quality,out calibration);}catch(ArgumentException){}catch(InvalidOperationException){}
   if(quality=="High Quality"){materialReferences=ReferenceMaterialBank.Read(Path.Combine(scripts,"material-references-v1.bin"),Dimension);materialRankingReferences=ReferenceMaterialBank.Read(Path.Combine(scripts,"material-ranking-v2.bin"),Dimension)??materialReferences;}
  }
  public bool Installed=>File.Exists(Path.Combine(runtime,"ready"))&&File.Exists(Path.Combine(model,"ready"));
  public long FullDownloadSize=>manifest.Runtime.Sum(x=>x.size)+manifest.Models[quality].Sum(x=>x.size);
  public long DownloadSize=> (File.Exists(Path.Combine(runtime,"ready"))?0:manifest.Runtime.Sum(x=>x.size))+manifest.Models[quality].Where(x=>!File.Exists(Path.Combine(model,x.name))).Sum(x=>x.size);
  public int Count {get{lock(vectorsLock)return vectors.Count;}}
  public bool Has(string hash){lock(vectorsLock)return !string.IsNullOrEmpty(hash)&&vectors.ContainsKey(hash);}
  static string Hash(string path){using(var s=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
  static void Download(FileSpec x,string path,CancellationToken token,Action<string> progress){
   if(File.Exists(path)&&new FileInfo(path).Length==x.size&&Hash(path)==x.sha256)return;
   Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+".part";
   ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
   var request=(HttpWebRequest)WebRequest.Create(x.url);request.UserAgent="ThorAssetLibrary/0.11";request.Timeout=30000;request.ReadWriteTimeout=30000;
   using(token.Register(()=>request.Abort()))try{
    using(var response=request.GetResponse())using(var input=response.GetResponseStream())using(var dst=File.Create(temp)){
     var buf=new byte[128*1024];long n=0;var timer=Stopwatch.StartNew();int got;
     while((got=input.Read(buf,0,buf.Length))>0){token.ThrowIfCancellationRequested();n+=got;if(n>x.size)throw new IOException("Download exceeds expected size");dst.Write(buf,0,got);if(timer.ElapsedMilliseconds>350){progress(x.name+" · "+(n/1000000.0).ToString("0.0")+" / "+(x.size/1000000.0).ToString("0.0")+" MB");timer.Restart();}}
    }
    token.ThrowIfCancellationRequested();progress("Verifying "+x.name+"…");
    if(new FileInfo(temp).Length!=x.size||Hash(temp)!=x.sha256)throw new IOException("Download verification failed: "+x.name);
    if(File.Exists(path))File.Delete(path);File.Move(temp,path);
   }catch{if(File.Exists(temp))File.Delete(temp);token.ThrowIfCancellationRequested();throw;}
  }
  static void Extract(string archive,string dir,CancellationToken token){
   Directory.CreateDirectory(dir);string prefix=Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
   using(var stream=File.OpenRead(archive))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))foreach(var e in zip.Entries){
    token.ThrowIfCancellationRequested();string path=Path.GetFullPath(Path.Combine(dir,e.FullName));
    if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException("Invalid archive path");
    if(string.IsNullOrEmpty(e.Name)){Directory.CreateDirectory(path);continue;}
    Directory.CreateDirectory(Path.GetDirectoryName(path));using(var input=e.Open())using(var output=File.Create(path))input.CopyTo(output);
   }
  }
  public void Install(CancellationToken token,Action<string> progress){
   Directory.CreateDirectory(root);
   if(!File.Exists(Path.Combine(runtime,"ready"))){
    string downloads=Path.Combine(root,"Downloads");Directory.CreateDirectory(downloads);Directory.CreateDirectory(runtime);
    foreach(var x in manifest.Runtime){token.ThrowIfCancellationRequested();string p=Path.Combine(downloads,x.name);Download(x,p,token,progress);progress("Preparing "+x.name+"…");Extract(p,x.kind=="python"?runtime:Path.Combine(runtime,"Lib","site-packages"),token);}
    File.WriteAllText(Path.Combine(runtime,"python311._pth"),"python311.zip\n.\nLib\\site-packages\n",Encoding.ASCII);
    File.WriteAllText(Path.Combine(runtime,"ready"),"v1");try{Directory.Delete(downloads,true);}catch{}
   }
   Directory.CreateDirectory(model);
   foreach(var x in manifest.Models[quality]){token.ThrowIfCancellationRequested();Download(x,Path.Combine(model,x.name),token,progress);}
   File.WriteAllText(Path.Combine(model,"ready"),"v1");
  }
  void Start(Channel channel){
   if(disposed)throw new ObjectDisposedException("SmartSearch");
   if(channel.Process!=null&&!channel.Process.HasExited)return;
   if(channel.Process!=null)channel.Process.Dispose();
   var psi=new ProcessStartInfo(Path.Combine(runtime,"python.exe"),"-X utf8 -u \""+Path.Combine(scripts,"worker.py")+"\" \""+model+"\" "+(gpu?"1":"0")){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=runtime};
   psi.EnvironmentVariables["PYTHONUTF8"]="1";psi.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";
   channel.Process=Process.Start(psi);if(ReferenceEquals(channel,indexChannel))try{channel.Process.PriorityClass=ProcessPriorityClass.BelowNormal;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}if(disposed){try{channel.Process.Kill();}catch{}throw new ObjectDisposedException("SmartSearch");}channel.Input=new StreamWriter(channel.Process.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true};
   channel.Process.ErrorDataReceived+=(sender,e)=>{if(!string.IsNullOrEmpty(e.Data))try{File.AppendAllText(Path.Combine(root,"worker.log"),e.Data+Environment.NewLine);}catch{}};channel.Process.BeginErrorReadLine();
  }
  Reply Request(object request,bool query=false){
   lock(query?textIO:io){var channel=query?queryChannel:indexChannel;Start(channel);channel.Input.WriteLine(Json().Serialize(request));channel.Input.Flush();string line=channel.Process.StandardOutput.ReadLine();if(line==null)throw new IOException("Smart Search engine stopped. See Data/SmartSearch/worker.log.");var r=Json().Deserialize<Reply>(line);if(!string.IsNullOrEmpty(r.error))throw new IOException(r.error);return r;}
  }
  static float[] Decode(string s){if(s==null)return null;var b=Convert.FromBase64String(s);if(b.Length!=Dimension*4)throw new IOException("Invalid vector");var f=new float[Dimension];Buffer.BlockCopy(b,0,f,0,b.Length);if(f.Any(x=>float.IsNaN(x)||float.IsInfinity(x)))throw new IOException("Invalid vector");return f;}
  public void Load(){lock(vectorsLock){if(loaded)return;Directory.CreateDirectory(model);if(File.Exists(cache)){using(var f=new FileStream(cache,FileMode.Open,FileAccess.ReadWrite,FileShare.Read))using(var reader=new BinaryReader(f)){long valid=0;while(f.Length-f.Position>=64+Dimension*4){string key=Encoding.ASCII.GetString(reader.ReadBytes(64));var b=reader.ReadBytes(Dimension*4);var v=new float[Dimension];Buffer.BlockCopy(b,0,v,0,b.Length);vectors[key]=v;valid=f.Position;}if(valid!=f.Length)f.SetLength(valid);}}loaded=true;}}
  public int Index(List<Asset> batch,out string device,out double preparationMs,out double inferenceMs){
   Load();LoadFeatures(false);var todo=batch.Where(a=>a.IsAnalyzed()&&!Has(a.SearchHash())&&ArchiveIO.Exists(a.Path)).GroupBy(a=>a.SearchHash()).Select(g=>g.First()).ToList();
   device="";preparationMs=inferenceMs=0;if(todo.Count==0)return 0;
   var r=Request(new{op="images",paths=todo.Select(a=>ArchiveIO.WorkerImage(a.Path)).ToArray(),want_colors=todo.Select(a=>!pixelColors.ContainsKey(a.SearchHash())).ToArray()});device=r.device;preparationMs=r.decode_ms;inferenceMs=r.inference_ms;
   if(r.vectors==null||r.vectors.Length!=todo.Count||r.colors==null||r.colors.Length!=todo.Count)throw new IOException("Invalid image result");
   int count=0;var colorLines=new List<string>();
   lock(vectorsLock){using(var file=new FileStream(cache,FileMode.Append,FileAccess.Write,FileShare.Read))for(int i=0;i<todo.Count;i++){
    var a=todo[i];var encoded=r.vectors[i];
    if(a.SearchHash().Length!=64)continue;
    if(!ArchiveIO.Matches(a))continue;
    if(r.colors[i]!=null&&r.colors[i].Length==12&&!pixelColors.ContainsKey(a.SearchHash())){
     pixelColors[a.SearchHash()]=r.colors[i];colorLines.Add(Json().Serialize(new FeatureRecord{hash=a.SearchHash(),colors=r.colors[i]}));
    }
    if(encoded==null||vectors.ContainsKey(a.SearchHash()))continue;
    var vector=Decode(encoded);var bytes=new byte[Dimension*4];Buffer.BlockCopy(vector,0,bytes,0,bytes.Length);
    var key=Encoding.ASCII.GetBytes(a.SearchHash());file.Write(key,0,key.Length);file.Write(bytes,0,bytes.Length);vectors[a.SearchHash()]=vector;count++;
   }}
   if(colorLines.Count>0)File.AppendAllLines(Path.Combine(root,"colors-v1.jsonl"),colorLines,Encoding.UTF8);
   return count;
  }
  internal void SaveIndexTiming(int count,int skipped,double elapsedMs,double preparationMs,double inferenceMs,string device){
   try{File.WriteAllLines(Path.Combine(root,"index-timing.txt"),new[]{
    "Model: "+quality,"Device: "+device,"New visual vectors: "+count,"Skipped: "+skipped,
    "Elapsed seconds: "+(elapsedMs/1000).ToString("F2"),"Images/second: "+(count*1000/Math.Max(1,elapsedMs)).ToString("F2"),
    "Image preparation wait seconds: "+(preparationMs/1000).ToString("F2"),
    "Model inference seconds (includes initialization): "+(inferenceMs/1000).ToString("F2"),
    "Remaining time includes IPC, vector cache and file validation. Preparation overlaps inference."
   });}catch(IOException){}catch(UnauthorizedAccessException){}
  }
  string TextCachePath=>Path.Combine(model,"query-v1.jsonl");
  void LoadTextCache(){lock(textCacheLock){
   if(textCacheLoaded)return;
   if(File.Exists(TextCachePath))foreach(var line in File.ReadLines(TextCachePath))try{var r=Json().Deserialize<TextRecord>(line);if(r!=null&&!string.IsNullOrEmpty(r.prompt)&&!string.IsNullOrEmpty(r.vector))textVectors[r.prompt]=Decode(r.vector);}catch(ArgumentException){}catch(InvalidOperationException){}catch(IOException){}catch(FormatException){}
   textCacheLoaded=true;
  }}
  public void WarmText(CancellationToken token){
   LoadTextCache();lock(textIO){token.ThrowIfCancellationRequested();if(textWarmed)return;
    var r=Request(new{op="texts",texts=new[]{"a game texture"}},true);textDevice=r.device;textWarmed=true;
   }
  }
  float[][] TextEmbeddings(string[] prompts,CancellationToken token,out string device){
   token.ThrowIfCancellationRequested();LoadTextCache();var cached=new float[prompts.Length][];bool hit=true;
   for(int i=0;i<prompts.Length;i++)if(!textVectors.TryGetValue(prompts[i],out cached[i])){hit=false;break;}
   if(hit){device=textDevice;return cached;}
   lock(textIO){
    token.ThrowIfCancellationRequested();LoadTextCache();
    var missing=prompts.Distinct(StringComparer.OrdinalIgnoreCase).Where(p=>!textVectors.ContainsKey(p)).ToArray();
    if(missing.Length>0){
     var r=Request(new{op="texts",texts=missing},true);textDevice=r.device;textWarmed=true;
     if(r.vectors==null||r.vectors.Length!=missing.Length)throw new IOException("Invalid text result");
     var lines=new List<string>();
     for(int i=0;i<missing.Length;i++){textVectors[missing[i]]=Decode(r.vectors[i]);lines.Add(Json().Serialize(new TextRecord{prompt=missing[i],vector=r.vectors[i]}));}
     try{if(textVectors.Count>2048){var keep=prompts.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(p=>p,p=>textVectors[p],StringComparer.OrdinalIgnoreCase);textVectors.Clear();foreach(var pair in keep)textVectors[pair.Key]=pair.Value;File.WriteAllLines(TextCachePath,keep.Select(x=>{var b=new byte[Dimension*4];Buffer.BlockCopy(x.Value,0,b,0,b.Length);return Json().Serialize(new TextRecord{prompt=x.Key,vector=Convert.ToBase64String(b)});}),Encoding.UTF8);}else File.AppendAllLines(TextCachePath,lines,Encoding.UTF8);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    device=textDevice;return prompts.Select(p=>textVectors[p]).ToArray();
   }
  }
  // Render the actual mesh with its material maps, then embed two viewpoints.
  // Keep the visual index isolated from the existing texture ranking/index.
  internal void IndexModels(List<ModelEntry> entries,CancellationToken token,Action<string,int,int,int> progress,bool forceCheck=false,Action waitForQuiet=null,Action fingerprintsReady=null){
   ModelFileHashCache fileHashes=null;
   var memo=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);var todo=new List<ModelEntry>();int done=0,failed=0;
   float[][] angleText=null;
   bool fixedView(ModelEntry entry)=>ModelRenderData.IsVehicle(entry.Category)||entry.Category=="Skins"||entry.Category=="Weapons";
   void ChooseAngle(ModelEntry entry,float[][] vectors){if(fixedView(entry)||angleText==null)return;float Quality(float[] v)=>Dot(v,angleText[0])-Dot(v,angleText[1]);entry.PreferredView=Quality(vectors[1])>Quality(vectors[0])+.055f?1:0;}
   try{foreach(var entry in entries){token.ThrowIfCancellationRequested();try{if(LibraryIndexRecovery.ReuseModelVisual(entry,forceCheck,key=>modelCache.Get(key)!=null)){done++;continue;}waitForQuiet?.Invoke();if(fileHashes==null)fileHashes=new ModelFileHashCache(Path.Combine(root,"model-file-hashes-v1.bin"),forceCheck);entry.VisualKey=ModelVisualCache.Fingerprint(entry,memo,token,fileHashes);var existing=modelCache.Get(entry.VisualKey);if(existing!=null){done++;}else todo.Add(entry);}catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException){failed++;}}}finally{fileHashes?.Save();}
   token.ThrowIfCancellationRequested();if(todo.Count>0)fingerprintsReady?.Invoke();if(todo.Count==0)return;
   progress("Indexing models",done,entries.Count,failed);
   if(todo.Any(entry=>!fixedView(entry)))angleText=TextEmbeddings(new[]{"a clear recognizable three dimensional object in a useful three quarter product view","an awkward cropped or edge-on view of an unrecognizable object"},token,out _);
   var jobs=new List<Tuple<ModelEntry,int>>();var views=new List<string>();var scheduled=new HashSet<string>();System.Threading.Tasks.Task<Reply> inference=null;List<Tuple<ModelEntry,int>> pending=null;
   void Finish(){
    if(inference==null)return;var task=inference;var current=pending;inference=null;pending=null;var r=task.GetAwaiter().GetResult();
    if(r.vectors==null||r.vectors.Length!=current.Sum(x=>x.Item2))throw new IOException("Invalid model view response");
    var batch=new List<KeyValuePair<string,float[][]>>();int at=0;foreach(var job in current){var a=Decode(r.vectors[at++]);var b=job.Item2==2?Decode(r.vectors[at++]):a;if(a==null||b==null){failed++;continue;}var pair=new[]{a,b};batch.Add(new KeyValuePair<string,float[][]>(job.Item1.VisualKey,pair));ChooseAngle(job.Item1,pair);done++;}modelCache.PutBatch(batch);
    progress("Indexing models",done,entries.Count,failed);
   }
   void Flush(){if(jobs.Count==0)return;Finish();token.ThrowIfCancellationRequested();waitForQuiet?.Invoke();var rgb=views.ToArray();pending=jobs.ToList();inference=System.Threading.Tasks.Task.Run(()=>Request(new{op="model_views",rgb=rgb}));jobs.Clear();views.Clear();}
   var duplicates=new List<ModelEntry>();
   try{foreach(var entry in todo){token.ThrowIfCancellationRequested();var existing=modelCache.Get(entry.VisualKey);if(existing!=null){ChooseAngle(entry,existing);done++;continue;}if(!scheduled.Add(entry.VisualKey)){duplicates.Add(entry);continue;}
    waitForQuiet?.Invoke();int count=fixedView(entry)?1:2;if(views.Count+count>16)Flush();
    try{
     var mesh=DffReader.Read(entry.Path,token,ModelRenderData.IsVehicle(entry.Category),true,false,true,entry.Category=="Skins");
     var data=ModelRenderData.Build(mesh.Variant(),entry.Category,10000,token,entry.PlayerPart,entry.Name);ModelTextureLoader.Load(data,entry,token,224);
     string View(ModelAngle angle){const int n=224;var pixels=ModelRaster.Render(data,angle,n,n,1,0,0,unchecked((int)0xff8d9398),token,false,false,true);var rgb=new byte[n*n*3];for(int i=0;i<pixels.Length;i++){rgb[i*3]=(byte)(pixels[i]>>16);rgb[i*3+1]=(byte)(pixels[i]>>8);rgb[i*3+2]=(byte)pixels[i];}return Convert.ToBase64String(rgb);}
     var first=View(data.Angle);string second=count==2?View(ModelAngleSelector.IndexedView(data,1)):null;jobs.Add(Tuple.Create(entry,count));views.Add(first);if(second!=null)views.Add(second);
    }catch(Exception ex) when(ex is IOException||ex is InvalidDataException||ex is ArgumentException||ex is OverflowException||ex is UnauthorizedAccessException){failed++;}
    if(views.Count>=16)Flush();
   }Flush();}finally{Finish();}
   foreach(var duplicate in duplicates){var v=modelCache.Get(duplicate.VisualKey);if(v!=null){ChooseAngle(duplicate,v);done++;}else failed++;}
   progress("Indexing models",done,entries.Count,failed);
  }
  readonly object feedbackLock=new object();
  string FeedbackFile=>Path.Combine(model,"model-feedback-v1.tsv");
  static string FeedbackQuery(string query)=>Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join(" ",query.ToLowerInvariant().Split(new[]{' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries))));
  internal bool TeachModel(ModelEntry entry,string query,bool relevant){
   if(!DevelopmentFeedback||entry==null||string.IsNullOrWhiteSpace(query)||modelCache.Get(entry.VisualKey)==null)return false;
   lock(feedbackLock){Directory.CreateDirectory(model);File.AppendAllText(FeedbackFile,FeedbackQuery(query)+"\t"+entry.VisualKey+"\t"+(relevant?"1":"-1")+Environment.NewLine,Encoding.UTF8);}return true;
  }
  Dictionary<string,int> Feedback(string query){
   var result=new Dictionary<string,int>(StringComparer.Ordinal);if(!DevelopmentFeedback)return result;string key=FeedbackQuery(query);var aliases=new HashSet<string>{key};if(ModelSemanticSearch.IsRockSynonym(query))foreach(var alias in new[]{"rock","rocks","stone","stones","boulder","boulders"})aliases.Add(FeedbackQuery(alias));
   lock(feedbackLock){if(File.Exists(FeedbackFile))foreach(var line in File.ReadLines(FeedbackFile)){var parts=line.TrimStart('\uFEFF').Split('\t');if(parts.Length==3&&aliases.Contains(parts[0])&&int.TryParse(parts[2],out int vote))result[parts[1]]=vote;}}
   return result;
  }
  // Semantic inspection uses the selected encoder and already saved image
  // vectors. It is not a permanent exclusion rule or an editable vote.
  static readonly string[] tagLabels={"rock","boulder","moss","grass","sand","soil","asphalt","paving","brick","concrete","plaster","wood","metal","glass","fabric","leather","water","leaves","tree","fence","wall","floor","roof","building","bridge","chair","table","cabinet","door","window","sign","decal","car","truck","motorcycle","person","clothing","shoes","hair","weapon","food","dishes","interior","outdoor"};
  internal string[] InspectTags(Asset asset,ModelEntry modelEntry,CancellationToken token){
   float[][] views;
   if(modelEntry!=null)views=modelCache.Get(modelEntry.VisualKey);else{Load();lock(vectorsLock){views=asset!=null&&asset.SearchHash()!=null&&vectors.TryGetValue(asset.SearchHash(),out var v)?new[]{v}:null;}}
   if(views==null)return null;
   var prompts=tagLabels.Select(x=>modelEntry!=null?"a 3D game asset showing "+x:"a game texture depicting "+x).Concat(new[]{"an unrelated generic game asset"}).ToArray();
   var encoded=TextEmbeddings(prompts,token,out _);
   var ranks=tagLabels.Select((label,i)=>Tuple.Create(label,views.Max(v=>Dot(v,encoded[i])-Dot(v,encoded[encoded.Length-1])))).OrderByDescending(x=>x.Item2).ToArray();
   float cutoff=Math.Max(.004f,ranks[0].Item2-.055f);return ranks.Where(x=>x.Item2>=cutoff).Take(8).Select(x=>x.Item1).ToArray();
  }
  string referencePath,referenceStamp;float[] referenceVector;readonly object referenceLock=new object();
  float[] ReferenceEmbedding(string path,CancellationToken token){
   token.ThrowIfCancellationRequested();var f=new FileInfo(path);if(!f.Exists)throw new IOException("Reference image no longer exists.");string stamp=f.Length+"|"+f.LastWriteTimeUtc.Ticks;
   lock(referenceLock){if(referencePath==path&&referenceStamp==stamp&&referenceVector!=null)return referenceVector;var reply=Request(new{op="images",paths=new[]{path}},true);token.ThrowIfCancellationRequested();var vector=reply.vectors?.FirstOrDefault();if(vector==null)throw new IOException("Could not read the reference image.");referenceVector=Decode(vector);referencePath=path;referenceStamp=stamp;return referenceVector;}
  }
  internal List<Asset> ReferenceTextures(List<Asset> candidates,string path,CancellationToken token,bool broad){
   Load();var needle=ReferenceEmbedding(path,token);lock(vectorsLock){
    var scored=candidates.Where(x=>x.SearchHash()!=null&&vectors.ContainsKey(x.SearchHash())).Select(x=>{token.ThrowIfCancellationRequested();return Tuple.Create(x,Dot(needle,vectors[x.SearchHash()]));}).OrderByDescending(x=>x.Item2).ToList();
    if(scored.Count==0)return new List<Asset>();return scored.Where(x=>x.Item2>=Math.Max(.35f,scored[0].Item2-(broad?.25f:.16f))).Take(500).Select(x=>x.Item1).ToList();
   }
  }
  internal List<ModelEntry> ReferenceModels(List<ModelEntry> candidates,string path,CancellationToken token){
   var needle=ReferenceEmbedding(path,token);var scores=new List<Tuple<ModelEntry,float>>();foreach(var m in candidates){token.ThrowIfCancellationRequested();var vectors=modelCache.Get(m.VisualKey);if(vectors!=null)scores.Add(Tuple.Create(m,vectors.Max(v=>Dot(v,needle))));}
   if(scores.Count==0)return new List<ModelEntry>();float cutoff=Math.Max(.30f,scores.Max(x=>x.Item2)-.16f);return scores.Where(x=>x.Item2>=cutoff).OrderByDescending(x=>x.Item2).Take(350).Select(x=>x.Item1).ToList();
  }
  internal List<ModelEntry> SimilarModels(List<ModelEntry> candidates,ModelEntry seed,CancellationToken token){
   var reference=modelCache.Get(seed.VisualKey);if(reference==null)return null;
   var scores=new List<Tuple<ModelEntry,float>>();foreach(var m in candidates){token.ThrowIfCancellationRequested();if(string.Equals(m.Path,seed.Path,StringComparison.OrdinalIgnoreCase))continue;var vectors=modelCache.Get(m.VisualKey);if(vectors==null)continue;float score=vectors.Max(v=>reference.Max(r=>Dot(v,r)));scores.Add(Tuple.Create(m,score));}
   if(scores.Count==0)return new List<ModelEntry>();float cutoff=Math.Max(.65f,scores.Max(x=>x.Item2)-.14f);
   return scores.Where(x=>x.Item2>=cutoff).OrderByDescending(x=>x.Item2).Take(200).Select(x=>x.Item1).ToList();
  }
  internal List<ModelEntry> RankModels(List<ModelEntry> candidates,string query,CancellationToken token,out Dictionary<string,string> facets){
   facets=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   string canonical=ModelSemanticSearch.Canonical(query);var literal=ModelSemanticSearch.Rank(candidates,canonical);var metadata=new HashSet<ModelEntry>(literal);
   var available=candidates.Select(m=>new{Entry=m,Vectors=modelCache.Get(m.VisualKey)}).Where(x=>x.Vectors!=null).ToArray();
   if(available.Length==0)return literal;
   string q=canonical;string lower=q.ToLowerInvariant();string head=ModelSemanticSearch.RockQuery(lower)?"rock":lower.Contains("road")?"road":lower.Contains("police")?"police":q;
   var prompts=new[]{"a 3D model of "+q,"a game asset depicting "+q,"a 3D model of "+head,"a generic unrelated 3D object"};
   if(head=="rock")prompts=prompts.Concat(new[]{"a 3D model of a tree","a 3D model of flowers","a patch of grass without rocks","a plate of food, cups, crockery and dishes","a rocket launcher or rock music sign"}).ToArray();
   bool woodFence=ModelSemanticSearch.FenceQuery(q)&&lower.Contains("wood"),metalFence=ModelSemanticSearch.FenceQuery(q)&&lower.Contains("metal");
   int contrastAt=prompts.Length;if(woodFence||metalFence)prompts=prompts.Concat(new[]{"a wooden fence made of timber planks","a metal wire mesh or metal railing fence"}).ToArray();
   var labels=ModelSemanticSearch.FacetLabels(q);int facetAt=prompts.Length;prompts=prompts.Concat(ModelSemanticSearch.FacetPrompts(q)).ToArray();
   var encoded=TextEmbeddings(prompts,token,out _);
   var votes=Feedback(query);var examples=votes.Select(x=>new{Vote=x.Value,Vector=modelCache.Get(x.Key)}).Where(x=>x.Vector!=null).Take(64).ToArray();
   var negativeFamilies=new HashSet<string>(candidates.Where(x=>x.VisualKey!=null&&votes.TryGetValue(x.VisualKey,out int v)&&v<0&&!string.IsNullOrEmpty(x.Dictionary)).Select(x=>x.Dictionary),StringComparer.OrdinalIgnoreCase);var rejected=new HashSet<ModelEntry>();var scored=new List<Tuple<ModelEntry,float,bool>>();foreach(var candidate in available){
    token.ThrowIfCancellationRequested();float visual=float.NegativeInfinity,objectScore=float.NegativeInfinity,rockMargin=float.NegativeInfinity;
    foreach(var v in candidate.Vectors){float generic=Dot(v,encoded[3]);visual=Math.Max(visual,(Dot(v,encoded[0])+Dot(v,encoded[1]))*.5f-generic);objectScore=Math.Max(objectScore,Dot(v,encoded[2])-generic);if(head=="rock")rockMargin=Math.Max(rockMargin,Math.Max(Dot(v,encoded[2]),Math.Max(Dot(v,encoded[facetAt]),Dot(v,encoded[facetAt+1])))-Math.Max(Math.Max(Dot(v,encoded[4]),Math.Max(Dot(v,encoded[5]),Dot(v,encoded[6]))),Math.Max(Dot(v,encoded[7]),Dot(v,encoded[8]))));}
    float score=visual*.70f+objectScore*.30f;bool meta=metadata.Contains(candidate.Entry);
    if(votes.TryGetValue(candidate.Entry.VisualKey,out int vote)){if(vote<0){rejected.Add(candidate.Entry);continue;}score+=.16f;meta=true;}
    float positive=0,negative=0;bool family=false;
    foreach(var example in examples){float similarity=candidate.Vectors.Max(v=>example.Vector.Max(x=>Dot(v,x)));if(example.Vote>0)positive=Math.Max(positive,similarity);else negative=Math.Max(negative,similarity);}
    family=!string.IsNullOrEmpty(candidate.Entry.Dictionary)&&negativeFamilies.Contains(candidate.Entry.Dictionary);
    if(vote<=0&&ModelSemanticSearch.RejectRelated(negative,positive,family)){rejected.Add(candidate.Entry);continue;}
    score+=Math.Max(0,positive-.55f)*.18f-Math.Max(0,negative-.55f)*.30f;
    if(vote<=0&&head=="rock"&&rockMargin<(meta?-.055f:-.026f)&&positive<.78f){rejected.Add(candidate.Entry);continue;}
    if(vote<=0&&(woodFence||metalFence)){float material=candidate.Vectors.Max(v=>Dot(v,encoded[contrastAt+(woodFence?0:1)])-Dot(v,encoded[contrastAt+(woodFence?1:0)]));if(material<-.012f&&positive<.78f){rejected.Add(candidate.Entry);continue;}score+=material*.65f;}
    if(head!="rock"&&head!=q&&head!="police"&&objectScore<.006f&&!meta&&positive<.78f)continue;
    scored.Add(Tuple.Create(candidate.Entry,score+(meta?.025f:0),meta));
   }
   var ordered=scored.OrderByDescending(x=>x.Item2).ToArray();
   float cutoff=ordered.Length==0?float.MaxValue:Math.Max(head=="rock"?-.018f:.007f,ordered[0].Item2-(head=="rock"?.095f:.075f));
   var hits=ordered.Where(x=>x.Item3||x.Item2>=cutoff).Take(350).Select(x=>x.Item1).ToList();
   var seen=new HashSet<ModelEntry>(hits);foreach(var x in literal)if(!rejected.Contains(x)&&(x.VisualKey==null||!votes.TryGetValue(x.VisualKey,out int v)||v>0)&&seen.Add(x))hits.Add(x);
   if(labels.Length>0)foreach(var hit in hits){var vectors=modelCache.Get(hit.VisualKey);if(vectors==null)continue;var values=new float[labels.Length];for(int i=0;i<values.Length;i++){int j=i;values[i]=vectors.Max(v=>Dot(v,encoded[facetAt+j]));}facets[hit.Path]=ModelSemanticSearch.ChooseFacet(labels,values);}
   return hits;
  }
  internal string[] ModelConcepts(string query,CancellationToken token){
   var concepts=ModelSemanticSearch.Concepts;var prompts=new[]{query}.Concat(concepts.Select(x=>"a 3D model of "+x)).ToArray();var vectors=TextEmbeddings(prompts,token,out _);var ranked=concepts.Select((c,i)=>new{Tag=c,Score=Dot(vectors[0],vectors[i+1])}).OrderByDescending(x=>x.Score).ToArray();
   return ranked.Where(x=>x.Score>=.58f&&x.Score>=ranked[0].Score-.035f).Take(2).Select(x=>x.Tag).ToArray();
  }
  string OcrRoot=>Path.Combine(root,"OCR-v1");
  void PrepareOCR(CancellationToken token,Action<string,int,int> progress){
   if(File.Exists(Path.Combine(OcrRoot,"ready")))return;
   var specs=Json().Deserialize<List<FileSpec>>(File.ReadAllText(Path.Combine(scripts,"ocr-downloads.json")));
   Directory.CreateDirectory(OcrRoot);
   foreach(var spec in specs){token.ThrowIfCancellationRequested();Download(spec,Path.Combine(OcrRoot,spec.name),token,msg=>progress("Preparing text detection · "+msg,0,0));}
   using(var stream=File.OpenRead(Path.Combine(OcrRoot,"tesseract.nupkg")))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
    foreach(string name in new[]{"leptonica-1.82.0.dll","tesseract50.dll"}){
     token.ThrowIfCancellationRequested();var entry=zip.GetEntry("x64/"+name);if(entry==null)throw new IOException("Missing OCR library: "+name);
     using(var input=entry.Open())using(var output=File.Create(Path.Combine(OcrRoot,name)))input.CopyTo(output);
    }
   }
   File.WriteAllText(Path.Combine(OcrRoot,"ready"),"v1");try{File.Delete(Path.Combine(OcrRoot,"tesseract.nupkg"));}catch{}
  }
  void LoadFeatures(bool ocr){lock(featureLoadLock){
   if(ocr?ocrLoaded:colorsLoaded)return;
   string path=Path.Combine(root,ocr?"ocr-v1.jsonl":"colors-v1.jsonl");
   if(File.Exists(path))foreach(string line in File.ReadLines(path))try{
    var r=Json().Deserialize<FeatureRecord>(line);if(r==null||r.hash==null||r.hash.Length!=64)continue;
    if(ocr&&r.text!=null)recognized[r.hash]=r.text;
    else if(!ocr&&r.colors!=null&&r.colors.Length==12)pixelColors[r.hash]=r.colors;
   }catch(ArgumentException){}catch(InvalidOperationException){}
   if(ocr)ocrLoaded=true;else colorsLoaded=true;
  }}
  public void LoadFeatureCaches(){LoadFeatures(false);LoadFeatures(true);}
  public int FeatureCount(List<Asset> assets,bool ocr){return assets.Count(a=>a.SearchHash()!=null&&(ocr?recognized.ContainsKey(a.SearchHash()):pixelColors.ContainsKey(a.SearchHash())));}
  public void PrepareFeatures(List<Asset> assets,bool ocr,CancellationToken token,Action<string,int,int> progress){
    token.ThrowIfCancellationRequested();LoadFeatures(ocr);
    var unique=assets.Where(a=>a.IsAnalyzed()).GroupBy(a=>a.SearchHash()).Select(g=>g.First()).ToList();
    var pending=unique.Where(a=>ocr?!recognized.ContainsKey(a.SearchHash()):!pixelColors.ContainsKey(a.SearchHash())).ToList();
    if(pending.Count==0)return;
    if(ocr)PrepareOCR(token,progress);
    string title=ocr?"Detecting visible text":"Analyzing texture colors",path=Path.Combine(root,ocr?"ocr-v1.jsonl":"colors-v1.jsonl");
    Directory.CreateDirectory(root);
    int completed=unique.Count-pending.Count;var reportClock=Stopwatch.StartNew();
    progress(title,completed,unique.Count);
    int batchSize=ocr?8:32;
    for(int i=0;i<pending.Count;i+=batchSize){
     token.ThrowIfCancellationRequested();
     var batch=pending.Skip(i).Take(batchSize).ToList();
     var r=Request(new{op=ocr?"ocr":"colors",paths=batch.Select(a=>ArchiveIO.WorkerImage(a.Path)).ToArray()});
     if(ocr?(r.recognized==null||r.recognized.Length!=batch.Count):(r.colors==null||r.colors.Length!=batch.Count))throw new IOException("Invalid texture analysis result");
     var lines=new List<string>();
     for(int j=0;j<batch.Count;j++){
      var a=batch[j];if(!ArchiveIO.Matches(a))continue;
      if(ocr&&r.recognized[j]!=null){recognized[a.SearchHash()]=r.recognized[j];lines.Add(Json().Serialize(new FeatureRecord{hash=a.SearchHash(),text=r.recognized[j]}));}
      if(!ocr&&r.colors[j]!=null&&r.colors[j].Length==12){pixelColors[a.SearchHash()]=r.colors[j];lines.Add(Json().Serialize(new FeatureRecord{hash=a.SearchHash(),colors=r.colors[j]}));}
     }
     if(lines.Count>0)File.AppendAllLines(path,lines,Encoding.UTF8);
     if(ocr)token.WaitHandle.WaitOne(70); // yield CPU between small batches
     completed+=batch.Count;if(reportClock.ElapsedMilliseconds>=400||i+batch.Count>=pending.Count){reportClock.Restart();progress(title,completed,unique.Count);}
    }
  }
  bool SkinCandidate(Asset a,float[] image){return RankingCalibration.SkinPath(a.Path)||calibration==null||calibration.skin==null||calibration.skin.Evaluate(image)>=-.4f;}
  static float MaxDot(float[][] bank,float[] image){float value=float.NegativeInfinity;foreach(var e in bank)value=Math.Max(value,Dot(e,image));return value;}
  public List<Asset> Search(List<Asset> assets,string query,string similarHash,bool hideLod,bool hideRadar,bool broad,CancellationToken token,Action<string,int,int> progress,out string device){
   Load();device="";
   var plan=SearchRanking.Plan(RankingCalibration.ExactRoad(query)?"road":SearchRanking.VisualQuery(query));
   assets=assets.Where(a=>SearchRanking.Eligible(a,plan,hideLod,hideRadar)).ToList();
   if(plan.OcrOnly&&similarHash==null){
    LoadFeatures(true);token.ThrowIfCancellationRequested();
    return assets.Where(a=>a.SearchHash()!=null&&recognized.ContainsKey(a.SearchHash())&&!string.IsNullOrEmpty(recognized[a.SearchHash()])).OrderByDescending(a=>recognized[a.SearchHash()].Length).ToList();
   }
   if(similarHash!=null){
    lock(vectorsLock){float[] needle;if(!vectors.TryGetValue(similarHash,out needle))throw new IOException("This texture has not been indexed yet.");
     var found=assets.Where(a=>a.SearchHash()!=null&&vectors.ContainsKey(a.SearchHash())&&a.SearchHash()!=similarHash).Select(a=>new{Asset=a,Score=Dot(needle,vectors[a.SearchHash()])}).OrderByDescending(a=>a.Score).ToList();
     return found.Where(a=>broad||a.Score>=Math.Max(.50f,found[0].Score-.20f)).Select(a=>a.Asset).ToList();}
   }
   if(assets.Count==0)return assets;
   if(plan.Colors.Length>0)LoadFeatures(false);
   var hybrid=new HybridTextureSearch(query);
   bool whiteShoe=calibration!=null&&calibration.wholeShoe!=null&&RankingCalibration.WhiteShoe(query);
   bool learnedRoad=calibration!=null&&calibration.road!=null&&RankingCalibration.ExactRoad(query);
   token.ThrowIfCancellationRequested();
   var prompts=whiteShoe?RankingCalibration.ShoePositive.Concat(RankingCalibration.ShoeNegative).ToArray():plan.Positive.Concat(plan.Negative).ToArray();
   var all=TextEmbeddings(prompts,token,out device);
   var neg=all.Skip(whiteShoe?5:plan.Positive.Length).ToArray();var positive=new float[Dimension];
   for(int i=0;i<plan.Positive.Length;i++)for(int j=0;j<Dimension;j++)positive[j]+=all[i][j]*plan.Weights[i];
   List<KeyValuePair<Asset,float[]>> candidates;
   lock(vectorsLock){candidates=new List<KeyValuePair<Asset,float[]>>();foreach(var asset in assets){string key=asset.SearchHash();if(key!=null&&vectors.TryGetValue(key,out var vector))candidates.Add(new KeyValuePair<Asset,float[]>(asset,vector));}}
   var shoePos=whiteShoe?all.Take(5).ToArray():null;var materialPos=plan.StrictMaterial?all.Take(plan.Positive.Length).ToArray():null;
   var roadExtra=plan.Road?TextEmbeddings(SearchRanking.RoadExtraNegatives,token,out device):null;
   var roadProjection=learnedRoad?calibration.RoadProjection(all,Dimension):null;if(roadProjection==null)learnedRoad=false;
   bool sidewalkQuery=GroundSearchUpgrade.SidewalkQuery(query),markFirst=GroundSearchUpgrade.PrioritizeMarked(query)&&plan.Road;
   var sidewalkExtra=sidewalkQuery?TextEmbeddings(GroundSearchUpgrade.SidewalkPrompts,token,out device):null;
   var roadMarking=markFirst?TextEmbeddings(GroundSearchUpgrade.MarkingPrompts,token,out device):null;
   var referenceClass=materialReferences?.QueryClass(query);
   var referenceVectors=referenceClass==null&&!markFirst?null:candidates.GroupBy(p=>p.Key.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First().Value,StringComparer.OrdinalIgnoreCase);
   List<Asset> MarkedPriority(List<Asset> list){
    if(!markFirst||roadMarking==null||referenceVectors==null)return list;
    return GroundSearchUpgrade.MarkedFirst(list,a=>{token.ThrowIfCancellationRequested();return referenceVectors.TryGetValue(a.Path,out var v)?GroundSearchUpgrade.MarkingContrast(roadMarking.Select(p=>Dot(p,v)).ToArray()):float.NegativeInfinity;});
   }
   var ranked=candidates.Select(pair=>{
    var a=pair.Key;var v=pair.Value;float strongest=float.NegativeInfinity;
    for(int i=0;i<neg.Length;i++)strongest=Math.Max(strongest,Dot(neg[i],v));
    token.ThrowIfCancellationRequested();
    if(whiteShoe){
     float pp=MaxDot(shoePos,v),mm=pp-strongest;
     if(SkinCandidate(a,v)){
      // Color contrast is tied to the atlas containing a shoe, not just white cloth.
      float atlasContrast=Dot(all[4],v)-Math.Max(Dot(all[13],v),Math.Max(Dot(all[14],v),Dot(all[15],v)));
      bool low=quality=="Low Quality";float score=calibration.wholeShoe.Evaluate(v)+(low?20f:40f)*atlasContrast;
      return new{Asset=a,Score=score,MaterialOk=RankingCalibration.WhiteShoeMatch(score,atlasContrast,low,broad)};
     }
     return new{Asset=a,Score=pp+2*mm,MaterialOk=pp>=(quality=="Low Quality"?.055f:.110f)&&mm>=(broad?-.01f:.008f)};
    }
    if(plan.Road){
     float bestRoad=Math.Max(Dot(all[1],v),Math.Max(Dot(all[2],v),Math.Max(Dot(all[3],v),Dot(all[4],v))));
     bool tailOk=SearchRanking.RoadTailMatch(a,bestRoad,strongest,MaxDot(roadExtra,v),broad);
     if(learnedRoad){
      float learned=calibration.RoadScore(Dot(roadProjection,v),Dimension,all.Length,bestRoad,strongest);
      if(calibration.markedRoad!=null&&calibration.markedRoad.Length==Dimension){
       float reference=Dot(calibration.markedRoad,v);
       return new{Asset=a,Score=RankingCalibration.RoadPriority(reference,learned),MaterialOk=tailOk&&RankingCalibration.RoadMatch(reference,learned,bestRoad-strongest,quality=="Low Quality",broad)&&bestRoad-strongest>=(broad?-.008f:.008f)};
      }
      return new{Asset=a,Score=learned,MaterialOk=tailOk&&learned>=(broad?-1f:0f)&&bestRoad-strongest>=(broad?-.008f:.008f)};
     }
     bool accepted;float roadScore=SearchRanking.RoadEvidence(a,bestRoad,strongest,broad,out accepted);
     return new{Asset=a,Score=roadScore,MaterialOk=accepted&&tailOk};
    }
    if(plan.Detail){
     float objectScore=Math.Max(Dot(all[0],v),Dot(all[1],v));
     float best=SearchRanking.DetailEvidence(objectScore,Dot(all[2],v),strongest,false);
     return new{Asset=a,Score=best,MaterialOk=SearchRanking.VerifyMaterial(plan,Math.Max(objectScore,Dot(all[2],v)),strongest,broad)};
    }
    float material=plan.Brick?Dot(all[2],v):0;float bestMaterial=plan.StrictMaterial?Math.Max(Dot(positive,v),MaxDot(materialPos,v)):0;
    bool sidewalkOk=true,sidewalkRescue=false;
    if(sidewalkExtra!=null){
     float[] signals=sidewalkExtra.Select(p=>Dot(p,v)).ToArray();
     float rm=materialReferences==null?-.013f:materialReferences.Margin("sidewalk",v);
     float sp=signals.Take(4).Max(),sn=signals.Skip(4).Max();
     sidewalkOk=GroundSearchUpgrade.SidewalkEvidence(sp,sn,rm,broad);
     sidewalkRescue=materialReferences!=null&&GroundSearchUpgrade.SidewalkReferenceRescue(materialReferences.Similarity("sidewalk",v),rm,bestMaterial,bestMaterial-strongest,sp-sn,broad);
    }
    return new{Asset=a,Score=SearchRanking.Adjust(a,plan,Dot(positive,v),strongest),MaterialOk=sidewalkOk&&SearchRanking.MaterialMatches(plan,material,strongest,broad)&&(SearchRanking.VerifyMaterial(plan,bestMaterial,strongest,broad)||sidewalkRescue)};
   }).Where(a=>a.MaterialOk).OrderByDescending(a=>a.Score).ToList();
   if(ranked.Count==0)return hybrid.Merge(new Asset[0],new Asset[0],assets,token);
   // Search only reads features that have already been analyzed in the background.
   if(plan.Colors.Length>0){
    ranked=ranked.Where(x=>pixelColors.ContainsKey(x.Asset.SearchHash())&&SearchRanking.ColorMatches(pixelColors[x.Asset.SearchHash()],plan.Colors,broad))
      .Select(x=>new{Asset=x.Asset,Score=x.Score+SearchRanking.ColorBonus(pixelColors[x.Asset.SearchHash()],plan.Colors),MaterialOk=x.MaterialOk}).OrderByDescending(x=>x.Score).ToList();
   }
   if(ranked.Count==0)return hybrid.Merge(new Asset[0],new Asset[0],assets,token);
   if(whiteShoe)return ranked.Select(x=>x.Asset).ToList();
   var accepted=learnedRoad?ranked.Where(x=>x.Score>=ranked[0].Score-(calibration.markedRoad!=null?(broad?.25f:.16f):(broad?8f:5f))).ToList():ranked.Where(x=>(plan.Road?SearchRanking.RoadRelevance(x.Score,ranked[0].Score,broad):(plan.PreserveCalibration&&!broad?SearchRanking.WithinRelevance(x.Score,ranked[0].Score,query.Contains(" "),false):SearchRanking.VerifiedRelevance(x.Score,ranked[0].Score,query.Contains(" "),broad,plan.StrictMaterial)))).ToList();
   // Only reorder accepted matches. Never alter the cutoff or the protected ranking paths.
   var filenamePriority=SearchRanking.FilenamePriority(query,plan);
   if(filenamePriority!=null)accepted=accepted.OrderByDescending(x=>x.Score+filenamePriority(x.Asset)).ToList();
   if(referenceClass!=null&&referenceVectors!=null&&accepted.Count>0){
    float Reference(Asset a){token.ThrowIfCancellationRequested();return referenceVectors.TryGetValue(a.Path,out var v)?materialReferences.Similarity(referenceClass,v):float.NegativeInfinity;}
    if(broad){float top=ranked.Max(x=>Reference(x.Asset));var included=new HashSet<string>(accepted.Select(x=>x.Asset.Path),StringComparer.OrdinalIgnoreCase);
     // Only consider candidates already verified by text, color and material gates.
     accepted.AddRange(ranked.Where(x=>!included.Contains(x.Asset.Path)&&referenceVectors.TryGetValue(x.Asset.Path,out var v)&&materialReferences.SupportsBroader(referenceClass,v,top)));}
    if(!broad&&sidewalkQuery){float top=ranked.Max(x=>Reference(x.Asset));var included=new HashSet<string>(accepted.Select(x=>x.Asset.Path),StringComparer.OrdinalIgnoreCase);
     accepted.AddRange(ranked.Where(x=>!included.Contains(x.Asset.Path)&&referenceVectors.TryGetValue(x.Asset.Path,out var v)&&materialReferences.Similarity("sidewalk",v)>=Math.Max(.78f,top-.045f)&&materialReferences.Margin("sidewalk",v)>=.022f));}
    float RankReference(Asset a){token.ThrowIfCancellationRequested();return referenceVectors.TryGetValue(a.Path,out var v)?(materialRankingReferences??materialReferences).Similarity(referenceClass,v):float.NegativeInfinity;}
    var ordered=ReferenceMaterialBank.Fuse(accepted.Select(x=>x.Asset),RankReference,token);
    return hybrid.Merge(MarkedPriority(ordered),ranked.Select(x=>x.Asset),assets,token);
   }
   return hybrid.Merge(MarkedPriority(accepted.Select(x=>x.Asset).ToList()),ranked.Select(x=>x.Asset),assets,token);
  }
  internal ResultFacets BuildFacets(List<Asset> ranked,CancellationToken token,string query=null){
   if(ranked.Count==0)return ResultFacets.Build(ranked,null,false,token);
   Load();string device;var defs=ResultFacets.GroundDefinitions(query);var prompts=TextEmbeddings(defs==null?ResultFacets.Prompts:defs.SelectMany(d=>d.Prompts).Concat(new[]{"a miscellaneous game texture of an unrelated object or material"}).ToArray(),token,out device);
   var snapshot=new Dictionary<string,float[]>(StringComparer.OrdinalIgnoreCase);
   lock(vectorsLock)foreach(var a in ranked){if(a.SearchHash()!=null&&vectors.TryGetValue(a.SearchHash(),out var vector))snapshot[a.SearchHash()]=vector;}
   // Only existing image embeddings, with a reusable text prompt bank. No image inference.
   var scored=new Dictionary<string,float[]>(StringComparer.OrdinalIgnoreCase);
   float[] Scores(Asset a){
    if(a.SearchHash()==null||!snapshot.TryGetValue(a.SearchHash(),out var v))return null;
    if(!scored.TryGetValue(a.SearchHash(),out var scores)){scores=prompts.Select(p=>Dot(p,v)).ToArray();scored[a.SearchHash()]=scores;}
    return scores;
   }
   return defs==null?ResultFacets.Build(ranked,Scores,quality=="Low Quality",token):ResultFacets.BuildGround(ranked,defs,Scores,quality=="Low Quality",token);
  }
  internal static float Dot(float[] a,float[] b){float s=0,t=0,u=0,v=0;int i=0;for(;i+3<a.Length;i+=4){s+=a[i]*b[i];t+=a[i+1]*b[i+1];u+=a[i+2]*b[i+2];v+=a[i+3]*b[i+3];}for(;i<a.Length;i++)s+=a[i]*b[i];return s+t+u+v;}
  public void Dispose(){disposed=true;foreach(var channel in new[]{indexChannel,queryChannel}){var p=channel.Process;if(p!=null)try{if(!p.HasExited)p.Kill();}catch{}}}
 }
}
