using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 sealed class PixelPreview:Control {
  Image image;int repeat=1;
  public int Repeat{get=>repeat;set{repeat=Math.Max(1,Math.Min(5,value));Invalidate();}}
  public Image Image{get{return image;}set{image=value;Invalidate();}}
  public PixelPreview(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var g=e.Graphics;g.Clear(BackColor);
   if(image==null||Width<=0||Height<=0)return;
   // Integer magnification keeps every source pixel the same size.
   double scale=BrowserDefaults.PixelFit(Math.Max(1,Width/repeat),Math.Max(1,Height/repeat),image.Width,image.Height);
   int w=Math.Max(1,(int)Math.Round(image.Width*scale)),h=Math.Max(1,(int)Math.Round(image.Height*scale));
   var dest=new Rectangle((Width-w*repeat)/2,(Height-h*repeat)/2,w*repeat,h*repeat);
   AssetGrid.DrawChecker(g,dest);
   g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
   for(int y=0;y<repeat;y++)for(int x=0;x<repeat;x++)g.DrawImage(image,new Rectangle(dest.X+x*w,dest.Y+y*h,w,h),0,0,image.Width,image.Height,GraphicsUnit.Pixel);
  }
  protected override void Dispose(bool disposing){if(disposing&&image!=null){image.Dispose();image=null;}base.Dispose(disposing);}
 }
}
