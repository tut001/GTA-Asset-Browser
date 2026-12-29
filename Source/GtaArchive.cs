using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 public sealed class ImgEntry {public string Name; public long Offset,Size;}
 public static class GtaArchive {
  public static List<ImgEntry> ReadDirectory(Stream stream){
   using(var r=new BinaryReader(stream,Encoding.ASCII,true)){
    if(stream.Length<8||Encoding.ASCII.GetString(r.ReadBytes(4))!="VER2")throw new InvalidDataException("Not a GTA SA VER2 IMG archive.");
    uint count=r.ReadUInt32();long end=8L+count*32L;if(count>1000000||end>stream.Length)throw new InvalidDataException("Invalid IMG directory.");
    var entries=new List<ImgEntry>((int)count);
    for(int i=0;i<count;i++){
     long offset=r.ReadUInt32()*2048L;int streaming=r.ReadUInt16(),stored=r.ReadUInt16();long size=(stored==0?streaming:stored)*2048L;
     string name=Encoding.ASCII.GetString(r.ReadBytes(24)).Split('\0')[0].Trim();
     if(!SafeName(name)||size<=0||offset<end||offset>stream.Length||size>stream.Length-offset)continue;
     entries.Add(new ImgEntry{Name=name,Offset=offset,Size=size});
    }
    return entries;
   }
  }
  public static bool SafeName(string name)=>!string.IsNullOrWhiteSpace(name)&&name!="."&&name!=".."&&name.IndexOfAny(new[]{'/','\\',':','*','?','"','<','>','|','\0'})<0&&!name.EndsWith(".")&&!name.EndsWith(" ");
  public static string SafePart(string name){
   var s=new string((name??"").Select(c=>char.IsControl(c)||"/\\:*?\"<>|".IndexOf(c)>=0?'_':c).ToArray()).Trim().TrimEnd('.');
   if(s==""||s=="."||s=="..")s="unnamed";
   string stem=s.Split('.')[0].ToUpperInvariant();if(stem=="CON"||stem=="PRN"||stem=="AUX"||stem=="NUL"||System.Text.RegularExpressions.Regex.IsMatch(stem,"^(COM|LPT)[1-9]$"))s="_"+s;
   return s;
  }
  public static byte[] ReadEntry(Stream stream,ImgEntry e,CancellationToken token){
   byte[] buffer=null;int length=ReadEntryInto(stream,e,token,ref buffer);
   if(buffer.Length!=length)Array.Resize(ref buffer,length);return buffer;
  }
  // Reuse a single bounded buffer across archive entries. Exact RW size is
  // written when the remainder is zero sector padding; no per-entry resize.
  public static int ReadEntryInto(Stream stream,ImgEntry e,CancellationToken token,ref byte[] buffer){
   if(e.Size>128*1024*1024||e.Size<=0)throw new InvalidDataException("Entry size outside limit.");
   int size=(int)e.Size;if(buffer==null||buffer.Length<size)buffer=new byte[size];
   stream.Position=e.Offset;int at=0,n;
   while(at<size){token.ThrowIfCancellationRequested();n=stream.Read(buffer,at,Math.Min(1024*1024,size-at));if(n==0)throw new EndOfStreamException();at+=n;}
   if(size>=12){uint id=BitConverter.ToUInt32(buffer,0),length=BitConverter.ToUInt32(buffer,4);long end=12L+length;
    if((id==0x10||id==0x16)&&end<=size&&end>=12){bool zero=true;for(int i=(int)end;i<size;i++){if(buffer[i]!=0){zero=false;break;}}if(zero)return (int)end;}
   }
   return size;
  }
  public sealed class ModelInfo{public string Name,Texture,Category,DisplayName;}
  public static string VehicleCategory(string type,string cls){
   switch((type??"").Trim().ToLowerInvariant()){
    case "bike":return "Vehicles/Motorcycles";case "bmx":return "Vehicles/Bicycles";case "quad":return "Vehicles/Quad bikes";
    case "plane":return "Vehicles/Planes";case "heli":return "Vehicles/Helicopters";case "boat":return "Vehicles/Boats";
    case "train":return "Vehicles/Trains";case "trailer":return "Vehicles/Trailers";case "mtruck":return "Vehicles/Monster trucks";case "truck":return "Vehicles/Trucks";
    case "car":return string.Equals(cls,"truck",StringComparison.OrdinalIgnoreCase)?"Vehicles/Trucks":"Vehicles/Cars";
    default:return "Vehicles/Other";
   }
  }
  public static List<ModelInfo> ParseIde(IEnumerable<string> lines,bool interior){
   var result=new List<ModelInfo>();string section="";
   foreach(string raw in lines){string line=raw.Split('#')[0].Trim();if(line.Length==0)continue;
    if(line.IndexOf(',')<0){section=line.ToLowerInvariant();continue;}
    var fields=line.Split(',').Select(s=>s.Trim()).ToArray();int id;
    if(fields.Length<3||!int.TryParse(fields[0],out id)||!SafeName(fields[1])||!SafeName(fields[2]))continue;
    string category;
    switch(section){
     case "cars":if(fields.Length<4)continue;category=VehicleCategory(fields[3],fields.Length>7?fields[7]:"");break;
     case "peds":category="Skins";break;
     case "weap":category="Weapons";break;
     case "objs":case "tobj":case "anim":case "hier":category=interior?"Interior models":"World models";break;
     default:continue;
    }
    result.Add(new ModelInfo{Name=fields[1],Texture=fields[2],Category=category,DisplayName=section=="cars"&&fields.Length>5?fields[5]:null});
   }
   return result;
  }
 }
}
