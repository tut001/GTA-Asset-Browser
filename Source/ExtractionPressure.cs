using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
namespace ThorAssetLibrary {
 // Read-only, cheap system load check. No security software changes.
 sealed class ExtractionPressure {
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool GetDiskFreeSpaceEx(string path,out ulong available,out ulong capacity,out ulong free);
  readonly string destination;
  long idle,kernel,user;bool valid;
  readonly Stopwatch sample=Stopwatch.StartNew();
  public ExtractionPressure(string destination=null){this.destination=destination;valid=GetSystemTimes(out idle,out kernel,out user);if(destination!=null)CheckSpace();}
  void CheckSpace(){if(destination==null)return;ulong available,capacity,free;if(!GetDiskFreeSpaceEx(destination,out available,out capacity,out free))throw new InvalidOperationException("Could not verify available extraction disk space.");if(available<512UL*1024*1024)throw new InvalidOperationException("Extraction stopped: less than 512 MiB of free disk space remains.");}
  public void Check(CancellationToken token){
   if(sample.ElapsedMilliseconds<500)return;
   CheckSpace();if(!valid){sample.Restart();return;}
   var pressure=Stopwatch.StartNew();
   while(true){
    token.ThrowIfCancellationRequested();
    long i,k,u;if(!GetSystemTimes(out i,out k,out u)){valid=false;return;}
    long total=(k-kernel)+(u-user),free=i-idle;idle=i;kernel=k;user=u;sample.Restart();
    if(total<=0||free<0||1.0-(double)free/total<.75)return;
    if(pressure.ElapsedMilliseconds>=5000)throw new InvalidOperationException("Extraction paused and stopped because sustained system CPU load was high. Completed files were kept.");
    if(token.WaitHandle.WaitOne(500))token.ThrowIfCancellationRequested();
   }
  }
 }
}
