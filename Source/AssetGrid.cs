using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Collections.Concurrent;
namespace ThorAssetLibrary {
 sealed class AssetGrid:Control {
  public List<Asset> Items=new List<Asset>();
  public HashSet<string> Selected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  public int Tile=152;
  public event Action SelectionChanged;
  public event Action<Asset> OpenAsset;
  public event Action CopyRequested;
  public event Action<string> ThumbnailReady;
  readonly Queue<Asset> requests=new Queue<Asset>();
  readonly HashSet<string> inFlight=new HashSet<string>(),failed=new HashSet<string>();
  readonly object gate=new object();
  sealed class Loaded{public Asset Asset;public Bitmap Bitmap;public int Seam;}
  readonly ConcurrentQueue<Loaded> results=new ConcurrentQueue<Loaded>();
  int workers=0;bool stopping;
  readonly int maxWorkers=Math.Min(4,Math.Max(2,Environment.ProcessorCount/2));
  readonly Timer repaint=new Timer{Interval=25};
  readonly Store store;
  readonly Dictionary<string,int> seams=new Dictionary<string,int>();
  readonly Dictionary<string,Bitmap> images=new Dictionary<string,Bitmap>();
  readonly LinkedList<string> lru=new LinkedList<string>();
  readonly Dictionary<string,LinkedListNode<string>> nodes=new Dictionary<string,LinkedListNode<string>>();
  const long CacheBudget=96L*1024*1024;
  long cachedBytes;
  const int Gap=14, MarginX=18, MarginY=16, Rail=12;
  int anchor=-1,scrollY=0,direction=1,dragOrigin,scrollOrigin;
  Point down; bool dragReady,barDrag;
  bool marqueePending,marqueeActive;
  Point marqueeStart,marqueeEnd;
  HashSet<string> marqueeBaseline;
  MarqueeMode marqueeMode;
  List<Asset> deferredItems;
  readonly Timer marqueeTimer=new Timer{Interval=35};
  public AssetGrid(Store s){store=s;DoubleBuffered=true;BackColor=Theme.Bg;TabStop=true;SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw,true);
   repaint.Tick+=(o,e)=>DrainResults();repaint.Start();marqueeTimer.Tick+=(o,e)=>MarqueeScroll();
  }
  int Columns {get{return Math.Max(1,(ClientSize.Width-Rail-2*MarginX+Gap)/(Tile+Gap));}}
  int CardH {get{return Tile+52;}}
  int RowH {get{return CardH+Gap;}}
  int MaxScroll{get{return Math.Max(0,MarginY*2+((Items.Count+Columns-1)/Columns)*RowH-Height);}}
  int FirstVisible{get{return Math.Max(0,(scrollY-MarginY)/RowH)*Columns;}}
  int LastVisible{get{return Math.Min(Items.Count,FirstVisible+(Height/RowH+2)*Columns);}}
  Rectangle RailRect{get{return new Rectangle(Math.Max(0,Width-Rail),6,Rail-3,Math.Max(1,Height-12));}}
  Rectangle ThumbRect{get{var r=RailRect;int thumb=Math.Min(r.Height,Math.Max(25,(int)((long)r.Height*Math.Max(1,Height)/Math.Max(1,MaxScroll+Height))));return new Rectangle(r.X+1,r.Y+(MaxScroll==0?0:(int)((long)(r.Height-thumb)*scrollY/MaxScroll)),Math.Max(1,r.Width-2),thumb);}}
  public void SetItems(List<Asset> items,bool preserve=false){
   if(marqueePending&&preserve){deferredItems=items;return;}
   if(marqueePending)EndMarquee(false,false);deferredItems=null;
   Items=items;Selected.IntersectWith(items.Select(a=>a.Path));anchor=-1;if(!preserve)scrollY=0;
   LayoutGrid();SelectionChanged?.Invoke();
  }
  internal bool SelectPath(string path){int index=Items.FindIndex(a=>string.Equals(a.Path,path,StringComparison.OrdinalIgnoreCase));if(index<0)return false;Selected.Clear();Selected.Add(Items[index].Path);anchor=index;ScrollTo(Math.Max(0,MarginY+(index/Columns)*RowH-MarginY));QueueViewport(Items[index]);Invalidate();SelectionChanged?.Invoke();return true;}
  public void LayoutGrid(){if(store==null)return;scrollY=Math.Max(0,Math.Min(scrollY,MaxScroll));QueueViewport();Invalidate();}
  protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(Visible)QueueViewport();else if(gate!=null)lock(gate)requests.Clear();}
  protected override void OnResize(EventArgs e){base.OnResize(e);if(marqueePending)EndMarquee(false);LayoutGrid();}
  void ScrollTo(int y){int next=Math.Max(0,Math.Min(MaxScroll,y));if(next==scrollY)return;direction=next>scrollY?1:-1;scrollY=next;QueueViewport();if(marqueeActive)UpdateMarquee(PointToClient(Cursor.Position));Invalidate();}
  internal bool TryHoverWheel(int delta){if(!WheelMath.CanMove(scrollY,MaxScroll,delta))return false;ScrollTo(WheelMath.PixelTarget(scrollY,MaxScroll,delta,RowH*2));return true;}
  protected override void OnMouseWheel(MouseEventArgs e){TryHoverWheel(e.Delta);base.OnMouseWheel(e);}
  Bitmap GetThumb(Asset a){string k=a.Thumb??"";Bitmap b;if(images.TryGetValue(k,out b)){lru.Remove(nodes[k]);nodes[k]=lru.AddLast(k);return b;}return null;}
  void QueueViewport(Asset priority=null){
   if(stopping||store==null||!Visible)return;var wanted=new List<Asset>();var keys=new HashSet<string>();
   Action<Asset> want=a=>{string k=a.Thumb;if(!string.IsNullOrEmpty(k)&&!images.ContainsKey(k)&&!failed.Contains(k)&&keys.Add(k))wanted.Add(a);};
   if(priority!=null)want(priority);
   for(int i=FirstVisible;i<LastVisible;i++)want(Items[i]);
   // Prefetch two rows in both directions, leading with current scroll direction.
   int n=Columns;
   Action ahead=()=>{for(int i=LastVisible;i<Math.Min(Items.Count,LastVisible+n);i++)want(Items[i]);};
   Action behind=()=>{for(int i=FirstVisible-1;i>=Math.Max(0,FirstVisible-n);i--)want(Items[i]);};
   if(direction>0){ahead();behind();}else{behind();ahead();}
   lock(gate){requests.Clear();foreach(var a in wanted)if(!inFlight.Contains(a.Thumb))requests.Enqueue(a);
    while(workers<maxWorkers&&workers<requests.Count){workers++;Task.Run((Action)Worker);}
   }
  }
  void Worker(){
   while(true){Asset a;lock(gate){if(stopping||requests.Count==0){workers--;return;}a=requests.Dequeue();inFlight.Add(a.Thumb);}
    Bitmap b=null;int seam=0;try{b=store.LoadOrCreateThumbnail(a);if(b!=null)seam=!SeamlessRules.Eligible(a.Path)?0:a.SeamlessAxesV2??SeamlessRules.Detect(b.Width,b.Height,(x,y)=>b.GetPixel(x,y).ToArgb());}catch{}
    lock(gate){if(stopping){if(b!=null)b.Dispose();workers--;return;}results.Enqueue(new Loaded{Asset=a,Bitmap=b,Seam=seam});}
   }
  }
  void DrainResults(){
   Loaded r;bool changed=false,selectedChanged=false;
   int budget=16;while(budget-->0&&results.TryDequeue(out r)){
    string k=r.Asset.Thumb;lock(gate)inFlight.Remove(k);
    if(r.Bitmap==null)failed.Add(k);
    else if(images.ContainsKey(k))r.Bitmap.Dispose();
    else{images[k]=r.Bitmap;seams[k]=r.Seam;nodes[k]=lru.AddLast(k);cachedBytes+=(long)r.Bitmap.Width*r.Bitmap.Height*4;}
    if(r.Bitmap!=null)r.Asset.SeamlessAxesV2=r.Seam;
    changed=true;if(Selected.Contains(r.Asset.Path))selectedChanged=true;
   }
   if(!changed)return;
   while(images.Count>1200||cachedBytes>CacheBudget){string k=lru.First.Value;lru.RemoveFirst();nodes.Remove(k);var b=images[k];cachedBytes-=(long)b.Width*b.Height*4;b.Dispose();images.Remove(k);seams.Remove(k);}
   Invalidate();if(!marqueePending&&selectedChanged&&Selected.Count==1)ThumbnailReady?.Invoke(Selected.First());
  }
  public Bitmap PreviewCopy(Asset a){var b=GetThumb(a);if(b==null){QueueViewport(a);return null;}return new Bitmap(b);}
  public void RetryFailed(){failed.Clear();}
  public void ClearMemory(){foreach(var b in images.Values)b.Dispose();images.Clear();seams.Clear();nodes.Clear();lru.Clear();failed.Clear();cachedBytes=0;Invalidate();}
  protected override void Dispose(bool disposing){if(disposing){repaint.Stop();repaint.Dispose();marqueePending=marqueeActive=false;marqueeTimer.Stop();marqueeTimer.Dispose();lock(gate){stopping=true;requests.Clear();Loaded r;while(results.TryDequeue(out r))if(r.Bitmap!=null)r.Bitmap.Dispose();}ClearMemory();}base.Dispose(disposing);}
  Rectangle Card(int i){return new Rectangle(MarginX+i%Columns*(Tile+Gap),MarginY+i/Columns*RowH-scrollY,Tile,CardH);}
  int Hit(Point p){int x=p.X-MarginX,y=p.Y-MarginY+scrollY;if(x<0||y<0||p.X>=Width-Rail)return -1;int c=x/(Tile+Gap),r=y/RowH;if(c>=Columns||x%(Tile+Gap)>=Tile||y%RowH>=CardH)return -1;int n=r*Columns+c;return n<Items.Count?n:-1;}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);var g=e.Graphics;g.Clear(Theme.Bg);g.SmoothingMode=SmoothingMode.AntiAlias;
   if(Items.Count==0){
    TextRenderer.DrawText(g,"No textures to display",Theme.Heading,new Rectangle(0,Math.Max(15,Height/2-35),Width-15,32),Theme.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    TextRenderer.DrawText(g,"Add a folder or change your filters.",Font,new Rectangle(0,Math.Max(48,Height/2),Width-15,30),Theme.Muted,TextFormatFlags.HorizontalCenter);return;
   }
   int first=FirstVisible,last=LastVisible;
   var titleFlags=TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
   for(int i=first;i<last;i++){
    var a=Items[i];var r=Card(i);bool sel=Selected.Contains(a.Path);
    using(var shape=Theme.Round(r,10))using(var brush=new SolidBrush(sel?Theme.Selected:Theme.Panel))g.FillPath(brush,shape);
    var photo=new Rectangle(r.X+6,r.Y+6,r.Width-12,Tile-8);
    using(var photoBackground=new SolidBrush(Theme.Bg))g.FillRectangle(photoBackground,photo);
    var image=GetThumb(a);
    if(image!=null){double s=Math.Min((double)photo.Width/image.Width,(double)photo.Height/image.Height);int w=(int)(image.Width*s),h=(int)(image.Height*s);
     g.InterpolationMode=s>1?InterpolationMode.NearestNeighbor:InterpolationMode.Bilinear;g.PixelOffsetMode=PixelOffsetMode.Half;
     var dest=new Rectangle(photo.X+(photo.Width-w)/2,photo.Y+(photo.Height-h)/2,w,h);if(a.Transparent)DrawChecker(g,dest);g.DrawImage(image,dest);
    }
    else TextRenderer.DrawText(g,failed.Contains(a.Thumb)?"Unavailable":"Loading…",Theme.Small,photo,Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    int seam=a.SeamlessAxesV2??(a.Thumb!=null&&seams.TryGetValue(a.Thumb,out int cachedSeam)?cachedSeam:0);if(seam!=0){string label=SeamlessRules.Label(seam);var sz=TextRenderer.MeasureText(label,Theme.Small);var badge=new Rectangle(photo.X+2,photo.Y+2,Math.Min(photo.Width-4,sz.Width+4),18);using(var bg=new SolidBrush(Color.FromArgb(224,24,39,39)))g.FillRectangle(bg,badge);TextRenderer.DrawText(g,label,Theme.Small,badge,Theme.Accent,titleFlags);}
    TextRenderer.DrawText(g,Path.GetFileName(a.Path),Font,new Rectangle(r.X+7,r.Y+Tile+5,r.Width-14,18),Theme.Text,titleFlags);
    TextRenderer.DrawText(g,(a.Width>0?a.Width+" × "+a.Height:"Pending")+"  ·  "+a.Format,Theme.Small,new Rectangle(r.X+7,r.Y+Tile+24,r.Width-14,18),Theme.Muted,titleFlags);
    if(sel)using(var pen=new Pen(Theme.Accent,2))using(var shape=Theme.Round(new Rectangle(r.X+1,r.Y+1,r.Width-2,r.Height-2),9))g.DrawPath(pen,shape);
   }
   if(marqueeActive){
    var r=MarqueeSelection.Bounds(marqueeStart,marqueeEnd);r.Offset(0,-scrollY);
    var clip=Rectangle.Intersect(r,new Rectangle(0,0,Math.Max(1,Width-Rail),Height));
    if(clip.Width>0&&clip.Height>0){using(var fill=new SolidBrush(Color.FromArgb(42,Theme.Accent)))g.FillRectangle(fill,clip);using(var pen=new Pen(Theme.Accent,1))g.DrawRectangle(pen,clip.X,clip.Y,Math.Max(0,clip.Width-1),Math.Max(0,clip.Height-1));}
   }
   if(MaxScroll>0){using(var p=Theme.Round(ThumbRect,4))using(var b=new SolidBrush(barDrag?Theme.Accent:Theme.Line))g.FillPath(b,p);}
  }
  internal static void DrawChecker(Graphics g,Rectangle rect) {
   using(var b=new SolidBrush(Color.FromArgb(255,255,255)))g.FillRectangle(b,rect);
   using(var b=new SolidBrush(Color.FromArgb(173,173,173)))for(int y=0;y<rect.Height;y+=12)for(int x=0;x<rect.Width;x+=12)if(((x+y)/12)%2==0)g.FillRectangle(b,rect.X+x,rect.Y+y,Math.Min(12,rect.Width-x),Math.Min(12,rect.Height-y));
  }
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);Focus();
   if(e.Button==MouseButtons.Left&&MaxScroll>0&&RailRect.Contains(e.Location)){
    var rect=ThumbRect;if(!rect.Contains(e.Location)){int travel=Math.Max(1,RailRect.Height-rect.Height);ScrollTo((int)((long)(e.Y-RailRect.Y-rect.Height/2)*MaxScroll/travel));}
    barDrag=true;Capture=true;dragOrigin=e.Y;scrollOrigin=scrollY;Invalidate();return;
   }
   int i=Hit(e.Location);down=e.Location;dragReady=e.Button==MouseButtons.Left&&i>=0;
   if(i<0&&e.Button==MouseButtons.Left&&e.X<Width-Rail){
    marqueePending=true;marqueeActive=false;marqueeStart=marqueeEnd=ContentPoint(e.Location);
    marqueeBaseline=new HashSet<string>(Selected,StringComparer.OrdinalIgnoreCase);
    marqueeMode=(ModifierKeys&Keys.Control)!=0?MarqueeMode.Toggle:(ModifierKeys&Keys.Shift)!=0?MarqueeMode.Add:MarqueeMode.Replace;
    Capture=true;return;
   }
   if(i<0){if(e.Button==MouseButtons.Left)Selected.Clear();}
   else if(e.Button==MouseButtons.Right){if(!Selected.Contains(Items[i].Path)){Selected.Clear();Selected.Add(Items[i].Path);anchor=i;}}
   else if((ModifierKeys&Keys.Shift)!=0&&anchor>=0){if((ModifierKeys&Keys.Control)==0)Selected.Clear();for(int n=Math.Min(anchor,i);n<=Math.Max(anchor,i);n++)Selected.Add(Items[n].Path);}
   else if((ModifierKeys&Keys.Control)!=0){if(!Selected.Add(Items[i].Path))Selected.Remove(Items[i].Path);anchor=i;}
   else if(!Selected.Contains(Items[i].Path)){Selected.Clear();Selected.Add(Items[i].Path);anchor=i;}
   else anchor=i;
   Invalidate();SelectionChanged?.Invoke();
  }
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(barDrag){barDrag=false;Capture=false;Invalidate();return;}if(marqueePending&&e.Button==MouseButtons.Left){if(marqueeActive)UpdateMarquee(e.Location);else if(marqueeMode==MarqueeMode.Replace)Selected.Clear();EndMarquee(true);return;}if(dragReady&&e.Button==MouseButtons.Left&&(ModifierKeys&(Keys.Control|Keys.Shift))==0){int i=Hit(e.Location);if(i>=0){Selected.Clear();Selected.Add(Items[i].Path);anchor=i;Invalidate();SelectionChanged?.Invoke();}}dragReady=false;}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(marqueePending){if(!marqueeActive&&(Math.Abs(e.X-down.X)>3||Math.Abs(e.Y-down.Y)>3)){marqueeActive=true;marqueeTimer.Start();}if(marqueeActive)UpdateMarquee(e.Location);return;}if(barDrag){int travel=Math.Max(1,RailRect.Height-ThumbRect.Height);ScrollTo(scrollOrigin+(int)((long)(e.Y-dragOrigin)*MaxScroll/travel));return;}if(dragReady&&e.Button==MouseButtons.Left&&(Math.Abs(e.X-down.X)>SystemInformation.DragSize.Width||Math.Abs(e.Y-down.Y)>SystemInformation.DragSize.Height)){
   dragReady=false;var paths=ArchiveIO.MaterializeMany(Selected);if(paths.Length>0){var data=new DataObject(DataFormats.FileDrop,paths);DoDragDrop(data,DragDropEffects.Copy);}
  }}
  Point ContentPoint(Point p)=>new Point(Math.Max(0,Math.Min(Width-Rail-1,p.X)),Math.Max(0,Math.Min(Height-1,p.Y))+scrollY);
  void UpdateMarquee(Point p){
   if(!marqueeActive)return;marqueeEnd=ContentPoint(p);
   var area=MarqueeSelection.Bounds(marqueeStart,marqueeEnd);
   Selected=MarqueeSelection.Combine(marqueeBaseline,MarqueeSelection.Hits(area,Items.Count,Columns,Tile,CardH,Gap,MarginX,MarginY).Select(i=>Items[i].Path),marqueeMode);Invalidate();
  }
  void MarqueeScroll(){
   if(!marqueeActive)return;var p=PointToClient(Cursor.Position);int edge=28;
   if(p.Y<edge)ScrollTo(scrollY-Math.Min(65,Math.Max(5,edge-p.Y)));
   else if(p.Y>Height-edge)ScrollTo(scrollY+Math.Min(65,Math.Max(5,p.Y-Height+edge)));
  }
  void EndMarquee(bool commit,bool applyDeferred=true){
   if(!marqueePending)return;if(!commit&&marqueeBaseline!=null)Selected=marqueeBaseline;
   marqueePending=marqueeActive=false;marqueeBaseline=null;marqueeTimer.Stop();Capture=false;dragReady=false;anchor=-1;
   var later=deferredItems;deferredItems=null;
   if(applyDeferred&&later!=null){SetItems(later,true);return;}
   Invalidate();SelectionChanged?.Invoke();
  }
  protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(marqueePending&&!Capture){bool complete=(Control.MouseButtons&MouseButtons.Left)==0;if(complete&&marqueeActive)UpdateMarquee(PointToClient(Cursor.Position));else if(complete&&marqueeMode==MarqueeMode.Replace)Selected.Clear();EndMarquee(complete);}if(barDrag&&!Capture)barDrag=false;}
  protected override void OnMouseDoubleClick(MouseEventArgs e){base.OnMouseDoubleClick(e);int i=Hit(e.Location);if(i>=0&&e.Button==MouseButtons.Left)OpenAsset?.Invoke(Items[i]);}
  protected override bool ProcessCmdKey(ref Message msg,Keys keyData){if(keyData==Keys.Escape&&marqueePending){EndMarquee(false);return true;}if(keyData==Keys.PageDown){ScrollTo(scrollY+Height);return true;}if(keyData==Keys.PageUp){ScrollTo(scrollY-Height);return true;}if(keyData==Keys.Home){ScrollTo(0);return true;}if(keyData==Keys.End){ScrollTo(MaxScroll);return true;}if(keyData==(Keys.Control|Keys.C)){CopyRequested?.Invoke();return true;}if(keyData==(Keys.Control|Keys.A)){Selected=new HashSet<string>(Items.Select(a=>a.Path),StringComparer.OrdinalIgnoreCase);SelectionChanged?.Invoke();Invalidate();return true;}if(keyData==Keys.Enter&&Selected.Count==1){OpenAsset?.Invoke(Items.First(a=>Selected.Contains(a.Path)));return true;}return base.ProcessCmdKey(ref msg,keyData);}
 }
 static class Theme {
  public static readonly Color Bg=Color.FromArgb(16,23,31),Panel=Color.FromArgb(25,34,44),Control=Color.FromArgb(32,44,55),Text=Color.FromArgb(234,241,246),Muted=Color.FromArgb(160,181,194),Accent=Color.FromArgb(104,222,193),Selected=Color.FromArgb(35,78,78),Line=Color.FromArgb(62,83,98),Hover=Color.FromArgb(40,56,69);
  public static GraphicsPath Round(Rectangle r,int radius){var p=new GraphicsPath();int d=Math.Max(1,Math.Min(radius*2,Math.Min(r.Width,r.Height)));p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
  public static readonly Font Heading=new Font("Segoe UI",15,FontStyle.Bold),Small=new Font("Segoe UI",9),Normal=new Font("Segoe UI",10);
 }
}
