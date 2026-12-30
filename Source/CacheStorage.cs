using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class CacheUsage {
  internal long TextureThumbs,ModelThumbs,ArchiveCatalogs,LegacyArchives,OtherCache,ApplicationData,AIData,Total;
  internal readonly Dictionary<string,long> Folders=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
  internal long CacheBytes=>TextureThumbs+ModelThumbs+ArchiveCatalogs+LegacyArchives+OtherCache;
 }
 internal static class CacheStorage {
  internal const string ModelThumbVersion="Model thumbnails v35";
  internal const long TextureBudget=128L*1024*1024,ModelBudget=64L*1024*1024;
  static readonly object pruneGate=new object();
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  internal static string Format(long bytes)=>bytes>=1000000000? (bytes/1000000000.0).ToString("0.00",CultureInfo.CurrentCulture)+" GB":bytes>=1000000?(bytes/1000000.0).ToString("0",CultureInfo.CurrentCulture)+" MB":(bytes/1000.0).ToString("0",CultureInfo.CurrentCulture)+" KB";
  static IEnumerable<DirectoryInfo> Children(DirectoryInfo dir){try{if(!dir.Exists||(dir.Attributes&FileAttributes.ReparsePoint)!=0)return new DirectoryInfo[0];return dir.GetDirectories().Where(d=>(d.Attributes&FileAttributes.ReparsePoint)==0).ToArray();}catch(IOException){}catch(UnauthorizedAccessException){}return new DirectoryInfo[0];}
  static IEnumerable<FileInfo> Files(DirectoryInfo dir){try{if(!dir.Exists||(dir.Attributes&FileAttributes.ReparsePoint)!=0)return new FileInfo[0];return dir.GetFiles().Where(f=>(f.Attributes&FileAttributes.ReparsePoint)==0).ToArray();}catch(IOException){}catch(UnauthorizedAccessException){}return new FileInfo[0];}
  static long Size(FileInfo file){try{return file.Length;}catch(IOException){}catch(UnauthorizedAccessException){}return 0;}
  internal static long Measure(string path,CancellationToken token){
   var pending=new Stack<DirectoryInfo>();var root=new DirectoryInfo(path);
   if(!root.Exists||(root.Attributes&FileAttributes.ReparsePoint)!=0)return 0;pending.Push(root);long bytes=0;
   while(pending.Count>0){token.ThrowIfCancellationRequested();var d=pending.Pop();foreach(var f in Files(d))bytes+=Size(f);foreach(var sub in Children(d))pending.Push(sub);}
   return bytes;
  }
  static bool IsModelThumbDir(string name)=>name.StartsWith("Model thumbnails v",StringComparison.OrdinalIgnoreCase)&&int.TryParse(name.Substring("Model thumbnails v".Length),out int n)&&n>=0;
  static IEnumerable<DirectoryInfo> ModelDirs(string root)=>Children(new DirectoryInfo(Path.Combine(root,"Data"))).Where(d=>IsModelThumbDir(d.Name));
  internal static CacheUsage Read(string root,CancellationToken token){
   var result=new CacheUsage();var cache=new DirectoryInfo(Path.Combine(root,"Cache"));var data=new DirectoryInfo(Path.Combine(root,"Data"));
   foreach(var d in Children(cache)){token.ThrowIfCancellationRequested();long bytes=Measure(d.FullName,token);result.Folders[d.Name]=bytes;if(CI.Equals(d.Name,"Texture thumbnails"))result.TextureThumbs+=bytes;else if(CI.Equals(d.Name,"Direct archive catalogs"))result.ArchiveCatalogs+=bytes;else if(CI.Equals(d.Name,"Archive libraries"))result.LegacyArchives+=bytes;else result.OtherCache+=bytes;}
   long loose=Files(cache).Sum(Size);result.OtherCache+=loose;if(loose>0)result.Folders["(loose cache files)"]=loose;
   foreach(var d in Children(data)){token.ThrowIfCancellationRequested();long bytes=Measure(d.FullName,token);if(IsModelThumbDir(d.Name)){result.ModelThumbs+=bytes;result.Folders["Data / "+d.Name]=bytes;}else if(CI.Equals(d.Name,"SmartSearch")||CI.Equals(d.Name,"AdvancedVision"))result.AIData+=bytes;else result.ApplicationData+=bytes;}
   result.ApplicationData+=Files(data).Sum(Size);result.Total=result.CacheBytes+result.ApplicationData+result.AIData;
   // Count remaining portable app files as well (but not external libraries).
   var app=new DirectoryInfo(root);result.Total+=Files(app).Sum(Size);
   foreach(var d in Children(app).Where(d=>!CI.Equals(d.Name,"Cache")&&!CI.Equals(d.Name,"Data")))result.Total+=Measure(d.FullName,token);
   return result;
  }
  static bool CacheImage(FileInfo f)=>CI.Equals(f.Extension,".png");
  internal static long PruneThumbnails(string root,bool clear,CancellationToken token){
   lock(pruneGate){
    long freed=0;
    freed+=Prune(Path.Combine(root,"Cache","Texture thumbnails"),clear?0:TextureBudget,clear?0:10000,token);
    foreach(var d in ModelDirs(root)){bool current=CI.Equals(d.Name,ModelThumbVersion);freed+=Prune(d.FullName,clear||!current?0:ModelBudget,clear||!current?0:5000,token);}
    return freed;
   }
  }
  internal static long Prune(string path,long budget,int maxFiles,CancellationToken token){
   var dir=new DirectoryInfo(path);if(!dir.Exists||(dir.Attributes&FileAttributes.ReparsePoint)!=0||(dir.Parent!=null&&(dir.Parent.Attributes&FileAttributes.ReparsePoint)!=0))return 0;
   long kept=0,freed=0;int count=0;
   foreach(var f in Files(dir).Where(CacheImage).OrderByDescending(f=>f.LastWriteTimeUtc)){
    token.ThrowIfCancellationRequested();long n=Size(f);if(count<maxFiles&&n<=budget-kept){kept+=n;count++;continue;}
    try{f.Delete();freed+=n;}catch(IOException){}catch(UnauthorizedAccessException){}
   }return freed;
  }
  // Old extracts may contain user-edited files. Never remove an archive
  // directory automatically, or one referenced by any registered source.
  static bool SourceAvailable(string path){string source=ArchiveBrowseCache.Source(path);return source!=null&&(File.Exists(source)||Directory.Exists(source))&&!BrowserDefaults.Under(source,path)&&!CI.Equals(source,path);}
  internal static bool IsLegacyArchive(string path)=>CI.Equals(Path.GetFileName(Path.GetDirectoryName(path)),"Archive libraries");
  internal static string[] UnusedCatalogs(string root,IEnumerable<string> protectedPaths){
   var refs=protectedPaths.Where(x=>!string.IsNullOrWhiteSpace(x)).ToArray();
   bool Overlap(string a,string b){try{a=Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);b=Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);return CI.Equals(a,b)||a.StartsWith(b+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||b.StartsWith(a+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}catch{return true;}}
   return new[]{"Direct archive catalogs","Archive libraries"}.SelectMany(name=>Children(new DirectoryInfo(Path.Combine(root,"Cache",name)))).Where(d=>!refs.Any(p=>Overlap(d.FullName,p))&&SourceAvailable(d.FullName)).Select(d=>d.FullName).ToArray();
  }
  internal static long DeleteUnused(string root,IEnumerable<string> chosen,IEnumerable<string> protectedPaths,CancellationToken token){
   var allowed=new HashSet<string>(UnusedCatalogs(root,protectedPaths),CI);long freed=0;
   foreach(string path in chosen.Where(allowed.Contains)){token.ThrowIfCancellationRequested();try{
    var stack=new Stack<DirectoryInfo>();stack.Push(new DirectoryInfo(path));long bytes=0;bool safe=true;
    while(stack.Count>0&&safe){token.ThrowIfCancellationRequested();var d=stack.Pop();if((d.Attributes&FileAttributes.ReparsePoint)!=0){safe=false;break;}foreach(var f in d.GetFiles()){if((f.Attributes&FileAttributes.ReparsePoint)!=0){safe=false;break;}bytes+=Size(f);}foreach(var sub in d.GetDirectories())stack.Push(sub);}
    if(safe){Directory.Delete(path,true);freed+=bytes;}
   }catch(IOException){}catch(UnauthorizedAccessException){}}
   return freed;
  }
 }
}
