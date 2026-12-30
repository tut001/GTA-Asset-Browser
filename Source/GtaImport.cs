using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Diagnostics;
using Microsoft.Win32;
namespace ThorAssetLibrary {
 sealed class GtaImportResult {public int Models,Dictionaries,Textures,Warnings; public bool TrialLimit;}
 static class GtaImport {
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  public static bool ValidRoot(string root)=>!string.IsNullOrEmpty(root)&&Directory.Exists(root)&&File.Exists(Path.Combine(root,"models","gta3.img"));
  public static string DetectRoot(string last){
   var candidates=new List<string>{last};string pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
   candidates.Add(Path.Combine(pf,"Rockstar Games","GTA San Andreas"));candidates.Add(Path.Combine(pf,"Steam","steamapps","common","Grand Theft Auto San Andreas"));
   foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})foreach(var key in new[]{@"SOFTWARE\Rockstar Games\GTA San Andreas\Installation",@"SOFTWARE\WOW6432Node\Rockstar Games\GTA San Andreas\Installation",@"SOFTWARE\Valve\Steam",@"SOFTWARE\WOW6432Node\Valve\Steam"}){
    try{using(var r=hive.OpenSubKey(key)){if(r==null)continue;foreach(var n in new[]{"ExePath","InstallFolder","InstallPath","SteamPath"}){var val=r.GetValue(n) as string;if(string.IsNullOrEmpty(val))continue;candidates.Add(File.Exists(val)?Path.GetDirectoryName(val):val);candidates.Add(Path.Combine(val,"steamapps","common","Grand Theft Auto San Andreas"));}}}catch{}
   }
   return candidates.FirstOrDefault(ValidRoot);
  }
  internal static string SafeLocal(string root,string relative){
   try{relative=relative.Trim().Trim('"').Replace('\\',Path.DirectorySeparatorChar).Replace('/',Path.DirectorySeparatorChar);
    if(Path.IsPathRooted(relative))return null;string path=Path.GetFullPath(Path.Combine(root,relative));return path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)?path:null;
   }catch{return null;}
  }
  internal static string Unique(string file){if(!File.Exists(file)&&!Directory.Exists(file))return file;string d=Path.GetDirectoryName(file),n=Path.GetFileNameWithoutExtension(file),e=Path.GetExtension(file);for(int i=2;;i++){string p=Path.Combine(d,n+"_"+i+e);if(!File.Exists(p)&&!Directory.Exists(p))return p;}}
  public static string NewOutput(string parent,bool full=false,string archive=null){string name=archive==null?(full?"GTA SA Assets":"GTA SA Assets - Test"):GtaArchive.SafePart(Path.GetFileNameWithoutExtension(archive))+" Assets";string root=Path.Combine(parent,name);for(int i=2;Directory.Exists(root)||File.Exists(root);i++)root=Path.Combine(parent,name+" "+i);return root;}
  internal static string OutPath(string dest,string category,string type,string sub=null){string p=Path.Combine(dest,category.Replace('/',Path.DirectorySeparatorChar),type);if(sub!=null)p=Path.Combine(p,GtaArchive.SafePart(sub));Directory.CreateDirectory(p);return p;}
  static bool InteriorPath(string path)=>path.IndexOf("interior",StringComparison.OrdinalIgnoreCase)>=0||Path.GetFileNameWithoutExtension(path).StartsWith("int_",StringComparison.OrdinalIgnoreCase);
  static string Field(string s)=>s.Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
  sealed class Archive {public string File;public List<ImgEntry> Entries;}
  static void WriteRaw(string file,byte[] buffer,int length){using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,64*1024)){f.Write(buffer,0,length);}}
  public static GtaImportResult Generate(string root,string dest,CancellationToken token,Action<string,int,int> progress,Action<CancellationToken> pressure=null,bool full=false,bool external=false,bool mount=false){
   root=Path.GetFullPath(root);dest=Path.GetFullPath(dest);string externalImg=external?root:null;
   if(external){if(!File.Exists(externalImg)||!Path.GetExtension(externalImg).Equals(".img",StringComparison.OrdinalIgnoreCase))throw new IOException("Select a GTA SA IMG archive.");root=Path.GetDirectoryName(externalImg);}
   else if(!ValidRoot(root))throw new IOException("The selected directory does not contain models\\gta3.img.");
   if(Directory.Exists(dest)||File.Exists(dest))throw new IOException("Output folder must be new.");
   if(!external&&(dest.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||string.Equals(dest,root,StringComparison.OrdinalIgnoreCase)))throw new IOException("Output must be outside the game folder.");
   Directory.CreateDirectory(dest);var catalog=mount?new ArchiveIO.Builder(dest):null;var report=new GtaImportResult();var budget=new ExtractionBudget(token,false,full);var wall=Stopwatch.StartNew();int total=0;long meta=0,read=0,rawTime=0,pace=0,pressureTime=0;var uiClock=Stopwatch.StartNew();
   Func<long,bool> reserve=bytes=>{var timer=Stopwatch.StartNew();try{pressure?.Invoke(token);}finally{pressureTime+=timer.ElapsedMilliseconds;}timer.Restart();bool allowed=budget.Reserve(bytes);pace+=timer.ElapsedMilliseconds;if(!allowed)return false;if(!full&&(uiClock.ElapsedMilliseconds>=250||budget.Exhausted)){uiClock.Restart();progress("Stage 1 · IMG files · "+budget.Count.ToString("N0")+(full?"":" / "+budget.Limit),budget.Count,budget.Limit);}return true;};
   try{
   using(var warnings=new StreamWriter(Path.Combine(dest,"Import warnings.txt"),false,Encoding.UTF8))
   using(var manifest=new StreamWriter(Path.Combine(dest,"Asset associations.tsv"),false,Encoding.UTF8)){
    Action<string> warn=s=>{report.Warnings++;warnings.WriteLine(s);};
    manifest.WriteLine("Type\tArchive\tAsset\tCategory\tTexture dictionary\tRelative extracted path");
    progress("Stage 1 · Reading GTA metadata…",0,0);
    var ideFiles=new HashSet<string>(CI);var iplFiles=new HashSet<string>(CI);var imgs=new HashSet<string>(CI);
    if(external)imgs.Add(externalImg);else foreach(var rel in new[]{"models/gta3.img","models/gta_int.img","models/player.img"}){var f=SafeLocal(root,rel);if(f!=null&&File.Exists(f))imgs.Add(f);}
    var datFiles=new[]{Path.Combine(root,"data","gta.dat"),Path.Combine(root,"data","default.dat")};
    if(!external)foreach(var dat in datFiles)if(File.Exists(dat))foreach(var raw in File.ReadLines(dat)){
     token.ThrowIfCancellationRequested();string line=raw.Split('#')[0].Trim();int space=line.IndexOfAny(new[]{' ','\t'});if(space<0)continue;string tag=line.Substring(0,space).ToUpperInvariant(),path=SafeLocal(root,line.Substring(space+1));if(path==null||!File.Exists(path))continue;
     if(tag=="IDE")ideFiles.Add(path);else if(tag=="IPL")iplFiles.Add(path);else if(tag=="IMG"&&Path.GetExtension(path).Equals(".img",StringComparison.OrdinalIgnoreCase))imgs.Add(path);
    }
    string metadataRoot=external?Directory.GetParent(root)?.FullName:root;string data=Path.Combine(metadataRoot??root,"data");if((!external||ValidRoot(metadataRoot))&&Directory.Exists(data))try{foreach(var f in Directory.EnumerateFiles(data,"*.ide",SearchOption.AllDirectories))ideFiles.Add(f);}catch(Exception e) when(e is InvalidDataException||e is IOException||e is UnauthorizedAccessException){warn(e.Message);}
    var modelInfo=new Dictionary<string,GtaArchive.ModelInfo>(CI);
    foreach(var ide in ideFiles){if(budget.Exhausted){report.TrialLimit=true;return report;}token.ThrowIfCancellationRequested();try{foreach(var info in GtaArchive.ParseIde(File.ReadLines(ide),InteriorPath(ide))){if(Path.GetFileName(ide).Equals("veh_mods.ide",StringComparison.OrdinalIgnoreCase))info.Category="Vehicles/Upgrade parts";modelInfo[info.Name]=info;}}catch(Exception e) when(e is InvalidDataException||e is IOException||e is UnauthorizedAccessException){warn(ide+": "+e.Message);}}
    // Text IPL instance interior IDs can refine unambiguous world-model associations.
    var inside=new HashSet<string>(CI);var outside=new HashSet<string>(CI);
    foreach(var ipl in iplFiles){if(budget.Exhausted){report.TrialLimit=true;return report;}token.ThrowIfCancellationRequested();try{
      using(var f=File.OpenRead(ipl)){if(f.Length>64*1024*1024)continue;byte[] first=new byte[4];f.Read(first,0,4);if(Encoding.ASCII.GetString(first)=="bnry"||first.Any(x=>x==0))continue;}
      bool inst=false;foreach(var raw in File.ReadLines(ipl)){token.ThrowIfCancellationRequested();var line=raw.Split('#')[0].Trim();if(line.Equals("inst",StringComparison.OrdinalIgnoreCase)){inst=true;continue;}if(line.Equals("end",StringComparison.OrdinalIgnoreCase)){inst=false;continue;}if(!inst)continue;var fields=line.Split(',');int id,interior;if(fields.Length>=3&&int.TryParse(fields[0],out id)&&int.TryParse(fields[2],out interior)){if(interior==0)outside.Add(fields[1].Trim());else inside.Add(fields[1].Trim());}}
     }catch(Exception e) when(e is InvalidDataException||e is IOException||e is UnauthorizedAccessException){warn(ipl+": "+e.Message);}}
    if(full&&!external)try{GtaLodContext.SaveIplModels(dest,iplFiles,token,root);}catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){warn("LOD metadata: "+e.Message);}
    foreach(var m in modelInfo.Values)if(m.Category=="World models"&&inside.Contains(m.Name)&&!outside.Contains(m.Name))m.Category="Interior models";
    var archives=new List<Archive>();foreach(var img in imgs){if(budget.Exhausted){report.TrialLimit=true;return report;}token.ThrowIfCancellationRequested();try{using(var f=File.OpenRead(img)){var entries=GtaArchive.ReadDirectory(f).Where(e=>e.Name.EndsWith(".dff",StringComparison.OrdinalIgnoreCase)||e.Name.EndsWith(".txd",StringComparison.OrdinalIgnoreCase)).ToList();archives.Add(new Archive{File=img,Entries=entries});}}catch(Exception e) when(e is InvalidDataException||e is IOException||e is UnauthorizedAccessException){warn(img+": "+e.Message);}}
    if(archives.Count==0||external&&archives.All(a=>a.Entries.Count==0))throw new IOException("No supported DFF/TXD entries were found in a GTA SA VER2 IMG archive.");
    var txdCategories=new Dictionary<string,HashSet<string>>(CI);
    foreach(var m in modelInfo.Values){HashSet<string> set;if(!txdCategories.TryGetValue(m.Texture,out set))txdCategories[m.Texture]=set=new HashSet<string>(CI);set.Add(m.Category);}
    meta=wall.ElapsedMilliseconds;total=full?archives.Sum(a=>a.Entries.Count):budget.Limit;int processed=0;var clock=System.Diagnostics.Stopwatch.StartNew();byte[] buffer=null;
    foreach(var archive in archives){
     string archiveName=Path.GetFileName(archive.File);bool interior=archiveName.Equals("gta_int.img",StringComparison.OrdinalIgnoreCase),player=archiveName.Equals("player.img",StringComparison.OrdinalIgnoreCase);
     // Select a small mix, from early disk offsets, rather than dumping a whole archive.
     var sample=full?archive.Entries.OrderBy(x=>x.Offset).ToArray():archive.Entries.Where(x=>x.Name.EndsWith(".txd",StringComparison.OrdinalIgnoreCase)).OrderBy(x=>x.Offset).Take(ExtractionBudget.RawFiles/2).Concat(archive.Entries.Where(x=>x.Name.EndsWith(".dff",StringComparison.OrdinalIgnoreCase)).OrderBy(x=>x.Offset).Take(ExtractionBudget.RawFiles/2)).OrderBy(x=>x.Offset).ToArray();
     progress((mount?"Reading IMG catalog · ":"Extracting IMG · ")+archiveName,processed,total);
     var sourceInfo=new FileInfo(archive.File);long sourceLength=sourceInfo.Length,sourceTicks=sourceInfo.LastWriteTimeUtc.Ticks;
     using(var f=new FileStream(archive.File,FileMode.Open,FileAccess.Read,FileShare.Read,64*1024))foreach(var e in sample){
      processed++;
      token.ThrowIfCancellationRequested();if(budget.Exhausted){report.TrialLimit=true;return report;}try{
       string name=Path.GetFileNameWithoutExtension(e.Name);if(e.Size>(full?128L:8L)*1024*1024){warn(e.Name+": skipped entry above size limit");continue;}var stage=Stopwatch.StartNew();int dataLength=mount&&e.Name.EndsWith(".dff",StringComparison.OrdinalIgnoreCase)?0:GtaArchive.ReadEntryInto(f,e,token,ref buffer);read+=stage.ElapsedMilliseconds;GtaArchive.ModelInfo info;
       string fallback=interior?"Interior models":player?"Skins":"Uncategorized";
       if(e.Name.EndsWith(".dff",StringComparison.OrdinalIgnoreCase)){
        modelInfo.TryGetValue(name,out info);string cat=info==null?fallback:info.Category;if(interior&&cat=="World models")cat="Interior models";
        if(!mount&&!reserve(dataLength)){report.TrialLimit=true;return report;}string file=mount?catalog.Unique(cat,"Models",GtaArchive.SafePart(e.Name)):Unique(Path.Combine(OutPath(dest,cat,"Models"),GtaArchive.SafePart(e.Name)));stage.Restart();if(mount)catalog.Raw(file,archive.File,e,sourceLength,sourceTicks);else WriteRaw(file,buffer,dataLength);rawTime+=stage.ElapsedMilliseconds;report.Models++;
        manifest.WriteLine(string.Join("\t",new[]{"DFF",Field(archiveName),Field(e.Name),cat,info==null?"":Field(info.Texture),Field(file.Substring(dest.Length+1))}));
       }else{
        HashSet<string> cats;if(!txdCategories.TryGetValue(name,out cats))cats=new HashSet<string>(CI){fallback};else cats=new HashSet<string>(cats,CI);
        if(interior&&cats.Remove("World models"))cats.Add("Interior models");if(player)cats.Add("Skins");
        var textures=mount?GtaTxd.Inventory(buffer,dataLength,token):null;
        foreach(var cat in cats.OrderBy(x=>x,CI)){if(!mount&&!reserve(dataLength)){report.TrialLimit=true;return report;}string raw=mount?catalog.Unique(cat,"Texture dictionaries",GtaArchive.SafePart(e.Name)):Unique(Path.Combine(OutPath(dest,cat,"Texture dictionaries"),GtaArchive.SafePart(e.Name)));stage.Restart();if(mount){catalog.Raw(raw,archive.File,e,sourceLength,sourceTicks);report.Textures+=catalog.Textures(cat,Path.GetFileNameWithoutExtension(raw),archive.File,e,sourceLength,sourceTicks,textures);}else WriteRaw(raw,buffer,dataLength);rawTime+=stage.ElapsedMilliseconds;report.Dictionaries++;
         manifest.WriteLine(string.Join("\t",new[]{"TXD",Field(archiveName),Field(e.Name),cat,Field(name),Field(raw.Substring(dest.Length+1))}));
        }
       }
      }catch(OperationCanceledException){throw;}catch(Exception ex) when(ex is InvalidDataException||ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException||ex is System.Runtime.InteropServices.ExternalException||ex is IndexOutOfRangeException||ex is OverflowException){warn(archiveName+"/"+e.Name+": "+ex.Message);}
      if(clock.ElapsedMilliseconds>=750||budget.Exhausted){clock.Restart();progress((mount?"Reading IMG catalog · ":"Extracting IMG · ")+archiveName,processed,total);}
     }
    }
   }
   if(mount){token.ThrowIfCancellationRequested();catalog.Finish();progress("IMG catalog ready",total,total);}
   return report;
   }finally{
    try{File.WriteAllLines(Path.Combine(dest,"Import timings.txt"),new[]{
     mount?"Direct IMG catalog: header inventory only":"GTA extraction stage 1: raw files only"+(full?" (full extraction)":" (bounded test)"),
     "Total wall time (ms): "+wall.ElapsedMilliseconds,
     "Archive directory / game metadata (ms): "+meta,
     "IMG payload reads (ms): "+read,
     "Raw DFF/TXD writes (ms): "+rawTime,
     "TXD texture decoding: not performed",
     "PNG encoding and writes: not performed",
     "Intentional pacing (ms): "+pace,
     "System pressure checks and waits (ms): "+pressureTime,
     "Asset write attempts: "+budget.Count,
     "Raw bytes reserved: "+budget.EstimatedBytes,
     "Read order: ascending IMG offsets; reusable entry buffer",
     mount?"Direct catalog: no asset writes or pacing":full?"Full mode: pause "+ExtractionBudget.FullPauseMs+" ms per "+ExtractionBudget.FullRawBatch+" writes":"Max files: "+budget.Limit+" | interval (ms): "+budget.IntervalMs,
     full?"No cumulative file, byte or time cap; safety monitoring active":"Byte budget: "+ExtractionBudget.MaxEstimatedBytes+" | time budget (s): "+ExtractionBudget.TrialSeconds,
     "DFF: "+report.Models+" | TXD: "+report.Dictionaries+" | PNG: "+report.Textures+" | Warnings: "+report.Warnings,
     "Timings include blocking I/O; antivirus background time is not measured separately."
    });}catch{}
   }
  }
 }
}
