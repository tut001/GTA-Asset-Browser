using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
namespace ThorAssetLibrary {
 internal sealed class VisionFile {
  internal readonly string Name,Url,Sha;internal readonly long Bytes;
  internal VisionFile(string name,string url,long bytes,string sha){Name=name;Url=url;Bytes=bytes;Sha=sha;}
 }
 internal static class PortableVisionPlan {
  internal const string Model="qwen3.5:9b",Build="b13735",Revision="3885219b6810b007914f3a7950a8d1b469d598a5";
  const string Repo="https://huggingface.co/unsloth/Qwen3.5-9B-GGUF/resolve/"+Revision+"/";
  const string Release="https://github.com/ggml-org/llama.cpp/releases/download/"+Build+"/";
  internal static readonly VisionFile Weights=new VisionFile("Qwen3.5-9B-Q4_K_M.gguf",Repo+"Qwen3.5-9B-Q4_K_M.gguf",5680522464L,"03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8");
  internal static readonly VisionFile Projector=new VisionFile("mmproj-F16.gguf",Repo+"mmproj-F16.gguf",918166080L,"f70dc3509053962b0d0d3ee8a7eacebf5d60aa560cad78254ae8698516ae029f");
  internal static readonly VisionFile Cpu=new VisionFile("llama-"+Build+"-bin-win-cpu-x64.zip",Release+"llama-"+Build+"-bin-win-cpu-x64.zip",27794999,"00c6c040dd4937e81dd1a0c9960a2e7c26d6b72eb80c0c69d4c42e1f679c21fc");
  internal static readonly VisionFile Vulkan=new VisionFile("llama-"+Build+"-bin-win-vulkan-x64.zip",Release+"llama-"+Build+"-bin-win-vulkan-x64.zip",31199813,"846bee5b71f06f9b371939bba1d1abcda13944891eb5d7abe24ca66ba386514e");
  internal static readonly VisionFile Crt=new VisionFile("Microsoft.VCLibs.x64.14.00.Desktop.appx","https://download.microsoft.com/download/4/7/c/47c6134b-d61f-4024-83bd-b9c9ea951c25/Microsoft.VCLibs.x64.14.00.Desktop.appx",6764349,"b56a9101f706f9d95f815f5b7fa6efbac972e86573d378b96a07cff5540c5961");
  internal static long FullBytes(bool gpu)=>Weights.Bytes+Projector.Bytes+Cpu.Bytes+Crt.Bytes+(gpu?Vulkan.Bytes:0);
  // Distinct from Ollama's digest, and from previous prompt/weight versions.
  internal static string Digest{get{using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes("thor-caption-v2|"+Weights.Sha+"|"+Projector.Sha+"|"+Build))).Replace("-","").ToLowerInvariant();}}
  internal static bool RuntimeEntry(string name){return !string.IsNullOrEmpty(name)&&(name.Equals("llama-server.exe",StringComparison.OrdinalIgnoreCase)||name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)||name.StartsWith("LICENSE",StringComparison.OrdinalIgnoreCase));}
  internal static bool CrtEntry(string name)=>new[]{"msvcp140.dll","msvcp140_1.dll","msvcp140_2.dll","msvcp140_atomic_wait.dll","msvcp140_codecvt_ids.dll","vcruntime140.dll","vcruntime140_1.dll","concrt140.dll"}.Contains(name,StringComparer.OrdinalIgnoreCase);
  internal static string Tier(string quality,bool strong)=>strong?"Strong":quality=="CLIP"?"Light":"Normal";
  internal static string StandardQuality(string tier)=>tier=="Light"?"CLIP":"High Quality";
 }
}
