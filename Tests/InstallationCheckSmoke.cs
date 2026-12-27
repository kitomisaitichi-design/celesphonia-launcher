// Compile against the built launcher and run next to a disposable extracted ZIP.
// First add an empty disposable-fixture.marker there. Arguments are a game root and a capture folder.
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading;
using System.Runtime.InteropServices;

class InstallationCheckSmoke {
    [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr handle, IntPtr dc, uint flags);
    static string folder;
    static void Require(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void Capture(Form f,string name){
        using(var bitmap=new Bitmap(f.Width,f.Height)) {
            using(var graphics=Graphics.FromImage(bitmap)){
                var dc=graphics.GetHdc();
                try{Require(PrintWindow(f.Handle,dc,0),"Native window capture");}finally{graphics.ReleaseHdc(dc);}
            }
            bitmap.Save(Path.Combine(folder,name+".png"),ImageFormat.Png);
        }
    }
    static T Find<T>(Control f,string name) where T:Control {return (T)f.Controls.Find(name,true).Single();}
    static void Until(Func<bool> ready){
        var watch=System.Diagnostics.Stopwatch.StartNew();
        while(!ready()){
            if(watch.ElapsedMilliseconds>14000)throw new Exception("Check did not complete");
            Application.DoEvents();Thread.Sleep(15);
        }
        Application.DoEvents();
    }
    static string WaitReport(Form f){
        Until(()=>Find<Button>(f,"CopyReport").Enabled && Find<TextBox>(f,"Report").TextLength>0);
        var report=Find<TextBox>(f,"Report").Text;
        Require(!report.Contains(Store.Home)&&!report.Contains(":\\")&&!report.Contains("PRIVATE-SENTINEL")&&!report.Contains(".rpgsave"),"Report disclosed private data");
        return report;
    }
    static void Modal(PolishedLauncher shell,Action<Form> test){
        var button=Find<Button>(shell,"CheckInstallation");
        Require(button.Visible&&button.Enabled,"Missing Help action");
        Exception failure=null;
        var timer=new System.Windows.Forms.Timer{Interval=30};
        timer.Tick+=delegate{
            var form=Application.OpenForms.OfType<InstallationCheckWindow>().FirstOrDefault();
            if(form==null)return;
            timer.Stop();
            try{test(form);}catch(Exception e){failure=e;}finally{form.Close();}
        };
        using(timer){timer.Start();button.PerformClick();}
        if(failure!=null)throw failure;
        Require(!Application.OpenForms.OfType<InstallationCheckWindow>().Any(),"Stale dialog");
    }
    [STAThread] static int Main(string[] args){
      try{
        Application.EnableVisualStyles();
        folder=args[1];Directory.CreateDirectory(folder);
        Require(File.Exists(Path.Combine(Store.Home,"disposable-fixture.marker"))&&!File.Exists(Store.Config),"Refusing to modify an actual installation");
        var selected=Store.Detect(args[0],"Celesphonia");
        var setup=new Settings{Profiles=new List<Profile>{selected},SelectedId=selected.Id,InstallRoot=Store.Home};
        using(var shell=new PolishedLauncher(true,setup)){
            shell.ShowInTaskbar=false;shell.StartPosition=FormStartPosition.Manual;shell.Location=new Point(-10000,-10000);
            shell.Show();LauncherLanguage.Select("en",false);shell.TestPage("Help");Application.DoEvents();
            shell.ClientSize=new Size(1180,820);Application.DoEvents();Capture(shell,"help");selected.Name="PRIVATE-SENTINEL";
            Modal(shell,f=>{
                var first=WaitReport(f); Console.WriteLine(first.Split('\r')[0]);
                Require(first.Contains("Game startup   8 / 8")&&!first.Contains(" | "),"Healthy game failed: "+first);
                Capture(f,"healthy");
                var missing=Path.Combine(Store.Home,"EnglishRuntime.js");
                var saved=missing+".test-only";var changed=Path.Combine(Store.Home,"README.txt");
                var savedText=File.ReadAllBytes(changed);
                Require(!File.Exists(saved),"Unexpected test backup");
                File.Move(missing,saved);
                try{
                    File.AppendAllText(changed,"PRIVATE-SENTINEL");
                    using(var held=File.Open(Path.Combine(Store.Home,"version-fingerprints.json"),FileMode.Open,FileAccess.Read,FileShare.None)){
                        Find<Button>(f,"CheckAgain").PerformClick();
                        var failed=WaitReport(f);
                        Require(failed.Contains("Missing   |   Launcher   |   EnglishRuntime.js")&&failed.Contains("Changed   |   Launcher   |   README.txt")&&failed.Contains("Locked   |   Launcher   |   version-fingerprints.json"),"Incorrect file status: "+failed);
                        Capture(f,"issues");
                    }
                }finally{File.Move(saved,missing);File.WriteAllBytes(changed,savedText);}
                Find<Button>(f,"CheckAgain").PerformClick();
                Require(first==WaitReport(f),"Retry after restoration");
            });
            Modal(shell,f=>{ WaitReport(f); Find<Button>(f,"CheckAgain").PerformClick(); });
            LauncherLanguage.Select("fr",false);shell.TestPage("Help");Application.DoEvents();
            Modal(shell,f=>{var s=WaitReport(f);Require(f.Text.Contains("Vérifier") && s.Contains("Fichiers du lanceur")&&s.Contains("Démarrage du jeu"),"Untranslated dialog");Capture(f,"french");});
            LauncherLanguage.Select("en",false);shell.Close();
        }
        using(var f=new InstallationCheckWindow(null)){
            f.ShowInTaskbar=false;f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-10000,-10000);
            f.Show();var text=WaitReport(f);Require(text.Contains("No game selected"),"Missing empty profile fallback: "+text);
            f.Close();
        }
        Require(!File.Exists(Store.Config),"Unexpected profile write");
        Console.WriteLine("PASS Help, selected game, three failure types, recovery, close/reopen, French, no game, redaction");
        return 0;
      }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
