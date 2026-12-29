using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 static class GtaPngTest {
  public const string Marker="Raw extraction completed.txt";
  public static bool ValidSource(string path)=>!string.IsNullOrEmpty(path)&&File.Exists(Path.Combine(path,Marker))&&File.Exists(Path.Combine(path,"Asset associations.tsv"));
  public static string NewOutput(string parent,bool full=false){string name=full?"PNG extraction reports":"PNG extraction test";string root=Path.Combine(parent,name);for(int i=2;Directory.Exists(root)||File.Exists(root);i++)root=Path.Combine(parent,name+" "+i);return root;}
  // Explicit manifest limits the stage to TXDs actually exported during stage 1.
  internal static IEnumerable<string> ManifestTxdPaths(string source){
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(string line in File.ReadLines(Path.Combine(source,"Asset associations.tsv")).Skip(1)){
    var fields=line.Split('\t');if(fields.Length!=6||fields[0]!="TXD")continue;
    var file=GtaImport.SafeLocal(source,fields[5]);if(file==null||!file.EndsWith(".txd",StringComparison.OrdinalIgnoreCase)||!File.Exists(file))continue;
    var dictFolder=Path.GetDirectoryName(file);
    if(!Path.GetFileName(dictFolder).Equals("Texture dictionaries",StringComparison.OrdinalIgnoreCase))continue;
    // Refuse links/reparse points in the source path, even if the manifest was edited.
    bool safe=true;for(string p=file;!string.Equals(p,source,StringComparison.OrdinalIgnoreCase);p=Path.GetDirectoryName(p)){
     if(string.IsNullOrEmpty(p)||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0){safe=false;break;}
    }
    if(safe&&seen.Add(file))yield return file;
   }
  }
  public static GtaImportResult Generate(string source,string output,CancellationToken token,Action<string,int,int> progress,Action<GtaTxd.Texture,string> savePng,Action<CancellationToken> pressure=null,bool full=false){
   source=Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar);output=Path.GetFullPath(output);
   if(!ValidSource(source))throw new IOException("Select the completed Stage 1 raw extraction folder.");
   if(!string.Equals(Path.GetDirectoryName(output),source,StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(output).StartsWith(full?"PNG extraction reports":"PNG extraction test",StringComparison.Ordinal)||Directory.Exists(output)||File.Exists(output))throw new IOException("PNG output must be a new test folder within the Stage 1 folder.");
   Directory.CreateDirectory(output);var report=new GtaImportResult();var budget=new ExtractionBudget(token,true,full);var wall=Stopwatch.StartNew();var uiClock=Stopwatch.StartNew();
   long read=0,decode=0,png=0,pace=0,meta=0,pressureTime=0;int dictionaries=0;
   try{
    using(var warnings=new StreamWriter(Path.Combine(output,"Import warnings.txt"),false,Encoding.UTF8)){
     Action<string> warn=s=>{report.Warnings++;warnings.WriteLine(s);};
     progress("Stage 2 · Reading TXD manifest…",0,0);var paths=ManifestTxdPaths(source);var files=(full?paths:paths.Take(ExtractionBudget.RawFiles)).ToArray();meta=wall.ElapsedMilliseconds;
     int processed=0;foreach(var file in files){
      processed++;if(full&&uiClock.ElapsedMilliseconds>=250){uiClock.Restart();progress("Stage 2 · "+budget.Count.ToString("N0")+" PNG · TXD "+processed+" / "+files.Length,processed,files.Length);}
      token.ThrowIfCancellationRequested();if(budget.Exhausted){report.TrialLimit=true;break;}
      try{
       if(new FileInfo(file).Length>(full?128L:8L)*1024*1024){warn(file+": exceeds size limit");continue;}
       var stage=Stopwatch.StartNew();var data=File.ReadAllBytes(file);read+=stage.ElapsedMilliseconds;dictionaries++;
       var category=Path.GetDirectoryName(Path.GetDirectoryName(file)).Substring(source.Length).TrimStart(Path.DirectorySeparatorChar);
       using(var decoded=GtaTxd.Decode(data,msg=>warn(Path.GetFileName(file)+": "+msg),token,full?4096:1024).GetEnumerator()){
        while(!budget.Exhausted){
         stage.Restart();bool next=decoded.MoveNext();decode+=stage.ElapsedMilliseconds;if(!next)break;var t=decoded.Current;
         stage.Restart();try{pressure?.Invoke(token);}finally{pressureTime+=stage.ElapsedMilliseconds;}stage.Restart();bool allowed=budget.Reserve((long)t.Width*t.Height*4);pace+=stage.ElapsedMilliseconds;if(!allowed){report.TrialLimit=true;return report;}
         var folder=GtaImport.OutPath(full?source:output,category,"Textures",Path.GetFileNameWithoutExtension(file));
         var dest=GtaImport.Unique(Path.Combine(folder,t.Name+".png"));
         stage.Restart();savePng(t,dest);png+=stage.ElapsedMilliseconds;report.Textures++;
         if(uiClock.ElapsedMilliseconds>=250||budget.Exhausted){uiClock.Restart();progress("Stage 2 · "+budget.Count.ToString("N0")+" PNG"+(full?" · TXD "+processed+" / "+files.Length:" / "+budget.Limit),full?processed:budget.Count,full?files.Length:budget.Limit);}
        }
       }
      }catch(OperationCanceledException){throw;}catch(Exception e) when(e is IOException||e is InvalidDataException||e is UnauthorizedAccessException||e is ArgumentException||e is System.Runtime.InteropServices.ExternalException||e is IndexOutOfRangeException||e is OverflowException){warn(Path.GetFileName(file)+": "+e.Message);}
     }
    }
    return report;
   }finally{
    try{File.WriteAllLines(Path.Combine(output,"Import timings.txt"),new[]{
     "GTA extraction stage 2: PNG only"+(full?" (full extraction)":" (bounded test)"),
     "Total wall time (ms): "+wall.ElapsedMilliseconds,"Manifest reading (ms): "+meta,"TXD file reads (ms): "+read,
     "TXD texture decoding (ms): "+decode,"PNG encoding and writes (ms): "+png,"Intentional pacing (ms): "+pace,"System pressure checks and waits (ms): "+pressureTime,
     "TXDs read: "+dictionaries,"PNG write attempts: "+budget.Count,"PNG decoded-byte estimate reserved: "+budget.EstimatedBytes,
     "PNG: "+report.Textures+" | Warnings: "+report.Warnings,full?"Full mode: pause "+ExtractionBudget.FullPauseMs+" ms per "+ExtractionBudget.FullPngBatch+" writes":"Max files: "+budget.Limit+" | interval (ms): "+budget.IntervalMs,
     full?"No cumulative file, byte or time cap; safety monitoring active":"Byte budget: "+ExtractionBudget.MaxEstimatedBytes+" | time budget (s): "+ExtractionBudget.TrialSeconds,
     "Timings include blocking I/O; antivirus background time is not measured separately."
    });}catch{}
   }
  }
 }
}
