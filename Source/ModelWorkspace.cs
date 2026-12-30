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
 sealed class ModelWorkspace:UserControl {
  readonly AdvancedVision advanced;string activeCollection;Button collectionsButton;readonly LibraryData data;readonly Action save;readonly Func<SmartSearch> aiEngine;CancellationTokenSource visualIndex;bool visualComplete;SmartSearch visualEngine;readonly BackgroundAiActivity activity=new BackgroundAiActivity();readonly System.Windows.Forms.Timer visualTimer=new System.Windows.Forms.Timer{Interval=350};readonly Func<bool> indexSlotAvailable;string indexSummary="";readonly ModelIndexProgress indexProgress=new ModelIndexProgress();Action arrangeFacets,layoutWorkspace,restoreSplit;readonly ContextMenuStrip modelMenu=new ContextMenuStrip();Dictionary<string,string> semanticFacets=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  readonly FacetBar facets=new FacetBar();List<ModelEntry> ranked=new List<ModelEntry>();Dictionary<string,int> facetCounts=new Dictionary<string,int>(StringComparer.Ordinal);CancellationTokenSource conceptSearch;bool aiAvailable,smartPreferred;string facetQuery="";
  readonly TextBox query=new TextBox();Button filenameButton;
  RowStyle folderRows;readonly ModernList category=new ModernList(),rootChoice=new ModernList{FolderLabels=true,AllowNoSelection=true};
  readonly ModernToggle hideLod=new ModernToggle{Text="Hide LOD models",Checked=true};
  readonly ModelThumbnailGrid list=new ModelThumbnailGrid();
  readonly ModernToggle vehicleColors=new ModernToggle{Text="Show vehicle colors"};
  readonly ModernToggle showTextures=new ModernToggle{Text="Textured preview"};
  readonly Button variants;readonly ContextMenuStrip variantMenu=new ContextMenuStrip();
  string[] previewMaterialNames=new string[0];ModelData loadedModel;int selectedExtra;string selectedClothingTxd;
  readonly ModelPreview preview=new ModelPreview();
  Action exitShading;readonly ShaderOverrideSession shaderOverrides;ModelRenderData originalPreview;
  readonly Label status=new Label(),info=new Label();readonly Label cacheStatus=new Label{Text="Cache: …",ForeColor=Theme.Muted,TextAlign=ContentAlignment.MiddleRight,Cursor=Cursors.Hand,AutoEllipsis=true};
  internal event Action CacheRequested;internal void SetCacheStatus(string text){cacheStatus.Text=text;}readonly ModernList textures=new ModernList{AllowNoSelection=true};
  readonly Button open,copy,openTextures,openTxd,remove,rescan,add,collision;
  readonly System.Windows.Forms.Timer filterTimer=new System.Windows.Forms.Timer{Interval=120};
  CancellationTokenSource scanner,loader;readonly SemaphoreSlim previewSlot=new SemaphoreSlim(1);
  List<ModelEntry> all=new List<ModelEntry>();Dictionary<string,ModelEntry> byPath=new Dictionary<string,ModelEntry>(StringComparer.OrdinalIgnoreCase);
  internal event Action<string[]> ShowMaterialsRequested;internal event Action AdvancedRequested;internal event Action ProjectsRequested;internal event Action FavoritesRequested;internal event Action<string> FolderSelectionChanged;string sharedRoot;bool sharedScope;internal event Action<Control> FolderMenuRequested;internal event Action<string> RemoveFolderRequested;string pendingProjectPath;
  readonly ModernToggle favoriteOnly=new ModernToggle{Text="Favorites only"};string referenceImage,materialSeed;readonly System.Collections.Concurrent.ConcurrentDictionary<string,string[]> materialCache=new System.Collections.Concurrent.ConcurrentDictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);ModelEntry selected,similarSeed;bool initialized,updating,active,forceIndexCheck;string rootsKey="";string[] installedRoots=new string[0];string installedGameRoot;bool catalogInstalled;string cachePath=>Path.Combine(Application.StartupPath,"Data","model-catalog-v1.bin");string SnapshotKey=>rootsKey+"|"+(data.LastGtaRoot??"")+"|catalog11";
  [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wp,string lp);
  internal ModelWorkspace(LibraryData data,Action save,AdvancedVision advanced,Func<SmartSearch> aiEngine,Func<bool> indexSlotAvailable){
   shaderOverrides=new ShaderOverrideSession(()=>{if(originalPreview!=null&&!IsDisposed){preview.SetModel(shaderOverrides.Apply(originalPreview),null,true);if(shaderOverrides.Count>0)status.Text="Shader overrides · "+shaderOverrides.Count+" linked texture(s)";}});

   this.data=data;this.save=save;this.advanced=advanced;this.aiEngine=aiEngine;this.indexSlotAvailable=indexSlotAvailable;smartPreferred=data.AIEnabled;BackColor=Theme.Bg;ForeColor=Theme.Text;Font=Theme.Normal;
   var toolbar=new Panel{BackColor=Theme.Panel,Margin=Padding.Empty};
   query.BackColor=Theme.Control;query.ForeColor=Theme.Text;query.BorderStyle=BorderStyle.None;query.Font=new Font("Segoe UI",12);
   var searchPanel=new Panel{BackColor=Theme.Control,Margin=new Padding(3)};searchPanel.Controls.Add(query);
   var literalButton=filenameButton=Button("By filename",()=>{});literalButton.Dock=DockStyle.None;((ModernButton)literalButton).ShowFocusRing=false;literalButton.BackColor=data.ModelFilenameOnly?Theme.Selected:Theme.Panel;literalButton.Click+=(o,e)=>{similarSeed=null;referenceImage=null;materialSeed=null;data.ModelFilenameOnly=!data.ModelFilenameOnly;literalButton.BackColor=data.ModelFilenameOnly?Theme.Selected:Theme.Panel;facets.ClearChecks();Filter(true);};searchPanel.Controls.Add(literalButton);
   searchPanel.Resize+=(o,e)=>{query.SetBounds(12,Math.Max(2,(searchPanel.Height-query.PreferredHeight)/2),Math.Max(1,searchPanel.Width-137),query.PreferredHeight);literalButton.SetBounds(Math.Max(0,searchPanel.Width-118),2,114,Math.Max(24,searchPanel.Height-4));};
   query.HandleCreated+=(o,e)=>SendMessage(query.Handle,0x1501,new IntPtr(1),smartPreferred?"Search models, e.g. police, furniture…":"Search model or TXD names…");
   add=Button("+ Add folder ▾",()=>FolderMenuRequested?.Invoke(add));add.BackColor=Theme.Accent;add.ForeColor=Theme.Bg;rescan=Button("Rescan",()=>Scan(true));
   var clear=Button("Clear filters",ClearFilters);
   var tools=new Control[]{searchPanel,rescan,clear};foreach(var control in tools){control.Dock=DockStyle.None;toolbar.Controls.Add(control);}
   var content=new TableLayoutPanel{ColumnCount=2,RowCount=1,BackColor=Theme.Bg,Margin=Padding.Empty};content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,210));content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   var left=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Theme.Panel,ColumnCount=1,RowCount=13,Padding=new Padding(12),Margin=new Padding(0,0,1,0),AutoScroll=true};
   foreach(int h in new[]{26,34,34,84,34,34,34,34,34,28})left.RowStyles.Add(new RowStyle(SizeType.Absolute,h));left.RowStyles.Add(new RowStyle(SizeType.Absolute,100));left.RowStyles.Add(new RowStyle(SizeType.Absolute,34));left.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
   left.Controls.Add(Header("Folders"),0,0);left.Controls.Add(Button("All folders",()=>{if(rootChoice.SelectedIndex>=0)rootChoice.SelectedIndex=-1;else Filter();}),0,1);left.Controls.Add(add,0,2);
   folderRows=left.RowStyles[3];rootChoice.Dock=DockStyle.Fill;left.Controls.Add(rootChoice,0,3);remove=Button("Remove folders",RemoveRoot);left.Controls.Add(remove,0,4);
   left.Controls.Add(Header("Category"),0,9);category.Dock=DockStyle.Fill;category.LabelFormatter=x=>x;left.Controls.Add(category,0,10);
   hideLod.Dock=DockStyle.Fill;var visibility=(ModernButton)Button("Visibility ▾",()=>{});VisibilityDropdown.Attach(visibility,hideLod);left.Controls.Add(visibility,0,11);vehicleColors.Dock=DockStyle.Fill;vehicleColors.Checked=data.ShowVehicleColors;list.ShowColors=vehicleColors.Checked;preview.ShowVehicleColors=vehicleColors.Checked;showTextures.Dock=DockStyle.Fill;showTextures.Checked=data.ModelTexturedPreview;preview.ShowTextures=showTextures.Checked;var thumbSize=new ModernSlider{Minimum=96,Maximum=200,Value=132,Dock=DockStyle.Fill};thumbSize.Changed+=()=>list.Tile=thumbSize.Value;left.Controls.Add(thumbSize,0,12);favoriteOnly.Dock=DockStyle.Fill;favoriteOnly.Changed+=()=>{if(!updating)Filter();};left.Controls.Add(Button("Favorites",()=>FavoritesRequested?.Invoke()),0,5);left.Controls.Add(Button("Search by image…",ChooseReference),0,7);left.RowStyles[8].Height=0;collectionsButton=Button("Projects…",OpenCollections);left.Controls.Add(collectionsButton,0,6);content.Controls.Add(left,0,0);
   var center=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg,ColumnCount=1,RowCount=3,Padding=new Padding(8,5,8,7),Margin=Padding.Empty};
   center.RowStyles.Add(new RowStyle(SizeType.Absolute,26));center.RowStyles.Add(new RowStyle(SizeType.Absolute,0));center.RowStyles.Add(new RowStyle(SizeType.Percent,100));center.Controls.Add(Header("Models"),0,0);
   var facetHost=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};facets.Dock=DockStyle.None;facets.LabelFormatter=x=>x.Replace("semantic:","").Replace("Vehicles/","")+" ("+(facetCounts.TryGetValue(x,out int n)?n:0)+")";facetHost.Controls.Add(facets);center.Controls.Add(facetHost,0,1);bool arrangingFacets=false;arrangeFacets=()=>{if(arrangingFacets)return;arrangingFacets=true;try{
    int width=Math.Max(1,center.ClientSize.Width-center.Padding.Horizontal);
    facets.Compact=FindForm()?.WindowState!=FormWindowState.Maximized&&width<760;
    facets.Width=width;facets.RefreshLabels();
    center.RowStyles[1].Height=facetQuery.Length>0&&facetCounts.Count>0?facets.Height:0;
   }finally{arrangingFacets=false;}};facetHost.Resize+=(o,e)=>arrangeFacets();center.Resize+=(o,e)=>arrangeFacets();facets.SizeChanged+=(o,e)=>arrangeFacets();facets.Changed+=()=>{if(!updating)ApplyFacets();};
   list.Dock=DockStyle.Fill;
   list.Changed+=()=>{if(!updating){var path=list.SelectedValue;SelectModel(path!=null&&byPath.TryGetValue(path,out var m)?m:null);}};
   var teaching=new ToolStripMenuItem("Teach search…");teaching.Click+=(o,e)=>TeachSearch();if(Program.DevelopmentMode)modelMenu.Items.Add(teaching);var similarModels=new ToolStripMenuItem("Find visually similar models");similarModels.Click+=(o,e)=>{if(selected==null||!aiAvailable||aiEngine?.Invoke()==null){MessageBox.Show(FindForm(),"Select a model and enable AI first.","Similar models");return;}referenceImage=null;materialSeed=null;data.ModelFilenameOnly=false;filenameButton.BackColor=Theme.Panel;similarSeed=selected;updating=true;try{query.Clear();facets.ClearChecks();}finally{updating=false;}Filter(false,false);};modelMenu.Items.Add(similarModels);modelMenu.BackColor=Theme.Panel;modelMenu.ForeColor=Theme.Text;
   var materialSearch=new ToolStripMenuItem("Find model textures in library");materialSearch.Click+=(o,e)=>{var paths=selected==null?new string[0]:previewMaterialNames.Select(n=>ModelMaterialLinks.Resolve(selected,n,selected.PlayerPart?selectedClothingTxd:null)).Where(n=>n!=null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();if(paths.Length>0)ShowMaterialsRequested?.Invoke(paths);else MessageBox.Show(FindForm(),"No extracted texture files associated with these materials are available.","Find textures");};modelMenu.Items.Add(materialSearch);var tags=new ToolStripMenuItem("AI information…");tags.Click+=(o,e)=>InspectModelTags();modelMenu.Items.Add(tags);var collectionItem=new ToolStripMenuItem("Add to project…");collectionItem.Click+=(o,e)=>AddToCollection();modelMenu.Items.Add(collectionItem);var favorites=new ToolStripMenuItem("Add to favorites");favorites.Click+=(o,e)=>ToggleFavorites();modelMenu.Items.Add(favorites);list.ItemMenuRequested+=point=>{materialSearch.Enabled=previewMaterialNames.Length>0;tags.Enabled=selected!=null;collectionItem.Enabled=favorites.Enabled=list.SelectedPaths.Any();favorites.Text=list.SelectedPaths.All(x=>data.FavoriteModels.Contains(x,StringComparer.OrdinalIgnoreCase))?"Remove from favorites":"Add to favorites";teaching.Enabled=selected!=null&&aiAvailable;modelMenu.Show(list,point);};
   list.ItemActivated+=OpenLocation;list.ItemDragRequested+=path=>{var paths=ArchiveIO.MaterializeMany(list.SelectedPaths);if(paths.Length>0)list.DoDragDrop(new DataObject(DataFormats.FileDrop,paths),DragDropEffects.Copy);};list.CopyRequested+=Copy;
   center.Controls.Add(list,0,2);var split=new SplitContainer{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Theme.Line,SplitterWidth=7,Orientation=Orientation.Vertical,Size=new Size(650,300),Panel1MinSize=180,Panel2MinSize=240};split.Panel1.BackColor=split.Panel2.BackColor=Theme.Bg;split.Panel1.Controls.Add(center);content.Controls.Add(split,1,0);bool splitInitialized=false,applyingSplit=false;restoreSplit=()=>{if(split.Panel1Collapsed||split.Width<split.Panel1MinSize+split.Panel2MinSize+split.SplitterWidth)return;applyingSplit=true;try{float fraction=data.ModelPreviewFraction>0?data.ModelPreviewFraction:.57f;split.SplitterDistance=Math.Max(split.Panel1MinSize,Math.Min(split.Width-split.Panel2MinSize-split.SplitterWidth,(int)(split.Width*(1-fraction))));splitInitialized=true;}finally{applyingSplit=false;}};split.SizeChanged+=(o,e)=>restoreSplit();split.SplitterMoved+=(o,e)=>{if(!splitInitialized||applyingSplit||split.Panel1Collapsed||split.Width==0)return;data.ModelPreviewFraction=1-split.SplitterDistance/(float)split.Width;save();};
   var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,BackColor=Theme.Panel,Padding=new Padding(12,5,12,8),Margin=new Padding(1,0,0,0)};
   right.RowStyles.Add(new RowStyle(SizeType.Absolute,30));right.RowStyles.Add(new RowStyle(SizeType.Percent,100));right.RowStyles.Add(new RowStyle(SizeType.Absolute,27));right.RowStyles.Add(new RowStyle(SizeType.Absolute,45));right.RowStyles.Add(new RowStyle(SizeType.Absolute,24));right.RowStyles.Add(new RowStyle(SizeType.Absolute,84));right.RowStyles.Add(new RowStyle(SizeType.Absolute,103));
   var previewHeader=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};previewHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));previewHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,0));previewHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));previewHeader.Controls.Add(Header("Preview"),0,0);variants=Button("Variant ▾",()=>{if(variantMenu.Visible)variantMenu.Close();else variantMenu.Show(variants,new Point(0,variants.Height));});variants.Visible=false;previewHeader.Controls.Add(variants,1,0);previewHeader.Controls.Add(Button("Frame model",preview.FrameModel),2,0);right.Controls.Add(previewHeader,0,0);
   var viewerHost=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0,2,0,0),BackColor=Theme.Bg};
   preview.Dock=DockStyle.Fill;preview.Margin=Padding.Empty;viewerHost.Controls.Add(preview);
   var inspector=new Panel{BackColor=Theme.Panel,Size=new Size(218,82),Visible=false};vehicleColors.SetBounds(6,5,206,34);showTextures.SetBounds(6,40,206,34);vehicleColors.Dock=showTextures.Dock=DockStyle.None;inspector.Controls.Add(vehicleColors);inspector.Controls.Add(showTextures);
   viewerHost.Controls.Add(inspector);
   var unlit=new ModernToggle{Text="Unlit / diffuse",Dock=DockStyle.None};unlit.SetBounds(6,76,206,34);unlit.Changed+=()=>{preview.Unlit=unlit.Checked;preview.Invalidate();};inspector.Controls.Add(unlit);
   var wire=new ModernToggle{Text="Wireframe",Dock=DockStyle.None};wire.SetBounds(6,112,206,34);wire.Changed+=()=>{preview.Wireframe=wire.Checked;preview.Invalidate();};inspector.Controls.Add(wire);
   var exportView=Button("Save preview PNG…",()=>preview.SaveImage(FindForm()));exportView.Dock=DockStyle.None;exportView.SetBounds(6,148,206,34);inspector.Controls.Add(exportView);
   bool shading=false;Control shadePanel=null;
   exitShading=()=>{if(!shading)return;shading=false;viewerHost.Controls.Remove(shadePanel);shadePanel.Dispose();shadePanel=null;split.Panel1Collapsed=false;left.Visible=true;content.ColumnStyles[0].Width=Width<1150?190:215;right.RowStyles[4].Height=24;right.RowStyles[5].Height=84;right.RowStyles[6].Height=103;restoreSplit?.Invoke();};
   Action enterShading=()=>{if(shading){exitShading();return;}if(originalPreview==null||previewMaterialNames.Length==0){MessageBox.Show(FindForm(),"Select a model containing material textures first.","Shading mode");return;}inspector.Visible=false;shading=true;left.Visible=false;content.ColumnStyles[0].Width=0;split.Panel1Collapsed=true;right.RowStyles[4].Height=right.RowStyles[5].Height=right.RowStyles[6].Height=0;shadePanel=shaderOverrides.CreatePanel(previewMaterialNames,exitShading);shadePanel.Dock=DockStyle.Right;shadePanel.Width=Math.Min(350,Math.Max(220,Width/3));viewerHost.Controls.Add(shadePanel);shadePanel.BringToFront();};
   var overrideView=Button("Shading mode…",enterShading);overrideView.Dock=DockStyle.None;overrideView.SetBounds(6,184,206,34);inspector.Controls.Add(overrideView);inspector.Size=new Size(218,226);
   var inspect=(ModernButton)Button("Display ▾",()=>{inspector.Visible=!inspector.Visible;if(inspector.Visible)inspector.BringToFront();});inspect.ShowFocusRing=false;inspector.VisibleChanged+=(o,e)=>{inspect.PopupOpen=inspector.Visible;inspect.Invalidate();};var dismiss=new InspectorDismissal(inspector,inspect,()=>inspector.Visible=false);VisibleChanged+=(o,e)=>{if(!Visible)inspector.Visible=false;};inspect.Dock=DockStyle.None;inspect.SetBounds(7,7,90,28);viewerHost.Controls.Add(inspect);inspect.BringToFront();inspector.Location=new Point(7,38);right.Controls.Add(viewerHost,0,1);
   var hint=new Label{Text="LMB: orbit · Shift+LMB: pan · wheel: zoom",Dock=DockStyle.Fill,ForeColor=Theme.Muted,TextAlign=ContentAlignment.MiddleCenter,AutoEllipsis=true};right.Controls.Add(hint,0,2);
   var tips=new ToolTip();tips.SetToolTip(hint,"Left mouse: orbit (middle mouse also works)\nShift + left mouse: pan\nCtrl + left mouse: zoom\nNumpad 1/3/7: front/right/top (Ctrl: opposite)\nNumpad 2/4/6/8: orbit steps\nNumpad decimal or Home: frame model");Disposed+=(o,e)=>{tips.Dispose();scanner?.Cancel();visualIndex?.Cancel();loader?.Cancel();conceptSearch?.Cancel();};
   info.Dock=DockStyle.Fill;info.ForeColor=Theme.Muted;info.AutoEllipsis=true;right.Controls.Add(info,0,3);
   right.Controls.Add(Header("Material textures"),0,4);textures.Dock=DockStyle.Fill;textures.LabelFormatter=x=>x;textures.ItemActivated+=OpenTexture;right.Controls.Add(textures,0,5);
   var actions=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=3,Margin=Padding.Empty};actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
   open=Button("Open DFF location",()=>{if(selected!=null)OpenLocation(selected.Path);});copy=Button("Copy with textures",CopyPackages);openTextures=Button("Open texture folder",()=>{if(selected?.TextureFolder!=null)OpenFolder(selected.TextureFolder);});openTxd=Button("Open TXD location",()=>{if(selectedClothingTxd!=null)OpenLocation(selectedClothingTxd);});
   actions.Controls.Add(open,0,0);actions.Controls.Add(copy,1,0);actions.Controls.Add(openTextures,0,1);actions.Controls.Add(openTxd,1,1);collision=Button("Copy collision",CopyCollision);actions.Controls.Add(collision,0,2);actions.SetColumnSpan(collision,2);right.Controls.Add(actions,0,6);split.Panel2.Controls.Add(right);
   status.Dock=DockStyle.None;status.ForeColor=Theme.Muted;status.AutoEllipsis=true;status.TextAlign=ContentAlignment.MiddleLeft;status.Padding=new Padding(12,0,0,0);Controls.Add(content);Controls.Add(status);Controls.Add(cacheStatus);cacheStatus.Click+=(o,e)=>CacheRequested?.Invoke();Controls.Add(indexProgress);Controls.Add(toolbar);toolbar.BringToFront();
   visualTimer.Tick+=(o,e)=>{if(!active||IsDisposed){visualTimer.Stop();return;}if(activity.IsQuiet(1000)&&indexSlotAvailable()&&loader==null&&conceptSearch==null)StartVisualIndex();};
   layoutWorkspace=()=>{int w=ClientSize.Width,h=ClientSize.Height,bar=ToolbarGeometry.ModelToolbarHeight(w,DeviceDpi),bottom=indexProgress.Visible?74:28;toolbar.SetBounds(0,0,w,bar);content.SetBounds(0,bar,w,Math.Max(1,h-bar-bottom));indexProgress.SetBounds(0,Math.Max(bar,h-bottom),w,46);status.SetBounds(0,Math.Max(bar,h-28),Math.Max(1,w-144),28);cacheStatus.SetBounds(Math.Max(0,w-144),Math.Max(bar,h-28),130,28);var bounds=ToolbarGeometry.ModelToolbar(w,DeviceDpi);for(int i=0;i<tools.Length;i++){var r=bounds[i];tools[i].SetBounds(r.X,r.Y,r.Width,r.Height);}content.ColumnStyles[0].Width=shading?0:w<1150?190:215;left.RowStyles[10].Height=ToolbarGeometry.ModelCategoryHeight(left.ClientSize.Height-left.Padding.Vertical,(int)folderRows.Height);bool small=content.Height<480;right.RowStyles[5].Height=shading?0:small?58:84;right.RowStyles[3].Height=small?40:45;};Resize+=(o,e)=>layoutWorkspace();indexProgress.VisibleChanged+=(o,e)=>layoutWorkspace();layoutWorkspace();
   filterTimer.Tick+=(o,e)=>{filterTimer.Stop();Filter();};query.TextChanged+=(o,e)=>{if(!updating){similarSeed=null;referenceImage=null;materialSeed=null;conceptSearch?.Cancel();filterTimer.Stop();filterTimer.Start();}};query.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Enter){filterTimer.Stop();Filter();e.SuppressKeyPress=true;}};
   showTextures.Changed+=()=>{if(updating)return;data.ModelTexturedPreview=showTextures.Checked;preview.ShowTextures=showTextures.Checked;preview.Invalidate();save();};
   vehicleColors.Changed+=()=>{if(updating)return;data.ShowVehicleColors=vehicleColors.Checked;preview.ShowVehicleColors=vehicleColors.Checked;preview.Invalidate();list.ShowColors=vehicleColors.Checked;save();};
   category.Changed+=()=>{if(!updating)Filter();};rootChoice.Changed+=()=>{if(!updating){sharedRoot=rootChoice.SelectedValue;sharedScope=true;FolderSelectionChanged?.Invoke(sharedRoot);updating=true;try{category.SelectedIndex=0;facets.ClearChecks();}finally{updating=false;}Filter();}};hideLod.Changed+=()=>{if(!updating)Filter();};
   category.SetValues(new[]{"All categories"});list.Pause(true);SetButtons();ScheduleVisualIndex();remove.Enabled=false;status.Text="Choose a folder containing DFF models.";
  }
  static Label Header(string t)=>new Label{Text=t,ForeColor=Theme.Text,Font=new Font("Segoe UI",10,FontStyle.Bold),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
  static Button Button(string label,Action action){var b=new ModernButton{Text=label,Dock=DockStyle.Fill,BackColor=Theme.Control,ForeColor=Theme.Text,Margin=new Padding(3),Cursor=Cursors.Hand};b.Click+=(o,e)=>action();return b;}
  internal void ApplySavedPreferences(){
   updating=true;try{smartPreferred=data.AIEnabled;filenameButton.BackColor=data.ModelFilenameOnly?Theme.Selected:Theme.Panel;
    vehicleColors.Checked=data.ShowVehicleColors;showTextures.Checked=data.ModelTexturedPreview;list.ShowColors=data.ShowVehicleColors;preview.ShowVehicleColors=data.ShowVehicleColors;preview.ShowTextures=data.ModelTexturedPreview;restoreSplit?.Invoke();
   }finally{updating=false;}
  }
  internal void NotifyActivity(){if(active)activity.Touch();}
  internal bool VisualIndexBusy=>visualIndex!=null;
  void ScheduleVisualIndex(){
   if(IsDisposed)return;
   if(active&&aiAvailable&&smartPreferred&&!visualComplete&&scanner==null&&visualIndex==null&&all.Count>0)visualTimer.Start();else visualTimer.Stop();
  }
  internal void SearchModeChanged(bool available){
   bool pref=data.AIEnabled;if(!available){similarSeed=null;referenceImage=null;}
   if(aiAvailable==available&&smartPreferred==pref&&ReferenceEquals(visualEngine,aiEngine?.Invoke())){ScheduleVisualIndex();return;}
   if(!available){visualIndex?.Cancel();visualComplete=false;}
   if(visualEngine!=null&&!ReferenceEquals(visualEngine,aiEngine?.Invoke())){visualIndex?.Cancel();visualComplete=false;}
   aiAvailable=available;smartPreferred=pref;visualEngine=aiEngine?.Invoke();
   if(query.IsHandleCreated)SendMessage(query.Handle,0x1501,new IntPtr(1),pref?"Search models, e.g. police, furniture…":"Search model or TXD names…");
   if(active&&!string.IsNullOrWhiteSpace(query.Text)&&conceptSearch==null)Filter();ScheduleVisualIndex();
  }
  internal void ActivateWorkspace(){active=true;shaderOverrides.Active(true);activity.Touch();list.Pause(false);var key=string.Join("|",Roots());if(!initialized||key!=rootsKey){initialized=true;Scan(false);}else Filter(false,true);ScheduleVisualIndex();}
  internal void SourcesChanged(){var key=string.Join("|",Roots());if(!initialized||key!=rootsKey||!string.Equals(installedGameRoot,data.LastGtaRoot,StringComparison.OrdinalIgnoreCase)){initialized=true;Scan(false);}}
  internal void FindMaterialUsers(string name){if(string.IsNullOrWhiteSpace(name))return;activeCollection=null;collectionsButton.Text="Projects…";collectionsButton.BackColor=Theme.Panel;updating=true;try{query.Clear();similarSeed=null;referenceImage=null;materialSeed=name;facets.ClearChecks();favoriteOnly.Checked=false;rootChoice.SelectedIndex=-1;sharedRoot=null;sharedScope=true;FolderSelectionChanged?.Invoke(null);category.SelectedIndex=0;}finally{updating=false;}Filter(false,false);}
  internal void FocusSearch(){query.Focus();query.SelectAll();}
  internal void Rescan()=>Scan(true);
  internal void Cancel(){exitShading?.Invoke();pendingProjectPath=null;active=false;shaderOverrides.Active(false);visualTimer.Stop();indexProgress.StopProgress();visualIndex?.Cancel();conceptSearch?.Cancel();list.Pause(true);loader?.Cancel();filterTimer.Stop();}
  protected override bool ProcessCmdKey(ref Message msg,Keys keyData){if(preview.ClientRectangle.Contains(preview.PointToClient(Cursor.Position))&&preview.TryNavigationKey(keyData))return true;return base.ProcessCmdKey(ref msg,keyData);}
  IEnumerable<string> Roots()=>data.Folders.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase);
  internal void SetFolderScope(string root){if(sharedScope&&string.Equals(root,sharedRoot,StringComparison.OrdinalIgnoreCase)&&string.Equals(root,rootChoice.SelectedValue,StringComparison.OrdinalIgnoreCase))return;sharedRoot=root;sharedScope=true;bool prior=updating;updating=true;try{ApplyFolderScope(Roots().ToArray());category.SelectedIndex=0;facets.ClearChecks();}finally{updating=prior;}if(active&&!prior)Filter();}
  void ApplyFolderScope(string[] roots){rootChoice.SelectedIndex=sharedScope?(sharedRoot==null?-1:Array.FindIndex(roots,r=>string.Equals(r,sharedRoot,StringComparison.OrdinalIgnoreCase))):(roots.Length>0?0:-1);}
  void RemoveRoot(){string path=rootChoice.SelectedValue;if(path!=null)RemoveFolderRequested?.Invoke(path);}
  void ClearFilters(){ClearFiltersCore(true);}
  void ClearFiltersCore(bool refresh){activeCollection=null;collectionsButton.Text="Projects…";collectionsButton.BackColor=Theme.Panel;similarSeed=null;referenceImage=null;materialSeed=null;filterTimer.Stop();updating=true;try{query.Clear();facets.ClearChecks();category.SelectedIndex=0;hideLod.Checked=true;favoriteOnly.Checked=false;}finally{updating=false;}if(refresh)Filter();}
  void InstallCatalog(List<ModelEntry> found,string[] roots,bool reset){
   all=found;installedRoots=roots;installedGameRoot=data.LastGtaRoot;catalogInstalled=true;byPath=found.ToDictionary(x=>x.Path,StringComparer.OrdinalIgnoreCase);if(selected!=null&&byPath.TryGetValue(selected.Path,out var current)){if(selected.SourceTicks!=0&&(selected.SourceTicks!=current.SourceTicks||selected.SourceSize!=current.SourceSize||!selected.TextureDictionaries.SequenceEqual(current.TextureDictionaries,StringComparer.OrdinalIgnoreCase)))selected=null;else selected=current;}else if(selected!=null){SelectModel(null);}
   updating=true;try{rootChoice.SetValues(roots);folderRows.Height=rootChoice.HeightForRows(Math.Max(1,roots.Length));layoutWorkspace?.Invoke();ApplyFolderScope(roots);category.SetValues(new[]{"All categories"}.Concat(all.Select(x=>x.Category).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x)));if(category.SelectedIndex<0)category.SelectedIndex=0;}finally{updating=false;}
   if(active)Filter(reset,!reset);ScheduleVisualIndex();
  }
  async void Scan(bool force){
   scanner?.Cancel();visualTimer.Stop();visualIndex?.Cancel();visualComplete=false;forceIndexCheck=force;indexSummary="";
   var source=new CancellationTokenSource();scanner=source;initialized=true;var roots=Roots().ToArray();rootsKey=string.Join("|",roots);string snapshotKey=SnapshotKey;string gameRoot=data.LastGtaRoot;status.Text="Finding DFF files…";
   updating=true;try{rootChoice.SetValues(roots);folderRows.Height=rootChoice.HeightForRows(Math.Max(1,roots.Length));layoutWorkspace?.Invoke();ApplyFolderScope(roots);remove.Enabled=rootChoice.SelectedValue!=null;}finally{updating=false;}ScheduleVisualIndex();
   if(force){SelectModel(null);list.ClearCache();materialCache.Clear();}
   try{
    var previousCatalog=force?null:byPath;
    if(!force&&!catalogInstalled){
     var cached=await Task.Run(()=>ModelStartupCache.Read(cachePath,snapshotKey));
     if(IsDisposed||scanner!=source||source.IsCancellationRequested)return;
     // A saved catalog is the current view until an explicit Rescan or a source change.
     if(cached!=null){InstallCatalog(cached,roots,false);if(active)list.Pause(false);return;}
     // A changed root list invalidates membership, not verified per-model visual keys.
     var prior=await Task.Run(()=>ModelStartupCache.Read(cachePath,snapshotKey,true));
     if(IsDisposed||scanner!=source||source.IsCancellationRequested)return;
     if(prior!=null){previousCatalog=prior.ToDictionary(m=>m.Path,StringComparer.OrdinalIgnoreCase);InstallCatalog(prior.Where(m=>roots.Any(r=>BrowserDefaults.Under(m.Path,r))).ToList(),roots,false);catalogInstalled=false;}
    }
    bool incremental=!force&&catalogInstalled&&string.Equals(gameRoot,installedGameRoot,StringComparison.OrdinalIgnoreCase);
    var toScan=incremental?roots.Where(r=>!installedRoots.Contains(r,StringComparer.OrdinalIgnoreCase)).ToArray():roots;
    var retained=incremental?all.Where(m=>roots.Any(r=>BrowserDefaults.Under(m.Path,r))).ToList():new List<ModelEntry>();
    if(incremental&&toScan.Length==0){InstallCatalog(retained,roots,false);await Task.Run(()=>ModelStartupCache.Save(cachePath,snapshotKey,retained));return;}
    var found=await Task.Run(()=>{
     var fresh=ModelCatalog.Scan(toScan,source.Token,gameRoot,previousCatalog,Path.Combine(Application.StartupPath,"Data","Resolved TXDs"));
     return retained.Concat(fresh).GroupBy(m=>m.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.Last()).OrderBy(m=>m.Name,StringComparer.OrdinalIgnoreCase).ThenBy(m=>m.Path,StringComparer.OrdinalIgnoreCase).ToList();
    });
    if(IsDisposed||scanner!=source||source.IsCancellationRequested)return;
    foreach(var m in found)if(!force&&previousCatalog!=null&&previousCatalog.TryGetValue(m.Path,out var previous)&&previous.Category==m.Category&&previous.PlayerPart==m.PlayerPart&&previous.TextureDictionaries.SequenceEqual(m.TextureDictionaries,StringComparer.OrdinalIgnoreCase)&&(previous.SourceTicks>0&&previous.SourceTicks==m.SourceTicks&&previous.SourceSize==m.SourceSize)){m.VisualKey=previous.VisualKey;m.PreferredView=previous.PreferredView;}
    InstallCatalog(found,roots,force);if(active)list.Pause(false);if(pendingProjectPath!=null){pendingProjectPath=null;MessageBox.Show(FindForm(),"This model is no longer indexed. Add its library or rescan.","Projects");}
    await Task.Run(()=>ModelStartupCache.Save(cachePath,snapshotKey,found));
   }catch(OperationCanceledException){if(!IsDisposed&&scanner==source){initialized=false;status.Text="Model scan cancelled.";}}catch(Exception ex){if(!IsDisposed&&scanner==source){initialized=false;status.Text=ex.Message;}}finally{if(scanner==source){scanner=null;if(active&&loader==null)list.Pause(false);ScheduleVisualIndex();}source.Dispose();}
  }
  async void StartVisualIndex(){
   if(IsDisposed||!active||!aiAvailable||!smartPreferred||scanner!=null||visualIndex!=null||visualComplete||all.Count==0||!indexSlotAvailable())return;
   var engine=aiEngine?.Invoke();if(engine==null)return;visualEngine=engine;
   var source=new CancellationTokenSource();visualIndex=source;ScheduleVisualIndex();var catalog=all;var key=SnapshotKey;bool force=forceIndexCheck;forceIndexCheck=false;var snapshot=all.Where(m=>!m.IsLod).ToList();var refresh=Stopwatch.StartNew();
   string phase="";int baseline=0;var elapsed=Stopwatch.StartNew();
   // Cached-index verification is silent; only actual new inference gets a progress bar.
   var report=new Progress<Tuple<string,int,int,int>>(v=>{if(IsDisposed||visualIndex!=source||source.IsCancellationRequested)return;
    if(v.Item1=="Checking saved index"||v.Item2>=v.Item3)return;
    if(phase!=v.Item1){phase=v.Item1;baseline=v.Item2;elapsed.Restart();}
    string rate="";double seconds=elapsed.Elapsed.TotalSeconds;
    if(phase=="Indexing models"&&seconds>2&&v.Item2>baseline){double speed=(v.Item2-baseline)/seconds;rate=speed.ToString("0.0")+"/s · "+TimeSpan.FromSeconds(Math.Max(0,Math.Min(86400,(v.Item3-v.Item2-v.Item4)/Math.Max(.01,speed)))).ToString(@"hh\:mm\:ss")+" left";}
    indexProgress.UpdateProgress(phase,v.Item2,v.Item3,rate+(v.Item4>0?" · "+v.Item4+" unavailable":""));
    indexSummary="";list.Invalidate();
    if(refresh.ElapsedMilliseconds>=15000&&selected==null&&query.Text.Trim().Length>0&&conceptSearch==null&&!filterTimer.Enabled){refresh.Restart();Filter();}
   });
   bool success=false,paused=false;
   try{await Task.Run(()=>{
    var thread=Thread.CurrentThread;var priority=thread.Priority;try{thread.Priority=ThreadPriority.BelowNormal;
     engine.IndexModels(snapshot,source.Token,(p,d,t,f)=>((IProgress<Tuple<string,int,int,int>>)report).Report(Tuple.Create(p,d,t,f)),force,()=>activity.WaitForQuiet(source.Token,350),()=>{
      if(!source.IsCancellationRequested&&ReferenceEquals(all,catalog))ModelStartupCache.Save(cachePath,key,catalog);
     });
    }finally{thread.Priority=priority;}
   },source.Token);success=true;}
   catch(OperationCanceledException){paused=true;}
   catch(Exception ex){if(!IsDisposed&&active)status.Text="Model AI index: "+ex.Message;}
   finally{if(ReferenceEquals(all,catalog)&&catalogInstalled)await Task.Run(()=>ModelStartupCache.Save(cachePath,key,catalog));if(visualIndex==source){visualIndex=null;if(!IsDisposed)indexProgress.StopProgress();}bool canceled=source.IsCancellationRequested;source.Dispose();if(!IsDisposed&&active){if(success&&!canceled&&ReferenceEquals(engine,aiEngine?.Invoke())){visualComplete=true;indexSummary=" · AI index ready";if(query.Text.Trim().Length>0)Filter();}else if(!paused&&!canceled){visualComplete=true;indexSummary=" · AI analysis unavailable; rescan to retry";}ScheduleVisualIndex();}}
  }
  async void Filter(bool forceReload=false,bool preserve=false){
   if(updating||IsDisposed||list.IsSelecting)return;string cat=category.SelectedIndex>0?category.SelectedValue:null,root=rootChoice.SelectedValue,q=query.Text.Trim();filterTimer.Stop();conceptSearch?.Cancel();
   var source=new CancellationTokenSource();conceptSearch=source;var token=source.Token;
   try{
    var candidates=ModelCatalog.Filter(all,"",cat,root,hideLod.Checked);
    if(AssetCollections.Get(data,activeCollection) is AssetCollection collection){var members=new HashSet<string>(collection.Paths(true),StringComparer.OrdinalIgnoreCase);candidates=candidates.Where(x=>members.Contains(x.Path)).ToList();}
    if(favoriteOnly.Checked){var saved=new HashSet<string>(data.FavoriteModels,StringComparer.OrdinalIgnoreCase);candidates=candidates.Where(x=>saved.Contains(x.Path)).ToList();}
    if(materialSeed!=null){
     string texturePath=materialSeed,name=Path.GetFileNameWithoutExtension(texturePath);status.Text="Checking material references: "+name+"…";
     candidates=candidates.Where(m=>ModelMaterialLinks.Possible(m,texturePath)).ToList();
     var progress=new Progress<int>(n=>{if(!IsDisposed&&conceptSearch==source)status.Text="Checking material references: "+n+" / "+candidates.Count;});
     var hits=await Task.Run(()=>{var output=new List<ModelEntry>();int done=0;foreach(var m in candidates){token.ThrowIfCancellationRequested();try{
      string key=m.Path+"|"+m.SourceSize+"|"+m.SourceTicks;var names=materialCache.GetOrAdd(key,_=>DffReader.Read(m.Path,token,ModelRenderData.IsVehicle(m.Category),true,false,true,m.Category=="Skins").Textures);
      if(ModelMaterialLinks.Uses(m,texturePath,names))output.Add(m);
     }catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException||ex is OverflowException){}if(++done%200==0)((IProgress<int>)progress).Report(done);}return output;},token);
     if(IsDisposed||conceptSearch!=source||token.IsCancellationRequested)return;if(query.IsHandleCreated)SendMessage(query.Handle,0x1501,new IntPtr(1),"Models using "+name);SetResults(hits,"Uses "+name,false,preserve);status.Text=hits.Count+" models using "+name;return;
    }
    if(referenceImage!=null){var refPath=referenceImage;var e=aiEngine?.Invoke();if(e==null){referenceImage=null;return;}var hits=await Task.Run(()=>e.ReferenceModels(candidates,refPath,token),token);if(IsDisposed||conceptSearch!=source||token.IsCancellationRequested)return;if(query.IsHandleCreated)SendMessage(query.Handle,0x1501,new IntPtr(1),"Reference: "+Path.GetFileName(refPath));SetResults(hits,"Reference: "+Path.GetFileName(refPath),false,preserve);status.Text=hits.Count+" similar models · "+Path.GetFileName(refPath);return;}
    if(similarSeed!=null){
     var seed=similarSeed;var visualEngine=aiEngine?.Invoke();if(!aiAvailable||visualEngine==null){similarSeed=null;return;}
     var matches=await Task.Run(()=>visualEngine.SimilarModels(candidates,seed,token),token);if(IsDisposed||conceptSearch!=source||token.IsCancellationRequested)return;
     if(matches==null){similarSeed=null;status.Text="This model has not been visually indexed yet.";return;}
     SetResults(matches,"Similar to "+seed.Name,false,preserve);status.Text=matches.Count.ToString("N0")+" similar models · "+seed.Name+" · Clear filters to exit";return;
    }
    if(query.IsHandleCreated)SendMessage(query.Handle,0x1501,new IntPtr(1),data.ModelFilenameOnly?"Search literal filename…":data.AdvancedModels?"Search analyzed descriptions…":smartPreferred?"Search models, e.g. police, furniture…":"Search model or TXD names…");
    if(data.AdvancedModels&&!data.ModelFilenameOnly&&q.Length>0){
     if(!string.IsNullOrEmpty(data.GetAdvancedDigest())&&candidates.Any(m=>AdvancedVision.ModelKey(m)==null)){
      status.Text="Matching saved advanced index…";var snapshot=all;string startupKey=SnapshotKey;
      await Task.Run(()=>{var memo=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);var cache=new ModelFileHashCache(Path.Combine(Application.StartupPath,"Data","advanced-model-hashes.bin"));try{foreach(var m in candidates){token.ThrowIfCancellationRequested();if(AdvancedVision.ModelKey(m)==null)try{m.VisualKey=ModelVisualCache.Fingerprint(m,memo,token,cache);}catch(Exception ex) when(ex is IOException||ex is ArgumentException||ex is UnauthorizedAccessException){}}}finally{cache.Save();}},token);
      if(IsDisposed||conceptSearch!=source||token.IsCancellationRequested)return;
      if(ReferenceEquals(snapshot,all)&&visualIndex==null)await Task.Run(()=>ModelStartupCache.Save(cachePath,startupKey,snapshot));
      if(IsDisposed||conceptSearch!=source||token.IsCancellationRequested)return;
     }
     var hits=candidates.Select(m=>new{Model=m,Description=advanced.Get(data.GetAdvancedDigest(),AdvancedVision.ModelKey(m))}).Select(x=>new{ x.Model,x.Description,Score=AdvancedVisionRanking.Score(x.Description,q)}).Where(x=>x.Score>0).OrderByDescending(x=>x.Score).ToArray();
     var groups=hits.ToDictionary(x=>x.Model.Path,x=>x.Description.Kind,StringComparer.OrdinalIgnoreCase);
     SetResults(hits.Select(x=>x.Model).ToList(),q,forceReload,preserve,groups,true);status.Text=hits.Length+" analyzed matches · Advanced AI · cached descriptions only";return;
    }
    var found=data.ModelFilenameOnly?FilenameSearch.Rank(candidates,x=>x.Path,q).ToList():smartPreferred?ModelSemanticSearch.Rank(candidates,q):ModelCatalog.Filter(candidates,q,null,null,false);
    var engine=aiEngine?.Invoke();
    bool keep=preserve||q==facetQuery;
    SetResults(found,q,forceReload,keep);
    if(!data.ModelFilenameOnly&&q.Length>0&&aiAvailable&&smartPreferred&&engine!=null&&candidates.Count>0){
     var visual=await Task.Run(()=>{var models=engine.RankModels(candidates,q,token,out var groups);return Tuple.Create(models,groups);},token);
     if(IsDisposed||conceptSearch!=source||token.IsCancellationRequested)return;
     SetResults(visual.Item1,q,false,keep,visual.Item2);
    }
   }catch(OperationCanceledException){}catch(Exception ex){if(!IsDisposed&&conceptSearch==source)status.Text="Model search: "+ex.Message;}finally{if(conceptSearch==source)conceptSearch=null;source.Dispose();}
  }
  void SetResults(List<ModelEntry> found,string q,bool forceReload,bool preserve=false,Dictionary<string,string> groups=null,bool advancedOnly=false){
   updating=true;try{ranked=found;if(facetQuery!=q){facetQuery=q;facets.ClearChecks();}semanticFacets=groups??new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    facetCounts=advancedOnly?new Dictionary<string,int>(StringComparer.Ordinal):ranked.GroupBy(x=>x.Category).ToDictionary(x=>x.Key,x=>x.Count());
    var groupsByMeaning=ranked.Where(x=>semanticFacets.ContainsKey(x.Path)).GroupBy(x=>semanticFacets[x.Path]).ToArray();if(groupsByMeaning.Length>1)foreach(var group in groupsByMeaning.OrderByDescending(g=>g.Count()).Take(advancedOnly?12:int.MaxValue))if(!string.IsNullOrEmpty(group.Key))facetCounts["semantic:"+group.Key]=group.Count();
    facets.SetValues(q.Length>0?facetCounts.OrderByDescending(x=>x.Key.StartsWith("semantic:")).ThenByDescending(x=>x.Value).ThenBy(x=>x.Key).Select(x=>x.Key):new string[0]);
    arrangeFacets?.Invoke();
   }finally{updating=false;}ApplyFacets(forceReload,preserve);
  }
  void ApplyFacets(bool forceReload=false,bool preserve=false){
   updating=true;try{var checks=new HashSet<string>(facets.CheckedValues,StringComparer.Ordinal);var categories=checks.Where(x=>!x.StartsWith("semantic:")).ToArray();var meanings=checks.Where(x=>x.StartsWith("semantic:")).ToArray();
    var filtered=checks.Count==0?ranked:ranked.Where(x=>(categories.Length==0||categories.Contains(x.Category))&&(meanings.Length==0||semanticFacets.TryGetValue(x.Path,out var label)&&meanings.Contains("semantic:"+label))).ToList();
    list.SetItems(filtered,preserve);
    if(pendingProjectPath!=null){int i=filtered.FindIndex(m=>string.Equals(m.Path,pendingProjectPath,StringComparison.OrdinalIgnoreCase));if(i>=0){pendingProjectPath=null;list.SelectedIndex=i;}}
    if(list.SelectedValue==null){if(!preserve)list.ResetScroll();SelectModel(null);}
    else if(forceReload||selected==null||!string.Equals(selected.Path,list.SelectedValue,StringComparison.OrdinalIgnoreCase))SelectModel(byPath[list.SelectedValue]);
    remove.Enabled=rootChoice.SelectedValue!=null;status.Text=scanner!=null&&filtered.Count==0?"Opening model catalog…":filtered.Count.ToString("N0")+" models · "+all.Count.ToString("N0")+" catalogued"+(all.Count==0?" · Add a folder containing models.":indexSummary);
   }finally{updating=false;}
  }
  async void SelectModel(ModelEntry entry){
   if(entry==selected&&entry!=null&&(loader==null||!loader.IsCancellationRequested))return;
   exitShading?.Invoke();loader?.Cancel();originalPreview=null;shaderOverrides.Clear();selected=entry;selectedClothingTxd=entry?.TxdPath;loadedModel=null;UpdateVariants();previewMaterialNames=new string[0];textures.SetValues(previewMaterialNames);SetButtons();preview.SetModel(null,entry==null?"Select a DFF model":"Loading model…");info.Text=entry==null?"":entry.Name+" · "+entry.Category;if(entry==null){if(active)list.Pause(false);return;}
   var source=new CancellationTokenSource();loader=source;bool acquired=false;
   try{await previewSlot.WaitAsync(source.Token);acquired=true;var loaded=await Task.Run(()=>{var m=DffReader.Read(entry.Path,source.Token,ModelRenderData.IsVehicle(entry.Category),false,true,false,entry.Category=="Skins");int extra=m.Extras.FirstOrDefault();var visible=m.Variant(extra);var geometry=ModelRenderData.Build(visible,entry.Category,120000,source.Token,entry.PlayerPart,entry.Name);int maps=ModelTextureLoader.Load(geometry,entry,source.Token,2048);return Tuple.Create(m,visible,geometry,extra,maps);});if(IsDisposed||loader!=source||source.IsCancellationRequested)return;
    loadedModel=loaded.Item1;selectedExtra=loaded.Item4;UpdateVariants();Present(loaded.Item2,loaded.Item3,loaded.Item5,false);
   }catch(OperationCanceledException){}catch(Exception ex){if(!IsDisposed&&loader==source)preview.SetModel(null,ex.Message);}finally{if(acquired)previewSlot.Release();if(loader==source){loader=null;if(active)list.Pause(false);}source.Dispose();}
  }
  void UpdateVariants(){
   variantMenu.Close();foreach(var item in variantMenu.Items.Cast<ToolStripItem>().ToArray()){variantMenu.Items.Remove(item);item.Dispose();}
   var extras=loadedModel?.Extras??new int[0];bool clothing=loadedModel!=null&&selected?.PlayerPart==true;bool show=extras.Length>0||clothing;
   if(variants.Parent is TableLayoutPanel panel)panel.ColumnStyles[1].Width=show?115:0;
   variants.Visible=show;variants.Enabled=show;if(!show)return;if(clothing){variants.Text="Texture ▾";if(selected.TextureDictionaries.Length==0){variantMenu.Items.Add(new ToolStripMenuItem("No associated clothing TXD"){Enabled=false});return;}foreach(var path in selected.TextureDictionaries){var txd=path;var item=new ToolStripMenuItem(Path.GetFileNameWithoutExtension(txd)){Checked=string.Equals(txd,selectedClothingTxd,StringComparison.OrdinalIgnoreCase)};item.Click+=(o,e)=>ChangeVariant(selectedExtra,txd);variantMenu.Items.Add(item);}return;}variants.Text=selectedExtra==0?"No extra ▾":"Extra "+selectedExtra+" ▾";
   var options=loadedModel.Meshes.Any(m=>m.Extra==0)?new[]{0}.Concat(extras):extras.AsEnumerable();
   foreach(int value in options){int extra=value;var item=new ToolStripMenuItem(extra==0?"No extra":"Extra "+extra){Checked=extra==selectedExtra};item.Click+=(o,e)=>ChangeVariant(extra);variantMenu.Items.Add(item);}
  }
  async void ChangeVariant(int extra,string clothingTxd=null){
   var full=loadedModel;var entry=selected;if(full==null||entry==null||selectedExtra==extra&&clothingTxd==null)return;loader?.Cancel();var source=new CancellationTokenSource();loader=source;bool acquired=false;
   try{await previewSlot.WaitAsync(source.Token);acquired=true;var loaded=await Task.Run(()=>{var visible=full.Variant(extra);var geometry=ModelRenderData.Build(visible,entry.Category,120000,source.Token,entry.PlayerPart,entry.Name);int count=ModelTextureLoader.Load(geometry,entry,source.Token,2048,clothingTxd);return Tuple.Create(visible,geometry,count);});if(IsDisposed||loader!=source||source.IsCancellationRequested)return;selectedExtra=extra;if(clothingTxd!=null)selectedClothingTxd=clothingTxd;UpdateVariants();Present(loaded.Item1,loaded.Item2,loaded.Item3,true);}
   catch(OperationCanceledException){}catch(Exception ex){if(!IsDisposed&&loader==source)status.Text="Variant unavailable: "+ex.Message;}finally{if(acquired)previewSlot.Release();if(loader==source){loader=null;if(active)list.Pause(false);}source.Dispose();}
  }
  void Present(ModelData model,ModelRenderData geometry,int textureCount,bool preserveView){
   geometry.Angle=ModelAngleSelector.IndexedView(geometry,selected.PreferredView);originalPreview=geometry;preview.SetModel(shaderOverrides.Apply(geometry),null,preserveView);info.Text=selected.Name+"  ·  "+model.Vertices.ToString("N0")+" vertices  ·  "+model.Triangles.ToString("N0")+" triangles\n"+(preview.Reduced?"Reduced geometry · ":"")+textureCount+"/"+geometry.TextureNames.Length+" textures resolved"+(string.IsNullOrEmpty(selectedClothingTxd)?"":" · "+Path.GetFileName(selectedClothingTxd));previewMaterialNames=geometry.TextureNames; textures.SetValues(previewMaterialNames);
  }
  void InspectModelTags(){var m=selected;var engine=aiEngine?.Invoke();if(m==null)return;AiAssetInfo.Open(FindForm(),m.Name,engine!=null?(Func<string[]>)(()=>engine.InspectTags(null,m,CancellationToken.None)):null,null,null);}
  internal event Action<string> ProjectAdded;
  void AddToCollection(){ProjectAdded?.Invoke(CollectionDialog.Open(FindForm(),data,true,activeCollection,list.SelectedPaths.ToArray(),save,true));Filter(false,true);}
  void OpenCollections(){ProjectsRequested?.Invoke();}
  internal async Task<ModelEntry[]> ReadProjectCatalog(){
   var current=all.ToArray();string key=string.Join("|",Roots())+"|"+(data.LastGtaRoot??"")+"|catalog11";
   if(current.Length>0)return current;
   var cached=await Task.Run(()=>ModelStartupCache.Read(cachePath,key,true));return cached?.ToArray()??new ModelEntry[0];
  }
  internal void RevealProjectModel(string path){
   pendingProjectPath=path;ClearFiltersCore(false);SetFolderScope(Roots().FirstOrDefault(r=>BrowserDefaults.Under(path,r)));FolderSelectionChanged?.Invoke(sharedRoot);
   updating=true;try{hideLod.Checked=false;}finally{updating=false;}Filter(false,false);
   if(pendingProjectPath!=null&&scanner==null){pendingProjectPath=null;MessageBox.Show(FindForm(),"This model is no longer indexed. Add its library or rescan.","Projects");}
  }
  bool collisionBusy;
  async void CopyCollision(){
   var chosen=selected;if(chosen==null||collisionBusy)return;collisionBusy=true;collision.Enabled=false;status.Text="Finding collision for "+chosen.Name+"…";
   try{
    string gta=data.LastGtaRoot;var roots=Roots().ToArray();
    var cacheRoot=roots.FirstOrDefault(r=>chosen.Path.StartsWith(r.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&ArchiveBrowseCache.Source(r)!=null);
    string mounted=cacheRoot==null?null:ArchiveBrowseCache.Source(cacheRoot);
    if(mounted!=null&&Directory.Exists(mounted))gta=mounted;
    else if(mounted!=null&&File.Exists(mounted))roots=roots.Concat(new[]{Path.GetDirectoryName(mounted)}).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    if(string.IsNullOrEmpty(gta))gta=GtaImport.DetectRoot(null);
    var matches=await Task.Run(()=>CollisionArchive.Find(chosen.Path,gta,roots,CancellationToken.None));if(IsDisposed)return;
    if(matches.Count==0){status.Text="No collision found for "+chosen.Name+".";return;}
    CollisionRecord item=matches[0];
    if(matches.Count>1){using(var dlg=new Form{Text="Choose matching collision",Size=new Size(620,300),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Panel,ForeColor=Theme.Text}){var listbox=new ListBox{Dock=DockStyle.Fill};foreach(var r in matches)listbox.Items.Add(r.Label+" · "+r.Path);listbox.SelectedIndex=0;var ok=Button("Use selected",()=>dlg.DialogResult=DialogResult.OK);ok.Dock=DockStyle.Bottom;dlg.Controls.Add(listbox);dlg.Controls.Add(ok);if(dlg.ShowDialog(FindForm())!=DialogResult.OK)return;item=matches[listbox.SelectedIndex];}}
    string folder=Path.Combine(Application.StartupPath,"Data","Clipboard packages",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
    string target=Path.Combine(folder,chosen.Name+".col");
    await Task.Run(()=>CollisionArchive.Copy(item,target,CancellationToken.None));
    if(IsDisposed)return;var files=new StringCollection();files.Add(target);Clipboard.SetFileDropList(files);PruneClipboardPackages(folder);
    status.Text=Path.GetFileName(target)+" copied · ready to paste.";
   }catch(Exception ex){if(!IsDisposed)MessageBox.Show(FindForm(),ex.Message,"Copy collision");}
   finally{collisionBusy=false;if(!IsDisposed)collision.Enabled=selected!=null;}
  }
  void OpenAdvanced()=>AdvancedRequested?.Invoke();
  internal void RefreshSearchMode(){if(active)Filter(false,true);}
  internal VisionTarget[] AdvancedSelected()=>list.SelectedPaths.Where(byPath.ContainsKey).Select(p=>advanced.Target(byPath[p])).ToArray();
  internal VisionTarget[] AdvancedVisible()=>list.CurrentItems.Select(advanced.Target).ToArray();
  internal void OpenAdvancedDialog(VisionTarget[] chosen=null,VisionTarget[] visible=null){if(scanner!=null){MessageBox.Show(FindForm(),"Wait for the model scan to finish.");return;}AdvancedVisionDialog.Open(FindForm(),advanced,data,true,chosen??AdvancedSelected(),()=>visible??AdvancedVisible(),()=>all.Select(advanced.Target).ToArray(),save);Filter(false,true);}
  void ToggleFavorites(){var paths=list.SelectedPaths.ToArray();if(paths.Length==0)return;bool remove=paths.All(x=>data.FavoriteModels.Contains(x,StringComparer.OrdinalIgnoreCase));foreach(string path in paths){data.FavoriteModels.RemoveAll(x=>string.Equals(path,x,StringComparison.OrdinalIgnoreCase));if(!remove)data.FavoriteModels.Add(path);}save();if(favoriteOnly.Checked)Filter(false,true);status.Text=(remove?"Removed from favorites: ":"Added to favorites: ")+paths.Length;}
  void ChooseReference(){if(!aiAvailable||aiEngine?.Invoke()==null){MessageBox.Show(FindForm(),"Enable an installed AI engine first.","Reference image");return;}using(var dialog=new OpenFileDialog{Title="Choose a reference image",Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.tif;*.tiff",CheckFileExists=true}){if(dialog.ShowDialog(FindForm())!=DialogResult.OK)return;updating=true;try{query.Clear();similarSeed=null;materialSeed=null;data.ModelFilenameOnly=false;filenameButton.BackColor=Theme.Panel;referenceImage=dialog.FileName;facets.ClearChecks();}finally{updating=false;}Filter(false,false);}}
  void TeachSearch(){
   var entry=selected;var engine=aiEngine?.Invoke();if(entry==null||engine==null){MessageBox.Show(FindForm(),"Select a model and enable AI first.","Teach model search");return;}
   using(var dialog=new Form{Text="Teach model search",StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(390,146),MinimizeBox=false,MaximizeBox=false,BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Normal}){
    var label=new Label{Text="Search phrase for "+entry.Name,Dock=DockStyle.Top,Height=34,Padding=new Padding(8,6,0,0),AutoEllipsis=true};var input=new TextBox{Text=query.Text,BackColor=Theme.Control,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle};input.SetBounds(10,40,370,28);
    void SaveVote(bool relevant){try{if(!engine.TeachModel(entry,input.Text,relevant)){MessageBox.Show(dialog,"Wait for this model to be visually indexed, and enter a search phrase.");return;}dialog.Close();if(query.Text.Trim().Length>0)Filter(false,true);}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}}
    var positive=Button("Relevant",()=>SaveVote(true));var negative=Button("Not relevant",()=>SaveVote(false));positive.Dock=negative.Dock=DockStyle.None;positive.SetBounds(10,87,180,40);negative.SetBounds(200,87,180,40);dialog.Controls.Add(label);dialog.Controls.Add(input);dialog.Controls.Add(positive);dialog.Controls.Add(negative);dialog.ShowDialog(FindForm());
   }
  }
  void SetButtons(){open.Enabled=copy.Enabled=selected!=null;collision.Enabled=selected!=null&&!collisionBusy;openTextures.Enabled=selected?.TextureFolder!=null;openTxd.Enabled=selected?.TxdPath!=null;}
  void OpenTexture(string name){if(selected==null||name==null)return;try{var match=ModelMaterialLinks.Resolve(selected,name,selected.PlayerPart?selectedClothingTxd:null);if(match!=null)OpenLocation(match);else if(selected.TextureFolder!=null)OpenFolder(selected.TextureFolder);}catch(Exception ex){MessageBox.Show(ex.Message);}}
  async void CopyPackages(){
   var chosen=list.SelectedPaths.Where(byPath.ContainsKey).Select(p=>byPath[p]).ToArray();if(chosen.Length==0)return;
   if(chosen.Length>50&&MessageBox.Show(FindForm(),"Copy "+chosen.Length+" models and their associated files?","Copy models",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   string folder=Path.Combine(Application.StartupPath,"Data","Clipboard packages",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
   status.Text="Preparing "+chosen.Length+" model package(s)…";try{var report=await Task.Run(()=>ModelPackageCopy.Copy(chosen,folder,CancellationToken.None));if(IsDisposed)return;var files=new StringCollection();foreach(var dir in Directory.GetDirectories(folder)){if(chosen.Length==1)files.AddRange(Directory.GetFileSystemEntries(dir));else files.Add(dir);}if(files.Count==0){status.Text="Nothing copied.";return;}Clipboard.SetFileDropList(files);PruneClipboardPackages(folder);status.Text=report.Models+" model(s) · "+report.Txds+" TXDs · "+report.Missing+" missing · "+report.Conflicts+" conflicts · ready to paste";if(report.Missing>0||report.Conflicts>0||report.Errors.Count>0)MessageBox.Show(FindForm(),status.Text+"\n"+string.Join("\n",report.Errors.Take(5)),"Copy models with textures");}catch(Exception ex){if(!IsDisposed)MessageBox.Show(FindForm(),ex.Message,"Copy models with textures");}

  }
  static void PruneClipboardPackages(string current){try{var parent=Directory.GetParent(current).FullName;foreach(var dir in Directory.EnumerateDirectories(parent)){if(dir==current||!Guid.TryParseExact(Path.GetFileName(dir),"N",out _))continue;if(Directory.GetLastWriteTimeUtc(dir)<DateTime.UtcNow.AddDays(-7))try{Directory.Delete(dir,true);}catch(IOException){}catch(UnauthorizedAccessException){}}}catch(IOException){}catch(UnauthorizedAccessException){}}
  void Copy(){var paths=ArchiveIO.MaterializeMany(list.SelectedPaths);if(paths.Length==0)return;try{var files=new StringCollection();files.AddRange(paths);Clipboard.SetFileDropList(files);status.Text=paths.Length+" DFF file(s) copied to clipboard.";}catch(Exception ex){MessageBox.Show(ex.Message);}}
  static void OpenLocation(string path){if(ArchiveIO.Exists(path))try{Process.Start("explorer.exe","/select,\""+ArchiveIO.SourcePath(path)+"\"");}catch(Exception ex){MessageBox.Show(ex.Message);}}
  static void OpenFolder(string path){if(Directory.Exists(path))try{Process.Start("explorer.exe","\""+path+"\"");}catch(Exception ex){MessageBox.Show(ex.Message);}}
  protected override void Dispose(bool disposing){if(disposing){Cancel();shaderOverrides.Dispose();visualTimer.Dispose();filterTimer.Dispose();variantMenu.Dispose();modelMenu.Dispose();}base.Dispose(disposing);}
 }
}
