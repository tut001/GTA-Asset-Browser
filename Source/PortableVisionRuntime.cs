using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
namespace ThorAssetLibrary {
 internal sealed class PortableVisionRuntime {
  readonly string root,modelDir,downloads;
  internal PortableVisionRuntime(string app){root=Path.Combine(app,"Data","AdvancedAI");modelDir=Path.Combine(root,"Qwen3.5-9B-Q4KM-"+PortableVisionPlan.Revision.Substring(0,12));downloads=Path.Combine(root,"Downloads");}
  string Runtime(bool gpu)=>Path.Combine(root,"Runtime-"+PortableVisionPlan.Build+(gpu?"-vulkan":"-cpu"));
  string ModelFile(VisionFile f)=>Path.Combine(modelDir,f.Name);
  static bool Sized(string path,VisionFile f){try{return File.Exists(path)&&new FileInfo(path).Length==f.Bytes;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
  bool RuntimeReady(bool gpu){string d=Runtime(gpu);return File.Exists(Path.Combine(d,"ready"))&&File.Exists(Path.Combine(d,"llama-server.exe"))&&File.Exists(Path.Combine(d,"llama-server-impl.dll"))&&File.Exists(Path.Combine(d,"msvcp140.dll"))&&File.Exists(Path.Combine(d,"vcruntime140.dll"))&&File.Exists(Path.Combine(d,"vcruntime140_1.dll"));}
  internal bool Installed(bool gpu)=>Sized(ModelFile(PortableVisionPlan.Weights),PortableVisionPlan.Weights)&&Sized(ModelFile(PortableVisionPlan.Projector),PortableVisionPlan.Projector)&&File.Exists(Path.Combine(modelDir,"ready-"+PortableVisionPlan.Digest))&&RuntimeReady(false)&&(!gpu||RuntimeReady(true));
  internal long Remaining(bool gpu){long RemainingFile(VisionFile f,string path){if(Sized(path,f))return 0;var temp=path+".part";try{return f.Bytes-(File.Exists(temp)?Math.Min(f.Bytes,new FileInfo(temp).Length):0);}catch(IOException){return f.Bytes;}catch(UnauthorizedAccessException){return f.Bytes;}}
   long n=RemainingFile(PortableVisionPlan.Weights,ModelFile(PortableVisionPlan.Weights))+RemainingFile(PortableVisionPlan.Projector,ModelFile(PortableVisionPlan.Projector));
   if(!RuntimeReady(false))n+=RemainingFile(PortableVisionPlan.Cpu,Path.Combine(downloads,PortableVisionPlan.Cpu.Name));if(gpu&&!RuntimeReady(true))n+=RemainingFile(PortableVisionPlan.Vulkan,Path.Combine(downloads,PortableVisionPlan.Vulkan.Name));
   if(!RuntimeReady(false)||gpu&&!RuntimeReady(true))n+=RemainingFile(PortableVisionPlan.Crt,Path.Combine(downloads,PortableVisionPlan.Crt.Name));return n;
  }
  static string Hash(string path,CancellationToken token,Action<string> progress){using(var fs=File.OpenRead(path))using(var sha=SHA256.Create()){var buffer=new byte[1024*1024];int read;long done=0;var watch=Stopwatch.StartNew();while((read=fs.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();sha.TransformBlock(buffer,0,read,buffer,0);done+=read;if(watch.ElapsedMilliseconds>=500){progress("Verifying "+Path.GetFileName(path)+" · "+done/1000000+" MB");watch.Restart();}}sha.TransformFinalBlock(new byte[0],0,0);return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();}}
  internal static bool Verified(string path,VisionFile f,CancellationToken token,Action<string> progress)=>Sized(path,f)&&Hash(path,token,progress)==f.Sha;
  internal static void Download(VisionFile file,string path,CancellationToken token,Action<string> progress){
   token.ThrowIfCancellationRequested();Directory.CreateDirectory(Path.GetDirectoryName(path));if(Verified(path,file,token,progress))return;
   var part=path+".part";long start=File.Exists(part)?new FileInfo(part).Length:0;if(start>file.Bytes){File.Delete(part);start=0;}
   if(start!=file.Bytes){
    ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
    var request=(HttpWebRequest)WebRequest.Create(file.Url);request.UserAgent="ThorAssetLibrary/0.40";request.Timeout=60000;request.ReadWriteTimeout=60000;request.MaximumAutomaticRedirections=6;request.AutomaticDecompression=DecompressionMethods.None;if(start>0)request.AddRange(start);
    using(token.Register(()=>request.Abort()))try{
     using(var response=(HttpWebResponse)request.GetResponse()){
      if(response.ResponseUri.Scheme!="https")throw new IOException("Non-HTTPS redirect rejected.");
      bool partial=response.StatusCode==HttpStatusCode.PartialContent;
      if(partial){var range=response.Headers["Content-Range"]??"";if(!range.StartsWith("bytes "+start.ToString(CultureInfo.InvariantCulture)+"-",StringComparison.Ordinal)||!range.EndsWith("/"+file.Bytes.ToString(CultureInfo.InvariantCulture),StringComparison.Ordinal))throw new IOException("Invalid download range.");}
      else{if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Unexpected download response.");start=0;}
      using(var input=response.GetResponseStream())using(var dst=new FileStream(part,start>0?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.None)){var buffer=new byte[512*1024];long n=start;int got;var watch=Stopwatch.StartNew();while((got=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();if(n+got>file.Bytes)throw new IOException("Download exceeds expected length.");dst.Write(buffer,0,got);n+=got;if(watch.ElapsedMilliseconds>=300){progress("Downloading "+file.Name+" · "+n/1000000+" / "+file.Bytes/1000000+" MB");watch.Restart();}}}
     }
    }catch(WebException){token.ThrowIfCancellationRequested();throw;}
   }
   token.ThrowIfCancellationRequested();progress("Verifying "+file.Name+"…");
   if(!Sized(part,file))throw new IOException("Incomplete download; resume to continue.");
   if(!Verified(part,file,token,progress)){File.Delete(part);throw new IOException("SHA-256 verification failed for "+file.Name+". Retry the download.");}
   if(File.Exists(path))File.Delete(path);File.Move(part,path);
  }
  static void Extract(string archive,string dir,Func<string,bool> allow,CancellationToken token){using(var fs=File.OpenRead(archive))using(var zip=new ZipArchive(fs,ZipArchiveMode.Read)){long count=0;var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var entry in zip.Entries){token.ThrowIfCancellationRequested();string name=entry.Name;if(!allow(name))continue;if(name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||!seen.Add(name)||entry.Length<0||entry.Length>512L*1024*1024|| (count+=entry.Length)>1024L*1024*1024)throw new IOException("Unexpected portable runtime archive layout.");using(var input=entry.Open())using(var output=File.Create(Path.Combine(dir,name)))input.CopyTo(output);}}}
  void InstallRuntime(bool gpu,CancellationToken token,Action<string> progress){if(RuntimeReady(gpu))return;var archive=gpu?PortableVisionPlan.Vulkan:PortableVisionPlan.Cpu;string zip=Path.Combine(downloads,archive.Name),crt=Path.Combine(downloads,PortableVisionPlan.Crt.Name);Download(archive,zip,token,progress);Download(PortableVisionPlan.Crt,crt,token,progress);string dir=Runtime(gpu),temp=dir+".preparing-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(temp);try{progress("Preparing portable "+(gpu?"GPU":"CPU")+" inference libraries…");Extract(zip,temp,PortableVisionPlan.RuntimeEntry,token);Extract(crt,temp,PortableVisionPlan.CrtEntry,token);foreach(var f in new[]{"llama-server.exe","llama-server-impl.dll","msvcp140.dll","vcruntime140.dll","vcruntime140_1.dll"})if(!File.Exists(Path.Combine(temp,f)))throw new IOException("Runtime file missing: "+f);token.ThrowIfCancellationRequested();File.WriteAllText(Path.Combine(temp,"ready"),PortableVisionPlan.Build);if(Directory.Exists(dir))Directory.Delete(dir,true);Directory.Move(temp,dir);}finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}}
  internal void Install(bool gpu,CancellationToken token,Action<string> progress){
   if(!Environment.Is64BitOperatingSystem)throw new IOException("Strong AI requires 64-bit Windows.");Directory.CreateDirectory(root);
   using(var installationLock=new FileStream(Path.Combine(root,"download.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
   try{var drive=new DriveInfo(Path.GetPathRoot(root));if(drive.AvailableFreeSpace<Remaining(gpu)+512L*1024*1024)throw new IOException("Not enough disk space for the Strong AI download (allow about 7 GB).");}catch(ArgumentException){}
   InstallRuntime(false,token,progress);if(gpu)InstallRuntime(true,token,progress);
   Download(PortableVisionPlan.Weights,ModelFile(PortableVisionPlan.Weights),token,progress);Download(PortableVisionPlan.Projector,ModelFile(PortableVisionPlan.Projector),token,progress);
   File.WriteAllText(Path.Combine(modelDir,"ready-"+PortableVisionPlan.Digest),"verified");foreach(var f in new[]{PortableVisionPlan.Cpu,PortableVisionPlan.Vulkan,PortableVisionPlan.Crt})try{File.Delete(Path.Combine(downloads,f.Name));}catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
  internal PortableVisionSession Start(bool gpu,CancellationToken token,Action<string> progress){
   if(!Installed(gpu))throw new IOException("Download Strong AI first.");if(gpu){try{return new PortableVisionSession(Runtime(true),ModelFile(PortableVisionPlan.Weights),ModelFile(PortableVisionPlan.Projector),true,token,progress);}catch(OperationCanceledException){throw;}catch(Exception ex){progress("GPU unavailable; trying CPU ("+ex.Message+")");}}
   return new PortableVisionSession(Runtime(false),ModelFile(PortableVisionPlan.Weights),ModelFile(PortableVisionPlan.Projector),false,token,progress);
  }
 }
 internal sealed class PortableVisionSession:IDisposable {
  readonly Process child;readonly string url,key;readonly object logGate=new object();readonly Queue<string> log=new Queue<string>();IntPtr job;bool disposed;internal bool Gpu{get;}
  [StructLayout(LayoutKind.Sequential)]struct BasicLimits{internal long PerProcessUserTimeLimit,PerJobUserTimeLimit;internal uint LimitFlags;internal UIntPtr MinimumWorkingSetSize,MaximumWorkingSetSize;internal uint ActiveProcessLimit;internal UIntPtr Affinity;internal uint PriorityClass,SchedulingClass;}
  [StructLayout(LayoutKind.Sequential)]struct IoCounters{internal ulong ReadOperationCount,WriteOperationCount,OtherOperationCount,ReadTransferCount,WriteTransferCount,OtherTransferCount;}
  [StructLayout(LayoutKind.Sequential)]struct ExtendedLimits{internal BasicLimits BasicLimitInformation;internal IoCounters IoInfo;internal UIntPtr ProcessMemoryLimit,JobMemoryLimit,PeakProcessMemoryUsed,PeakJobMemoryUsed;}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr attributes,string name);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr job,int info,ref ExtendedLimits limits,uint size);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
  void AttachJob(){job=CreateJobObject(IntPtr.Zero,null);if(job==IntPtr.Zero)return;var l=new ExtendedLimits{BasicLimitInformation=new BasicLimits{LimitFlags=0x2000}};if(!SetInformationJobObject(job,9,ref l,(uint)Marshal.SizeOf(typeof(ExtendedLimits)))||!AssignProcessToJobObject(job,child.Handle)){CloseHandle(job);job=IntPtr.Zero;}}
  void AddLog(string s){if(s==null)return;lock(logGate){log.Enqueue(s.Length>500?s.Substring(0,500):s);while(log.Count>12)log.Dequeue();}}
  string LastLog(){lock(logGate)return string.Join("\n",log);}
  static int Port(){var l=new TcpListener(IPAddress.Loopback,0);l.Start();try{return ((IPEndPoint)l.LocalEndpoint).Port;}finally{l.Stop();}}
  static string Quote(string s)=>"\""+s.Replace("\"","\\\"")+"\"";
  JavaScriptSerializer Json()=>new JavaScriptSerializer{MaxJsonLength=16*1024*1024,RecursionLimit=48};
  internal PortableVisionSession(string runtime,string weights,string projector,bool gpu,CancellationToken token,Action<string> progress){
   Gpu=gpu;int port=Port();url="http://127.0.0.1:"+port;key=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
   var psi=new ProcessStartInfo(Path.Combine(runtime,"llama-server.exe"),"-m "+Quote(weights)+" --mmproj "+Quote(projector)+" --host 127.0.0.1 --port "+port+" --api-key "+key+" --no-webui --no-agent --parallel 1 --alias thor-vision --ctx-size 4096 --threads "+Math.Max(1,Math.Min(8,Environment.ProcessorCount-1))+" --gpu-layers "+(gpu?"auto":"0")+(gpu?"":" --no-mmproj-offload")+" --reasoning off --reasoning-budget 0 --no-warmup"){
    UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=runtime};
   // Prevent inherited llama.cpp agent/model/URL settings from changing this private worker.
   foreach(string env in psi.EnvironmentVariables.Keys.Cast<string>().Where(n=>n.StartsWith("LLAMA_",StringComparison.OrdinalIgnoreCase)).ToArray())psi.EnvironmentVariables.Remove(env);
   psi.EnvironmentVariables["PATH"]=runtime+";"+Environment.SystemDirectory+";"+Environment.GetFolderPath(Environment.SpecialFolder.Windows);
   child=new Process{StartInfo=psi,EnableRaisingEvents=true};child.OutputDataReceived+=(o,e)=>AddLog(e.Data);child.ErrorDataReceived+=(o,e)=>AddLog(e.Data);
   try{token.ThrowIfCancellationRequested();if(!child.Start())throw new IOException("Could not start portable inference.");AttachJob();child.BeginOutputReadLine();child.BeginErrorReadLine();var timer=Stopwatch.StartNew();while(timer.Elapsed<TimeSpan.FromMinutes(5)){token.ThrowIfCancellationRequested();if(child.HasExited)throw new IOException("Portable inference exited ("+child.ExitCode+").\n"+LastLog());try{var health=Request<Health>("health",null,token,2000);if(health?.status=="ok"){if(child.HasExited)throw new IOException("Inference exited.");progress("Strong AI ready · "+(gpu?"GPU/Vulkan":"CPU"));return;}}catch(WebException){}catch(ArgumentException){}progress("Loading Strong AI · "+(gpu?"GPU/Vulkan":"CPU")+" · "+(int)timer.Elapsed.TotalSeconds+" s");token.WaitHandle.WaitOne(500);}throw new IOException("Strong AI startup timed out.\n"+LastLog());}catch{Dispose();throw;}
  }
  public sealed class Health{public string status{get;set;}}
  public sealed class ChatResponse{public ChatChoice[] choices{get;set;}}
  public sealed class ChatChoice{public ChatMessage message{get;set;}public string finish_reason{get;set;}}
  public sealed class ChatMessage{public string content{get;set;}}
  T Request<T>(string endpoint,object payload,CancellationToken token,int timeout=600000){token.ThrowIfCancellationRequested();if(child.HasExited)throw new IOException("Portable inference stopped.\n"+LastLog());var req=(HttpWebRequest)WebRequest.Create(url+"/"+endpoint);req.Proxy=null;req.AllowAutoRedirect=false;req.Timeout=timeout;req.ReadWriteTimeout=timeout;req.Method=payload==null?"GET":"POST";req.Headers["Authorization"]="Bearer "+key;using(token.Register(()=>req.Abort()))try{if(payload!=null){var bytes=Encoding.UTF8.GetBytes(Json().Serialize(payload));req.ContentType="application/json";req.ContentLength=bytes.Length;using(var input=req.GetRequestStream())input.Write(bytes,0,bytes.Length);}using(var response=req.GetResponse())using(var stream=response.GetResponseStream())using(var reader=new StreamReader(stream)){var text=new StringBuilder();var chunk=new char[4096];int n;while((n=reader.Read(chunk,0,chunk.Length))>0){token.ThrowIfCancellationRequested();text.Append(chunk,0,n);if(text.Length>2*1024*1024)throw new IOException("Unexpectedly large inference response.");}return Json().Deserialize<T>(text.ToString());}}catch(WebException ex){token.ThrowIfCancellationRequested();if(endpoint!="health"&&ex.Response is HttpWebResponse error){using(error)throw new IOException("Portable inference HTTP "+(int)error.StatusCode+" ("+error.StatusCode+"). "+LastLog(),ex);}throw;}}
  internal string Describe(string prompt,string[] images,object schema,CancellationToken token){var content=new List<object>{new{type="text",text=prompt}};foreach(var image in images)content.Add(new{type="image_url",image_url=new{url="data:image/png;base64,"+image}});var response=Request<ChatResponse>("v1/chat/completions",new{model="thor-vision",messages=new[]{new{role="user",content}},stream=false,temperature=0,max_tokens=512,repeat_penalty=1.08,chat_template_kwargs=new{enable_thinking=false},reasoning_effort="none",response_format=new{type="json_schema",json_schema=new{name="asset_description",strict=true,schema}}},token);
   var choice=response?.choices?.FirstOrDefault();if(choice==null||choice.finish_reason!="stop"||string.IsNullOrWhiteSpace(choice.message?.content))throw new InvalidDataException("Strong AI returned no complete description.");return choice.message.content;
  }
  public void Dispose(){if(disposed)return;disposed=true;try{if(child!=null&&!child.HasExited){child.Kill();child.WaitForExit(3000);}}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}finally{if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}child?.Dispose();}}
 }
}
