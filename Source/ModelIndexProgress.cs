using System;
using System.Drawing;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 sealed class ModelIndexProgress:Control {
  string title="Preparing model index",detail="";int done,total;bool running;
  readonly Timer pulse=new Timer{Interval=100};int frame;
  internal ModelIndexProgress(){DoubleBuffered=true;BackColor=Theme.Panel;Font=Theme.Normal;pulse.Tick+=(s,e)=>{frame=(frame+1)%24;Invalidate();};Visible=false;}
  internal void UpdateProgress(string phase,int current,int maximum,string suffix){
   title=phase;done=current;total=maximum;detail=suffix;running=true;Visible=true;if(!pulse.Enabled)pulse.Start();Invalidate();
  }
  internal void StopProgress(){running=false;pulse.Stop();Visible=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(Theme.Panel);int margin=12,barWidth=Math.Max(1,Width-2*margin),barY=Math.Max(23,Height-15);
   string pct=total>0?Math.Min(100,(int)(100L*done/total))+"%":"";
   var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
   TextRenderer.DrawText(g,title+"  ·  "+done.ToString("N0")+" / "+total.ToString("N0")+(detail.Length>0?"  ·  "+detail:""),Theme.Normal,new Rectangle(margin,0,Math.Max(1,Width-90),barY),Theme.Text,flags);
   TextRenderer.DrawText(g,pct,Theme.Normal,new Rectangle(Math.Max(margin,Width-75),0,63,barY),Theme.Accent,flags|TextFormatFlags.Right);
   using(var b=new SolidBrush(Theme.Line))g.FillRectangle(b,margin,barY,barWidth,8);
   int fill=total>0?(int)(barWidth*Math.Min(1,done/(double)total)):0;
   if(fill>0)using(var b=new SolidBrush(Theme.Accent))g.FillRectangle(b,margin,barY,fill,8);
   if(running&&fill<barWidth){int x=margin+fill+(int)((barWidth-fill)*frame/24.0);using(var b=new SolidBrush(Color.FromArgb(95,Theme.Accent)))g.FillRectangle(b,x,barY,Math.Min(32,margin+barWidth-x),8);}
  }
  protected override void Dispose(bool disposing){if(disposing)pulse.Dispose();base.Dispose(disposing);}
 }
}
