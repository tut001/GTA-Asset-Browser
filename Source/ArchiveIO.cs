using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 // Logical paths are rooted in a private catalog directory, not extracted files.
 // All payload reads are bounded and use read-only original archives.
 internal static class ArchiveIO {
  internal const string CatalogName="Direct archive catalog.v1";
  internal sealed class Row {
   internal string Path,Source,Hash,BaseHash;internal long Offset,Size,SourceSize,Ticks;internal int Width,Height;internal bool Alpha;
   internal Asset Asset()=>new Asset{Path=Path,Bytes=Size,Modified=Ticks,Format="PNG",Width=Width,Height=Height,Transparent=Alpha,Hash=Hash,BaseHash=BaseHash,Thumb="img_"+Hash+".png"};
  }
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  static readonly ConcurrentDictionary<string,Row> rows=new ConcurrentDictionary<string,Row>(CI);
  static readonly ConcurrentDictionary<string,string[]> virtualFolders=new ConcurrentDictionary<string,string[]>(CI);
  static readonly ConcurrentDictionary<string,Row[]> roots=new ConcurrentDictionary<string,Row[]>(CI);
  internal static Func<GtaTxd.Texture,byte[]> PngEncoder;
  internal static bool IsCatalog(string root)=>File.Exists(Path.Combine(root,CatalogName));
  internal static bool IsVirtual(string path)=>path!=null&&rows.ContainsKey(path);
  internal static bool Exists(string path)=>path!=null&&(rows.ContainsKey(path)||File.Exists(path));
  internal static bool HasFolder(string path)=>virtualFolders.ContainsKey(path)||Directory.Exists(path);
  internal static IEnumerable<string> FolderFiles(string path)=>virtualFolders.TryGetValue(path,out var files)?files:Directory.Exists(path)?Directory.EnumerateFiles(path):Enumerable.Empty<string>();
  internal static bool IsMounted(string root)=>roots.ContainsKey(root);
  internal static IEnumerable<string> Models(string root)=>roots.TryGetValue(root,out var items)?items.Where(x=>x.Width==0&&x.Path.EndsWith(".dff",StringComparison.OrdinalIgnoreCase)).Select(x=>x.Path):Enumerable.Empty<string>();
  internal static IEnumerable<Asset> Textures(string root)=>roots.TryGetValue(root,out var items)?items.Where(x=>x.Width>0).Select(x=>x.Asset()):Enumerable.Empty<Asset>();
  internal static void Stat(string path,out long size,out long ticks){
   if(rows.TryGetValue(path,out var row)){size=row.Size;ticks=row.Ticks;return;}
   var f=new FileInfo(path);size=f.Length;ticks=f.LastWriteTimeUtc.Ticks;
  }
  internal static bool Matches(Asset a){try{Stat(a.Path,out var size,out var ticks);return size==a.Bytes&&ticks==a.Modified;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
  internal static string SourcePath(string path)=>rows.TryGetValue(path,out var row)?row.Source:path;
  sealed class ReaderSlot {internal readonly object Gate=new object();internal FileStream Stream;internal long Size,Ticks;}
  static readonly ConcurrentDictionary<string,ReaderSlot> readers=new ConcurrentDictionary<string,ReaderSlot>(CI);
  static byte[] Read(Row row){
   var slot=readers.GetOrAdd(row.Source,_=>new ReaderSlot());
   lock(slot.Gate){
    var info=new FileInfo(row.Source);
    if(info.Length!=row.SourceSize||info.LastWriteTimeUtc.Ticks!=row.Ticks){slot.Stream?.Dispose();slot.Stream=null;throw new IOException("IMG source changed. Add it again to refresh the catalog.");}
    if(slot.Stream==null||slot.Size!=row.SourceSize||slot.Ticks!=row.Ticks){slot.Stream?.Dispose();slot.Stream=new FileStream(row.Source,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536);slot.Size=row.SourceSize;slot.Ticks=row.Ticks;}
    var f=slot.Stream;
    if(row.Width==0)return GtaArchive.ReadEntry(f,new ImgEntry{Offset=row.Offset,Size=row.Size},CancellationToken.None);
    if(row.Size<88||row.Size>128L*1024*1024||row.Offset<0||row.Offset>f.Length-row.Size)throw new InvalidDataException("Invalid native texture range.");
    f.Position=row.Offset;var data=new byte[(int)row.Size];int at=0;while(at<data.Length){int n=f.Read(data,at,data.Length-at);if(n==0)throw new EndOfStreamException();at+=n;}return data;
   }
  }
  internal static void CloseReaders(){foreach(var slot in readers.Values)lock(slot.Gate){slot.Stream?.Dispose();slot.Stream=null;}}
  internal static GtaTxd.Texture Texture(string path)=>rows.TryGetValue(path,out var row)&&row.Width>0?GtaTxd.DecodeNative(Read(row)):null;
  internal static void PrepareIdentities(IEnumerable<Asset> assets,CancellationToken token,Action<int,int> progress){
   var direct=assets.Where(a=>IsVirtual(a.Path)&&a.IsAnalyzed()).ToList();
   var groups=direct.GroupBy(a=>a.Hash,StringComparer.OrdinalIgnoreCase).ToList();
   var ordered=groups.OrderBy(g=>rows[g.First().Path].Source,CI).ThenBy(g=>rows[g.First().Path].Offset).ToList();
   int n=0;using(var sha=System.Security.Cryptography.SHA256.Create())foreach(var group in ordered){
    token.ThrowIfCancellationRequested();string key=group.Select(a=>a.BaseHash).FirstOrDefault(k=>!string.IsNullOrEmpty(k));
    if(key==null)try{var row=rows[group.First().Path];var b=Read(row);key=GtaTxd.BaseFingerprint(b,0,b.Length,sha);}catch(Exception e) when(e is IOException||e is InvalidDataException||e is ArgumentException||e is OverflowException){}
    if(key!=null)foreach(var a in group)if(a.BaseHash==null)a.BaseHash=key;
    n++;if(n%512==0||n==ordered.Count)progress?.Invoke(n,ordered.Count);
   }
  }
  internal static List<Asset> DeduplicatePixels(List<Asset> ranked,CancellationToken token){
   var seen=new HashSet<string>(StringComparer.Ordinal);var result=new List<Asset>();
   foreach(var a in ranked){token.ThrowIfCancellationRequested();
    if(a.PixelHash==null&&IsVirtual(a.Path))try{a.PixelHash=GtaTxd.PixelFingerprint(Texture(a.Path));}catch(Exception e) when(e is IOException||e is InvalidDataException||e is ArgumentException||e is OverflowException){}
    if(seen.Add(a.PixelHash==null?"native:"+a.DuplicateHash():"pixel:"+a.PixelHash)||a.DuplicateHash()==null&&a.PixelHash==null)result.Add(a);
   }return result;
  }
  internal static byte[] ReadAllBytes(string path){if(!rows.TryGetValue(path,out var row))return File.ReadAllBytes(path);if(row.Width==0)return Read(row);if(PngEncoder==null)throw new IOException("PNG encoder unavailable.");return PngEncoder(GtaTxd.DecodeNative(Read(row)));}
  internal static Stream OpenRead(string path)=>IsVirtual(path)?(Stream)new MemoryStream(ReadAllBytes(path),false):new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536);
  internal static void Copy(string source,string target,bool overwrite){if(!IsVirtual(source)){File.Copy(source,target,overwrite);return;}using(var input=OpenRead(source))using(var output=new FileStream(target,overwrite?FileMode.Create:FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);}
  // File-drop operations need actual files. Materialize only explicitly copied assets.
  internal static string Materialize(string path){if(!IsVirtual(path))return File.Exists(path)?path:null;if(rows.TryGetValue(path,out var row)){var f=new FileInfo(row.Source);if(f.Length!=row.SourceSize||f.LastWriteTimeUtc.Ticks!=row.Ticks)throw new IOException("IMG source changed. Add it again.");}Directory.CreateDirectory(Path.GetDirectoryName(path));if(!File.Exists(path)){string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{Copy(path,tmp,false);try{File.Move(tmp,path);}catch(IOException){if(!File.Exists(path))throw;}}finally{if(File.Exists(tmp))File.Delete(tmp);}}return path;}
  internal static string[] MaterializeMany(IEnumerable<string> paths){return paths.Where(Exists).Select(Materialize).Where(p=>p!=null).ToArray();}
  // AI receives in-memory pixels rather than issuing tens of thousands of PNG writes.
  internal static object WorkerImage(string path){
   GtaTxd.Texture t;try{t=Texture(path);}catch(IOException){return null;}catch(InvalidDataException){return null;}catch(ArgumentException){return null;}catch(OverflowException){return null;}if(t==null)return path;
   // Limit wire size for giant mod textures; preserve aspect ratio and alpha.
   int scale=Math.Max(1,(Math.Max(t.Width,t.Height)+511)/512);if(scale==1)return new{width=t.Width,height=t.Height,bgra=Convert.ToBase64String(t.Bgra)};
   int w=Math.Max(1,t.Width/scale),h=Math.Max(1,t.Height/scale);var pixels=new byte[w*h*4];for(int y=0;y<h;y++)for(int x=0;x<w;x++)Buffer.BlockCopy(t.Bgra,((y*scale)*t.Width+x*scale)*4,pixels,(y*w+x)*4,4);
   return new{width=w,height=h,bgra=Convert.ToBase64String(pixels)};
  }
  internal sealed class Builder {
   readonly string root;readonly List<Row> entries=new List<Row>();readonly HashSet<string> paths=new HashSet<string>(CI);
   internal Builder(string root){this.root=root;}
   internal string Unique(string category,string type,string filename,string dict=null){string dir=Path.Combine(root,category.Replace('/',Path.DirectorySeparatorChar),type);if(dict!=null)dir=Path.Combine(dir,GtaArchive.SafePart(dict));string path=Path.Combine(dir,filename);if(paths.Add(path))return path;for(int i=2;;i++){path=Path.Combine(dir,Path.GetFileNameWithoutExtension(filename)+"_"+i+Path.GetExtension(filename));if(paths.Add(path))return path;}}
   internal void Raw(string path,string source,ImgEntry e,long size,long ticks){entries.Add(new Row{Path=path,Source=source,Offset=e.Offset,Size=e.Size,SourceSize=size,Ticks=ticks});}
   internal int Textures(string cat,string dict,string source,ImgEntry e,long size,long ticks,IEnumerable<GtaTxd.NativeInfo> textures){int n=0;foreach(var t in textures){var p=Unique(cat,"Textures",t.Name+".png",dict);entries.Add(new Row{Path=p,Source=source,Offset=e.Offset+t.Offset,Size=t.Length,SourceSize=size,Ticks=ticks,Width=t.Width,Height=t.Height,Alpha=t.Alpha,Hash=t.Hash,BaseHash=t.BaseHash});n++;}return n;}
   internal void Finish(){string file=Path.Combine(root,CatalogName),tmp=file+".tmp";using(var w=new BinaryWriter(File.Create(tmp),Encoding.UTF8)){
    w.Write(2);w.Write(entries.Count);foreach(var r in entries){w.Write(r.Path.Substring(root.Length+1));w.Write(r.Source);w.Write(r.Offset);w.Write(r.Size);w.Write(r.SourceSize);w.Write(r.Ticks);w.Write(r.Width);w.Write(r.Height);w.Write(r.Alpha);w.Write(r.Hash??"");w.Write(r.BaseHash??"");}}
    File.Move(tmp,file);
   }
  }
  internal static bool Register(string root){
   if(roots.ContainsKey(root))return true;if(!IsCatalog(root))return false;
   using(var r=new BinaryReader(File.OpenRead(Path.Combine(root,CatalogName)),Encoding.UTF8)){
    int version=r.ReadInt32();if(version!=1&&version!=2)throw new InvalidDataException("Unknown IMG catalog version.");int n=r.ReadInt32();if(n<0||n>2000000)throw new InvalidDataException("Invalid IMG catalog length.");var list=new List<Row>(n);
    for(int i=0;i<n;i++){string relative=r.ReadString(),p=GtaImport.SafeLocal(root,relative);if(p==null)throw new InvalidDataException("Invalid catalog path.");var row=new Row{Path=p,Source=r.ReadString(),Offset=r.ReadInt64(),Size=r.ReadInt64(),SourceSize=r.ReadInt64(),Ticks=r.ReadInt64(),Width=r.ReadInt32(),Height=r.ReadInt32(),Alpha=r.ReadBoolean(),Hash=r.ReadString()};if(version>=2){row.BaseHash=r.ReadString();if(row.BaseHash.Length==0)row.BaseHash=null;}if(row.Width>0&&(row.Hash.Length!=64||row.Width>4096||row.Height<1||row.Height>4096))throw new InvalidDataException("Invalid texture record.");list.Add(row);}
    foreach(var row in list)rows[row.Path]=row;foreach(var group in list.GroupBy(r=>Path.GetDirectoryName(r.Path),CI))virtualFolders[group.Key]=group.Select(r=>r.Path).ToArray();roots[root]=list.ToArray();return true;
   }
  }
 }
}
