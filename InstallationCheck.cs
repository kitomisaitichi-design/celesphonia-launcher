using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Celesphonia Mod Library")]
[assembly: AssemblyProduct("Celesphonia Mod Library")]
[assembly: AssemblyDescription("Portable launcher for Celesphonia game profiles, saves and translations")]
[assembly: AssemblyVersion(LauncherUpdate.CurrentVersion + ".0")]
[assembly: AssemblyFileVersion(LauncherUpdate.CurrentVersion + ".0")]
[assembly: AssemblyInformationalVersion(LauncherUpdate.CurrentVersion)]

// Results contain only labels from the build or fixed game roles. Never put an
// exception message, profile name, user-selected path or game string in a report.
internal sealed class InstallationCheck {
    internal enum State { Ready, Missing, Changed, Locked, Unreadable, Invalid }
    internal sealed class Result {
        internal string Label;
        internal bool Game;
        internal State Status;
    }
    internal readonly List<Result> Files = new List<Result>();
    internal string Fingerprint, GameVersion;
    internal bool GameSelected;
    readonly CancellationToken cancel;
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    InstallationCheck(CancellationToken cancel) { this.cancel=cancel; }

    static string Hash(Stream file) {
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
    }

    static State Classify(Exception ex) {
        if(ex is FileNotFoundException || ex is DirectoryNotFoundException) return State.Missing;
        int error=ex.HResult & 0xffff;
        if(ex is IOException && (error==32 || error==33)) return State.Locked;
        if(ex is InvalidDataException || ex is FormatException || ex is ArgumentException ||
           ex is InvalidOperationException) return State.Invalid;
        return State.Unreadable;
    }

    // File.Exists returns false for some access errors. Open read-only to
    // distinguish a sharing violation or permission problem from a missing file.
    State Probe(string name, bool game, Func<State> read) {
        cancel.ThrowIfCancellationRequested();
        State state;
        try { state=read(); }
        catch(OperationCanceledException) { throw; }
        catch(Exception ex) { state=Classify(ex); }
        Files.Add(new Result{Label=name,Game=game,Status=state});
        return state;
    }

    internal static Dictionary<string,string> ReadIndex() {
        using(var stream=typeof(InstallationCheck).Assembly.GetManifestResourceStream("Celesphonia.LauncherFiles.json")) {
            if(stream==null)throw new InvalidDataException();
            using(var reader=new StreamReader(stream,Encoding.UTF8)) {
                var index=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(reader.ReadToEnd());
                if(index==null || index.Count==0)throw new InvalidDataException();
                return index;
            }
        }
    }

    internal static InstallationCheck Run(string home, string root, string exe, CancellationToken cancel) {
        var check=new InstallationCheck(cancel);
        check.Probe("Celesphonia Portable Switcher.exe",false,delegate {
            var path=typeof(InstallationCheck).Assembly.Location;
            using(var file=File.OpenRead(path))check.Fingerprint=Hash(file);
            var info=System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            return info.ProductVersion==LauncherUpdate.CurrentVersion &&
                   info.FileVersion==LauncherUpdate.CurrentVersion+".0" ? State.Ready : State.Changed;
        });
        foreach(var entry in ReadIndex().OrderBy(x=>x.Key,StringComparer.Ordinal)) {
            check.Probe(entry.Key,false,delegate{
                using(var file=File.OpenRead(Store.Child(home,entry.Key)))
                    return Hash(file)==entry.Value ? State.Ready : State.Changed;
            });
        }
        if(!String.IsNullOrWhiteSpace(root))check.GameFiles(root, exe);
        return check;
    }

