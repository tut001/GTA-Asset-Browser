using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 internal sealed class BatchTextureDialog:Form {
  CancellationTokenSource work;readonly Button start;readonly Label status;readonly ProgressBar bar;
  internal BatchTextureDialog(string[] paths){
   Text="Export textures";ClientSize=new Size(460,230);MinimumSize=new Size(440,225);StartPosition=FormStartPosition.CenterParent;BackColor=Theme.Panel;ForeColor=Theme.Text;Font=Theme.Normal;
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=2,RowCount=5};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,125));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   foreach(int h in new[]{32,34,34,40,40})layout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   var title=new Label{Text=paths.Length+" selected textures · PNG copies",Dock=DockStyle.Fill};layout.Controls.Add(title,0,0);layout.SetColumnSpan(title,2);
   ComboBox Option(int row,string label,params string[] items){var c=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList};c.Items.AddRange(items);c.SelectedIndex=0;layout.Controls.Add(new Label{Text=label,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,row);layout.Controls.Add(c,1,row);return c;}
   var size=Option(1,"Resolution","Original size","Max 2048 px","Max 1024 px","Max 512 px","Max 256 px","Max 128 px");
   var channel=Option(2,"Channels","Original (RGBA)","RGB","Alpha mask","Red","Green","Blue");
   status=new Label{Text="Original files will not be overwritten.",Dock=DockStyle.Fill,ForeColor=Theme.Muted};layout.Controls.Add(status,0,3);layout.SetColumnSpan(status,2);
   bar=new ProgressBar{Dock=DockStyle.Fill,Visible=false};layout.Controls.Add(bar,0,4);
   start=new ModernButton{Text="Choose folder and export…",Dock=DockStyle.Fill,BackColor=Theme.Selected,ForeColor=Theme.Text};layout.Controls.Add(start,1,4);Controls.Add(layout);
   start.Click+=async(o,e)=>{if(work!=null){work.Cancel();return;}string folder=ExplorerFolderPicker.Choose(this,"Export selected textures as PNG");if(folder==null)return;
    var source=new CancellationTokenSource();work=source;size.Enabled=channel.Enabled=false;start.Text="Cancel export";bar.Visible=true;bar.Maximum=paths.Length;bar.Value=0;
    int max=new[]{0,2048,1024,512,256,128}[size.SelectedIndex];var mode=(TextureChannel)channel.SelectedIndex;
    var progress=new Progress<int>(n=>{if(work==source&&!IsDisposed){bar.Value=Math.Min(n,bar.Maximum);status.Text="Exporting "+n+" / "+paths.Length;}});
    try{var r=await Task.Run(()=>TextureWorkbench.Export(paths,folder,max,mode,false,source.Token,(n,total)=>((IProgress<int>)progress).Report(n)),source.Token);status.Text=r.Copied+" exported, "+r.Errors.Count+" failed.";if(r.Errors.Count>0)MessageBox.Show(this,string.Join("\n",r.Errors.Take(10)),"Export warnings");}
    catch(OperationCanceledException){status.Text="Cancelled. Completed files retained.";}catch(Exception ex){MessageBox.Show(this,ex.Message,"Export textures");}
    finally{work=null;source.Dispose();start.Text="Choose folder and export…";size.Enabled=channel.Enabled=true;bar.Visible=false;}
   };
   FormClosing+=(o,e)=>{if(work!=null){e.Cancel=true;work.Cancel();}};
  }
 }
}
