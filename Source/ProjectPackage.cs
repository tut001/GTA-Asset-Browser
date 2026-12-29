using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class ProjectExportReport {
  internal string Folder;internal int Textures,Models,Txds,Missing,Conflicts;
  internal readonly List<string> Errors=new List<string>();
 }
 internal static class ProjectPackage {
  internal static ProjectExportReport Export(string name,IEnumerable<ProjectMember> members,IEnumerable<ModelEntry> catalog,string destination,CancellationToken token,Action<int,int> progress){
   if(!Directory.Exists(destination))throw new DirectoryNotFoundException(destination);
   var rows=members.GroupBy(m=>m.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToArray();
   var byPath=catalog.GroupBy(m=>m.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
   var root=WorkbenchRules.AvailablePath(destination,GtaArchive.SafePart(name));Directory.CreateDirectory(root);
   var report=new ProjectExportReport{Folder=root};string texDir=Path.Combine(root,"Textures"),modelDir=Path.Combine(root,"Models");
   // Relative manifest identifies exactly what was exported. Do not write original
   // machine paths into a shareable project package.
   var entries=new List<string>{"Type\tOriginal name\tOutput\tStatus"};
   string Clean(string s)=>(s??"").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
   void Record(ProjectMember member,string path,string state)=>entries.Add((member.IsModel?"Model":"Texture")+"\t"+Clean(Path.GetFileName(member.Path))+"\t"+Clean(path)+"\t"+Clean(state));
   try{
    for(int i=0;i<rows.Length;i++){
     token.ThrowIfCancellationRequested();var member=rows[i];
     try{
      if(!ArchiveIO.Exists(member.Path)){report.Missing++;Record(member,"","Missing source");continue;}
      if(member.IsModel){
       Directory.CreateDirectory(modelDir);
       if(byPath.TryGetValue(member.Path,out var model)){
        // Existing model package workflow has TXD exclusion and original texture names.
        var existing=new HashSet<string>(Directory.EnumerateDirectories(modelDir),StringComparer.OrdinalIgnoreCase);
        var r=ModelPackageCopy.Copy(new[]{model},modelDir,token);
        report.Models+=r.Models;report.Txds+=r.Txds;report.Missing+=r.Missing;report.Conflicts+=r.Conflicts;
        report.Errors.AddRange(r.Errors);
        var folder=Directory.EnumerateDirectories(modelDir).FirstOrDefault(p=>!existing.Contains(p));
        Record(member,folder==null?"":"Models/"+Path.GetFileName(folder),r.Models==0?"Failed":r.Missing+r.Conflicts+r.Errors.Count>0?"Review dependencies":"Copied with dependencies");
       }else{
        // If a former library isn't indexed, still export the DFF, but explicitly mark dependencies unknown.
        var folder=WorkbenchRules.AvailablePath(modelDir,GtaArchive.SafePart(Path.GetFileNameWithoutExtension(member.Path)));Directory.CreateDirectory(folder);
        ArchiveIO.Copy(member.Path,Path.Combine(folder,Path.GetFileName(member.Path)),false);report.Models++;report.Missing++;
        Record(member,"Models/"+Path.GetFileName(folder),"DFF only; not indexed");
       }
      }else{
       Directory.CreateDirectory(texDir);string target=WorkbenchRules.AvailablePath(texDir,Path.GetFileName(member.Path));ArchiveIO.Copy(member.Path,target,false);report.Textures++;Record(member,"Textures/"+Path.GetFileName(target),"Copied");
      }
     }catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException||ex is NotSupportedException){report.Errors.Add(Path.GetFileName(member.Path)+": "+ex.Message);Record(member,"","Failed");}
     finally{progress?.Invoke(i+1,rows.Length);}
    }
   }catch(OperationCanceledException){entries.Add("Export\t\t\tCancelled; partial package");throw;}
   finally{
    try{File.WriteAllLines(Path.Combine(root,"Project assets.tsv"),entries,Encoding.UTF8);}catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException){report.Errors.Add("Manifest: "+ex.Message);}
   }return report;
  }
 }
}
