using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace ThorAssetLibrary {
 public static partial class GtaTxd {
  public static void SavePng(Texture t,string path){using(var bmp=new Bitmap(t.Width,t.Height,PixelFormat.Format32bppArgb)){var d=bmp.LockBits(new Rectangle(0,0,t.Width,t.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);try{for(int y=0;y<t.Height;y++)Marshal.Copy(t.Bgra,y*t.Width*4,IntPtr.Add(d.Scan0,y*d.Stride),t.Width*4);}finally{bmp.UnlockBits(d);}bmp.Save(path,ImageFormat.Png);}}
 }
}
