using System;
using System.IO;
namespace ThorAssetLibrary {
 // Read the primary index first; a failed parse may fall back to the last
 // saved valid version. Never replace a good backup with a corrupt primary.
 internal static class LibraryIndexRecovery {
  internal static T Read<T>(string path,Func<string,T> parse,Func<T> fresh,out bool recovered){
   recovered=false;string backup=path+".bak";
   if(!File.Exists(path)&&!File.Exists(backup))return fresh();
   try{return parse(File.ReadAllText(path));}
   catch(Exception ex) when(ex is IOException||ex is InvalidDataException||ex is ArgumentException||ex is InvalidOperationException){
    if(!File.Exists(backup))throw;
    T data=parse(File.ReadAllText(backup));recovered=true;return data;
   }
  }
  internal static void Commit(string temp,string path,bool recovered){
   if(!File.Exists(path)){File.Move(temp,path);return;}
   string backup=recovered?path+".damaged-"+Guid.NewGuid().ToString("N"):path+".bak";
   File.Replace(temp,path,backup,true);
  }
  // Existing content stamps have already been checked by the catalog scan.
  // An explicit Rescan always rechecks referenced TXDs and extracted textures.
  internal static bool ReuseModelVisual(ModelEntry entry,bool forceCheck,Func<string,bool> indexed){
   return !forceCheck&&entry.SourceTicks>0&&entry.SourceSize>0&&!string.IsNullOrEmpty(entry.VisualKey)&&indexed(entry.VisualKey);
  }
 }
}
