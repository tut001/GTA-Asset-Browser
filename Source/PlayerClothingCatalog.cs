using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
namespace ThorAssetLibrary {
 internal static class PlayerClothingCatalog {
  // GTA SA clothing model and texture names are separate identifiers.
  static readonly Dictionary<string,string[]> defaults=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase){
   {"bandmask",new[]{"bandblack3","bandred3","bandblue3","bandgang3"}},
   {"baseball",new[]{"bandits"}},
   {"capback",new[]{"capblkback","capgangback","capredback","capblueback","capzipback"}},
   {"caprimup",new[]{"capblkup","capgangup","capredup","capblueup","capzipup"}},
   {"beret",new[]{"beretblk","beretred"}},
   {"capside",new[]{"capblkside","capgangside","capredside","capblueside","capzipside"}},
   {"capover",new[]{"capblkover","capgangover","capredover","capblueover","capzipover"}}
  };
  internal static Dictionary<string,List<string>> Read(string gameRoot,CancellationToken token){
   var map=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
   void Add(string model,string texture){if(!GtaArchive.SafeName(model)||!GtaArchive.SafeName(texture))return;if(!map.TryGetValue(model,out var list))map[model]=list=new List<string>();if(!list.Contains(texture,StringComparer.OrdinalIgnoreCase))list.Add(texture);}
   if(!string.IsNullOrEmpty(gameRoot))try{string file=Path.Combine(gameRoot,"data","clothes.dat");if(File.Exists(file))foreach(string line in File.ReadLines(file)){token.ThrowIfCancellationRequested();var w=line.Split('#')[0].Split(new[]{' ',',','\t'},StringSplitOptions.RemoveEmptyEntries);if(w.Length==5&&w[0].Equals("SETC",StringComparison.OrdinalIgnoreCase))Add(w[3],w[4]);}}catch(IOException){}catch(UnauthorizedAccessException){}
   // shopping.dat wardrobe price rows contain texture, GXT label,
   // model, slot, respect, value, sexy, value, price. Only those rows
   // qualify, and the catalog subsequently verifies actual player.img TXDs.
   if(!string.IsNullOrEmpty(gameRoot))try{string file=Path.Combine(gameRoot,"data","shopping.dat");if(File.Exists(file))foreach(string line in File.ReadLines(file)){token.ThrowIfCancellationRequested();var w=line.Split('#')[0].Split(new[]{' ',',','\t'},StringSplitOptions.RemoveEmptyEntries);if(w.Length>=9&&int.TryParse(w[3],out _)&&w[4].Equals("respect",StringComparison.OrdinalIgnoreCase)&&w[6].Equals("sexy",StringComparison.OrdinalIgnoreCase))Add(w[2],w[0]);}}catch(IOException){}catch(UnauthorizedAccessException){}
   foreach(var row in defaults)foreach(var value in row.Value)Add(row.Key,value);
   return map;
  }
 }
 // Resolve only exact, associated TXD names from the user's installed archives.
 internal sealed class LocalImgTxdCatalog {
  readonly Dictionary<string,Dictionary<string,ImgEntry>> indexes=new Dictionary<string,Dictionary<string,ImgEntry>>(StringComparer.OrdinalIgnoreCase);
  readonly Dictionary<string,string> resolved=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  readonly string root,cache;readonly CancellationToken token;
  internal LocalImgTxdCatalog(string root,string cache,CancellationToken token){this.root=root;this.cache=cache;this.token=token;}
  internal string Resolve(string name,bool player){
   token.ThrowIfCancellationRequested();string key=(player?"player:":"world:")+name;
   if(resolved.TryGetValue(key,out var result))return result;
   result=ResolveUncached(name,player);resolved[key]=result;return result;
  }
  string ResolveUncached(string name,bool player){
   if(string.IsNullOrEmpty(root)||string.IsNullOrEmpty(cache)||!GtaArchive.SafeName(name))return null;
   foreach(string archive in player?new[]{"player.img"}:new[]{"gta3.img","gta_int.img"}){
    token.ThrowIfCancellationRequested();string path=Path.Combine(root,"models",archive);if(!File.Exists(path))continue;
    try{
     if(!indexes.TryGetValue(path,out var map)){using(var stream=File.OpenRead(path))map=GtaArchive.ReadDirectory(stream).Where(e=>e.Name.EndsWith(".txd",StringComparison.OrdinalIgnoreCase)).GroupBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);indexes[path]=map;}
     if(!map.TryGetValue(name+".txd",out var entry))continue;
     var info=new FileInfo(path);string stamp;
     using(var sha=System.Security.Cryptography.SHA256.Create())stamp=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(path+"|"+info.Length+"|"+info.LastWriteTimeUtc.Ticks))).Replace("-","").Substring(0,20);
     string folder=Path.Combine(cache,stamp),target=Path.Combine(folder,name+".txd");if(File.Exists(target))return target;
     byte[] bytes;using(var stream=File.OpenRead(path))bytes=GtaArchive.ReadEntry(stream,entry,token);
     Directory.CreateDirectory(folder);string tmp=target+".tmp";File.WriteAllBytes(tmp,bytes);if(!File.Exists(target))File.Move(tmp,target);else File.Delete(tmp);return target;
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
   }return null;
  }
 }
}
