using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 static class ModelBitmap {
  internal static Bitmap Create(ModelRenderData data,ModelAngle angle,int width,int height,float zoom,float panX,float panY,CancellationToken token,bool showVehicleColors=false,bool fixedCamera=false,bool showTextures=false,bool highQuality=false,bool unlit=false,bool wireframe=false,bool transparentBackground=false){
   var pixels=ModelRaster.Render(data,angle,width,height,zoom,panX,panY,transparentBackground?0:Theme.Bg.ToArgb(),token,showVehicleColors,fixedCamera,showTextures,highQuality,unlit,wireframe);
   var bitmap=new Bitmap(width,height,PixelFormat.Format32bppArgb);var locked=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
   try{for(int y=0;y<height;y++)Marshal.Copy(pixels,y*width,IntPtr.Add(locked.Scan0,y*locked.Stride),width);}finally{bitmap.UnlockBits(locked);}return bitmap;
  }
 }
 sealed class ModelPreview:Control {
  ModelRenderData model;readonly ModelNavigation view=new ModelNavigation();Point last;ModelDrag drag;MouseButtons dragButton;Bitmap frame;CancellationTokenSource rendering;string frameRequest="";bool renderingHigh;readonly System.Windows.Forms.Timer wheelIdle=new System.Windows.Forms.Timer{Interval=180};bool wheeling;
  internal event Action<ModelPreview> ViewChanged;
  internal void MatchView(ModelPreview other){if(other==null||ReferenceEquals(other,this))return;view.CopyFrom(other.view);wheeling=true;wheelIdle.Stop();wheelIdle.Start();Invalidate();}
  internal bool ShowVehicleColors{get;set;}
  internal bool ShowTextures{get;set;}=true;internal bool Unlit{get;set;}internal bool Wireframe{get;set;}
  internal string Message="Select a DFF model";internal bool Reduced=>model?.Reduced??false;
  internal ModelPreview(){DoubleBuffered=true;BackColor=Theme.Bg;ForeColor=Theme.Muted;TabStop=true;SetStyle(ControlStyles.ResizeRedraw,true);wheelIdle.Tick+=(o,e)=>{wheelIdle.Stop();wheeling=false;Invalidate();};}
  internal void SetModel(ModelRenderData value,string message=null,bool preserveView=false){if(!ReferenceEquals(model,value)){rendering?.Cancel();rendering=null;frame?.Dispose();frame=null;frameRequest="";}model=value;Message=message??"";if(!preserveView){view.Reset();if(value!=null)view.SetAngle(value.Angle);}Invalidate();}
  internal ModelAngle CurrentAngle=>new ModelAngle(view.Yaw,view.Pitch);
  internal void FrameModel(){view.Frame();Invalidate();ViewChanged?.Invoke(this);}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Focus();if((e.Button==MouseButtons.Left||e.Button==MouseButtons.Middle)&&model!=null){dragButton=e.Button;drag=ModelNavigation.DragMode((ModifierKeys&Keys.Shift)!=0,(ModifierKeys&Keys.Control)!=0);last=e.Location;Capture=true;Cursor=drag==ModelDrag.Zoom?Cursors.SizeNS:Cursors.SizeAll;}}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(drag!=ModelDrag.None){view.Drag(drag,e.X-last.X,e.Y-last.Y);last=e.Location;Invalidate();ViewChanged?.Invoke(this);}}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(e.Button==dragButton){drag=ModelDrag.None;Capture=false;Cursor=Cursors.Default;Invalidate();}}
  protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){drag=ModelDrag.None;Cursor=Cursors.Default;Invalidate();}}
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);if(model!=null){view.Wheel(e.Delta);wheeling=true;wheelIdle.Stop();wheelIdle.Start();Invalidate();ViewChanged?.Invoke(this);}}
  internal bool TryNavigationKey(Keys keys){
   if(model==null||(keys&Keys.Alt)!=0)return false;bool ctrl=(keys&Keys.Control)!=0;switch(keys&Keys.KeyCode){
    case Keys.NumPad1:view.Axis(ModelAxis.Front,ctrl);break;case Keys.NumPad3:view.Axis(ModelAxis.Right,ctrl);break;case Keys.NumPad7:view.Axis(ModelAxis.Top,ctrl);break;
    case Keys.NumPad4:if(ctrl)view.Pan(-30,0);else view.OrbitStep(-1,0);break;case Keys.NumPad6:if(ctrl)view.Pan(30,0);else view.OrbitStep(1,0);break;
    case Keys.NumPad2:if(ctrl)view.Pan(0,30);else view.OrbitStep(0,-1);break;case Keys.NumPad8:if(ctrl)view.Pan(0,-30);else view.OrbitStep(0,1);break;
    case Keys.Decimal:case Keys.Home:FrameModel();return true;default:return false;
   }Invalidate();ViewChanged?.Invoke(this);return true;
  }
  protected override bool ProcessCmdKey(ref Message msg,Keys keyData){return TryNavigationKey(keyData)||base.ProcessCmdKey(ref msg,keyData);}
  internal void SaveImage(IWin32Window owner){if(model==null)return;using(var dialog=new SaveFileDialog{Title="Save model preview",Filter="PNG image (*.png)|*.png",DefaultExt="png",AddExtension=true,FileName="Model preview.png"}){if(dialog.ShowDialog(owner)!=DialogResult.OK)return;try{int w=Math.Max(1,ClientSize.Width),h=Math.Max(1,ClientSize.Height);float ratio=Math.Min(1,1600f/Math.Max(w,h));using(var image=ModelBitmap.Create(model,CurrentAngle,Math.Max(1,(int)(w*ratio)),Math.Max(1,(int)(h*ratio)),view.Zoom,view.PanX*ratio,view.PanY*ratio,CancellationToken.None,ShowVehicleColors,true,ShowTextures,true,Unlit,Wireframe,true))image.Save(dialog.FileName,ImageFormat.Png);}catch(Exception ex){MessageBox.Show(owner,ex.Message,"Preview export");}}}
  async void QueueRender(string key,int w,int h,float ratio,bool high){
   rendering?.Cancel();var source=new CancellationTokenSource();rendering=source;frameRequest=key;renderingHigh=high;
   var snapshot=model;var angle=CurrentAngle;float zoom=view.Zoom,panX=view.PanX*ratio,panY=view.PanY*ratio;bool colors=ShowVehicleColors,textured=ShowTextures,unlit=Unlit,wire=Wireframe;Bitmap result=null;
   try{result=await Task.Run(()=>ModelBitmap.Create(snapshot,angle,w,h,zoom,panX,panY,source.Token,colors,true,textured,high,unlit,wire),source.Token);
    if(IsDisposed||rendering!=source||source.IsCancellationRequested)return;
    frame?.Dispose();frame=result;result=null;Invalidate();
   }catch(OperationCanceledException){}catch(Exception ex){if(!IsDisposed&&rendering==source){Message=ex.Message;Invalidate();}}
   finally{result?.Dispose();if(rendering==source){rendering=null;if(!IsDisposed){if(source.IsCancellationRequested)frameRequest="";Invalidate();}}source.Dispose();}
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var rect=ClientRectangle;if(rect.Width<3||rect.Height<3)return;
   if(model==null){TextRenderer.DrawText(e.Graphics,Message,Font,rect,ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);return;}
   bool high=drag==ModelDrag.None&&!wheeling;int max=high?1400:400;float ratio=Math.Min(high?1.35f:1f,max/(float)Math.Max(rect.Width,rect.Height));int w=Math.Max(1,(int)(rect.Width*ratio)),h=Math.Max(1,(int)(rect.Height*ratio));
   string key=FormattableString.Invariant($"{w}:{h}:{view.Yaw:R}:{view.Pitch:R}:{view.Zoom:R}:{view.PanX:R}:{view.PanY:R}:{ratio:R}:{ShowVehicleColors}:{ShowTextures}:{Unlit}:{Wireframe}:{high}");
   if(key!=frameRequest){if(rendering==null)QueueRender(key,w,h,ratio,high);else if(!high&&renderingHigh)rendering.Cancel();}
   if(frame!=null){e.Graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;e.Graphics.DrawImage(frame,rect);}
   else TextRenderer.DrawText(e.Graphics,string.IsNullOrEmpty(Message)?"Rendering model…":Message,Font,rect,ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
  }
  protected override void Dispose(bool disposing){if(disposing){wheelIdle.Stop();wheelIdle.Dispose();rendering?.Cancel();frame?.Dispose();frame=null;}base.Dispose(disposing);}
 }
}
