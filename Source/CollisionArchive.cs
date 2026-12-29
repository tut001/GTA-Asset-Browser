using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 internal sealed class CollisionRecord {
  internal string Path,Name,Version,Container;internal long Offset,Length;
  internal string Label=>Name+" ("+Version+") · "+(Container??System.IO.Path.GetFileName(Path));
 }
 internal static class CollisionArchive {
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  internal static List<CollisionRecord> Read(Stream s,string path,long start,long length,string container,CancellationToken token){
   var rows=new List<CollisionRecord>();if(start<0||length<0||start>s.Length||length>s.Length-start)return rows;long end=start+length;
   using(var r=new BinaryReader(s,Encoding.ASCII,true))for(long at=start;at+32<=end;){
    token.ThrowIfCancellationRequested();s.Position=at;string magic=Encoding.ASCII.GetString(r.ReadBytes(4));
    if(magic!="COLL"&&magic!="COL2"&&magic!="COL3"&&magic!="COL4")break;
    long size=r.ReadUInt32()+8L;if(size<32||size>end-at||size>128L*1024*1024)break;
    byte[] name=r.ReadBytes(24);int n=Array.IndexOf(name,(byte)0,0,22);if(n<0)n=22;
    string label=Encoding.ASCII.GetString(name,0,n).Trim();
    if(GtaArchive.SafeName(label))rows.Add(new CollisionRecord{Path=path,Name=label,Version=magic,Container=container,Offset=at,Length=size});
    at+=size;
   }return rows;
  }
  internal static List<CollisionRecord> Embedded(string path,CancellationToken token){
   using(var s=ArchiveIO.OpenRead(path))using(var r=new BinaryReader(s,Encoding.ASCII,true)){
    var result=new List<CollisionRecord>();
    void Walk(long start,long end,int depth){if(depth>4)return;for(long at=start;at+12<=end;){
     token.ThrowIfCancellationRequested();s.Position=at;uint id=r.ReadUInt32();long count=r.ReadUInt32();r.ReadUInt32();long from=at+12,to=from+count;if(to>end)break;
     if(id==0x0253F2FA)result.AddRange(Read(s,path,from,count,"Embedded DFF",token));
     else if(id==0x10||id==0x03||id==0x1a||id==0x0f||id==0x14)Walk(from,to,depth+1);
     at=to;
    }}Walk(0,s.Length,0);return result;
   }
  }
  static IEnumerable<string> Files(string root,string pattern){
   if(string.IsNullOrEmpty(root)||!Directory.Exists(root))yield break;
   var stack=new Stack<string>();stack.Push(root);while(stack.Count>0){string d=stack.Pop();string[] files,dirs;try{files=Directory.GetFiles(d,pattern);dirs=Directory.GetDirectories(d);}catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
    foreach(var file in files)yield return file;foreach(var sub in dirs)try{if((File.GetAttributes(sub)&FileAttributes.ReparsePoint)==0)stack.Push(sub);}catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
  internal static List<CollisionRecord> Find(string model,string gameRoot,IEnumerable<string> roots,CancellationToken token){
   var embedded=Embedded(model,token);if(embedded.Count>0)return embedded;
   string name=Path.GetFileNameWithoutExtension(model);var matches=new List<CollisionRecord>();var seen=new HashSet<string>(CI);
   var searchRoots=roots.Concat(new[]{Path.GetDirectoryName(model),gameRoot}).Where(x=>!string.IsNullOrEmpty(x)&&Directory.Exists(x)).Distinct(CI).ToArray();
   foreach(var root in searchRoots)foreach(var path in Files(root,"*.col")){
    token.ThrowIfCancellationRequested();if(!seen.Add(path))continue;try{using(var f=File.OpenRead(path))matches.AddRange(Read(f,path,0,f.Length,null,token).Where(x=>CI.Equals(x.Name,name)));}catch(IOException){}catch(UnauthorizedAccessException){}
   }
   foreach(var root in searchRoots)foreach(var path in Files(root,"*.img")){
    token.ThrowIfCancellationRequested();if(!seen.Add(path))continue;
    try{using(var f=File.OpenRead(path))foreach(var e in GtaArchive.ReadDirectory(f).Where(e=>e.Name.EndsWith(".col",StringComparison.OrdinalIgnoreCase))){
     token.ThrowIfCancellationRequested();matches.AddRange(Read(f,path,e.Offset,e.Size,Path.GetFileName(path)+"/"+e.Name,token).Where(x=>CI.Equals(x.Name,name)));
    }}catch(IOException){}catch(UnauthorizedAccessException){}
   }
   return matches.OrderBy(x=>CI.Equals(Path.GetFileNameWithoutExtension(x.Path),name)?0:1).ThenBy(x=>x.Path,CI).ToList();
  }
  internal static void Copy(CollisionRecord record,string destination,CancellationToken token){
   using(var source=ArchiveIO.OpenRead(record.Path)){
    // Revalidate the exact record before exporting; never copy neighbouring entries.
    var current=Read(source,record.Path,record.Offset,record.Length,record.Container,token).FirstOrDefault();
    if(current==null||current.Length!=record.Length||!CI.Equals(current.Name,record.Name))throw new IOException("Collision source changed.");
    source.Position=record.Offset;using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write)){long left=record.Length;var buffer=new byte[65536];while(left>0){token.ThrowIfCancellationRequested();int n=source.Read(buffer,0,(int)Math.Min(left,buffer.Length));if(n==0)throw new EndOfStreamException();output.Write(buffer,0,n);left-=n;}}
   }
  }
 }
}
