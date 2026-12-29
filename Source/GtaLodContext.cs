using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 // Classification is local metadata, never a resolution or visual-quality guess.
 // Cache by directory so a large library does not repeatedly read manifests.
 public sealed class GtaLodContext {
  const string Manifest="Asset associations.tsv", IplModels="LOD models.txt", StreamModels="LOD streaming models.txt";
  static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
  readonly Dictionary<string,string> classification=new Dictionary<string,string>(CI);
  readonly Dictionary<string,string> roots=new Dictionary<string,string>(CI);
  readonly Dictionary<string,Dictionary<string,string>> manifests=new Dictionary<string,Dictionary<string,string>>(CI);
  readonly string gameRoot,generatedRoot;
  readonly CancellationToken token;
  readonly bool scanArchives;
  public GtaLodContext(string gameRoot=null,string generatedRoot=null,CancellationToken token=default(CancellationToken),bool scanArchives=true){
   this.gameRoot=gameRoot;this.generatedRoot=generatedRoot;this.token=token;this.scanArchives=scanArchives;
  }
  static bool HasLod(string name)=>!string.IsNullOrEmpty(name)&&name.IndexOf("lod",StringComparison.OrdinalIgnoreCase)>=0;
  static bool IoError(Exception ex)=>ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException||ex is NotSupportedException;
  static string Name(string path)=>Path.GetFileNameWithoutExtension(path??"");
  public string ForPath(string path){
   if(string.IsNullOrEmpty(path))return null;
   string dir=Path.GetDirectoryName(path);if(string.IsNullOrEmpty(dir))return null;
   string result;if(classification.TryGetValue(dir,out result))return result;
   token.ThrowIfCancellationRequested();
   // TXD Workshop/Magic TXD-style named .txd folders, and our generated Textures/TXD folders.
   string parent=Path.GetDirectoryName(dir);
   bool txdFolder=Path.GetExtension(dir).Equals(".txd",StringComparison.OrdinalIgnoreCase);
   bool textureLayout=parent!=null&&CI.Equals(Path.GetFileName(parent),"Textures");
   if(txdFolder||textureLayout){
    if(HasLod(txdFolder?Name(dir):Path.GetFileName(dir)))result="LOD texture dictionary: "+Path.GetFileName(dir);
    else if(textureLayout){
     string root=FindRoot(Path.GetDirectoryName(parent));
     if(root!=null){Dictionary<string,string> map;if(!manifests.TryGetValue(root,out map))manifests[root]=map=ReadManifest(root);
      map.TryGetValue(dir,out result);
     }
    }
   }
   classification[dir]=result;return result;
  }
  string FindRoot(string dir){
   if(string.IsNullOrEmpty(dir))return null;string root;
   if(roots.TryGetValue(dir,out root))return root;
   token.ThrowIfCancellationRequested();
   if(File.Exists(Path.Combine(dir,Manifest)))root=dir;
   else {string parent=Path.GetDirectoryName(dir);root=CI.Equals(parent,dir)?null:FindRoot(parent);}
   roots[dir]=root;return root;
  }
  Dictionary<string,string> ReadManifest(string root){
   var map=new Dictionary<string,string>(CI);
   var lodModels=new HashSet<string>(CI);
   try{
    string sidecar=Path.Combine(root,IplModels);
    if(File.Exists(sidecar))foreach(var name in File.ReadLines(sidecar)){token.ThrowIfCancellationRequested();if(GtaArchive.SafeName(name))lodModels.Add(name);}
    string streamSidecar=Path.Combine(root,StreamModels);
    if(File.Exists(streamSidecar))foreach(var name in File.ReadLines(streamSidecar)){token.ThrowIfCancellationRequested();if(GtaArchive.SafeName(name))lodModels.Add(name);}
    if(!string.IsNullOrEmpty(generatedRoot)&&CI.Equals(root.TrimEnd(Path.DirectorySeparatorChar),generatedRoot.TrimEnd(Path.DirectorySeparatorChar))&&!string.IsNullOrEmpty(gameRoot)&&Directory.Exists(gameRoot))
    {
     var evidence=ReadGameIplTargets(gameRoot,token,scanArchives);lodModels.UnionWith(evidence);
     if(scanArchives)try{File.WriteAllLines(streamSidecar,lodModels.OrderBy(n=>n,CI),Encoding.UTF8);}catch(Exception e) when(IoError(e)){}
    }
    var models=new Dictionary<string,int>(CI); // bit 1 = known LOD model, bit 2 = ordinary/unknown model
    var dictionaries=new List<string[]>();
    foreach(var line in File.ReadLines(Path.Combine(root,Manifest)).Skip(1)){
     token.ThrowIfCancellationRequested();var p=line.Split('\t');if(p.Length!=6||string.IsNullOrEmpty(p[4]))continue;
     if(p[0]=="DFF"){string model=Name(p[2]),dict=p[4];int usage;models.TryGetValue(dict,out usage);
      models[dict]=usage|((HasLod(model)||lodModels.Contains(model))?1:2);
     }else if(p[0]=="TXD")dictionaries.Add(p);
    }
    var legacyFolders=Directory.EnumerateDirectories(root,"PNG extraction test*").ToArray();
    foreach(var p in dictionaries){
     token.ThrowIfCancellationRequested();string path=GtaImport.SafeLocal(root,p[5]);if(path==null||!Path.GetExtension(path).Equals(".txd",StringComparison.OrdinalIgnoreCase))continue;
     string folder=Path.GetDirectoryName(path);
     if(!CI.Equals(Path.GetFileName(folder),"Texture dictionaries"))continue;
     int usage;models.TryGetValue(p[4],out usage);
     string reason=HasLod(p[4])?"LOD texture dictionary: "+p[4]:usage==1?"TXD used only by known LOD models: "+p[4]:null;
     if(reason==null)continue;
     string category=Path.GetDirectoryName(folder);
     map[Path.Combine(category,"Textures",Name(path))]=reason;
     // An older bounded extraction placed textures under a separate PNG test folder.
     string relative=category.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
     if(!string.IsNullOrEmpty(relative))foreach(var legacy in legacyFolders)
      map[Path.Combine(legacy,relative,"Textures",Name(path))]=reason;
    }
   }catch(Exception e) when(IoError(e)){/* partial/unavailable optional metadata must not block browsing */}
   return map;
  }
  // The text IPL's final field points to an instance ordinal, not an object ID.
  // Never treat -1, a malformed row, or an out-of-range index as proof of LOD.
  static List<Tuple<string,int>> ParseTextIplInstances(IEnumerable<string> lines,CancellationToken token){
   var instances=new List<Tuple<string,int>>();bool inst=false;
   foreach(string raw in lines){
    token.ThrowIfCancellationRequested();string line=raw.Split('#')[0].Trim();if(line.Length==0)continue;
    if(CI.Equals(line,"inst")){inst=true;continue;}if(CI.Equals(line,"end")){inst=false;continue;}if(!inst)continue;
    var fields=line.Split(',');int id,lod;
    if(fields.Length==11&&int.TryParse(fields[0],out id)&&GtaArchive.SafeName(fields[1].Trim())&&int.TryParse(fields[10],out lod))instances.Add(Tuple.Create(fields[1].Trim(),lod));
    else instances.Add(null); // retain slot, never shift subsequent indices
   }
   return instances;
  }
  internal static HashSet<string> ParseTextIplTargets(IEnumerable<string> lines,CancellationToken token){
   return TextTargets(ParseTextIplInstances(lines,token),token);
  }
  static HashSet<string> TextTargets(List<Tuple<string,int>> instances,CancellationToken token){
   var result=new HashSet<string>(CI);
   for(int i=0;i<instances.Count;i++){token.ThrowIfCancellationRequested();var v=instances[i];if(v!=null&&v.Item2>=0&&v.Item2<instances.Count&&v.Item2!=i&&instances[v.Item2]!=null)result.Add(instances[v.Item2].Item1);}
   return result;
  }
  internal static HashSet<string> ReadTextIplTargets(IEnumerable<string> files,CancellationToken token){
   var result=new HashSet<string>(CI);
   foreach(string file in files){
    token.ThrowIfCancellationRequested();
    try{
     using(var f=File.OpenRead(file)){if(f.Length>64L*1024*1024)continue;byte[] first=new byte[4];int n=f.Read(first,0,4);if(n==4&&(Encoding.ASCII.GetString(first)=="bnry"||first.Any(x=>x==0)))continue;}
     result.UnionWith(ParseTextIplTargets(File.ReadLines(file),token));
    }catch(Exception e) when(IoError(e)){}
   }
   return result;
  }
  // Binary streaming IPLs refer to instance ordinals in their parent text IPL.
  internal static HashSet<string> ParseBinaryIplTargets(byte[] bytes,int used,List<Tuple<string,int>> parent,CancellationToken token){
   var result=new HashSet<string>(CI);
   if(bytes==null||used>bytes.Length||used<76||Encoding.ASCII.GetString(bytes,0,4)!="bnry")return result;
   uint count=BitConverter.ToUInt32(bytes,4),offset=BitConverter.ToUInt32(bytes,28);
   if(count>1000000||offset<76||offset>used||40L*count>used-offset)return result;
   for(int i=0;i<count;i++){
    token.ThrowIfCancellationRequested();int index=BitConverter.ToInt32(bytes,(int)offset+i*40+36);
    if(index>=0&&index<parent.Count&&parent[index]!=null)result.Add(parent[index].Item1);
   }
   return result;
  }
  internal static HashSet<string> ReadGameIplTargets(string gameRoot,CancellationToken token,bool includeStreaming=true){
   var paths=new HashSet<string>(CI);var archives=new HashSet<string>(CI);
   foreach(string name in new[]{"gta3.img","gta_int.img","player.img"}){
    string path=Path.Combine(gameRoot,"models",name);if(File.Exists(path))archives.Add(path);
   }
   foreach(string dat in new[]{Path.Combine(gameRoot,"data","gta.dat"),Path.Combine(gameRoot,"data","default.dat")}){
    try{if(!File.Exists(dat))continue;foreach(var raw in File.ReadLines(dat)){
     token.ThrowIfCancellationRequested();string line=raw.Split('#')[0].Trim();int space=line.IndexOfAny(new[]{' ','\t'});
     if(space<0)continue;string kind=line.Substring(0,space);
     if(!CI.Equals(kind,"IPL")&&!CI.Equals(kind,"IMG"))continue;
     string path=GtaImport.SafeLocal(gameRoot,line.Substring(space+1));if(path!=null&&File.Exists(path)){
      if(CI.Equals(kind,"IPL"))paths.Add(path);else if(CI.Equals(Path.GetExtension(path),".img"))archives.Add(path);
     }
    }}catch(Exception e) when(IoError(e)){}
   }
   var result=new HashSet<string>(CI);
   var parents=new Dictionary<string,List<Tuple<string,int>>>(CI);
   foreach(string path in paths){
    token.ThrowIfCancellationRequested();
    try{
     using(var f=File.OpenRead(path)){if(f.Length>64L*1024*1024)continue;byte[] first=new byte[4];int n=f.Read(first,0,4);if(n==4&&(Encoding.ASCII.GetString(first)=="bnry"||first.Any(x=>x==0)))continue;}
     var instances=ParseTextIplInstances(File.ReadLines(path),token);
     result.UnionWith(TextTargets(instances,token));string name=Name(path);
     if(parents.ContainsKey(name))parents[name]=null;else parents[name]=instances; // ambiguous basename: no guessing
    }catch(Exception e) when(IoError(e)){}
   }
   if(!includeStreaming)return result;
   byte[] buffer=null;
   foreach(string archive in archives){
    token.ThrowIfCancellationRequested();
    try{
     using(var stream=File.OpenRead(archive)){
      foreach(var entry in GtaArchive.ReadDirectory(stream)){
       token.ThrowIfCancellationRequested();
       if(!CI.Equals(Path.GetExtension(entry.Name),".ipl")||entry.Size>64L*1024*1024)continue;
       var match=System.Text.RegularExpressions.Regex.Match(Name(entry.Name),@"^(.+)_stream[0-9]+$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
       List<Tuple<string,int>> parent;
       if(!match.Success||!parents.TryGetValue(match.Groups[1].Value,out parent)||parent==null)continue;
       try{
        int length=GtaArchive.ReadEntryInto(stream,entry,token,ref buffer);
        result.UnionWith(ParseBinaryIplTargets(buffer,length,parent,token));
       }catch(Exception e) when(IoError(e)||e is InvalidDataException){}
      }
     }
    }catch(Exception e) when(IoError(e)||e is InvalidDataException){}
   }
   return result;
  }
  internal static void SaveIplModels(string root,IEnumerable<string> files,CancellationToken token,string gameRoot=null){
   var result=gameRoot==null?ReadTextIplTargets(files,token):ReadGameIplTargets(gameRoot,token);
   File.WriteAllLines(Path.Combine(root,IplModels),result.OrderBy(n=>n,CI),Encoding.UTF8);
  }
 }
}
