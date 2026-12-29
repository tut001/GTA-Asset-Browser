using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
namespace ThorAssetLibrary {
 internal sealed class FacetBarLayout {
  internal Rectangle[] Chips;internal Rectangle Overflow;internal int Height;
  // At most two rows; reserve actual room for the More control when needed.
  internal static FacetBarLayout Calculate(int width,IList<int> widths,int overflowWidth,int chipHeight,int padding,int gap,bool compact=false){
   int inner=Math.Max(1,width-2*padding);
   if(compact&&widths.Count>0)return new FacetBarLayout{Chips=new Rectangle[0],Overflow=new Rectangle(padding,padding,Math.Min(inner,overflowWidth),chipHeight),Height=chipHeight+2*padding};
   var all=TryPlace(widths,inner,chipHeight,padding,gap);
   if(all!=null)return new FacetBarLayout{Chips=all,Height=all.Length==0?0:all.Last().Bottom+padding};
   for(int count=widths.Count-1;count>=0;count--){
    var trial=TryPlace(widths.Take(count).Concat(new[]{overflowWidth}).ToArray(),inner,chipHeight,padding,gap);
    if(trial!=null)return new FacetBarLayout{Chips=trial.Take(count).ToArray(),Overflow=trial[count],Height=trial[count].Bottom+padding};
   }
   return new FacetBarLayout{Chips=new Rectangle[0],Overflow=new Rectangle(padding,padding,inner,chipHeight),Height=chipHeight+2*padding};
  }
  static Rectangle[] TryPlace(IEnumerable<int> widths,int inner,int h,int pad,int gap){
   int x=0,y=0;var output=new List<Rectangle>();
   foreach(int w0 in widths){int w=Math.Max(1,Math.Min(inner,w0));
    if(x>0&&x+w>inner){x=0;y++;}
    if(y>=2)return null;output.Add(new Rectangle(pad+x,pad+y*(h+gap),w,h));x+=w+gap;
   }
   return output.ToArray();
  }
 }
}
