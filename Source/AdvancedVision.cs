using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
namespace ThorAssetLibrary {
 internal sealed class VisionTarget {
  internal string Name,Key;internal Func<CancellationToken,string> ResolveKey;internal Func<CancellationToken,string[]> Images;
 }
 public sealed class VisionRecord {
  public string Model {get;set;} public string Digest {get;set;} public string Key {get;set;} public VisionDescription Data {get;set;}
 }
 internal sealed class AdvancedVision {
  internal static readonly string[] Models={PortableVisionPlan.Model,"qwen3.5:27b","qwen3-vl:8b-instruct"};
  internal readonly PortableVisionRuntime Runtime;
  const string PromptVersion="caption-v2";
  readonly string path;readonly object gate=new object();Dictionary<string,VisionRecord> items;
  JavaScriptSerializer json=>new JavaScriptSerializer{MaxJsonLength=16*1024*1024,RecursionLimit=32};
  internal AdvancedVision(string root){Runtime=new PortableVisionRuntime(root);path=Path.Combine(root,"Data","advanced-vision-v1.jsonl");string legacy=Path.Combine(root,"advanced-vision-v1.jsonl");if(!File.Exists(path)&&File.Exists(legacy))try{Directory.CreateDirectory(Path.GetDirectoryName(path));File.Copy(legacy,path);}catch(IOException){}catch(UnauthorizedAccessException){}}
  static string Id(string digest,string key)=>digest+"|"+key;
  static bool HashLike(string value)=>!string.IsNullOrEmpty(value)&&value.Length==64&&value.All(c=>Uri.IsHexDigit(c));
  static bool ValidKey(string key)=>key!=null&&key.Length==66&&(key.StartsWith("T:")||key.StartsWith("M:"))&&HashLike(key.Substring(2));
  static bool Valid(VisionRecord r)=>r!=null&&Models.Contains(r.Model)&&HashLike(r.Digest)&&ValidKey(r.Key)&&r.Data!=null&&!string.IsNullOrWhiteSpace(r.Data.Kind)&&r.Data.Kind.Length<=100&& (r.Data.Description??"").Length<=1500&&new[]{r.Data.Tags,r.Data.Materials,r.Data.Colors}.All(a=>a!=null&&a.Length<=40&&a.All(x=>x!=null&&x.Length<=100));
  void Load(){if(items!=null)return;items=new Dictionary<string,VisionRecord>(StringComparer.Ordinal);if(!File.Exists(path))return;foreach(string line in File.ReadLines(path))try{if(line.Length>24000)continue;var r=json.Deserialize<VisionRecord>(line);if(Valid(r))items[Id(r.Digest,r.Key)]=r;}catch(ArgumentException){}catch(InvalidOperationException){}}
  internal VisionDescription Get(string digest,string key){if(!HashLike(digest)||!ValidKey(key))return null;lock(gate){Load();return items.TryGetValue(Id(digest,key),out var r)?r.Data:null;}}
  internal int Count(string digest){lock(gate){Load();return items.Values.Count(r=>r.Digest==digest);}}
  void Add(VisionRecord r){if(!Valid(r))throw new InvalidDataException("Invalid AI description.");lock(gate){Load();string k=Id(r.Digest,r.Key);if(items.ContainsKey(k))return;Directory.CreateDirectory(Path.GetDirectoryName(path));File.AppendAllText(path,"\n"+json.Serialize(r)+"\n",new UTF8Encoding(false));items[k]=r;}}
  internal static string TextureKey(Asset a)=>HashLike(a?.Hash)?"T:"+a.Hash:null;
  internal static string ModelKey(ModelEntry m)=>HashLike(m?.VisualKey)?"M:"+m.VisualKey:null;
  internal VisionTarget Target(Asset a)=>new VisionTarget{Name=Path.GetFileName(a.Path),Key=TextureKey(a),Images=token=>{token.ThrowIfCancellationRequested();var info=new FileInfo(a.Path);if(info.Length!=a.Bytes||info.LastWriteTimeUtc.Ticks!=a.Modified)throw new IOException("Asset changed; rescan the library.");using(var f=File.OpenRead(a.Path))using(var img=Image.FromStream(f,false,false))return new[]{Encode(img)};}};
  internal VisionTarget Target(ModelEntry m)=>new VisionTarget{Name=m.Name,Key=ModelKey(m),ResolveKey=token=>{m.VisualKey=ModelVisualCache.Fingerprint(m,new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase),token);return ModelKey(m);},Images=token=>{
   var d=DffReader.Read(m.Path,token,ModelRenderData.IsVehicle(m.Category),false,true,false,m.Category=="Skins");var geometry=ModelRenderData.Build(d.Variant(),m.Category,100000,token,m.PlayerPart,m.Name);ModelTextureLoader.Load(geometry,m,token,768);var angle=geometry.Angle;
   using(var front=ModelBitmap.Create(geometry,angle,448,448,1,0,0,token,false,false,true,true))
   using(var other=ModelBitmap.Create(geometry,new ModelAngle(angle.Yaw+(float)Math.PI*.75f,angle.Pitch),448,448,1,0,0,token,false,false,true,true))return new[]{Encode(front),Encode(other)};
  }};
  static string Encode(Image img){using(var b=new Bitmap(Math.Max(1,(int)(img.Width*Math.Min(1,768.0/Math.Max(img.Width,img.Height)))),Math.Max(1,(int)(img.Height*Math.Min(1,768.0/Math.Max(img.Width,img.Height)))))){using(var g=Graphics.FromImage(b)){g.Clear(Color.FromArgb(36,43,48));g.DrawImage(img,0,0,b.Width,b.Height);}using(var buf=new MemoryStream()){b.Save(buf,ImageFormat.Png);return Convert.ToBase64String(buf.ToArray());}}}
  static object Schema(){var str=new {type="string",maxLength=80};var tags=new {type="array",items=str,maxItems=10};var materials=new {type="array",items=str,maxItems=5};return new {type="object",properties=new {kind=str,description=new{type="string",maxLength=240},tags,materials,colors=materials},required=new[]{"kind","description","tags","materials","colors"},additionalProperties=false};}
  internal int Analyze(IEnumerable<VisionTarget> targets,string digest,bool gpu,CancellationToken token,Action<int,int,string> progress){
   var list=targets.ToArray();int done=0,failed=0;PortableVisionSession session=null;try{foreach(var asset in list){token.ThrowIfCancellationRequested();progress(done,list.Length,asset.Name);var key=asset.Key;
    try{if(!ValidKey(key)&&asset.ResolveKey!=null)key=asset.Key=asset.ResolveKey(token);if(!ValidKey(key)){failed++;continue;}if(Get(digest,key)!=null)continue;
     var prompt="You are indexing low resolution video game assets. "+(key.StartsWith("T:")?"This is a material texture, not a photograph of a scene. Identify its actual surface and use, distinguish roads from walls or floors, sand from dirt or concrete. Include both materials in a genuine blend.":"These two images are views of the SAME 3D asset. Identify object type and visible components, distinguish standalone boulders from rocky terrain, fences from buildings, etc.")+" Describe only visible evidence. Do not list hypothetical or absent items. Return JSON with kind (short object or surface type), description (one factual sentence), tags (positive search concepts, singular preferred), materials (visible materials), colors (dominant colors). Use no more than 8 distinct tags, 4 materials and 4 colors. No repetitions. Use empty arrays if unsure. No negative tags, no guesses about names. "+PromptVersion;
     string[] images;try{images=asset.Images(token);}catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException||ex is System.Runtime.InteropServices.ExternalException){failed++;continue;}
     if(session==null)session=Runtime.Start(gpu,token,message=>progress(done,list.Length,message));
     string answer;try{answer=session.Describe(prompt,images,Schema(),token);}catch(Exception ex) when(session.Gpu&&!token.IsCancellationRequested&&(ex is IOException||ex is System.Net.WebException)){session.Dispose();session=null;progress(done,list.Length,"GPU inference failed; retrying on CPU…");session=Runtime.Start(false,token,message=>progress(done,list.Length,message));answer=session.Describe(prompt,images,Schema(),token);}var desc=json.Deserialize<VisionDescription>(answer);Add(new VisionRecord{Model=PortableVisionPlan.Model,Digest=digest,Key=key,Data=desc});
    }catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is InvalidDataException||ex is System.Runtime.InteropServices.ExternalException){failed++;}
    finally{done++;progress(done,list.Length,asset.Name);}
   }return failed;}finally{session?.Dispose();}
  }
  internal void Export(string dest,string digest){lock(gate){Load();File.WriteAllLines(dest,items.Values.Where(r=>r.Digest==digest).Select(r=>json.Serialize(r)),new UTF8Encoding(false));}}
  internal string DigestFromFile(string src,string model){if(new FileInfo(src).Length>128L*1024*1024)throw new IOException("Index file too large.");foreach(var line in File.ReadLines(src)){if(line.Length>24000)continue;try{var r=json.Deserialize<VisionRecord>(line);if(Valid(r)&&r.Model==model)return r.Digest;}catch(ArgumentException){}catch(InvalidOperationException){}}throw new InvalidDataException("No valid descriptions for the selected AI model found.");}
  internal int Import(string src,string model,string digest){int count=0;if(new FileInfo(src).Length>128L*1024*1024)throw new IOException("Index file too large.");foreach(var line in File.ReadLines(src)){if(line.Length>24000)continue;try{var r=json.Deserialize<VisionRecord>(line);if(Valid(r)&&r.Model==model&&r.Digest==digest&&Get(digest,r.Key)==null){Add(r);count++;}}catch(ArgumentException){}catch(InvalidOperationException){}}return count;}
 }
}
