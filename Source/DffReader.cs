using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 internal struct ModelPoint {
  internal float X,Y,Z;
  internal ModelPoint(float x,float y,float z){X=x;Y=y;Z=z;}
  public static ModelPoint operator +(ModelPoint a,ModelPoint b)=>new ModelPoint(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
  public static ModelPoint operator -(ModelPoint a,ModelPoint b)=>new ModelPoint(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
  public static ModelPoint operator *(ModelPoint a,float s)=>new ModelPoint(a.X*s,a.Y*s,a.Z*s);
  internal static float Dot(ModelPoint a,ModelPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
  internal static ModelPoint Cross(ModelPoint a,ModelPoint b)=>new ModelPoint(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
  internal ModelPoint Normalized(){double n=Math.Sqrt((double)X*X+(double)Y*Y+(double)Z*Z);return n>1e-20&&!double.IsInfinity(n)?this*(float)(1/n):default(ModelPoint);}
 }
 internal struct ModelUv {internal float U,V;internal ModelUv(float u,float v){U=u;V=v;}}
 internal struct ModelFace {internal int A,B,C,Material,Texture;internal ModelFace(int a,int b,int c,int material=0,int texture=-1){A=a;B=b;C=c;Material=material;Texture=texture;}}
 internal sealed class ModelMesh {internal ModelPoint[] Points,Normals;internal ModelUv[] Uvs;internal ModelFace[] Faces;internal int[] Colors;internal string[] Textures,MaterialTextures;internal int Extra;internal ModelPoint CharacterUp,CharacterSide;}
 internal sealed class ModelData {internal bool IsSkin,IsVehicle;internal readonly List<ModelMesh> Meshes=new List<ModelMesh>();internal int Vertices=>Meshes.Sum(x=>x.Points.Length);internal int Triangles=>Meshes.Sum(x=>x.Faces.Length);internal string[] Textures=>Meshes.SelectMany(m=>m.Textures).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x).ToArray();internal int[] Extras=>Meshes.Select(m=>m.Extra).Where(x=>x>0).Distinct().OrderBy(x=>x).ToArray();internal ModelData Variant(int extra=-1){if(extra<0)extra=Extras.FirstOrDefault();var d=new ModelData{IsSkin=IsSkin,IsVehicle=IsVehicle};d.Meshes.AddRange(Meshes.Where(m=>m.Extra==0||m.Extra==extra));return d;}}
 internal static class DffReader {
  struct Chunk {internal uint Type,Version;internal long Start,End;}
  struct Frame {
   internal ModelPoint X,Y,Z,P;internal int Parent;
   internal ModelPoint Vector(ModelPoint v)=>X*v.X+Y*v.Y+Z*v.Z;
   internal ModelPoint Transform(ModelPoint v)=>Vector(v)+P;
   internal ModelPoint Normal(ModelPoint v){var a=ModelPoint.Cross(Y,Z);var b=ModelPoint.Cross(Z,X);var c=ModelPoint.Cross(X,Y);float det=ModelPoint.Dot(X,a);return Math.Abs(det)>1e-12f?((a*v.X+b*v.Y+c*v.Z)*(det<0?-1:1)).Normalized():Vector(v).Normalized();}
   internal static Frame Identity=>new Frame{X=new ModelPoint(1,0,0),Y=new ModelPoint(0,1,0),Z=new ModelPoint(0,0,1),Parent=-1};
   internal Frame Combine(Frame child)=>new Frame{X=Vector(child.X),Y=Vector(child.Y),Z=Vector(child.Z),P=Transform(child.P),Parent=-1};
  }
  static InvalidDataException Bad(string msg)=>new InvalidDataException(msg);
  static void Require(BinaryReader r,long end,long n){if(n<0||r.BaseStream.Position>end-n)throw Bad("Truncated DFF section.");}
  static List<Chunk> Children(BinaryReader r,long start,long end){
   var chunks=new List<Chunk>();r.BaseStream.Position=start;
   while(end-r.BaseStream.Position>=12){uint type=r.ReadUInt32(),size=r.ReadUInt32(),version=r.ReadUInt32();long pos=r.BaseStream.Position;
    if(type==0&&size==0&&version==0)break;if(size>end-pos)throw Bad("Invalid DFF section size.");
    chunks.Add(new Chunk{Type=type,Start=pos,End=pos+size,Version=version});if(chunks.Count>100000)throw Bad("Too many DFF sections.");r.BaseStream.Position=pos+size;
   }return chunks;
  }
  static Chunk Find(List<Chunk> list,uint type){foreach(var c in list)if(c.Type==type)return c;throw Bad("Required DFF section is missing.");}
  static ModelPoint Point(BinaryReader r){float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle();if(float.IsNaN(x)||float.IsNaN(y)||float.IsNaN(z)||Math.Abs(x)>1e8||Math.Abs(y)>1e8||Math.Abs(z)>1e8)throw Bad("Invalid model coordinates.");return new ModelPoint(x,y,z);}
  static int Version(uint v)=>(int)((v&0xffff0000)!=0?(((v>>14)&0x3ff00)+0x30000)|((v>>16)&0x3f):v<<8);
  static ModelMesh Geometry(BinaryReader r,Chunk geometry,CancellationToken token,bool readMaterials,bool texturesEnabled){
   var children=Children(r,geometry.Start,geometry.End);var st=Find(children,1);r.BaseStream.Position=st.Start;Require(r,st.End,16);
   uint flags=r.ReadUInt32();int faces=r.ReadInt32(),verts=r.ReadInt32(),morphs=r.ReadInt32();
   if((flags&0x01000000)!=0)throw Bad("Console-native geometry is not supported.");
   if(verts<0||verts>500000||faces<0||faces>1000000||morphs<1||morphs>100)throw Bad("Invalid or oversized geometry.");
   int uv=(int)((flags>>16)&255);if(uv==0)uv=(flags&128)!=0?2:(flags&4)!=0?1:0;if(uv>8)throw Bad("Invalid UV count.");
   long skip=(Version(st.Version)<0x34000?12:0)+((flags&8)!=0?4L*verts:0);
   Require(r,st.End,skip+8L*uv*verts+8L*faces+24);r.BaseStream.Position+=skip;ModelUv[] uvs=null;
   if(uv>0&&texturesEnabled){uvs=new ModelUv[verts];for(int i=0;i<verts;i++){float u=r.ReadSingle(),v=r.ReadSingle();uvs[i]=new ModelUv(float.IsNaN(u)||float.IsInfinity(u)?0:u,float.IsNaN(v)||float.IsInfinity(v)?0:v);}r.BaseStream.Position+=8L*(uv-1)*verts;}else r.BaseStream.Position+=8L*uv*verts;
   var triangles=new List<ModelFace>(faces);for(int i=0;i<faces;i++){if((i&8191)==0)token.ThrowIfCancellationRequested();int b=r.ReadUInt16(),a=r.ReadUInt16();int material=r.ReadUInt16();int c=r.ReadUInt16();if(a>=verts||b>=verts||c>=verts)throw Bad("Invalid triangle index.");if(a!=b&&b!=c&&a!=c)triangles.Add(new ModelFace(a,b,c,material));}
   r.BaseStream.Position+=16;bool hasVertices=r.ReadUInt32()!=0;bool normals=r.ReadUInt32()!=0;if(!hasVertices)throw Bad("Geometry has no embedded vertices.");
   Require(r,st.End,12L*verts*(normals?2:1));var points=new ModelPoint[verts];for(int i=0;i<verts;i++){if((i&8191)==0)token.ThrowIfCancellationRequested();points[i]=Point(r);}
   ModelPoint[] vertexNormals=null;if(normals){vertexNormals=new ModelPoint[verts];for(int i=0;i<verts;i++){if((i&8191)==0)token.ThrowIfCancellationRequested();vertexNormals[i]=Point(r).Normalized();}}
   var textures=new List<string>();var colors=new List<int>();var materialTextures=new List<string>();if(readMaterials)foreach(var list in children.Where(x=>x.Type==8)){
    var sections=Children(r,list.Start,list.End);var materials=sections.Where(x=>x.Type==7).ToArray();var matList=sections.FirstOrDefault(x=>x.Type==1);
    var rawColors=new List<int>();var rawNames=new List<string>();foreach(var material in materials){var parts=Children(r,material.Start,material.End);var mat=parts.FirstOrDefault(x=>x.Type==1);int color=0xffffff;
     if(mat.Type==1&&mat.End-mat.Start>=8){r.BaseStream.Position=mat.Start+4;int red=r.ReadByte(),green=r.ReadByte(),blue=r.ReadByte();r.ReadByte();color=(red<<16)|(green<<8)|blue;}rawColors.Add(color);
     string diffuse=null;if(texturesEnabled)foreach(var texture in parts.Where(x=>x.Type==6)){var name=Children(r,texture.Start,texture.End).FirstOrDefault(x=>x.Type==2);if(name.Type==2&&name.End-name.Start<=4096){r.BaseStream.Position=name.Start;string value=Encoding.ASCII.GetString(r.ReadBytes((int)(name.End-name.Start))).Split('\0')[0].Trim();if(value.Length>0){textures.Add(value);if(diffuse==null)diffuse=value;}}}rawNames.Add(diffuse);
    }
    if(matList.Type==1){r.BaseStream.Position=matList.Start;Require(r,matList.End,4);int count=r.ReadInt32();if(count<0||count>65536)throw Bad("Invalid material count.");Require(r,matList.End,4L*count);int next=0;for(int i=0;i<count;i++){int refIndex=r.ReadInt32();if(refIndex>=0&&refIndex<colors.Count){colors.Add(colors[refIndex]);materialTextures.Add(materialTextures[refIndex]);}else if(next<rawColors.Count){colors.Add(rawColors[next]);materialTextures.Add(rawNames[next++]);}else{colors.Add(0xffffff);materialTextures.Add(null);}}}
    else{colors.AddRange(rawColors);materialTextures.AddRange(rawNames);}
   }
   return new ModelMesh{Points=points,Normals=vertexNormals,Uvs=uvs,Faces=triangles.ToArray(),Colors=colors.ToArray(),Textures=textures.ToArray(),MaterialTextures=materialTextures.ToArray()};
  }
  // Detect actual RenderWare skin/HAnim plugins instead of a cs filename prefix.
  internal static bool HasCharacterSkin(string path,CancellationToken token){
   try{using(var f=ArchiveIO.OpenRead(path))using(var r=new BinaryReader(f)){
    foreach(var c in Children(r,0,f.Length).Where(x=>x.Type==16)){token.ThrowIfCancellationRequested();if(ClumpHasSkin(r,c))return true;}
   }}catch(Exception ex) when(ex is IOException||ex is InvalidDataException||ex is ArgumentException||ex is UnauthorizedAccessException){}return false;
  }
  static bool ClumpHasSkin(BinaryReader r,Chunk c){
   foreach(var list in Children(r,c.Start,c.End).Where(x=>x.Type==26))foreach(var geom in Children(r,list.Start,list.End).Where(x=>x.Type==15))foreach(var ext in Children(r,geom.Start,geom.End).Where(x=>x.Type==3))if(Children(r,ext.Start,ext.End).Any(x=>x.Type==0x116))return true;
   return false;
  }
  static Dictionary<int,int> BoneIds(BinaryReader r,IEnumerable<Chunk> frameLists){
   var map=new Dictionary<int,int>();
   foreach(var fl in frameLists)foreach(var ext in Children(r,fl.Start,fl.End).Where(c=>c.Type==3))foreach(var h in Children(r,ext.Start,ext.End).Where(c=>c.Type==0x11e)){
    if(h.End-h.Start<20)continue;r.BaseStream.Position=h.Start;r.ReadInt32();r.ReadInt32();int n=r.ReadInt32();r.ReadInt32();r.ReadInt32();
    if(n<1||n>256||h.End-r.BaseStream.Position<12L*n)continue;
    for(int i=0;i<n;i++){int id=r.ReadInt32(),index=r.ReadInt32();r.ReadInt32();if(index>=0&&index<256)map[index]=id;}
   }return map;
  }
  static void CharacterAxes(BinaryReader r,Chunk geometry,ModelMesh mesh,Dictionary<int,int> ids,CancellationToken token){
   if(ids.Count==0||mesh.Points.Length<30)return;
   try{
    var skin=Children(r,geometry.Start,geometry.End).Where(c=>c.Type==3).SelectMany(c=>Children(r,c.Start,c.End)).FirstOrDefault(c=>c.Type==0x116);
    if(skin.Type==0||skin.End-skin.Start<4)return;r.BaseStream.Position=skin.Start;int bones=r.ReadByte(),used=r.ReadByte();r.ReadByte();r.ReadByte();int n=mesh.Points.Length;
    if(bones<1||used>bones||skin.End-r.BaseStream.Position<used+20L*n)return;
    r.BaseStream.Position+=used;var indexes=r.ReadBytes(n*4);var sums=new Dictionary<int,ModelPoint>();var weights=new Dictionary<int,float>();
    for(int i=0;i<n;i++){if((i&4095)==0)token.ThrowIfCancellationRequested();for(int j=0;j<4;j++){float weight=r.ReadSingle();if(!(weight>.10f&&weight<=1.001f)||!ids.TryGetValue(indexes[i*4+j],out int id))continue;sums.TryGetValue(id,out var sum);weights.TryGetValue(id,out float prior);sums[id]=sum+mesh.Points[i]*weight;weights[id]=prior+weight;}}
    bool Center(int[] wanted,out ModelPoint point){point=default(ModelPoint);float total=0;foreach(int id in wanted)if(weights.TryGetValue(id,out float w)){point+=sums[id];total+=w;}if(total<2)return false;point=point*(1/total);return true;}
    // HAnim IDs are semantic GTA bone identifiers, not array offsets.
    if(!Center(new[]{5},out var head)||!Center(new[]{43,44},out var footA)||!Center(new[]{53,54},out var footB))return;
    var up=head-(footA+footB)*.5f;float len=ModelPoint.Dot(up,up);
    if(len<.000001f)return;var side=footB-footA;
    if(Center(new[]{22,23},out var armA)&&Center(new[]{32,33},out var armB))side=armB-armA;
    side=side-up*(ModelPoint.Dot(side,up)/len);if(ModelPoint.Dot(side,side)<len*.003f)return;
    mesh.CharacterUp=up.Normalized();mesh.CharacterSide=side.Normalized();
   }catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is OverflowException){}
  }
  internal static ModelData Read(string path,CancellationToken token,bool hideVehicleVlo=false,bool thumbnail=false,bool showColors=true,bool texturedThumbnail=false,bool skin=false){
   using(var fs=ArchiveIO.OpenRead(path)){if(fs.Length>128L*1024*1024)throw Bad("Model exceeds the preview size limit.");if(fs.Length<=8*1024*1024){var bytes=new byte[(int)fs.Length];int offset=0;while(offset<bytes.Length){token.ThrowIfCancellationRequested();int read=fs.Read(bytes,offset,bytes.Length-offset);if(read==0)throw Bad("Truncated model.");offset+=read;}using(var mem=new MemoryStream(bytes,false))using(var r=new BinaryReader(mem))return Read(r,token,hideVehicleVlo,thumbnail,showColors,texturedThumbnail,skin);}using(var r=new BinaryReader(fs))return Read(r,token,hideVehicleVlo,thumbnail,showColors,texturedThumbnail,skin);}
  }
  internal static ModelData Read(BinaryReader r,CancellationToken token,bool hideVehicleVlo=false,bool thumbnail=false,bool showColors=true,bool texturedThumbnail=false,bool skin=false){
   var result=new ModelData();int totalVerts=0,totalFaces=0;
   var clumps=Children(r,0,r.BaseStream.Length).Where(x=>x.Type==16).ToArray();
   skin=skin||clumps.Any(c=>ClumpHasSkin(r,c));result.IsSkin=skin;
   if(skin&&clumps.Length>1){
    string Label(Chunk c){var names=new List<string>();foreach(var fl in Children(r,c.Start,c.End).Where(x=>x.Type==14))foreach(var ext in Children(r,fl.Start,fl.End).Where(x=>x.Type==3))foreach(var nm in Children(r,ext.Start,ext.End).Where(x=>x.Type==0x253f2fe&&x.End-x.Start<=4096)){r.BaseStream.Position=nm.Start;names.Add(Encoding.ASCII.GetString(r.ReadBytes((int)(nm.End-nm.Start))).ToLowerInvariant());}return string.Join(" ",names);}
    var options=clumps.Select(c=>new{Chunk=c,Name=Label(c)}).ToArray();
    var normal=options.FirstOrDefault(x=>x.Name.Contains("normal"))??options.FirstOrDefault(x=>!x.Name.Contains("fat")&&!x.Name.Contains("muscle"))??options[0];
    clumps=new[]{normal.Chunk};
   }
   foreach(var clump in clumps){
    token.ThrowIfCancellationRequested();var contents=Children(r,clump.Start,clump.End);var frames=new List<Frame>();var frameNames=new List<string>();
    foreach(var f in contents.Where(x=>x.Type==14)){
     var frameChunks=Children(r,f.Start,f.End);var st=Find(frameChunks,1);r.BaseStream.Position=st.Start;Require(r,st.End,4);int count=r.ReadInt32();if(count<0||count>10000)throw Bad("Invalid frame count.");Require(r,st.End,56L*count);
     for(int i=0;i<count;i++){var frame=new Frame{X=Point(r),Y=Point(r),Z=Point(r),P=Point(r),Parent=r.ReadInt32()};r.ReadInt32();frames.Add(frame);}
     var extensions=frameChunks.Where(x=>x.Type==3).ToArray();for(int i=0;i<count;i++){string name="";if(i<extensions.Length){var nameChunk=Children(r,extensions[i].Start,extensions[i].End).FirstOrDefault(x=>x.Type==0x253f2fe);if(nameChunk.Type!=0&&nameChunk.End-nameChunk.Start<=4096){r.BaseStream.Position=nameChunk.Start;name=Encoding.ASCII.GetString(r.ReadBytes((int)(nameChunk.End-nameChunk.Start))).Split('\0')[0];}}frameNames.Add(name);}
    }
    bool vehicle=hideVehicleVlo||frameNames.Any(n=>n.Equals("chassis_dummy",StringComparison.OrdinalIgnoreCase))&&frameNames.Any(n=>n.IndexOf("wheel",StringComparison.OrdinalIgnoreCase)>=0||n.IndexOf("door",StringComparison.OrdinalIgnoreCase)>=0);result.IsVehicle|=vehicle;
    int Part(int i){int extra=0;for(int depth=0;i>=0&&i<frames.Count&&depth<256;depth++,i=frames[i].Parent){string name=frameNames[i].ToLowerInvariant();if(name.IndexOf("_vlo",StringComparison.Ordinal)>=0||name.IndexOf("_dam",StringComparison.Ordinal)>=0)return -1;for(int n=1;n<=6;n++){string key="extra"+n;int at=name.IndexOf(key,StringComparison.Ordinal);if(at>=0&&(at+key.Length==name.Length||!char.IsDigit(name[at+key.Length])))extra=n;}}return extra;}
    var world=new Frame[frames.Count];var state=new byte[frames.Count];
    Frame Resolve(int i,int depth){if(i==-1)return Frame.Identity;if(i<0||i>=frames.Count||depth>256||state[i]==1)throw Bad("Invalid frame hierarchy.");if(state[i]==2)return world[i];state[i]=1;world[i]=Resolve(frames[i].Parent,depth+1).Combine(frames[i]);state[i]=2;return world[i];}
    var geometryChunks=new List<Chunk>();foreach(var list in contents.Where(x=>x.Type==26))geometryChunks.AddRange(Children(r,list.Start,list.End).Where(x=>x.Type==15));if(geometryChunks.Count>2048)throw Bad("Too many geometries.");
    var atomics=new List<Tuple<int,int,int>>();foreach(var a in contents.Where(x=>x.Type==20)){var st=Find(Children(r,a.Start,a.End),1);r.BaseStream.Position=st.Start;Require(r,st.End,8);int frame=r.ReadInt32(),geom=r.ReadInt32();if(geom<0||geom>=geometryChunks.Count)throw Bad("Invalid atomic geometry.");int part=vehicle?Part(frame):0;if(part>=0)atomics.Add(Tuple.Create(frame,geom,part));}
    if(!contents.Any(x=>x.Type==20))for(int i=0;i<geometryChunks.Count;i++)atomics.Add(Tuple.Create(-1,i,0));
    if(thumbnail&&vehicle){int first=atomics.Where(x=>x.Item3>0).Select(x=>x.Item3).DefaultIfEmpty(0).Min();atomics.RemoveAll(x=>x.Item3!=0&&x.Item3!=first);}
    var boneIds=skin?BoneIds(r,contents.Where(x=>x.Type==14)):new Dictionary<int,int>();var models=new Dictionary<int,ModelMesh>();int definitionVerts=0,definitionFaces=0;
    void Add(ModelMesh m,Frame transform,int extra){totalVerts+=m.Points.Length;totalFaces+=m.Faces.Length;if(totalVerts>1000000||totalFaces>1500000||result.Meshes.Count>=2048)throw Bad("Model exceeds preview limits.");token.ThrowIfCancellationRequested();var points=new ModelPoint[m.Points.Length];var normals=m.Normals==null?null:new ModelPoint[m.Points.Length];var a=ModelPoint.Cross(transform.Y,transform.Z);var b=ModelPoint.Cross(transform.Z,transform.X);var c=ModelPoint.Cross(transform.X,transform.Y);float det=ModelPoint.Dot(transform.X,a);float sign=det<0?-1:1;
     for(int j=0;j<points.Length;j++){if((j&8191)==0)token.ThrowIfCancellationRequested();var v=transform.Transform(m.Points[j]);if(float.IsNaN(v.X)||float.IsNaN(v.Y)||float.IsNaN(v.Z)||Math.Abs(v.X)>1e12||Math.Abs(v.Y)>1e12||Math.Abs(v.Z)>1e12)throw Bad("Invalid transformed coordinates.");points[j]=v;if(normals!=null){var n=m.Normals[j];normals[j]=(Math.Abs(det)>1e-12f?(a*n.X+b*n.Y+c*n.Z)*sign:transform.Vector(n)).Normalized();}}
     result.Meshes.Add(new ModelMesh{Points=points,Normals=normals,Uvs=m.Uvs,Faces=m.Faces,Colors=m.Colors,Textures=m.Textures,MaterialTextures=m.MaterialTextures,Extra=extra,CharacterUp=transform.Vector(m.CharacterUp).Normalized(),CharacterSide=transform.Vector(m.CharacterSide).Normalized()});
    }
    foreach(var atomic in atomics){token.ThrowIfCancellationRequested();int geom=atomic.Item2;if(!models.TryGetValue(geom,out var m)){m=Geometry(r,geometryChunks[geom],token,!thumbnail||showColors||texturedThumbnail||vehicle,!thumbnail||texturedThumbnail);if(skin)CharacterAxes(r,geometryChunks[geom],m,boneIds,token);definitionVerts+=m.Points.Length;definitionFaces+=m.Faces.Length;if(definitionVerts>1000000||definitionFaces>1500000)throw Bad("Model exceeds geometry preview limits.");models.Add(geom,m);}var transform=Resolve(atomic.Item1,0);
     // Skin vertices are already in bind/model coordinates, not bone-local coordinates.
     if(skin&&Children(r,geometryChunks[geom].Start,geometryChunks[geom].End).Where(x=>x.Type==3).Any(x=>Children(r,x.Start,x.End).Any(y=>y.Type==0x116)))transform=Frame.Identity;
     Add(m,transform,atomic.Item3);}
   }
   if(result.Triangles==0)throw Bad("No supported PC DFF mesh found.");return result;
  }
 }
}
