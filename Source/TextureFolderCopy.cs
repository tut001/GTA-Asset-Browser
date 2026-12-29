using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
namespace ThorAssetLibrary {
 internal sealed class TextureCopyReport {
  public int Copied,Skipped,Renamed;
  public readonly List<string> Errors=new List<string>();
 }
 internal static class TextureFolderCopy {
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  static bool SamePath(string a,string b)=>CI.Equals(Path.GetFullPath(a),Path.GetFullPath(b));
  internal static bool HasConflicts(IEnumerable<string> paths,string dest){
   var seen=new HashSet<string>(CI);
   foreach(var source in paths){
    var name=Path.GetFileName(source);var target=Path.Combine(dest,name);
    if(!seen.Add(name)||File.Exists(target)||Directory.Exists(target))return true;
   }
   return false;
  }
  internal static TextureCopyReport Copy(IEnumerable<string> paths,string dest,bool keepBoth){
   if(!Directory.Exists(dest))throw new DirectoryNotFoundException(dest);
   var report=new TextureCopyReport();
   foreach(var source in paths.Distinct(CI)){
    try{
     string name=Path.GetFileName(source),target=Path.Combine(dest,name);bool renamed=false;
     // Selecting files already in the destination should not duplicate them.
     if(SamePath(source,target)){report.Skipped++;continue;}
     if(!ArchiveIO.Exists(source))throw new FileNotFoundException("Missing texture.",source);
     if(File.Exists(target)||Directory.Exists(target)){
      if(!keepBoth){report.Skipped++;continue;}
      string stem=Path.GetFileNameWithoutExtension(name),ext=Path.GetExtension(name);
      int n=2;do{target=Path.Combine(dest,stem+"_"+n+ext);n++;}while(File.Exists(target)||Directory.Exists(target));renamed=true;
     }
     // Never overwrite, even if another program creates a file after our check.
     ArchiveIO.Copy(source,target,false);report.Copied++;if(renamed)report.Renamed++;
    }catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is NotSupportedException){report.Errors.Add(Path.GetFileName(source)+": "+e.Message);}
   }
   return report;
  }
 }
}
