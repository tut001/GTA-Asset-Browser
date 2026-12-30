using System;
using System.IO;
using System.Threading;
namespace ThorAssetLibrary {
 // Read the saved, merged PSD image. No layer interpretation or document edits.
 internal static class PsdComposite {
  static int U16(BinaryReader r)=>(r.ReadByte()<<8)|r.ReadByte();
  static uint U32(BinaryReader r)=>((uint)U16(r)<<16)|(uint)U16(r);
  static void Skip(BinaryReader r,long n){if(n<0||n>r.BaseStream.Length-r.BaseStream.Position)throw new InvalidDataException("Truncated PSD section.");r.BaseStream.Position+=n;}
  static byte[] Read(BinaryReader r,int n){var b=r.ReadBytes(n);if(b.Length!=n)throw new EndOfStreamException("Incomplete PSD; waiting for a complete save.");return b;}
  internal static void Unpack(byte[] encoded,byte[] row){
   int i=0,o=0;while(i<encoded.Length){int v=(sbyte)encoded[i++];if(v==-128)continue;int n=v>=0?v+1:1-v;if(n>row.Length-o)throw new InvalidDataException("Invalid PSD RLE row.");
    if(v>=0){if(n>encoded.Length-i)throw new InvalidDataException("Truncated PSD RLE literal.");Buffer.BlockCopy(encoded,i,row,o,n);i+=n;o+=n;}
    else{if(i>=encoded.Length)throw new InvalidDataException("Truncated PSD RLE repeat.");byte x=encoded[i++];while(n-->0)row[o++]=x;}
   }if(o!=row.Length)throw new InvalidDataException("Incomplete PSD RLE row.");
  }
  internal static ModelTexture Decode(Stream stream,CancellationToken token){
   using(var r=new BinaryReader(stream,System.Text.Encoding.UTF8,true)){
    if(System.Text.Encoding.ASCII.GetString(Read(r,4))!="8BPS"||U16(r)!=1)throw new InvalidDataException("Only Photoshop PSD (not PSB) is supported.");
    Skip(r,6);int channels=U16(r);uint h=U32(r),w=U32(r);int depth=U16(r),mode=U16(r);
    if(depth!=8||mode!=3||channels<3||channels>16||w==0||h==0||w>4096||h>4096)throw new InvalidDataException("Use an 8-bit RGB PSD, up to 4096 × 4096.");
    Skip(r,U32(r));Skip(r,U32(r));uint layerLength=U32(r);long layersStart=stream.Position;bool alpha=false;
    if(layerLength>stream.Length-layersStart)throw new InvalidDataException("Truncated PSD layer section.");
    if(layerLength>=6){uint layerInfo=U32(r);if(layerInfo>=2&&layerInfo<=layerLength-4)alpha=unchecked((short)U16(r))<0;}
    stream.Position=layersStart+layerLength;int compression=U16(r);
    if(compression!=0&&compression!=1)throw new InvalidDataException("PSD composite must use raw or RLE compression. Save with Maximize Compatibility enabled.");
    int width=(int)w,height=(int)h;var counts=compression==1?new int[channels*height]:null;
    if(counts!=null)for(int i=0;i<counts.Length;i++)counts[i]=U16(r);
    double scale=Math.Min(1,2048.0/Math.Max(width,height));int outW=Math.Max(1,(int)(width*scale)),outH=Math.Max(1,(int)(height*scale));var pixels=new int[outW*outH];for(int i=0;i<pixels.Length;i++)pixels[i]=unchecked((int)0xff000000);
    var row=new byte[width];int used=alpha&&channels>=4?4:3;
    for(int c=0;c<channels;c++)for(int y=0;y<height;y++){token.ThrowIfCancellationRequested();
     if(compression==0){if(c<used)row=Read(r,width);else {Skip(r,width);continue;}}
     else{int n=counts[c*height+y];if(c>=used){Skip(r,n);continue;}Unpack(Read(r,n),row);}
     int destY=(int)((long)y*outH/height);if(y>0&&(int)((long)(y-1)*outH/height)==destY)continue;
     int shift=c==3?24:16-c*8;int mask=~(255<<shift),offset=destY*outW;
     for(int x=0;x<outW;x++)pixels[offset+x]=(pixels[offset+x]&mask)|(row[(int)((long)x*width/outW)]<<shift);
    }
    return new ModelTexture{Width=outW,Height=outH,Pixels=pixels};
   }
  }
 }
}