    static Dictionary<string,object> ReadObject(FileStream file, JavaScriptSerializer serializer) {
        if(file.Length==0 || file.Length>2*1024*1024)throw new InvalidDataException();
        using(var reader=new StreamReader(file,Encoding.UTF8)) {
            var obj=serializer.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());
            if(obj==null)throw new InvalidDataException();
            return obj;
        }
    }

    void CheckGameFile(string label, string path) {
        Probe(label,true,delegate{
            using(var file=File.OpenRead(path)) {
                if(file.ReadByte()==-1)return State.Invalid;
                if(label=="data/System.json") {
                    file.Position=0;
                    if(!ReadObject(file,json).ContainsKey("gameTitle"))return State.Invalid;
                }
                return State.Ready;
            }
        });
    }

    // Follow package.json in both the www/ and flat NW.js layouts. Check the
    // startup files only. Do not run plugins, open saves or require pristine mods.
    void GameFiles(string root,string exe) {
        GameSelected=true;
        string player=String.Equals(exe,"nw.exe",StringComparison.OrdinalIgnoreCase)?"nw.exe":"Game.exe";
        CheckGameFile(player,Path.Combine(root,player));
        string page=null;
        if(Probe("package.json",true,delegate{
            object main;
            using(var file=File.OpenRead(Path.Combine(root,"package.json"))) {
                if(!ReadObject(file,json).TryGetValue("main",out main) || !(main is string) ||
                   String.IsNullOrWhiteSpace((string)main) || Path.IsPathRooted((string)main))return State.Invalid;
                try { page=Store.Child(root,(string)main); } catch(IOException) { return State.Invalid; }
            }
            return State.Ready;
        })!=State.Ready)return;
        CheckGameFile("Entry page",page);
        var web=Path.GetDirectoryName(page);
        foreach(string name in new[]{"js/rpg_core.js","js/plugins.js","js/main.js","data/System.json","data/MapInfos.json"})
            CheckGameFile(name,Path.Combine(web,name));
        // A custom game can still boot even if the catalog cannot identify it.
        // Report a build name only from the verified catalog, never the profile.
        cancel.ThrowIfCancellationRequested();
        if(Files.Any(f=>f.Label=="version-fingerprints.json" && f.Status==State.Ready)){
            try {
                var id=UniversalSupport.IdentifyWeb(web);
                if(id!=null)GameVersion=UniversalSupport.ReadIndex().Versions.Where(v=>v.Id==id).Select(v=>v.Name).FirstOrDefault();
            } catch(IOException) { GameVersion=null; }
              catch(UnauthorizedAccessException) { GameVersion=null; }
        }
    }
}

public sealed class InstallationCheckWindow : Form {
    readonly string root, exe;
    readonly Label heading=new Label(), summary=new Label(), hint=new Label();
    readonly TextBox report=new TextBox();
    readonly SleekButton again=new SleekButton(), copy=new SleekButton(), close=new SleekButton();
    CancellationTokenSource running;

