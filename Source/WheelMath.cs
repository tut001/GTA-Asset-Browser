using System;
namespace ThorAssetLibrary {
 internal static class WheelMath {
  internal static int PixelTarget(int current,int maximum,int delta,int pixelsPerNotch){
   return (int)Math.Max(0,Math.Min(maximum,current-(long)Math.Round(delta/120.0*pixelsPerNotch)));
  }
  internal static bool CanMove(int current,int max,int delta)=>delta>0?current>0:delta<0&&current<max;
  internal static int Rows(int delta,ref int remainder,int lines){
   // Precision wheels send fractional notches. Accumulate instead of
   // scrolling a full three rows on every small message.
   if(remainder!=0&&Math.Sign(remainder)!=Math.Sign(delta))remainder=0;
   int total=remainder+delta;int notches=total/120;remainder=total%120;
   return notches*lines;
  }
 }
}
