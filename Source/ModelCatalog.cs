using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class ModelEntry {
  internal string Path,Category,Dictionary,TextureFolder,TxdPath,DisplayName;
  internal string Name=>System.IO.Path.GetFileNameWithoutExtension(Path);
  internal string[] TextureFolders=new string[0],TextureDictionaries=new string[0];internal volatile string VisualKey;internal volatile int PreferredView;internal bool Police,PlayerPart;internal long SourceSize,SourceTicks;internal bool KnownLod;internal string[] SemanticTags;
  internal bool IsLod=>KnownLod||Name.IndexOf("lod",StringComparison.OrdinalIgnoreCase)>=0||Name.EndsWith("_vlo",StringComparison.OrdinalIgnoreCase)||Name.EndsWith("_dam",StringComparison.OrdinalIgnoreCase);
 }
 internal static class ModelCatalog {
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  static string SafePath(string root,string relative){
   try{string full=Path.GetFullPath(Path.Combine(root,relative.Replace('\\',Path.DirectorySeparatorChar).Replace('/',Path.DirectorySeparatorChar)));return full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)?full:null;}catch{return null;}
  }
  internal static List<ModelEntry> Filter(IEnumerable<ModelEntry> source,string query,string category,string root,bool hideLod){
   query=(query??"").Trim();string prefix=string.IsNullOrEmpty(root)?null:root.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
   return source.Where(x=>(!hideLod||!x.IsLod)&&(category==null||CI.Equals(category,x.Category))&&(prefix==null||x.Path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))&&(query.Length==0||x.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||(x.Dictionary??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
  }
  internal static List<ModelEntry> Scan(IEnumerable<string> roots,CancellationToken token,string gameRoot=null,Dictionary<string,ModelEntry> previous=null,string txdCache=null){
   var rootList=roots.ToArray();roots=rootList;if(string.IsNullOrEmpty(gameRoot)){foreach(var path in rootList){var source=ArchiveBrowseCache.Source(path);if(source==null||!File.Exists(source))continue;var candidate=Directory.GetParent(Path.GetDirectoryName(source))?.FullName;if(GtaImport.ValidRoot(candidate)){gameRoot=candidate;break;}}}
   var vehicleCategories=new Dictionary<string,string>(CI);var ideTextures=new Dictionary<string,string>(CI);var parents=new Dictionary<string,string>(CI);var police=new HashSet<string>(CI);var upgrades=new HashSet<string>(CI);var displayNames=new Dictionary<string,string>(CI);if(!string.IsNullOrEmpty(gameRoot)){try{string peds=Path.Combine(gameRoot,"data","peds.ide");if(File.Exists(peds))foreach(var line in File.ReadLines(peds)){var fields=line.Split(',').Select(v=>v.Trim()).ToArray();if(fields.Length>3&&CI.Equals(fields[3],"COP"))police.Add(fields[1]);}}catch(IOException){}catch(UnauthorizedAccessException){}try{string vehicles=Path.Combine(gameRoot,"data","vehicles.ide");if(File.Exists(vehicles))foreach(var m in GtaArchive.ParseIde(File.ReadLines(vehicles),false)){token.ThrowIfCancellationRequested();vehicleCategories[m.Name]=m.Category;if(!string.IsNullOrEmpty(m.DisplayName))displayNames[m.Name]=m.DisplayName;}}catch(IOException){}catch(UnauthorizedAccessException){}try{string ide=Path.Combine(gameRoot,"data","maps","veh_mods","veh_mods.ide");if(File.Exists(ide))foreach(var m in GtaArchive.ParseIde(File.ReadLines(ide),false)){token.ThrowIfCancellationRequested();upgrades.Add(m.Name);}}catch(IOException){}catch(UnauthorizedAccessException){}}
   if(!string.IsNullOrEmpty(gameRoot)){try{string directory=Path.Combine(gameRoot,"data");if(Directory.Exists(directory))foreach(var ide in Directory.EnumerateFiles(directory,"*.ide",SearchOption.AllDirectories)){foreach(var m in GtaArchive.ParseIde(File.ReadLines(ide),false))if(!string.IsNullOrEmpty(m.Texture))ideTextures[m.Name]=m.Texture;bool txdp=false;foreach(var rawLine in File.ReadLines(ide)){token.ThrowIfCancellationRequested();string line=rawLine.Split('#')[0].Trim();if(CI.Equals(line,"txdp")){txdp=true;continue;}if(CI.Equals(line,"end")){txdp=false;continue;}if(!txdp)continue;var columns=line.Split(',').Select(x=>x.Trim()).ToArray();if(columns.Length>=2&&GtaArchive.SafeName(columns[0])&&GtaArchive.SafeName(columns[1]))parents[columns[0]]=columns[1];}}}catch(IOException){}catch(UnauthorizedAccessException){}}
   var clothing=PlayerClothingCatalog.Read(gameRoot,token);var archiveTxds=new LocalImgTxdCatalog(gameRoot,txdCache,token);
   var output=new Dictionary<string,ModelEntry>(CI);
   var sharedVehicle=new List<string>();foreach(var raw in rootList.Where(Directory.Exists)){string manifestPath=Path.Combine(raw,"Asset associations.tsv");if(!File.Exists(manifestPath))continue;try{foreach(var line in File.ReadLines(manifestPath)){token.ThrowIfCancellationRequested();var row=line.Split('\t');if(row.Length>=6&&row[0]=="TXD"&&new[]{"vehicle","vehicles","vehiclegeneric"}.Contains(row[4],CI)){var candidate=SafePath(Path.GetFullPath(raw),row[5]);if(candidate!=null&&ArchiveIO.Exists(candidate)&&!sharedVehicle.Contains(candidate,CI))sharedVehicle.Add(candidate);}}}catch(IOException){}catch(UnauthorizedAccessException){}}

   foreach(var raw in roots.Where(Directory.Exists).Distinct(CI)){
    token.ThrowIfCancellationRequested();string root=Path.GetFullPath(raw);var txds=new Dictionary<string,List<string>>(CI);var playerTxds=new HashSet<string>(CI);var playerPaths=new Dictionary<string,string>(CI);var manifest=new Dictionary<string,ModelEntry>(CI);
    var lod=new HashSet<string>(CI);foreach(var sidecar in new[]{"LOD models.txt","LOD streaming models.txt"})try{string source=Path.Combine(root,sidecar);if(File.Exists(source))foreach(var line in File.ReadLines(source)){token.ThrowIfCancellationRequested();lod.Add(Path.GetFileNameWithoutExtension(line.Trim()));}}catch(IOException){}catch(UnauthorizedAccessException){}
    string file=Path.Combine(root,"Asset associations.tsv");
    bool generated=File.Exists(file);
    if(generated)try{
     foreach(var line in File.ReadLines(file)){token.ThrowIfCancellationRequested();var row=line.Split('\t');if(row.Length<6)continue;string path=SafePath(root,row[5]);if(path==null)continue;
      if(row[0]=="TXD"){if(!txds.TryGetValue(row[4],out var list))txds[row[4]]=list=new List<string>();list.Add(path);if(CI.Equals(row[1],"player.img")&&CI.Equals(row[3],"Skins")){playerTxds.Add(row[4]);playerPaths[row[4]]=path;}}
      else if(row[0]=="DFF")manifest[path]=new ModelEntry{Path=path,Category=row[3],Dictionary=row[4],PlayerPart=CI.Equals(row[1],"player.img")};
     }
    }catch(IOException){}catch(UnauthorizedAccessException){}
    bool mounted=ArchiveIO.IsMounted(root);bool fullMount=mounted&&Directory.Exists(ArchiveBrowseCache.Source(root)??"");var pending=new Stack<string>();pending.Push(root);
    while(pending.Count>0){token.ThrowIfCancellationRequested();string dir=pending.Pop();
     try{
      foreach(var p in (mounted?ArchiveIO.Models(root):Directory.EnumerateFiles(dir,"*.dff"))){token.ThrowIfCancellationRequested();if(!Path.GetExtension(p).Equals(".dff",StringComparison.OrdinalIgnoreCase))continue;
       if(!manifest.TryGetValue(p,out var entry)){var parent=Directory.GetParent(p);string cat=parent?.Name??"Models";if(cat.Equals("Models",StringComparison.OrdinalIgnoreCase))cat=parent.Parent?.Name??"Models";entry=new ModelEntry{Path=p,Category=cat,Dictionary=""};}
       if(!entry.PlayerPart&&vehicleCategories.TryGetValue(entry.Name,out var vehicleCategory))entry.Category=vehicleCategory;if(upgrades.Contains(entry.Name))entry.Category="Vehicles/Upgrade parts";
       if(!entry.PlayerPart&&string.IsNullOrEmpty(entry.Dictionary)&&ideTextures.TryGetValue(entry.Name,out var ideTexture))entry.Dictionary=ideTexture;
       var dictionaries=new List<string>();var folders=new List<string>();var local=Path.GetDirectoryName(p);
       void AddTxd(string path){if(path==null||!ArchiveIO.Exists(path)||dictionaries.Contains(path,CI))return;dictionaries.Add(path);var parent=Directory.GetParent(path);if(parent?.Parent!=null&&CI.Equals(parent.Name,"Texture dictionaries")){string folder=Path.Combine(parent.Parent.FullName,"Textures",Path.GetFileNameWithoutExtension(path));if(ArchiveIO.HasFolder(folder)&&!folders.Contains(folder,CI))folders.Add(folder);}}
       void AddName(string name){if(string.IsNullOrEmpty(name)||!GtaArchive.SafeName(name))return;
        if(entry.PlayerPart){if(playerPaths.TryGetValue(name,out var playerPath)&&ArchiveIO.Exists(playerPath)){AddTxd(playerPath);return;}if(!fullMount)AddTxd(archiveTxds.Resolve(name,true));return;}
        if(txds.TryGetValue(name,out var options)){string expected=Path.Combine(root,entry.Category.Replace('/',Path.DirectorySeparatorChar),"Texture dictionaries");var best=options.FirstOrDefault(x=>CI.Equals(Path.GetDirectoryName(x),expected)&&ArchiveIO.Exists(x))??options.FirstOrDefault(ArchiveIO.Exists);if(best!=null){AddTxd(best);return;}}
        if(!mounted)foreach(var folder in new[]{local,Path.Combine(local,"Texture dictionaries"),Path.Combine(Path.GetDirectoryName(local)??local,"Texture dictionaries")}){string candidate=Path.Combine(folder,name+".txd");if(ArchiveIO.Exists(candidate)){AddTxd(candidate);return;}}
        if(!fullMount&&(dictionaries.Count==0||!CI.Equals(name,entry.Name)))AddTxd(archiveTxds.Resolve(name,false));
       }
       if(entry.PlayerPart){
        string normalName=entry.Name.StartsWith("cs_",StringComparison.OrdinalIgnoreCase)?entry.Name.Substring(3):entry.Name;
        if(clothing.TryGetValue(normalName,out var variants))foreach(var variant in variants)AddName(variant);
        if(dictionaries.Count==0)AddName(entry.Name);
        if(dictionaries.Count==0&&!CI.Equals(normalName,entry.Name))AddName(normalName);
        if(dictionaries.Count==0&&playerTxds.Contains(entry.Dictionary??""))AddName(entry.Dictionary);
       }else{if(!generated)AddTxd(Path.ChangeExtension(p,".txd"));if(entry.Category.StartsWith("Vehicles",StringComparison.OrdinalIgnoreCase))AddName(entry.Name);AddName(entry.Dictionary);if(dictionaries.Count==0)AddName(entry.Name);if(dictionaries.Count==0&&!mounted)AddTxd(Path.ChangeExtension(p,".txd"));}
       var visited=new HashSet<string>(CI);string inherited=entry.Dictionary;while(!string.IsNullOrEmpty(inherited)&&visited.Add(inherited)&&parents.TryGetValue(inherited,out var parentName)){AddName(parentName);inherited=parentName;}
       if(entry.Category.StartsWith("Vehicles",StringComparison.OrdinalIgnoreCase)){AddName("vehicle");AddName("vehicles");AddName("vehiclegeneric");foreach(var shared in sharedVehicle)AddTxd(shared);if(!string.IsNullOrEmpty(gameRoot)){AddTxd(Path.Combine(gameRoot,"models","generic","vehicle.txd"));AddTxd(Path.Combine(gameRoot,"models","generic","vehicles.txd"));AddTxd(Path.Combine(gameRoot,"models","vehicles.txd"));AddTxd(Path.Combine(gameRoot,"models","generic","vehiclegeneric.txd"));}}
       entry.TxdPath=dictionaries.FirstOrDefault();entry.TextureFolder=folders.FirstOrDefault();
       if(!generated){foreach(string folder in new[]{Path.Combine(local,"Textures",entry.Name),Path.Combine(local,entry.Name),local})if(ArchiveIO.HasFolder(folder)&&!folders.Contains(folder,CI))folders.Add(folder);}
       entry.TextureFolders=folders.ToArray();entry.TextureDictionaries=dictionaries.ToArray();entry.Police=police.Contains(entry.Name);
       if(upgrades.Contains(entry.Name)||entry.Category.IndexOf("vehicle upgrade",StringComparison.OrdinalIgnoreCase)>=0||entry.Category.IndexOf("veh_mods",StringComparison.OrdinalIgnoreCase)>=0)entry.Category="Vehicles/Upgrade parts";
       ArchiveIO.Stat(p,out entry.SourceSize,out entry.SourceTicks);
       if(entry.Category=="Uncategorized"||entry.Category=="Models"){bool reused=previous!=null&&previous.TryGetValue(p,out var priorEntry)&&priorEntry.SourceSize==entry.SourceSize&&priorEntry.SourceTicks==entry.SourceTicks&&(priorEntry.Category=="Skins"||priorEntry.Category==entry.Category);if(reused){entry.Category=previous[p].Category;}else if(!mounted&&DffReader.HasCharacterSkin(p,token))entry.Category="Skins";}
       if(displayNames.TryGetValue(entry.Name,out var display))entry.DisplayName=display;entry.KnownLod=lod.Contains(entry.Name);
       if(output.TryGetValue(p,out var prior)){entry.KnownLod|=prior.KnownLod;if(manifest.ContainsKey(p))output[p]=entry;else prior.KnownLod|=entry.KnownLod;}else output[p]=entry;
      }
      if(!mounted)foreach(var child in Directory.EnumerateDirectories(dir)){token.ThrowIfCancellationRequested();if((File.GetAttributes(child)&FileAttributes.ReparsePoint)==0&&(!generated||(!CI.Equals(Path.GetFileName(child),"Textures")&&!CI.Equals(Path.GetFileName(child),"Texture dictionaries"))))pending.Push(child);}
     }catch(IOException){}catch(UnauthorizedAccessException){}
    }
   }
   return output.Values.OrderBy(x=>x.Name,CI).ThenBy(x=>x.Path,CI).ToList();
  }
 }
}
