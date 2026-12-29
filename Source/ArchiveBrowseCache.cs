using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 // Cache-backed source browsing. A completed cache is reused only for the same
 // canonical source and fingerprint. The source is never edited.
 internal static class ArchiveBrowseCache {
  const string Marker=".archive-source-v1";
  static string Canonical(string source)=>Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
  internal static string Fingerprint(string source,bool external,CancellationToken token){
   source=Canonical(source);var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   if(external)paths.Add(source);
   else{
    foreach(var rel in new[]{"models/gta3.img","models/gta_int.img","models/player.img","data/gta.dat","data/default.dat"}){
     var full=GtaImport.SafeLocal(source,rel);if(full!=null&&File.Exists(full))paths.Add(full);
    }
    foreach(var dat in paths.Where(p=>p.EndsWith(".dat",StringComparison.OrdinalIgnoreCase)).ToArray())foreach(var raw in File.ReadLines(dat)){
     token.ThrowIfCancellationRequested();string line=raw.Split('#')[0].Trim();int space=line.IndexOfAny(new[]{' ','\t'});if(space<0)continue;
     string tag=line.Substring(0,space).ToUpperInvariant();if(tag!="IMG"&&tag!="IDE"&&tag!="IPL")continue;
     var path=GtaImport.SafeLocal(source,line.Substring(space+1));if(path!=null&&File.Exists(path))paths.Add(path);
    }
    string data=Path.Combine(source,"data");if(Directory.Exists(data))foreach(var f in Directory.EnumerateFiles(data,"*.ide",SearchOption.AllDirectories))paths.Add(f);
   }
   var sb=new StringBuilder();sb.AppendLine(source.ToUpperInvariant());
   foreach(var path in paths.OrderBy(p=>p,StringComparer.OrdinalIgnoreCase)){token.ThrowIfCancellationRequested();var info=new FileInfo(path);sb.Append(path.ToUpperInvariant()).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).AppendLine();}
   using(var sha=AssetFingerprint.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-","").ToLowerInvariant();
  }
  static string Label(string source,bool external)=>GtaArchive.SafePart(external?Path.GetFileName(source):Path.GetFileName(Canonical(source)));
  internal static string NewCache(string parent,string source,bool external){
   string name=Label(source,external),root=Path.Combine(parent,name);for(int i=2;Directory.Exists(root)||File.Exists(root);i++)root=Path.Combine(parent,name+" ("+i+")");return root;
  }
  internal static string Find(string parent,string source,string stamp,bool external){
   if(!Directory.Exists(parent))return null;
   string expected=Canonical(source)+"\n"+stamp+"\n"+(external?"IMG":"GTA");
   foreach(var dir in Directory.EnumerateDirectories(parent)){
    try{if(File.Exists(Path.Combine(dir,Marker))&&(ArchiveIO.IsCatalog(dir)||GtaPngTest.ValidSource(dir))&&File.ReadAllText(Path.Combine(dir,Marker))==expected)return dir;}
    catch(IOException){}catch(UnauthorizedAccessException){}
   }
   return null;
  }
  internal static void Complete(string dest,string source,string stamp,bool external){
   string marker=Path.Combine(dest,Marker);File.WriteAllText(marker+".tmp",Canonical(source)+"\n"+stamp+"\n"+(external?"IMG":"GTA"));File.Move(marker+".tmp",marker);
  }
  internal static string Source(string dir){
   try{var lines=File.ReadAllLines(Path.Combine(dir,Marker));return lines.Length==3?lines[0]:null;}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
  }
 }
}
