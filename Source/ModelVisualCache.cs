using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 // Records are portable, identified by asset contents rather than paths.
 // Version the filename whenever the view generator or model changes.
 internal sealed class ModelVisualCache {
  internal const int Dimension=768,Views=2;
  const int RecordBytes=64+Dimension*4*Views;
  readonly string path;readonly object gate=new object();
  readonly Dictionary<string,float[][]> records=new Dictionary<string,float[][]>(StringComparer.Ordinal);
  bool loaded;
  internal ModelVisualCache(string path){this.path=path;}
  void Read(string file){
   if(!File.Exists(file))return;
   using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))using(var reader=new BinaryReader(stream)){
    while(stream.Length-stream.Position>=RecordBytes){
     string key=Encoding.ASCII.GetString(reader.ReadBytes(64));var values=new float[Views][];bool valid=key.All(c=>(c>='0'&&c<='9')||(c>='a'&&c<='f'));
     for(int i=0;i<Views;i++){var bytes=reader.ReadBytes(Dimension*4);var vector=new float[Dimension];Buffer.BlockCopy(bytes,0,vector,0,bytes.Length);double norm=0;foreach(float x in vector)norm+=x*x;valid&=norm>.8&&norm<1.2;values[i]=vector;}
     if(valid)records[key]=values;
    }
   }
  }
  void Load(){if(loaded)return;Directory.CreateDirectory(Path.GetDirectoryName(path));Read(path);
   // Optional precomputed index donated by the developer or another user.
   var shared=Path.Combine(Path.GetDirectoryName(path),"Shared model indexes");if(Directory.Exists(shared))foreach(var pack in Directory.EnumerateFiles(shared,"*.model-v1.bin"))Read(pack);loaded=true;
  }
  internal float[][] Get(string key){if(key==null)return null;lock(gate){Load();return records.TryGetValue(key,out var result)?result:null;}}
  internal void Put(string key,float[][] vectors)=>PutBatch(new[]{new KeyValuePair<string,float[][]>(key,vectors)});
  internal void PutBatch(IEnumerable<KeyValuePair<string,float[][]>> batch){lock(gate){Load();
   var fresh=batch.Where(x=>!records.ContainsKey(x.Key)).GroupBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.First()).ToArray();if(fresh.Length==0)return;
   using(var stream=new FileStream(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read)){stream.SetLength(stream.Length-stream.Length%RecordBytes);stream.Position=stream.Length;foreach(var row in fresh){var bytes=Encoding.ASCII.GetBytes(row.Key);stream.Write(bytes,0,bytes.Length);foreach(var vector in row.Value){var b=new byte[Dimension*4];Buffer.BlockCopy(vector,0,b,0,b.Length);stream.Write(b,0,b.Length);}}}
   foreach(var row in fresh)records[row.Key]=row.Value;
  }}
  static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
  internal static string Fingerprint(ModelEntry entry,Dictionary<string,string> memo,CancellationToken token,ModelFileHashCache files=null){
   string Hash(string file){token.ThrowIfCancellationRequested();if(memo.TryGetValue(file,out var known))return known;if(files!=null){string cached=files.Hash(file,token);memo[file]=cached;return cached;}using(var input=ArchiveIO.OpenRead(file))using(var sha=AssetFingerprint.Create()){string value=Hex(sha.ComputeHash(input));memo[file]=value;return value;}}
   var parts=new List<string>{entry.PlayerPart?"model-views-player-v6":entry.Category=="Skins"?"model-views-skin-v3":"model-views-v1",entry.Category,Hash(entry.Path)};
   foreach(var dict in entry.TextureDictionaries)if(ArchiveIO.Exists(dict))parts.Add(Hash(dict));
   foreach(var folder in entry.TextureFolders){
    if(!Directory.Exists(folder))continue;string key="folder:"+folder;
    if(!memo.TryGetValue(key,out var digest)){var p=new List<string>();foreach(var file in Directory.EnumerateFiles(folder).Where(x=>new[]{".png",".jpg",".bmp"}.Contains(Path.GetExtension(x),StringComparer.OrdinalIgnoreCase)).OrderBy(x=>Path.GetFileName(x),StringComparer.OrdinalIgnoreCase)){p.Add(Path.GetFileName(file).ToLowerInvariant()+":"+Hash(file));}digest=string.Join("|",p);memo[key]=digest;}parts.Add(digest);
   }
   using(var sha=AssetFingerprint.Create())return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",parts))));
  }
 }
}
