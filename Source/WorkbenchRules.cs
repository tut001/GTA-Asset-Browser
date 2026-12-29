using System;
using System.IO;
namespace ThorAssetLibrary {
 internal enum TextureChannel { Original, RGB, Alpha, Red, Green, Blue }
 internal static class WorkbenchRules {
  internal static int ChannelPixel(int argb,TextureChannel channel){
   int v;switch(channel){
    case TextureChannel.Original:return argb;
    case TextureChannel.RGB:return argb|unchecked((int)0xff000000);
    case TextureChannel.Alpha:v=(argb>>24)&255;break;
    case TextureChannel.Red:v=(argb>>16)&255;break;
    case TextureChannel.Green:v=(argb>>8)&255;break;
    default:v=argb&255;break;
   }return unchecked((int)0xff000000)|v<<16|v<<8|v;
  }
  internal static Tuple<int,int> Dimensions(int w,int h,int max){
   if(w<=0||h<=0)throw new ArgumentOutOfRangeException();
   if(max<=0||Math.Max(w,h)<=max)return Tuple.Create(w,h);
   double k=max/(double)Math.Max(w,h);
   return Tuple.Create(Math.Max(1,(int)Math.Round(w*k)),Math.Max(1,(int)Math.Round(h*k)));
  }
  internal static string AvailablePath(string folder,string filename){
   string name=Path.GetFileName(filename),stem=Path.GetFileNameWithoutExtension(name),ext=Path.GetExtension(name);
   if(string.IsNullOrWhiteSpace(stem))throw new ArgumentException("Missing filename");
   string path=Path.Combine(folder,name);int i=2;while(File.Exists(path)||Directory.Exists(path))path=Path.Combine(folder,stem+"_"+(i++)+ext);return path;
  }
 }
}
