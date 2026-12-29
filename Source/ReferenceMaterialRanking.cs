using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class ReferenceMaterialBank {
  readonly Dictionary<string,float[]> centers;
  internal int Count=>centers.Count;
  ReferenceMaterialBank(Dictionary<string,float[]> data){centers=data;}
  internal static ReferenceMaterialBank Read(string path,int dimension){
   try{using(var r=new BinaryReader(File.OpenRead(path))){
    if(Encoding.ASCII.GetString(r.ReadBytes(4))!="TREF"||r.ReadInt32()!=1||r.ReadInt32()!=dimension)return null;
    int count=r.ReadInt32();if(count<2||count>64)return null;var d=new Dictionary<string,float[]>(StringComparer.OrdinalIgnoreCase);
    for(int i=0;i<count;i++){int n=r.ReadByte();if(n<1||n>40)return null;string key=Encoding.ASCII.GetString(r.ReadBytes(n));if(d.ContainsKey(key))return null;
     var v=new float[dimension];double norm=0;for(int j=0;j<v.Length;j++){v[j]=r.ReadSingle();if(float.IsNaN(v[j])||float.IsInfinity(v[j]))return null;norm+=v[j]*v[j];}if(Math.Abs(norm-1)>.02)return null;d.Add(key,v);
    }return r.BaseStream.Position==r.BaseStream.Length?new ReferenceMaterialBank(d):null;
   }}catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException){return null;}
  }
  internal string QueryClass(string q){
   switch((q??"").Trim().ToLowerInvariant()){
    case "road":case "roads":case "asphalt":case "tarmac":q="road";break;
    case "sand":case "sandy":q="sand";break;
    case "dirt":case "soil":case "mud":q="dirt";break;
    case "sidewalk":case "sidewalks":case "footpath":case "walkway":q="sidewalk";break;
    // Other reference classes act as competing evidence, but held-out tests did
    // not justify changing their existing text ranking.
    default:return null;
   }
   return centers.ContainsKey(q)?q:null;
  }
  static float Dot(float[] a,float[] b){float s=0;for(int i=0;i<a.Length;i++)s+=a[i]*b[i];return s;}
  internal float Similarity(string key,float[] v){if(v==null||key==null||!centers.TryGetValue(key,out var c)||c.Length!=v.Length)return float.NegativeInfinity;return Dot(c,v);}
  internal float Margin(string key,float[] v){float score=Similarity(key,v);if(float.IsNegativeInfinity(score))return score;float other=float.NegativeInfinity;foreach(var row in centers)if(row.Key!=key)other=Math.Max(other,Dot(row.Value,v));return score-other;}
  // Reference-only evidence never overrides eligibility or the existing text/material verification.
  // Strong neighboring reference evidence may rescue a verified result from a relative tail cutoff
  // in broad mode. Strict mode preserves the baseline result membership.
  internal bool SupportsBroader(string key,float[] v,float strongest){
   float signal=Similarity(key,v);return signal>=Math.Max(.82f,strongest-.045f)&&Margin(key,v)>=-.018f;
  }
  // Equal rank fusion: use the same order-based method tested in development, independent
  // of the very different scales of text/learned scores and embedding cosine scores.
  internal static List<T> Fuse<T>(IEnumerable<T> textOrdered,Func<T,float> similarity,CancellationToken token){
   var rows=textOrdered.Select((x,i)=>new RankRow<T>{Value=x,Text=i,Similarity=similarity(x)}).ToArray();
   if(rows.Length<2||rows.All(x=>float.IsNegativeInfinity(x.Similarity)))return rows.Select(x=>x.Value).ToList();
   var byReference=rows.OrderByDescending(x=>x.Similarity).ThenBy(x=>x.Text).ToArray();
   for(int i=0;i<byReference.Length;){token.ThrowIfCancellationRequested();int end=i+1;while(end<byReference.Length&&byReference[end].Similarity==byReference[i].Similarity)end++;float rank=(i+end-1)*.5f;for(int j=i;j<end;j++)byReference[j].Reference=rank;i=end;}
   return rows.OrderBy(x=>x.Text+x.Reference).ThenBy(x=>x.Text).Select(x=>x.Value).ToList();
  }
  sealed class RankRow<T>{internal T Value;internal int Text;internal float Similarity,Reference;}
 }
}
