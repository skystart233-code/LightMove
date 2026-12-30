using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using grapher.CurveEditing;
using grapher.Models.Mouse;
class HomeAcceptance
{
    static string root;
    static int pass;
    static void Check(bool ok,string label) { if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);pass++; }
    static Control Find(Control form,string name)=>form.Controls.Find(name,true).Single();
    static void Click(Control form,string name)=>((Button)Find(form,name)).PerformClick();
    static void Pump(){for(int i=0;i<4;i++)Application.DoEvents();}
    static void Shot(Form f,string name)
    {
        Pump();using(var bmp=new Bitmap(f.Width,f.Height))
        {f.DrawToBitmap(bmp,f.ClientRectangle);bmp.Save(Path.Combine(root,name+".png"));}
    }
    static object Invoke(object o,string name,params object[] args)=>o.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(o,args);
    static bool Same(string a,string b)
    {
        var x=DriverConfig.Convert(a).Item1;var y=DriverConfig.Convert(b).Item1;
        return Newtonsoft.Json.Linq.JToken.DeepEquals(x.ToJObject(),y.ToJObject());
    }
    [STAThread] static int Main(string[] args)
    {
        try
        {
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
            var state=Path.Combine(root,Guid.NewGuid().ToString("N"));
            var neutral=new Profile();var user=new List<string>();var trial=new List<string>();
            var fast=RustCore.Preset(2);var preset=RustCore.Calibrate(Enumerable.Repeat(1.6,20).ToArray(),Enumerable.Repeat(19.0,22).ToArray(),1);
            Check(fast.Points.Count==6&&Math.Abs(fast.Points.Last().Y-2.2)<.001,"Rust preset");
            Check(preset.Points[1].X>1&&preset.Points.Last().X<30,"personal calibration");
            Check(RustCore.MatchApp("Rhino","rhino.exe=0")==0,"application match");
            double moved,saved;
            Check(RustCore.Distance(1600,2,800,out moved,out saved)&&Math.Abs(saved-.0254)<1e-8,"distance estimate");
            Check(RustCore.Remaining(10,15010)==0,"trial expiry");
            using(var f=new CurveEditorForm(neutral,p=>{user.Add(CurveProfile.Signature(p));return Task.CompletedTask;},state))
            {
                f.ApplyTemporary=p=>{trial.Add(CurveProfile.Signature(p));return Task.CompletedTask;};
                f.StartPosition=FormStartPosition.Manual;f.Opacity=0;f.ShowInTaskbar=false;f.Show();Pump();
                var sw=(FeelSwitch)Find(f,"HomeSwitch");
                Check(sw.Neutral&&!sw.Checked&&Find(f,"SimpleHome").Visible,"1x state");
                Shot(f,"home-neutral");
                var initialSize=f.Size;
                Click(f,"Advanced");Pump();Check(!Find(f,"SimpleHome").Visible&&Find(f,"BackToHome").Visible,"advanced page");
                Shot(f,"advanced");Click(f,"BackToHome");Pump();
                Check(Find(f,"SimpleHome").Visible,"home page");
                Check(f.Size==initialSize,"restore home dimensions");
                using(var timer=new Timer{Interval=220})
                {
                    string action="CancelTrial";
                    timer.Tick+=(s,e)=>{
                        var dlg=Application.OpenForms.Cast<Form>().FirstOrDefault(w=>w!=f);
                        if(dlg==null)return;
                        timer.Stop();Shot(dlg,action);Click(dlg,action);
                    };
                    timer.Start();Click(f,"Trial0");Pump();
                    Check(trial.Count==2&&trial.Last()==CurveProfile.Signature(neutral)&&user.Count==0,"cancel restores, no permanent write");
                    action="KeepTrial";timer.Start();Click(f,"Trial1");Pump();
                    Check(user.Count==1&&sw.Checked&&!sw.Neutral,"accepted profile");
                    Check(Find(f,"Trial1").Text.Contains("✓"),"current preset highlighted");
                    f.SetShakeCursorState(true);f.UpdateLiveSample(new LiveMouseSample{TimestampUtc=DateTime.UtcNow,SpeedX=22,SpeedY=22},DateTime.UtcNow);
                    Shot(f,"home-active");
                    if(args.Contains("--timeout"))
                    {
                        var before=user.Last();var time=System.Diagnostics.Stopwatch.StartNew();Click(f,"Trial2");Pump();Console.WriteLine("trial ms="+time.ElapsedMilliseconds+" calls="+trial.Count+" user="+user.Count);Check(time.ElapsedMilliseconds>=14900&&time.ElapsedMilliseconds<18000,"15s actual elapsed");
                        Check(Same(trial.Last(),before)&&user.Count==1,"actual 15s UI timeout restored");
                    }
                }
                if(args.Contains("--timeout"))
                {
                    int phase=0;int users=user.Count;
                    using(var automation=new Timer{Interval=150})
                    {
                        automation.Tick+=(s,e)=>{
                            var dlg=Application.OpenForms.Cast<Form>().FirstOrDefault(w=>w!=f);if(dlg==null)return;
                            var go=dlg.Controls.Find("StartSample",true).SingleOrDefault() as Button;
                            if(go!=null)
                            {
                                if(go.Enabled && phase==0){Shot(dlg,"calibrate");Click(dlg,"StartSample");phase=1;}
                                else if(go.Enabled && phase==1){Click(dlg,"StartSample");phase=2;}
                                else if(!go.Enabled)Invoke(f,"OnMotion",phase==1?2.0:25.0,50.0);
                            }
                            else if(dlg.Controls.Find("KeepTrial",true).Length>0)
                            {automation.Stop();phase=3;Click(dlg,"KeepTrial");}
                        };
                        automation.Start();Click(f,"Calibrate");Pump();
                        Check(phase==3&&user.Count==users+1,"guided two-step calibration and keep");
                    }
                }
                foreach(string action in new[]{"Dpi","Rules"})
                {
                    using(var timer=new Timer{Interval=160})
                    {
                        timer.Tick+=(s,e)=>{
                            var dlg=Application.OpenForms.Cast<Form>().FirstOrDefault(w=>w!=f);if(dlg==null)return;
                            timer.Stop();var box=dlg.Controls.OfType<Panel>().SelectMany(x=>x.Controls.OfType<TextBox>()).Single();
                            if(action=="Dpi"){box.Text="1600";Shot(dlg,"dpi");Click(dlg,"SaveDpi");}
                            else{box.Text="Rhino.exe";Click(dlg,"AddRule");Shot(dlg,"rules");Click(dlg,"SaveRules");}
                        };
                        timer.Start();Click(f,action);Pump();
                    }
                }
                Invoke(f,"OnMotion",26.0,1600.0);Invoke(f,"SaveHome");
                var conf=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(state+".home"));
                Check((int)conf["Dpi"]==1600&&(double)conf["Moved"]>0&&(double)conf["Saved"]>0,"distance persisted");
                Check((int)conf["Rules"]["Rhino"]==1,"rule persisted");
                int writes=user.Count;
                ((Task)Invoke(f,"SwitchRule",2)).GetAwaiter().GetResult();
                ((Task)Invoke(f,"SwitchRule",-1)).GetAwaiter().GetResult();
                Check(Same(trial.Last(),user.Last())&&writes==user.Count,"rule round trip without permanent writes");
                Check(!File.Exists(state+".comparison"),"comparison clear");
                f.ToggleComparisonAsync().GetAwaiter().GetResult();Pump();
                Check(!sw.Checked&&File.Exists(state+".comparison"),"comparison pauses");
                f.ToggleComparisonAsync().GetAwaiter().GetResult();Pump();
                Check(sw.Checked&&!File.Exists(state+".comparison"),"comparison resumes");
                Check(f.EndAppRuleForExit().GetAwaiter().GetResult(),"safe tray exit without rule");
                ((Task)Invoke(f,"SwitchRule",0)).GetAwaiter().GetResult();
                Check(f.EndAppRuleForExit().GetAwaiter().GetResult()&&Same(trial.Last(),user.Last()),"tray exit restores rule");
                int attempts=0;
                f.ApplyTemporary=p=>{if(++attempts==1)throw new IOException("mock rejection");trial.Add(CurveProfile.Signature(p));return Task.CompletedTask;};
                ((Task)Invoke(f,"SwitchRule",2)).GetAwaiter().GetResult();
                Check(attempts==2 && Same(trial.Last(),user.Last())&&f.Enabled,"failed switch falls back");
                f.ApplyTemporary=p=>{throw new IOException("mock restoration failure");};
                ((Task)Invoke(f,"SwitchRule",1)).GetAwaiter().GetResult();Pump();
                Check(!sw.Enabled&&Find(f,"Revert").Enabled,"failure does not claim success");
                Shot(f,"recovery-warning");
                f.Close();
            }
            using(var f=new CurveEditorForm(DriverConfig.Convert(user.Last()).Item1.profiles[0],p=>Task.CompletedTask,state))
            {
                f.ShowInTaskbar=false;f.Opacity=0;f.Show();Pump();
                var sw=(FeelSwitch)Find(f,"HomeSwitch");
                var reopened=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(state+".home"));
                Check((int)reopened["Dpi"]==1600&&sw.Checked,"reopen with saved settings");
                f.UpdateLiveSample(new LiveMouseSample{TimestampUtc=DateTime.UtcNow,SpeedX=12,SpeedY=12},DateTime.UtcNow);
                Shot(f,"overview");
                var min=f.MinimumSize;f.Size=min;Pump();Shot(f,"minimum");
                Check(sw.Width>300&&Find(f,"SimpleHome").Visible,"small window with scroll");
                f.Close();
            }
            Console.WriteLine("TOTAL "+pass);return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
