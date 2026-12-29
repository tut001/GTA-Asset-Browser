using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 static class GtaExtractionWorker {
  [DllImport("kernel32.dll")]static extern IntPtr GetCurrentProcess();
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetPriorityClass(IntPtr process,uint priority);
  static string Encode(string s)=>Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
  static string Decode(string s)=>Encoding.UTF8.GetString(Convert.FromBase64String(s));
  static void Send(TextWriter output,string line){output.WriteLine(line);output.Flush();}
  public static int RunChild(string[] args){
   using(var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true})
   using(var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))
   using(var cancel=new CancellationTokenSource()){
    try{
     if(args.Length!=4||(args[3]!="raw"&&args[3]!="png"&&args[3]!="img"))throw new IOException("Invalid extraction request.");
     // Windows background mode reduces CPU, I/O and memory scheduling priority.
     // Fail closed rather than extracting at normal priority.
     if(!SetPriorityClass(GetCurrentProcess(),0x00100000u))throw new IOException("Could not enable Windows background processing mode.");
     Thread.CurrentThread.Priority=ThreadPriority.Lowest;
     // Both Cancel and parent process exit close the input pipe; stop in either case.
     var monitor=new Thread(()=>{try{input.ReadLine();}catch{}try{cancel.Cancel();}catch{}Thread.Sleep(5000);Environment.Exit(2);}){IsBackground=true};monitor.Start();
     bool full=args[0]=="--gta-extraction";
     if(!full)cancel.CancelAfter((ExtractionBudget.TrialSeconds+5)*1000);
     string source=Decode(args[1]),dest=Decode(args[2]);Action<string,int,int> progress=(message,n,total)=>Send(output,"P\t"+n+"\t"+total+"\t"+Encode(message));
     var pressure=new ExtractionPressure(full?Path.GetDirectoryName(dest):null);
     var result=args[3]=="png"?GtaPngTest.Generate(source,dest,cancel.Token,progress,GtaTxd.SavePng,pressure.Check,full):GtaImport.Generate(source,dest,cancel.Token,progress,pressure.Check,full,args[3]=="img");
     cancel.Token.ThrowIfCancellationRequested();
     if(args[3]!="png")File.WriteAllText(Path.Combine(dest,GtaPngTest.Marker),full?"Raw IMG extraction completed. See import warnings for skipped entries.":"Completed bounded raw IMG extraction test. This is not a full export.");
     Send(output,"R\t"+result.Models+"\t"+result.Dictionaries+"\t"+result.Textures+"\t"+result.Warnings);
     return 0;
    }catch(OperationCanceledException){return 2;}
    catch(Exception e){try{Send(output,"E\t"+Encode(e.Message));}catch{}return 1;}
   }
  }
  public static GtaImportResult Run(string exe,string root,string dest,bool png,CancellationToken token,Action<string,int,int> progress,Func<bool> responsive=null,bool full=false,bool external=false){
   token.ThrowIfCancellationRequested();
   var psi=new ProcessStartInfo(exe,(full?"--gta-extraction ":"--gta-extraction-test ")+Encode(root)+" "+Encode(dest)+" "+(png?"png":external?"img":"raw")){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
   using(var child=Process.Start(psi)){
    if(child==null)throw new IOException("Could not launch extraction worker.");
    GtaImportResult result=null;string error=null;var active=Stopwatch.StartNew();long lastProgress=Stopwatch.GetTimestamp();
    child.OutputDataReceived+=(o,e)=>{
     if(string.IsNullOrEmpty(e.Data))return;try{
      var p=e.Data.Split('\t');int n,total;
      if(p.Length==4&&p[0]=="P"&&int.TryParse(p[1],out n)&&int.TryParse(p[2],out total)){Interlocked.Exchange(ref lastProgress,Stopwatch.GetTimestamp());progress(Decode(p[3]),n,total);}
      else if(p.Length==5&&p[0]=="R")result=new GtaImportResult{Models=int.Parse(p[1]),Dictionaries=int.Parse(p[2]),Textures=int.Parse(p[3]),Warnings=int.Parse(p[4])};
      else if(p.Length==2&&p[0]=="E")error=Decode(p[1]);
     }catch(Exception){/* malformed progress message is ignored; result is validated on exit */}
    };
    child.ErrorDataReceived+=(o,e)=>{};child.BeginOutputReadLine();child.BeginErrorReadLine();
    bool timedOut=false,uiStalled=false,stopRequested=false;long stopAt=0;
    try{
     while(!child.WaitForExit(100)){
      bool stalled=responsive!=null&&!responsive();
      if(!stopRequested&&(token.IsCancellationRequested||(full?Stopwatch.GetTimestamp()-Interlocked.Read(ref lastProgress)>ExtractionBudget.IdleTimeoutSeconds*(long)Stopwatch.Frequency:active.ElapsedMilliseconds>(ExtractionBudget.TrialSeconds+10)*1000L)||stalled)){
       uiStalled=stalled;timedOut=!token.IsCancellationRequested&&!uiStalled;stopRequested=true;stopAt=active.ElapsedMilliseconds;
       try{child.StandardInput.Close();}catch{}
      }
      if(stopRequested&&active.ElapsedMilliseconds-stopAt>5000){try{child.Kill();}catch(InvalidOperationException){}break;}
     }
     child.WaitForExit();
     if(token.IsCancellationRequested)throw new OperationCanceledException(token);
     if(uiStalled)throw new IOException("Extraction stopped because the application stopped responding to its safety heartbeat.");
     if(timedOut||child.ExitCode==2)throw new IOException(full?"Extraction stopped because no progress was reported for 90 seconds. Partial files were kept.":"The safety test stopped at its time limit. Partial files were kept.");
     if(child.ExitCode!=0||result==null)throw new IOException(error??"Extraction worker stopped unexpectedly.");
     return result;
    }finally{if(!child.HasExited)try{child.Kill();}catch{}}
   }
  }
 }
}
