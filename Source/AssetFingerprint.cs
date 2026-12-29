using System;
using System.Security.Cryptography;
namespace ThorAssetLibrary {
 // Local asset identity only: use a separate CAPI hash context on Windows.
 // This avoids the .NET Framework default SHA-256 CNG invalid-handle failure.
 // The algorithm is unchanged, so previously saved content keys remain valid.
 internal static class AssetFingerprint {
  internal static SHA256 Create(){
   if(Environment.OSVersion.Platform==PlatformID.Win32NT)return new SHA256CryptoServiceProvider();
   return SHA256.Create();
  }
 }
}
