using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 // A preview-only session. Never overwrite TXDs or library assets.
 internal sealed class ShaderOverrideSession : IDisposable {
  sealed class Slot {internal string Path,Stamp,Error;internal ModelTexture Texture;internal DateTime NextTry;}
  readonly Dictionary<string,Slot> slots=new Dictionary<string,Slot>(StringComparer.OrdinalIgnoreCase);
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=750};
  readonly Action changed;bool busy,disposed;int generation;bool active=true;
  internal ShaderOverrideSession(Action changed){this.changed=changed;timer.Tick+=(s,e)=>Refresh();}
  internal int Count=>slots.Count;
  internal void Active(bool value){active=value;if(value&&slots.Count>0)timer.Start();else timer.Stop();}
  internal void Clear(){generation++;slots.Clear();timer.Stop();changed();}
  internal ModelRenderData Apply(ModelRenderData original)=>slots.Count==0?original:original.WithOverrides(slots.Where(p=>p.Value.Texture!=null).ToDictionary(p=>p.Key,p=>p.Value.Texture,StringComparer.OrdinalIgnoreCase));
  static string Stamp(string path){var f=new FileInfo(path);if(!f.Exists)return null;return f.Length+"|"+f.LastWriteTimeUtc.Ticks;}
  static ModelTexture Load(string path){
   var ext=Path.GetExtension(path);if(ext.Equals(".psd",StringComparison.OrdinalIgnoreCase)){
    using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))return PsdComposite.Decode(f,CancellationToken.None);
   }
   return ModelTextureLoader.LoadOverride(path);
  }
  async void Refresh(){
   if(busy||disposed||!active||slots.Count==0)return;busy=true;int version=generation;bool updated=false;
   try{foreach(var pair in slots.ToArray()){
    if(generation!=version||disposed||!active)break;
    var slot=pair.Value;if(slot.NextTry>DateTime.UtcNow)continue;
    try{var stamp=Stamp(slot.Path);if(stamp==null)throw new IOException("File unavailable.");
     if(stamp==slot.Stamp)continue;
     var map=await Task.Run(()=>Load(slot.Path));if(map==null)throw new InvalidDataException("Unable to decode replacement image.");if(disposed||generation!=version)break;
     if(Stamp(slot.Path)!=stamp)continue; // editor is still writing
     slot.Texture=map;slot.Stamp=stamp;slot.Error=null;updated=true;
    }catch(Exception e){if(disposed||generation!=version)break;slot.Error=e.Message;slot.NextTry=DateTime.UtcNow.AddSeconds(3);updated=true;}
   }}finally{busy=false;if(updated&&!disposed&&generation==version)changed();}
  }
  internal void Open(IWin32Window owner,string[] materials){
   if(materials==null||materials.Length==0)return;
   using(var form=new Form{Text="Shader overrides",StartPosition=FormStartPosition.CenterParent,Size=new Size(650,370),MinimumSize=new Size(500,300),BackColor=Theme.Bg,ForeColor=Theme.Text,ShowInTaskbar=false}){
    var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1,RowCount=4};layout.RowStyles.Add(new RowStyle(SizeType.Absolute,35));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,55));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));form.Controls.Add(layout);
    var material=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Theme.Panel,ForeColor=Theme.Text};material.Items.AddRange(materials.Distinct(StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());material.SelectedIndex=0;layout.Controls.Add(material,0,0);
    var list=new ListBox{Dock=DockStyle.Fill,BackColor=Theme.Panel,ForeColor=Theme.Text,HorizontalScrollbar=true};layout.Controls.Add(list,0,1);
    var note=new Label{Dock=DockStyle.Fill,ForeColor=Theme.Muted,Text="Choose a material and link an image or compatible saved PSD. The model preview refreshes after saving the file. Overrides remain preview-only and are cleared when you select another model."};layout.Controls.Add(note,0,2);
    void Update(){var rows=slots.Select(p=>p.Key+"  →  "+Path.GetFileName(p.Value.Path)+(p.Value.Error!=null?"  ·  "+p.Value.Error:p.Value.Texture==null?"  ·  Loading":"")).ToArray();if(list.Items.Cast<object>().Select(x=>x.ToString()).SequenceEqual(rows))return;list.Items.Clear();list.Items.AddRange(rows.Cast<object>().ToArray());}
    list.SelectedIndexChanged+=(s,e)=>{if(list.SelectedIndex>=0){var key=slots.Keys.ElementAtOrDefault(list.SelectedIndex);if(key!=null)material.SelectedItem=materials.FirstOrDefault(m=>string.Equals(m,key,StringComparison.OrdinalIgnoreCase));}};
    var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,WrapContents=false};layout.Controls.Add(actions,0,3);
    Button Add(string label,Action action){var b=new ModernButton{Text=label,Width=130,Height=30,BackColor=Theme.Control,ForeColor=Theme.Text};b.Click+=(s,e)=>action();actions.Controls.Add(b);return b;}
    Add("Link file…",()=>{using(var dialog=new OpenFileDialog{Title="Choose replacement texture",Filter="Textures and PSD|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.psd|All files|*.*",CheckFileExists=true}){if(dialog.ShowDialog(form)!=DialogResult.OK)return;string key=material.SelectedItem as string;if(key==null)return;if(!slots.ContainsKey(key)&&slots.Count>=16){MessageBox.Show(form,"A maximum of 16 simultaneous overrides is supported.");return;}generation++;slots[key]=new Slot{Path=dialog.FileName};timer.Start();Update();changed();Refresh();}});
    Add("Remove",()=>{if(material.SelectedItem is string key&&slots.Remove(key)){generation++;Update();changed();if(slots.Count==0)timer.Stop();}});
    Add("Clear all",()=>{Clear();Update();});Add("Done",()=>form.Close());
    // Refresh labels without replacing selection while the user is working.
    using(var tick=new System.Windows.Forms.Timer{Interval=1000}){tick.Tick+=(s,e)=>Update();Update();tick.Start();form.ShowDialog(owner);}
   }
  }
  public void Dispose(){disposed=true;generation++;timer.Dispose();slots.Clear();}
 }
}
