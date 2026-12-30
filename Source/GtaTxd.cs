using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
namespace ThorAssetLibrary {
 public static partial class GtaTxd {
  public sealed class Texture {public string Name;public int Width,Height;public byte[] Bgra;}
  const uint DXT1=0x31545844,DXT3=0x33545844,DXT5=0x35545844;
  static uint U(byte[] b,int at)=>BitConverter.ToUInt32(b,at);
  static ushort W(byte[] b,int at)=>BitConverter.ToUInt16(b,at);
  static string Name(byte[] b,int at)=>Encoding.ASCII.GetString(b,at,32).Split('\0')[0];
  static int End(byte[] b,int at,int limit){if(at<0||at>limit-12)throw new InvalidDataException("Truncated RenderWare chunk.");long end=at+12L+U(b,at+4);if(end>limit)throw new InvalidDataException("RenderWare chunk exceeds parent.");return (int)end;}
  public static IEnumerable<Texture> Decode(byte[] b,Action<string> warning,CancellationToken token,int maxDimension=4096){
   if(b.Length<12||U(b,0)!=0x16)throw new InvalidDataException("Not a TXD dictionary.");
   int root=End(b,0,b.Length);
   for(int at=12;at<root;){token.ThrowIfCancellationRequested();int end=End(b,at,root);Texture result=null;
    if(U(b,at)==0x15)try{int child=at+12;if(U(b,child)!=1)throw new InvalidDataException("Missing native struct.");result=Native(b,child+12,End(b,child,end),maxDimension);}
    catch(Exception e) when(e is InvalidDataException||e is IOException||e is ArgumentException||e is IndexOutOfRangeException||e is OverflowException){warning(e.Message);}
    if(result!=null)yield return result;at=end;
   }
  }
  public sealed class NativeInfo {public string Name,Hash,BaseHash;public int Offset,Length,Width,Height;public bool Alpha;}
  // Header and compressed-payload inventory: no raster decode or PNG writes.
  public static List<NativeInfo> Inventory(byte[] b,int length,CancellationToken token){
   var list=new List<NativeInfo>();if(length<12||U(b,0)!=0x16)throw new InvalidDataException("Not a TXD dictionary.");
   int root=End(b,0,length);using(var sha=AssetFingerprint.Create())using(var baseSha=AssetFingerprint.Create())for(int pos=12;pos<root;){
    token.ThrowIfCancellationRequested();int end=End(b,pos,root);if(U(b,pos)==0x15&&end-pos>=24&&U(b,pos+12)==1){
     int at=pos+24,nativeEnd=End(b,pos+12,end);if(nativeEnd-at>=88){
      uint platform=U(b,at),raster=U(b,at+72),format=U(b,at+76);int w=W(b,at+80),h=W(b,at+82),flags=b[at+87],depth=b[at+84];
      bool supported=platform==8?(flags==1||flags==3||flags==5||flags==0&&(depth==8||depth==16||depth==24||depth==32||(raster&0x6000)!=0)):format==DXT1||format==DXT3||format==DXT5||(raster&0x6000)!=0||depth==32&&(format==21||format==22)||depth==24&&format==20||depth==16||depth==8&&(format==50||format==28||(raster&0x0f00)==0x0400);
      if(supported&&(platform==8||platform==9)&&w>0&&h>0&&w<=4096&&h<=4096&&b[at+85]>0&&!(platform==9&&(flags&2)!=0)){
       // Exclude the texture name/filtering fields, include native format, dimensions, palette and mip payload.
       sha.Initialize();string hash=BitConverter.ToString(sha.ComputeHash(b,at+72,nativeEnd-at-72)).Replace("-","").ToLowerInvariant();
       bool alpha=platform==9?((flags&1)!=0||format==DXT3||format==DXT5||format==21||format==25||format==26||format==28):(flags==1||flags==3||flags==5||(raster&0x0f00)==0x0100||(raster&0x0f00)==0x0300||(raster&0x0f00)==0x0500);
       list.Add(new NativeInfo{Name=GtaArchive.SafePart(Name(b,at+8)),Offset=at,Length=nativeEnd-at,Width=w,Height=h,Alpha=alpha,Hash=hash,BaseHash=BaseFingerprint(b,at,nativeEnd,baseSha)});
      }
     }
    }pos=end;
   }return list;
  }
  // Same highest-resolution raster, irrespective of optional mip levels and texture names.
  // Keep the original full fingerprint for compatibility with saved AI vectors.
  internal static string BaseFingerprint(byte[] b,int at,int end,System.Security.Cryptography.SHA256 sha){
   if(end-at<88)return null;
   uint platform=U(b,at),raster=U(b,at+72),format=U(b,at+76);int w=W(b,at+80),h=W(b,at+82),depth=b[at+84],flags=b[at+87];
   if(w<1||h<1||w>4096||h>4096)return null;
   if(platform==8)format=flags==1?DXT1:flags==3?DXT3:flags==5?DXT5:0;
   int pos=at+88,palette=0;
   if((raster&0x4000)!=0){foreach(int candidate in new[]{128,64}){if(end-pos<candidate+4)continue;uint mip=U(b,pos+candidate);long packed=(long)((w+1)/2)*h;long unpacked=(long)w*h;if(mip>=packed&&mip<=end-pos-candidate-4&&mip<=Math.Max(unpacked,((w+3)/4*4L)*h)&&mip%h==0){palette=candidate;break;}}if(palette==0)return null;}
   else if((raster&0x2000)!=0)palette=1024;
   if(end-pos<palette+4)return null;uint size=U(b,pos+palette);if(size>end-pos-palette-4)return null;
   bool dxt=format==DXT1||format==DXT3||format==DXT5;
   if(dxt){int required=((w+3)/4)*((h+3)/4)*(format==DXT1?8:16);if(size<required)return null;size=(uint)required;}
   // Descriptor includes all fields that affect the decoder, excluding mip flags.
   byte[] header=Encoding.ASCII.GetBytes("base1:"+w+":"+h+":"+format+":"+(dxt?0:platform)+":"+(dxt?0:raster&0x6f00)+":"+(dxt?0:depth)+":"+palette+":");
   sha.Initialize();
   try{
    sha.TransformBlock(header,0,header.Length,header,0);
    if(palette>0)sha.TransformBlock(b,pos,palette,b,pos);
    sha.TransformBlock(b,pos+palette+4,(int)size,b,pos+palette+4);sha.TransformFinalBlock(new byte[0],0,0);
    return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
   }finally{sha.Initialize();}
  }
  internal static string PixelFingerprint(Texture texture){
   using(var sha=AssetFingerprint.Create()){
    var header=Encoding.ASCII.GetBytes(texture.Width+":"+texture.Height+":");sha.TransformBlock(header,0,header.Length,header,0);
    var b=texture.Bgra;sha.TransformBlock(b,0,b.Length,b,0);sha.TransformFinalBlock(new byte[0],0,0);
    return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
   }
  }
  public static Texture DecodeNative(byte[] native)=>Native(native,0,native.Length,4096);
  static Texture Native(byte[] b,int at,int end,int maxDimension){
   if(end-at<88)throw new InvalidDataException("Short native texture header.");
   uint platform=U(b,at),raster=U(b,at+72),format=U(b,at+76);string name=Name(b,at+8);
   int w=W(b,at+80),h=W(b,at+82),depth=b[at+84],levels=b[at+85],flags=b[at+87];
   if(platform!=8&&platform!=9)throw new InvalidDataException(name+": unsupported non-PC platform "+platform);
   if(w<1||h<1||w>maxDimension||h>maxDimension||levels<1)throw new InvalidDataException(name+": unsupported size or mip count");
   if(platform==9&&(flags&2)!=0)throw new InvalidDataException(name+": cube map not supported");
   int pos=at+88;byte[] palette=null;bool pal4=(raster&0x4000)!=0;
   if(pal4){
    // PC RW dictionaries may reserve 32 entries for a 4-bit palette.
    // Some tools write only 16. Validate against the first mip length.
    int paletteBytes=0;foreach(int candidate in new[]{128,64}){if(end-pos<candidate+4)continue;uint mip=U(b,pos+candidate);long packed=(long)((w+1)/2)*h;long unpacked=(long)w*h;if(mip>=packed&&mip<=end-pos-candidate-4&&mip<=Math.Max(unpacked,((w+3)/4*4L)*h)&&mip%h==0){paletteBytes=candidate;break;}}
    if(paletteBytes==0)throw new InvalidDataException(name+": invalid PAL4 palette or mip");palette=new byte[paletteBytes];Buffer.BlockCopy(b,pos,palette,0,paletteBytes);pos+=paletteBytes;
   }
   if(!pal4&&(raster&0x2000)!=0){if(end-pos<1024)throw new InvalidDataException(name+": short palette");palette=new byte[1024];Buffer.BlockCopy(b,pos,palette,0,1024);pos+=1024;}
   if(end-pos<4)throw new InvalidDataException(name+": missing mip size");
   uint size=U(b,pos);pos+=4;if(size>end-pos)throw new InvalidDataException(name+": truncated mip");
   if(platform==8){if(flags!=0&&flags!=1&&flags!=3&&flags!=5)throw new InvalidDataException(name+": unsupported D3D8 compression");format=flags==1?DXT1:flags==3?DXT3:flags==5?DXT5:0;}
   byte[] output;
   if(format==DXT1||format==DXT3||format==DXT5)output=DecodeBlocks(b,pos,(int)size,w,h,format);
   else if(pal4){
    output=new byte[checked(w*h*4)];bool unpacked=depth==8||size>=(long)w*h;int minStride=unpacked?w:(w+1)/2;int stride=(int)size/h;if(stride<minStride||size%h!=0)throw new InvalidDataException(name+": truncated PAL4 raster");
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){int src=pos+y*stride+(unpacked?x:x/2);int index=unpacked?b[src]&15:(b[src]>>(4*(x&1)))&15;int k=index*4,d=(y*w+x)*4;output[d]=palette[k+2];output[d+1]=palette[k+1];output[d+2]=palette[k];output[d+3]=palette[k+3];}
   }else {
    output=new byte[checked(w*h*4)];int bytes=palette!=null?1:depth/8;
    if(bytes<1||bytes>4||size<(long)w*h*bytes)throw new InvalidDataException(name+": unsupported raw raster");
    int stride=(int)size/h;if(stride<w*bytes||size%h!=0)stride=w*bytes;
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
     int src=pos+y*stride+x*bytes,dst=(y*w+x)*4;
     if(palette!=null){int k=b[src]*4;output[dst]=palette[k+2];output[dst+1]=palette[k+1];output[dst+2]=palette[k];output[dst+3]=palette[k+3];}
     else if(bytes==4&&(platform==8||format==21||format==22)){Buffer.BlockCopy(b,src,output,dst,4);if(format==22||(platform==8&&(raster&0x0F00)==0x0600))output[dst+3]=255;}
     else if(bytes==3&&(platform==8||format==20)){output[dst]=b[src];output[dst+1]=b[src+1];output[dst+2]=b[src+2];output[dst+3]=255;}
     else if(bytes==2){ushort c=W(b,src);uint kind=raster&0x0f00;int r,g,bl,a=255;
      if(format==23||kind==0x0200){r=((c>>11)&31)*255/31;g=((c>>5)&63)*255/63;bl=(c&31)*255/31;}
      else if(format==26||kind==0x0300){r=((c>>8)&15)*17;g=((c>>4)&15)*17;bl=(c&15)*17;a=((c>>12)&15)*17;}
      else if(format==24||format==25||kind==0x0100||kind==0x0a00){r=((c>>10)&31)*255/31;g=((c>>5)&31)*255/31;bl=(c&31)*255/31;if(format==25||kind==0x0100)a=(c&0x8000)!=0?255:0;}
      else throw new InvalidDataException(name+": unsupported 16-bit raster");output[dst]=(byte)bl;output[dst+1]=(byte)g;output[dst+2]=(byte)r;output[dst+3]=(byte)a;
     }else if(bytes==1&&(format==50||format==28||(raster&0x0f00)==0x0400)){byte value=b[src];output[dst]=output[dst+1]=output[dst+2]=format==28?(byte)255:value;output[dst+3]=format==28?value:(byte)255;}
     else throw new InvalidDataException(name+": unsupported PC format "+format);
    }
   }
   return new Texture{Name=GtaArchive.SafePart(name),Width=w,Height=h,Bgra=output};
  }
  static void Color(ushort c,byte[] col,int at){col[at]=(byte)((c&31)*255/31);col[at+1]=(byte)(((c>>5)&63)*255/63);col[at+2]=(byte)(((c>>11)&31)*255/31);col[at+3]=255;}
  public static byte[] DecodeBlocks(byte[] data,int pos,int size,int w,int h,uint fmt){
   if(w<1||h<1||w>4096||h>4096||(fmt!=DXT1&&fmt!=DXT3&&fmt!=DXT5))throw new InvalidDataException("Invalid DXT dimensions or format.");
   int block=fmt==DXT1?8:16,bx=(w+3)/4,by=(h+3)/4;if(size<(long)bx*by*block||pos<0||size>data.Length-pos)throw new InvalidDataException("Truncated DXT blocks.");
   var result=new byte[checked(w*h*4)];var c=new byte[16];var alpha=new byte[8];
   for(int y=0;y<by;y++)for(int x=0;x<bx;x++,pos+=block){
    int cp=pos+(fmt==DXT1?0:8);ushort c0=W(data,cp),c1=W(data,cp+2);Color(c0,c,0);Color(c1,c,4);
    bool four=fmt!=DXT1||c0>c1;
    for(int k=0;k<3;k++){c[8+k]=(byte)(four?(2*c[k]+c[4+k])/3:(c[k]+c[4+k])/2);c[12+k]=(byte)(four?(c[k]+2*c[4+k])/3:0);}
    c[11]=255;c[15]=(byte)(four?255:0);uint indices=U(data,cp+4);ulong alphaBits=0;
    if(fmt==DXT3)alphaBits=BitConverter.ToUInt64(data,pos);
    if(fmt==DXT5){alpha[0]=data[pos];alpha[1]=data[pos+1];if(alpha[0]>alpha[1])for(int j=1;j<=6;j++)alpha[j+1]=(byte)(((7-j)*alpha[0]+j*alpha[1])/7);else{for(int j=1;j<=4;j++)alpha[j+1]=(byte)(((5-j)*alpha[0]+j*alpha[1])/5);alpha[6]=0;alpha[7]=255;}for(int j=0;j<6;j++)alphaBits|=(ulong)data[pos+2+j]<<(8*j);}
    for(int i=0;i<16;i++){int px=x*4+i%4,py=y*4+i/4;if(px>=w||py>=h)continue;int dst=(py*w+px)*4,src=(int)((indices>>(2*i))&3)*4;Buffer.BlockCopy(c,src,result,dst,4);if(fmt==DXT3)result[dst+3]=(byte)(((alphaBits>>(4*i))&15)*17);else if(fmt==DXT5)result[dst+3]=alpha[(int)((alphaBits>>(3*i))&7)];}
   }return result;
  }
 }
}
