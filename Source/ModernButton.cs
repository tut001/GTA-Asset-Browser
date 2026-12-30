using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 sealed class ModernButton:Button{
  bool hover,pressed;
  internal bool ShowFocusRing=true;internal bool PopupOpen;
  public ModernButton(){SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;pressed=false;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   if(Width<3||Height<3)return;var g=e.Graphics;g.Clear(Parent==null?Theme.Panel:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
   var fill=Enabled?(pressed?ControlPaint.Dark(BackColor,.07f):hover?ControlPaint.Light(BackColor,.10f):BackColor):Color.FromArgb(35,39,55);
   using(var shape=Theme.Round(new Rectangle(0,0,Width-1,Height-1),7))
   using(var brush=new SolidBrush(fill)){g.FillPath(brush,shape);if(PopupOpen||(Focused&&ShowFocusRing)){using(var pen=new Pen(Theme.Accent))g.DrawPath(pen,shape);}}
   TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled?ForeColor:Color.FromArgb(112,120,143),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
  }
 }
}
