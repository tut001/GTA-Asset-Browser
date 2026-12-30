using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 internal sealed class ProjectCard {
  internal string Path;
  internal bool IsModel;
  internal ModelEntry Model;
  internal Asset Texture;
  internal string Name=>System.IO.Path.GetFileName(Path);
  internal string Category=>IsModel?(Model==null?"Model · unavailable":"Model · "+Model.Category):(Texture==null?"Texture · unavailable":"Texture · "+Texture.Width+" × "+Texture.Height);
  internal static string ModelKey(ModelEntry m,bool colors)=>m.Path+"|"+m.SourceTicks+"|"+m.SourceSize+"|"+m.Category+"|"+string.Join("|",m.TextureDictionaries)+"|"+(colors&&(ModelRenderData.IsVehicle(m.Category)||m.Category=="Uncategorized"||m.Category=="Models")?"colors":"neutral")+"|view"+m.PreferredView;
 }
 internal sealed class ProjectWorkspace:UserControl {
  readonly LibraryData data;readonly Store store;readonly Action save;readonly Func<Task<ModelEntry[]>> loadCatalog;
  readonly ListBox projects=new ListBox{Dock=DockStyle.Fill,BackColor=Theme.Bg,ForeColor=Theme.Text,IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle};
  readonly TextBox search=new TextBox{Dock=DockStyle.Fill,BackColor=Theme.Control,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle};
  readonly ComboBox type=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList};
  readonly ProjectThumbnailGrid grid;readonly ModelPreview model=new ModelPreview{Dock=DockStyle.Fill};readonly PixelPreview texture=new PixelPreview{Dock=DockStyle.Fill,BackColor=Theme.Bg};
  readonly Label count=new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,TextAlign=ContentAlignment.MiddleLeft},info=new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,AutoEllipsis=true};
  readonly Button rename,delete,copy,remove,location,browse,exportProject,workbench;readonly TableLayoutPanel projectLayout;bool favoritesMode;
  CancellationTokenSource packageWork;
  List<AssetCollection> shown=new List<AssetCollection>();Dictionary<string,ModelEntry> catalog=new Dictionary<string,ModelEntry>(StringComparer.OrdinalIgnoreCase);
  CancellationTokenSource previewWork;int activation;bool changing,active;string previewPath,preferredProject;
  internal string ActiveId=>preferredProject??Current?.Id;
  internal void RememberProject(string id){if(!string.IsNullOrEmpty(id))preferredProject=id;}
  AssetCollection Current=>projects.SelectedIndex>=0&&projects.SelectedIndex<shown.Count?shown[projects.SelectedIndex]:null;
  internal event Action<ProjectCard> BrowseRequested;
  internal ProjectWorkspace(LibraryData data,Store store,Action save,Func<Task<ModelEntry[]>> loadCatalog){
   this.data=data;this.store=store;this.save=save;this.loadCatalog=loadCatalog;
   BackColor=Theme.Bg;ForeColor=Theme.Text;Font=Theme.Normal;
   grid=new ProjectThumbnailGrid(store){Dock=DockStyle.Fill,Tile=144};grid.Pause(true);
   var layout=projectLayout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,225));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   // Use a split container so the same mixed view works at small and wide window sizes.
   
   var left=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Theme.Panel,Padding=new Padding(12),ColumnCount=1,RowCount=6,Margin=new Padding(0,0,1,0)};
   foreach(int h in new[]{30,36,36,36,36})left.RowStyles.Add(new RowStyle(SizeType.Absolute,h));left.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   left.Controls.Add(Header("Projects"),0,0);
   left.Controls.Add(Button("+ New project",NewProject),0,1);
   rename=Button("Rename project",RenameProject);delete=Button("Delete project",DeleteProject);
   left.Controls.Add(rename,0,2);left.Controls.Add(delete,0,3);exportProject=Button("Export project…",ExportProject);left.Controls.Add(exportProject,0,4);left.Controls.Add(projects,0,5);layout.Controls.Add(left,0,0);
   var middle=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8,4,8,6),Margin=Padding.Empty};
   middle.RowStyles.Add(new RowStyle(SizeType.Absolute,36));middle.RowStyles.Add(new RowStyle(SizeType.Absolute,30));middle.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   var bar=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,128));
   type.Items.AddRange(new object[]{"All assets","Models","Textures"});type.SelectedIndex=0;
   bar.Controls.Add(search,0,0);bar.Controls.Add(type,1,0);middle.Controls.Add(bar,0,0);middle.Controls.Add(count,0,1);middle.Controls.Add(grid,0,2);
   var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=8,Padding=new Padding(10),BackColor=Theme.Panel,Margin=Padding.Empty};
   right.RowStyles.Add(new RowStyle(SizeType.Absolute,28));right.RowStyles.Add(new RowStyle(SizeType.Percent,100));right.RowStyles.Add(new RowStyle(SizeType.Absolute,66));for(int i=0;i<5;i++)right.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
   var host=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Bg,Margin=Padding.Empty};host.Controls.Add(texture);host.Controls.Add(model);model.Visible=false;
   right.Controls.Add(Header("Preview"),0,0);right.Controls.Add(host,0,1);right.Controls.Add(info,0,2);
   browse=Button("Open in library",Browse);copy=Button("Copy selected files",Copy);location=Button("Open file location",OpenLocation);remove=Button("Remove from project",Remove);
   right.Controls.Add(browse,0,3);right.Controls.Add(copy,0,4);right.Controls.Add(location,0,5);right.Controls.Add(remove,0,6);workbench=Button("Open workbench…",OpenWorkbench);workbench.Visible=false;right.RowStyles[7].Height=0;
   var split=new SplitContainer{Dock=DockStyle.Fill,BackColor=Theme.Line,SplitterWidth=7,Size=new Size(650,300),Panel1MinSize=180,Panel2MinSize=185};split.Panel1.Controls.Add(middle);split.Panel2.Controls.Add(right);bool initialized=false;split.SizeChanged+=(o,e)=>{if(!initialized&&split.Width>split.Panel1MinSize+split.Panel2MinSize+split.SplitterWidth){split.SplitterDistance=Math.Max(split.Panel1MinSize,Math.Min(split.Width-split.Panel2MinSize-split.SplitterWidth,(int)(split.Width*.64)));initialized=true;}};layout.Controls.Add(split,1,0);Controls.Add(layout);
   projects.SelectedIndexChanged+=(o,e)=>{if(changing)return;preferredProject=Current?.Id;search.Clear();type.SelectedIndex=0;RefreshCards(false);};
   search.TextChanged+=(o,e)=>{if(!changing)RefreshCards(false);};type.SelectedIndexChanged+=(o,e)=>{if(!changing)RefreshCards(false);};
   grid.Changed+=SelectionChanged;grid.CopyRequested+=Copy;grid.ItemActivated+=p=>Browse();grid.ItemDragRequested+=p=>{var paths=ArchiveIO.MaterializeMany(Selected().Select(x=>x.Path));if(paths.Length>0)grid.DoDragDrop(new DataObject(DataFormats.FileDrop,paths),DragDropEffects.Copy);};
   var menu=new ContextMenuStrip();menu.Items.Add("Open in library",null,(o,e)=>Browse());menu.Items.Add("Copy selected files",null,(o,e)=>Copy());menu.Items.Add("Open file location",null,(o,e)=>OpenLocation());var removeItem=menu.Items.Add("Remove from project",null,(o,e)=>Remove());menu.Opening+=(o,e)=>removeItem.Text=favoritesMode?"Remove from favorites":"Remove from project";grid.ItemMenuRequested+=point=>menu.Show(grid,point);Disposed+=(o,e)=>menu.Dispose();
   SelectionChanged();
  }
  static Label Header(string t)=>new Label{Text=t,Dock=DockStyle.Fill,Font=Theme.Heading,ForeColor=Theme.Text,TextAlign=ContentAlignment.MiddleLeft};
  static Button Button(string t,Action act){var b=new ModernButton{Text=t,Dock=DockStyle.Fill,BackColor=Theme.Control,ForeColor=Theme.Text,Margin=new Padding(3),Cursor=Cursors.Hand};b.Click+=(o,e)=>act();return b;}
  internal async void Activate(string id=null,bool favorites=false){
   favoritesMode=favorites;projectLayout.ColumnStyles[0].Width=favorites?0:225;remove.Text=favorites?"Remove from favorites":"Remove from project";search.Clear();type.SelectedIndex=0;
   active=true;grid.ShowColors=data.ShowVehicleColors;grid.Pause(false);RefreshProjects(id??ActiveId);int stamp=++activation;
   try{var entries=await loadCatalog();if(IsDisposed||!active||stamp!=activation)return;catalog=entries.Where(m=>m!=null&&!string.IsNullOrEmpty(m.Path)).GroupBy(m=>m.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);RefreshCards(true);}catch(Exception){}
  }
  internal void Deactivate(){active=false;activation++;grid.Pause(true);previewWork?.Cancel();previewPath=null;model.SetModel(null);if(texture.Image!=null){var old=texture.Image;texture.Image=null;old.Dispose();}}
  internal void FocusSearch(){search.Focus();search.SelectAll();}
  void RefreshProjects(string id){
   changing=true;try{shown=favoritesMode?new List<AssetCollection>{new AssetCollection{Id="favorites",Name="Favorites",Textures=data.FavoriteTextures,Models=data.FavoriteModels}}:(data.Collections??new List<AssetCollection>()).Where(c=>c!=null).OrderBy(c=>c.Name,StringComparer.OrdinalIgnoreCase).ToList();projects.Items.Clear();foreach(var c in shown)projects.Items.Add(c.Name+" ("+(c.Paths(false).Count+c.Paths(true).Count)+")");int i=shown.FindIndex(c=>c.Id==id);projects.SelectedIndex=i>=0?i:shown.Count>0?0:-1;}finally{changing=false;}if(!favoritesMode)preferredProject=Current?.Id;RefreshCards(false);
  }
  void RefreshCards(bool preserve){
   var c=Current;var cards=new List<ProjectCard>();if(c!=null){var tex=new Dictionary<string,Asset>(StringComparer.OrdinalIgnoreCase);foreach(var a in data.Assets)if(a!=null&&!string.IsNullOrEmpty(a.Path))tex[a.Path]=a;
    foreach(var item in AssetCollections.Members(c)){var card=new ProjectCard{Path=item.Path,IsModel=item.IsModel};if(item.IsModel)catalog.TryGetValue(item.Path,out card.Model);else tex.TryGetValue(item.Path,out card.Texture);
     if((type.SelectedIndex==1&&!card.IsModel)||(type.SelectedIndex==2&&card.IsModel))continue;
     if(!string.IsNullOrWhiteSpace(search.Text)&&card.Name.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;cards.Add(card);}
   }
   cards=cards.OrderBy(a=>a.Name,StringComparer.OrdinalIgnoreCase).ThenBy(a=>a.Path,StringComparer.OrdinalIgnoreCase).ToList();grid.SetItems(cards,preserve);count.Text=c==null?"Create a project to organize assets.":c.Name+"  ·  "+cards.Count+" shown  ·  "+c.Paths(true).Count+" models, "+c.Paths(false).Count+" textures";
   rename.Enabled=delete.Enabled=!favoritesMode&&c!=null;exportProject.Enabled=c!=null||packageWork!=null;SelectionChanged();
  }
  void NewProject(){string n=CollectionDialog.AskName(FindForm(),data,"New project","",null);if(n==null)return;var c=new AssetCollection{Name=n};if(data.Collections==null)data.Collections=new List<AssetCollection>();data.Collections.Add(c);save();search.Clear();type.SelectedIndex=0;RefreshProjects(c.Id);}
  void RenameProject(){var c=Current;if(c==null)return;string n=CollectionDialog.AskName(FindForm(),data,"Rename project",c.Name,c.Id);if(n==null)return;c.Name=n;save();RefreshProjects(c.Id);}
  void DeleteProject(){var c=Current;if(c==null||MessageBox.Show(FindForm(),"Delete project "+c.Name+"? No asset files will be deleted.","Projects",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;data.Collections.Remove(c);save();RefreshProjects(null);}
  ProjectCard[] Selected(){var paths=new HashSet<string>(grid.SelectedPaths,StringComparer.OrdinalIgnoreCase);return grid.CurrentItems.Where(a=>paths.Contains(a.Path)).ToArray();}
  ProjectCard SelectedCard()=>grid.CurrentItems.FirstOrDefault(x=>string.Equals(x.Path,grid.SelectedValue,StringComparison.OrdinalIgnoreCase));
  async void SelectionChanged(){
   var selected=Selected();var card=SelectedCard();remove.Enabled=selected.Length>0;copy.Enabled=selected.Length>0;workbench.Enabled=selected.Length>0;browse.Enabled=location.Enabled=card!=null;
   string key=card==null?null:card.Path+"|"+(card.Model?.SourceTicks??card.Texture?.Modified??0)+"|"+(card.Model!=null||card.Texture!=null);
   if(previewPath==key&&key!=null)return;previewPath=key;previewWork?.Cancel();previewWork=null;
   if(texture.Image!=null){var old=texture.Image;texture.Image=null;old.Dispose();}model.SetModel(null);model.Visible=false;texture.Visible=true;
   info.Text=card==null?"Select a model or texture.":card.Name+"\n"+card.Category;
   if(card==null||!active)return;
   if(card.IsModel&&card.Model==null||!card.IsModel&&card.Texture==null){info.Text+="\nNot currently indexed. Open the library or rescan.";return;}
   var source=new CancellationTokenSource();previewWork=source;var token=source.Token;
   Bitmap bitmap=null;try{
    if(card.IsModel){model.Visible=true;model.BringToFront();model.SetModel(null,"Loading model…");var entry=card.Model;
     var geo=await Task.Run(()=>{var d=DffReader.Read(entry.Path,token,ModelRenderData.IsVehicle(entry.Category),false,true,false,entry.Category=="Skins");var geometry=ModelRenderData.Build(d.Variant(d.Extras.FirstOrDefault()),entry.Category,120000,token,entry.PlayerPart,entry.Name);ModelTextureLoader.Load(geometry,entry,token,2048);geometry.Angle=ModelAngleSelector.IndexedView(geometry,entry.PreferredView);return geometry;},token);
     if(!IsDisposed&&active&&previewWork==source&&!token.IsCancellationRequested){model.ShowVehicleColors=data.ShowVehicleColors;model.ShowTextures=data.ModelTexturedPreview;model.SetModel(geo);}
    }else{bitmap=await Task.Run(()=>store.LoadRawPreview(card.Texture),token);if(!IsDisposed&&active&&previewWork==source&&!token.IsCancellationRequested){texture.Image=bitmap;bitmap=null;}}
   }catch(OperationCanceledException){}catch(Exception ex){if(!IsDisposed&&previewWork==source){info.Text=card.Name+"\n"+ex.Message;if(card.IsModel)model.SetModel(null,"Preview unavailable");}}finally{bitmap?.Dispose();if(previewWork==source)previewWork=null;source.Dispose();}
  }
  void OpenWorkbench(){AssetWorkbench.Open(FindForm(),Selected().Select(c=>new WorkbenchItem{Path=c.Path,IsModel=c.IsModel,Model=c.Model}),data);}
  async void ExportProject(){
   if(packageWork!=null){packageWork.Cancel();return;}var c=Current;if(c==null)return;var members=AssetCollections.Members(c).ToArray();
   if(members.Length==0){MessageBox.Show(FindForm(),"Add assets to the project first.","Export project");return;}
   var dest=ExplorerFolderPicker.Choose(FindForm(),"Choose destination for a new project package");if(dest==null)return;
   var source=new CancellationTokenSource();packageWork=source;exportProject.Text="Cancel export";var name=c.Name;var update=new Progress<int>(n=>{if(!IsDisposed&&packageWork==source)count.Text="Exporting "+n+" / "+members.Length+" assets…";});
   try{
    var modelCatalog=await loadCatalog();source.Token.ThrowIfCancellationRequested();
    var report=await Task.Run(()=>ProjectPackage.Export(name,members,modelCatalog,dest,source.Token,(n,total)=>((IProgress<int>)update).Report(n)),source.Token);
    if(IsDisposed)return;MessageBox.Show(FindForm(),report.Models+" models, "+report.Textures+" textures, "+report.Txds+" TXDs exported.\n"+report.Missing+" missing source/dependency records, "+report.Conflicts+" conflicts, "+report.Errors.Count+" errors.\n\n"+report.Folder,"Project export");
    if(report.Errors.Count>0)MessageBox.Show(FindForm(),string.Join("\n",report.Errors.Take(10)),"Export warnings");
   }catch(OperationCanceledException){if(!IsDisposed)count.Text="Export cancelled; completed files retained.";}catch(Exception ex){if(!IsDisposed)MessageBox.Show(FindForm(),ex.Message,"Project export");}
   finally{packageWork=null;source.Dispose();if(!IsDisposed){exportProject.Text="Export project…";exportProject.Enabled=Current!=null;}}
  }
  void Remove(){var c=Current;if(c==null)return;var rows=Selected();foreach(var g in rows.GroupBy(x=>x.IsModel))AssetCollections.Remove(c,g.Key,g.Select(x=>x.Path));save();RefreshProjects(c.Id);}
  void Browse(){var card=SelectedCard();if(card!=null)BrowseRequested?.Invoke(card);}
  void Copy(){var paths=ArchiveIO.MaterializeMany(Selected().Select(x=>x.Path).Distinct(StringComparer.OrdinalIgnoreCase));if(paths.Length==0)return;try{var files=new StringCollection();files.AddRange(paths);Clipboard.SetFileDropList(files);count.Text=paths.Length+" files copied to clipboard.";}catch(Exception ex){MessageBox.Show(FindForm(),ex.Message,"Copy");}}
  void OpenLocation(){var card=SelectedCard();if(card!=null&&ArchiveIO.Exists(card.Path))try{Process.Start("explorer.exe","/select,\""+ArchiveIO.SourcePath(card.Path)+"\"");}catch(Exception ex){MessageBox.Show(FindForm(),ex.Message);}}
  protected override void Dispose(bool disposing){if(disposing){packageWork?.Cancel();Deactivate();}base.Dispose(disposing);}
 }
}
