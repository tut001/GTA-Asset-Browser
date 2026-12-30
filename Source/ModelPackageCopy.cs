using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class ModelPackageReport {
  internal int Models,Files,Txds,Missing,Conflicts;
  internal readonly List<string> Errors=new List<string>();
 }
 internal static class ModelPackageCopy {
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  // Each selection gets its own fresh folder. Keep original filenames:
  // renaming an associated TXD/PNG could break links when importing elsewhere.
  internal static ModelPackageReport Copy(IEnumerable<ModelEntry> entries,string destination,CancellationToken token){
   if(!Directory.Exists(destination))throw new DirectoryNotFoundException(destination);
   var report=new ModelPackageReport();
   foreach(var entry in entries.GroupBy(x=>x.Path,CI).Select(x=>x.First())){
    token.ThrowIfCancellationRequested();
    try{
     if(!ArchiveIO.Exists(entry.Path)){report.Missing++;continue;}
     string stem=GtaArchive.SafePart(entry.Name),folder=Path.Combine(destination,stem);int suffix=2;
     while(Directory.Exists(folder)||File.Exists(folder))folder=Path.Combine(destination,stem+"_"+suffix++);
     Directory.CreateDirectory(folder);ArchiveIO.Copy(entry.Path,Path.Combine(folder,Path.GetFileName(entry.Path)),false);report.Models++;report.Files++;
     var names=new HashSet<string>(CI);
     try{var model=DffReader.Read(entry.Path,token,ModelRenderData.IsVehicle(entry.Category),true,false,true,entry.Category=="Skins");foreach(var n in model.Textures)names.Add(GtaArchive.SafePart(n));}
     catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException){report.Errors.Add(entry.Name+": "+ex.Message);}
     var seen=new HashSet<string>(CI);
     void CopyFile(string path,string directory){
      token.ThrowIfCancellationRequested();if(!seen.Add(path))return;
      if(!ArchiveIO.Exists(path)){report.Missing++;return;}
      Directory.CreateDirectory(directory);string target=Path.Combine(directory,Path.GetFileName(path));
      if(File.Exists(target)||Directory.Exists(target)){report.Conflicts++;return;}
      ArchiveIO.Copy(path,target,false);report.Files++;if(Path.GetExtension(path).Equals(".txd",StringComparison.OrdinalIgnoreCase))report.Txds++;
     }
     if(entry.TextureDictionaries.Length==0){report.Missing++;report.Errors.Add(entry.Name+": No associated TXD found.");}
     foreach(var dict in entry.TextureDictionaries)try{
      if(!ModelRenderData.IsVehicle(entry.Category)||!new[]{"vehicle.txd","vehicles.txd","vehiclegeneric.txd"}.Contains(Path.GetFileName(dict),CI))CopyFile(dict,folder);var parent=Directory.GetParent(dict);
      if(parent?.Parent!=null&&CI.Equals(parent.Name,"Texture dictionaries")){
       string pngFolder=Path.Combine(parent.Parent.FullName,"Textures",Path.GetFileNameWithoutExtension(dict));
       if(ArchiveIO.HasFolder(pngFolder))foreach(string image in ArchiveIO.FolderFiles(pngFolder).Where(IsImage).Where(image=>!ModelRenderData.IsVehicle(entry.Category)||!new[]{"vehicle.txd","vehicles.txd","vehiclegeneric.txd"}.Contains(Path.GetFileName(dict),CI)||names.Contains(Path.GetFileNameWithoutExtension(image))))CopyFile(image,Path.Combine(folder,stem+"_Textures"));
      }
     }catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException){report.Errors.Add(entry.Name+": "+ex.Message);}
     foreach(var source in entry.TextureFolders.Where(ArchiveIO.HasFolder))foreach(var name in names)foreach(var ext in new[]{".png",".jpg",".bmp"}){
      var path=Path.Combine(source,name+ext);if(ArchiveIO.Exists(path))try{CopyFile(path,Path.Combine(folder,stem+"_Textures"));}catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException){report.Errors.Add(entry.Name+": "+ex.Message);}
     }
    }catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException){report.Errors.Add(entry.Name+": "+ex.Message);}
   }return report;
  }
  static bool IsImage(string path)=>new[]{".png",".jpg",".bmp"}.Contains(Path.GetExtension(path),CI);
 }
}
