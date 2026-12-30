using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
namespace ThorAssetLibrary {
 static class ModelTextureLoader {
  static readonly object gate=new object();
  static readonly Dictionary<string,Dictionary<string,ModelTexture>> rawCache=new Dictionary<string,Dictionary<string,ModelTexture>>();
  static readonly Dictionary<string,ModelTexture> pngCache=new Dictionary<string,ModelTexture>();
  static string Stamp(string path,int size){ArchiveIO.Stat(path,out var bytes,out var ticks);return path+"|"+size+"|"+bytes+"|"+ticks;}
  static Dictionary<string,ModelTexture> Raw(string path,int size,CancellationToken token){
   string key=Stamp(path,size);lock(gate)if(rawCache.TryGetValue(key,out var cached))return cached;
   var result=new Dictionary<string,ModelTexture>(StringComparer.OrdinalIgnoreCase);ArchiveIO.Stat(path,out var bytesSize,out var ticks);if(bytesSize>128L*1024*1024)return result;
   long bytes=0;foreach(var t in GtaTxd.Decode(ArchiveIO.ReadAllBytes(path),_=>{},token,2048)){
    double scale=Math.Min(1,size/(double)Math.Max(t.Width,t.Height));int w=Math.Max(1,(int)(t.Width*scale)),h=Math.Max(1,(int)(t.Height*scale));var pixels=new int[w*h];
    if(bytes+pixels.Length*4L>(size>=1024?64L:16L)*1024*1024)continue;
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){int at=((y*t.Height/h)*t.Width+x*t.Width/w)*4;pixels[y*w+x]=BitConverter.ToInt32(t.Bgra,at);}
    result[t.Name]=new ModelTexture{Width=w,Height=h,Pixels=pixels};bytes+=pixels.Length*4;
   }
   lock(gate){if(rawCache.Count>=12||rawCache.Values.Sum(x=>x.Values.Sum(y=>(long)y.Pixels.Length*4))>48*1024*1024)rawCache.Clear();rawCache[key]=result;}return result;
  }
  internal static ModelTexture LoadOverride(string path)=>Png(path,2048,false);
  static ModelTexture Png(string path,int maxSize,bool useCache=true){
   string key=Stamp(path,maxSize);if(useCache)lock(gate)if(pngCache.TryGetValue(key,out var cached))return cached;
   var direct=ArchiveIO.Texture(path);if(direct!=null){double ratio=Math.Min(1,(double)maxSize/Math.Max(direct.Width,direct.Height));int dw=Math.Max(1,(int)(direct.Width*ratio)),dh=Math.Max(1,(int)(direct.Height*ratio));var dp=new int[dw*dh];for(int y=0;y<dh;y++)for(int x=0;x<dw;x++)dp[y*dw+x]=BitConverter.ToInt32(direct.Bgra,((y*direct.Height/dh)*direct.Width+x*direct.Width/dw)*4);var directMap=new ModelTexture{Width=dw,Height=dh,Pixels=dp};lock(gate){if(pngCache.Count>=192)pngCache.Clear();pngCache[key]=directMap;}return directMap;}
   using(var f=ArchiveIO.OpenRead(path))using(var img=Image.FromStream(f,false,false)){
    if((long)img.Width*img.Height>100000000)return null;double scale=Math.Min(1,(double)maxSize/Math.Max(img.Width,img.Height));int w=Math.Max(1,(int)(img.Width*scale)),h=Math.Max(1,(int)(img.Height*scale));
    using(var b=new Bitmap(w,h,PixelFormat.Format32bppArgb)){using(var g=Graphics.FromImage(b)){g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.DrawImage(img,new Rectangle(0,0,w,h));}var pixels=new int[w*h];var bits=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);try{for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),pixels,y*w,w);}finally{b.UnlockBits(bits);}var result=new ModelTexture{Width=w,Height=h,Pixels=pixels};if(useCache)lock(gate){if(pngCache.Count>=192||pngCache.Values.Sum(x=>(long)x.Pixels.Length*4)>48*1024*1024)pngCache.Clear();pngCache[key]=result;}return result;}
   }
  }
  static ModelTexture FromFolder(string folder,string name,int size){if(string.IsNullOrEmpty(folder))return null;foreach(var ext in new[]{".png",".jpg",".bmp"}){string path=Path.Combine(folder,name+ext);if(ArchiveIO.Exists(path))try{return Png(path,size);}catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is ExternalException||ex is UnauthorizedAccessException){} }return null;}
  internal static int Load(ModelRenderData data,ModelEntry entry,CancellationToken token,int maxSize=512,string preferredTxd=null){
   var names=data.TextureNames??new string[0];data.TextureMaps=new ModelTexture[names.Length];if(names.Length==0&&!entry.PlayerPart)return 0;
   var folders=entry.TextureFolders.Length>0?entry.TextureFolders:(entry.TextureFolder!=null?new[]{entry.TextureFolder}:new[]{Path.GetDirectoryName(entry.Path)});
   if(entry.PlayerPart&&data.HasUvs){
    // CJ clothing changes material names at runtime. Resolve the associated
    // clothing dictionary before looking at placeholder DFF material names.
    foreach(var dict in (preferredTxd==null?entry.TextureDictionaries:new[]{preferredTxd})){token.ThrowIfCancellationRequested();try{
     var maps=Raw(dict,maxSize,token);if(maps.Count==0)continue;
     string stem=Path.GetFileNameWithoutExtension(dict);
     ModelTexture chosen=null;string chosenName=null;
     if(maps.TryGetValue(stem,out chosen))chosenName=stem;
     else if(maps.TryGetValue(entry.Name,out chosen))chosenName=entry.Name;
     else if(maps.Count==1){var pair=maps.First();chosen=pair.Value;chosenName=pair.Key;}
     else {var exact=names.Where(maps.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();if(exact.Length==1){chosenName=exact[0];chosen=maps[chosenName];}}
     if(chosen==null)continue;
     // Only single UV material or runtime placeholder models are eligible
     // for wholesale remapping; preserve real multi-material body parts.
     if(names.Length>1)continue;
     data.TextureNames=new[]{chosenName};data.TextureMaps=new[]{chosen};for(int i=0;i<data.Faces.Length;i++){var f=data.Faces[i];if(f.Texture>=0||names.Length==0){f.Texture=0;data.Faces[i]=f;}}return 1;
    }catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException||ex is InvalidDataException||ex is OverflowException){}}
    // If a remap is not safe, resolve original UV material names normally.
   }
   int loaded=0;long budget=0;
   for(int i=0;i<names.Length&&loaded<48;i++){token.ThrowIfCancellationRequested();string name=GtaArchive.SafePart(names[i]);ModelTexture map=null;
    foreach(var dict in (preferredTxd==null?entry.TextureDictionaries:new[]{preferredTxd})){token.ThrowIfCancellationRequested();
     var parent=Directory.GetParent(dict);string folder=parent?.Parent!=null&&parent.Name.Equals("Texture dictionaries",StringComparison.OrdinalIgnoreCase)?Path.Combine(parent.Parent.FullName,"Textures",Path.GetFileNameWithoutExtension(dict)):null;
     map=FromFolder(folder,name,maxSize);if(map!=null)break;
     try{if(Raw(dict,maxSize,token).TryGetValue(name,out map))break;}catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException||ex is InvalidDataException||ex is OverflowException){}
    }
    if(map==null)foreach(var folder in folders){map=FromFolder(folder,name,maxSize);if(map!=null)break;}
    if(map==null||budget+map.Pixels.Length*4L>(maxSize>=1024?64L:32L)*1024*1024)continue;data.TextureMaps[i]=map;loaded++;budget+=map.Pixels.Length*4L;
   }
   return loaded;
  }
 }
}
