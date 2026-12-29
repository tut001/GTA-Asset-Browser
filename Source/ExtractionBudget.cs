using System;
using System.Diagnostics;
using System.Threading;
namespace ThorAssetLibrary {
 // One budget per explicitly requested phase. Do not retry failed writes in a burst.
 public sealed class ExtractionBudget {
  public const int RawFiles=2000,PngFiles=4000,TrialSeconds=180,RawIntervalMs=25,PngIntervalMs=8;
  public const int FullRawBatch=32,FullPngBatch=64,FullPauseMs=10,IdleTimeoutSeconds=90;
  public const long MaxEstimatedBytes=1024L*1024*1024;
  readonly CancellationToken token;
  readonly Func<long> now;
  readonly Action<int> wait;
  readonly long start;
  long last;
  readonly bool full;
  readonly int batch;
  public int Limit{get;}
  public int IntervalMs{get;}
  public int Count{get;private set;}
  public long EstimatedBytes{get;private set;}
  public bool Exhausted=>!full&&(Count>=Limit||EstimatedBytes>=MaxEstimatedBytes||now()-start>=TrialSeconds*1000L);
  public ExtractionBudget(CancellationToken token,bool png,bool full=false):this(token,png,Stopwatch.StartNew(),null,null,full){}
  internal ExtractionBudget(CancellationToken token,bool png,Stopwatch timer,Func<long> clock,Action<int> delay,bool full=false){
   this.token=token;now=clock??(()=>timer.ElapsedMilliseconds);wait=delay??(ms=>{if(token.WaitHandle.WaitOne(ms))token.ThrowIfCancellationRequested();});
   this.full=full;batch=png?FullPngBatch:FullRawBatch;Limit=full?int.MaxValue:(png?PngFiles:RawFiles);IntervalMs=full?0:(png?PngIntervalMs:RawIntervalMs);start=now();last=start-IntervalMs;
  }
  public bool Reserve(long estimatedBytes=0){
   token.ThrowIfCancellationRequested();
   if(Exhausted||estimatedBytes<0||estimatedBytes>(full?long.MaxValue:MaxEstimatedBytes)-EstimatedBytes)return false;
   int remaining=full?(Count>0&&Count%batch==0?FullPauseMs:0):(int)Math.Max(0,IntervalMs-(now()-last));
   if(remaining>0)wait(remaining);
   token.ThrowIfCancellationRequested();
   if(Exhausted)return false;
   last=now();Count++;EstimatedBytes+=estimatedBytes;return true;
  }
 }
}
