using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 internal sealed class HoverWheelRouter:IMessageFilter {
  readonly Form root;
  [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
  [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
  internal HoverWheelRouter(Form root){this.root=root;}
  bool Belongs(Form f){for(var window=f;window!=null;window=window.Owner)if(window==root)return true;return false;}
  public bool PreFilterMessage(ref Message m){
   const int WM_MOUSEWHEEL=0x020A;
   if(m.Msg!=WM_MOUSEWHEEL||root.IsDisposed)return false;
   var active=Form.ActiveForm;
   if(active==null||!Belongs(active))return false;
   Control hit=Control.FromChildHandle(WindowFromPoint(Cursor.Position));
   if(hit==null||hit.FindForm()!=active)return false;
   int delta=unchecked((short)((m.WParam.ToInt64()>>16)&0xffff));if(delta==0)return false;
   // Do not steal a wheel from an open dropdown, a native editor, or a context menu.
   for(var c=hit;c!=null;c=c.Parent){
    if(c is ComboBox combo&&combo.DroppedDown)return false;
    if(c is ToolStrip)return false;
    if(c is ModelPreview||c is ListView||c is ListBox){if(m.HWnd==c.Handle)return false;SendMessage(c.Handle,m.Msg,m.WParam,m.LParam);return true;}
    if(c is ModelThumbnailGrid models&&models.TryHoverWheel(delta))return true;
    if(c is ModernList list&&list.TryHoverWheel(delta))return true;
    if(c is AssetGrid grid&&grid.TryHoverWheel(delta))return true;
    if(c is ScrollableControl panel&&panel.AutoScroll){
     int current=-panel.AutoScrollPosition.Y;
     int max=Math.Max(0,panel.VerticalScroll.Maximum-panel.VerticalScroll.LargeChange+1);
     if(panel.VerticalScroll.Visible&&WheelMath.CanMove(current,max,delta)){
      int lines=SystemInformation.MouseWheelScrollLines;if(lines==0)return true;
      int pixels=lines<0?panel.ClientSize.Height:Math.Max(1,lines)*Math.Max(16,panel.Font.Height);
      int target=WheelMath.PixelTarget(current,max,delta,pixels);
      panel.AutoScrollPosition=new Point(-panel.AutoScrollPosition.X,target);return true;
     }
    }
   }
   // The pointer is inside our active window but not on a scrollable surface.
   // Prevent an unrelated previously focused grid/list from scrolling.
   return !(hit is TextBoxBase||hit is ComboBox);
  }
 }
}
