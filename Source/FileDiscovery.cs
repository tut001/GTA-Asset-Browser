using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 public sealed class ScanReport {
  public List<Asset> Assets = new List<Asset>(); public int Read, Skipped, Reused;
  public List<string> Warnings = new List<string>();
 }
 public sealed partial class Store {
  public readonly string Root, DataDir, ThumbDir, IndexPath;
  static readonly HashSet<string> Exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase){".png",".jpg",".jpeg",".bmp",".gif",".tif",".tiff"};
  public Store(string root) {
   Root=root; DataDir=Path.Combine(root,"Data"); ThumbDir=Path.Combine(root,"Cache","Texture thumbnails"); IndexPath=Path.Combine(DataDir,"library.json");
   Directory.CreateDirectory(DataDir); Directory.CreateDirectory(ThumbDir);
  }
  static bool Within(string path,string root) { return string.Equals(path,root,StringComparison.OrdinalIgnoreCase)||path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase); }
  IEnumerable<FileInfo> Walk(string root, ScanReport report, CancellationToken token) {
   var stack=new Stack<string>(); stack.Push(root);
   while(stack.Count>0) {
    token.ThrowIfCancellationRequested(); string dir=stack.Pop();
    if(Within(dir,ThumbDir)||Within(dir,DataDir)) continue;
    var di=new DirectoryInfo(dir);IEnumerator<FileInfo> files=null;
    try{files=di.EnumerateFiles().GetEnumerator();}
    catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){Warn(report,dir+": "+e.Message);}
    if(files!=null)using(files){
     while(true){token.ThrowIfCancellationRequested();FileInfo f;
      try{if(!files.MoveNext())break;f=files.Current;}
      catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){Warn(report,dir+": "+e.Message);break;}
      if(Exts.Contains(f.Extension))yield return f;
     }
    }
    try{foreach(var d in di.EnumerateDirectories()){token.ThrowIfCancellationRequested();try{if((d.Attributes&FileAttributes.ReparsePoint)==0)stack.Push(d.FullName);}catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){Warn(report,d+": "+e.Message);}}}
    catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){Warn(report,dir+": "+e.Message);}

   }
  }
  static void Warn(ScanReport r,string msg){r.Skipped++;if(r.Warnings.Count<100)r.Warnings.Add(msg);}
  // Stage 1: filesystem metadata only; no file decoding, hashing or thumbnail work.
  public ScanReport Discover(List<string> folders,List<Asset> previous,CancellationToken token,Action<int,string> progress,Action<List<Asset>> onBatch=null,bool additionOnly=false,string gameRoot=null,string generatedRoot=null) {
   var report=new ScanReport();var lod=new GtaLodContext(gameRoot,generatedRoot,token);
   var old=previous.GroupBy(a=>a.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var chunk=new List<Asset>(512);var flushClock=System.Diagnostics.Stopwatch.StartNew();
   Action flush=()=>{if(chunk.Count>0&&onBatch!=null){onBatch(chunk);chunk=new List<Asset>(512);flushClock.Restart();}};
   using(var cacheHasher=AssetFingerprint.Create())foreach(string root in folders) {
    token.ThrowIfCancellationRequested();
    if(!Directory.Exists(root)){Warn(report,"Unavailable folder: "+root);report.Assets.AddRange(previous.Where(a=>Within(a.Path,root)&&seen.Add(a.Path)));continue;}
    if(ArchiveIO.IsMounted(root)){
     foreach(var asset in ArchiveIO.Textures(root)){token.ThrowIfCancellationRequested();if(!seen.Add(asset.Path))continue;
      if(old.TryGetValue(asset.Path,out var saved)&&saved.Hash==asset.Hash){asset.SeamlessAxesV2=saved.SeamlessAxesV2;asset.BaseHash=asset.BaseHash??saved.BaseHash;asset.PixelHash=saved.PixelHash;asset.AiHash=saved.AiHash;report.Reused++;}
      asset.LodSource=lod.ForPath(asset.Path);report.Assets.Add(asset);
      if(onBatch!=null){chunk.Add(asset);if(chunk.Count>=512||flushClock.ElapsedMilliseconds>=200)flush();}
     }continue;
    }
    foreach(var fi in Walk(root,report,token)) {
     string path=fi.FullName;if(!seen.Add(path))continue;
     try {
      Asset a;long bytes=fi.Length,stamp=fi.LastWriteTimeUtc.Ticks;
      if(old.TryGetValue(path,out a)&&a.Bytes==bytes&&a.Modified==stamp&&a.IsAnalyzed()){report.Reused++;}
      else if(old.TryGetValue(path,out a)&&a.Bytes==bytes&&a.Modified==stamp&&!string.IsNullOrEmpty(a.Thumb)){ }
      else {a=new Asset{Path=path,Bytes=bytes,Modified=stamp,Format=fi.Extension.TrimStart('.').ToUpperInvariant(),Thumb=CacheKey(cacheHasher,path,bytes,stamp)};}
      a.LodSource=lod.ForPath(a.Path);
      report.Assets.Add(a);if(onBatch!=null){chunk.Add(a);if(chunk.Count>=512||flushClock.ElapsedMilliseconds>=200)flush();}
     }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException){Warn(report,path+": "+e.Message);}
     if((report.Assets.Count+report.Skipped)%1024==0)progress(report.Assets.Count,path);
    }
   }
   flush();token.ThrowIfCancellationRequested();
   // An older index can contain assets with no registered root. Keep them
   // until the user can re-register the source rather than losing their cache.
   int orphanCount=0;foreach(var a in previous){token.ThrowIfCancellationRequested();if(!folders.Any(f=>Within(a.Path,f))&&seen.Add(a.Path)){report.Assets.Add(a);orphanCount++;}}
   if(orphanCount>0&&!additionOnly)report.Warnings.Add(orphanCount+" unassigned indexed assets retained; re-add their source folder.");
   report.Assets.Sort((a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a.Path,b.Path));
   return report;
  }
  static string CacheKey(SHA256 sha,string path,long bytes,long modified){
   return "p_"+Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()+"|"+bytes+"|"+modified)))+".png";
  }
  static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
 }
}