    public InstallationCheckWindow(Profile selected) {
        if(selected!=null){root=selected.Root;exe=selected.Exe;}
        Name="InstallationCheckWindow";Text="Check installation";
        ClientSize=new Size(774,484);MinimumSize=new Size(588,448);
        StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Segoe UI",10);BackColor=LauncherPaint.Ink;ForeColor=LauncherPaint.Paper;
        var grid=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,
            Padding=new Padding(22,16,22,16),BackColor=BackColor };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,46));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,50));
        Controls.Add(grid);
        foreach(var label in new[]{heading,summary,hint}) {
            label.Dock=DockStyle.Fill;label.TextAlign=ContentAlignment.MiddleLeft;label.UseMnemonic=false;
        }
        heading.Font=new Font("Segoe UI",17,FontStyle.Bold);
        hint.ForeColor=LauncherPaint.Muted;
        grid.Controls.Add(heading,0,0);grid.Controls.Add(summary,0,1);
        report.Name="Report";report.AccessibleName="Installation report";
        report.Dock=DockStyle.Fill;report.Multiline=true;report.ReadOnly=true;
        report.BackColor=LauncherPaint.Surface;report.ForeColor=LauncherPaint.Paper;
        report.Font=new Font("Consolas",10);report.BorderStyle=BorderStyle.FixedSingle;
        report.ScrollBars=ScrollBars.Vertical;report.WordWrap=true;
        grid.Controls.Add(report,0,2);grid.Controls.Add(hint,0,3);
        var actions=new TableLayoutPanel{ColumnCount=3,RowCount=1,Dock=DockStyle.Fill,Margin=Padding.Empty};
        grid.Controls.Add(actions,0,4);
        string[] titles={"Check again","Copy report","Close"};
        int i=0;
        foreach(var button in new[]{again,copy,close}) {
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
            button.Text=titles[i++];button.Dock=DockStyle.Fill;button.Font=Font;
            button.BackColor=LauncherPaint.Surface;button.ForeColor=ForeColor;
            actions.Controls.Add(button);
        }
        copy.Name="CopyReport";again.Name="CheckAgain";copy.Primary=true;
        copy.Enabled=again.Enabled=false;
        copy.BackColor=LauncherPaint.Gold;copy.ForeColor=LauncherPaint.Ink;
        close.DialogResult=DialogResult.Cancel;CancelButton=close;
        close.Click+=delegate{Close();};
        copy.Click+=delegate{
            try{Clipboard.SetDataObject(report.Text,true,2,35);hint.Text="Report copied";}
            catch(ExternalException){hint.Text="Clipboard busy. Try again.";}
        };
        LauncherLanguage.Attach(this);
        Shown+=delegate{RefreshCheck();};
        again.Click+=delegate{RefreshCheck();};
        Disposed+=delegate{if(running!=null)running.Cancel();};
    }

    async void RefreshCheck(){
        if(running!=null)return;
        var job=new CancellationTokenSource();
        running=job;
        again.Enabled=copy.Enabled=false;
        heading.Text="Checking installation…";summary.Text="";report.Clear();hint.Text="";
        try {
            var data=await Task.Run(()=>InstallationCheck.Run(Store.Home,root,exe,job.Token),job.Token);
            if(IsDisposed||job.IsCancellationRequested)return;
            Display(data);
            copy.Enabled=true;
        } catch(OperationCanceledException) {
            if(!job.IsCancellationRequested && !IsDisposed)heading.Text="Check unavailable";
        } catch(Exception) {
            if(!IsDisposed){heading.Text="Check unavailable";hint.Text="Check the launcher files against the original release ZIP.";}
        } finally {
            running=null;job.Dispose();
            if(!IsDisposed)again.Enabled=true;
        }
    }

    static string T(string text){return LauncherLanguage.T(text);}
    static string Section(InstallationCheck data,bool game){
        var files=data.Files.Where(x=>x.Game==game).ToList();
        return T(game?"Game startup":"Launcher files")+"   "+
            (game && !data.GameSelected?T("No game selected"):
                files.Count(x=>x.Status==InstallationCheck.State.Ready)+" / "+files.Count);
    }
    void Display(InstallationCheck data) {
        var problems=data.Files.Where(x=>x.Status!=InstallationCheck.State.Ready).ToList();
        heading.Text=problems.Count==0?"Checks passed":"Files need attention";
        string launcher=Section(data,false),game=Section(data,true);
        summary.Text="Companion files are checked by hash. Game startup files are checked for readability.";
        var result=new StringBuilder();
        result.AppendLine("Celesphonia Mod Library   "+LauncherUpdate.CurrentVersion);
        if(!String.IsNullOrWhiteSpace(data.GameVersion))result.AppendLine(data.GameVersion);
        result.AppendLine();
        result.AppendLine(launcher).AppendLine(game).AppendLine();
        foreach(var p in problems){
            string label=p.Label=="Entry page"?T(p.Label):p.Label;
            result.AppendLine(T(p.Status.ToString())+"   |   "+T(p.Game?"Game":"Launcher")+"   |   "+label);
        }
        if(problems.Count!=0)result.AppendLine();
        result.AppendLine(T("Launcher EXE fingerprint")).AppendLine("SHA-256");
        result.AppendLine(data.Fingerprint??T("Unreadable"));
        report.Text=result.ToString();report.SelectionStart=0;report.SelectionLength=0;
        hint.Text=problems.Count==0?"Local check only. The report contains no personal paths or save data.":
            problems.Any(x=>x.Status==InstallationCheck.State.Locked)?"Close the app using the locked files and check again.":
            problems.Any(x=>!x.Game)?"Check the launcher files against the original release ZIP.":
            "Check the selected game folder and its original files.";
    }
}
