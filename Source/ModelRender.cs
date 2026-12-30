using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
namespace ThorAssetLibrary {
 internal enum ModelLighting { Flat, Smooth, Unlit }
 internal struct ModelAngle {
  internal float Yaw,Pitch;internal ModelAngle(float yaw,float pitch){Yaw=yaw;Pitch=pitch;}
 }
 internal sealed class ModelRenderData {
  internal ModelPoint[] Points,Normals;internal ModelUv[] Uvs;internal string[] TextureNames;internal ModelTexture[] TextureMaps;internal ModelFace[] Faces;internal float Radius;internal bool Reduced,HasUvs;internal ModelLighting Lighting;
  internal ModelAngle Angle;internal bool Vehicle;
  internal ModelRenderData WithOverrides(IDictionary<string,ModelTexture> overrides){
   var copy=(ModelRenderData)MemberwiseClone();var names=TextureNames??new string[0];copy.TextureMaps=new ModelTexture[names.Length];
   if(TextureMaps!=null)Array.Copy(TextureMaps,copy.TextureMaps,Math.Min(TextureMaps.Length,copy.TextureMaps.Length));
   for(int i=0;i<names.Length;i++)if(names[i]!=null&&overrides.TryGetValue(names[i],out var texture)&&texture!=null)copy.TextureMaps[i]=texture;
   return copy;
  }
  internal static bool IsVehicle(string category)=>(category??"").StartsWith("Vehicles",StringComparison.OrdinalIgnoreCase);
  internal static ModelLighting LightingFor(string category){
   category=category??"";
   if(category.StartsWith("Vehicles",StringComparison.OrdinalIgnoreCase)||category.Equals("Skins",StringComparison.OrdinalIgnoreCase))return ModelLighting.Smooth;
   if(category.Equals("World models",StringComparison.OrdinalIgnoreCase)||category.Equals("Interior models",StringComparison.OrdinalIgnoreCase)||category.IndexOf("building",StringComparison.OrdinalIgnoreCase)>=0)return ModelLighting.Unlit;
   return ModelLighting.Flat;
  }
  internal static ModelRenderData Build(ModelData model,string category,int limit,CancellationToken token,bool playerPart=false,string modelName=null){
   if(model.IsVehicle&&!IsVehicle(category))category="Vehicles";else if(model.IsSkin&&!IsVehicle(category))category="Skins";
   var p=new List<ModelPoint>();var n=new List<ModelPoint>();var uvs=new List<ModelUv>();var names=new List<string>();var nameMap=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);var f=new List<ModelFace>();int step=Math.Max(1,(int)Math.Ceiling(model.Triangles/(double)limit)),index=0;
   float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,minY=minX,maxY=maxX,minZ=minX,maxZ=maxX;
   foreach(var m in model.Meshes){
    token.ThrowIfCancellationRequested();
    foreach(var v in m.Points){minX=Math.Min(minX,v.X);maxX=Math.Max(maxX,v.X);minY=Math.Min(minY,v.Y);maxY=Math.Max(maxY,v.Y);minZ=Math.Min(minZ,v.Z);maxZ=Math.Max(maxZ,v.Z);}
    var map=new Dictionary<int,int>();
    int Add(int i){if(!map.TryGetValue(i,out int id)){id=p.Count;map[i]=id;p.Add(m.Points[i]);n.Add(m.Normals==null?default(ModelPoint):m.Normals[i]);uvs.Add(m.Uvs==null?default(ModelUv):m.Uvs[i]);}return id;}
    foreach(var t in m.Faces){if((index&8191)==0)token.ThrowIfCancellationRequested();if(index++%step==0){int tex=-1;if(m.Uvs!=null&&m.MaterialTextures!=null&&t.Material>=0&&t.Material<m.MaterialTextures.Length){string name=m.MaterialTextures[t.Material];if(!string.IsNullOrEmpty(name)&&!nameMap.TryGetValue(name,out tex)){tex=names.Count;nameMap[name]=tex;names.Add(name);}if(string.IsNullOrEmpty(name))tex=-1;}f.Add(new ModelFace(Add(t.A),Add(t.B),Add(t.C),m.Colors!=null&&t.Material>=0&&t.Material<m.Colors.Length?m.Colors[t.Material]:0xffffff,tex));}}
   }
   var center=new ModelPoint((minX+maxX)/2,(minY+maxY)/2,(minZ+maxZ)/2);float size=Math.Max(.000001f,Math.Max(maxX-minX,Math.Max(maxY-minY,maxZ-minZ)));
   var normalized=p.Select(v=>(v-center)*(1/size)).ToArray();
   if(string.Equals(category,"Skins",StringComparison.OrdinalIgnoreCase)){
    float dx=maxX-minX,dy=maxY-minY,dz=maxZ-minZ;
    float Axis(ModelPoint v,int k)=>k==0?v.X:k==1?v.Y:v.Z;
    float[] ext={dx,dy,dz};
    // The thin axis is normally front/back on an entire character.
    // Arms in a T pose can be wider than the character is tall, so
    // prefer the remaining axis whose opposing ends are asymmetric.
    float EndWidth(int k,bool positive){
     float lo=normalized.Min(v=>Axis(v,k)),hi=normalized.Max(v=>Axis(v,k));
     var band=normalized.Where(v=>(positive?hi-Axis(v,k):Axis(v,k)-lo)<=(hi-lo)*.15f).ToArray();
     if(band.Length==0)return 0;
     float w=0;for(int j=0;j<3;j++)if(j!=k)w=Math.Max(w,band.Max(v=>Axis(v,j))-band.Min(v=>Axis(v,j)));return w;
    }
    var skeletal=model.Meshes.FirstOrDefault(m=>ModelPoint.Dot(m.CharacterUp,m.CharacterUp)>.5f&&ModelPoint.Dot(m.CharacterSide,m.CharacterSide)>.5f);
    int axis=dx>dz*1.12f&&dx>dy*1.10f?0:dy>dz*1.18f&&dy>dx*1.10f?1:2;
    if(skeletal==null&&!playerPart&&normalized.Length>24){
     int thin=Enumerable.Range(0,3).OrderBy(k=>ext[k]).First();
     var choices=Enumerable.Range(0,3).Where(k=>k!=thin).ToArray();
     double ScoreAxis(int k){float a=EndWidth(k,true),b=EndWidth(k,false);return Math.Abs(a-b)*2.5+ext[k]/size*.24+(k==2?.025:0);}
     axis=choices.OrderByDescending(ScoreAxis).First();
    }
    if(playerPart){
     string name=(modelName??"").ToLowerInvariant();
     bool hat=new[]{"cap","hat","beret","band","helmet","beanie","barefeet","shoe","boot","flipflop"}.Any(name.StartsWith);
     // Headwear/footwear is generally flatter than complete bodies. Do not
     // stand these up along their longest dimension.
     if(hat){axis=Enumerable.Range(0,3).OrderBy(k=>ext[k]).First();if(ext[2]<=ext[axis]*1.18f)axis=2;}
     else if(ext[2]>=Math.Max(dx,dy)*.65f)axis=2;
    }
    ModelPoint Upright(ModelPoint v){if(skeletal!=null&&!playerPart){var up=skeletal.CharacterUp;var side=skeletal.CharacterSide;var depth=ModelPoint.Cross(up,side).Normalized();return new ModelPoint(ModelPoint.Dot(v,side),ModelPoint.Dot(v,depth),ModelPoint.Dot(v,up));}return axis==0?new ModelPoint(v.Z,-v.Y,v.X):axis==1?new ModelPoint(v.X,-v.Z,v.Y):v;}
    for(int i=0;i<normalized.Length;i++){normalized[i]=Upright(normalized[i]);n[i]=Upright(n[i]);}
    if(!playerPart&&normalized.Length>24){
     if(skeletal==null&&EndWidth(2,true)>EndWidth(2,false)*1.45f&&EndWidth(2,true)-EndWidth(2,false)>.055f)for(int i=0;i<normalized.Length;i++){var v=normalized[i];normalized[i]=new ModelPoint(-v.X,v.Y,-v.Z);var normal=n[i];n[i]=new ModelPoint(-normal.X,normal.Y,-normal.Z);}
     // Front should show shoulders and the chest, not a side profile.
     float xSpan=normalized.Max(v=>v.X)-normalized.Min(v=>v.X),ySpan=normalized.Max(v=>v.Y)-normalized.Min(v=>v.Y);
     if(skeletal==null&&ySpan>xSpan*1.15f)for(int i=0;i<normalized.Length;i++){var v=normalized[i];normalized[i]=new ModelPoint(v.Y,-v.X,v.Z);var normal=n[i];n[i]=new ModelPoint(normal.Y,-normal.X,normal.Z);}
     // The toes and nose protrude in the forward direction. Use both
     // ends relative to the body center before deciding front versus back.
     var mid=normalized.Where(v=>Math.Abs(v.Z)<.15f).ToArray();
     var tips=normalized.Where(v=>v.Z<-.32f||v.Z>.32f).ToArray();
     if(mid.Length>4&&tips.Length>4){float c=(mid.Max(v=>v.Y)+mid.Min(v=>v.Y))*.5f;float forward=c-tips.Min(v=>v.Y),back=tips.Max(v=>v.Y)-c;if(back>forward+.035f)for(int i=0;i<normalized.Length;i++){var v=normalized[i];normalized[i]=new ModelPoint(-v.X,-v.Y,v.Z);var normal=n[i];n[i]=new ModelPoint(-normal.X,-normal.Y,normal.Z);}}
    }

   }
   float radius=0;foreach(var v in normalized)radius=Math.Max(radius,ModelPoint.Dot(v,v));
   var data=new ModelRenderData{Points=normalized,Radius=Math.Max(.0001f,(float)Math.Sqrt(radius)),Normals=n.ToArray(),Uvs=uvs.ToArray(),TextureNames=names.ToArray(),Faces=f.ToArray(),Reduced=step>1,HasUvs=model.Meshes.Any(m=>m.Uvs!=null),Lighting=LightingFor(category),Vehicle=IsVehicle(category)};
   data.Angle=ModelAngleSelector.Choose(data,playerPart?"Player clothing":category,token);return data;
  }
 }
 internal static class ModelAngleSelector {
  const float HalfPi=(float)(Math.PI/2);
  internal static ModelAngle IndexedView(ModelRenderData data,int index)=>index==1?new ModelAngle(data.Angle.Yaw+1.05f,.35f):data.Angle;
  internal static ModelAngle Choose(ModelRenderData data,string category,CancellationToken token){
   category=category??"";
   if(category.StartsWith("Vehicles",StringComparison.OrdinalIgnoreCase))return new ModelAngle(-HalfPi,0);
   if(category.Equals("Skins",StringComparison.OrdinalIgnoreCase))return new ModelAngle(0,0);
   if(category.Equals("Weapons",StringComparison.OrdinalIgnoreCase)){
    // Pick the horizontal axis with the wider silhouette: custom weapons may be oriented along X or Y.
    return Width(data.Points,0)>=Width(data.Points,-HalfPi)?new ModelAngle(0,0):new ModelAngle(-HalfPi,0);
   }
   if(data.Faces.Length==0)return new ModelAngle(.6f,.36f);
   var candidates=new List<Tuple<ModelAngle,double>>();
   // Cheap projected geometry ranking for all 24 candidates, silhouette raster only for finalists.
   foreach(float pitch in new[]{.17f,.42f,.67f})for(int i=0;i<8;i++){
    token.ThrowIfCancellationRequested();var angle=new ModelAngle((float)(i*Math.PI/4),pitch);candidates.Add(Tuple.Create(angle,FastScore(data,angle)));
   }
   var best=candidates[0].Item1;double bestScore=double.NegativeInfinity;
   foreach(var finalist in candidates.OrderByDescending(c=>c.Item2).Take(4)){token.ThrowIfCancellationRequested();double score=Score(data,finalist.Item1,token);if(score>bestScore){bestScore=score;best=finalist.Item1;}}
   return best;
  }
  static double FastScore(ModelRenderData d,ModelAngle angle){
   float cy=(float)Math.Cos(angle.Yaw),sy=(float)Math.Sin(angle.Yaw),cp=(float)Math.Cos(angle.Pitch),sp=(float)Math.Sin(angle.Pitch);
   var direction=new ModelPoint(-cp*sy,-cp*cy,sp);var horizontal=new ModelPoint(cy,-sy,0);var vertical=new ModelPoint(sp*sy,sp*cy,cp);
   float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,minY=minX,maxY=maxX;int ps=Math.Max(1,d.Points.Length/256);
   for(int i=0;i<d.Points.Length;i+=ps){var p=d.Points[i];float x=ModelPoint.Dot(p,horizontal),y=ModelPoint.Dot(p,vertical);minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);}
   float w=maxX-minX,h=maxY-minY;double area=0,oblique=0,front=0;int step=Math.Max(1,d.Faces.Length/128);
   for(int i=0;i<d.Faces.Length;i+=step){var f=d.Faces[i];var n=ModelPoint.Cross(d.Points[f.B]-d.Points[f.A],d.Points[f.C]-d.Points[f.A]);float a=Math.Abs(ModelPoint.Dot(n,direction));area+=a;front+=Math.Max(0,ModelPoint.Dot(n,direction));oblique+=a*(1-Math.Abs(ModelPoint.Dot(n.Normalized(),direction)));}
   return Math.Min(w,h)/Math.Max(.0001f,Math.Max(w,h))*.30+Math.Min(1,area)*.30+(area>0?oblique/area:0)*.16+(area>0?front/area:0)*.24;
  }
  static float Width(ModelPoint[] points,float yaw){float c=(float)Math.Cos(yaw),s=(float)Math.Sin(yaw),lo=float.PositiveInfinity,hi=float.NegativeInfinity;foreach(var p in points){float x=c*p.X-s*p.Y;lo=Math.Min(lo,x);hi=Math.Max(hi,x);}return hi-lo;}
  static double Score(ModelRenderData d,ModelAngle angle,CancellationToken token){
   const int N=24;var projected=ModelRaster.Project(d.Points,angle);var covered=new bool[N*N];int step=Math.Max(1,(d.Faces.Length+383)/384);
   float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,minY=minX,maxY=maxX;
   foreach(var p in projected){minX=Math.Min(minX,p.X);maxX=Math.Max(maxX,p.X);minY=Math.Min(minY,p.Y);maxY=Math.Max(maxY,p.Y);}
   float w=maxX-minX,h=maxY-minY,extent=Math.Max(.0001f,Math.Max(w,h));float scale=(N-2)/extent;
   float cx=(minX+maxX)*.5f,cy=(minY+maxY)*.5f;double area=0,frontal=0;
   for(int i=0;i<d.Faces.Length;i+=step){if((i&127)==0)token.ThrowIfCancellationRequested();var f=d.Faces[i];var a=projected[f.A];var b=projected[f.B];var c=projected[f.C];var normal=ModelPoint.Cross(b-a,c-a);float weight=Math.Abs(normal.Z);
    area+=weight;frontal+=weight*(1-Math.Min(1,Math.Abs(normal.Normalized().Z)));
    float ax=(a.X-cx)*scale+N*.5f,ay=(a.Y-cy)*scale+N*.5f,bx=(b.X-cx)*scale+N*.5f,by=(b.Y-cy)*scale+N*.5f,cx2=(c.X-cx)*scale+N*.5f,cy2=(c.Y-cy)*scale+N*.5f;
    float det=ModelRaster.Edge(ax,ay,bx,by,cx2,cy2);if(Math.Abs(det)<1e-6f)continue;
    int x0=Math.Max(0,(int)Math.Floor(Math.Min(ax,Math.Min(bx,cx2)))),x1=Math.Min(N-1,(int)Math.Ceiling(Math.Max(ax,Math.Max(bx,cx2))));
    int y0=Math.Max(0,(int)Math.Floor(Math.Min(ay,Math.Min(by,cy2)))),y1=Math.Min(N-1,(int)Math.Ceiling(Math.Max(ay,Math.Max(by,cy2))));
    for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){float u=ModelRaster.Edge(bx,by,cx2,cy2,x+.5f,y+.5f)/det,v=ModelRaster.Edge(cx2,cy2,ax,ay,x+.5f,y+.5f)/det;if(u>=0&&v>=0&&u+v<=1)covered[y*N+x]=true;}
   }
   int count=covered.Count(x=>x);return count/(double)(N*N)*.70+Math.Min(w,h)/extent*.15+Math.Min(1,area)*.06+(area>0?frontal/area:0)*.09;
  }
 }
 internal sealed class ModelTexture {
  internal int Width,Height;internal int[] Pixels;
  static uint Lerp(uint a,uint b,uint t){uint it=256-t;uint rb=(((a&0x00ff00ff)*it+(b&0x00ff00ff)*t+0x00800080)>>8)&0x00ff00ff;uint ag=(((((a>>8)&0x00ff00ff)*it+((b>>8)&0x00ff00ff)*t+0x00800080)>>8)&0x00ff00ff)<<8;return rb|ag;}
  internal int Sample(float u,float v,bool linear=false){
   u-=(float)Math.Floor(u);v-=(float)Math.Floor(v);
   if(!linear)return Pixels[Math.Min(Height-1,(int)(v*Height))*Width+Math.Min(Width-1,(int)(u*Width))];
   float fx=u*Width-.5f,fy=v*Height-.5f;int x=(int)Math.Floor(fx),y=(int)Math.Floor(fy);
   uint tx=(uint)Math.Min(256,(int)((fx-x)*256+.5f)),ty=(uint)Math.Min(256,(int)((fy-y)*256+.5f));if(x<0)x=Width-1;if(y<0)y=Height-1;
   int x2=x+1==Width?0:x+1,y2=y+1==Height?0:y+1;
   return unchecked((int)Lerp(Lerp((uint)Pixels[y*Width+x],(uint)Pixels[y*Width+x2],tx),Lerp((uint)Pixels[y2*Width+x],(uint)Pixels[y2*Width+x2],tx),ty));
  }
 }
 internal static class ModelRaster {
  internal static float Edge(float ax,float ay,float bx,float by,float x,float y)=>(bx-ax)*(y-ay)-(by-ay)*(x-ax);
  internal static ModelPoint[] Project(ModelPoint[] points,ModelAngle a){
   float cy=(float)Math.Cos(a.Yaw),sy=(float)Math.Sin(a.Yaw),cp=(float)Math.Cos(a.Pitch),sp=(float)Math.Sin(a.Pitch);var result=new ModelPoint[points.Length];
   for(int i=0;i<points.Length;i++){var p=points[i];float x=cy*p.X-sy*p.Y,y=sy*p.X+cy*p.Y;result[i]=new ModelPoint(x,cp*p.Z+sp*y,-cp*y+sp*p.Z);}return result;
  }
  internal static float FixedScale(ModelRenderData data,int width,int height,float zoom)=>Math.Min(width,height)*.88f/(2*Math.Max(.0001f,data.Radius))*zoom;
  internal static bool ClipSpan(float value,float slope,ref int lo,ref int hi){
   if(Math.Abs(slope)<1e-12f)return value>=-0.0001f;
   double cross=-(double)value/slope;
   if(slope>0){if(cross>hi+2.0)return false;if(cross>lo)lo=Math.Max(lo,(int)Math.Floor(cross)-1);}
   else{if(cross<lo-2.0)return false;if(cross<hi)hi=Math.Min(hi,(int)Math.Ceiling(cross)+1);}
   return lo<=hi;
  }
  internal static int[] Render(ModelRenderData d,ModelAngle angle,int width,int height,float zoom,float panX,float panY,int background,CancellationToken token,bool showVehicleColors=false,bool fixedCamera=false,bool showTextures=false,bool highQuality=false,bool forceUnlit=false,bool wireframe=false){
   var pix=new int[width*height];var z=new float[pix.Length];for(int i=0;i<pix.Length;i++){pix[i]=background;z[i]=float.NegativeInfinity;}
   if(d==null||d.Faces.Length==0)return pix;
   var pos=Project(d.Points,angle);var lighting=forceUnlit?ModelLighting.Unlit:d.Lighting;var normals=lighting==ModelLighting.Smooth?Project(d.Normals,angle):null;
   float minX=float.PositiveInfinity,maxX=float.NegativeInfinity,minY=minX,maxY=maxX;foreach(var p in pos){minX=Math.Min(minX,p.X);maxX=Math.Max(maxX,p.X);minY=Math.Min(minY,p.Y);maxY=Math.Max(maxY,p.Y);}
   float scale=fixedCamera?FixedScale(d,width,height,zoom):Math.Min(width/Math.Max(.0001f,maxX-minX),height/Math.Max(.0001f,maxY-minY))*.86f*zoom;
   float cx=fixedCamera?0:(minX+maxX)*.5f,cy=fixedCamera?0:(minY+maxY)*.5f;for(int i=0;i<pos.Length;i++){var v=pos[i];pos[i]=new ModelPoint(width*.5f+panX+(v.X-cx)*scale,height*.5f+panY-(v.Y-cy)*scale,v.Z);}
   float Light(ModelPoint n){n=n.Normalized();return .52f+.48f*Math.Max(0,ModelPoint.Dot(n,new ModelPoint(-.35f,.48f,.80f)));}
   float[] intensities=null;if(normals!=null){intensities=new float[normals.Length];for(int i=0;i<normals.Length;i++)intensities[i]=ModelPoint.Dot(normals[i],normals[i])<.0001f?-1:Light(normals[i]);}
   long budget=0,limit=highQuality?80000000L:width*height<=128*128?2000000L:24000000L;
   for(int i=0;i<d.Faces.Length;i++){if((i&63)==0)token.ThrowIfCancellationRequested();var t=d.Faces[i];var a=pos[t.A];var b=pos[t.B];var c=pos[t.C];
    float det=Edge(a.X,a.Y,b.X,b.Y,c.X,c.Y);if(Math.Abs(det)<.00001f)continue;
    int x0=Math.Max(0,(int)Math.Floor(Math.Min(a.X,Math.Min(b.X,c.X)))),x1=Math.Min(width-1,(int)Math.Ceiling(Math.Max(a.X,Math.Max(b.X,c.X))));
    int y0=Math.Max(0,(int)Math.Floor(Math.Min(a.Y,Math.Min(b.Y,c.Y)))),y1=Math.Min(height-1,(int)Math.Ceiling(Math.Max(a.Y,Math.Max(b.Y,c.Y))));
    if(x1<x0||y1<y0)continue;
    var face=ModelPoint.Cross(new ModelPoint((b.X-a.X)/scale,-(b.Y-a.Y)/scale,b.Z-a.Z),new ModelPoint((c.X-a.X)/scale,-(c.Y-a.Y)/scale,c.Z-a.Z)).Normalized();if(face.Z<0)face=face*-1;
    int material=d.Vehicle&&showVehicleColors?t.Material:0xd9e2ee;int mr=(material>>16)&255,mg=(material>>8)&255,mb=material&255;
    float la=lighting==ModelLighting.Unlit?1f:Light(face),lb=la,lc=la;
    if(intensities!=null){float Vertex(int k)=>intensities[k]<0?Light(face):intensities[k];la=Vertex(t.A);lb=Vertex(t.B);lc=Vertex(t.C);}
    var tex=showTextures&&d.TextureMaps!=null&&t.Texture>=0&&t.Texture<d.TextureMaps.Length?d.TextureMaps[t.Texture]:null;
    float invDet=1/det,duX=(b.Y-c.Y)*invDet,dvX=(c.Y-a.Y)*invDet,duY=(c.X-b.X)*invDet,dvY=(a.X-c.X)*invDet;
    float rowU=Edge(b.X,b.Y,c.X,c.Y,x0+.5f,y0+.5f)*invDet,rowV=Edge(c.X,c.Y,a.X,a.Y,x0+.5f,y0+.5f)*invDet;
    float distU=1,distV=1,distW=1;if(wireframe){distU=1/Math.Max(.000001f,(float)Math.Sqrt(duX*duX+duY*duY));distV=1/Math.Max(.000001f,(float)Math.Sqrt(dvX*dvX+dvY*dvY));distW=1/Math.Max(.000001f,(float)Math.Sqrt((duX+dvX)*(duX+dvX)+(duY+dvY)*(duY+dvY)));}
    for(int y=y0;y<=y1;y++,rowU+=duY,rowV+=dvY){if((y&15)==0)token.ThrowIfCancellationRequested();
     // Intersect all three barycentric half-planes with this scan line.
     // A small conservative margin preserves boundary pixels.
     int lo=0,hi=x1-x0;
     if(!ClipSpan(rowU,duX,ref lo,ref hi)||!ClipSpan(rowV,dvX,ref lo,ref hi)||!ClipSpan(1-rowU-rowV,-duX-dvX,ref lo,ref hi))continue;
     budget+=hi-lo+1;if(budget>limit)return pix;float u=rowU+lo*duX,v=rowV+lo*dvX;for(int x=x0+lo;x<=x0+hi;x++,u+=duX,v+=dvX){float w=1-u-v;if(u<0||v<0||w<0)continue;int k=y*width+x;float depth=u*a.Z+v*b.Z+w*c.Z;if(depth<=z[k])continue;
     int red=mr,green=mg,blue=mb;
     if(tex!=null){var ua=d.Uvs[t.A];var ub=d.Uvs[t.B];var uc=d.Uvs[t.C];int color=tex.Sample(u*ua.U+v*ub.U+w*uc.U,u*ua.V+v*ub.V+w*uc.V,highQuality);if((uint)color>>24<128)continue;red=(color>>16)&255;green=(color>>8)&255;blue=color&255;if(d.Vehicle&&showVehicleColors){red=red*mr/255;green=green*mg/255;blue=blue*mb/255;}}
     z[k]=depth;float l=u*la+v*lb+w*lc;if(lighting==ModelLighting.Unlit)l=1;int r=(int)(red*l),g=(int)(green*l),bl=(int)(blue*l);pix[k]=unchecked((int)0xff000000)|(r<<16)|(g<<8)|bl;if(wireframe){float edge=Math.Min(u*distU,Math.Min(v*distV,w*distW));pix[k]=edge<1.1f?unchecked((int)0xff74dfca):unchecked((int)0xff29343c);}
    }}

   }
   return pix;
  }
 }
}
