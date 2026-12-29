using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 internal static class ModelThumbDiskCache {
  static readonly string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Data","Model thumbnails v33");
  static int pruned;
  static string FileStamp(string p){try{ArchiveIO.Stat(p,out var size,out var ticks);return p+"|"+size+"|"+ticks;}catch{return p+"|missing";}}
  internal static string PathFor(ModelEntry entry,string key){
   // Standalone loose PNG folders may change independently from the DFF.
   // Avoid persisting these until their material-specific source is tracked.
   if(entry.TextureDictionaries.Length==0)return null;
   string text=key+(entry.PlayerPart?"|clothing-v34":"")+"|"+string.Join("|",entry.TextureDictionaries.Select(FileStamp));
   using(var sha=AssetFingerprint.Create())return Path.Combine(root,BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","")+".png");
  }
  internal static Bitmap Read(string path){if(path==null||!File.Exists(path))return null;try{using(var b=new Bitmap(path))return new Bitmap(b);}catch{return null;}}
  internal static void Save(string path,Bitmap image){
   if(path==null||image==null)return;try{
    Directory.CreateDirectory(root);
    if(Interlocked.Exchange(ref pruned,1)==0||Environment.TickCount%97==0)Prune();
    string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{image.Save(temp,ImageFormat.Png);if(!File.Exists(path))File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}
   }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Runtime.InteropServices.ExternalException){}
  }
  static void Prune(){var files=new DirectoryInfo(root).GetFiles("*.png").OrderByDescending(f=>f.LastWriteTimeUtc).ToArray();long bytes=0;int n=0;foreach(var f in files){bytes+=f.Length;n++;if(bytes>64L*1024*1024||n>5000)try{f.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}}}
 }
}
