using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 internal sealed class TextureExportReport { internal int Copied; internal readonly List<string> Errors=new List<string>(); }
 internal static class TextureWorkbench {
  internal static Bitmap Read(string path,int max,TextureChannel channel,bool nearest,CancellationToken token){
   using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
   using(var image=Image.FromStream(stream,false,true)){
    if((long)image.Width*image.Height>64000000)throw new IOException("Image exceeds 64 megapixels.");
    token.ThrowIfCancellationRequested();var size=WorkbenchRules.Dimensions(image.Width,image.Height,max);
    var b=new Bitmap(size.Item1,size.Item2,PixelFormat.Format32bppArgb);
    try{
     using(var g=Graphics.FromImage(b)){g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=nearest?InterpolationMode.NearestNeighbor:InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.Half;using(var attrs=new ImageAttributes()){attrs.SetWrapMode(WrapMode.TileFlipXY);g.DrawImage(image,new Rectangle(0,0,b.Width,b.Height),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attrs);}}
     if(channel!=TextureChannel.Original){
      var bits=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
      try{var row=new int[b.Width];for(int y=0;y<b.Height;y++){token.ThrowIfCancellationRequested();IntPtr address=IntPtr.Add(bits.Scan0,y*bits.Stride);Marshal.Copy(address,row,0,row.Length);for(int x=0;x<row.Length;x++)row[x]=WorkbenchRules.ChannelPixel(row[x],channel);Marshal.Copy(row,0,address,row.Length);}}
      finally{b.UnlockBits(bits);}
     }return b;
    }catch{b.Dispose();throw;}
   }
  }
  internal static TextureExportReport Export(IEnumerable<string> paths,string folder,int max,TextureChannel channel,bool nearest,CancellationToken token,Action<int,int> progress){
   var rows=paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();var result=new TextureExportReport();
   for(int i=0;i<rows.Length;i++){
    token.ThrowIfCancellationRequested();string path=rows[i],target=null;
    try{
     string suffix=channel==TextureChannel.Original?"":"_"+channel.ToString().ToLowerInvariant();
     using(var image=Read(path,max,channel,nearest,token)){
      target=WorkbenchRules.AvailablePath(folder,Path.GetFileNameWithoutExtension(path)+suffix+".png");
      // CreateNew avoids overwriting even when other applications are writing to this folder.
      using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write)){try{image.Save(output,ImageFormat.Png);}catch{output.Close();try{File.Delete(target);}catch{}throw;}}
     }result.Copied++;
    }catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException||ex is ExternalException||ex is OutOfMemoryException){result.Errors.Add(Path.GetFileName(path)+": "+ex.Message);}
    progress?.Invoke(i+1,rows.Length);
   }return result;
  }
 }
 internal sealed class TiledTexturePreview:Control {
  Bitmap image;int repeat=1;
  internal TiledTexturePreview(){DoubleBuffered=true;BackColor=Theme.Bg;SetStyle(ControlStyles.ResizeRedraw,true);}
  internal int Repeat{get=>repeat;set{repeat=Math.Max(1,Math.Min(5,value));Invalidate();}}
  internal void SetImage(Bitmap b){var old=image;image=b;old?.Dispose();Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);e.Graphics.Clear(BackColor);if(image==null||Width<=0||Height<=0)return;
   double scale=Math.Min(Width/(double)(repeat*image.Width),Height/(double)(repeat*image.Height));
   int w=Math.Max(1,(int)Math.Floor(image.Width*scale)),h=Math.Max(1,(int)Math.Floor(image.Height*scale));
   int x=(Width-w*repeat)/2,y=(Height-h*repeat)/2;
   AssetGrid.DrawChecker(e.Graphics,new Rectangle(x,y,w*repeat,h*repeat));
   e.Graphics.InterpolationMode=InterpolationMode.NearestNeighbor;e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;
   for(int iy=0;iy<repeat;iy++)for(int ix=0;ix<repeat;ix++)e.Graphics.DrawImage(image,new Rectangle(x+ix*w,y+iy*h,w,h),0,0,image.Width,image.Height,GraphicsUnit.Pixel);
  }
  protected override void Dispose(bool disposing){if(disposing){image?.Dispose();image=null;}base.Dispose(disposing);}
 }
}
