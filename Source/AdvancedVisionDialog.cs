using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 internal static class AdvancedVisionDialog {
  internal static void Open(IWin32Window owner,AdvancedVision vision,LibraryData data,bool models,VisionTarget[] selected,Func<VisionTarget[]> visible,Func<VisionTarget[]> all,Action save){
   using(var dlg=new Form{Text="Advanced AI — "+(models?"Models":"Textures"),Size=new Size(570,650),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Normal,MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog})
   using(var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(14),AutoScroll=true}){
    dlg.Controls.Add(panel);
    Label Label(string t,int h)=>new Label{Text=t,Width=510,Height=h,ForeColor=Theme.Text};
    Button Button(string t,Action act){var b=new ModernButton{Text=t,Width=510,Height=33};b.Click+=(o,e)=>act();panel.Controls.Add(b);return b;}
    panel.Controls.Add(Label("Strong AI — Qwen3.5 9B (experimental)",30));
    panel.Controls.Add(Label("Self-contained local analysis. Asset Library downloads and manages the model, vision projector and portable inference libraries. No other application or manual installation is required.",64));
    var hardware=new Label{Text=data.Gpu?"GPU (Vulkan) preferred; CPU fallback":"CPU mode",Width=510,Height=26,ForeColor=Theme.Muted};panel.Controls.Add(hardware);
    var scope=new ComboBox{Width=510,DropDownStyle=ComboBoxStyle.DropDownList};scope.Items.AddRange(new object[]{"Selected assets ("+selected.Length+")","Current results","Entire "+(models?"model":"texture")+" library"});scope.SelectedIndex=selected.Length>0?0:1;panel.Controls.Add(scope);
    panel.Controls.Add(Label("Strong search uses analyzed assets only. Return to Normal or Light in Settings for ordinary visual similarity search.",42));
    var description=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Width=510,Height=92,BackColor=Theme.Bg,ForeColor=Theme.Text};panel.Controls.Add(description);
    var status=Label("",44);panel.Controls.Add(status);var bar=new ProgressBar{Width=510,Height=18};panel.Controls.Add(bar);
    CancellationTokenSource running=null;Button run=null,stop=null,export=null,import=null,download=null;
    void Refresh(){download.Text=vision.Runtime.Installed(data.Gpu)?"Strong AI installed":"Download Strong AI ("+(vision.Runtime.Remaining(data.Gpu)/1e9).ToString("0.00")+" GB remaining)…";status.Text=(string.IsNullOrEmpty(data.GetAdvancedDigest())?"No advanced index yet.":vision.Count(data.GetAdvancedDigest())+" descriptions cached across workspaces.")+"\nOnly analyzed assets are included in advanced search.";description.Text=selected.Length==1?AdvancedVisionRanking.Summary(vision.Get(data.GetAdvancedDigest(),selected[0].Key??"")):"Select one asset to inspect its cached description.";}
    bool ConfirmDownload()=>MessageBox.Show(dlg,"Download Strong AI? Approximately "+(vision.Runtime.Remaining(data.Gpu)/1e9).ToString("0.00")+" GB remaining. Model and runtime files are stored next to Asset Library, verified by SHA-256, and never installed system-wide. Cancel keeps partial downloads.","Strong AI download",MessageBoxButtons.YesNo)==DialogResult.Yes;
    async Task Work(VisionTarget[] picks){
     bool needInstall=!vision.Runtime.Installed(data.Gpu);if(needInstall&&!ConfirmDownload())return;
     var source=new CancellationTokenSource();bool downloadingPhase=needInstall;running=source;run.Enabled=scope.Enabled=download.Enabled=export.Enabled=import.Enabled=false;stop.Enabled=true;bar.Maximum=Math.Max(1,picks?.Length??1);bar.Value=0;
     try{
      if(needInstall){bar.Style=ProgressBarStyle.Continuous;bar.Maximum=1000;long full=PortableVisionPlan.FullBytes(data.Gpu);var installProgress=new Progress<string>(message=>{if(running==source&&downloadingPhase&&!dlg.IsDisposed){status.Text=message;long remaining=vision.Runtime.Remaining(data.Gpu);bar.Value=(int)Math.Max(0,Math.Min(1000,(full-remaining)*1000.0/full));}});await Task.Run(()=>vision.Runtime.Install(data.Gpu,source.Token,msg=>((IProgress<string>)installProgress).Report(msg)),source.Token);downloadingPhase=false;bar.Style=ProgressBarStyle.Continuous;bar.Value=1000;bar.Maximum=Math.Max(1,picks?.Length??1);bar.Value=0;}
      if(picks==null){bar.Value=bar.Maximum;Refresh();status.Text="Strong AI downloaded and verified. Select assets to analyze.";return;}
      string digest=PortableVisionPlan.Digest;data.SetAdvancedDigest(digest);save();var progress=new Progress<Tuple<int,int,string>>(p=>{if(running!=source||dlg.IsDisposed)return;bar.Value=Math.Min(bar.Maximum,p.Item1);status.Text=p.Item1+" / "+p.Item2+" · "+p.Item3;});
      int skipped=await Task.Run(()=>vision.Analyze(picks,digest,data.Gpu,source.Token,(n,total,name)=>((IProgress<Tuple<int,int,string>>)progress).Report(Tuple.Create(n,total,name))),source.Token);Refresh();status.Text+="\n"+skipped+" unavailable or invalid asset(s).";
     }catch(OperationCanceledException){Refresh();status.Text="Canceled; completed descriptions and partial downloads were kept.";}catch(Exception ex){Refresh();status.Text="Stopped: "+ex.Message;if(ex.Message.Length>400)MessageBox.Show(dlg,ex.Message,"Strong AI");}
     finally{downloadingPhase=false;running=null;source.Dispose();bar.Style=ProgressBarStyle.Continuous;run.Enabled=scope.Enabled=export.Enabled=import.Enabled=true;download.Enabled=!vision.Runtime.Installed(data.Gpu);stop.Enabled=false;}
    }
    download=Button("Download Strong AI…",async()=>await Work(null));download.Enabled=!vision.Runtime.Installed(data.Gpu);
    run=Button("Analyze chosen scope",async()=>{
     var picks=scope.SelectedIndex==0?selected:scope.SelectedIndex==1?visible():all();if(picks.Length==0){status.Text="No assets in the chosen scope.";return;}
     if(picks.Length>40&&MessageBox.Show(dlg,"Analyze "+picks.Length+" assets? Detailed visual analysis may take hours. Already analyzed assets are reused, and you can cancel anytime.","Advanced AI",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
     await Work(picks);
    });
    stop=Button("Cancel download / analysis",()=>running?.Cancel());stop.Enabled=false;
    export=Button("Export analyzed index…",()=>{if(string.IsNullOrEmpty(data.GetAdvancedDigest())){status.Text="No index to export.";return;}using(var f=new SaveFileDialog{Filter="Advanced index (*.jsonl)|*.jsonl",FileName="Thor-advanced-index.jsonl"})if(f.ShowDialog(dlg)==DialogResult.OK)try{vision.Export(f.FileName,data.GetAdvancedDigest());status.Text="Exported descriptions (no asset files).";}catch(Exception ex){status.Text=ex.Message;}});
    import=Button("Import analyzed index…",()=>{using(var f=new OpenFileDialog{Filter="Advanced index (*.jsonl)|*.jsonl"})if(f.ShowDialog(dlg)==DialogResult.OK)try{if(MessageBox.Show(dlg,"Import descriptions from this file? Only import an index you trust. Existing matching records are retained.","Advanced AI",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;string digest=vision.DigestFromFile(f.FileName,PortableVisionPlan.Model);int count=vision.Import(f.FileName,PortableVisionPlan.Model,digest);data.SetAdvancedDigest(digest);save();Refresh();status.Text=count+" new descriptions imported.";}catch(Exception ex){status.Text=ex.Message;}});
    dlg.FormClosing+=(o,e)=>{if(running!=null){e.Cancel=true;running.Cancel();status.Text="Canceling analysis… close again once stopped.";}};Refresh();dlg.ShowDialog(owner);
   }
  }
 }
}
