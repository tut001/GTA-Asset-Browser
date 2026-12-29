using System;
using System.IO;
using System.Text.RegularExpressions;
namespace ThorAssetLibrary {
 public sealed class RankingHead{
  public float[] weights{get;set;}public float bias{get;set;}
  public float Evaluate(float[] x){if(x==null||weights==null||x.Length!=weights.Length)return float.NegativeInfinity;float s=bias;for(int i=0;i<x.Length;i++)s+=weights[i]*x[i];return s;}
 }
 public sealed class RankingCalibration{
  public RankingHead road{get;set;}public RankingHead skin{get;set;}public RankingHead wholeShoe{get;set;}public float[] markedRoad{get;set;}
  public static bool WhiteShoe(string q)=>Regex.IsMatch((q??"").Trim(),@"^white\s+(shoe|shoes|sneaker|sneakers|trainer|trainers)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  public static bool ExactRoad(string q)=>Regex.IsMatch((q??"").Trim(),@"^roads?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  public static bool SkinPath(string path){
   var p=Path.GetDirectoryName(path??"")??"";
   return Regex.IsMatch(p,@"(?:^|[\\/])(?:skins?|skin textures|skin models|characters?|character textures|pedestrians?|peds)(?:[\\/]|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  }
  public static readonly string[] ShoePositive={"white sneaker shoe","a white athletic shoe, seen from the side","a white or light gray sneaker with laces and white upper","a white sneaker footwear texture","a character skin UV texture atlas containing white sneakers"};
  public static readonly string[] ShoeNegative={"a black or brown sneaker shoe","a dark sneaker with white laces or sole","a red or yellow shoe","a white shirt or clothing fabric","a white shoe sole or disconnected tread","a gray cloth texture","a face or skin","a white logo or printed lettering","a character skin UV texture atlas containing black shoes","a character skin texture atlas containing dark footwear","a character texture atlas with colored shoes"};
  // Collapse linear semantic features into the cached embedding's feature space before ranking.
  public float[] RoadProjection(float[][] prompts,int dimensions){
   if(road==null||road.weights==null||road.weights.Length!=dimensions+prompts.Length+4)return null;
   var result=new float[dimensions];Array.Copy(road.weights,result,dimensions);
   for(int k=0;k<prompts.Length;k++)for(int j=0;j<dimensions;j++)result[j]+=road.weights[dimensions+k]*prompts[k][j];
   for(int j=0;j<dimensions;j++)result[j]+=road.weights[dimensions+prompts.Length]*prompts[0][j];
   return result;
  }
  public float RoadScore(float projectionScore,int dimensions,int prompts,float p,float n){
   int i=dimensions+prompts;
   return road.bias+projectionScore+road.weights[i+1]*p+road.weights[i+2]*n+road.weights[i+3]*(p-n);
  }
  public static bool RoadMatch(float reference,float road,float margin,bool low,bool broad)=>reference>=(low?(broad?.66f:.75f):(broad?.72f:.82f))&&road>=(broad?-.8f:.5f)&&margin>=(broad?-.025f:0f);
  public static float RoadPriority(float reference,float road)=>reference+.003f*Math.Max(-2,Math.Min(4,road));
  public static bool WhiteShoeMatch(float score,float contrast,bool low,bool broad)=>score>=(broad?.2f:(low?.6f:1.4f))&&contrast>=(low?(broad?-.045f:-.025f):(broad?-.008f:.005f));
 }
}
