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
  // Keep only small catalog metadata outside the disposable Cache directory.
  // Never copy materialized game assets, and never write outside a direct
  // catalog root belonging to this portable app.
  static readonly string[] RecoveryFiles={Marker,"Asset associations.tsv","LOD models.txt","LOD streaming models.txt",ArchiveIO.CatalogName};
  internal static bool IsDirectRoot(string appRoot,string root){
   try{return string.Equals(Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)),Path.GetFullPath(Path.Combine(appRoot,"Cache","Direct archive catalogs")),StringComparison.OrdinalIgnoreCase);}catch{return false;}
  }
  static string RecoveryRoot(string appRoot,string root)=>Path.Combine(appRoot,"Data","Archive catalog recovery",Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)));
  static void CopyMetadata(string source,string target){
   Directory.CreateDirectory(Path.GetDirectoryName(target));string tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{File.Copy(source,tmp);if(File.Exists(target))File.Replace(tmp,target,null);else File.Move(tmp,target);}
   finally{if(File.Exists(tmp))File.Delete(tmp);}
  }
  internal static bool Remember(string appRoot,string root){
   if(!IsDirectRoot(appRoot,root)||!ArchiveIO.IsCatalog(root)||Source(root)==null)return false;
   string backup=RecoveryRoot(appRoot,root);
   bool needsCopy=RecoveryFiles.Any(name=>{var from=new FileInfo(Path.Combine(root,name));var to=new FileInfo(Path.Combine(backup,name));return from.Exists!=to.Exists||from.Exists&&(from.Length!=to.Length||from.LastWriteTimeUtc!=to.LastWriteTimeUtc);});
   if(!needsCopy)return true;
   // Publish marker last, so an interrupted copy cannot be mistaken for a
   // complete backup of a newly imported source.
   string backupMarker=Path.Combine(backup,Marker);if(File.Exists(backupMarker))File.Delete(backupMarker);
   foreach(string name in RecoveryFiles.Where(n=>n!=Marker).Concat(new[]{Marker})){
    string from=Path.Combine(root,name),to=Path.Combine(backup,name);
    if(!File.Exists(from)){if(File.Exists(to))File.Delete(to);continue;}
    var a=new FileInfo(from);var b=new FileInfo(to);
    if(b.Exists&&a.Length==b.Length&&a.LastWriteTimeUtc==b.LastWriteTimeUtc)continue;
    CopyMetadata(from,to);File.SetLastWriteTimeUtc(to,a.LastWriteTimeUtc);
   }return true;
  }
  internal static void TryRemember(string appRoot,string root){try{Remember(appRoot,root);}catch(IOException){}catch(UnauthorizedAccessException){}}
  internal static bool Restore(string appRoot,string root,CancellationToken token){
   if(!IsDirectRoot(appRoot,root)||ArchiveIO.IsCatalog(root))return false;
   string backup=RecoveryRoot(appRoot,root);if(!ArchiveIO.IsCatalog(backup))return false;
   string marker=Path.Combine(backup,Marker);if(!File.Exists(marker))return false;
   var lines=File.ReadAllLines(marker);if(lines.Length!=3||lines[2]!="IMG"&&lines[2]!="GTA")return false;
   string source=lines[0];bool external=lines[2]=="IMG";
   if(external?!File.Exists(source):!GtaImport.ValidRoot(source))return false;
   // Do not silently restore a stale index if the original has changed.
   if(Fingerprint(source,external,token)!=lines[1])return false;
   if(Directory.Exists(root)){
    // A surviving marker for a different source or revision must not be overwritten.
    string existing=Path.Combine(root,Marker);if(File.Exists(existing)&&File.ReadAllText(existing)!=File.ReadAllText(marker))return false;
   }
   foreach(string name in RecoveryFiles){token.ThrowIfCancellationRequested();string from=Path.Combine(backup,name),to=Path.Combine(root,name);if(File.Exists(from)&&!File.Exists(to))CopyMetadata(from,to);}
   return ArchiveIO.IsCatalog(root);
  }
  internal static void Forget(string appRoot,string root){
   if(!IsDirectRoot(appRoot,root))return;string backup=RecoveryRoot(appRoot,root);
   foreach(string name in RecoveryFiles){string file=Path.Combine(backup,name);if(File.Exists(file))File.Delete(file);}
   if(Directory.Exists(backup)&&!Directory.EnumerateFileSystemEntries(backup).Any())Directory.Delete(backup);
  }
  internal static string Source(string dir){
   try{var lines=File.ReadAllLines(Path.Combine(dir,Marker));return lines.Length==3?lines[0]:null;}catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
  }
 }
}
