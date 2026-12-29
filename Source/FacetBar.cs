using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
namespace ThorAssetLibrary {
 sealed class FacetBar:Panel {
  readonly List<string> values=new List<string>();
  readonly HashSet<string> checks=new HashSet<string>(StringComparer.Ordinal);
  readonly List<ModernButton> chips=new List<ModernButton>();
  readonly ModernButton more;
  readonly ToolTip tips=new ToolTip{InitialDelay=450};
  readonly ContextMenuStrip overflow=new ContextMenuStrip();
  bool arranging,compact;
  int triggerClosedAt;bool triggerClosed;
  public bool Compact{get=>compact;set{if(compact==value)return;compact=value;overflow.Close();Arrange();UpdateColors();}}
  int shown;
  public Func<string,string> LabelFormatter {get;set;}
  public IEnumerable<string> CheckedValues=>checks.ToArray();
  public event Action Changed;
  public FacetBar(){
   BackColor=Theme.Panel;Margin=Padding.Empty;Height=0;
   more=NewChip();more.Click+=(o,e)=>OpenOverflow();Controls.Add(more);
   overflow.Closing+=(o,e)=>{if(e.CloseReason==ToolStripDropDownCloseReason.ItemClicked)e.Cancel=true;else if(e.CloseReason==ToolStripDropDownCloseReason.AppClicked&&more.RectangleToScreen(more.ClientRectangle).Contains(Cursor.Position)){triggerClosed=true;triggerClosedAt=Environment.TickCount;}};
  }
  ModernButton NewChip()=>new ModernButton{Font=Theme.Normal,Margin=Padding.Empty,FlatStyle=FlatStyle.Flat,BackColor=Theme.Control,ForeColor=Theme.Text,Cursor=Cursors.Hand,TabStop=true};
  public void SetValues(IEnumerable<string> items){
   var next=items.ToArray();
   if(!values.SequenceEqual(next)){
    overflow.Close();values.Clear();values.AddRange(next);checks.IntersectWith(next);
    foreach(var c in chips){Controls.Remove(c);c.Dispose();}chips.Clear();
    if(values.Count>0){
     AddChip(null);
     foreach(var label in values)AddChip(label);
    }
   }
   RefreshLabels();
  }
  void AddChip(string label){
   var b=NewChip();b.Tag=label;b.Click+=(o,e)=>Toggle(label);chips.Add(b);Controls.Add(b);
  }
  void Toggle(string value){if(value==null)checks.Clear();else if(!checks.Add(value))checks.Remove(value);UpdateColors();Changed?.Invoke();}
  public void ClearChecks(){if(checks.Count==0)return;checks.Clear();UpdateColors();Changed?.Invoke();}
  string Caption(string key)=>key==null?"All":LabelFormatter?.Invoke(key)??key;
  public void RefreshLabels(){foreach(var chip in chips){var text=Caption(chip.Tag as string);chip.Text=text;tips.SetToolTip(chip,text);}Arrange();UpdateColors();}
  void UpdateColors(){
   foreach(var chip in chips){var key=chip.Tag as string;chip.BackColor=(key==null?checks.Count==0:checks.Contains(key))?Theme.Selected:Theme.Control;chip.Invalidate();}
   int hiddenChecked=values.Skip(Math.Max(0,shown-1)).Count(checks.Contains);
   int hiddenCount=Math.Max(0,chips.Count-shown);
   more.Text=compact?"Filters"+(checks.Count>0?" ("+checks.Count+" selected)":"")+" ▾":"More ("+hiddenCount+")"+(hiddenChecked>0?" · "+hiddenChecked+" ✓":"")+" ▾";
   more.BackColor=hiddenChecked>0?Theme.Selected:Theme.Control;more.Invalidate();
  }
  void Arrange(){
   if(arranging||IsDisposed||more==null)return;arranging=true;
   try{
    if(chips.Count==0){shown=0;more.Visible=false;Height=0;return;}
    int pad=7,gap=5,h=Math.Max(27,Font.Height+10);
    int W(string s)=>TextRenderer.MeasureText(s,Theme.Normal).Width+19;
    var layout=FacetBarLayout.Calculate(ClientSize.Width,chips.Select(c=>Math.Max(45,W(c.Text))).ToArray(),W(compact?"Filters (14 selected) ▾":"More (14) · 14 ✓ ▾"),h,pad,gap,compact);
    shown=layout.Chips.Length;SuspendLayout();
    for(int i=0;i<chips.Count;i++){chips[i].Visible=i<shown;if(i<shown)chips[i].Bounds=layout.Chips[i];}
    more.Visible=!layout.Overflow.IsEmpty;if(more.Visible)more.Bounds=layout.Overflow;
    Height=layout.Height;ResumeLayout(false);
   }finally{arranging=false;}
  }
  void OpenOverflow(){
   if(overflow.Visible){overflow.Close();triggerClosed=false;return;}
   if(triggerClosed){triggerClosed=false;if(unchecked(Environment.TickCount-triggerClosedAt)<500)return;}
   var oldItems=overflow.Items.Cast<ToolStripItem>().ToArray();overflow.Items.Clear();foreach(var old in oldItems)old.Dispose();
   if(shown==0){var all=new ToolStripMenuItem("All"){Checked=checks.Count==0};overflow.Items.Add(all);all.Click+=(s,e)=>{Toggle(null);RefreshMenuChecks();};}
   for(int i=Math.Max(0,shown-1);i<values.Count;i++){
    string label=values[i];var item=new ToolStripMenuItem(Caption(label)){Checked=checks.Contains(label),Tag=label};
    item.Click+=(o,e)=>{Toggle(label);RefreshMenuChecks();};overflow.Items.Add(item);
   }
   if(overflow.Items.Count>0)overflow.Show(more,new Point(0,more.Height));
  }
  void RefreshMenuChecks(){foreach(var item in overflow.Items.OfType<ToolStripMenuItem>())item.Checked=item.Tag is string key?checks.Contains(key):checks.Count==0;}
  protected override void OnResize(EventArgs e){base.OnResize(e);if(more!=null){Arrange();UpdateColors();}}
  protected override void Dispose(bool disposing){if(disposing){overflow.Dispose();tips.Dispose();}base.Dispose(disposing);}
 }
}
