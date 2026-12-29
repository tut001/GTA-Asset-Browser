using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 internal sealed class WorkbenchItem {
  internal string Path;
  internal ModelEntry Model;
  internal bool IsModel;
  internal static WorkbenchItem Texture(string path)=>new WorkbenchItem{Path=path};
  internal static WorkbenchItem ForModel(ModelEntry model)=>new WorkbenchItem{Path=model.Path,Model=model,IsModel=true};
 }
 internal sealed class AssetWorkbench:Form {
  sealed class Card {
   internal WorkbenchItem Item;internal Label Info;internal TiledTexturePreview Texture;internal ModelPreview Model;
  }
  readonly WorkbenchItem[] items;readonly LibraryData data;readonly List<Card> cards=new List<Card>();readonly ComboBox channels,tiles,size,sampling,display;
  readonly Button export,frame;readonly CheckBox linkViews;readonly Label status;readonly ProgressBar progress;CancellationTokenSource previewWork,exportWork;bool busy;int page;
  readonly TableLayoutPanel previews;readonly Button prev,next;
  internal static void Open(IWin32Window owner,IEnumerable<WorkbenchItem> rows,LibraryData data){
   var list=rows.Where(r=>r!=null&&!string.IsNullOrWhiteSpace(r.Path)).GroupBy(r=>r.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToArray();
   if(list.Length==0)return;using(var f=new AssetWorkbench(list,data))f.ShowDialog(owner);
  }
  AssetWorkbench(WorkbenchItem[] rows,LibraryData settings){
   items=rows;data=settings;Text="Asset workbench";StartPosition=FormStartPosition.CenterParent;Size=new Size(1110,730);MinimumSize=new Size(780,480);BackColor=Theme.Bg;ForeColor=Theme.Text;Font=Theme.Normal;
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(8)};
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
   var toolbar=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(4),BackColor=Theme.Panel};
   channels=Combo("Original (RGBA)","RGB (ignore alpha)","Alpha mask","Red channel","Green channel","Blue channel");tiles=Combo("Single","3 × 3 tile","5 × 5 tile");display=Combo("Textured","Unlit","Wireframe");
   toolbar.Controls.Add(LabelFor("Texture"));toolbar.Controls.Add(channels);toolbar.Controls.Add(tiles);toolbar.Controls.Add(LabelFor("Model"));toolbar.Controls.Add(display);
   frame=Button("Frame models",()=>{foreach(var c in cards)c.Model?.FrameModel();});toolbar.Controls.Add(frame);linkViews=new CheckBox{Text="Link model views",AutoSize=true,ForeColor=Theme.Text,Margin=new Padding(8,6,0,0)};toolbar.Controls.Add(linkViews);linkViews.CheckedChanged+=(o,e)=>{var first=cards.FirstOrDefault(c=>c.Model!=null);if(linkViews.Checked&&first!=null)SyncViews(first.Model);};layout.Controls.Add(toolbar,0,0);
   previews=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),ColumnCount=2,RowCount=2};layout.Controls.Add(previews,0,1);
   var bottom=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(3),BackColor=Theme.Panel};
   prev=Button("Previous",()=>{page--;BuildPage();});next=Button("Next",()=>{page++;BuildPage();});bottom.Controls.Add(prev);bottom.Controls.Add(next);
   bottom.Controls.Add(LabelFor("PNG export"));size=Combo("Original size","Max 2048 px","Max 1024 px","Max 512 px","Max 256 px","Max 128 px");sampling=Combo("Smooth","Nearest pixel");
   bottom.Controls.Add(size);bottom.Controls.Add(sampling);export=Button("Export selected textures…",Export);export.Width=178;bottom.Controls.Add(export);layout.Controls.Add(bottom,0,2);
   var foot=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2};foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foot.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,170));status=new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};progress=new ProgressBar{Dock=DockStyle.Fill,Visible=false};foot.Controls.Add(status,0,0);foot.Controls.Add(progress,1,0);layout.Controls.Add(foot,0,3);
   Controls.Add(layout);channels.SelectedIndexChanged+=(o,e)=>LoadTextures();tiles.SelectedIndexChanged+=(o,e)=>{foreach(var c in cards)if(c.Texture!=null)c.Texture.Repeat=tiles.SelectedIndex==0?1:tiles.SelectedIndex==1?3:5;};display.SelectedIndexChanged+=(o,e)=>ApplyDisplay();
   var hasTextures=items.Any(x=>!x.IsModel);channels.Enabled=tiles.Enabled=size.Enabled=sampling.Enabled=export.Enabled=hasTextures;display.Enabled=frame.Enabled=items.Any(x=>x.IsModel);linkViews.Enabled=items.Count(x=>x.IsModel)>1;
   FormClosing+=(o,e)=>{if(busy){e.Cancel=true;exportWork?.Cancel();status.Text="Stopping export…";}else previewWork?.Cancel();};
   Shown+=(o,e)=>BuildPage();
  }
  static ComboBox Combo(params string[] values){var c=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=132,Height=28,BackColor=Theme.Control,ForeColor=Theme.Text};c.Items.AddRange(values);c.SelectedIndex=0;return c;}
  static Label LabelFor(string t)=>new Label{Text=t,AutoSize=true,ForeColor=Theme.Muted,Margin=new Padding(5,7,3,0)};
  static Button Button(string t,Action act){var b=new ModernButton{Text=t,Width=100,Height=30,BackColor=Theme.Control,ForeColor=Theme.Text,Margin=new Padding(3,0,3,0)};b.Click+=(o,e)=>act();return b;}
  void BuildPage(){
   if(IsDisposed)return;previewWork?.Cancel();foreach(Control c in previews.Controls.Cast<Control>().ToArray())c.Dispose();previews.Controls.Clear();cards.Clear();var selected=items.Skip(page*4).Take(4).ToArray();
   previews.ColumnStyles.Clear();previews.RowStyles.Clear();previews.ColumnCount=selected.Length==1?1:2;previews.RowCount=selected.Length<=2?1:2;
   for(int i=0;i<previews.ColumnCount;i++)previews.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/previews.ColumnCount));
   for(int i=0;i<previews.RowCount;i++)previews.RowStyles.Add(new RowStyle(SizeType.Percent,100f/previews.RowCount));
   for(int i=0;i<selected.Length;i++){
    var item=selected[i];var c=new Card{Item=item,Info=new Label{Dock=DockStyle.Fill,ForeColor=Theme.Text,Text=Path.GetFileName(item.Path)+"  ·  Loading…",AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft}};
    var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,BackColor=Theme.Panel,Padding=new Padding(5),Margin=new Padding(4)};
    panel.RowStyles.Add(new RowStyle(SizeType.Absolute,26));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));panel.Controls.Add(c.Info,0,0);
    if(item.IsModel){c.Model=new ModelPreview{Dock=DockStyle.Fill,ShowVehicleColors=data.ShowVehicleColors};c.Model.SetModel(null,"Loading model…");c.Model.ViewChanged+=SyncViews;panel.Controls.Add(c.Model,0,1);}
    else{c.Texture=new TiledTexturePreview{Dock=DockStyle.Fill,Repeat=tiles.SelectedIndex==0?1:tiles.SelectedIndex==1?3:5};panel.Controls.Add(c.Texture,0,1);}
    cards.Add(c);previews.Controls.Add(panel,i%previews.ColumnCount,i/previews.ColumnCount);
   }
   prev.Enabled=page>0;next.Enabled=(page+1)*4<items.Length;status.Text="Showing "+(page*4+1)+"–"+(page*4+selected.Length)+" of "+items.Length+" selected  ·  Export processes all selected textures";
   LoadPage();
  }
  void SyncViews(ModelPreview source){if(!linkViews.Checked)return;foreach(var c in cards)if(c.Model!=null&&!ReferenceEquals(c.Model,source))c.Model.MatchView(source);}
  void ApplyDisplay(){foreach(var c in cards.Where(x=>x.Model!=null)){c.Model.ShowTextures=display.SelectedIndex!=2;c.Model.Unlit=display.SelectedIndex==1;c.Model.Wireframe=display.SelectedIndex==2;c.Model.Invalidate();}}
  async void LoadPage(){
   previewWork?.Cancel();var source=new CancellationTokenSource();previewWork=source;var token=source.Token;var selected=cards.ToArray();
   try{foreach(var c in selected){
    if(c.Model==null)continue;try{
     if(c.Item.Model==null){c.Model.SetModel(null,"Model is not indexed");continue;}var m=c.Item.Model;
     var result=await Task.Run(()=>{var d=DffReader.Read(m.Path,token,ModelRenderData.IsVehicle(m.Category),false,true,false,m.Category=="Skins");var geo=ModelRenderData.Build(d.Variant(d.Extras.FirstOrDefault()),m.Category,100000,token,m.PlayerPart,m.Name);int maps=ModelTextureLoader.Load(geo,m,token,1024);geo.Angle=ModelAngleSelector.IndexedView(geo,m.PreferredView);return Tuple.Create(geo,maps);},token);
     if(IsDisposed||previewWork!=source||token.IsCancellationRequested)return;c.Model.SetModel(result.Item1);c.Info.Text=Path.GetFileName(m.Path)+"  ·  "+result.Item2+" textures resolved";ApplyDisplay();
    }catch(OperationCanceledException){return;}catch(Exception ex){if(!IsDisposed&&previewWork==source)c.Model.SetModel(null,ex.Message);}
   }
   if(linkViews.Checked){var first=selected.FirstOrDefault(c=>c.Model!=null);if(first!=null)SyncViews(first.Model);}
   await ReadTextures(source,selected);
   }finally{if(previewWork==source)previewWork=null;source.Dispose();}
  }
  async Task ReadTextures(CancellationTokenSource source,Card[] selected){
   var token=source.Token;var channel=(TextureChannel)channels.SelectedIndex;
   foreach(var c in selected.Where(x=>x.Texture!=null)){
    Bitmap image=null;try{image=await Task.Run(()=>TextureWorkbench.Read(c.Item.Path,2048,channel,true,token),token);if(IsDisposed||previewWork!=source||token.IsCancellationRequested)return;c.Info.Text=Path.GetFileName(c.Item.Path)+"  ·  "+image.Width+" × "+image.Height+(Math.Max(image.Width,image.Height)==2048?" (preview cap)":"");c.Texture.SetImage(image);image=null;}
    catch(OperationCanceledException){return;}catch(Exception ex){if(!IsDisposed&&previewWork==source)c.Info.Text=Path.GetFileName(c.Item.Path)+"  ·  "+ex.Message;}finally{image?.Dispose();}
   }
  }
  async void LoadTextures(){
   if(cards.Count==0)return;
   // Do not cancel a model load for a channel switch; reload the page if it is in flight.
   if(previewWork!=null){LoadPage();return;}
   var source=new CancellationTokenSource();previewWork=source;try{await ReadTextures(source,cards.ToArray());}finally{if(previewWork==source)previewWork=null;source.Dispose();}
  }
  async void Export(){
   if(busy){exportWork?.Cancel();return;}var destination=ExplorerFolderPicker.Choose(this,"Export selected textures as PNG");if(destination==null)return;
   var paths=items.Where(x=>!x.IsModel).Select(x=>x.Path).ToArray();if(paths.Length==0)return;
   int[] caps={0,2048,1024,512,256,128};var max=caps[size.SelectedIndex];var mode=(TextureChannel)channels.SelectedIndex;bool nearest=sampling.SelectedIndex==1;
   var source=new CancellationTokenSource();exportWork=source;busy=true;export.Text="Cancel export";prev.Enabled=next.Enabled=channels.Enabled=size.Enabled=sampling.Enabled=false;progress.Visible=true;progress.Maximum=paths.Length;progress.Value=0;
   var update=new Progress<int>(n=>{if(!IsDisposed&&busy){progress.Value=Math.Min(n,progress.Maximum);status.Text="Exporting "+n+" / "+paths.Length;}});
   try{var r=await Task.Run(()=>TextureWorkbench.Export(paths,destination,max,mode,nearest,source.Token,(n,total)=>((IProgress<int>)update).Report(n)),source.Token);status.Text=r.Copied+" exported, "+r.Errors.Count+" failed";if(r.Errors.Count>0)MessageBox.Show(this,string.Join("\n",r.Errors.Take(10)),"Export report");}
   catch(OperationCanceledException){status.Text="Export stopped. Completed files retained.";}catch(Exception ex){MessageBox.Show(this,ex.Message,"Texture export");}
   finally{busy=false;exportWork=null;source.Dispose();export.Text="Export selected textures…";prev.Enabled=page>0;next.Enabled=(page+1)*4<items.Length;channels.Enabled=size.Enabled=sampling.Enabled=true;progress.Visible=false;}
  }
 }
}
