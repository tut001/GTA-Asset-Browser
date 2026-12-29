using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 sealed class ProjectThumbnailGrid:Control {
  List<ProjectCard> items=new List<ProjectCard>();int selected=-1,anchor=-1,scroll,dragY,scrollStart;Point mouseDown,marqueeStart,marqueeEnd;bool marqueePending,marqueeActive;HashSet<string> marqueeBaseline;MarqueeMode marqueeMode;readonly HashSet<string> selection=new HashSet<string>(StringComparer.OrdinalIgnoreCase);bool dragBar,dragItem,paused,stopped,busy,showColors;
  const int Gap=9,Pad=8,Rail=10;int tile=132;
  readonly Dictionary<string,Bitmap> images=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
  readonly LinkedList<string> lru=new LinkedList<string>();readonly Dictionary<string,LinkedListNode<string>> nodes=new Dictionary<string,LinkedListNode<string>>(StringComparer.OrdinalIgnoreCase);
  readonly HashSet<string> failures=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=20},marqueeTimer=new System.Windows.Forms.Timer{Interval=35};CancellationTokenSource work;
  internal bool IsSelecting=>marqueePending;internal event Action Changed,CopyRequested;internal IEnumerable<string> SelectedPaths=>selection.ToArray();internal event Action<Point> ItemMenuRequested;internal event Action<string> ItemActivated,ItemDragRequested;
  internal string SelectedValue=>selected>=0&&selected<items.Count?items[selected].Path:null;
  internal int SelectedIndex{get=>selected;set{int n=value>=0&&value<items.Count?value:-1;if(selected==n&&selection.Count==(n<0?0:1))return;selected=n;selection.Clear();if(n>=0)selection.Add(items[n].Path);anchor=n;EnsureVisible();Invalidate();Changed?.Invoke();}}
  internal bool ShowColors{get=>showColors;set{if(showColors==value)return;showColors=value;CancelWork();Invalidate();}}
  internal int Tile{get=>tile;set{tile=Math.Max(96,Math.Min(216,value));Clamp();Invalidate();}}
  readonly Store store;
  internal ProjectThumbnailGrid(Store store){this.store=store;DoubleBuffered=true;BackColor=Theme.Bg;TabStop=true;SetStyle(ControlStyles.Selectable|ControlStyles.ResizeRedraw|ControlStyles.StandardDoubleClick,true);timer.Tick+=(o,e)=>Next();timer.Start();marqueeTimer.Tick+=(o,e)=>{if(!marqueeActive)return;var p=PointToClient(Cursor.Position);int delta=p.Y<24?-Math.Max(5,24-p.Y):p.Y>Height-24?Math.Max(5,p.Y-Height+24):0;if(delta!=0){ScrollTo(scroll+Math.Max(-55,Math.Min(55,delta)));UpdateMarquee(p);}};}
  int CardW=>Math.Max(48,Math.Min(tile,Width-2*Pad-Rail));
  int CardH=>CardW+39;int RowH=>CardH+Gap;int Columns=>Math.Max(1,(Width-2*Pad-Rail+Gap)/(CardW+Gap));
  int MaxScroll=>Math.Max(0,Pad*2+((items.Count+Columns-1)/Columns)*RowH-Height);
  int First=>Math.Max(0,(scroll-Pad)/RowH)*Columns;int Last=>Math.Min(items.Count,First+(Height/RowH+2)*Columns);
  Rectangle Card(int i)=>new Rectangle(Pad+(i%Columns)*(CardW+Gap),Pad+(i/Columns)*RowH-scroll,CardW,CardH);
  Rectangle RailRect=>new Rectangle(Math.Max(0,Width-Rail),4,Rail-3,Math.Max(1,Height-8));
  Rectangle ThumbRect{get{var r=RailRect;int h=Math.Min(r.Height,Math.Max(20,(int)((long)r.Height*Math.Max(1,Height)/Math.Max(1,MaxScroll+Height))));return new Rectangle(r.X,r.Y+(MaxScroll==0?0:(int)((long)(r.Height-h)*scroll/MaxScroll)),r.Width,h);}}
  string Key(ProjectCard m)=>m.IsModel?(m.Model==null?"missing|"+m.Path:ProjectCard.ModelKey(m.Model,showColors)):"texture|"+m.Path+"|"+(m.Texture?.Modified??0)+"|"+(m.Texture?.Bytes??0);

  internal ProjectCard[] CurrentItems=>items.ToArray();
  internal void SetItems(List<ProjectCard> next,bool preserve=false){
   string prior=SelectedValue;int oldScroll=scroll,first=First;var old=items;
   if(preserve&&old.Count>0&&old.Select(x=>x.Path).SequenceEqual(next.Select(x=>x.Path),StringComparer.OrdinalIgnoreCase)){items=next;Invalidate();return;}
   items=next;selection.IntersectWith(items.Select(m=>m.Path));if(!preserve){selection.Clear();prior=null;}selected=prior==null?-1:items.FindIndex(m=>string.Equals(m.Path,prior,StringComparison.OrdinalIgnoreCase));scroll=preserve?oldScroll:0;if(selected<0&&selection.Count>0)selected=items.FindIndex(m=>selection.Contains(m.Path));anchor=selected;
   if(preserve){for(int i=first;i<Math.Min(old.Count,first+Columns*4);i++){int index=items.FindIndex(m=>string.Equals(m.Path,old[i].Path,StringComparison.OrdinalIgnoreCase));if(index>=0){scroll=oldScroll+(index/Columns-i/Columns)*RowH;break;}}}
   CancelWork();Clamp();if(!preserve)EnsureVisible();Invalidate();
  }
  internal void ResetScroll(){scroll=0;Invalidate();}
  internal void Pause(bool pause){paused=pause;if(pause)CancelWork();}
  internal void ClearCache(){CancelWork();foreach(var b in images.Values)b.Dispose();images.Clear();nodes.Clear();lru.Clear();failures.Clear();Invalidate();}
  void CancelWork(){work?.Cancel();}
  sealed class Loaded {internal string Key;internal Bitmap Image;}
  async void Next(){
   if(stopped||paused||busy||!Visible||Width<30||Height<30)return;
   var batch=new List<Tuple<ProjectCard,string>>();for(int i=First;i<Last&&batch.Count<3;i++){var candidate=items[i];string k=Key(candidate);if(!images.ContainsKey(k)&&!failures.Contains(k))batch.Add(Tuple.Create(candidate,k));}
   if(batch.Count==0)return;busy=true;var tokenSource=new CancellationTokenSource();work=tokenSource;var token=tokenSource.Token;bool colors=showColors;var results=new List<Loaded>();
   try{await Task.Run(()=>{foreach(var job in batch){if(token.IsCancellationRequested)break;Bitmap image=null;try{var card=job.Item1;if(card.IsModel&&card.Model!=null){var m=card.Model;string disk=ModelThumbDiskCache.PathFor(m,job.Item2);image=ModelThumbDiskCache.Read(disk);if(image==null){bool vehicle=ModelRenderData.IsVehicle(m.Category);var data=DffReader.Read(m.Path,token,vehicle,true,vehicle&&colors,true,m.Category=="Skins");var geometry=ModelRenderData.Build(data.Variant(),m.Category,8000,token,m.PlayerPart,m.Name);ModelTextureLoader.Load(geometry,m,token,96);image=ModelBitmap.Create(geometry,ModelAngleSelector.IndexedView(geometry,m.PreferredView),128,128,1,0,0,token,colors,false,true);if(!token.IsCancellationRequested)ModelThumbDiskCache.Save(disk,image);}}else if(!card.IsModel&&card.Texture!=null)image=store.LoadOrCreateThumbnail(card.Texture);}catch(OperationCanceledException){break;}catch(Exception){}results.Add(new Loaded{Key=job.Item2,Image=image});}},token);
    if(stopped||token.IsCancellationRequested)return;
    foreach(var r in results){if(r.Image==null){failures.Add(r.Key);continue;}if(images.ContainsKey(r.Key))continue;images[r.Key]=r.Image;r.Image=null;nodes[r.Key]=lru.AddLast(r.Key);}
    while(images.Count>640){string old=lru.First.Value;lru.RemoveFirst();nodes.Remove(old);images[old].Dispose();images.Remove(old);}Invalidate();
   }catch(OperationCanceledException){}finally{foreach(var r in results)r.Image?.Dispose();if(work==tokenSource)work=null;tokenSource.Dispose();busy=false;}
  }
  Bitmap Get(string key){if(!images.TryGetValue(key,out var b))return null;lru.Remove(nodes[key]);nodes[key]=lru.AddLast(key);return b;}
  void Clamp(){scroll=Math.Max(0,Math.Min(MaxScroll,scroll));}
  void ScrollTo(int y){int next=Math.Max(0,Math.Min(MaxScroll,y));if(Math.Abs(next-scroll)>Math.Max(1,Height))CancelWork();scroll=next;Invalidate();}
  void EnsureVisible(){if(selected<0)return;var r=Card(selected);if(r.Top<0)ScrollTo(scroll+r.Top-Pad);else if(r.Bottom>Height)ScrollTo(scroll+r.Bottom-Height+Pad);}
  internal bool TryHoverWheel(int delta){if(!WheelMath.CanMove(scroll,MaxScroll,delta))return false;ScrollTo(WheelMath.PixelTarget(scroll,MaxScroll,delta,RowH));return true;}
  protected override void OnMouseWheel(MouseEventArgs e){TryHoverWheel(e.Delta);base.OnMouseWheel(e);}
  protected override void OnResize(EventArgs e){base.OnResize(e);Clamp();Invalidate();}
  int Hit(Point p){int x=p.X-Pad,y=p.Y-Pad+scroll;if(x<0||y<0||p.X>=Width-Rail)return -1;int c=x/(CardW+Gap),r=y/RowH;if(c>=Columns||x%(CardW+Gap)>=CardW||y%RowH>=CardH)return -1;int index=r*Columns+c;return index<items.Count?index:-1;}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;g.Clear(Theme.Bg);g.SmoothingMode=SmoothingMode.AntiAlias;var flags=TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
   if(items.Count==0)TextRenderer.DrawText(g,"No project assets to display",Theme.Normal,ClientRectangle,Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
   for(int i=First;i<Last;i++){var m=items[i];var r=Card(i);bool active=selection.Contains(m.Path);using(var shape=Theme.Round(r,8))using(var b=new SolidBrush(active?Theme.Selected:Theme.Panel))g.FillPath(b,shape);
    var photo=new Rectangle(r.X+5,r.Y+5,r.Width-10,CardW-10);using(var b=new SolidBrush(Theme.Bg))g.FillRectangle(b,photo);string k=Key(m);var image=Get(k);
    if(image!=null){float scale=Math.Min(photo.Width/(float)image.Width,photo.Height/(float)image.Height);int w=Math.Max(1,(int)(image.Width*scale)),h=Math.Max(1,(int)(image.Height*scale));g.DrawImage(image,new Rectangle(photo.X+(photo.Width-w)/2,photo.Y+(photo.Height-h)/2,w,h));}else TextRenderer.DrawText(g,failures.Contains(k)?"Unavailable":"Loading…",Theme.Small,photo,Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    TextRenderer.DrawText(g,m.Name,Theme.Normal,new Rectangle(r.X+6,r.Y+CardW,r.Width-12,19),Theme.Text,flags);
    TextRenderer.DrawText(g,m.Category,Theme.Small,new Rectangle(r.X+6,r.Y+CardW+19,r.Width-12,17),Theme.Muted,flags);
    if(active)using(var pen=new Pen(Theme.Accent,2))using(var shape=Theme.Round(new Rectangle(r.X+1,r.Y+1,r.Width-2,r.Height-2),8))g.DrawPath(pen,shape);
   }
   if(marqueeActive){var r=MarqueeSelection.Bounds(marqueeStart,marqueeEnd);r.Offset(0,-scroll);using(var b=new SolidBrush(Color.FromArgb(35,Theme.Accent)))g.FillRectangle(b,r);using(var p=new Pen(Theme.Accent))g.DrawRectangle(p,r);}
   if(MaxScroll>0)using(var shape=Theme.Round(ThumbRect,3))using(var b=new SolidBrush(dragBar?Theme.Accent:Theme.Line))g.FillPath(b,shape);
  }
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Focus();if(e.Button==MouseButtons.Right){int hit=Hit(e.Location);if(hit>=0){if(!selection.Contains(items[hit].Path))SelectedIndex=hit;else{selected=hit;Changed?.Invoke();}ItemMenuRequested?.Invoke(e.Location);}return;}if(e.Button!=MouseButtons.Left)return;
   if(MaxScroll>0&&RailRect.Contains(e.Location)){var r=ThumbRect;if(!r.Contains(e.Location))ScrollTo((int)((long)(e.Y-RailRect.Y-r.Height/2)*MaxScroll/Math.Max(1,RailRect.Height-r.Height)));dragBar=true;Capture=true;dragY=e.Y;scrollStart=scroll;return;}
   int i=Hit(e.Location);mouseDown=e.Location;
   if(i<0){marqueePending=true;marqueeActive=false;marqueeStart=marqueeEnd=new Point(e.X,e.Y+scroll);marqueeBaseline=new HashSet<string>(selection,StringComparer.OrdinalIgnoreCase);marqueeMode=(ModifierKeys&Keys.Control)!=0?MarqueeMode.Toggle:(ModifierKeys&Keys.Shift)!=0?MarqueeMode.Add:MarqueeMode.Replace;Capture=true;return;}
   if((ModifierKeys&Keys.Shift)!=0&&anchor>=0){if((ModifierKeys&Keys.Control)==0)selection.Clear();for(int k=Math.Min(anchor,i);k<=Math.Max(anchor,i);k++)selection.Add(items[k].Path);selected=i;Changed?.Invoke();Invalidate();}
   else if((ModifierKeys&Keys.Control)!=0){if(!selection.Add(items[i].Path))selection.Remove(items[i].Path);selected=selection.Contains(items[i].Path)?i:items.FindIndex(m=>selection.Contains(m.Path));anchor=i;Changed?.Invoke();Invalidate();}
   else if(!selection.Contains(items[i].Path))SelectedIndex=i;else{selected=i;Changed?.Invoke();}
   dragItem=true;
  }
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(marqueePending){if(!marqueeActive&&(Math.Abs(e.X-mouseDown.X)>3||Math.Abs(e.Y-mouseDown.Y)>3)){marqueeActive=true;marqueeTimer.Start();}if(marqueeActive)UpdateMarquee(e.Location);return;}if(dragBar){ScrollTo(scrollStart+(int)((long)(e.Y-dragY)*MaxScroll/Math.Max(1,RailRect.Height-ThumbRect.Height)));return;}if(dragItem&&e.Button==MouseButtons.Left&&(Math.Abs(e.X-mouseDown.X)>SystemInformation.DragSize.Width||Math.Abs(e.Y-mouseDown.Y)>SystemInformation.DragSize.Height)){dragItem=false;var path=SelectedValue;if(path!=null)ItemDragRequested?.Invoke(path);}}
  void UpdateMarquee(Point p){marqueeEnd=new Point(p.X,p.Y+scroll);var combined=MarqueeSelection.Combine(marqueeBaseline,MarqueeSelection.Hits(MarqueeSelection.Bounds(marqueeStart,marqueeEnd),items.Count,Columns,CardW,CardH,Gap,Pad,Pad).Select(i=>items[i].Path),marqueeMode);selection.Clear();selection.UnionWith(combined);Invalidate();}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(marqueePending){bool changed=marqueeActive;marqueePending=marqueeActive=false;marqueeTimer.Stop();if(changed){selected=items.FindIndex(m=>selection.Contains(m.Path));anchor=selected;Changed?.Invoke();}Invalidate();}else if(dragItem&&(ModifierKeys&(Keys.Control|Keys.Shift))==0){int i=Hit(e.Location);if(i>=0)SelectedIndex=i;}dragBar=dragItem=false;Capture=false;}
  protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){dragBar=dragItem=false;if(marqueePending){selection.Clear();selection.UnionWith(marqueeBaseline);marqueePending=marqueeActive=false;marqueeTimer.Stop();Invalidate();}}}
  protected override void OnMouseDoubleClick(MouseEventArgs e){base.OnMouseDoubleClick(e);int i=Hit(e.Location);if(i>=0&&e.Button==MouseButtons.Left)ItemActivated?.Invoke(items[i].Path);}
  protected override bool ProcessCmdKey(ref Message msg,Keys keyData){if(keyData==(Keys.Control|Keys.C)){CopyRequested?.Invoke();return true;}if(keyData==(Keys.Control|Keys.A)){selection.Clear();selection.UnionWith(items.Select(m=>m.Path));selected=items.Count>0?0:-1;Changed?.Invoke();Invalidate();return true;}return base.ProcessCmdKey(ref msg,keyData);}
  protected override bool IsInputKey(Keys k)=>k==Keys.Left||k==Keys.Right||k==Keys.Up||k==Keys.Down||k==Keys.Enter||base.IsInputKey(k);
  protected override void OnKeyDown(KeyEventArgs e){if(items.Count>0){int i=selected<0?0:selected;switch(e.KeyCode){case Keys.Left:i--;break;case Keys.Right:i++;break;case Keys.Up:i-=Columns;break;case Keys.Down:i+=Columns;break;case Keys.Enter:if(SelectedValue!=null)ItemActivated?.Invoke(SelectedValue);return;default:base.OnKeyDown(e);return;}SelectedIndex=Math.Max(0,Math.Min(items.Count-1,i));e.Handled=true;}base.OnKeyDown(e);}
  protected override void Dispose(bool disposing){if(disposing&&!stopped){stopped=true;timer.Stop();timer.Dispose();marqueeTimer.Stop();marqueeTimer.Dispose();ClearCache();}base.Dispose(disposing);}
 }
}
