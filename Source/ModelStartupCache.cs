using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 // Local acceleration only. Portable index keys remain SHA-256 content
 // fingerprints, while unchanged files reuse the last verified digest.
 internal sealed class ModelFileHashCache {
  sealed class Stamp {internal long Size,Ticks;internal string Hash;}
  readonly Dictionary<string,Stamp> saved=new Dictionary<string,Stamp>(StringComparer.OrdinalIgnoreCase);
  readonly string path;readonly bool force;bool dirty;
  internal ModelFileHashCache(string path,bool force=false){this.path=path;this.force=force;try{using(var r=new BinaryReader(File.OpenRead(path))){if(r.ReadInt32()!=1)return;int n=r.ReadInt32();if(n<0||n>250000)return;for(int i=0;i<n;i++){string p=r.ReadString();var s=new Stamp{Size=r.ReadInt64(),Ticks=r.ReadInt64(),Hash=r.ReadString()};if(s.Hash.Length==64)saved[p]=s;}}}catch(IOException){}catch(ArgumentException){}catch(UnauthorizedAccessException){}}
  internal string Hash(string file,CancellationToken token){
   token.ThrowIfCancellationRequested();ArchiveIO.Stat(file,out long size,out long ticks);
   if(!force&&saved.TryGetValue(file,out var stamp)&&stamp.Size==size&&stamp.Ticks==ticks)return stamp.Hash;
   using(var stream=ArchiveIO.OpenRead(file))using(var sha=AssetFingerprint.Create()){
    var result=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    ArchiveIO.Stat(file,out long currentSize,out long currentTicks);if(currentSize!=size||currentTicks!=ticks)throw new IOException("Asset changed during indexing.");
    saved[file]=new Stamp{Size=size,Ticks=ticks,Hash=result};dirty=true;return result;
   }
  }
  internal void Save(){if(!dirty)return;try{Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+".tmp."+Guid.NewGuid().ToString("N");using(var w=new BinaryWriter(File.Create(temp))){w.Write(1);w.Write(saved.Count);foreach(var row in saved){w.Write(row.Key);w.Write(row.Value.Size);w.Write(row.Value.Ticks);w.Write(row.Value.Hash);}}Replace(temp,path);}catch(IOException){}catch(UnauthorizedAccessException){}}
  internal static void Replace(string temp,string path){if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
 }
 // Read the catalog immediately, then reconcile with the actual disk in a
 // background scan. It contains paths/metadata only and can be rebuilt.
 internal static class ModelStartupCache {
  const int Version=4;
  static string S(BinaryReader r)=>r.ReadString();
  static string N(string s)=>s??"";
  static string[] ArrayOf(BinaryReader r){int n=r.ReadInt32();if(n<0||n>4096)throw new InvalidDataException("Invalid model cache");var a=new string[n];for(int i=0;i<n;i++)a[i]=S(r);return a;}
  static void ArrayOf(BinaryWriter w,string[] a){a=a??new string[0];w.Write(a.Length);foreach(var x in a)w.Write(N(x));}
  internal static List<ModelEntry> Read(string path,string key,bool allowDifferentKey=false){try{using(var r=new BinaryReader(File.OpenRead(path))){
    int version=r.ReadInt32();if(version!=Version)return null;string savedKey=S(r);if(savedKey!=key&&!allowDifferentKey)return null;int n=r.ReadInt32();if(n<0||n>200000)return null;var result=new List<ModelEntry>(n);
    for(int i=0;i<n;i++){var m=new ModelEntry{Path=S(r),Category=S(r),Dictionary=S(r),TxdPath=S(r),TextureFolder=S(r),DisplayName=S(r),KnownLod=r.ReadBoolean(),Police=r.ReadBoolean(),PlayerPart=r.ReadBoolean(),VisualKey=S(r),PreferredView=r.ReadInt32(),TextureDictionaries=ArrayOf(r),TextureFolders=ArrayOf(r)};
     if(version>=2){m.SourceSize=r.ReadInt64();m.SourceTicks=r.ReadInt64();}if(m.TxdPath=="")m.TxdPath=null;if(m.TextureFolder=="")m.TextureFolder=null;if(m.VisualKey=="")m.VisualKey=null;result.Add(m);}
    return result;
   }}catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException){return null;}}
  internal static void Save(string path,string key,List<ModelEntry> entries){try{Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+".tmp."+Guid.NewGuid().ToString("N");using(var w=new BinaryWriter(File.Create(temp))){
    w.Write(Version);w.Write(key);w.Write(entries.Count);foreach(var m in entries){w.Write(N(m.Path));w.Write(N(m.Category));w.Write(N(m.Dictionary));w.Write(N(m.TxdPath));w.Write(N(m.TextureFolder));w.Write(N(m.DisplayName));w.Write(m.KnownLod);w.Write(m.Police);w.Write(m.PlayerPart);w.Write(N(m.VisualKey));w.Write(m.PreferredView);ArrayOf(w,m.TextureDictionaries);ArrayOf(w,m.TextureFolders);w.Write(m.SourceSize);w.Write(m.SourceTicks);}
   }ModelFileHashCache.Replace(temp,path);}catch(IOException){}catch(UnauthorizedAccessException){}}
 }
}
