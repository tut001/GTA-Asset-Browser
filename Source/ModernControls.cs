using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 sealed class ModernList:Control {
  readonly List<string> values=new List<string>();readonly Dictionary<string,string> folderLabels=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  readonly HashSet<string> checks=new HashSet<string>(StringComparer.Ordinal);
  readonly ToolTip tip=new ToolTip{InitialDelay=450};
  int selected=-1,offset,hover=-1,dragOrigin,offsetOrigin,wheelRemainder;bool dragging;
  Point? itemDragStart;string itemDragValue;
  public bool Multiple {get;set;}
  public bool FolderLabels {get;set;}
  public Func<string,string> LabelFormatter {get;set;}
  public Func<string,string> SecondaryLabelFormatter {get;set;}
  public string SelectedValue=>selected>=0&&selected<values.Count?values[selected]:null;
  public event Action<string> ItemDragRequested;
  public event Action<string> ItemActivated;
  public void ResetScroll(){offset=0;hover=-1;wheelRemainder=0;Invalidate();}
  public bool AllowNoSelection {get;set;}
  public int HeightForRows(int rows){return 2*Pad+Row*Math.Max(1,rows)+Margin.Vertical;}
  public int SelectedIndex {get{return selected;}set{int n=Math.Max(-1,Math.Min(values.Count-1,value));if(n==selected)return;selected=n;EnsureVisible();Invalidate();Changed?.Invoke();}}
  public IEnumerable<string> CheckedValues {get{return checks.ToArray();}}
  public event Action Changed;
  const int Pad=5, Rail=9;
  int Row{get{return SecondaryLabelFormatter==null?Math.Max(26,Theme.Normal.Height+8):Math.Max(46,Theme.Normal.Height+Theme.Small.Height+13);}}
  int VisibleRows {get{return Math.Max(1,(Height-Pad*2)/Row);}}
  int MaxOffset {get{return Math.Max(0,values.Count-VisibleRows);}}
  Rectangle RailRect {get{return new Rectangle(Math.Max(0,Width-Rail-3),Pad,Rail,Math.Max(1,Height-2*Pad));}}
  Rectangle ThumbRect {
   get{var r=RailRect;int h=Math.Min(r.Height,Math.Max(20,r.Height*VisibleRows/Math.Max(1,values.Count)));int y=r.Y+(MaxOffset==0?0:(r.Height-h)*offset/MaxOffset);return new Rectangle(r.X+1,y,r.Width-2,h);}
  }
  public ModernList(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.Selectable|ControlStyles.StandardClick|ControlStyles.StandardDoubleClick,true);TabStop=true;Font=Theme.Normal;BackColor=Theme.Panel;}
  public void SetValues(IEnumerable<string> items){
   var next=items.ToArray();if(values.SequenceEqual(next))return;
   string old=selected>=0&&selected<values.Count?values[selected]:null;
   values.Clear();values.AddRange(next);folderLabels.Clear();checks.IntersectWith(next);
   selected=old==null?-1:values.IndexOf(old);if(!Multiple&&!AllowNoSelection&&selected<0&&values.Count>0)selected=0;
   offset=Math.Min(offset,MaxOffset);hover=-1;itemDragStart=null;itemDragValue=null;Invalidate();
  }
  public void ClearChecks(){if(checks.Count==0)return;checks.Clear();Invalidate();Changed?.Invoke();}
  public void SetChecked(string value,bool state){if(state)checks.Add(value);else checks.Remove(value);Invalidate();Changed?.Invoke();}
  void EnsureVisible(){if(selected<0)return;if(selected<offset)offset=selected;else if(selected>=offset+VisibleRows)offset=selected-VisibleRows+1;offset=Math.Max(0,Math.Min(offset,MaxOffset));}
  int RowAt(Point p){if(p.Y<Pad||p.Y>=Height-Pad||(MaxOffset>0&&p.X>=Width-Rail-5))return -1;int n=offset+(p.Y-Pad)/Row;return n>=values.Count||n>=offset+VisibleRows?-1:n;}
  string LabelFor(string value){if(LabelFormatter!=null)return LabelFormatter(value);if(!FolderLabels||value=="All folders")return value;try{if(folderLabels.TryGetValue(value,out var label))return label;string end=System.IO.Path.GetFileName((ArchiveBrowseCache.Source(value)??value).TrimEnd('\\','/'));return folderLabels[value]=string.IsNullOrEmpty(end)?value:end;}catch{return value;}}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.Clear(Parent==null?Theme.Panel:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
   if(Width<3||Height<3)return;
   using(var p=Theme.Round(new Rectangle(0,0,Width-1,Height-1),9))using(var b=new SolidBrush(Theme.Control))g.FillPath(b,p);
   int right=Width-(MaxOffset>0?Rail+7:Pad);
   for(int i=offset;i<Math.Min(values.Count,offset+VisibleRows);i++){
    var r=new Rectangle(Pad,Pad+(i-offset)*Row,Math.Max(1,right-Pad),Row-2);
    bool active=Multiple?checks.Contains(values[i]):i==selected;
    if(active||i==hover){using(var p=Theme.Round(r,6))using(var b=new SolidBrush(active?Theme.Selected:Theme.Hover))g.FillPath(b,p);}
    int x=r.X+8;
    if(Multiple){var mark=new Rectangle(x,r.Y+5,14,14);using(var p=Theme.Round(mark,4))using(var b=new SolidBrush(active?Theme.Accent:Theme.Panel))using(var pen=new Pen(active?Theme.Accent:Theme.Line)){g.FillPath(b,p);g.DrawPath(pen,p);}if(active)using(var pen=new Pen(Theme.Bg,1.8f)){g.DrawLines(pen,new[]{new Point(x+3,r.Y+12),new Point(x+6,r.Y+15),new Point(x+11,r.Y+8)});}x+=23;}
    else if(FolderLabels){using(var b=new SolidBrush(active?Theme.Accent:Theme.Muted)){g.FillRectangle(b,x,r.Y+7,12,10);g.FillRectangle(b,x,r.Y+5,6,3);}x+=20;}
    var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
    if(SecondaryLabelFormatter==null)TextRenderer.DrawText(g,LabelFor(values[i]),Theme.Normal,new Rectangle(x,r.Y,Math.Max(1,r.Right-x-4),r.Height),active?Theme.Text:Theme.Muted,flags);
    else{TextRenderer.DrawText(g,LabelFor(values[i]),Theme.Normal,new Rectangle(x,r.Y+3,Math.Max(1,r.Right-x-4),Theme.Normal.Height+4),Theme.Text,flags);
     TextRenderer.DrawText(g,SecondaryLabelFormatter(values[i])??"",Theme.Small,new Rectangle(x,r.Y+Theme.Normal.Height+7,Math.Max(1,r.Right-x-4),Theme.Small.Height+2),Theme.Muted,flags);}
   }
   if(MaxOffset>0)using(var p=Theme.Round(ThumbRect,3))using(var b=new SolidBrush(dragging?Theme.Accent:Theme.Line))g.FillPath(b,p);
  }
  protected override void OnResize(EventArgs e){base.OnResize(e);offset=Math.Min(offset,MaxOffset);Invalidate();}
  internal bool TryHoverWheel(int delta){
   if(!WheelMath.CanMove(offset,MaxOffset,delta)){wheelRemainder=0;return false;}
   int lines=SystemInformation.MouseWheelScrollLines;if(lines==0)return true;if(lines<0)lines=VisibleRows;
   int rows=WheelMath.Rows(delta,ref wheelRemainder,lines);
   offset=Math.Max(0,Math.Min(MaxOffset,offset-rows));Invalidate();return true;
  }
  protected override void OnMouseWheel(MouseEventArgs e){TryHoverWheel(e.Delta);base.OnMouseWheel(e);}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);Focus();if(e.Button!=MouseButtons.Left)return;
   if(MaxOffset>0&&RailRect.Contains(e.Location)){var t=ThumbRect;if(!t.Contains(e.Location)){int travel=Math.Max(1,RailRect.Height-t.Height);offset=Math.Max(0,Math.Min(MaxOffset,(e.Y-RailRect.Y-t.Height/2)*MaxOffset/travel));}dragging=true;Capture=true;dragOrigin=e.Y;offsetOrigin=offset;Invalidate();return;}
   int i=RowAt(e.Location);if(i<0)return;selected=i;if(Multiple){if(!checks.Add(values[i]))checks.Remove(values[i]);}if(ItemDragRequested!=null){itemDragStart=e.Location;itemDragValue=values[i];}Changed?.Invoke();Invalidate();}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(dragging){int travel=Math.Max(1,RailRect.Height-ThumbRect.Height);offset=Math.Max(0,Math.Min(MaxOffset,offsetOrigin+(e.Y-dragOrigin)*MaxOffset/travel));Invalidate();return;}if(itemDragStart.HasValue&&e.Button==MouseButtons.Left&&ItemDragRequested!=null){var origin=itemDragStart.Value;var size=SystemInformation.DragSize;var bounds=new Rectangle(origin.X-size.Width/2,origin.Y-size.Height/2,size.Width,size.Height);if(!bounds.Contains(e.Location)){var value=itemDragValue;itemDragStart=null;itemDragValue=null;ItemDragRequested(value);return;}}int i=RowAt(e.Location);if(i!=hover){hover=i;tip.SetToolTip(this,i>=0?(FolderLabels?values[i]:LabelFormatter!=null?LabelFor(values[i]):null):null);Invalidate();}}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);dragging=false;itemDragStart=null;itemDragValue=null;Capture=false;Invalidate();}
  protected override void OnMouseDoubleClick(MouseEventArgs e){base.OnMouseDoubleClick(e);int i=RowAt(e.Location);if(e.Button==MouseButtons.Left&&i>=0)ItemActivated?.Invoke(values[i]);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
  protected override bool IsInputKey(Keys k){return k==Keys.Up||k==Keys.Down||k==Keys.Space||(k==Keys.Enter&&ItemActivated!=null)||base.IsInputKey(k);}
  protected override void OnKeyDown(KeyEventArgs e){if(values.Count==0)return;if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){selected=Math.Max(0,Math.Min(values.Count-1,selected+(e.KeyCode==Keys.Up?-1:1)));EnsureVisible();if(!Multiple)Changed?.Invoke();e.Handled=true;Invalidate();}else if(e.KeyCode==Keys.Enter&&selected>=0&&ItemActivated!=null){ItemActivated(values[selected]);e.Handled=true;}else if(e.KeyCode==Keys.Space&&Multiple&&selected>=0){if(!checks.Add(values[selected]))checks.Remove(values[selected]);Changed?.Invoke();e.Handled=true;Invalidate();}base.OnKeyDown(e);}
  protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
 }
 sealed class ModernToggle:Control {
  bool state;
  public bool Checked{get{return state;}set{if(state==value)return;state=value;Invalidate();Changed?.Invoke();}}
  public event Action Changed;
  public ModernToggle(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.Selectable|ControlStyles.ResizeRedraw|ControlStyles.Opaque,true);TabStop=true;Cursor=Cursors.Hand;Font=Theme.Normal;}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(Parent==null?Theme.Panel:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;int y=(Height-19)/2;using(var p=Theme.Round(new Rectangle(2,y,34,19),9))using(var b=new SolidBrush(state?Theme.Accent:Theme.Line))g.FillPath(b,p);using(var b=new SolidBrush(state?Theme.Bg:Theme.Muted))g.FillEllipse(b,state?20:5,y+3,13,13);TextRenderer.DrawText(g,Text,Font,new Rectangle(43,0,Math.Max(1,Width-43),Height),Theme.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);}
  protected override void OnClick(EventArgs e){Focus();Checked=!Checked;base.OnClick(e);}
  protected override bool IsInputKey(Keys k){return k==Keys.Space||base.IsInputKey(k);}
  protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Space){Checked=!Checked;e.Handled=true;}base.OnKeyDown(e);}
 }
 sealed class ModernSlider:Control{
  int val=152;public int Minimum=96,Maximum=248;
  public int Value{get{return val;}set{int n=Math.Max(Minimum,Math.Min(Maximum,value));if(n==val)return;val=n;Invalidate();Changed?.Invoke();}}
  public event Action Changed;
  public ModernSlider(){Height=32;SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.Selectable|ControlStyles.ResizeRedraw|ControlStyles.Opaque,true);TabStop=true;Cursor=Cursors.Hand;}
  Rectangle lastBounds;
  protected override void OnLocationChanged(EventArgs e){base.OnLocationChanged(e);if(Parent!=null){Parent.Invalidate(lastBounds,true);Parent.Invalidate(Bounds,true);}lastBounds=Bounds;Invalidate();}
  protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);if(Parent!=null)Parent.Invalidate(lastBounds,true);lastBounds=Bounds;Invalidate();}
  int End{get{return Math.Max(14,Width-47);}}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(Parent==null?Theme.Panel:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;int y=Height/2,x=8+(End-8)*(Value-Minimum)/Math.Max(1,Maximum-Minimum);
   using(var p=new Pen(Theme.Line,4)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,8,y,End,y);}using(var p=new Pen(Theme.Accent,4)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,8,y,x,y);}using(var b=new SolidBrush(Theme.Accent))g.FillEllipse(b,x-6,y-6,12,12);
   TextRenderer.DrawText(g,Value.ToString(),Theme.Small,new Rectangle(End+9,0,Math.Max(1,Width-End-9),Height),Theme.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.Right);}
  void At(int x){Value=Minimum+(int)Math.Round((x-8)*(double)(Maximum-Minimum)/Math.Max(1,End-8));}
  protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left){Focus();Capture=true;At(e.X);}base.OnMouseDown(e);}
  protected override void OnMouseMove(MouseEventArgs e){if(Capture&&e.Button==MouseButtons.Left)At(e.X);base.OnMouseMove(e);}
  protected override void OnMouseUp(MouseEventArgs e){Capture=false;base.OnMouseUp(e);}
  protected override bool IsInputKey(Keys k){return k==Keys.Left||k==Keys.Right||base.IsInputKey(k);}
  protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right){Value+=e.KeyCode==Keys.Left?-8:8;e.Handled=true;}base.OnKeyDown(e);}
 }
 // The menu lives for the lifetime of its trigger. Disposing from Closed
 // destroys a handle while WinForms is still processing the closing click.
 internal static class VisibilityDropdown {
  internal static ContextMenuStrip Attach(ModernButton anchor,params ModernToggle[] options){
   var menu=new ContextMenuStrip{BackColor=Theme.Panel,ForeColor=Theme.Text};
   foreach(var toggle in options){var item=new ToolStripMenuItem(toggle.Text){ForeColor=Theme.Text};item.Click+=(o,e)=>toggle.Checked=!toggle.Checked;menu.Items.Add(item);}
   menu.Opening+=(o,e)=>{for(int i=0;i<options.Length;i++){var item=(ToolStripMenuItem)menu.Items[i];item.Text=options[i].Text;item.Checked=options[i].Checked;}};
   DropdownTrigger.Attach(anchor,menu);return menu;
  }
 }
 internal static class DropdownTrigger {
  internal static void SmokeTest(){
   using(var form=new Form{Size=new Size(320,180),ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(50,50)}){
    var button=new ModernButton{Text="Dropdown",Bounds=new Rectangle(10,10,140,30)};form.Controls.Add(button);
    var menu=new ContextMenuStrip();menu.Items.Add("Option");Attach(button,menu);form.Show();Application.DoEvents();
    for(int i=0;i<20;i++){button.PerformClick();Application.DoEvents();if(!menu.Visible||menu.IsDisposed||!button.PopupOpen)throw new InvalidOperationException("Dropdown did not open.");button.PerformClick();Application.DoEvents();if(menu.Visible||menu.IsDisposed||button.PopupOpen)throw new InvalidOperationException("Dropdown did not close safely.");}
    button.PerformClick();Application.DoEvents();menu.Close(ToolStripDropDownCloseReason.CloseCalled);Application.DoEvents();if(menu.IsDisposed||button.PopupOpen)throw new InvalidOperationException("Outside dismissal failed.");
    button.PerformClick();Application.DoEvents();if(!menu.Visible)throw new InvalidOperationException("Menu cannot reopen.");
    menu.Close();
    var visibility=new ModernButton{Text="Visibility",Bounds=new Rectangle(10,55,140,30)};form.Controls.Add(visibility);
    using(var duplicates=new ModernToggle{Text="Hide identical files",Checked=true})
    using(var lod=new ModernToggle{Checked=true})
    using(var radar=new ModernToggle{Checked=false}){
     var visibilityMenu=VisibilityDropdown.Attach(visibility,duplicates,lod,radar);
     lod.Text="Hide LOD textures";radar.Text="Hide radar textures";
     visibility.PerformClick();Application.DoEvents();
     if(!visibilityMenu.Visible||visibilityMenu.Items.Count!=3||visibilityMenu.Items[0].Text!=duplicates.Text||visibilityMenu.Items[1].Text!=lod.Text||visibilityMenu.Items[2].Text!=radar.Text||!((ToolStripMenuItem)visibilityMenu.Items[1]).Checked||((ToolStripMenuItem)visibilityMenu.Items[2]).Checked)throw new InvalidOperationException("Visibility labels or checked states are incorrect.");
     ((ToolStripMenuItem)visibilityMenu.Items[2]).PerformClick();if(!radar.Checked)throw new InvalidOperationException("Visibility option did not toggle.");
     visibilityMenu.Close();visibility.PerformClick();Application.DoEvents();if(!((ToolStripMenuItem)visibilityMenu.Items[2]).Checked)throw new InvalidOperationException("Visibility toggle state not refreshed.");visibilityMenu.Close();
    }
    form.Close();if(!menu.IsDisposed)throw new InvalidOperationException("Dropdown owner failed to dispose menu.");
   }
  }
  internal static void Attach(ModernButton anchor,ContextMenuStrip menu){
   anchor.ShowFocusRing=false;bool closedByAnchor=false;int closedAt=0;
   menu.Closing+=(o,e)=>{closedByAnchor=e.CloseReason==ToolStripDropDownCloseReason.AppClicked&&!anchor.IsDisposed&&anchor.RectangleToScreen(anchor.ClientRectangle).Contains(Cursor.Position);if(closedByAnchor)closedAt=Environment.TickCount;};
   menu.Opened+=(o,e)=>{anchor.PopupOpen=true;anchor.Invalidate();};
   menu.Closed+=(o,e)=>{anchor.PopupOpen=false;if(!anchor.IsDisposed)anchor.Invalidate();};
   anchor.Click+=(o,e)=>{
    if(menu.IsDisposed||anchor.IsDisposed)return;
    if(menu.Visible){menu.Close();closedByAnchor=false;return;}
    if(closedByAnchor){closedByAnchor=false;if(unchecked(Environment.TickCount-closedAt)<500)return;}
    menu.Show(anchor,new Point(0,anchor.Height));
   };
   anchor.VisibleChanged+=(o,e)=>{if(!anchor.Visible&&!menu.IsDisposed&&menu.Visible)menu.Close();};
   anchor.Disposed+=(o,e)=>menu.Dispose();
  }
 }
 // Dismiss a custom inspector without eating the click that should reach
 // the viewport, grid, search field or other normal control.
 internal sealed class InspectorDismissal:IMessageFilter,IDisposable {
  readonly Control panel,anchor;readonly Action hide;Form owner;
  internal InspectorDismissal(Control panel,Control anchor,Action hide){
   this.panel=panel;this.anchor=anchor;this.hide=hide;Application.AddMessageFilter(this);
   panel.VisibleChanged+=(o,e)=>{if(panel.Visible){var form=panel.FindForm();if(owner!=form){if(owner!=null)owner.Deactivate-=Deactivate;owner=form;if(owner!=null)owner.Deactivate+=Deactivate;}}};
   panel.Disposed+=(o,e)=>Dispose();
  }
  void Deactivate(object o,EventArgs e){if(panel.Visible)hide();}
  bool Contains(Control c)=>!c.IsDisposed&&c.Visible&&c.RectangleToScreen(c.ClientRectangle).Contains(Cursor.Position);
  public bool PreFilterMessage(ref Message m){
   if(panel.IsDisposed||!panel.Visible)return false;
   bool escape=m.Msg==0x100&&(Keys)(int)m.WParam==Keys.Escape;
   bool mouse=m.Msg==0x201||m.Msg==0x204||m.Msg==0x207||m.Msg==0x20B||m.Msg==0xA1||m.Msg==0xA4;
   if(escape){hide();return true;}
   if(mouse&&!Contains(panel)&&!Contains(anchor))hide();
   return false;
  }
  public void Dispose(){Application.RemoveMessageFilter(this);if(owner!=null){owner.Deactivate-=Deactivate;owner=null;}}
 }
}
