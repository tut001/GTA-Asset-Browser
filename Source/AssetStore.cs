using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Web.Script.Serialization;

namespace ThorAssetLibrary {
 public sealed partial class Store {
  JavaScriptSerializer Serializer() {return new JavaScriptSerializer {MaxJsonLength=int.MaxValue, RecursionLimit=64};}
  public bool RecoveredFromBackup {get;private set;}
  string CompactPath=>Path.Combine(DataDir,"library-v2.bin");
  public LibraryData Load() {
   LibraryData Parse(string json){
    var parsed=Serializer().Deserialize<LibraryData>(json);
    if(parsed!=null&&parsed.Schema!=1)throw new NotSupportedException("Unsupported library database version.");
    if(parsed==null||parsed.Assets==null||parsed.Folders==null)throw new InvalidDataException("Damaged library database.");
    return parsed;
   }
   if(File.Exists(CompactPath)||File.Exists(CompactPath+".bak")){
    LibraryData compact;
    try{compact=LibraryBinaryIndex.Read(CompactPath,Parse);}
    catch(Exception ex) when(ex is IOException||ex is InvalidDataException||ex is ArgumentException||ex is InvalidOperationException||ex is FormatException){if(!File.Exists(CompactPath+".bak"))throw;compact=LibraryBinaryIndex.Read(CompactPath+".bak",Parse);RecoveredFromBackup=true;}
    BrowserDefaults.NormalizeFolders(compact);return compact;
   }
   bool recovered;var data=LibraryIndexRecovery.Read(IndexPath,Parse,()=>new LibraryData(),out recovered);RecoveredFromBackup=recovered;
   if(BrowserDefaults.Unassigned(data).Count>0&&File.Exists(IndexPath+".bak")){
    try {var prior=Parse(File.ReadAllText(IndexPath+".bak"));BrowserDefaults.RecoverRoots(data,prior.Folders);}
    catch(IOException){}catch(InvalidDataException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}catch(NotSupportedException){}
   }
   // The index already stores the LOD source from discovery/last rescan.
   // Do not reopen GTA game IPL data or association manifests during startup.
   // Rescan refreshes this metadata along with other indexed information.
   BrowserDefaults.NormalizeFolders(data);
   if(!recovered&&File.Exists(IndexPath))try{Save(data);}catch(IOException){}catch(UnauthorizedAccessException){}
   return data;
  }
  public void Save(LibraryData data) {
   // Keep the legacy JSON unchanged for recovery/downgrade. The compact
   // binary is authoritative once committed and avoids per-asset reflection.
   string temp=CompactPath+".tmp";
   LibraryBinaryIndex.Write(temp,data,d=>Serializer().Serialize(d));
   LibraryIndexRecovery.Commit(temp,CompactPath,RecoveredFromBackup);RecoveredFromBackup=false;
  }
  int thumbWrites;
  public string ThumbPath(Asset a) { return Path.Combine(ThumbDir,a.Thumb??""); }
  // Stage 2: complete metadata with a bounded worker pool; no thumbnail writes.
  public void Analyze(List<Asset> pending,CancellationToken token,Action<Asset> completed,Action<string> failed) {
   Parallel.ForEach(pending,new ParallelOptions{CancellationToken=token,MaxDegreeOfParallelism=1},a=>{
    try{completed(ReadMetadata(a,token));}
    catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is System.Runtime.InteropServices.ExternalException||e is OutOfMemoryException){failed(a.Path+": "+e.Message);}
   });
  }
  static Asset ReadMetadata(Asset initial,CancellationToken token) {
   var a=new Asset{Path=initial.Path,Bytes=initial.Bytes,Modified=initial.Modified,Format=initial.Format,Thumb=initial.Thumb,LodSource=initial.LodSource,SeamlessAxesV2=initial.SeamlessAxesV2};
   var fi=new FileInfo(a.Path);
   if(fi.Length!=a.Bytes||fi.LastWriteTimeUtc.Ticks!=a.Modified)throw new IOException("File changed during scan; rescan.");
   using(var file=new FileStream(a.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
   using(var stream=a.Bytes<=1024*1024?ReadSmall(file,a.Bytes):(Stream)file) {
    using(var sha=AssetFingerprint.Create())a.Hash=Hex(sha.ComputeHash(stream));
    token.ThrowIfCancellationRequested();stream.Position=0;
    using(var img=Image.FromStream(stream,false,false)) {
     a.Width=img.Width;a.Height=img.Height;
     if((long)a.Width*a.Height>100000000)throw new ArgumentException("Image exceeds 100 megapixel safety limit.");
     bool couldAlpha=Image.IsAlphaPixelFormat(img.PixelFormat)||(img.Flags&((int)ImageFlags.HasAlpha|(int)ImageFlags.HasTranslucent))!=0||(img.PixelFormat&PixelFormat.Indexed)!=0;
     if(couldAlpha)using(var pixels=new Bitmap(a.Width,a.Height,PixelFormat.Format32bppArgb)){
      using(var g=Graphics.FromImage(pixels)){g.CompositingMode=CompositingMode.SourceCopy;g.DrawImage(img,new Rectangle(0,0,a.Width,a.Height));}
      a.Transparent=HasTransparency(pixels,token);
     }
    }
   }
   fi.Refresh();if(fi.Length!=a.Bytes||fi.LastWriteTimeUtc.Ticks!=a.Modified)throw new IOException("File changed during scan; rescan.");
   return a;
  }
  // Most GTA textures are small: read each file once, then hash/decode the memory buffer.
  static Stream ReadSmall(Stream file,long expected){
   var bytes=new byte[(int)expected];int n=0,read;
   while(n<bytes.Length&&(read=file.Read(bytes,n,bytes.Length-n))>0)n+=read;
   if(n!=bytes.Length||file.ReadByte()!=-1)throw new IOException("File changed during scan; rescan.");
   return new MemoryStream(bytes,false);
  }
  // Sidebar preview from the source pixels, independent of the thumbnail cache.
  public Bitmap LoadRawPreview(Asset a){
   var direct=ArchiveIO.Texture(a.Path);if(direct!=null)return GtaTxd.ToBitmap(direct);
   using(var stream=new FileStream(a.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
   using(var img=Image.FromStream(stream,false,false)){
    if((long)img.Width*img.Height>100000000)return null;
    if(img.Width<=2048&&img.Height<=2048)return new Bitmap(img);
    double scale=Math.Min(2048.0/img.Width,2048.0/img.Height);
    var bitmap=new Bitmap(Math.Max(1,(int)Math.Round(img.Width*scale)),Math.Max(1,(int)Math.Round(img.Height*scale)),PixelFormat.Format32bppArgb);
    try{using(var g=Graphics.FromImage(bitmap)){g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(img,new Rectangle(0,0,bitmap.Width,bitmap.Height),0,0,img.Width,img.Height,GraphicsUnit.Pixel);}return bitmap;}catch{bitmap.Dispose();throw;}
   }
  }
  // Called only by the thumbnail worker, never by the grid's paint handler.
  public Bitmap LoadOrCreateThumbnail(Asset a){
   string dest=ThumbPath(a);
   if(File.Exists(dest))try{using(var cached=Image.FromFile(dest))return new Bitmap(cached);}catch{try{File.Delete(dest);}catch{}}
   var direct=ArchiveIO.Texture(a.Path);if(direct!=null){using(var original=GtaTxd.ToBitmap(direct)){if(original.Width<=256&&original.Height<=256)return new Bitmap(original);double ratio=Math.Min(256.0/original.Width,256.0/original.Height);return new Bitmap(original,Math.Max(1,(int)(original.Width*ratio)),Math.Max(1,(int)(original.Height*ratio)));}}
   var fi=new FileInfo(a.Path);if(fi.Length!=a.Bytes||fi.LastWriteTimeUtc.Ticks!=a.Modified)return null;
   using(var stream=new FileStream(a.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
   using(var img=Image.FromStream(stream,false,false)){
    if((long)img.Width*img.Height>100000000)return null;
    // Small source textures already are thumbnail-sized: decode once, avoid resize and PNG re-encode.
    if(img.Width<=256&&img.Height<=256)return new Bitmap(img);
    double s=Math.Min(1,Math.Min(256.0/img.Width,256.0/img.Height));int w=Math.Max(1,(int)Math.Round(img.Width*s)),h=Math.Max(1,(int)Math.Round(img.Height*s));
    var thumb=new Bitmap(w,h,PixelFormat.Format32bppArgb);
    try{
     using(var g=Graphics.FromImage(thumb)){g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.HighQualityBilinear;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.DrawImage(img,new Rectangle(0,0,w,h));}
     try{
      string tmp=dest+".tmp";thumb.Save(tmp,ImageFormat.Png);if(!File.Exists(dest)){File.Move(tmp,dest);if(Interlocked.Increment(ref thumbWrites)%128==0)CacheStorage.Prune(ThumbDir,CacheStorage.TextureBudget,10000,CancellationToken.None);}else File.Delete(tmp);
     }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Runtime.InteropServices.ExternalException){}
     return thumb;
    }catch{thumb.Dispose();throw;}
   }
  }
  // On-demand legacy-index check: same thumbnail pixels/rules as the visible badge.
  internal int? CheckSeamless(Asset a){
   if(!SeamlessRules.Eligible(a.Path))return 0;try{using(var b=LoadOrCreateThumbnail(a))return b==null?(int?)null:SeamlessRules.Detect(b.Width,b.Height,(x,y)=>b.GetPixel(x,y).ToArgb());}
   catch(Exception e) when(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is System.Runtime.InteropServices.ExternalException||e is OutOfMemoryException){return null;}
  }
  static bool HasTransparency(Bitmap b,CancellationToken token) {
   var rect=new Rectangle(0,0,b.Width,b.Height);var data=b.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try {var row=new byte[b.Width*4];for(int y=0;y<b.Height;y++){if((y&127)==0)token.ThrowIfCancellationRequested();System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);for(int x=3;x<row.Length;x+=4) if(row[x]!=255)return true;}return false;}
   finally {b.UnlockBits(data);}
  }
 }
}
