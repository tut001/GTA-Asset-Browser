using System;
using System.Diagnostics;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class BackgroundAiActivity {
  readonly Func<long> milliseconds;
  long touched;
  internal BackgroundAiActivity(Func<long> clock=null){
   milliseconds=clock??(()=>(long)(Stopwatch.GetTimestamp()*1000.0/Stopwatch.Frequency));Touch();
  }
  internal void Touch()=>Interlocked.Exchange(ref touched,milliseconds());
  internal bool IsQuiet(int quietMs)=>milliseconds()-Interlocked.Read(ref touched)>=quietMs;
  internal void WaitForQuiet(CancellationToken token,int quietMs){
   while(!IsQuiet(quietMs)){token.ThrowIfCancellationRequested();token.WaitHandle.WaitOne(75);}
   token.ThrowIfCancellationRequested();
  }
 }
}
