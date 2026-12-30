using System;
using System.Windows.Forms;
using System.IO;
using System.Threading;
using System.Reflection;
[assembly:AssemblyDescription("GTA Asset Browser")]
[assembly:AssemblyTitle("GTA Asset Browser")]
[assembly:AssemblyProduct("GTA Asset Browser")]
[assembly:AssemblyCompany("Thor")]
[assembly:AssemblyInformationalVersion("1.0.0.13")]
[assembly:AssemblyVersion("1.0.0.13")]
[assembly:AssemblyFileVersion("1.0.0.13")]
namespace ThorAssetLibrary {
 static class Program {
  internal static bool DevelopmentMode {
   get {
#if DEBUG
    return Array.IndexOf(Environment.GetCommandLineArgs(),"--development")>=0;
#else
    return false;
#endif
   }
  }
  [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
  [STAThread] static void Main(string[] args){
   if(args.Length>0&&(args[0]=="--gta-extraction-test"||args[0]=="--gta-extraction")){Environment.ExitCode=GtaExtractionWorker.RunChild(args);return;}
   ArchiveIO.PngEncoder=GtaTxd.PngBytes;
   try{SetCurrentProcessExplicitAppUserModelID(TaskbarIdentity.Id);}catch(EntryPointNotFoundException){}
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   string root=AppDomain.CurrentDomain.BaseDirectory;
   try {
    using(var gate=new Mutex(false,"Local\\ThorAssetLibrary_"+root.ToUpperInvariant().GetHashCode().ToString("X"))){
     if(!gate.WaitOne(0)){MessageBox.Show("This copy of the library is already open.","GTA Asset Browser");return;}
     try {Application.Run(new MainForm(new Store(root)));} finally {gate.ReleaseMutex();}
    }
   } catch(Exception e){MessageBox.Show("Could not open the asset library. Extract it to a writable folder first.\n\n"+e.Message,"GTA Asset Browser",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
 }
}
