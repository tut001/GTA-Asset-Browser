using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 internal static class CollectionDialog {
  internal static string Open(IWin32Window owner,LibraryData data,bool models,string active,string[] selected,Action save,bool addOnly=false){
   if(data.Collections==null)data.Collections=new System.Collections.Generic.List<AssetCollection>();
   data.Collections.RemoveAll(c=>c==null);selected=selected??new string[0];string result=active;
   using(var dlg=new Form{Text=addOnly?"Add to project":"Manage projects",ClientSize=new Size(490,390),MinimumSize=new Size(400,340),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Normal,FormBorderStyle=FormBorderStyle.Sizable,ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false}){
    var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(12)};
    layout.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
    layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
    layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
    layout.RowStyles.Add(new RowStyle(SizeType.Absolute,76));
    layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
    dlg.Controls.Add(layout);
    string unit=models?"model":"texture";string selection=selected.Length+" selected "+unit+(selected.Length==1?"":"s");
    var help=new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,Text=addOnly?selection+". Choose a project or create a new one. Files stay in their libraries.":"Projects are named groups of existing assets. They can contain textures and models from any library. No files are copied."};
    layout.Controls.Add(help,0,0);
    var list=new ListBox{Dock=DockStyle.Fill,BackColor=Theme.Bg,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle,IntegralHeight=false};
    layout.Controls.Add(list,0,1);
    var status=new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,Text=selection};layout.Controls.Add(status,0,2);
    var actions=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Margin=Padding.Empty};
    actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
    actions.RowStyles.Add(new RowStyle(SizeType.Percent,50));actions.RowStyles.Add(new RowStyle(SizeType.Percent,50));layout.Controls.Add(actions,0,3);
    var footer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty,BackColor=Theme.Bg};
    footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,34));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,33));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,33));layout.Controls.Add(footer,0,4);
    AssetCollection current()=>list.SelectedIndex>=0&&list.SelectedIndex<data.Collections.Count?data.Collections[list.SelectedIndex]:null;
    Button Make(TableLayoutPanel panel,string text,int col,int row,Action action){var b=new ModernButton{Text=text,Dock=DockStyle.Fill,BackColor=Theme.Control,ForeColor=Theme.Text,Margin=new Padding(3),Cursor=Cursors.Hand};b.Click+=(o,e)=>action();panel.Controls.Add(b,col,row);return b;}
    void Refresh(string id){list.Items.Clear();foreach(var c in data.Collections)list.Items.Add(c.Name+"  ("+c.Paths(false).Count+" textures, "+c.Paths(true).Count+" models)");list.SelectedIndex=data.Collections.FindIndex(c=>c.Id==id);if(list.SelectedIndex<0&&list.Items.Count>0)list.SelectedIndex=0;}
    void Add(AssetCollection c){int before=c.Paths(models).Count;AssetCollections.Add(c,models,selected);save();Refresh(c.Id);status.Text=(c.Paths(models).Count-before)+" added to "+c.Name+".";if(addOnly){result=c.Id;dlg.Close();}}
    Make(actions,"New project…",0,0,()=>{string n=AskName(dlg,data,"New project","",null);if(n==null)return;var c=new AssetCollection{Name=n};data.Collections.Add(c);save();Refresh(c.Id);if(addOnly)Add(c);else status.Text="Created "+c.Name+".";});
    var add=Make(actions,addOnly?"Add selected":"Add selected assets",1,0,()=>{var c=current();if(c!=null)Add(c);});
    var rename=Make(actions,"Rename…",0,1,()=>{var c=current();if(c==null)return;string n=AskName(dlg,data,"Rename project",c.Name,c.Id);if(n==null)return;c.Name=n;save();Refresh(c.Id);});
    var delete=Make(actions,"Delete project",1,1,()=>{var c=current();if(c==null||MessageBox.Show(dlg,"Delete "+c.Name+"? No asset files will be deleted.","Projects",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;if(result==c.Id)result=null;data.Collections.Remove(c);save();Refresh(null);});
    var show=Make(footer,"Show project",0,0,()=>{var c=current();if(c==null)return;result=c.Id;dlg.Close();});show.BackColor=Theme.Selected;
    var all=Make(footer,"Clear project",1,0,()=>{result=null;dlg.Close();});
    var close=Make(footer,addOnly?"Cancel":"Close",2,0,()=>dlg.Close());dlg.CancelButton=close;
    // In add mode only creation and adding are offered. Management stays in the sidebar dialog.
    if(addOnly){rename.Visible=delete.Visible=show.Visible=all.Visible=false;actions.RowCount=2;actions.RowStyles[0].Height=100;actions.RowStyles[1].Height=0;layout.RowStyles[3].Height=38;dlg.AcceptButton=add;}
    else {
     actions.RowCount=3;actions.RowStyles.Clear();for(int i=0;i<3;i++)actions.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));layout.RowStyles[3].Height=112;
     var remove=Make(actions,"Remove selected assets",0,2,()=>{var c=current();if(c==null)return;int before=c.Paths(models).Count;AssetCollections.Remove(c,models,selected);save();Refresh(c.Id);status.Text=(before-c.Paths(models).Count)+" removed from "+c.Name+".";});
     remove.Enabled=current()!=null&&selected.Length>0;
     list.SelectedIndexChanged+=(o,e)=>remove.Enabled=current()!=null&&selected.Length>0;
    }
    void Update(){bool exists=current()!=null;add.Enabled=exists&&selected.Length>0;rename.Enabled=delete.Enabled=show.Enabled=exists;}
    list.SelectedIndexChanged+=(o,e)=>Update();list.DoubleClick+=(o,e)=>{if(current()==null)return;if(addOnly){if(add.Enabled)Add(current());}else{result=current().Id;dlg.Close();}};
    Refresh(active);Update();dlg.ShowDialog(owner);
   }return AssetCollections.Get(data,result)==null?null:result;
  }
  internal static string AskName(IWin32Window owner,LibraryData data,string title,string initial,string id){
   using(var dlg=new Form{Text=title,ClientSize=new Size(370,132),FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Normal}){
    var text=new TextBox{Left=12,Top=15,Width=346,MaxLength=64,Text=initial,BackColor=Theme.Bg,ForeColor=Theme.Text};
    var hint=new Label{Left=12,Top=42,Width=346,Height=30,ForeColor=Theme.Muted,Text="Choose a unique project name."};
    var ok=new ModernButton{Text="Save",Left=172,Top=86,Width=88,Height=32,BackColor=Theme.Selected,ForeColor=Theme.Text};
    var cancel=new ModernButton{Text="Cancel",Left=270,Top=86,Width=88,Height=32,BackColor=Theme.Control,ForeColor=Theme.Text,DialogResult=DialogResult.Cancel};
    ok.Click+=(o,e)=>{if(AssetCollections.ValidName(data,text.Text,id))dlg.DialogResult=DialogResult.OK;else hint.Text="Enter a unique name (1–64 characters).";};
    dlg.Controls.AddRange(new Control[]{text,hint,ok,cancel});dlg.AcceptButton=ok;dlg.CancelButton=cancel;dlg.Shown+=(o,e)=>{text.Focus();text.SelectAll();};
    return dlg.ShowDialog(owner)==DialogResult.OK?text.Text.Trim():null;
   }
  }
 }
}
