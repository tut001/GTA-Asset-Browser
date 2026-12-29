using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 internal static class AiAssetInfo {
  internal static async void Open(IWin32Window owner,string name,Func<string[]> tags,Func<VisionDescription> desc,Action advanced){
   using(var dlg=new Form{Text="AI information · "+name,Size=new Size(540,370),MinimumSize=new Size(420,280),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Normal}){
    var box=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Theme.Bg,ForeColor=Theme.Text,Text="Loading saved AI information…"};
    var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=42,FlowDirection=FlowDirection.RightToLeft};
    var close=new ModernButton{Text="Close",Width=90,Height=32,BackColor=Theme.Control,ForeColor=Theme.Text};close.Click+=(o,e)=>dlg.Close();buttons.Controls.Add(close);
    bool analyze=false;if(advanced!=null){var b=new ModernButton{Text="Advanced analysis…",Width=180,Height=32,BackColor=Theme.Control,ForeColor=Theme.Text};b.Click+=(o,e)=>{analyze=true;dlg.Close();};buttons.Controls.Add(b);}
    dlg.Controls.Add(box);dlg.Controls.Add(buttons);dlg.Shown+=async(o,e)=>{try{
     var result=await Task.Run(()=>Tuple.Create(tags?.Invoke(),desc?.Invoke()));if(dlg.IsDisposed)return;var d=result.Item2;
     box.Text="Visual tags (Normal)\r\n"+(result.Item1==null?"Not indexed or Normal AI not active.":result.Item1.Length==0?"No confident tags.":string.Join(", ",result.Item1))+(desc==null?"":"\r\n\r\nAdvanced description\r\n"+(d==null?"No saved advanced description.":d.Kind+"\r\n"+d.Description+"\r\nTags: "+string.Join(", ",d.Tags??new string[0])+"\r\nMaterials: "+string.Join(", ",d.Materials??new string[0])+"\r\nColors: "+string.Join(", ",d.Colors??new string[0])));
    }catch(Exception ex){if(!dlg.IsDisposed)box.Text=ex.Message;}};
    dlg.ShowDialog(owner);if(analyze)advanced();
   }
   await Task.CompletedTask;
  }
 }
}
