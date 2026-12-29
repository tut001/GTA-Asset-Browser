using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using ThorAssetLibrary;
static class DiscoveryTests{
 public static void Run(Action<bool,string> check){
  string tmp=Path.Combine(Path.GetTempPath(),"thor_discovery_"+Guid.NewGuid().ToString("N"));
  try{
   var dir=Path.Combine(tmp,"assets");Directory.CreateDirectory(dir);
   var store=new Store(Path.Combine(tmp,"app"));
   const int count=40622;
   for(int i=0;i<100;i++)Directory.CreateDirectory(Path.Combine(dir,(i).ToString()));
   for(int i=0;i<count;i++)File.WriteAllBytes(Path.Combine(dir,(i%100).ToString(),"file_"+i+".png"),new byte[]{1});
   File.WriteAllText(Path.Combine(dir,"ignore.txt"),"ignore");
   var roots=new List<string>{dir,Path.Combine(dir,"0")};
   var watch=Stopwatch.StartNew();
   var first=store.Discover(roots,new List<Asset>(),CancellationToken.None,(n,p)=>{});
   watch.Stop();
   check(first.Assets.Count==count,"40,622 files discovered; overlapping roots deduplicated");
   check(first.Assets.All(a=>!a.IsAnalyzed()&&a.Hash==null&&!string.IsNullOrEmpty(a.Thumb)),"fast discovery avoids decoding/hashing contents");
   Console.WriteLine("Synthetic filesystem discovery: "+watch.Elapsed.TotalMilliseconds.ToString("0")+" ms (not a Windows/GTA benchmark)");
   foreach(var a in first.Assets){a.Width=128;a.Height=128;a.Hash="existing";}
   File.AppendAllText(first.Assets[0].Path,"changed");File.Delete(first.Assets[1].Path);
   var second=store.Discover(roots,first.Assets,CancellationToken.None,(n,p)=>{});
   check(second.Assets.Count==count-1&&second.Reused==count-2,"incremental scan reuses unchanged assets, detects changed and removed");
   check(second.Assets.Count(a=>!a.IsAnalyzed())==1,"changed asset marked pending");
   string extra=Path.Combine(tmp,"extra");Directory.CreateDirectory(extra);for(int i=0;i<1100;i++)File.WriteAllBytes(Path.Combine(extra,i+".png"),new byte[]{1});
   var batches=new List<int>();var added=store.Discover(new List<string>{extra},second.Assets,CancellationToken.None,(n,p)=>{},b=>batches.Add(b.Count),true);
   check(batches.Count>=3&&batches.Sum()==1100&&added.Assets.Count==second.Assets.Count+1100&&added.Warnings.Count==0,"incremental folder discovery streams batches, preserves previous roots");
   using(var c=new CancellationTokenSource()){c.Cancel();try{store.Discover(roots,first.Assets,c.Token,(n,p)=>{});check(false,"cancellation");}catch(OperationCanceledException){check(true,"cancellation");}}
  }finally{Directory.Delete(tmp,true);}
 }
}
