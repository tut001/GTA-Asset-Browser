using System.Collections.Generic;
namespace ThorAssetLibrary {
 public sealed class Asset {
  public string Path {get;set;} public long Bytes {get;set;} public long Modified {get;set;}
  public int? SeamlessAxesV2 {get;set;} // null: not checked; 0-3: horizontal/vertical flags
  public int Width {get;set;} public int Height {get;set;} public bool Transparent {get;set;}
  public bool IsAnalyzed(){return Width>0&&Height>0&&!string.IsNullOrEmpty(Hash);}
  public string LodSource {get;set;}
  public string Hash {get;set;} public string BaseHash {get;set;} public string PixelHash {get;set;} public string AiHash {get;set;} public string SearchHash() => AiHash??Hash; public string DuplicateHash() => BaseHash??Hash; public string Thumb {get;set;} public string Format {get;set;}
 }
 public sealed class LibraryData {
  public int Schema {get;set;} = 1;
  internal LibraryData SettingsCopy(){var copy=(LibraryData)MemberwiseClone();copy.Assets=new List<Asset>();return copy;}
  internal void ApplyLoaded(LibraryData saved){foreach(var property in typeof(LibraryData).GetProperties())if(property.CanRead&&property.CanWrite)property.SetValue(this,property.GetValue(saved,null),null);}

  public List<string> Folders {get;set;} = new List<string>();
  public List<string> ModelFolders {get;set;} = new List<string>();
  public List<AssetCollection> Collections {get;set;}=new List<AssetCollection>();
  public List<string> FavoriteTextures {get;set;} = new List<string>();
  public List<string> FavoriteModels {get;set;} = new List<string>();
  public string AdvancedModel {get;set;}="qwen3.5:9b";
  public Dictionary<string,string> AdvancedDigests {get;set;}=new Dictionary<string,string>();
  public string GetAdvancedDigest(){if(AdvancedDigests==null)return null;return AdvancedDigests.TryGetValue(AdvancedModel??"qwen3.5:9b",out var digest)?digest:null;}
  public void SetAdvancedDigest(string value){if(AdvancedDigests==null)AdvancedDigests=new Dictionary<string,string>();if(value!=null)AdvancedDigests[AdvancedModel??"qwen3.5:9b"]=value;}
  // Release migration: preserve every asset/cache and preference except retired AI mode.
  public void UseNormalAi(){SearchQuality="High Quality";StrongMode=false;AdvancedTextures=false;AdvancedModels=false;}
  public bool StrongMode {get;set;}
  public bool AdvancedTextures {get;set;} public bool AdvancedModels {get;set;}
  public bool TextureFilenameOnly {get;set;}
  public bool ModelFilenameOnly {get;set;}
  public bool ShowVehicleColors {get;set;}
  public bool ModelTexturedPreview {get;set;}=true;
  public List<Asset> Assets {get;set;} = new List<Asset>();
  public float ModelPreviewFraction {get;set;}=.57f;
  public int TileSize {get;set;} = 152;
  public int WindowWidth {get;set;}
  public int WindowHeight {get;set;}
  public bool WindowMaximized {get;set;}
  public string SearchQuality {get;set;} = "High Quality";
  public bool Gpu {get;set;} = true;
  public bool AIEnabled {get;set;} = true;
  public string LastGtaRoot {get;set;}
  public string LastRawTestPath {get;set;}
  public bool ExtractionSafetyInitialized {get;set;}
  public bool ExtractionAIPreferenceRestored {get;set;}
  public bool ExtractionAIResumeRepaired {get;set;}
  public void RestoreExtractionAIPreference(){
   if(!ExtractionAIPreferenceRestored){if(ExtractionSafetyInitialized)AIEnabled=true;ExtractionAIPreferenceRestored=true;}
  }
  // One-time migration for diagnostic versions that left the AI preference off.
  public void RepairExtractionAIResume(){
   if(ExtractionAIResumeRepaired)return;
   if(ExtractionSafetyInitialized||ExtractionAIPreferenceRestored)AIEnabled=true;
   ExtractionAIResumeRepaired=true;
  }
  public bool CaptureAIResume(bool active)=>AIEnabled||active;
  public void ApplyAIResume(bool enabled){AIEnabled=enabled;}

  public string LastDetailMode {get;set;} = "";
  public string LastDetailScope {get;set;} = null;
  public bool DetailPaused {get;set;} = false;
 }
}
