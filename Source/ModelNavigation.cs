using System;
namespace ThorAssetLibrary {
 internal enum ModelDrag { None, Orbit, Pan, Zoom }
 internal enum ModelAxis { Front, Right, Top }
 internal sealed class ModelNavigation {
  const float HalfPi=(float)(Math.PI/2),Step=(float)(Math.PI/12);
  internal float Yaw{get;private set;}=.6f;
  internal float Pitch{get;private set;}=.36f;
  internal float Zoom{get;private set;}=1;
  internal float PanX{get;private set;}
  internal float PanY{get;private set;}
  internal static ModelDrag DragMode(bool shift,bool control)=>shift?ModelDrag.Pan:control?ModelDrag.Zoom:ModelDrag.Orbit;
  internal void SetAngle(ModelAngle a){Yaw=a.Yaw;Pitch=a.Pitch;Frame();}
  internal void Reset(){Yaw=.6f;Pitch=.36f;Frame();}
  internal void CopyFrom(ModelNavigation other){Yaw=other.Yaw;Pitch=other.Pitch;Zoom=other.Zoom;PanX=other.PanX;PanY=other.PanY;}
  internal void Frame(){PanX=PanY=0;Zoom=1;}
  internal void Orbit(float dx,float dy){Yaw=(Yaw+dx)%(float)(2*Math.PI);Pitch=Math.Max(-HalfPi,Math.Min(HalfPi,Pitch+dy));}
  internal void Pan(float dx,float dy){PanX=Math.Max(-100000,Math.Min(100000,PanX+dx));PanY=Math.Max(-100000,Math.Min(100000,PanY+dy));}
  internal void ZoomBy(double factor){float next=(float)Math.Max(.12,Math.Min(20,Zoom*factor));float ratio=next/Zoom;PanX*=ratio;PanY*=ratio;Zoom=next;}
  internal void Wheel(int delta)=>ZoomBy(Math.Pow(1.15,delta/120.0));
  internal void Drag(ModelDrag mode,int dx,int dy){
   if(mode==ModelDrag.Orbit)Orbit(dx*.012f,dy*.012f);
   else if(mode==ModelDrag.Pan)Pan(dx,dy);
   else if(mode==ModelDrag.Zoom)ZoomBy(Math.Exp(-dy*.012));
  }
  internal void Axis(ModelAxis axis,bool opposite){
   if(axis==ModelAxis.Front){Yaw=opposite?(float)Math.PI:0;Pitch=0;}
   else if(axis==ModelAxis.Right){Yaw=opposite?HalfPi:-HalfPi;Pitch=0;}
   else{Yaw=opposite?(float)Math.PI:0;Pitch=opposite?-HalfPi:HalfPi;}
  }
  internal void OrbitStep(int x,int y)=>Orbit(x*Step,y*Step);
  // Z-up orthographic view: front shows X to the right, Z up; top shows Y up.
  internal ModelPoint Project(ModelPoint p,float cy,float sy,float cp,float sp){
   float x=cy*p.X-sy*p.Y,y=sy*p.X+cy*p.Y;
   return new ModelPoint(x,cp*p.Z+sp*y,-cp*y+sp*p.Z);
  }
 }
}
