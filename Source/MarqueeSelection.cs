using System;
using System.Collections.Generic;
using System.Drawing;
namespace ThorAssetLibrary {
 internal enum MarqueeMode { Replace, Add, Toggle }
 internal static class MarqueeSelection {
  internal static Rectangle Bounds(Point a,Point b)=>Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X)+1,Math.Max(a.Y,b.Y)+1);
  // Coordinates are in the scrollable content, not the current viewport.
  internal static IEnumerable<int> Hits(Rectangle area,int count,int columns,int tile,int cardHeight,int gap,int marginX,int marginY){
   if(count<=0||columns<=0||area.Right<=marginX||area.Bottom<=marginY)yield break;
   int rowHeight=cardHeight+gap,step=tile+gap;
   int c0=Math.Max(0,(area.Left-marginX)/step),c1=Math.Min(columns-1,(area.Right-1-marginX)/step);
   int r0=Math.Max(0,(area.Top-marginY)/rowHeight),r1=Math.Min((count-1)/columns,(area.Bottom-1-marginY)/rowHeight);
   for(int r=r0;r<=r1;r++)for(int c=c0;c<=c1;c++){
    int i=r*columns+c;if(i>=count)continue;
    if(area.IntersectsWith(new Rectangle(marginX+c*step,marginY+r*rowHeight,tile,cardHeight)))yield return i;
   }
  }
  internal static HashSet<string> Combine(IEnumerable<string> baseline,IEnumerable<string> hits,MarqueeMode mode){
   var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   if(mode!=MarqueeMode.Replace)result.UnionWith(baseline);
   if(mode==MarqueeMode.Toggle)result.SymmetricExceptWith(hits);else result.UnionWith(hits);
   return result;
  }
 }
}
