using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 sealed class MainForm:Form {
  [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wp,string lp);
  readonly Store store; LibraryData data;
  readonly AssetGrid grid;
  readonly ModelWorkspace modelWorkspace;readonly ProjectWorkspace projectWorkspace;Action showProjectWorkspace;bool favoritesWorkspace,folderScopeInitialized;
  CancellationTokenSource searchToken;
  readonly TextBox search=new TextBox();
  Button filenameModeButton;
  AdvancedVision advanced;string activeCollection;Button collectionsButton;readonly ModernToggle favoriteOnly=new ModernToggle{Text="Favorites only"};string referenceImage;HashSet<string> materialNames;
  readonly ModernList folders=new ModernList{FolderLabels=true,AllowNoSelection=true};
  readonly ModernList sizes=new ModernList{Multiple=true}, formats=new ModernList{Multiple=true};
  readonly ModernList alpha=new ModernList();
  readonly ModernButton seamless=new ModernButton{Text="Seamless",ShowFocusRing=false,BackColor=Theme.Control,ForeColor=Theme.Text};
  bool seamlessOnly; CancellationTokenSource seamlessToken;
  readonly ContextMenuStrip folderMenu=new ContextMenuStrip{ShowImageMargin=false,ShowCheckMargin=false,BackColor=Theme.Panel,ForeColor=Theme.Text};
  Control folderAnchor; int folderClosedAt; bool folderTriggerClosed;
  readonly FacetBar resultFilters=new FacetBar();
  ResultFacets resultFacets;
  List<Asset> facetBase=new List<Asset>();
  string facetContext;
  readonly ModernToggle duplicates=new ModernToggle(),hideLod=new ModernToggle(),hideRadar=new ModernToggle(),broadResults=new ModernToggle();
  readonly Label count=new Label(),status=new Label(),detail=new Label();
  readonly Label cacheLabel=new Label{Text="Cache: …",ForeColor=Theme.Muted,TextAlign=ContentAlignment.MiddleRight,Dock=DockStyle.Fill,Cursor=Cursors.Hand,AutoEllipsis=true};
  readonly TimerAlias cacheTimer=new TimerAlias{Interval=120000};bool measuringCache,cacheDialogOpen;CacheUsage cacheUsage;
  readonly PixelPreview preview=new PixelPreview();readonly ComboBox previewChannel=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
  string previewKey;
  int previewGeneration;
  bool previewLoaded;
  readonly SemaphoreSlim previewSlots=new SemaphoreSlim(2);
  readonly Button add,remove,refresh,cancel,copy,open,allLibraries,smartButton;
  bool copyingToFolder;
  SmartSearch smart; CancellationTokenSource aiToken; bool aiBusy,smartMode,aiClosing,aiDownloading,aiRestart,manualAnalysis; volatile int searchGeneration; string similarHash; string queuedAnalysis,queuedScope;
  readonly RowStyle libraryRows;
  AltMenuFilter altFilter;
  HoverWheelRouter wheelRouter;ModelInputActivity modelInput;
  readonly ProgressBar progress=new ProgressBar();
  readonly TimerAlias debounce=new TimerAlias();
  readonly TimerAlias batchTimer=new TimerAlias{Interval=1000};
  readonly TimerAlias discoveryTimer=new TimerAlias{Interval=180};
  readonly ConcurrentQueue<List<Asset>> discovered=new ConcurrentQueue<List<Asset>>();
  Dictionary<string,int> discoveryIndices;
  readonly ConcurrentQueue<Asset> completed=new ConcurrentQueue<Asset>();
  readonly ConcurrentQueue<string> errors=new ConcurrentQueue<string>();
  Dictionary<string,int> indices;
  int resultCount, errorCount, pendingTotal;
  double discoverySeconds;
  Stopwatch analysisClock;
  CancellationTokenSource scanToken; bool scanning,updating,closing,gtaExtracting;
  bool windowPlacementReady,aiResumeDeferred,startupLoading=true,textureWorkspaceActive=true,textureAiAttempted;
  Action showTextureWorkspace;
  public MainForm(Store s){
   folderMenu.Closing+=(o,e)=>{if(e.CloseReason==ToolStripDropDownCloseReason.AppClicked&&folderAnchor!=null&&folderAnchor.RectangleToScreen(folderAnchor.ClientRectangle).Contains(Cursor.Position)){folderTriggerClosed=true;folderClosedAt=Environment.TickCount;}};
   store=s;data=new LibraryData();advanced=new AdvancedVision(store.Root);
   Text="GTA Asset Browser  —  v1.0";try{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(Exception ex) when(ex is ArgumentException||ex is IOException||ex is System.ComponentModel.Win32Exception){}MinimumSize=new Size(940,600);Size=BrowserDefaults.DefaultWindowSize;StartPosition=FormStartPosition.CenterScreen;
   BackColor=Theme.Bg;ForeColor=Theme.Text;Font=Theme.Normal;AutoScaleMode=AutoScaleMode.Dpi;
   // Explicit toolbar geometry: no nested auto-sized table rows can hide buttons.
   var top=new Panel{BackColor=Theme.Panel};
   var brand=new Label{Text="GTA Asset Browser",Font=Theme.Heading,ForeColor=Theme.Text,AutoSize=true};
   var version=new Label{Text="v1.0 RC14 · By Thor",ForeColor=Theme.Muted,AutoSize=true};
   var settings=Button("Settings",Settings);
   var workspaceButton=Button("Textures ▾",()=>{});var workspaceMenu=new ContextMenuStrip();bool modelsActive=false,projectsActive=false;
   modelWorkspace=new ModelWorkspace(data,Save,advanced,()=>{var engine=smart;return engine!=null&&smartMode&&engine.Installed?engine:null;},()=>!startupLoading&&!scanning&&!gtaExtracting&&!aiBusy){Visible=false};
   projectWorkspace=new ProjectWorkspace(data,store,Save,modelWorkspace.ReadProjectCatalog){Visible=false};modelWorkspace.ProjectAdded+=projectWorkspace.RememberProject;
   smartButton=Button("AI enabled",ToggleSmart);
   search.Dock=DockStyle.None;search.BackColor=Theme.Control;search.ForeColor=Theme.Text;search.BorderStyle=BorderStyle.None;search.Font=new Font("Segoe UI",12);
   search.TextChanged+=(o,e)=>{if(!updating){referenceImage=null;materialNames=null;}similarHash=null;UpdateSmartControls();Schedule();};search.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Enter){debounce.Stop();Filter();}};
   var searchPanel=new Panel{BackColor=Theme.Control};searchPanel.Controls.Add(search);
   var literalButton=filenameModeButton=Button("By filename",()=>{});literalButton.Dock=DockStyle.None;((ModernButton)literalButton).ShowFocusRing=false;literalButton.BackColor=data.TextureFilenameOnly?Theme.Selected:Theme.Panel;literalButton.Click+=(o,e)=>{data.TextureFilenameOnly=!data.TextureFilenameOnly;literalButton.BackColor=data.TextureFilenameOnly?Theme.Selected:Theme.Panel;similarHash=null;referenceImage=null;materialNames=null;UpdateSmartControls();Filter();};searchPanel.Controls.Add(literalButton);
   searchPanel.Resize+=(o,e)=>{search.SetBounds(12,Math.Max(3,(searchPanel.Height-search.PreferredHeight)/2),Math.Max(1,searchPanel.Width-137),search.PreferredHeight);literalButton.SetBounds(Math.Max(0,searchPanel.Width-118),2,114,Math.Max(24,searchPanel.Height-4));};
   add=Button("+ Add folder ▾",()=>ShowFolderMenu(add,false));add.BackColor=Theme.Accent;add.ForeColor=Theme.Bg;
   refresh=Button("Rescan",StartScan);cancel=Button("Cancel",()=>{if(scanning)scanToken?.Cancel();else if(aiBusy&&!aiDownloading){aiRestart=false;aiToken?.Cancel();}});cancel.Enabled=false;
   var clear=Button("Clear filters",ClearFilters);
   foreach(var c in new Control[]{brand,version,workspaceButton,smartButton,settings,searchPanel,refresh,cancel,clear}){c.Dock=DockStyle.None;top.Controls.Add(c);}
   Action toolbarLayout=()=>{
    int w=top.ClientSize.Width;if(w<=0)return;double scale=ToolbarGeometry.Scale(w,DeviceDpi);Func<int,int> px=v=>(int)Math.Round(v*scale);
    brand.Location=new Point(px(18),px(13));version.Location=new Point(brand.Right+px(14),px(21));
    workspaceButton.SetBounds(version.Right+px(18),px(12),px(132),px(32));
    settings.SetBounds(w-px(114),px(12),px(96),px(32));
    smartButton.SetBounds(w-px(278),px(12),px(156),px(32));
    var controls=new Control[]{searchPanel,refresh,cancel,clear};var bounds=ToolbarGeometry.Calculate(w,DeviceDpi);
    for(int i=0;i<controls.Length;i++){var r=bounds[i];controls[i].SetBounds(r.X,r.Y,r.Width,r.Height);}
   };
   top.Resize+=(o,e)=>toolbarLayout();
   var footer=new TableLayoutPanel{Dock=DockStyle.Bottom,Height=42,ColumnCount=4,BackColor=Theme.Panel,Padding=new Padding(9,4,9,4)};
   footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,175));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,140));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,130));
   status.Dock=DockStyle.Fill;status.AutoEllipsis=true;status.TextAlign=ContentAlignment.MiddleLeft;status.ForeColor=Theme.Muted;footer.Controls.Add(status,0,0);
   progress.Dock=DockStyle.Fill;progress.Visible=false;progress.Style=ProgressBarStyle.Marquee;footer.Controls.Add(progress,1,0);
   count.Dock=DockStyle.Fill;count.TextAlign=ContentAlignment.MiddleRight;footer.Controls.Add(count,2,0);footer.Controls.Add(cacheLabel,3,0);cacheLabel.Click+=(o,e)=>ManageCache();modelWorkspace.CacheRequested+=ManageCache;
   var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,BackColor=Theme.Bg,Margin=Padding.Empty};
   body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,225));body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,245));
   var left=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Theme.Panel,ColumnCount=1,RowCount=23,Padding=new Padding(12),Margin=new Padding(0,0,1,0),AutoScroll=true};
   foreach(int h in new[]{26,34,34,80,34,34,34,34,34,26,140,26,58,26,75,26,33,33,33,33,33,26,34})left.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   libraryRows=left.RowStyles[3];
   left.Controls.Add(Header("Folders"),0,0);
   allLibraries=Button("All folders",()=>{if(folders.SelectedIndex>=0)folders.SelectedIndex=-1;else Filter();});left.Controls.Add(allLibraries,0,1);left.Controls.Add(add,0,2);
   folders.Dock=DockStyle.Fill;folders.Changed+=()=>{if(!updating){folderScopeInitialized=true;modelWorkspace.SetFolderScope(folders.SelectedValue);Filter();}};left.Controls.Add(folders,0,3);
   remove=Button("Remove folders",RemoveFolder);left.Controls.Add(remove,0,4);
   left.Controls.Add(Header("Resolution"),0,9);sizes.Dock=DockStyle.Fill;sizes.Changed+=Schedule;left.Controls.Add(sizes,0,10);
   left.Controls.Add(Header("File type"),0,11);formats.Dock=DockStyle.Fill;formats.Changed+=Schedule;left.Controls.Add(formats,0,12);
   left.Controls.Add(Header("Transparency"),0,13);alpha.Dock=DockStyle.Fill;alpha.SetValues(new[]{"All textures","Transparent pixels","Opaque"});alpha.SelectedIndex=0;alpha.Changed+=Schedule;left.Controls.Add(alpha,0,14);
   left.RowStyles[15].Height=0;left.RowStyles[16].Height=0;
   duplicates.Text="Hide identical files";duplicates.Dock=DockStyle.Fill;duplicates.Changed+=Schedule;var visibility=(ModernButton)Button("Visibility ▾",()=>{});left.Controls.Add(visibility,0,17);
   hideLod.Text="Hide LOD textures";hideLod.Dock=DockStyle.Fill;hideLod.Changed+=AiVisibilityChanged;left.RowStyles[18].Height=0;
   hideRadar.Text="Hide radar textures";hideRadar.Dock=DockStyle.Fill;hideRadar.Changed+=AiVisibilityChanged;left.RowStyles[19].Height=0;VisibilityDropdown.Attach(visibility,duplicates,hideLod,hideRadar);
   broadResults.Text="Broader search results";broadResults.Dock=DockStyle.Fill;broadResults.Changed+=Schedule;left.Controls.Add(broadResults,0,20);
   left.Controls.Add(Header("Thumbnail size"),0,21);
   var zoom=new ModernSlider{Minimum=96,Maximum=248,Value=Math.Max(96,Math.Min(248,data.TileSize)),Dock=DockStyle.Fill};left.Controls.Add(zoom,0,22);
   grid=new AssetGrid(store){Dock=DockStyle.Fill,Margin=Padding.Empty,Tile=zoom.Value};zoom.Changed+=()=>{data.TileSize=zoom.Value;grid.Tile=zoom.Value;grid.LayoutGrid();};
   favoriteOnly.Dock=DockStyle.Fill;favoriteOnly.Changed+=Schedule;left.Controls.Add(Button("Favorites",()=>{favoritesWorkspace=true;showProjectWorkspace?.Invoke();}),0,5);left.Controls.Add(Button("Search by image…",ChooseReference),0,7);left.RowStyles[8].Height=0;collectionsButton=Button("Projects…",OpenCollections);left.Controls.Add(collectionsButton,0,6);body.Controls.Add(left,0,0);
   var gridHost=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Theme.Bg};
   resultFilters.Dock=DockStyle.None;resultFilters.Visible=false;grid.Dock=DockStyle.None;
   resultFilters.LabelFormatter=x=>x+" ("+(resultFacets?.Count(x)??0)+")";
   resultFilters.Changed+=()=>{if(!updating)ApplyResultFacets(true);};
   seamless.Click+=(o,e)=>{SetSeamless(!seamlessOnly);ApplyResultFacets(false);};gridHost.Controls.Add(grid);gridHost.Controls.Add(resultFilters);gridHost.Controls.Add(seamless);body.Controls.Add(gridHost,1,0);
   bool gridLayoutActive=false;
   Action gridLayout=()=>{if(gridLayoutActive)return;gridLayoutActive=true;try{
    int w=gridHost.ClientSize.Width,h=gridHost.ClientSize.Height;resultFilters.Compact=WindowState!=FormWindowState.Maximized&&w<760*ToolbarGeometry.Scale(ClientSize.Width,DeviceDpi);int chipWidth=104;seamless.SetBounds(Math.Max(0,w-chipWidth-6),7,chipWidth,27);resultFilters.SetBounds(0,0,Math.Max(1,w-chipWidth-12),resultFilters.Height);
    int band=Math.Max(41,resultFilters.Visible?resultFilters.Height:0);
    grid.SetBounds(0,band,w,Math.Max(1,h-band));
   }finally{gridLayoutActive=false;}};
   gridHost.Resize+=(o,e)=>gridLayout();resultFilters.SizeChanged+=(o,e)=>gridLayout();resultFilters.VisibleChanged+=(o,e)=>gridLayout();gridLayout();
   var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,BackColor=Theme.Panel,Padding=new Padding(14),Margin=new Padding(1,0,0,0)};
   right.RowStyles.Add(new RowStyle(SizeType.Absolute,28));right.RowStyles.Add(new RowStyle(SizeType.Absolute,30));right.RowStyles.Add(new RowStyle(SizeType.Absolute,218));right.RowStyles.Add(new RowStyle(SizeType.Absolute,150));right.RowStyles.Add(new RowStyle(SizeType.Absolute,36));right.RowStyles.Add(new RowStyle(SizeType.Absolute,36));right.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   var head=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));head.Controls.Add(Header("Preview"),0,0);var tile=Button("Tile preview",()=>{});tile.Click+=(o,e)=>{preview.Repeat=preview.Repeat==1?3:1;tile.BackColor=preview.Repeat==1?Theme.Control:Theme.Selected;};head.Controls.Add(tile,1,0);right.Controls.Add(head,0,0);
   previewChannel.Items.AddRange(new object[]{"RGBA","RGB","Alpha mask","Red","Green","Blue"});previewChannel.SelectedIndex=0;previewChannel.SelectedIndexChanged+=(o,e)=>{previewKey=null;UpdateSelection();};right.Controls.Add(previewChannel,0,1);
   preview.BackColor=Theme.Bg;preview.Dock=DockStyle.Fill;right.Controls.Add(preview,0,2);
   detail.Dock=DockStyle.Fill;detail.AutoEllipsis=true;detail.ForeColor=Theme.Muted;detail.Text="Select a texture.";right.Controls.Add(detail,0,3);
   copy=Button("Copy files",Copy);open=Button("Open file location",OpenLocation);right.Controls.Add(copy,0,4);right.Controls.Add(open,0,5);
   var note=new Label{Dock=DockStyle.Top,AutoSize=false,Height=82,ForeColor=Theme.Muted,Text="Double-click a texture to preview."};right.Controls.Add(note,0,6);body.Controls.Add(right,2,0);
   // Exact root bounds keep header, content and status bar in separate bands.
   foreach(var c in new Control[]{top,body,modelWorkspace,projectWorkspace,footer}){c.Dock=DockStyle.None;Controls.Add(c);}
   Action frameLayout=()=>{int w=ClientSize.Width,h=ClientSize.Height;int header=(modelsActive||projectsActive)?(int)Math.Round(56*ToolbarGeometry.Scale(w,DeviceDpi)):ToolbarGeometry.HeaderHeight(w,DeviceDpi),foot=(int)Math.Round(42*ToolbarGeometry.Scale(w,DeviceDpi));double ui=ToolbarGeometry.Scale(w,DeviceDpi);bool compact=w<1150*ui;body.ColumnStyles[0].Width=(float)((compact?205:225)*ui);body.ColumnStyles[2].Width=(float)((compact?210:245)*ui);bool shortWindow=h-header-foot<570*ui;right.RowStyles[2].Height=(float)((shortWindow?148:218)*ui);right.RowStyles[3].Height=(float)((shortWindow?112:150)*ui);top.SetBounds(0,0,w,header);body.SetBounds(0,header,w,Math.Max(1,h-header-foot));modelWorkspace.SetBounds(0,header,w,Math.Max(1,h-header-(modelsActive?0:foot)));projectWorkspace.SetBounds(0,header,w,Math.Max(1,h-header));footer.SetBounds(0,Math.Max(header,h-foot),w,foot);toolbarLayout();top.BringToFront();};
   Action<bool> switchWorkspace=useModels=>{
    if(useModels&&gtaExtracting){MessageBox.Show(this,"Wait for extraction to finish before browsing models.","Workspace");return;}
    textureWorkspaceActive=!useModels;if(useModels)textureAiAttempted=false;if(useModels&&aiBusy&&!aiDownloading&&!manualAnalysis){aiRestart=false;aiToken?.Cancel();}
    projectsActive=false;projectWorkspace.Deactivate();projectWorkspace.Visible=false;smartButton.Visible=true;modelsActive=useModels;workspaceButton.Text=useModels?"Models ▾":"Textures ▾";
    foreach(var control in new Control[]{searchPanel,refresh,cancel,clear})control.Visible=!useModels;
    body.Visible=!useModels;modelWorkspace.Visible=useModels;footer.Visible=!useModels;
    if(useModels){modelWorkspace.BringToFront();modelWorkspace.ActivateWorkspace();}else{body.BringToFront();modelWorkspace.Cancel();gridLayout();}
    frameLayout();
   };
   showTextureWorkspace=()=>switchWorkspace(false);
   showProjectWorkspace=()=>{
    if(gtaExtracting){MessageBox.Show(this,"Wait for extraction to finish.","Projects");return;}
    textureWorkspaceActive=false;textureAiAttempted=false;if(aiBusy&&!aiDownloading&&!manualAnalysis){aiRestart=false;aiToken?.Cancel();}
    projectsActive=true;modelsActive=false;workspaceButton.Text=favoritesWorkspace?"Favorites ▾":"Projects ▾";foreach(var control in new Control[]{searchPanel,refresh,cancel,clear,smartButton})control.Visible=false;
    body.Visible=footer.Visible=modelWorkspace.Visible=false;modelWorkspace.Cancel();projectWorkspace.Visible=true;projectWorkspace.BringToFront();projectWorkspace.Activate(favorites:favoritesWorkspace);frameLayout();
   };
   modelWorkspace.ProjectsRequested+=()=>{favoritesWorkspace=false;showProjectWorkspace();};modelWorkspace.FavoritesRequested+=()=>{favoritesWorkspace=true;showProjectWorkspace();};modelWorkspace.FolderSelectionChanged+=root=>{updating=true;try{folders.SelectedIndex=root==null?-1:data.Folders.FindIndex(x=>string.Equals(x,root,StringComparison.OrdinalIgnoreCase));folderScopeInitialized=true;}finally{updating=false;}if(textureWorkspaceActive)Filter();};
   modelWorkspace.FolderMenuRequested+=anchor=>ShowFolderMenu(anchor,true);modelWorkspace.RemoveFolderRequested+=RemoveSharedFolder;
   projectWorkspace.BrowseRequested+=card=>{
    if(card.IsModel){switchWorkspace(true);modelWorkspace.RevealProjectModel(card.Path);}
    else{switchWorkspace(false);RevealProjectTexture(card.Path);}
   };
   
   modelWorkspace.ShowMaterialsRequested+=names=>{if(names==null||names.Length==0)return;switchWorkspace(false);activeCollection=null;collectionsButton.Text="Projects…";collectionsButton.BackColor=Theme.Panel;updating=true;try{search.Clear();similarHash=null;referenceImage=null;favoriteOnly.Checked=false;folders.SelectedIndex=-1;modelWorkspace.SetFolderScope(null);sizes.ClearChecks();formats.ClearChecks();alpha.SelectedIndex=0;SetSeamless(false);data.TextureFilenameOnly=false;materialNames=new HashSet<string>(names,StringComparer.OrdinalIgnoreCase);}finally{updating=false;}UpdateSmartControls();Filter();};
   workspaceMenu.Items.Add("Textures",null,(o,e)=>switchWorkspace(false));
   workspaceMenu.Items.Add("Models",null,(o,e)=>switchWorkspace(true));
   workspaceMenu.Items.Add("Projects",null,(o,e)=>{favoritesWorkspace=false;showProjectWorkspace();});workspaceMenu.Items.Add("Favorites",null,(o,e)=>{favoritesWorkspace=true;showProjectWorkspace();});
   workspaceMenu.Opening+=(o,e)=>{((ToolStripMenuItem)workspaceMenu.Items[0]).Checked=!modelsActive&&!projectsActive;((ToolStripMenuItem)workspaceMenu.Items[1]).Checked=modelsActive;((ToolStripMenuItem)workspaceMenu.Items[2]).Checked=projectsActive&&!favoritesWorkspace;((ToolStripMenuItem)workspaceMenu.Items[3]).Checked=projectsActive&&favoritesWorkspace;};
   DropdownTrigger.Attach((ModernButton)workspaceButton,workspaceMenu);
   ClientSizeChanged+=(o,e)=>frameLayout();frameLayout();
   grid.SelectionChanged+=UpdateSelection;grid.ThumbnailReady+=path=>{if(grid.Selected.Count==1&&grid.Selected.Contains(path))UpdateSelection();};grid.CopyRequested+=Copy;grid.OpenAsset+=ShowPreview;
   var menu=new ContextMenuStrip();menu.Items.Add("Open file location",null,(o,e)=>OpenLocation());menu.Items.Add("Find similar textures",null,(o,e)=>FindSimilar());
   menu.Items.Add("Find models using texture",null,(o,e)=>{var a=Selected().FirstOrDefault();if(a==null||gtaExtracting)return;switchWorkspace(true);modelWorkspace.FindMaterialUsers(a.Path);});menu.Items.Add("AI information…",null,(o,e)=>InspectTextureTags());var addCollection=menu.Items.Add("Add to project…",null,(o,e)=>AddToCollection());menu.Opening+=(o,e)=>addCollection.Enabled=grid.Selected.Count>0;var favorite=menu.Items.Add("Add to favorites",null,(o,e)=>ToggleFavorites());menu.Opening+=(o,e)=>{var picks=Selected().ToArray();favorite.Enabled=picks.Length>0;favorite.Text=picks.Length>0&&picks.All(a=>data.FavoriteTextures.Contains(a.Path,StringComparer.OrdinalIgnoreCase))?"Remove from favorites":"Add to favorites";};
   var exportMenu=menu.Items.Add("Export textures…",null,(o,e)=>{var paths=Selected().Select(a=>a.Path).ToArray();if(paths.Length>0)using(var dlg=new BatchTextureDialog(paths))dlg.ShowDialog(this);});menu.Opening+=(o,e)=>exportMenu.Enabled=grid.Selected.Count>0;
   var copyFolder=menu.Items.Add("Copy to folder…",null,(o,e)=>CopyToFolder());
   menu.Opening+=(o,e)=>copyFolder.Enabled=grid.Selected.Count>0&&!copyingToFolder;
   grid.ContextMenuStrip=menu;
   debounce.Interval=160;debounce.Tick+=(o,e)=>{debounce.Stop();if(!updating)Filter();};
   KeyPreview=true;KeyDown+=(o,e)=>{if(startupLoading)return;if(e.Control&&e.KeyCode==Keys.F){if(projectsActive)projectWorkspace.FocusSearch();else if(modelsActive)modelWorkspace.FocusSearch();else{search.Focus();search.SelectAll();}e.SuppressKeyPress=true;}else if(e.KeyCode==Keys.F5&&!scanning){if(projectsActive)projectWorkspace.Activate(favorites:favoritesWorkspace);else if(modelsActive)modelWorkspace.Rescan();else StartScan();e.SuppressKeyPress=true;}else if(e.KeyCode==Keys.Escape&&(scanning||manualAnalysis)){if(scanning)scanToken?.Cancel();else aiToken?.Cancel();e.SuppressKeyPress=true;}};
   FormClosing+=ClosingForm;
   top.Enabled=false;body.Enabled=false;
   Shown+=async(o,e)=>{
    TaskbarIdentity.Apply(Handle,Application.ExecutablePath);frameLayout();status.Text="Opening saved catalog…";
    await Task.Yield();
    try{
     var watch=Stopwatch.StartNew();
     var loaded=await Task.Run(()=>{
      var saved=store.Load();saved.UseNormalAi();if(saved.FavoriteTextures==null)saved.FavoriteTextures=new List<string>();if(saved.FavoriteModels==null)saved.FavoriteModels=new List<string>();saved.RepairExtractionAIResume();saved.RestoreExtractionAIPreference();
      foreach(var root in saved.Folders)try{ArchiveBrowseCache.Restore(store.Root,root,CancellationToken.None);if(ArchiveIO.Register(root))ArchiveBrowseCache.TryRemember(store.Root,root);}catch(IOException){}catch(UnauthorizedAccessException){}
      return saved;
     });
     if(IsDisposed)return;data.ApplyLoaded(loaded);
     int savedZoom=data.TileSize;zoom.Value=Math.Max(96,Math.Min(248,savedZoom));grid.Tile=zoom.Value;
     modelWorkspace.ApplySavedPreferences();RestoreWindowPlacement();frameLayout();UpdateLists();ClearFiltersCore(false);left.PerformLayout();left.Invalidate(true);zoom.Invalidate();
     SendMessage(search.Handle,0x1501,new IntPtr(1),"Search filenames…");altFilter=new AltMenuFilter(this);Application.AddMessageFilter(altFilter);wheelRouter=new HoverWheelRouter(this);Application.AddMessageFilter(wheelRouter);modelInput=new ModelInputActivity(this,modelWorkspace.NotifyActivity);Application.AddMessageFilter(modelInput);
     startupLoading=false;top.Enabled=body.Enabled=true;Filter();cacheTimer.Tick+=(a,b)=>RefreshCacheUsage();cacheTimer.Start();BeginCacheMaintenance();status.Text=data.Folders.Any(r=>ArchiveBrowseCache.IsDirectRoot(store.Root,r)&&!ArchiveIO.IsMounted(r))?"An archive catalog is missing. Re-add the original GTA installation or IMG.":data.Folders.Count==0?"Add a folder to begin.":"Ready · "+data.Assets.Count.ToString("N0")+" textures";
     double catalogMs=watch.Elapsed.TotalMilliseconds;bool recovered=store.RecoveredFromBackup;
     if(recovered)MessageBox.Show(this,"The library index could not be read. The previous saved version was recovered. Your original index and backup are kept.","Recovered library",MessageBoxButtons.OK,MessageBoxIcon.Warning);
     // Neither model inference nor texture inference is started on launch.
     await Task.Delay(150);if(IsDisposed)return;InitializeAI(false);if(search.Text.Trim().Length>0&&textureWorkspaceActive)Filter(true);modelWorkspace.SourcesChanged();
     try{File.AppendAllText(Path.Combine(store.DataDir,"startup-timing.txt"),DateTime.UtcNow.ToString("o")+" · catalog and UI "+catalogMs.ToString("0")+" ms"+Environment.NewLine);}catch{}
    }catch(Exception ex){if(!IsDisposed){status.Text="Could not open saved catalog: "+ex.Message;MessageBox.Show(this,ex.Message,"Open library",MessageBoxButtons.OK,MessageBoxIcon.Error);}}
   };
   FormClosed+=(o,e)=>{cacheTimer.Stop();cacheTimer.Dispose();if(IsHandleCreated)TaskbarIdentity.Apply(Handle,Application.ExecutablePath,true);folderMenu.Dispose();seamlessToken?.Cancel();if(altFilter!=null)Application.RemoveMessageFilter(altFilter);if(wheelRouter!=null)Application.RemoveMessageFilter(wheelRouter);if(modelInput!=null)Application.RemoveMessageFilter(modelInput);if(searchToken!=null)searchToken.Cancel();if(smart!=null)smart.Dispose();};
   batchTimer.Tick+=(o,e)=>DrainMetadata(true);discoveryTimer.Tick+=(o,e)=>DrainDiscovery();
   UpdateSelection();status.Text="Opening saved catalog…";
   int orphanCount=BrowserDefaults.Unassigned(data).Count;if(orphanCount>0)status.Text=orphanCount.ToString("N0")+" indexed textures have no registered library · add their source folder before rescanning.";
  }
  static Label Header(string t){return new Label{Text=t,ForeColor=Theme.Text,Font=new Font("Segoe UI",10,FontStyle.Bold),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};}
  static Button Button(string text,Action click){var b=new ModernButton{Text=text,FlatStyle=FlatStyle.Flat,BackColor=Theme.Control,ForeColor=Theme.Text,Dock=DockStyle.Fill,Height=29,AutoSize=false,Margin=new Padding(3),Cursor=Cursors.Hand};b.FlatAppearance.BorderColor=Color.FromArgb(72,79,89);b.Click+=(o,e)=>click();return b;}
  void Schedule(){if(updating)return;if(searchToken!=null)searchToken.Cancel();debounce.Stop();debounce.Interval=smartMode?180:120;searchGeneration++;debounce.Start();}
  void ResetSearch(){updating=true;debounce.Stop();similarHash=null;referenceImage=null;materialNames=null;search.Clear();searchGeneration++;updating=false;UpdateSmartControls();Filter();}
  void ClearFilters(){ClearFiltersCore(true);}
  void ClearFiltersCore(bool refresh){activeCollection=null;if(collectionsButton!=null){collectionsButton.Text="Projects…";collectionsButton.BackColor=Theme.Panel;}
   bool visibilityChanged=!hideLod.Checked||hideRadar.Checked!=BrowserDefaults.HideRadar;
   updating=true;debounce.Stop();similarHash=null;referenceImage=null;materialNames=null;search.Clear();sizes.ClearChecks();formats.ClearChecks();
   resultFilters.ClearChecks();alpha.SelectedIndex=BrowserDefaults.Alpha;SetSeamless(false);duplicates.Checked=BrowserDefaults.HideIdentical;hideLod.Checked=true;hideRadar.Checked=BrowserDefaults.HideRadar;broadResults.Checked=false;favoriteOnly.Checked=false;
   updating=false;UpdateSmartControls();if(refresh){Filter();if(visibilityChanged)RefreshAiForVisibility();}
  }
  void AiVisibilityChanged(){if(updating)return;Schedule();RefreshAiForVisibility();}
  void RefreshAiForVisibility(){
   if(startupLoading||!textureWorkspaceActive||!textureAiAttempted||!smartMode||smart==null||scanning||gtaExtracting||aiDownloading||aiResumeDeferred)return;
   if(aiBusy){aiRestart=true;if(!manualAnalysis)aiToken?.Cancel();}else StartAI();
  }
  void UpdateLists(){
   updating=true;
   string prior=folders.SelectedValue;folders.SetValues(data.Folders);if(!folderScopeInitialized||(prior!=null&&folders.SelectedValue==null)){folders.SelectedIndex=data.Folders.Count>0?0:-1;folderScopeInitialized=data.Folders.Count>0;}modelWorkspace.SetFolderScope(folders.SelectedValue);libraryRows.Height=folders.HeightForRows(Math.Max(1,data.Folders.Count));
   sizes.SetValues(AssetSearch.Resolutions(data.Assets));formats.SetValues(data.Assets.Select(a=>a.Format).Distinct().OrderBy(f=>f));
   updating=false;
  }
  static bool Within(string path,string root){return path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}
  void UpdateFacetPanel(ResultFacets facets){
   resultFacets=facets;var labels=facets?.Labels??new string[0];bool show=labels.Length>1;
   bool prior=updating;updating=true;
   resultFilters.SetValues(show?labels:new string[0]);
   resultFilters.Visible=show;resultFilters.RefreshLabels();updating=prior;
  }
  void SetSeamless(bool enabled){seamlessOnly=enabled;seamless.BackColor=enabled?Theme.Selected:Theme.Control;seamless.Invalidate();if(!enabled)seamlessToken?.Cancel();}
  async void ApplyResultFacets(bool preserve){
   if(grid==null)return;
   seamlessToken?.Cancel();
   var checkedLabels=resultFilters.CheckedValues.ToArray();
   var shown=resultFacets==null||checkedLabels.Length==0?facetBase:facetBase.Where(a=>resultFacets.Matches(a,checkedLabels)).ToList();
   void Display(bool keep,bool pending){
    var visible=seamlessOnly?shown.Where(a=>SeamlessRules.Matches(a.SeamlessAxesV2,1)).ToList():shown;
    grid.SetItems(visible,keep);
    count.Text=visible.Count.ToString("N0")+(search.Text.Trim().Length==0?" textures":" matches")+(pending?" · checking":aiBusy&&smartMode?" · partial":"");
   }
   if(!seamlessOnly){Display(preserve,false);return;}
   var pendingAssets=shown.Where(a=>!a.SeamlessAxesV2.HasValue).ToArray();
   Display(preserve,pendingAssets.Length>0);
   if(pendingAssets.Length==0)return;
   var cts=new CancellationTokenSource();seamlessToken=cts;var token=cts.Token;
   try{
    // One background worker; retain discovered matches and publish incrementally.
    for(int i=0;i<pendingAssets.Length;i+=96){
     var batch=pendingAssets.Skip(i).Take(96).ToArray();
     var bits=await Task.Run(()=>batch.Select(a=>{token.ThrowIfCancellationRequested();return a.SeamlessAxesV2??store.CheckSeamless(a);}).ToArray(),token);
     for(int j=0;j<batch.Length;j++)if(bits[j].HasValue)batch[j].SeamlessAxesV2=bits[j];
     if(token.IsCancellationRequested||IsDisposed||seamlessToken!=cts)return;
     Display(true,i+96<pendingAssets.Length);await Task.Delay(20,token);
    }
    if(!scanning&&!closing&&!gtaExtracting)Save();
   }catch(OperationCanceledException){}
   finally{if(seamlessToken==cts)seamlessToken=null;cts.Dispose();}
  }
  async void Filter(bool preserve=false){
   if(grid==null||startupLoading)return;
   if(searchToken!=null)searchToken.Cancel();seamlessToken?.Cancel();
   var dims=new HashSet<string>(sizes.CheckedValues);var fmts=new HashSet<string>(formats.CheckedValues);
   string folder=BrowserDefaults.LibraryAt(data.Folders,folders.SelectedIndex);
   allLibraries.BackColor=folder==null?Theme.Selected:Theme.Control;allLibraries.Invalidate();
   int generation=++searchGeneration;
   string query=search.Text.Trim(), similar=similarHash,reference=referenceImage;bool excludeLod=hideLod.Checked,excludeRadar=hideRadar.Checked,broad=broadResults.Checked;
   var plan=SearchRanking.Plan(query);
   bool literalCategory=!data.TextureFilenameOnly&&(query.Equals("lod",StringComparison.OrdinalIgnoreCase)||query.Equals("lods",StringComparison.OrdinalIgnoreCase)||query.Equals("radar",StringComparison.OrdinalIgnoreCase));
   bool advancedSearch=data.AdvancedTextures&&!data.TextureFilenameOnly&&query.Length>0&&similar==null&&reference==null&&materialNames==null;
   bool hideIdentical=duplicates.Checked;bool semantic=!advancedSearch&&!data.TextureFilenameOnly&&!aiResumeDeferred&&smartMode&&smart!=null&&smart.Installed&&(query.Length>0||similar!=null||reference!=null)&&!literalCategory;
   string context=(advancedSearch?"Advanced":semantic?"AI":"file")+"|"+query+"|"+(similar??"")+"|"+(reference??"")+"|"+favoriteOnly.Checked+"|"+activeCollection;
   if(facetContext!=context){facetContext=context;UpdateFacetPanel(null);facetBase=new List<Asset>();}
   // Apply hide filters to all views, including resolution-only and empty queries,
   // before grouping duplicates so an eligible copy cannot disappear.
   IEnumerable<Asset> input=data.TextureFilenameOnly?data.Assets.Where(a=>FilenameSearch.Matches(a.Path,query)):data.Assets;
   if(materialNames!=null)input=input.Where(a=>materialNames.Contains(a.Path));
   if(AssetCollections.Get(data,activeCollection) is AssetCollection collection){var members=new HashSet<string>(collection.Paths(false),StringComparer.OrdinalIgnoreCase);input=input.Where(a=>members.Contains(a.Path));}
   if(favoriteOnly.Checked){var saved=new HashSet<string>(data.FavoriteTextures,StringComparer.OrdinalIgnoreCase);input=input.Where(a=>saved.Contains(a.Path));}
   var results=AssetSearch.Filter(input,advancedSearch||semantic||literalCategory||data.TextureFilenameOnly?"":query,folder,dims,fmts,alpha.SelectedIndex,duplicates.Checked,excludeLod,excludeRadar,plan,(advancedSearch||semantic)&&similar==null&&reference==null?query:null);
   if(advancedSearch){
    var analyzed=results.Select(a=>new{Asset=a,Score=AdvancedVisionRanking.Score(advanced.Get(data.GetAdvancedDigest(),AdvancedVision.TextureKey(a)),query)}).Where(x=>x.Score>0).OrderByDescending(x=>x.Score).Select(x=>x.Asset).ToList();
    results=new HybridTextureSearch(query).Merge(analyzed,analyzed,results,CancellationToken.None);
    resultFilters.Enabled=true;facetBase=results;UpdateFacetPanel(ResultFacets.FromDescriptions(results,a=>advanced.Get(data.GetAdvancedDigest(),AdvancedVision.TextureKey(a))?.Kind));ApplyResultFacets(preserve);status.Text="Advanced AI · cached descriptions and filename evidence";return;
   }
   if(data.TextureFilenameOnly)results=FilenameSearch.Rank(results,a=>a.Path,query).ToList();
   remove.Enabled=!scanning&&folders.SelectedIndex>=0;
   if(semantic&&results.Count>0){
    if(!textureAiAttempted&&!aiBusy&&!scanning){StartAI();}
    var engine=smart;count.Text="Searching…";resultFilters.Enabled=false;var cts=new CancellationTokenSource();searchToken=cts;var token=cts.Token;
    if(!preserve){
     var provisional=query.Length>0&&reference==null&&similar==null&&!plan.OcrOnly?results.Where(a=>FilenameSearch.Matches(a.Path,query)).ToList():new List<Asset>();
     facetBase=provisional;grid.SetItems(provisional,false);count.Text=provisional.Count.ToString("N0")+" filename matches · AI searching…";
    }
    try{
     var ranked=await Task.Run(()=>{token.ThrowIfCancellationRequested();string device;return reference!=null?engine.ReferenceTextures(results,reference,token,broad):engine.Search(results,query,similar,excludeLod,excludeRadar,broad,token,(title,n,max)=>{},out device);});
     if(hideIdentical&&ranked.Count>1&&ranked.Count<=2000)ranked=await Task.Run(()=>ArchiveIO.DeduplicatePixels(ranked,token));
     if(generation!=searchGeneration||IsDisposed||token.IsCancellationRequested)return;
     facetBase=ranked;resultFilters.Enabled=true;ApplyResultFacets(preserve);
     // Render ranking immediately. Facets are computed independently from cached vectors.
     if(reference==null&&!plan.OcrOnly&&ranked.Count>0){
      ResultFacets facets;
      try{facets=await Task.Run(()=>engine.BuildFacets(ranked,token,query));}
      catch(OperationCanceledException){return;}
      catch(Exception){facets=ResultFacets.Build(ranked,null,false,token,query);}
      if(generation!=searchGeneration||IsDisposed||token.IsCancellationRequested)return;
      UpdateFacetPanel(facets);ApplyResultFacets(true);
     }else{UpdateFacetPanel(null);ApplyResultFacets(true);}
     if(reference==null&&!aiBusy&&!scanning&&plan.OcrOnly){
      int checkedCount=engine.FeatureCount(results,true);
      if(checkedCount<results.Count)status.Text="Text checked: "+checkedCount.ToString("N0")+" / "+results.Count.ToString("N0")+" · Settings > Analyze visible text";
     }
    }catch(OperationCanceledException){}
    catch(Exception e){if(generation==searchGeneration&&!IsDisposed&&!token.IsCancellationRequested){status.Text="Smart Search: "+e.Message;count.Text="Search failed";resultFilters.Enabled=true;UpdateFacetPanel(null);facetBase=new List<Asset>();grid.SetItems(facetBase,false);}}
    finally{if(searchToken==cts)searchToken=null;cts.Dispose();}
   }else{
    if(hideIdentical&&query.Length>0&&results.Count>1&&results.Count<=2000&&results.Any(a=>ArchiveIO.IsVirtual(a.Path))){
     var cts=new CancellationTokenSource();searchToken=cts;var token=cts.Token;
     try{results=await Task.Run(()=>ArchiveIO.DeduplicatePixels(results,token));if(generation!=searchGeneration||IsDisposed||token.IsCancellationRequested)return;}
     catch(OperationCanceledException){return;}
     finally{if(searchToken==cts)searchToken=null;cts.Dispose();}
    }
    resultFilters.Enabled=true;facetBase=results;
    if(!data.TextureFilenameOnly&&query.Length>0&&results.Count>0){UpdateFacetPanel(ResultFacets.Build(results,null,false,CancellationToken.None,query));ApplyResultFacets(preserve);}
    else{UpdateFacetPanel(null);ApplyResultFacets(preserve);}
   }
  }
  IEnumerable<Asset> Selected(){return grid.Items.Where(a=>grid.Selected.Contains(a.Path));}
  void UpdateSelection(){
   List<Asset> selected=Selected().ToList();
   copy.Enabled=selected.Count>0;open.Enabled=selected.Count==1;
   if(selected.Count!=1){
    previewGeneration++;previewKey=null;previewLoaded=false;ReplacePreview(null);
    detail.Text=selected.Count==0?"Select a texture.":selected.Count+" textures selected";return;
   }
   var a=selected[0];string key=a.Path+"|"+a.Modified+"|"+a.Bytes;
   if(previewKey!=key){previewKey=key;previewLoaded=false;ReplacePreview(grid.PreviewCopy(a));LoadRawPreview(a,++previewGeneration);}
   else if(!previewLoaded&&preview.Image==null)ReplacePreview(grid.PreviewCopy(a));
   int n=a.IsAnalyzed()?data.Assets.Count(asset=>asset.DuplicateHash()==a.DuplicateHash()||(a.PixelHash!=null&&asset.PixelHash==a.PixelHash)):0;
   detail.Text=Path.GetFileName(a.Path)+"\n\n"+(a.Width>0?a.Width+" × "+a.Height:"Analyzing metadata…")+"  ·  "+a.Format+"\n"+(a.IsAnalyzed()?(a.Transparent?"Transparent pixels":"Opaque"):"Transparency pending")+"\n"+(a.Bytes/1024.0).ToString("N1")+" KiB"+(n>1?"  ·  "+n+" identical files":"")+(string.IsNullOrEmpty(a.LodSource)?"":"\n"+a.LodSource)+"\n\n"+a.Path;
  }
  void ReplacePreview(Image image){var old=preview.Image;preview.Image=image;if(old!=null&&old!=image)old.Dispose();}
  async void LoadRawPreview(Asset a,int generation){
   Bitmap image=null;await previewSlots.WaitAsync();try{
    if(IsDisposed||preview.IsDisposed||generation!=previewGeneration)return;
    var mode=(TextureChannel)Math.Max(0,previewChannel.SelectedIndex);image=await Task.Run(()=>mode==TextureChannel.Original?store.LoadRawPreview(a):TextureWorkbench.Read(a.Path,2048,mode,true,CancellationToken.None));
   }catch{}finally{previewSlots.Release();}
   if(IsDisposed||preview.IsDisposed||generation!=previewGeneration){if(image!=null)image.Dispose();return;}
   if(image!=null){previewLoaded=true;ReplacePreview(image);}
  }
  void Copy(){var paths=ArchiveIO.MaterializeMany(Selected().Select(a=>a.Path));if(paths.Length==0)return;try{var files=new StringCollection();files.AddRange(paths);Clipboard.SetFileDropList(files);status.Text=paths.Length+" file(s) copied to clipboard.";}catch(Exception e){MessageBox.Show(e.Message,"Clipboard");}}
  async void CopyToFolder(){
   if(copyingToFolder)return;
   var paths=Selected().Select(a=>a.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(paths.Length==0)return;
   {
    string destination=ExplorerFolderPicker.Choose(this,"Choose a destination for selected textures");if(destination==null)return;
    try{
     var conflicts=TextureFolderCopy.HasConflicts(paths,destination);
     bool keepBoth=false;
     if(conflicts){
      var answer=MessageBox.Show(this,"Some selected textures have the same filename or a file with that name already exists.\n\nYes: keep both by adding a number to the copied filename.\nNo: skip conflicting files.\nCancel: do not copy.","Copy textures",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
      if(answer==DialogResult.Cancel)return;keepBoth=answer==DialogResult.Yes;
     }
     copyingToFolder=true;status.Text="Copying "+paths.Length.ToString("N0")+" textures…";
     var report=await Task.Run(()=>TextureFolderCopy.Copy(paths,destination,keepBoth));
     if(IsDisposed)return;
     status.Text=report.Copied.ToString("N0")+" copied · "+report.Skipped.ToString("N0")+" skipped"+(report.Renamed>0?" · "+report.Renamed+" renamed":"")+(report.Errors.Count>0?" · "+report.Errors.Count+" failed":"");
     if(report.Errors.Count>0)MessageBox.Show(this,"Some textures could not be copied:\n\n"+string.Join("\n",report.Errors.Take(10)),"Copy textures");
    }catch(Exception ex){if(!IsDisposed)MessageBox.Show(this,ex.Message,"Copy textures");}
    finally{copyingToFolder=false;}
   }
  }
  void OpenLocation(){var a=Selected().FirstOrDefault();if(a!=null&&ArchiveIO.Exists(a.Path))try{Process.Start("explorer.exe","/select,\""+ArchiveIO.SourcePath(a.Path)+"\"");}catch(Exception e){MessageBox.Show(e.Message);}}
  void ShowPreview(Asset a){try{using(var stream=ArchiveIO.OpenRead(a.Path))using(var img=Image.FromStream(stream))using(var window=new Form{Text=Path.GetFileName(a.Path)+"  —  "+a.Width+" × "+a.Height,StartPosition=FormStartPosition.CenterParent,Size=new Size(850,700),BackColor=Theme.Bg})using(var bitmap=new Bitmap(img)){
   var box=new PixelPreview{Dock=DockStyle.Fill,BackColor=Theme.Bg,Image=bitmap,Repeat=preview.Repeat};window.Controls.Add(box);window.ShowDialog(this);
  }}catch(Exception e){MessageBox.Show(e.Message,"Preview");}}
  void ShowFolderMenu(Control anchor,bool models){
   if(scanning||gtaExtracting)return;
   if(folderMenu.Visible){folderMenu.Close();folderTriggerClosed=false;return;}
   if(folderTriggerClosed){folderTriggerClosed=false;if(folderAnchor==anchor&&unchecked(Environment.TickCount-folderClosedAt)<500)return;}
   folderAnchor=anchor;
   foreach(ToolStripItem old in folderMenu.Items.Cast<ToolStripItem>().ToArray()){folderMenu.Items.Remove(old);old.Dispose();}
   folderMenu.Renderer=new ToolStripProfessionalRenderer(new FolderMenuColors());
   bool available=!aiDownloading&&!manualAnalysis;
   folderMenu.Items.Add("Add existing folder…",null,(o,e)=>AddFolder(models));
   folderMenu.Items.Add("Add GTA installation…",null,(o,e)=>GenerateGtaLibrary(false,true)).Enabled=available;
   folderMenu.Items.Add("Add IMG archive(s)…",null,(o,e)=>GenerateGtaLibrary(true,true)).Enabled=available;
   var generate=new ToolStripMenuItem("Generate asset folder"){Enabled=available,BackColor=Theme.Panel,ForeColor=Theme.Text};
   generate.DropDown.BackColor=Theme.Panel;generate.DropDown.ForeColor=Theme.Text;
   if(generate.DropDown is ToolStripDropDownMenu submenu){submenu.ShowImageMargin=false;submenu.ShowCheckMargin=false;}
   generate.DropDownItems.Add("From GTA installation…",null,(o,e)=>GenerateGtaLibrary(false));
   generate.DropDownItems.Add("From IMG archive(s)…",null,(o,e)=>GenerateGtaLibrary(true));
   folderMenu.Items.Add(generate);
   foreach(ToolStripItem item in folderMenu.Items){item.BackColor=Theme.Panel;item.ForeColor=Theme.Text;}
   folderMenu.Show(anchor,new Point(0,anchor.Height));
  }
  sealed class FolderMenuColors:ProfessionalColorTable{
   public override Color ToolStripDropDownBackground=>Theme.Panel;
   public override Color ImageMarginGradientBegin=>Theme.Panel;
   public override Color ImageMarginGradientMiddle=>Theme.Panel;
   public override Color ImageMarginGradientEnd=>Theme.Panel;
   public override Color MenuItemSelected=>Theme.Selected;
   public override Color MenuItemSelectedGradientBegin=>Theme.Selected;
   public override Color MenuItemSelectedGradientEnd=>Theme.Selected;
   public override Color MenuItemBorder=>Theme.Selected;
   public override Color MenuBorder=>Theme.Control;
  }
  void AddFolder(bool models){
   if(scanning)return;string selected=ExplorerFolderPicker.Choose(this,"Choose an existing asset folder");if(selected==null)return;
   string path=Path.GetFullPath(selected);
   bool added=BrowserDefaults.RegisterFolder(data,path);
   if(added){UpdateLists();Save();modelWorkspace.SourcesChanged();StartScan(path);}
   else status.Text="Folder already added.";
  }
  void AddGeneratedFolders(IEnumerable<string> paths,ISet<string> rebuilt=null){
   if(data.ModelFolders==null)data.ModelFolders=new List<string>();var added=new List<string>();bool refreshModels=false;
   foreach(var path in paths){
    var source=ArchiveBrowseCache.Source(path);
    if(source!=null){
     // A changed source produces a new cache revision; only one revision is registered.
     var oldRoots=data.Folders.Concat(data.ModelFolders).Distinct(StringComparer.OrdinalIgnoreCase).Where(f=>!string.Equals(f,path,StringComparison.OrdinalIgnoreCase)&&string.Equals(ArchiveBrowseCache.Source(f),source,StringComparison.OrdinalIgnoreCase)).ToArray();
     foreach(var old in oldRoots){try{ArchiveBrowseCache.Forget(store.Root,old);}catch(IOException){}catch(UnauthorizedAccessException){}if(LibraryRelocation.Apply(data,old,path)){data.Assets.RemoveAll(a=>Within(a.Path,path));if(!added.Contains(path,StringComparer.OrdinalIgnoreCase))added.Add(path);}else{data.Folders.RemoveAll(f=>string.Equals(f,old,StringComparison.OrdinalIgnoreCase));data.ModelFolders.RemoveAll(f=>string.Equals(f,old,StringComparison.OrdinalIgnoreCase));data.Assets.RemoveAll(a=>Within(a.Path,old));}}
    }
    bool fresh=BrowserDefaults.RegisterFolder(data,path),recreated=rebuilt!=null&&rebuilt.Contains(path);if(!fresh&&recreated)refreshModels=true;if(fresh||recreated){if(!added.Contains(path,StringComparer.OrdinalIgnoreCase))added.Add(path);}}
   UpdateLists();Save();if(refreshModels)modelWorkspace.Rescan();else modelWorkspace.SourcesChanged();if(added.Count>0)StartScan(null,added.ToArray());
  }
  void RemoveFolder(){RemoveSharedFolder(BrowserDefaults.LibraryAt(data.Folders,folders.SelectedIndex));}
  void RemoveSharedFolder(string root){
   if(root==null||scanning||startupLoading)return;
   if(MessageBox.Show(this,"Remove this folder from both workspaces? Original files will not be deleted.\n\n"+root,"Remove folder",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   if(aiBusy&&!aiDownloading){aiRestart=false;aiToken?.Cancel();}
   BrowserDefaults.UnregisterFolder(data,root);try{ArchiveBrowseCache.Forget(store.Root,root);}catch(IOException){}catch(UnauthorizedAccessException){}UpdateLists();modelWorkspace.SourcesChanged();Filter();Save();
  }
  void StartScan()=>StartScan(null);
  async void StartScan(string onlyRoot,string[] onlyRoots=null){
   if(scanning||data.Folders.Count==0)return;
   ResetSearch();scanning=true;if(aiBusy&&!aiDownloading){aiRestart=true;aiToken.Cancel();}scanToken=new CancellationTokenSource();var token=scanToken.Token;
   add.Enabled=remove.Enabled=refresh.Enabled=false;cancel.Enabled=true;progress.Visible=true;progress.Style=ProgressBarStyle.Marquee;status.Text="Discovering files…";
   var roots=onlyRoots!=null?onlyRoots.ToList():onlyRoot==null?data.Folders.ToList():new List<string>{onlyRoot};var prior=data.Assets.ToList();bool directOnly=roots.All(ArchiveIO.IsMounted);
   discoveryIndices=data.Assets.Select((asset,i)=>new{asset.Path,i}).ToDictionary(x=>x.Path,x=>x.i,StringComparer.OrdinalIgnoreCase);discoveryTimer.Start();var discoveryClock=Stopwatch.StartNew();
   ScanReport result=null;indices=null;resultCount=errorCount=pendingTotal=0;analysisClock=null;
   try{
    var log=new Progress<string>(s=>{if(scanning&&!closing&&indices==null)status.Text=s;});
    result=await Task.Run(()=>store.Discover(roots,prior,token,(n,path)=>((IProgress<string>)log).Report("Discovering "+n.ToString("N0")+" files…"),directOnly?(Action<List<Asset>>)null:batch=>discovered.Enqueue(batch),onlyRoot!=null||onlyRoots!=null,data.LastGtaRoot,data.LastRawTestPath));
    token.ThrowIfCancellationRequested();
    discoveryTimer.Stop();DrainDiscovery();discoveryIndices=null;
    discoverySeconds=discoveryClock.Elapsed.TotalSeconds;
    data.Assets=result.Assets;
    // Show filenames and request visible thumbnails immediately.
    grid.RetryFailed();UpdateLists();Filter();
    indices=data.Assets.Select((asset,i)=>new{asset.Path,i}).ToDictionary(x=>x.Path,x=>x.i,StringComparer.OrdinalIgnoreCase);
    var pending=data.Assets.Where(a=>!a.IsAnalyzed()&&(onlyRoot==null&&onlyRoots==null||roots.Any(r=>Within(a.Path,r)))).ToList();
    pendingTotal=pending.Count;if(pendingTotal==0){status.Text="Catalog ready · "+data.Assets.Count.ToString("N0")+" textures";return;}progress.Style=ProgressBarStyle.Continuous;progress.Maximum=Math.Max(1,pendingTotal);progress.Value=0;
    analysisClock=Stopwatch.StartNew();status.Text="Found "+data.Assets.Count.ToString("N0")+" in "+discoverySeconds.ToString("0.0")+" s · analyzing metadata…";

    batchTimer.Start();
    await Task.Run(()=>store.Analyze(pending,token,a=>completed.Enqueue(a),s=>errors.Enqueue(s)));
    DrainMetadata(false);
    status.Text="Found "+data.Assets.Count.ToString("N0")+" in "+discoverySeconds.ToString("0.0")+" s · metadata "+analysisClock.Elapsed.TotalSeconds.ToString("0.0")+" s · "+(errorCount+result.Skipped)+" skipped";
   }catch(OperationCanceledException){
    DrainDiscovery();DrainMetadata(false);Save();status.Text=indices==null?"Discovery paused; discovered files kept. Rescan to resume.":"Metadata paused. Discovered files and completed metadata kept. Rescan to resume.";
   }catch(Exception e){DrainMetadata(false);status.Text="Indexing failed: "+e.Message;MessageBox.Show(e.Message,"Indexing failed");}
   finally{
    discoveryTimer.Stop();DrainDiscovery();discoveryIndices=null;batchTimer.Stop();if(result!=null){
     if(result.Warnings.Count>0)try{File.AppendAllLines(Path.Combine(store.DataDir,"scan-warnings.txt"),result.Warnings);}catch{}
     if(indices!=null)Save();
    }
    indices=null;scanToken.Dispose();scanToken=null;scanning=false;add.Enabled=refresh.Enabled=true;remove.Enabled=folders.SelectedIndex>=0;cancel.Enabled=false;progress.Visible=false;
    if(closing){closing=false;Close();}else{textureAiAttempted=false;aiRestart=false;}
   }
  }
  void DrainDiscovery(){
   if(discoveryIndices==null)return;List<Asset> batch;bool changed=false;
   while(discovered.TryDequeue(out batch))foreach(var asset in batch){int i;if(discoveryIndices.TryGetValue(asset.Path,out i)){data.Assets[i]=asset;}else{discoveryIndices[asset.Path]=data.Assets.Count;data.Assets.Add(asset);}changed=true;}
   if(changed)Filter(true);
  }
  void FooterProgress(string message,int n,int total){
   status.Text=total>0?message+" · "+n.ToString("N0")+" / "+total.ToString("N0")+" ("+Math.Min(100,(int)(100L*n/total))+"%)":message;progress.Visible=true;
   if(total<=0){progress.Style=ProgressBarStyle.Marquee;return;}
   progress.Style=ProgressBarStyle.Continuous;progress.Maximum=Math.Max(1,total);progress.Value=Math.Min(progress.Maximum,Math.Max(0,n));
  }
  void DrainMetadata(bool updateStatus){
   if(indices==null)return;
   Asset a;bool changed=false;while(completed.TryDequeue(out a)){int i;if(indices.TryGetValue(a.Path,out i)){a.SeamlessAxesV2=a.SeamlessAxesV2??data.Assets[i].SeamlessAxesV2;data.Assets[i]=a;resultCount++;changed=true;}}
   string error;var log=new List<string>();while(errors.TryDequeue(out error)){errorCount++;if(errorCount<=100)log.Add(error);}
   if(log.Count>0)try{File.AppendAllLines(Path.Combine(store.DataDir,"scan-warnings.txt"),log);}catch{}
   if(changed){UpdateLists();Filter(true);}
   if(updateStatus){
    progress.Value=Math.Min(progress.Maximum,resultCount+errorCount);

    status.Text="Found "+data.Assets.Count.ToString("N0")+" in "+discoverySeconds.ToString("0.0")+" s · indexing "+(resultCount+errorCount).ToString("N0")+" / "+pendingTotal.ToString("N0");
   }
  }
  void RestoreWindowPlacement(){
   // Apply physical window dimensions after WinForms DPI scaling. Center on the
   // current screen so a disconnected monitor cannot leave the form off-screen.
   Rectangle work=Screen.FromControl(this).WorkingArea;bool maximize=data.WindowMaximized;
   Size=BrowserDefaults.RestoreWindowSize(data.WindowWidth,data.WindowHeight,MinimumSize,work.Size,Size);
   Location=new Point(work.Left+Math.Max(0,(work.Width-Width)/2),work.Top+Math.Max(0,(work.Height-Height)/2));
   BrowserDefaults.RememberWindowSize(data,Size,maximize);
   if(maximize)WindowState=FormWindowState.Maximized;
   windowPlacementReady=true;
   Resize+=(o,e)=>RememberWindowPlacement();
  }
  void RememberWindowPlacement(){
   if(!windowPlacementReady||WindowState==FormWindowState.Minimized)return;
   Size normal=WindowState==FormWindowState.Normal?Size:RestoreBounds.Size;
   if(normal.Width<MinimumSize.Width||normal.Height<MinimumSize.Height)normal=Size.Empty;
   BrowserDefaults.RememberWindowSize(data,normal,WindowState==FormWindowState.Maximized);
  }
  void Save(){if(startupLoading)return;try{RememberWindowPlacement();store.Save(data);}catch(Exception e){MessageBox.Show("Could not save library: "+e.Message,"Save error");}}
  void ClosingForm(object sender,FormClosingEventArgs e){if(startupLoading)return;if(copyingToFolder){e.Cancel=true;status.Text="Wait for the current texture copy to finish.";return;}if(searchToken!=null)searchToken.Cancel();if(gtaExtracting){if(!closing&&MessageBox.Show("Cancel extraction and close? Completed files are kept.","Close",MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;return;}closing=true;scanToken?.Cancel();e.Cancel=true;return;}if(aiBusy){if(!aiClosing&&MessageBox.Show("Pause Smart Search and close? Completed batches are kept.","Close",MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;return;}aiClosing=true;aiToken.Cancel();e.Cancel=true;return;}if(scanning){if(!closing&&MessageBox.Show("Pause indexing and close? Completed work will be kept.","Close",MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;return;}closing=true;scanToken.Cancel();e.Cancel=true;return;}Save();}
  void RelocateLibrary(){
   if(scanning||aiBusy||gtaExtracting||copyingToFolder){MessageBox.Show(this,"Wait for active indexing or copying to finish.","Relocate library");return;}
   var roots=data.Folders.Concat(data.ModelFolders).Concat(new[]{data.LastRawTestPath}).Where(x=>!string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(roots.Length==0){MessageBox.Show(this,"Add a library first.","Relocate library");return;}
   using(var dlg=new Form{Text="Relocate library",Size=new Size(650,150),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Normal}){
    var choices=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList};choices.Items.AddRange(roots);choices.SelectedIndex=0;
    var choose=Button("Choose new folder…",()=>dlg.DialogResult=DialogResult.OK);choose.Dock=DockStyle.Bottom;dlg.Controls.Add(choices);dlg.Controls.Add(choose);
    if(dlg.ShowDialog(this)!=DialogResult.OK)return;string old=(string)choices.SelectedItem;
    string target=ExplorerFolderPicker.Choose(this,"Choose the new location of the same library");if(target==null)return;target=Path.GetFullPath(target);
    if(MessageBox.Show(this,"Replace this library path?\n\n"+old+"\n→ "+target+"\n\nFiles will not be moved or deleted. Favorites and project references are updated. The index is then rescanned.","Relocate library",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    try{if(!LibraryRelocation.Apply(data,old,target)){MessageBox.Show(this,"Choose a different folder which is not an existing library or nested inside the old one.","Relocate library");return;}Save();UpdateLists();ResetSearch();modelWorkspace.Rescan();if(projectWorkspace.Visible)showProjectWorkspace?.Invoke();StartScan();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Relocate library");}
   }
  }
  async void BeginCacheMaintenance(){
   await Task.Delay(1500);if(IsDisposed)return;
   try{await Task.Run(()=>CacheStorage.PruneThumbnails(store.Root,false,CancellationToken.None));}catch(IOException){}catch(UnauthorizedAccessException){}
   RefreshCacheUsage();
  }
  async void RefreshCacheUsage(bool immediate=false){
   if(IsDisposed||startupLoading||measuringCache||(!immediate&&(gtaExtracting||scanning)))return;
   measuringCache=true;try{var value=await Task.Run(()=>CacheStorage.Read(store.Root,CancellationToken.None));if(IsDisposed)return;cacheUsage=value;string label="Cache: "+CacheStorage.Format(value.CacheBytes);cacheLabel.Text=label;modelWorkspace.SetCacheStatus(label);}
   catch(IOException){}catch(UnauthorizedAccessException){}finally{measuringCache=false;}
  }
  string[] CacheProtectedPaths()=>data.Folders.Concat(data.ModelFolders??new List<string>()).Concat(new[]{data.LastGtaRoot,data.LastRawTestPath}).Concat(data.FavoriteTextures??new List<string>()).Concat(data.FavoriteModels??new List<string>()).Concat((data.Collections??new List<AssetCollection>()).Where(c=>c!=null).SelectMany(c=>c.Paths(false).Concat(c.Paths(true)))).Where(x=>!string.IsNullOrWhiteSpace(x)).ToArray();
  void ManageCache(){
   if(cacheDialogOpen||IsDisposed||startupLoading)return;cacheDialogOpen=true;
   try{using(var dlg=new Form{Text="Disk usage and cache",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(620,520),MinimumSize=new Size(560,490),BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Normal,ShowInTaskbar=false}){
    var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=7};layout.RowStyles.Add(new RowStyle(SizeType.Absolute,148));layout.RowStyles.Add(new RowStyle(SizeType.Percent,42));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,24));layout.RowStyles.Add(new RowStyle(SizeType.Percent,58));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,64));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));dlg.Controls.Add(layout);
    var summary=new Label{Dock=DockStyle.Fill,Text="Measuring disk usage…",ForeColor=Theme.Text};layout.Controls.Add(summary,0,0);
    var breakdown=new ListBox{Dock=DockStyle.Fill,BackColor=Theme.Control,ForeColor=Theme.Text,SelectionMode=SelectionMode.None,HorizontalScrollbar=true};layout.Controls.Add(breakdown,0,1);
    layout.Controls.Add(new Label{Text="Unused archive caches (select to remove)",Dock=DockStyle.Fill,ForeColor=Theme.Text},0,2);
    var unused=new ListBox{Dock=DockStyle.Fill,BackColor=Theme.Control,ForeColor=Theme.Text,SelectionMode=SelectionMode.MultiExtended,HorizontalScrollbar=true};layout.Controls.Add(unused,0,3);
    var row=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};layout.Controls.Add(row,0,4);
    var clearThumbs=Button("Clear thumbnails",()=>{});clearThumbs.Width=130;clearThumbs.Dock=DockStyle.None;row.Controls.Add(clearThumbs);
    var clearUnused=Button("Remove selected unused caches",()=>{});clearUnused.Width=225;clearUnused.Dock=DockStyle.None;row.Controls.Add(clearUnused);
    var note=new Label{Dock=DockStyle.Fill,Text="Legacy extracts from older versions may be large. Only unused caches with available originals can be removed here. Active folders, favorites, projects and AI indexes are protected.",ForeColor=Theme.Muted};layout.Controls.Add(note,0,5);
    var bottom=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};layout.Controls.Add(bottom,0,6);var openCache=Button("Open cache folder",()=>Process.Start("explorer.exe",Path.Combine(store.Root,"Cache")));openCache.Width=150;openCache.Dock=DockStyle.None;bottom.Controls.Add(openCache);var close=Button("Close",()=>dlg.Close());close.Width=90;close.Dock=DockStyle.None;bottom.Controls.Add(close);
    string[] paths=new string[0];bool running=false;
    void Buttons(){close.Enabled=!running;clearThumbs.Enabled=!running;clearUnused.Enabled=!running&&unused.SelectedIndices.Count>0&&!scanning&&!gtaExtracting&&!copyingToFolder;}
    async Task Read(){
     running=true;Buttons();summary.Text="Measuring disk usage…";
     try{var refs=CacheProtectedPaths();var report=await Task.Run(()=>{var usage=CacheStorage.Read(store.Root,CancellationToken.None);var candidates=CacheStorage.UnusedCatalogs(store.Root,refs);return Tuple.Create(usage,candidates,candidates.Select(x=>CacheStorage.Measure(x,CancellationToken.None)).ToArray());});
      if(dlg.IsDisposed)return;var u=report.Item1;cacheUsage=u;string label="Cache: "+CacheStorage.Format(u.CacheBytes);cacheLabel.Text=label;modelWorkspace.SetCacheStatus(label);
      summary.Text="Cache total: "+CacheStorage.Format(u.CacheBytes)+"   ·   Portable folder total: "+CacheStorage.Format(u.Total)+"\nTexture thumbnails: "+CacheStorage.Format(u.TextureThumbs)+"   ·   Model thumbnails: "+CacheStorage.Format(u.ModelThumbs)+"\nDirect archive catalogs: "+CacheStorage.Format(u.ArchiveCatalogs)+"\nLegacy extracted archives: "+CacheStorage.Format(u.LegacyArchives)+"\nOther cache: "+CacheStorage.Format(u.OtherCache)+"\nAI runtime and index: "+CacheStorage.Format(u.AIData)+" (not thumbnail cache)\nOther application data: "+CacheStorage.Format(u.ApplicationData)+"\nCache folders by size:";
      breakdown.Items.Clear();foreach(var folder in u.Folders.OrderByDescending(f=>f.Value))breakdown.Items.Add(folder.Key+"  —  "+CacheStorage.Format(folder.Value));
      paths=report.Item2;unused.Items.Clear();for(int i=0;i<paths.Length;i++)unused.Items.Add((CacheStorage.IsLegacyArchive(paths[i])?"[Legacy] ":"[Catalog] ")+Path.GetFileName(paths[i])+"  —  "+CacheStorage.Format(report.Item3[i]));
     }catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException){if(!dlg.IsDisposed)summary.Text="Unable to measure all folders: "+ex.Message;}
     finally{running=false;if(!dlg.IsDisposed)Buttons();}
    }
    unused.SelectedIndexChanged+=(o,e)=>Buttons();
    clearThumbs.Click+=async(o,e)=>{if(running)return;if(MessageBox.Show(dlg,"Clear saved thumbnail images? They will be regenerated when needed. This does not reset AI or libraries.","Clear thumbnails",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;running=true;Buttons();try{await Task.Run(()=>CacheStorage.PruneThumbnails(store.Root,true,CancellationToken.None));}finally{if(!dlg.IsDisposed)await Read();}};
    clearUnused.Click+=async(o,e)=>{if(running||scanning||gtaExtracting||copyingToFolder)return;var chosen=unused.SelectedIndices.Cast<int>().Select(i=>paths[i]).ToArray();if(chosen.Length==0)return;
     if(MessageBox.Show(dlg,"Permanently remove these unused cache folders? Any extracted or edited copies and pending clipboard file references in them will be removed. Original GTA source files and registered libraries are not deleted.\n\n"+string.Join("\n",chosen.Select(p=>Path.GetFileName(Path.GetDirectoryName(p))+" / "+Path.GetFileName(p))),"Remove unused cache",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
     var refs=CacheProtectedPaths();running=true;Buttons();try{await Task.Run(()=>CacheStorage.DeleteUnused(store.Root,chosen,refs,CancellationToken.None));}finally{if(!dlg.IsDisposed)await Read();}
    };
    dlg.FormClosing+=(o,e)=>{if(running){e.Cancel=true;}};dlg.Shown+=async(o,e)=>await Read();Buttons();dlg.ShowDialog(this);
   }}finally{cacheDialogOpen=false;RefreshCacheUsage(true);}
  }
  void Settings(){
   if(gtaExtracting)return;
   using(var dlg=new Form{Text="Settings",ClientSize=new Size(510,Math.Min(620,Math.Max(320,Screen.FromControl(this).WorkingArea.Height-110))),MinimumSize=new Size(440,320),ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Normal,FormBorderStyle=FormBorderStyle.Sizable,MaximizeBox=false,MinimizeBox=false}){
    var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(15),AutoScroll=true};
    p.Controls.Add(new Label{Text="AI model",Font=Theme.Heading,AutoSize=true});
    p.Controls.Add(new Label{Text="Normal AI — SigLIP 2",AutoSize=false,Width=420,Height=24,ForeColor=Theme.Muted});
    var desc=new Label{AutoSize=false,Width=420,Height=160,ForeColor=Theme.Muted};p.Controls.Add(desc);
    var gpu=new CheckBox{Text="Use GPU acceleration",Checked=data.Gpu,AutoSize=true};
    void Describe(){try{using(var engine=new SmartSearch(store.Root,"High Quality",gpu.Checked)){desc.Text="Local visual search for both workspaces. Existing Normal AI index is reused.\nFull optional download: "+(engine.FullDownloadSize/1000000.0).ToString("N0")+" MB.\n"+(engine.Installed?"Installed; saved index retained.":"Remaining download: "+(engine.DownloadSize/1000000.0).ToString("N0")+" MB.")+" No manual runtime installation.";}}catch(Exception){desc.Text="Local AI; filename search works without a model.";}}
    gpu.CheckedChanged+=(o,e)=>Describe();p.Controls.Add(gpu);Describe();
    p.Controls.Add(new Label{Text="Optional analysis (cached; never runs automatically)",AutoSize=true,Margin=new Padding(0,16,0,0)});
    string scope=BrowserDefaults.LibraryAt(data.Folders,folders.SelectedIndex);
    var scopeLabel=new Label{Text=scope==null?"Scope: All folders":"Scope: "+Path.GetFileName(scope),AutoSize=false,Width=420,Height=24,ForeColor=Theme.Muted};p.Controls.Add(scopeLabel);
    bool canAnalyze=smartMode&&!manualAnalysis&&!scanning;
    var textureAnalysis=Button("Analyze textures",()=>{dlg.Close();showTextureWorkspace?.Invoke();if(!aiBusy)StartAI();});textureAnalysis.Width=240;textureAnalysis.Dock=DockStyle.None;textureAnalysis.Enabled=canAnalyze&&!aiBusy;p.Controls.Add(textureAnalysis);
    var ocr=Button("Analyze visible text",()=>{dlg.Close();StartManualAnalysis("text",scope);});ocr.Width=240;ocr.Dock=DockStyle.None;ocr.Enabled=canAnalyze;p.Controls.Add(ocr);
    p.Controls.Add(new Label{Text="Portable data and thumbnail cache",AutoSize=true,Margin=new Padding(0,20,0,0)});var cacheSettings=Button("Manage disk cache…",()=>{dlg.Close();ManageCache();});cacheSettings.Width=260;cacheSettings.Dock=DockStyle.None;p.Controls.Add(cacheSettings);
    var folderButton=Button("Open application data folder",()=>Process.Start("explorer.exe",store.Root));folderButton.Width=260;folderButton.Dock=DockStyle.None;p.Controls.Add(folderButton);var relocate=Button("Relocate library…",()=>{dlg.Close();RelocateLibrary();});relocate.Width=260;relocate.Dock=DockStyle.None;relocate.Enabled=!scanning&&!aiBusy&&!gtaExtracting;p.Controls.Add(relocate);
    var ok=Button("Save settings",async()=>{bool useGpu=gpu.Checked;dlg.Close();if(await ApplyTier("Normal",useGpu)&&smart!=null&&!smart.Installed)ToggleSmart();});ok.Width=180;ok.Height=34;ok.Dock=DockStyle.None;ok.BackColor=Theme.Selected;
    var footer=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Padding=new Padding(8,6,8,6),BackColor=Theme.Bg};
    var cancelSettings=Button("Cancel",()=>dlg.Close());cancelSettings.Width=90;cancelSettings.Height=34;cancelSettings.Dock=DockStyle.None;footer.Controls.Add(ok);footer.Controls.Add(cancelSettings);
    var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty};layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));layout.Controls.Add(p,0,0);layout.Controls.Add(footer,0,1);dlg.Controls.Add(layout);
    // Keep every section within the scrolling viewport, including on narrow/high-DPI windows.
    var widths=p.Controls.Cast<Control>().Where(c=>!c.AutoSize).ToDictionary(c=>c,c=>c.Width);
    Action fit=()=>{int width=Math.Max(120,p.ClientSize.Width-p.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth-12);foreach(var pair in widths)pair.Key.Width=Math.Min(pair.Value,width);};
    p.SizeChanged+=(o,e)=>fit();dlg.Shown+=(o,e)=>fit();dlg.AcceptButton=ok;dlg.CancelButton=cancelSettings;dlg.ShowDialog(this);
   }
  }
  async void GenerateGtaLibrary(bool external,bool browse=false){
   if(scanning||aiDownloading||manualAnalysis||gtaExtracting)return;
   string root=null;string[] sources;
   if(external){using(var dlg=new OpenFileDialog{Title="Choose GTA San Andreas IMG archives",Filter="GTA SA IMG archive (*.img)|*.img",Multiselect=true,CheckFileExists=true}){if(dlg.ShowDialog(this)!=DialogResult.OK)return;sources=dlg.FileNames.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();}}
   else{root=ExplorerFolderPicker.Choose(this,"Choose the GTA San Andreas installation folder (contains models and data)",GtaImport.DetectRoot(data.LastGtaRoot));if(root==null)return;
    if(!GtaImport.ValidRoot(root)){MessageBox.Show(this,"Select a classic GTA SA folder containing models\\gta3.img.","GTA extraction");return;}sources=new[]{root};}
   string parent=browse?Path.Combine(store.Root,"Cache","Direct archive catalogs"):ExplorerFolderPicker.Choose(this,"Choose a destination parent folder for the generated assets");if(parent==null)return;
   string output=GtaImport.NewOutput(parent,true,external?sources[0]:null);
   if(!external&&(Within(output,root)||string.Equals(output,root,StringComparison.OrdinalIgnoreCase))){MessageBox.Show(this,"Choose a destination outside the GTA installation.","GTA extraction");return;}
   if(browse){
    try{Directory.CreateDirectory(parent);}catch(Exception e){MessageBox.Show(this,e.Message,"Add GTA source");return;}
   }else if(MessageBox.Show(this,(external?"Generate assets from "+sources.Length+" IMG archive(s)? Each archive gets a separate folder.":"Generate the GTA asset library?")+"\n\nExtract DFF/TXD files and convert supported textures to PNG. This may use several GB of disk space. AI pauses during extraction; cancel keeps completed files.\n\nDestination: "+parent,"GTA extraction",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   showTextureWorkspace?.Invoke();bool resumeAI=data.CaptureAIResume(smartMode);if(!external)data.LastGtaRoot=root;Save();scanning=true;gtaExtracting=true;aiRestart=false;queuedAnalysis=null;smartMode=false;
   if(searchToken!=null)searchToken.Cancel();seamlessToken?.Cancel();searchGeneration++;debounce.Stop();
   if(aiBusy)aiToken?.Cancel();
   // Stop resident inference processes before starting either extraction phase.
   if(smart!=null)smart.Dispose();
   smartButton.Enabled=false;UpdateSmartControls();
   scanToken=new CancellationTokenSource();var token=scanToken.Token;add.Enabled=remove.Enabled=refresh.Enabled=false;cancel.Enabled=true;FooterProgress("Suspending AI before extraction…",0,0);
   var report=new Progress<Tuple<string,int,int>>(v=>{if(gtaExtracting&&!closing)FooterProgress(v.Item1,v.Item2,v.Item3);});
   var importWatch=Stopwatch.StartNew();int reusedSources=0;var generatedFolders=new List<string>();var rebuilt=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int modelsCount=0,dictCount=0,pngCount=0,warningsCount=0;bool finished=false;string outcome=null;long heartbeat=Stopwatch.GetTimestamp();
   using(var beat=new TimerAlias{Interval=250}){
    beat.Tick+=(o,e)=>Interlocked.Exchange(ref heartbeat,Stopwatch.GetTimestamp());
    Func<bool> responsive=()=>Stopwatch.GetTimestamp()-Interlocked.Read(ref heartbeat)<30L*Stopwatch.Frequency;
    Action<string,int,int> update=(title,n,total)=>((IProgress<Tuple<string,int,int>>)report).Report(Tuple.Create(title,n,total));
    try{
     var wait=Stopwatch.StartNew();
     while(aiBusy||searchToken!=null||modelWorkspace.VisualIndexBusy){token.ThrowIfCancellationRequested();if(wait.ElapsedMilliseconds>20000)throw new IOException("AI did not stop in time. No extraction was started.");await Task.Delay(100,token);}
     token.ThrowIfCancellationRequested();Interlocked.Exchange(ref heartbeat,Stopwatch.GetTimestamp());beat.Start();
     foreach(string source in sources){
      token.ThrowIfCancellationRequested();
      string sourceStamp=browse?await Task.Run(()=>ArchiveBrowseCache.Fingerprint(source,external,token)):null;
      if(browse){
       var cached=ArchiveBrowseCache.Find(parent,source,sourceStamp,external);
       if(cached!=null){await Task.Run(()=>{ArchiveIO.Register(cached);ArchiveBrowseCache.TryRemember(store.Root,cached);});generatedFolders.Add(cached);reusedSources++;continue;}
       output=ArchiveBrowseCache.NewCache(parent,source,external);
       string target=output;FooterProgress("Reading GTA archive directories…",0,0);
       var mounted=await Task.Run(()=>{var result=GtaImport.Generate(source,target,token,update,null,true,external,true);token.ThrowIfCancellationRequested();ArchiveBrowseCache.Complete(target,source,sourceStamp,external);ArchiveIO.Register(target);ArchiveBrowseCache.TryRemember(store.Root,target);return result;});
       modelsCount+=mounted.Models;dictCount+=mounted.Dictionaries;pngCount+=mounted.Textures;warningsCount+=mounted.Warnings;generatedFolders.Add(target);rebuilt.Add(target);continue;
      }else output=GtaImport.NewOutput(parent,true,external?source:null);
      FooterProgress("Stage 1 · Extracting IMG files…",0,0);
      var dest=output;var raw=await Task.Run(()=>GtaExtractionWorker.Run(Application.ExecutablePath,source,dest,false,token,update,responsive,true,external));
      token.ThrowIfCancellationRequested();
      modelsCount+=raw.Models;dictCount+=raw.Dictionaries;warningsCount+=raw.Warnings;
      if(raw.Dictionaries>0){
       FooterProgress("Stage 2 · Extracting PNGs…",0,0);Interlocked.Exchange(ref heartbeat,Stopwatch.GetTimestamp());
       string pngOutput=GtaPngTest.NewOutput(dest,true);
       var png=await Task.Run(()=>GtaExtractionWorker.Run(Application.ExecutablePath,dest,pngOutput,true,token,update,responsive,true));
       pngCount+=png.Textures;warningsCount+=png.Warnings;
      }
      if(browse)ArchiveBrowseCache.Complete(dest,source,sourceStamp,external);
      generatedFolders.Add(dest);
     }
     finished=true;outcome=browse?"GTA source ready · "+generatedFolders.Count+" source(s) indexed directly · "+importWatch.Elapsed.TotalSeconds.ToString("0.0")+" s":"Extraction complete · "+modelsCount+" DFF · "+dictCount+" TXD · "+pngCount+" PNG · "+warningsCount+" warnings";
    }catch(OperationCanceledException){outcome="Extraction cancelled · completed files kept in "+output;}
    catch(Exception e){
     try{File.AppendAllText(Path.Combine(store.DataDir,"source-import-errors.txt"),DateTime.UtcNow.ToString("o")+" · "+(browse?"Direct source import":"Extraction")+Environment.NewLine+e.ToString()+Environment.NewLine+Environment.NewLine);}catch{}
     outcome=(browse?"Could not add GTA source: ":"Extraction stopped: ")+e.Message+"\n\nDetails: Data/source-import-errors.txt";
    }
    finally{
     if(browse)try{File.AppendAllText(Path.Combine(store.DataDir,"source-import-timing.txt"),DateTime.UtcNow.ToString("o")+" · "+(external?"IMG":"Installation")+" · "+importWatch.Elapsed.TotalSeconds.ToString("0.00")+" s · "+reusedSources+" cached / "+sources.Length+" sources · "+(finished?"complete":"interrupted")+Environment.NewLine);}catch{}
     beat.Stop();scanning=false;gtaExtracting=false;scanToken.Dispose();scanToken=null;cancel.Enabled=false;progress.Visible=false;add.Enabled=refresh.Enabled=true;remove.Enabled=folders.SelectedIndex>=0;smartButton.Enabled=true;
     if(closing){data.ApplyAIResume(resumeAI);closing=false;Close();}
     else{
      // Restore the exact preference captured before the temporary pause.
      // Recreate the disposed inference controller and update the button before
      // displaying the completion report, but defer new work until it closes.
      data.ApplyAIResume(resumeAI);
      aiResumeDeferred=true;
      InitializeAI(false);Save();
      string aiStatus=smartMode?"AI enabled; indexing resumes after this report closes.":(resumeAI?"AI model unavailable; check Smart Search settings.":"AI remains disabled (your previous setting).");
      status.Text=outcome;
      bool register=browse&&finished&&generatedFolders.Count>0;
      try{if(!browse||!finished){string message=outcome+"\n\nDestination: "+parent+"\n"+aiStatus;
       if(finished&&generatedFolders.Count>0)register=MessageBox.Show(this,message+"\n\nAdd the generated folder(s) to both Textures and Models now?","GTA extraction",MessageBoxButtons.YesNo)==DialogResult.Yes;
       else MessageBox.Show(this,message,browse?"Add GTA source":"GTA extraction");}
      }finally{aiResumeDeferred=false;}
      if(!IsDisposed){RefreshCacheUsage(true);if(register){if(!external&&!browse)data.LastRawTestPath=generatedFolders.Last();AddGeneratedFolders(generatedFolders,rebuilt);}else{Filter();textureAiAttempted=false;aiRestart=false;}}
     }
    }
   }
  }
  void InitializeAI(bool activate=true){
   searchGeneration++;similarHash=null;if(smart!=null)smart.Dispose();smart=null;smartMode=false;
   try{if(!data.StrongMode)smart=new SmartSearch(store.Root,data.SearchQuality,data.Gpu){DevelopmentFeedback=Program.DevelopmentMode};smartMode=smart!=null&&smart.Installed&&data.AIEnabled;}
   catch(Exception e){status.Text="Smart Search unavailable: "+e.Message;}
   UpdateSmartControls();if(!activate)return;Filter();if(data.StrongMode){status.Text="Strong AI · use Advanced AI to analyze assets";if(!scanning)progress.Visible=false;return;}if(smartMode&&!scanning)StartAI();else{if(smart!=null&&!smart.Installed)status.Text="Get Smart Search to enable visual searches · filename search remains available.";else if(smart!=null&&!smartMode)status.Text="AI disabled · filename search";if(!scanning)progress.Visible=false;}
  }
  void UpdateSmartControls(){
   if(filenameModeButton!=null)filenameModeButton.BackColor=data.TextureFilenameOnly?Theme.Selected:Theme.Panel;
   smartButton.Text=gtaExtracting?"AI paused":aiDownloading?"Cancel download":data.StrongMode?"Strong AI…":(smart!=null&&smart.Installed?(smartMode?"AI enabled":"AI disabled"):"Get Smart Search");
   smartButton.BackColor=smartMode||data.StrongMode?Theme.Selected:Theme.Control;modelWorkspace?.SearchModeChanged(smartMode);
   hideLod.Enabled=true;hideRadar.Enabled=true;
   if(search.IsHandleCreated)SendMessage(search.Handle,0x1501,new IntPtr(1),materialNames!=null?"Model material textures · type to search":data.TextureFilenameOnly?"Search literal filename…":data.AdvancedTextures?"Search analyzed descriptions…":smartMode?(referenceImage!=null?"Reference: "+Path.GetFileName(referenceImage):similarHash!=null?"Similar textures · type to start a new search":"Search textures by appearance…"):"Search filenames…");
  }
  async void ToggleSmart(){
   if(gtaExtracting)return;if(data.StrongMode){OpenAdvanced();return;}if(smart==null)return;
   if(aiDownloading){aiToken.Cancel();return;}
   if(smart.Installed){
    smartMode=!smartMode;data.AIEnabled=smartMode;similarHash=null;Save();
    if(!smartMode){queuedAnalysis=null;aiRestart=false;if(aiBusy)aiToken.Cancel();status.Text="AI disabled · filename search";if(!scanning)progress.Visible=false;}
    else if(aiBusy)aiRestart=true;
    UpdateSmartControls();Filter();if(smartMode&&!aiBusy&&!scanning)StartAI();return;
   }
   if(MessageBox.Show("Download "+data.SearchQuality+" Smart Search?\n\nApproximately "+(smart.DownloadSize/1000000.0).ToString("N0")+" MB. The model and portable runtime are stored next to the app. No textures are uploaded.","Download Smart Search",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   aiBusy=true;aiDownloading=true;aiToken=new CancellationTokenSource();var token=aiToken.Token;var engine=smart;UpdateSmartControls();
   var report=new Progress<string>(v=>{if(!IsDisposed&&aiBusy)status.Text=v;});
   try{await Task.Run(()=>engine.Install(token,v=>((IProgress<string>)report).Report(v)));smartMode=true;data.AIEnabled=true;Save();status.Text="Smart Search downloaded and verified.";}
   catch(OperationCanceledException){status.Text="Download paused. Completed files retained.";}
   catch(Exception ex){status.Text="Download failed: "+ex.Message;MessageBox.Show(ex.Message,"Smart Search download");}
   finally{aiDownloading=false;aiBusy=false;aiToken.Dispose();aiToken=null;UpdateSmartControls();if(aiClosing){aiClosing=false;Close();}else if(smartMode){Filter();StartAI();}}
  }
  async void StartAI(){
   if(startupLoading||!textureWorkspaceActive||aiBusy||!smartMode||smart==null||!smart.Installed||scanning||aiResumeDeferred)return;
   if(modelWorkspace.VisualIndexBusy){await Task.Delay(350);if(!IsDisposed&&textureWorkspaceActive&&!textureAiAttempted&&!aiBusy)StartAI();return;}
   textureAiAttempted=true;
   var engine=smart;aiRestart=false;aiBusy=true;cancel.Enabled=true;aiToken=new CancellationTokenSource();var token=aiToken.Token;UpdateSmartControls();
   var snapshot=data.Assets.ToList();bool identityChanged=snapshot.Any(a=>a.BaseHash==null&&ArchiveIO.IsVirtual(a.Path));bool skipLod=hideLod.Checked,skipRadar=hideRadar.Checked;var assets=new List<Asset>();
   FooterProgress("Preparing background AI search…",0,0);
   var lastRefresh=Stopwatch.StartNew();
   var report=new Progress<Tuple<string,int,int>>(v=>{if(!IsDisposed&&aiBusy&&smartMode&&!scanning){FooterProgress(v.Item1,v.Item2,v.Item3);
    if(lastRefresh.ElapsedMilliseconds>=1800&&searchToken==null&&(search.Text.Trim().Length>0||similarHash!=null)){lastRefresh.Restart();Filter(true);}
   }});
   Action<string,int,int> featureProgress=(title,n,total)=>((IProgress<Tuple<string,int,int>>)report).Report(Tuple.Create(title+(total>0?" · "+n.ToString("N0")+" / "+total.ToString("N0"):""),n,total));
   try{
    bool useGpu=data.Gpu;
    await Task.Run(()=>{engine.Load();engine.LoadFeatureCaches();
     if(identityChanged){
      ArchiveIO.PrepareIdentities(snapshot,token,(n,total)=>featureProgress("Checking identical archive textures",n,total));
     }
     var previousAliases=snapshot.Select(a=>a.AiHash).ToArray();AiIndexPlan.ReuseEquivalent(snapshot,engine.Has);identityChanged|=!previousAliases.SequenceEqual(snapshot.Select(a=>a.AiHash));
     assets=AiIndexPlan.Select(snapshot,skipLod,skipRadar);
     featureProgress("Cached analysis loaded",0,0);
     var pending=assets.Where(a=>!engine.Has(a.SearchHash())).ToList();int done=assets.Count-pending.Count,failed=0;
     if(pending.Count>0)((IProgress<Tuple<string,int,int>>)report).Report(Tuple.Create("Background AI · "+done.ToString("N0")+" / "+assets.Count.ToString("N0"),done,assets.Count));
     int batchSize=useGpu?32:8,initial=done;var watch=Stopwatch.StartNew();double nextReport=0,prepMs=0,inferMs=0;string device="";
     try{for(int i=0;i<pending.Count;i+=batchSize){token.ThrowIfCancellationRequested();var batch=pending.Skip(i).Take(batchSize).ToList();double preparation,inference;int n=engine.Index(batch,out device,out preparation,out inference);prepMs+=preparation;inferMs+=inference;done+=n;failed+=batch.Count-n;
      double seconds=watch.Elapsed.TotalSeconds;
      if(seconds>=nextReport||i+batchSize>=pending.Count){nextReport=seconds+.5;double rate=(done-initial)/Math.Max(.001,seconds);string eta=rate>0?" · "+TimeSpan.FromSeconds(Math.Min(359999,(assets.Count-done-failed)/rate)).ToString(@"hh\:mm\:ss")+" left":"";
       ((IProgress<Tuple<string,int,int>>)report).Report(Tuple.Create("Background AI · "+done.ToString("N0")+" / "+assets.Count.ToString("N0")+" · "+rate.ToString("0.0")+"/s · "+device+eta+(failed>0?" · "+failed+" skipped":""),done+failed,assets.Count));
      }
     }}finally{if(done>initial||failed>0)engine.SaveIndexTiming(done-initial,failed,watch.Elapsed.TotalMilliseconds,prepMs,inferMs,device);}
     token.ThrowIfCancellationRequested();
     // Older cached vectors may not yet have color data; new images already have both.
     engine.PrepareFeatures(assets,false,token,featureProgress);
     // Do not load a second GPU model during the heavy image pass. Searches can still initialize it on demand.
     // The text model is loaded only when a semantic query actually needs it.
    });
    if(identityChanged&&!scanning&&!closing)Save();
    if(!scanning&&smartMode)status.Text="AI ready · "+assets.Count(a=>engine.Has(a.SearchHash())).ToString("N0")+" visual · "+engine.FeatureCount(assets,false).ToString("N0")+" color · "+engine.FeatureCount(assets,true).ToString("N0")+" text checked";
   }catch(OperationCanceledException){if(!scanning)status.Text=smartMode?"AI indexing paused":"AI disabled · progress saved";}
   catch(Exception e){if(!scanning)status.Text="AI indexing failed: "+e.Message;MessageBox.Show(e.Message,"Smart Search indexing");}
   finally{aiBusy=false;if(!scanning){progress.Visible=false;cancel.Enabled=false;}aiToken.Dispose();aiToken=null;UpdateSmartControls();if(aiClosing){aiClosing=false;Close();}else if(smartMode&&!aiResumeDeferred&&textureWorkspaceActive){Filter(true);if(aiRestart&&!scanning)StartAI();else if(!scanning&&queuedAnalysis!=null){string job=queuedAnalysis,scope=queuedScope;queuedAnalysis=null;StartManualAnalysis(job,scope,false);}}}
  }
  async void StartManualAnalysis(string mode,string scope,bool confirm=true){
   if(mode!="text"||scanning||manualAnalysis||!smartMode||smart==null||!smart.Installed)return;
   var assets=data.Assets.Where(a=>a.IsAnalyzed()&&(scope==null||Within(a.Path,scope))).GroupBy(a=>a.SearchHash()).Select(g=>g.First()).ToList();
   if(assets.Count==0){status.Text="No analyzed textures in this library.";return;}
   string title="Visible text";
   if(confirm&&MessageBox.Show("Analyze visible text using one OCR thread?\n\nScope: "+(scope==null?"All folders":scope)+"\n"+assets.Count.ToString("N0")+" unique textures. You can browse and cancel.",title,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   if(aiBusy){queuedAnalysis=mode;queuedScope=scope;status.Text=title+" queued · starts after current visual indexing";return;}
   var engine=smart;aiBusy=true;manualAnalysis=true;aiRestart=false;aiToken=new CancellationTokenSource();var token=aiToken.Token;cancel.Enabled=true;UpdateSmartControls();
   FooterProgress("Preparing "+title.ToLowerInvariant()+"…",0,0);
   var clock=Stopwatch.StartNew();
   var report=new Progress<Tuple<string,int,int>>(v=>{if(!IsDisposed&&manualAnalysis&&smartMode&&!scanning){
    FooterProgress(v.Item1,v.Item2,v.Item3);
    if(clock.ElapsedMilliseconds>=2000&&searchToken==null&&search.Text.Trim().Length>0){clock.Restart();Filter(true);}
   }});
   Action<string,int,int> update=(name,n,total)=>((IProgress<Tuple<string,int,int>>)report).Report(Tuple.Create(name+(total>0?" · "+n.ToString("N0")+" / "+total.ToString("N0"):""),n,total));
   int done=0,total=assets.Count;
   try{
    await Task.Run(()=>{engine.LoadFeatureCaches();engine.PrepareFeatures(assets,true,token,update);done=engine.FeatureCount(assets,true);});
    if(!scanning)status.Text=title+" ready · "+done.ToString("N0")+" / "+total.ToString("N0")+" checked";
   }catch(OperationCanceledException){if(!scanning)status.Text=title+" paused · completed checks saved";}
   catch(Exception e){if(!scanning)status.Text=title+" failed: "+e.Message;}
   finally{manualAnalysis=false;aiBusy=false;if(!scanning){progress.Visible=false;cancel.Enabled=false;}aiToken.Dispose();aiToken=null;UpdateSmartControls();if(aiClosing){aiClosing=false;Close();}else if(smartMode){Filter(true);if(aiRestart&&!scanning)StartAI();}}
  }
  void InspectTextureTags(){var a=Selected().FirstOrDefault();var engine=smart;if(a==null)return;AiAssetInfo.Open(this,Path.GetFileName(a.Path),engine!=null&&smartMode?(Func<string[]>)(()=>engine.InspectTags(a,null,CancellationToken.None)):null,null,null);}
  void AddToCollection(){projectWorkspace.RememberProject(CollectionDialog.Open(this,data,false,projectWorkspace.ActiveId,Selected().Select(a=>a.Path).ToArray(),Save,true));Filter(true);}
  void OpenCollections(){favoritesWorkspace=false;showProjectWorkspace?.Invoke();}
  void RevealProjectTexture(string path){
   ClearFiltersCore(false);updating=true;try{folders.SelectedIndex=data.Folders.FindIndex(r=>BrowserDefaults.Under(path,r));modelWorkspace.SetFolderScope(folders.SelectedValue);}finally{updating=false;}Filter();
   if(grid.SelectPath(path))return;
   updating=true;try{duplicates.Checked=false;hideLod.Checked=false;hideRadar.Checked=false;}finally{updating=false;}Filter();
   if(!grid.SelectPath(path))MessageBox.Show(this,"This texture is no longer indexed. Add its library or rescan.","Projects");
  }
  bool changingTier;
  async Task<bool> ApplyTier(string tier,bool gpu){
   if(changingTier||gtaExtracting||scanning)return false;bool strong=tier=="Strong";string quality=strong?data.SearchQuality:PortableVisionPlan.StandardQuality(tier);
   if(strong==data.StrongMode&&quality==data.SearchQuality&&gpu==data.Gpu)return true;
   changingTier=true;try{
    if(aiBusy){if(aiDownloading){MessageBox.Show(this,"Wait for the current model download, or cancel it first.");return false;}smartMode=false;aiRestart=false;queuedAnalysis=null;aiToken?.Cancel();searchToken?.Cancel();UpdateSmartControls();status.Text="Pausing previous AI index…";for(int i=0;i<300&&aiBusy;i++)await Task.Delay(100);if(aiBusy){status.Text="Previous AI index is still pausing. Try again shortly.";return false;}}
    if(IsDisposed)return false;data.StrongMode=strong;data.AdvancedTextures=data.AdvancedModels=strong;data.AdvancedModel=PortableVisionPlan.Model;data.SearchQuality=quality;data.Gpu=gpu;data.AIEnabled=true;Save();InitializeAI();modelWorkspace.RefreshSearchMode();return true;
   }finally{changingTier=false;}
  }
  async void OpenAdvanced(){if(!Program.DevelopmentMode)return;if(projectWorkspace.Visible){MessageBox.Show(this,"Open the Textures or Models workspace to analyze assets.","Advanced AI");return;}if(gtaExtracting||scanning||changingTier){MessageBox.Show(this,"Wait for the current operation to finish.");return;}bool models=modelWorkspace.Visible;var selected=models?modelWorkspace.AdvancedSelected():Selected().Select(advanced.Target).ToArray();var visible=models?modelWorkspace.AdvancedVisible():grid.Items.Select(advanced.Target).ToArray();if(!data.StrongMode){if(MessageBox.Show(this,"Switch both workspaces to Strong AI? Existing Normal/Light indexes are retained. Strong search shows analyzed assets only.","Strong AI",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;if(!await ApplyTier("Strong",data.Gpu))return;}
   if(models){modelWorkspace.OpenAdvancedDialog(selected,visible);return;}
   AdvancedVisionDialog.Open(this,advanced,data,false,selected,()=>visible,()=>data.Assets.Select(advanced.Target).ToArray(),Save);Filter();
  }
  void ToggleFavorites(){var paths=Selected().Select(a=>a.Path).ToArray();if(paths.Length==0)return;bool remove=paths.All(x=>data.FavoriteTextures.Contains(x,StringComparer.OrdinalIgnoreCase));foreach(var path in paths){data.FavoriteTextures.RemoveAll(x=>string.Equals(x,path,StringComparison.OrdinalIgnoreCase));if(!remove)data.FavoriteTextures.Add(path);}Save();if(favoriteOnly.Checked)Filter(true);status.Text=(remove?"Removed from favorites: ":"Added to favorites: ")+paths.Length;}
  void ChooseReference(){if(!smartMode||smart==null){MessageBox.Show(this,"Enable an installed AI engine first.","Reference image");return;}using(var dialog=new OpenFileDialog{Title="Choose a reference image",Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.tif;*.tiff",CheckFileExists=true}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;updating=true;try{search.Clear();data.TextureFilenameOnly=false;similarHash=null;materialNames=null;referenceImage=dialog.FileName;}finally{updating=false;}UpdateSmartControls();Filter();}}
  void FindSimilar(){
   var a=Selected().FirstOrDefault();if(a==null)return;
   if(smart==null||!smart.Installed){ToggleSmart();return;}
   if(!smartMode){status.Text="Enable AI to find similar textures.";return;}
   if(!smart.Has(a.SearchHash())){status.Text="This texture has not been indexed yet.";return;}
   data.TextureFilenameOnly=false;referenceImage=null;materialNames=null;updating=true;debounce.Stop();search.Clear();similarHash=a.SearchHash();updating=false;searchGeneration++;
   UpdateSmartControls();Filter();
  }
  protected override void WndProc(ref Message m){
   if(m.Msg==0x0112&&((long)m.WParam&0xFFF0)==0xF100&&m.LParam==IntPtr.Zero)return;
   base.WndProc(ref m);
  }
  sealed class ModelInputActivity:IMessageFilter{
   readonly Form form;readonly Action touch;
   internal ModelInputActivity(Form form,Action touch){this.form=form;this.touch=touch;}
   public bool PreFilterMessage(ref Message m){
    // Keyboard and mouse actions inside this app take precedence over background rendering.
    if(form.ContainsFocus&&((m.Msg>=0x100&&m.Msg<=0x109)||(m.Msg>=0x200&&m.Msg<=0x20e)))touch();
    return false;
   }
  }
  sealed class AltMenuFilter:IMessageFilter{
   readonly MainForm form;readonly BareAltState state=new BareAltState();
   public AltMenuFilter(MainForm f){form=f;}
   public bool PreFilterMessage(ref Message m){
    if(Form.ActiveForm!=form){state.Reset();return false;}
    if(m.Msg==0x104||m.Msg==0x100||m.Msg==0x105||m.Msg==0x101)
     return state.Key(m.Msg==0x104||m.Msg==0x100,m.WParam.ToInt32(),(Control.ModifierKeys&Keys.Control)!=0);
    return false;
   }
  }
  sealed class TimerAlias:System.Windows.Forms.Timer{}
 }
}
