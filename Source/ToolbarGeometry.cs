using System;
namespace ThorAssetLibrary{
 public static class ToolbarGeometry{
  public struct Bounds{public int X,Y,Width,Height;public int Right{get{return X+Width;}}public int Bottom{get{return Y+Height;}}public Bounds(int x,int y,int w,int h){X=x;Y=y;Width=w;Height=h;}}
  public static double Scale(int width,int dpi){return Math.Max(.7,Math.Min(dpi/96.0,width/940.0));}
  public static int HeaderHeight(int width,int dpi){return (int)Math.Round(110*Scale(width,dpi));}
  public static int ModelToolbarHeight(int width,int dpi)=>(int)Math.Round(54*Scale(width,dpi));
  public const int ModelSidebarFixedHeight=26+34+34+84+34+34+34+34+34+28+34+34;
  public static int ModelCategoryHeight(int usableSidebarHeight,int folderHeight=84)=>Math.Max(84,usableSidebarHeight-ModelSidebarFixedHeight+84-folderHeight);
  public static Bounds[] ModelToolbar(int width,int dpi){double scale=Scale(width,dpi);Func<int,int> s=v=>(int)Math.Round(v*scale);int right=width-s(14),gap=s(7),y=s(5),h=s(39);var result=new Bounds[3];int[] sizes={90,110};for(int i=2;i>0;i--){right-=s(sizes[i-1]);result[i]=new Bounds(right,y,s(sizes[i-1]),h);right-=gap;}result[0]=new Bounds(s(14),y,Math.Max(1,right-s(14)),h);return result;}
  public static Bounds[] Calculate(int width,int dpi){
   double scale=Scale(width,dpi);Func<int,int> s=v=>(int)Math.Round(v*scale);
   int right=width-s(18),gap=s(8),y=s(57),height=s(38);
   var result=new Bounds[4];
   int[] widths={92,88,108};
   for(int i=3;i>=1;i--){right-=s(widths[i-1]);result[i]=new Bounds(right,y,s(widths[i-1]),height);right-=gap;}
   result[0]=new Bounds(s(18),y,Math.Max(1,right-s(18)),height);return result;
  }
 }
}
