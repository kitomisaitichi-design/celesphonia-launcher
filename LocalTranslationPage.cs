using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

public class LocalTranslationPage:UserControl {
 readonly Func<Profile> selected;readonly Action<string> notify;readonly ListBox list=new ListBox();readonly SleekCard detail=new SleekCard();readonly Label title,modelLine,runTitle,state,counts,scope,explanation,empty;readonly SleekButton create,manage,start,remove,folder,details,editor,retry;readonly CheckBox use=new CheckBox();readonly Label eta=new Label();readonly SleekProgress progress=new SleekProgress();readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 Color background=Color.FromArgb(15,17,25),card=Color.FromArgb(27,30,42),paper=Color.White,muted=Color.Silver,accent=Color.FromArgb(100,125,245);bool updating,working;string listStamp="",lastGame="";
 LocalRun Current {get{return list.SelectedItem as LocalRun;}}
 Label Label(string text,float size,bool bold){var l=new Label{Text=text,AutoSize=false,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};Controls.Add(l);return l;}
 SleekButton Button(string text,Action action,bool primary){var b=new SleekButton{Text=text,Primary=primary,Size=new Size(130,38)};b.Click+=delegate{action();};Controls.Add(b);return b;}
 public LocalTranslationPage(Func<Profile> profile,Action<string> status){
  selected=profile;notify=status;DoubleBuffered=true;Font=new Font("Segoe UI",10);MinimumSize=new Size(400,400);
  title=Label("Local translation",23,true);modelLine=Label("Models stay on this PC. Curated English stays separate.",9,false);
  manage=Button("Manage models",()=>{using(var d=new LocalModelsDialog(background,card,paper,muted,accent))d.ShowDialog(FindForm());RefreshState();},false);
  create=Button("+ New run",NewRun,true);folder=Button("Open storage",()=>System.Diagnostics.Process.Start("explorer.exe",Store.Q(LocalTranslation.Home)),false);
  list.BorderStyle=BorderStyle.None;list.IntegralHeight=false;list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=67;list.DrawItem+=DrawRun;list.SelectedIndexChanged+=delegate{if(!updating)RefreshState();};Controls.Add(list);
  detail.BackColor=card;Controls.Add(detail);runTitle=new Label{Font=new Font("Segoe UI",16,FontStyle.Bold)};state=new Label{Font=new Font("Segoe UI",11,FontStyle.Bold)};counts=new Label();scope=new Label();explanation=new Label();
  foreach(var label in new[]{runTitle,state,counts,scope,explanation})detail.Controls.Add(label);
  progress.Maximum=100;detail.Controls.Add(progress);
  start=new SleekButton{Primary=true,Text="Start",Size=new Size(130,40)};start.Click+=delegate{var run=Current;if(run==null)return;try{if(!LocalTranslation.ModelInstalled(run.Model))throw new IOException("Install this run's model in Manage models first.");LocalTranslation.Control(run.Id,LocalTranslation.Requested(run.Id)=="run"&&new[]{"Running","Indexing","Starting model"}.Contains(run.State)?"pause":"run");notify("Local translation request saved · completed cache stays usable");RefreshState();}catch(Exception e){Error(e);}};detail.Controls.Add(start);
  remove=new SleekButton{Text="Delete run",Size=new Size(130,40)};remove.Click+=async delegate{var run=Current;if(run==null||working)return;if(LauncherLanguage.Show(FindForm(),"Recycle only '"+run.Name+"' and its generated translations? Other runs, models, English packs and saves stay.","Delete local run",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;await Action(()=>LocalTranslation.Delete(run.Id));};detail.Controls.Add(remove);
  use.Text="Use this run in game";use.Font=new Font("Segoe UI",11,FontStyle.Bold);use.CheckedChanged+=async delegate{if(updating||Current==null||selected()==null)return;var p=selected();var id=Current.Id;bool enable=use.Checked;await Action(()=>LocalTranslation.Select(p,id,enable));};detail.Controls.Add(use);
  details=Button("Settings",()=>{if(Current!=null)using(var dialog=new LocalRunSettings(Current,background,card,paper,accent))dialog.ShowDialog(FindForm());RefreshState();},false);
  editor=new SleekButton{Text="Translations",BackColor=card,ForeColor=paper};editor.Click+=delegate{if(Current!=null){var window=new LocalTranslationEditor(Current,background,card,paper,accent);window.Show(FindForm());}};detail.Controls.Add(editor);
  retry=new SleekButton{Text="Retry failures",BackColor=card,ForeColor=paper};retry.Click+=delegate{if(Current==null)return;try{var options=LocalTranslation.Options(Current);options.RetryGeneration++;LocalTranslation.SetOptions(Current.Id,options);LocalTranslation.Control(Current.Id,"run");RefreshState();}catch(Exception e){Error(e);}};detail.Controls.Add(retry);detail.Controls.Add(eta);
   empty=Label("Choose an installed game, then create a translation run.\r\nNo English pack or manual review is required.",12,false);
  Resize+=delegate{Arrange();};timer.Interval=1000;timer.Tick+=delegate{if(Visible&&!working)RefreshState();};timer.Start();VisibleChanged+=delegate{if(Visible)RefreshState();};Disposed+=delegate{timer.Stop();timer.Dispose();};Theme(background,card,paper,muted,accent);Arrange();
 }
 public void Theme(Color bg,Color panel,Color text,Color secondary,Color color){background=bg;card=panel;paper=text;muted=secondary;accent=color;BackColor=bg;ForeColor=text;detail.BackColor=panel;list.BackColor=panel;list.ForeColor=text;foreach(Control c in Controls){c.ForeColor=text;var b=c as SleekButton;if(b!=null)b.BackColor=b.Primary?color:panel;}foreach(Control c in detail.Controls){c.ForeColor=c==scope||c==explanation?secondary:text;c.BackColor=panel;var b=c as SleekButton;if(b!=null)b.BackColor=b.Primary?color:panel;}modelLine.ForeColor=secondary;empty.ForeColor=secondary;progress.BackColor=bg;progress.ForeColor=color;list.Invalidate();}
 void Arrange(){
  int w=Width,h=Height,pad=16,left=w<640?170:208;title.SetBounds(0,0,Math.Max(220,w-155),42);manage.SetBounds(w-145,5,145,38);modelLine.SetBounds(0,48,w,32);create.SetBounds(0,87,left,40);folder.SetBounds(w-145,87,145,40);details.SetBounds(left+14,87,Math.Min(110,Math.Max(70,w-left-175)),40);list.SetBounds(0,140,left,Math.Max(180,h-148));detail.SetBounds(left+14,140,Math.Max(230,w-left-14),Math.Max(280,h-148));
  int d=detail.Width;bool compact=detail.Height<420;runTitle.SetBounds(pad,10,d-pad*2,compact?28:42);state.SetBounds(pad,compact?42:64,d-pad*2,24);progress.SetBounds(pad,compact?76:100,d-pad*2,7);counts.SetBounds(pad,compact?92:118,d-pad*2,40);eta.SetBounds(pad,compact?136:166,d-pad*2,compact?28:36);scope.Visible=!compact;scope.SetBounds(pad,compact?174:215,d-pad*2,compact?24:64);
  int actions=Math.Max(compact?170:295,detail.Height-122),bw=(d-pad*2-10)/2;start.SetBounds(pad,actions,bw,32);editor.SetBounds(start.Right+10,actions,bw,32);retry.SetBounds(pad,actions+38,bw,32);remove.SetBounds(retry.Right+10,retry.Top,bw,32);use.SetBounds(pad,actions+77,d-pad*2,30);explanation.Visible=false;PositionHint();

 }
 void PositionHint(){
  int left=list.Items.Count==0?0:detail.Left;
  empty.SetBounds(left,detail.Top+16,Math.Max(1,Width-left),Math.Max(64,detail.Height-24));
 }
 void DrawRun(object sender,DrawItemEventArgs e){if(e.Index<0||e.Index>=list.Items.Count)return;var run=list.Items[e.Index] as LocalRun;if(run==null)return;bool active=(e.State&DrawItemState.Selected)!=0;using(var brush=new SolidBrush(active?LauncherPaint.Blend(card,accent,.22):card))e.Graphics.FillRectangle(brush,e.Bounds);var r=e.Bounds;r.Inflate(-12,-6);using(var bold=new Font(Font,FontStyle.Bold))LauncherLanguage.DrawText(e.Graphics,run.Name,bold,new Rectangle(r.X,r.Y,r.Width,24),paper,TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);LauncherLanguage.DrawText(e.Graphics,run.State+" · "+run.Done.ToString("N0")+" / "+run.Total.ToString("N0"),Font,new Rectangle(r.X,r.Y+28,r.Width,22),muted,TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);}
 public void RefreshState(){
  if(IsDisposed||Disposing)return;
  try{RefreshCore();}catch(Exception e){
   if(!(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is InvalidOperationException||e is FormatException||e is OverflowException))throw;
   state.Text="Status temporarily unavailable";eta.Text=e.Message;
   start.Enabled=editor.Enabled=retry.Enabled=use.Enabled=remove.Enabled=details.Enabled=false;
   notify("Local translation status: "+e.Message);
  }
 }
 void RefreshCore(){
  var p=selected();string game=p==null?"":LocalTranslation.GameKey(p.Root),id=Current==null?null:Current.Id;int unavailable=0;
  var rows=p==null?new List<LocalRun>():LocalTranslation.Runs(p.Root,out unavailable);
  string stamp=game+":"+unavailable+":"+string.Join("|",rows.Select(x=>x.Id+":"+x.Updated+":"+x.State+":"+x.Done+":"+x.Failed));
  if(stamp!=listStamp){updating=true;try{list.Items.Clear();list.Items.AddRange(rows.Cast<object>().ToArray());list.SelectedItem=rows.FirstOrDefault(x=>x.Id==id)??(unavailable>0&&game==lastGame&&id!=null?null:rows.FirstOrDefault());}finally{updating=false;}listStamp=stamp;}
  lastGame=game;create.Enabled=p!=null&&!working;modelLine.Text=string.Join("   ·   ",LocalTranslation.Models.Select(x=>x.Id+": "+(LocalTranslation.ModelInstalled(x.Id)?"installed":LocalTranslation.InstallStatus(x.Id).State??"not installed")));
  if(unavailable>0)modelLine.Text+="  ·  "+LauncherLanguage.T("Unavailable runs")+"  "+unavailable;
  RefreshDetail();
 }
 void RefreshDetail(){
  var run=Current;bool present=run!=null;detail.Visible=present;details.Visible=present;empty.Visible=!present;
  list.Visible=list.Items.Count>0;
  if(!present){
   PositionHint();
   empty.Text=selected()==null?"Choose an installed game from your library.\r\nLocal translation does not require a curated English pack.":
    list.Items.Count>0?"Select a translation run.":
    LocalTranslation.Models.Any(m=>LocalTranslation.ModelInstalled(m.Id))?"Choose New run to select a language and text categories.":
    "No local runs yet.\r\nInstall a model, then choose a language and text categories.";
   return;
  }
  runTitle.Text=run.Name;state.Text=run.State+(run.State=="Running"&&run.Seconds>0?" · "+(Math.Max(0,run.Done-run.Reused)*60/run.Seconds).ToString("0.0")+" entries/min":"");progress.Value=run.Total==0?0:(int)Math.Min(100,100L*((long)run.Done+run.Failed+run.Deferred)/run.Total);counts.Text=run.Done.ToString("N0")+" completed / "+run.Total.ToString("N0")+" selected\r\n"+run.Failed.ToString("N0")+" failed · "+run.Deferred.ToString("N0")+" deferred · "+run.Excluded.ToString("N0")+" excluded";
  var options=LocalTranslation.Options(run);double rate=run.RecentRate;int remaining=Math.Max(0,run.Total-run.Done-run.Failed-run.Deferred);eta.Text=(run.Total>0?progress.Value+"% · ":"")+(remaining==0?"Selected queue finished":rate>0?"~"+TimeSpan.FromMinutes(remaining/rate).ToString(@"d\d\ h\h\ m\m")+" remaining":"Estimating remaining time…")+"\r\n"+(options.Backend??"cpu").ToUpperInvariant()+(string.IsNullOrEmpty(options.Device)?" · automatic device":" · "+options.Device);
  scope.AutoEllipsis=true;scope.Text=LocalLanguages.All[run.Language]+" · PLaMo "+run.Model+"\r\n"+string.Join(", ",options.Scope)+"\r\n"+(string.IsNullOrEmpty(run.Error)?"Uncached and excluded text stays original.":run.Error);
  bool running=new[]{"Running","Starting model","Indexing"}.Contains(run.State)&&LocalTranslation.Requested(run.Id)=="run";start.Text=running?"Pause":"Resume pending";start.Enabled=remove.Enabled=editor.Enabled=details.Enabled=!working;retry.Enabled=!working&&run.Failed>0&&!running;
  updating=true;try{var b=LocalTranslation.Binding(run.Root);use.Checked=b.Enabled&&b.RunId==run.Id;use.Enabled=!working;}finally{updating=false;}
  explanation.Text="Cached text works while paused. Switch local runs live; changing English/local mode takes effect on the next game launch.";
 }
  void ShowDetails(){var r=Current;if(r==null)return;var census=LocalTranslation.Read<Dictionary<string,object>>(LocalTranslation.RunFile(r.Id,"index-status.json"));object unreadable;census.TryGetValue("unreadableFiles",out unreadable);double rate=r.Seconds>0?Math.Max(0,r.Done-r.Reused)*60/r.Seconds:0;string speed=rate>0?"Observed: "+rate.ToString("0.0")+" entries/min · estimated remaining "+TimeSpan.FromMinutes(Math.Max(0,r.Total-r.Done-r.Failed)/rate).ToString(@"d\d\ h\h\ m\m"):"Speed estimate becomes available after processing text.";LauncherLanguage.Show(FindForm(),r.Name+"\r\n"+LocalLanguages.All[r.Language]+" · PLaMo "+r.Model+"\r\n"+string.Join(", ",r.Scope)+"\r\n\r\n"+speed+"\r\n"+(string.IsNullOrEmpty(r.Error)?"No reported processing errors.":r.Error)+"\r\nUnreadable data files: "+(unreadable==null?"not indexed yet":LocalTranslation.Json.Serialize(unreadable))+"\r\n\r\nCached text works while paused. Switching English/local mode takes effect on the next game launch. Text embedded in images is not translated.","Local run details",MessageBoxButtons.OK,MessageBoxIcon.Information);}
 async Task Action(System.Action action){if(working)return;working=true;RefreshState();try{await Task.Run(action);if(IsDisposed)return;notify("Local translation updated · English packs and saves preserved");}catch(Exception e){if(!IsDisposed)Error(e);}finally{working=false;listStamp="";RefreshState();}}
 void Error(Exception e){notify(e.Message);LauncherLanguage.Show(FindForm(),e.Message,"Local translation",MessageBoxButtons.OK,MessageBoxIcon.Information);}
 void NewRun(){var p=selected();if(p==null)return;using(var d=new LocalRunDialog(p,background,card,paper,accent))if(d.ShowDialog(FindForm())==DialogResult.OK){try{LocalTranslation.Create(p,d.RunName,d.ModelId,d.Language,d.Scope);listStamp="";RefreshState();}catch(Exception e){Error(e);}}}
}
public class LocalRunDialog:Form {
 TextBox name=new TextBox();ComboBox model=new ComboBox(),language=new ComboBox();CheckedListBox scope=new CheckedListBox();public string RunName{get{return name.Text;}}public string ModelId{get{return ((LocalModel)model.SelectedItem).Id;}}public string Language{get{return ((KeyValuePair<string,string>)language.SelectedItem).Key;}}public string[] Scope{get{return scope.CheckedItems.Cast<string>().ToArray();}}
 public LocalRunDialog(Profile p,Color bg,Color card,Color text,Color accent){Text="New local translation run";ClientSize=new Size(520,480);MinimumSize=new Size(500,500);StartPosition=FormStartPosition.CenterParent;BackColor=bg;ForeColor=text;Font=new Font("Segoe UI",10);FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
  var heading=new Label{Text="Choose what to translate",Font=new Font(Font.FontFamily,18,FontStyle.Bold),Location=new Point(24,20),Size=new Size(470,38)};Controls.Add(heading);
  Controls.Add(new Label{Text="Run name (optional)",Location=new Point(24,75),Size=new Size(470,23)});name.SetBounds(24,101,470,28);Controls.Add(name);
  model.DropDownStyle=ComboBoxStyle.DropDownList;model.Items.AddRange(LocalTranslation.Models);model.SelectedIndex=0;model.SetBounds(24,151,470,30);Controls.Add(model);
  language.DropDownStyle=ComboBoxStyle.DropDownList;language.DisplayMember="Value";language.Items.AddRange(LocalLanguages.All.OrderBy(x=>x.Value).Cast<object>().ToArray());language.SelectedItem=LocalLanguages.All.Single(x=>x.Key=="en");language.SetBounds(24,200,470,30);Controls.Add(language);
  scope.CheckOnClick=true;scope.BorderStyle=BorderStyle.None;scope.BackColor=card;scope.ForeColor=text;scope.SetBounds(24,252,470,120);foreach(string c in LocalTranslation.Categories)scope.Items.Add(c,c!="Names");Controls.Add(scope);
  Controls.Add(new Label{Text="Unchecked categories stay original. Names are optional.\r\nA run can be used before every entry is translated.",Location=new Point(24,382),Size=new Size(470,42)});
  var create=new SleekButton{Text="Create run",Primary=true,BackColor=accent,ForeColor=text,Location=new Point(330,434),Size=new Size(164,36)};create.Click+=delegate{if(Scope.Length==0){LauncherLanguage.Show(this,"Select at least one category.");return;}DialogResult=DialogResult.OK;};Controls.Add(create);AcceptButton=create;
 }
}
public class LocalModelsDialog:Form {
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();CancellationTokenSource cancellation;bool busy;Label[] states=new Label[2];SleekProgress[] bars=new SleekProgress[2];SleekButton[] installs=new SleekButton[2],removes=new SleekButton[2];ComboBox backend=new ComboBox();Label detail;
 public LocalModelsDialog(Color bg,Color card,Color text,Color muted,Color accent){Text="Local translation models";ClientSize=new Size(620,480);MinimumSize=new Size(620,480);StartPosition=FormStartPosition.CenterParent;BackColor=bg;ForeColor=text;Font=new Font("Segoe UI",10);FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
  Controls.Add(new Label{Text="Models on this PC",Font=new Font(Font.FontFamily,20,FontStyle.Bold),Location=new Point(24,20),Size=new Size(560,40)});
  Controls.Add(new Label{Text="Downloaded from PFN · translations run locally · no API key",ForeColor=muted,Location=new Point(24,65),Size=new Size(560,24)});
  backend.DropDownStyle=ComboBoxStyle.DropDownList;backend.Items.AddRange(new object[]{"CPU · broad compatibility","Vulkan GPU · compatible graphics card required"});backend.SelectedIndex=0;backend.SetBounds(24,99,572,30);Controls.Add(backend);
  for(int i=0;i<2;i++){int index=i;var m=LocalTranslation.Models[i];int top=150+i*123;var panel=new SleekCard{BackColor=card,Location=new Point(24,top),Size=new Size(572,112)};Controls.Add(panel);panel.Controls.Add(new Label{Text=m.Label,Font=new Font(Font,FontStyle.Bold),Location=new Point(16,13),Size=new Size(370,24)});states[i]=new Label{ForeColor=muted,Location=new Point(16,45),Size=new Size(365,24)};panel.Controls.Add(states[i]);bars[i]=new SleekProgress{Maximum=100,ForeColor=accent,BackColor=card,Location=new Point(16,79),Size=new Size(365,5)};panel.Controls.Add(bars[i]);installs[i]=new SleekButton{Text="Install / repair",Primary=true,BackColor=accent,ForeColor=text,Location=new Point(395,10),Size=new Size(160,38)};installs[i].Click+=async delegate{await Install(index);};panel.Controls.Add(installs[i]);removes[i]=new SleekButton{Text="Remove model",BackColor=card,ForeColor=text,Location=new Point(395,58),Size=new Size(160,36)};removes[i].Click+=async delegate{if(busy)return;if(LauncherLanguage.Show(this,"Remove only PLaMo "+m.Id+"? Dependent runs will pause; cached translations are kept.","Remove model",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;busy=true;try{await Task.Run(()=>LocalTranslation.Uninstall(m.Id));}catch(Exception e){LauncherLanguage.Show(this,e.Message);}finally{busy=false;RefreshStatus();}};panel.Controls.Add(removes[i]);}
  detail=new Label{ForeColor=muted,Location=new Point(24,405),Size=new Size(572,35),Text="Removing a model keeps your generated translation caches."};Controls.Add(detail);
  var source=new LinkLabel{Text="Model sources and PLaMo Community License",Location=new Point(24,448),Size=new Size(420,24),LinkColor=accent};source.LinkClicked+=delegate{System.Diagnostics.Process.Start("https://huggingface.co/pfnet/plamo-3-translate-0.8b-GGUF");};Controls.Add(source);var stop=new SleekButton{Text="Pause download",Location=new Point(441,443),Size=new Size(155,30),BackColor=card,ForeColor=text};stop.Click+=delegate{if(cancellation!=null)cancellation.Cancel();};Controls.Add(stop);
  timer.Interval=500;timer.Tick+=delegate{RefreshStatus();};timer.Start();FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy){e.Cancel=true;detail.Text="Pause the download or wait for the current model operation to finish.";}};FormClosed+=delegate{timer.Stop();timer.Dispose();};RefreshStatus();
 }
 async Task Install(int index){if(busy)return;busy=true;cancellation=new CancellationTokenSource();bool gpu=backend.SelectedIndex==1;try{await Task.Run(()=>LocalTranslation.Install(LocalTranslation.Models[index].Id,gpu,cancellation.Token));}catch(OperationCanceledException){detail.Text="Download paused. Install / repair resumes it.";}catch(Exception e){LauncherLanguage.Show(this,e.Message,"Model setup",MessageBoxButtons.OK,MessageBoxIcon.Information);}finally{busy=false;cancellation.Dispose();cancellation=null;RefreshStatus();}}
 void RefreshStatus(){for(int i=0;i<2;i++){var m=LocalTranslation.Models[i];var s=LocalTranslation.InstallStatus(m.Id);states[i].Text=s.State??(LocalTranslation.ModelInstalled(m.Id)?"Installed":"Not installed");if(s.Total>0&&s.State=="Downloading")states[i].Text+=" · "+(s.Received/1000000)+" / "+(s.Total/1000000)+" MB";bars[i].Value=s.Total>0?Math.Min(100,(int)(s.Received*100/s.Total)):LocalTranslation.ModelInstalled(m.Id)?100:0;installs[i].Enabled=removes[i].Enabled=!busy;removes[i].Visible=Directory.Exists(m.Folder);}backend.Enabled=!busy;}
}
