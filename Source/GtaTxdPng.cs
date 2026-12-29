using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace ThorAssetLibrary {
 public static partial class GtaTxd {
  public static Bitmap ToBitmap(Texture t){var bmp=new Bitmap(t.Width,t.Height,PixelFormat.Format32bppArgb);try{var d=bmp.LockBits(new Rectangle(0,0,t.Width,t.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);try{for(int y=0;y<t.Height;y++)Marshal.Copy(t.Bgra,y*t.Width*4,IntPtr.Add(d.Scan0,y*d.Stride),t.Width*4);}finally{bmp.UnlockBits(d);}return bmp;}catch{bmp.Dispose();throw;}}
  public static byte[] PngBytes(Texture t){using(var bmp=ToBitmap(t))using(var stream=new System.IO.MemoryStream()){bmp.Save(stream,ImageFormat.Png);return stream.ToArray();}}
  public static void SavePng(Texture t,string path){using(var bmp=ToBitmap(t))bmp.Save(path,ImageFormat.Png);}
 }
}
