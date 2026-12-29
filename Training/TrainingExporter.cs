using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
static class TrainingExporter {
 [STAThread] static void Main(){
  Application.EnableVisualStyles();
  try{
   string app=Pick("Select the GTA Asset Browser folder containing GTA Asset Browser.exe"); if(app==null)return;
   string python=Path.Combine(app,"Data","SmartSearch","Runtime-v1","python.exe");
   if(!File.Exists(python))throw new Exception("The portable Normal AI runtime was not found. Use your existing installation with Normal AI indexed.");
   string folder=Pick("Select only your generated GTA texture library folder"); if(folder==null)return;
   if(MessageBox.Show("Close GTA Asset Browser before continuing. This exports existing Normal AI vectors, small previews and relative filenames from the selected folder to a private ZIP. Nothing is uploaded automatically. Do not publish this ZIP.","Private developer dataset",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return;
   using(var save=new SaveFileDialog{Filter="ZIP archive|*.zip",FileName="GTA_Training_Data.zip",OverwritePrompt=true}){
    if(save.ShowDialog()!=DialogResult.OK)return;
    if(File.Exists(save.FileName))throw new Exception("Choose a new ZIP filename; existing files are not overwritten.");
    string script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"export_training.py");
    var info=new ProcessStartInfo(python,Quote(script)+" "+Quote(app)+" "+Quote(folder)+" "+Quote(save.FileName)){UseShellExecute=false};
    using(var p=Process.Start(info)){p.WaitForExit();if(p.ExitCode!=0)throw new Exception("Export failed. Check that the library is indexed using Normal and the selected folder contains those textures.");}
    MessageBox.Show("Private ZIP created. Attach it in the development chat.","Export complete");
   }
  }catch(Exception e){MessageBox.Show(e.Message,"Training export failed",MessageBoxButtons.OK,MessageBoxIcon.Error);}
 }
 static string Pick(string title){using(var d=new FolderBrowserDialog{Description=title,ShowNewFolderButton=false})return d.ShowDialog()==DialogResult.OK?d.SelectedPath:null;}
 static string Quote(string s){return "\""+s+new string('\\',s.Length-s.TrimEnd('\\').Length)+"\"";}
}
