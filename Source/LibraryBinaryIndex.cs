using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
namespace ThorAssetLibrary {
 internal static class LibraryBinaryIndex {
  const int Magic=0x47414231,Version=2;
  static void S(BinaryWriter w,string s){w.Write(s!=null);if(s!=null)w.Write(s);}
  static string S(BinaryReader r)=>r.ReadBoolean()?r.ReadString():null;
  internal static void Write(string path,LibraryData data,Func<LibraryData,string> settings){
   using(var stream=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None,65536))
   using(var w=new BinaryWriter(stream,Encoding.UTF8)){
    w.Write(Magic);w.Write(Version);w.Write(settings(data.SettingsCopy()));w.Write(data.Assets.Count);
    foreach(var a in data.Assets){S(w,a.Path);w.Write(a.Bytes);w.Write(a.Modified);w.Write(a.Width);w.Write(a.Height);w.Write(a.Transparent);
     w.Write(a.SeamlessAxesV2??-1);S(w,a.LodSource);S(w,a.Hash);S(w,a.Thumb);S(w,a.Format);S(w,a.BaseHash);S(w,a.PixelHash);S(w,a.AiHash);}
   }
  }
  internal static LibraryData Read(string path,Func<string,LibraryData> settings){
   using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536))
   using(var r=new BinaryReader(stream,Encoding.UTF8)){
    if(r.ReadInt32()!=Magic)throw new InvalidDataException("Unknown compact library index.");int version=r.ReadInt32();if(version!=1&&version!=Version)throw new InvalidDataException("Unknown compact library index.");
    var data=settings(r.ReadString());int count=r.ReadInt32();if(data==null||count<0||count>2000000)throw new InvalidDataException("Invalid compact library index.");
    var assets=new List<Asset>(count);for(int i=0;i<count;i++){
     var a=new Asset{Path=S(r),Bytes=r.ReadInt64(),Modified=r.ReadInt64(),Width=r.ReadInt32(),Height=r.ReadInt32(),Transparent=r.ReadBoolean()};
     int seam=r.ReadInt32();a.SeamlessAxesV2=version<2||seam<0?(int?)null:seam;a.LodSource=S(r);a.Hash=S(r);a.Thumb=S(r);a.Format=S(r);a.BaseHash=S(r);a.PixelHash=S(r);a.AiHash=S(r);
     if(string.IsNullOrEmpty(a.Path))throw new InvalidDataException("Invalid texture path in compact library index.");assets.Add(a);
    }if(stream.Position!=stream.Length)throw new InvalidDataException("Unexpected data in compact library index.");data.Assets=assets;return data;
   }
  }
 }
}
