using System;
namespace ThorAssetLibrary {
 internal static class SeamlessRules {
  // 1 horizontal, 2 vertical. A wrap is qualified by its error relative to
  // adjacent pixels, plus a hard ceiling to avoid labeling unrelated edges.
  internal static bool Eligible(string path){string p=(path??"").Replace('\\','/').ToLowerInvariant();return !p.Contains("/skins/")&&!p.Contains("/vehicles/")&&!p.Contains("/player.img/")&&!p.Contains("/radar");}
  internal static int Detect(int width,int height,Func<int,int,int> pixel){
   if(width<8||height<8)return 0;
   double Difference(int a,int b){
    int aa=(a>>24)&255,ba=(b>>24)&255;if(aa<16||ba<16)return Math.Abs(aa-ba)/255.0;
    return (Math.Abs(((a>>16)&255)-((b>>16)&255))+Math.Abs(((a>>8)&255)-((b>>8)&255))+Math.Abs((a&255)-(b&255))+Math.Abs(aa-ba))/1020.0;
   }
   bool Axis(bool horizontal){int across=horizontal?width:height,along=horizontal?height:width;double seam=0,local=0;int samples=0,covered=0,bad=0;int P(int a,int b)=>horizontal?pixel(a,b):pixel(b,a);
    for(int q=0;q<along;q+=Math.Max(1,along/64)){
     int first=P(0,q),last=P(across-1,q);double delta=Difference(first,last);seam+=delta;if(delta>.14)bad++;if(((first>>24)&255)>32||((last>>24)&255)>32)covered++;
     local+=(Difference(first,P(1,q))+Difference(last,P(across-2,q)))*.5;samples++;
    }
    return covered>=Math.Max(1,samples*3/4)&&bad<=samples/16&&seam/samples<=.065&&seam/samples<=Math.Max(.018,local/samples*1.35+.012);
   }
   return (Axis(true)?1:0)|(Axis(false)?2:0);
  }
  // 0 all, 1 any seamless axis, 2 both, 3 horizontal only, 4 vertical only.
  internal static bool Matches(int? bits,int filter)=>filter==0||bits.HasValue&&(filter==1?bits.Value>0:filter==2?bits.Value==3:filter==3?bits.Value==1:filter==4&&bits.Value==2);
  internal static string Label(int bits)=>bits==3?"Seamless ↔↕":bits==1?"Seamless ↔":bits==2?"Seamless ↕":"";
 }
}
