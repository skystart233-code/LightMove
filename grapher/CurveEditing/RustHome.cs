#if LIGHTMOVE_RUST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json;
namespace grapher.CurveEditing
{
    public sealed partial class CurveEditorForm
    {
        public Func<Profile,Task> ApplyTemporary {get;set;}
        EditorViewport homeView;
        Control editorView,editorFooter;
        Panel page;
        FeelSwitch homeSwitch;
        Label distanceTitle,modeLabel,distanceLabel,distanceNote,rulesNote,homeMessage;
        Button dpiButton,revertButton;
        Button[] levels;
        StudioCheckBox shake;
        Trace trace;
        bool neutralCurve,dialogOpen,quitting,uncertain;
        Timer homeTimer;
        readonly Stopwatch uptime=Stopwatch.StartNew();
        static readonly string[] Names={"精细办公","均衡顺手","快速跨屏","原速"};
        double scaleHome;
        int appMode=-1,candidate=-1;
        long since,savedAt;
        HomeState homeState=new HomeState();
        string HomePath=>statePath+".home";
        string ruleText="",activeApp="";
        bool changedToday;
        Func<double,double> actualGain;
        class HomeState
        {
            public int Dpi;
            public string Day="";
            public double Moved,Saved;
            public Dictionary<string,int> Rules=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            public string Baseline;
        }
        int Unit(double value)=>(int)Math.Round(value*scaleHome);
        Label CopyLabel(Control p,string text,float size,Color color,bool bold=false)
        {
            var l=new Label{Text=text,BackColor=p.BackColor,ForeColor=color,Font=new Font(LightTheme.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular),
                TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false};p.Controls.Add(l);return l;
        }
        Button ActionButton(Control p,string name,string text,Action act,bool primary=false)
        {
            var b=ButtonFor(text,110);b.Name=name;b.BackColor=primary?LightTheme.Accent:p.BackColor;
            b.ForeColor=primary?Color.White:LightTheme.Accent;
            b.Click+=(s,e)=>act();p.Controls.Add(b);return b;
        }
        RoundedCard Card()
        {
            var card=new RoundedCard{BackColor=Color.White};page.Controls.Add(card);return card;
        }
        void InitDashboard(Control viewport,Control footer)
        {
            editorView=viewport;editorFooter=footer;
            using(var g=CreateGraphics())scaleHome=g.DpiX/96.0;
            homeView=new EditorViewport{Name="SimpleHome",Dock=DockStyle.Fill};
            page=new Panel{MinimumSize=new Size(748,634),BackColor=LightTheme.Page};
            homeView.Controls.Add(page);Controls.Add(homeView);homeView.BringToFront();
            var title=CopyLabel(page,"鼠标手感",21,LightTheme.Ink,true);
            var sub=CopyLabel(page,"慢移稳准，轻扫跨屏。",10,LightTheme.Secondary);
            var prefs=ActionButton(page,"HomeSettings","偏好设置",()=>DesktopSettingsRequested?.Invoke(this,EventArgs.Empty));
            var advanced=ActionButton(page,"Advanced","高级曲线  ›",()=>ShowEditor(true));
            var motion=Card();homeSwitch=new FeelSwitch{Name="HomeSwitch",BackColor=Color.White,Font=new Font(LightTheme.FontFamily,9)};
            homeSwitch.Click+=async(s,e)=>await ToggleComparisonAsync();motion.Controls.Add(homeSwitch);
            modeLabel=CopyLabel(motion,"",10,LightTheme.Secondary);
            trace=new Trace{BackColor=Color.White,AccessibleName="当前手感与实时红点"};motion.Controls.Add(trace);
            var metrics=Card();
            distanceTitle=CopyLabel(metrics,"今日预计少移动",10,LightTheme.Secondary);
            distanceLabel=CopyLabel(metrics,"—",19,LightTheme.Ink,true);
            distanceNote=CopyLabel(metrics,"",9,LightTheme.Muted);
            dpiButton=ActionButton(metrics,"Dpi","设置鼠标 DPI",EditDistance);
            var choose=Card();
            var presetTitle=CopyLabel(choose,"选择手感",12,LightTheme.Ink,true);
            var hint=CopyLabel(choose,"点选试用 15 秒，未确认会自动还原。",9.5f,LightTheme.Secondary);
            levels=Enumerable.Range(0,3).Select(i=>{
                var b=ActionButton(choose,"Trial"+i,Names[i],()=>{});
                b.Click+=async(s,e)=>await QuickTrial(i);
                b.BackColor=LightTheme.SurfaceAlt;b.ForeColor=LightTheme.Ink;return b;
            }).ToArray();
            var calibrate=ActionButton(choose,"Calibrate","校准我的手感",StartCalibration,true);
            var extras=Card();
            var shakeTitle=CopyLabel(extras,"摇晃放大指针",11,LightTheme.Ink,true);
            var shakeSub=CopyLabel(extras,"快速来回摇晃找回指针，拖动时暂停。",9.5f,LightTheme.Secondary);
            shake=new StudioCheckBox{Name="HomeShake",AutoCheck=false,AutoSize=false,BackColor=Color.White,Cursor=Cursors.Hand,AccessibleName="摇晃放大指针"};
            shake.Click+=(s,e)=>ShakeCursorToggleRequested?.Invoke(this,EventArgs.Empty);extras.Controls.Add(shake);
            var appTitle=CopyLabel(extras,"按应用切换",11,LightTheme.Ink,true);
            rulesNote=CopyLabel(extras,"",9.5f,LightTheme.Secondary);
            var ruleButton=ActionButton(extras,"Rules","管理规则  ›",ManageRules);
            var line=new Panel{BackColor=LightTheme.Grid};extras.Controls.Add(line);
            homeMessage=CopyLabel(page,"",9.5f,LightTheme.Muted);
            revertButton=ActionButton(page,"Revert","恢复初始手感",RestoreBaseline);
            Action arrange=()=>{
                double w=Math.Min(1000,page.Width/scaleHome-64),l=(page.Width/scaleHome-w)/2;
                double t=Math.Max(0,Math.Min(48,(page.Height/scaleHome-634)*.24));
                double m=Math.Round(w*.61),r=w-m-16;
                Action<Control,double,double,double,double> at=(c,x,y,a,b)=>c.SetBounds(Unit(x),Unit(y),Unit(a),Unit(b));
                at(title,l-3,t+7,300,43);at(sub,l,t+52,300,26);
                at(prefs,l+w-227,t+20,104,40);at(advanced,l+w-114,t+20,114,40);
                at(motion,l,t+98,m,176);at(metrics,l+m+16,t+98,r,176);
                at(homeSwitch,8,9,m-16,72);at(trace,26,86,m-52,49);at(modeLabel,24,139,m-48,25);
                at(distanceTitle,22,18,r-44,24);at(distanceLabel,20,45,r-40,48);
                at(distanceNote,22,94,r-42,24);at(dpiButton,12,124,136,38);
                at(choose,l,t+290,w,134);at(presetTitle,24,14,150,28);at(hint,24,43,w-48,24);
                double bw=(w-246)/3;
                for(int i=0;i<3;i++)at(levels[i],24+i*bw,78,bw-8,40);
                at(calibrate,w-194,78,170,40);
                at(extras,l,t+440,w,144);at(shakeTitle,24,10,w-180,26);at(shakeSub,24,36,w-174,24);
                at(shake,w-116,14,94,42);at(line,24,71,w-48,1);
                at(appTitle,24,82,w-180,26);at(rulesNote,24,108,w-174,24);
                at(ruleButton,w-136,87,120,40);at(homeMessage,l+2,t+592,w-160,34);
                at(revertButton,l+w-144,t+592,144,36);
            };
            page.Tag=arrange; page.SizeChanged+=(s,e)=>{if(homeTimer!=null)arrange();};
            LoadHome();if(!File.Exists(HomePath)&&liveProvider!=null)SaveHome();
            Shown+=(s,e)=>{arrange();RefreshHome();};
            homeTimer=new Timer{Interval=250};homeTimer.Tick+=async(s,e)=>await OnHomeTick();
            HandleCreated+=(s,e)=>RegisterEscape();
            HandleDestroyed+=(s,e)=>{if(hotkey)UnregisterHotKey(registeredHandle,HotkeyId);hotkey=false;};
            if(IsHandleCreated)RegisterEscape();
            RustCore.Motion+=OnMotion;FormClosing+=HomeClosing;homeTimer.Start();
            ClientSize=new Size(900,724);MinimumSize=new Size(790,540);
        }
        Rectangle homeBounds;
        void ShowEditor(bool show)
        {
            if(applying||show&&(appMode>=0||uncertain))return;
            SuspendLayout();editorFooter.Visible=editorView.Visible=show;homeView.Visible=!show;
            if(show)
            {
                editorView.BringToFront();
                if(WindowState==FormWindowState.Normal)
                {
                    homeBounds=Bounds;
                    var area=Screen.FromControl(this).WorkingArea;
                    Size=new Size(Math.Min(area.Width-20,Math.Max(Width,Unit(1100))),Math.Min(area.Height-20,Math.Max(Height,Unit(875))));
                    if(Right>area.Right||Bottom>area.Bottom)CenterToScreen();
                }
                reserveCanvasSpace?.Invoke();
            }
            else
            {
                if(!homeBounds.IsEmpty && WindowState==FormWindowState.Normal)
                {
                    var area=Screen.FromControl(this).WorkingArea;
                    if(area.Contains(homeBounds))Bounds=homeBounds;
                    else {Size=homeBounds.Size;CenterToScreen();}
                    homeBounds=Rectangle.Empty;
                }
                homeView.BringToFront();((Action)page.Tag)();RefreshHome();
            }
            ResumeLayout(true);
        }
        static bool IsOriginalSpeed(AccelArgs a)
        {
            if(a.mode==AccelMode.noaccel)return true;
            if(a.mode!=AccelMode.lut||a.gain||a.length<4||a.data==null||a.length>a.data.Length)return false;
            for(int i=1;i<a.length;i+=2)if(Math.Abs(a.data[i]-1)>1e-6)return false;
            return RustCore.IsNeutral(CurveProfile.Import(a));
        }
        void SetActualCurve(Profile p)
        {
            actualGain=CurveProfile.Sampler(p.argsX);
            bool standard=p.outputDPI==1000&&p.yxOutputDPIRatio==1&&p.lrOutputDPIRatio==1&&p.udOutputDPIRatio==1;
            neutralCurve=standard&&IsOriginalSpeed(p.argsX)&&IsOriginalSpeed(p.argsY)
                &&p.rotation==0&&p.snap==0&&p.maximumSpeed==0&&p.minimumSpeed==0;
            metricCompatible=standard&&p.inputSpeedArgs.combineMagnitudes;
            if(trace!=null)trace.Set(actualGain,CurveProfile.Import(p.argsX).Points.Last().X);
            if(levels!=null)
            {
                for(int i=0;i<levels.Length;i++)
                {
                    bool selected=false;
                    if(p.argsX.mode==AccelMode.lut && p.argsX.length<=256 && p.argsX.IsEquivalentTo(p.argsY))
                    {
                        var expected=CurveProfile.Export(RustCore.Preset(i),p.argsX);
                        selected=expected.IsEquivalentTo(p.argsX);
                    }
                    levels[i].Text=(selected?"✓  ":"")+Names[i];
                    levels[i].BackColor=selected?LightTheme.AccentSoft:LightTheme.SurfaceAlt;
                    levels[i].ForeColor=selected?LightTheme.Accent:LightTheme.Ink;
                }
            }
        }
        void RefreshHome()
        {
            if(homeView==null||homeView.IsDisposed)return;
            bool neutral=neutralCurve&&!comparison.Paused&&appMode<0;
            foreach(var sw in new[]{feelSwitch,homeSwitch})
            {
                if(sw.Neutral!=neutral){sw.Neutral=neutral;sw.Invalidate();}
                sw.Checked=!uncertain&&!neutralCurve&&!comparison.Paused;
                sw.AccessibleName=neutral?"当前原速，点击试用均衡手感":sw.Checked?"轻移已开启，点击对比原速":"原速对比中，点击恢复轻移";
            }
            if(neutral&&!dirty)editState.Text="● 当前为原速，请选择手感";
            if(!homeView.Visible)return;
            shake.Checked=shakeCursorSwitch.Checked;shake.Text=shake.Checked?"已开启":"已关闭";
            trace.Position=canvas.LiveSpeed;
            modeLabel.Text=applying?"正在核对驱动，请稍候…":(appMode>=0?Names[appMode]+"  ·  ":"")+
                (canvas.LiveMoving?"实时倍率  "+actualGain(canvas.LiveSpeed).ToString("0.00")+"×":"移动鼠标，观察红点和倍率");
            rulesNote.Text=blocked?"自动切换已暂停，重新保存规则即可开启。":appMode>=0?activeApp+"  ·  "+Names[appMode]:homeState.Rules.Count==0?"为不同软件指定手感，离开后自动还原。":
                homeState.Rules.Count+" 条规则"+(comparison.Paused?"  ·  原速对比时暂停":dirty?"  ·  编辑时暂停":"  ·  在后台自动切换");
            if(uncertain){modeLabel.Text="驱动状态未确认，请恢复初始手感";modeLabel.ForeColor=LightTheme.Live;}else modeLabel.ForeColor=LightTheme.Secondary;
            homeSwitch.Enabled=!applying&&appMode<0&&!uncertain;
            if(homeSwitch.Busy!=applying){homeSwitch.Busy=applying;homeSwitch.Invalidate();}
            foreach(var b in levels)b.Enabled=homeSwitch.Enabled;

            if(uncertain!=homeSwitch.HasUnverifiedState)
            {homeSwitch.HasUnverifiedState=uncertain;homeSwitch.Invalidate();}
            homeMessage.Text=uncertain?"恢复未确认，请立即重试恢复初始手感。":comparison.RecoveryError??
                (dirty?"有未保存的曲线，点「高级曲线」继续编辑。":hotkey?"Ctrl + Alt + F9  随时切回原速":"快捷键不可用，可用上方开关切回原速。");
            if(!string.IsNullOrEmpty(notice)&&uptime.ElapsedMilliseconds<noticeUntil&&!uncertain)homeMessage.Text=notice;
            homeMessage.ForeColor=uncertain?LightTheme.Live:LightTheme.Muted;
        }
        sealed class Trace:Control
        {
            readonly double[] values=new double[129];
            double extent=60,lo=.9,hi=2,position;
            public Trace(){DoubleBuffered=true;ResizeRedraw=true;}
            public double Position{set{if(position!=value){position=value;Invalidate();}}}
            public void Set(Func<double,double> sample,double max)
            {
                extent=Math.Max(.25,max);for(int i=0;i<values.Length;i++)values[i]=sample(i*extent/128);
                lo=Math.Min(.85,values.Min()-.1);hi=Math.Max(1.35,values.Max()+.1);Invalidate();
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                if(Width<16||Height<10)return;
                var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
                float u=g.DpiX/96,edge=8*u;
                Func<double,float> y=v=>edge+(float)((hi-v)/(hi-lo))*(Height-2*edge);
                var points=values.Select((v,i)=>new PointF(edge+(Width-edge*2)*i/128f,y(v))).ToArray();
                using(var guide=new Pen(LightTheme.Rule,u){DashStyle=DashStyle.Dash})g.DrawLine(guide,edge,y(1),Width-edge,y(1));
                using(var pen=new Pen(LightTheme.Accent,2.2f*u){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLines(pen,points);
                double k=Math.Min(128,Math.Max(0,position/extent*128));
                int n=Math.Min(127,(int)k);float x=edge+(Width-2*edge)*(float)k/128;
                float py=y(values[n]+(values[n+1]-values[n])*(k-n));
                using(var halo=new SolidBrush(Color.FromArgb(32,LightTheme.Live)))g.FillEllipse(halo,x-edge,py-edge,edge*2,edge*2);
                using(var dot=new SolidBrush(LightTheme.Live))g.FillEllipse(dot,x-u*4,py-u*4,u*8,u*8);
            }
        }

        private string notice;
        private long noticeUntil;
        private void Notify(string text)
        {
            notice=text;noticeUntil=uptime.ElapsedMilliseconds+6000;
            status.Text=text;RefreshHome();
        }
        private void LoadHome()
        {
            try
            {
                if(File.Exists(HomePath))
                {
                    homeState=JsonConvert.DeserializeObject<HomeState>(File.ReadAllText(HomePath))??new HomeState();
                    if(homeState.Rules==null)homeState.Rules=new Dictionary<string,int>();
                    homeState.Rules=new Dictionary<string,int>(homeState.Rules,StringComparer.OrdinalIgnoreCase);
                    if(homeState.Rules.Any(entry=>entry.Value<0||entry.Value>3))homeState.Rules.Clear();
                    if(homeState.Dpi<100||homeState.Dpi>64000)homeState.Dpi=0;
                    RebuildRules();
                }
            }
            catch {homeState=new HomeState();notice="本地偏好无法读取，已暂停规则。";noticeUntil=12000;}
            if(string.IsNullOrEmpty(homeState.Baseline))homeState.Baseline=CurveProfile.Signature(originalProfile);
            UpdateDay();ShowDistance();
        }
        private bool SaveHome()
        {
            try
            {
                string tmp=HomePath+".new";
                File.WriteAllText(tmp,JsonConvert.SerializeObject(homeState));
                if(File.Exists(HomePath))File.Replace(tmp,HomePath,null);else File.Move(tmp,HomePath);
                savedAt=uptime.ElapsedMilliseconds;changedToday=false;return true;
            }
            catch {notifySaveError=true;return false;}
        }
        private bool notifySaveError;
        private void UpdateDay()
        {
            string day=DateTime.Today.ToString("yyyy-MM-dd");
            if(day!=homeState.Day){homeState.Day=day;homeState.Saved=homeState.Moved=0;}
        }
        private void ShowDistance()
        {
            bool known=homeState.Dpi>0;
            distanceTitle.Text=known?(homeState.Saved<0?"今日预计多移动":"今日预计少移动"):"鼠标行程";
            distanceLabel.Text=known?Math.Abs(homeState.Saved).ToString("0.00")+" m":"未开启";
            distanceNote.Text=known?"估算行程 "+homeState.Moved.ToString("0.00")+" m · 对比 1×":"设置 DPI，估算每天少挪多远";
            if(known && !metricCompatible)distanceNote.Text="当前分轴或特殊倍率，暂停统计";
            dpiButton.Text=known?homeState.Dpi+" DPI  ·  调整":"设置鼠标 DPI";
        }
        private List<double> sampleBuffer;
        private void OnMotion(double velocity,double counts)
        {
            if(sampleBuffer!=null)
            {
                if(velocity>0 && sampleBuffer.Count<60000)sampleBuffer.Add(velocity);
                return;
            }
            if(applying||homeState.Dpi==0||actualGain==null||uncertain||!metricCompatible)return;
            double moved,saved;
            if(RustCore.Distance(counts,actualGain(velocity),homeState.Dpi,out moved,out saved))
            {
                homeState.Moved+=moved;homeState.Saved+=saved;changedToday=true;
            }
        }
        private bool metricCompatible;
        private Form Sheet(string title,int h,out Panel content)
        {
            var f=new StudioForm{BackColor=Color.White,Font=Font,Text=title,StartPosition=FormStartPosition.CenterParent,
                AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(500,h+44),MinimizeBox=false,MaximizeBox=false,Resizable=false,ShowInTaskbar=false};
            ModernWindow.Attach(f);
            content=new Panel{Dock=DockStyle.Fill,BackColor=Color.White};f.Controls.Add(content);
            CopyLabel(content,title,16,LightTheme.Ink,true).SetBounds(26,8,449,40);
            return f;
        }
        private DialogResult Present(Form f)
        {
            bool wasOpen=dialogOpen;dialogOpen=true;
            try
            {
                f.Scale(new SizeF((float)scaleHome,(float)scaleHome));return f.ShowDialog(this);
            }
            finally{dialogOpen=wasOpen;}
        }
        private void EditDistance()
        {
            using(var f=Sheet("鼠标行程估算",292,out var p))
            {
                CopyLabel(p,"填写鼠标硬件 DPI。只保存在本机，留空会关闭统计。",10,LightTheme.Secondary).SetBounds(26,52,450,32);
                var value=new TextBox{Text=homeState.Dpi==0?"":homeState.Dpi.ToString(),Font=new Font(Font.FontFamily,13),MaxLength=5};
                value.SetBounds(29,100,150,34);p.Controls.Add(value);
                CopyLabel(p,"DPI   ·   100 – 64000",10,LightTheme.Secondary).SetBounds(194,97,260,34);
                var hint=CopyLabel(p,"根据输出位移和当前倍率反推，仅估算单只鼠标的行程。\n分轴或特殊倍率时暂停。修改 DPI 会清空今日统计。",9.5f,LightTheme.Muted);
                hint.SetBounds(26,144,450,64);
                var save=ActionButton(p,"SaveDpi","保存",()=>{
                    int dpi=0;
                    if(value.Text.Trim().Length!=0&&(!int.TryParse(value.Text,out dpi)||dpi<100||dpi>64000))
                    {hint.Text="请输入 100 到 64000 之间的整数。";hint.ForeColor=LightTheme.Live;return;}
                    if(homeState.Dpi!=dpi){homeState.Dpi=dpi;homeState.Moved=homeState.Saved=0;}
                    SaveHome();ShowDistance();f.DialogResult=DialogResult.OK;
                },true);
                save.SetBounds(343,225,128,42);f.AcceptButton=save;
                ActionButton(p,"Cancel","取消",()=>f.Close()).SetBounds(225,225,98,42);Present(f);
            }
        }
        private void RebuildRules(){ruleText=string.Join("\n",homeState.Rules.Select(e=>e.Key+"="+e.Value));}
        private void ManageRules()
        {
            if(appMode>=0||applying)return;
            using(var f=Sheet("按应用切换",390,out var p))
            {
                CopyLabel(p,"指定应用保持前台约两秒后切换，离开后恢复原来的手感。",9.5f,LightTheme.Secondary).SetBounds(26,48,454,32);
                var name=new TextBox{MaxLength=128};name.SetBounds(28,99,197,30);p.Controls.Add(name);
                var box=new StudioComboBox{DropDownStyle=ComboBoxStyle.DropDownList};box.Items.AddRange(Names);
                box.SelectedIndex=1;box.SetBounds(236,97,127,30);p.Controls.Add(box);
                var list=new ListBox{BorderStyle=BorderStyle.None,BackColor=LightTheme.Page,IntegralHeight=false};
                list.SetBounds(28,148,444,126);p.Controls.Add(list);
                var draft=new Dictionary<string,int>(homeState.Rules,StringComparer.OrdinalIgnoreCase);
                var hint=CopyLabel(p,"输入进程名，如 Photoshop.exe。规则保存在本机。",9,LightTheme.Muted);
                hint.SetBounds(26,278,450,33);
                Action populate=()=>{list.Items.Clear();foreach(var item in draft)list.Items.Add("  "+item.Key+"     ·     "+Names[item.Value]);};populate();
                ActionButton(p,"AddRule","添加",()=>{
                    string key=name.Text.Trim();
                    if(key.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))key=key.Substring(0,key.Length-4);
                    if(RustCore.MatchApp(key,key+"="+box.SelectedIndex)!=box.SelectedIndex||key.Contains("=")||draft.Count>=100&&!draft.ContainsKey(key))
                    {hint.Text="请输入有效的应用文件名，最多 100 条。";return;}
                    draft[key]=box.SelectedIndex;populate();name.Clear();
                }).SetBounds(374,90,100,40);
                ActionButton(p,"DeleteRule","移除所选",()=>{
                    if(list.SelectedIndex>=0){draft.Remove(draft.Keys.ElementAt(list.SelectedIndex));populate();}
                }).SetBounds(16,324,110,40);
                ActionButton(p,"SaveRules","保存规则",()=>{
                    homeState.Rules=draft;RebuildRules();SaveHome();blocked=false;f.DialogResult=DialogResult.OK;
                },true).SetBounds(336,324,136,40);
                Present(f);
            }
        }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint id);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        private const int HotkeyId=0x453;
        private bool hotkey, emergency, blocked;
        private IntPtr registeredHandle;
        private void RegisterEscape()
        {
            if(liveProvider==null||hotkey)return;
            registeredHandle=Handle;
            hotkey=RegisterHotKey(registeredHandle,HotkeyId,0x4003,0x78);
        }
        protected override void WndProc(ref Message msg)
        {
            if(msg.Msg==0x312 && msg.WParam.ToInt32()==HotkeyId)
            {
                emergency=true;blocked=true;
                if(trialSheet!=null)trialSheet.Close();
                return;
            }
            base.WndProc(ref msg);
        }
        private static string CurrentApp()
        {
            uint id;GetWindowThreadProcessId(GetForegroundWindow(),out id);
            if(id==0)return "";
            try{using(var process=Process.GetProcessById((int)id))return process.ProcessName;}
            catch{return "";}
        }
        private Profile Actual => comparison.Paused?FeelComparison.Neutral(source):CurveProfile.Copy(source);
        private Profile WithCurve(CurveModel model)
        {
            var profile=CurveProfile.Copy(source);
            profile.argsX=CurveProfile.Export(model,profile.argsX);
            profile.argsY=CurveProfile.Export(model,profile.argsY);return profile;
        }
        private Task Temporary(Profile p) => (ApplyTemporary??throw new InvalidOperationException("临时驱动接口不可用。"))(p);
        private async Task SwitchRule(int target)
        {
            applying=true;Enabled=false;
            try
            {
                var next=target<0?Actual:target==3?FeelComparison.Neutral(source):WithCurve(RustCore.Preset(target));
                await Temporary(next);appMode=target;SetActualCurve(next);
                if(target<0)UpdateAppliedReference();
            }
            catch(Exception ex)
            {
                blocked=true;
                try{await Temporary(Actual);appMode=-1;UpdateAppliedReference();}
                catch{appMode=-1;uncertain=true;}
                Notify("自动切换暂停，"+ex.Message);
            }
            finally{Enabled=true;applying=false;RefreshHome();}
        }
        private async Task OnHomeTick()
        {
            if(IsDisposed||quitting)return;
            UpdateDay();ShowDistance();
            if(changedToday && uptime.ElapsedMilliseconds-savedAt>30000){savedAt=uptime.ElapsedMilliseconds;SaveHome();}
            if(notifySaveError){notifySaveError=false;Notify("偏好保存失败，请检查所在目录的写入权限。");}
            if(applying)return;
            if(emergency)
            {
                emergency=false;blocked=true;
                if(appMode>=0)await SwitchRule(-1);
                if(uncertain)
                {
                    try{applying=true;await Temporary(FeelComparison.Neutral(source));Notify("已临时恢复原速，请检查初始手感。");}
                    catch(Exception ex){Notify("恢复失败，"+ex.Message);}
                    finally{applying=false;}
                }
                else if(!comparison.Paused&&!neutralCurve)await ToggleComparisonAsync();
                if(!uncertain)Notify(comparison.Paused||neutralCurve?"已切回原速，应用规则暂停。":"切回原速失败，请检查驱动。");return;
            }
            if(dialogOpen||blocked||uncertain||ApplyTemporary==null||ruleText.Length==0&&appMode<0)return;
            string app=CurrentApp();
            int target=dirty||comparison.Paused||editorView.Visible?-1:RustCore.MatchApp(app,ruleText);
            if(target==appMode){candidate=target;return;}
            if(candidate!=target){candidate=target;since=uptime.ElapsedMilliseconds;return;}
            if(uptime.ElapsedMilliseconds-since<(target<0?450:1750))return;
            activeApp=app;await SwitchRule(target);
        }
        public async Task<bool> EndAppRuleForExit()
        {
            if(applying || dialogOpen)return false;
            if(appMode>=0 && !uncertain)await SwitchRule(-1);
            if(uncertain)
            {
                Show();WindowState=FormWindowState.Normal;Activate();ShowEditor(false);
                return MessageBox.Show(this,"无法确认当前驱动手感。退出后可能继续生效，仍要退出吗？","退出轻移",
                    MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes;
            }
            return appMode<0;
        }
        private async void HomeClosing(object sender,FormClosingEventArgs e)
        {
            if(applying||quitting)return;
            if(appMode>=0&&!uncertain)
            {
                e.Cancel=true;await SwitchRule(-1);
                if(!uncertain&&!IsDisposed)BeginInvoke((Action)Close);
                return;
            }
            if(changedToday)SaveHome();
        }
        private void DisposeDashboard()
        {
            if(quitting)return;quitting=true;
            RustCore.Motion-=OnMotion;homeTimer?.Dispose();
            if(hotkey)UnregisterHotKey(registeredHandle,HotkeyId);
            hotkey=false;if(changedToday)SaveHome();
        }

        private Form trialSheet;
        private bool ConfirmTrial(string label)
        {
            using(var f=Sheet("试试现在的手感",232,out var p))
            using(var countdown=new Timer{Interval=100})
            {
                trialSheet=f;
                var remaining=CopyLabel(p,"",11,LightTheme.Accent,true);
                remaining.SetBounds(26,49,450,38);
                CopyLabel(p,"慢慢点一个小目标，再快速横扫。按 Esc 可立即还原。",10,LightTheme.Secondary).SetBounds(26,91,452,42);
                long start=uptime.ElapsedMilliseconds;
                var cancel=ActionButton(p,"CancelTrial","还原",()=>f.Close());
                cancel.SetBounds(164,158,134,44);f.CancelButton=cancel;
                var keep=ActionButton(p,"KeepTrial","保留手感",()=>{
                    if(RustCore.Remaining(start,uptime.ElapsedMilliseconds)>0&&!emergency)f.DialogResult=DialogResult.OK;
                    else f.Close();
                },true);
                keep.SetBounds(310,158,158,44);
                Action update=()=>{
                    int left=RustCore.Remaining(start,uptime.ElapsedMilliseconds);
                    remaining.Text=label+"  ·  "+left+" 秒后自动还原";
                    if(left==0||emergency)f.Close();
                };
                countdown.Tick+=(s,e)=>update();
                update();countdown.Start();
                try{return !emergency&&Present(f)==DialogResult.OK;}
                finally{trialSheet=null;countdown.Stop();}
            }
        }
        private async Task QuickTrial(int level)
        {
            if(applying||appMode>=0||uncertain)return;
            if(dirty){Notify("有待应用的曲线，请先在高级曲线中保留或清空预览。");return;}
            await RunTrial(RustCore.Preset(level),Names[level]);
        }
        private async Task TryPreview()
        {
            if(!dirty||applying||uncertain||appMode>=0)return;
            canvas.FinishEditing();await RunTrial(null,"自定义曲线");
        }
        private async Task RunTrial(CurveModel model,string label)
        {
            var previous=Actual;bool entered=false,keep=false;
            applying=true;RefreshHome();
            try
            {
                if(!SaveHome())throw new IOException("无法备份初始手感。");
                var next=model==null?PreviewProfile():WithCurve(model);
                Enabled=false;
                await Temporary(next);entered=true;
                Enabled=true;
                keep=ConfirmTrial(label);
            }
            catch(Exception ex){if(ex.InnerException is AggregateException)uncertain=true;Notify("试用失败，"+ex.Message);}
            finally
            {
                Enabled=false;
                if(entered)
                {
                    try{await Temporary(previous);if(!keep)Notify("已还原试用前的手感。");}
                    catch(Exception ex){uncertain=true;keep=false;Notify("还原未确认，"+ex.Message);}
                }
                applying=false;Enabled=true;
            }
            if(uncertain)ShowEditor(false);
            if(keep&&!emergency)
            {
                if(model!=null)
                    LoadUserPreset(new UserCurvePreset{Name=label,X=model.Copy().Points,Y=model.Copy().Points,Linked=true});
                if(dirty)await Apply(false);
                else if(comparison.Paused)await ToggleComparisonAsync();
                Notify(dirty?"保存未完成，请在高级曲线中检查。":"已保留"+label+"。");
            }
            RefreshHome();
        }
        private async void RestoreBaseline()
        {
            if(applying||appMode>=0&&!uncertain)return;
            dialogOpen=true;
            try
            {
                if(MessageBox.Show(this,"恢复首次使用此版本时的基础曲线？未应用的编辑将被清除，自动切换将暂停。",
                    "恢复初始手感",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
            }
            finally{dialogOpen=false;}
            applying=true;Enabled=false;
            try
            {
                var data=DriverConfig.Convert(homeState.Baseline);
                if(data.Item1==null||data.Item1.Errors()!=null)throw new IOException("初始备份不可用。");
                var baseline=data.Item1.profiles[0];
                await applyProfile(baseline);
                comparison.Applied(baseline);
                source=CurveProfile.Copy(baseline);
                curves=new[]{CurveProfile.Import(source.argsX),CurveProfile.Import(source.argsY)};
                initial=curves.Select(x=>x.Copy()).ToArray();
                sync.Checked=initialSync=source.argsX.IsEquivalentTo(source.argsY);
                apply.Enabled=dirty=false;changed=new bool[2];undoHistory.Clear();redoHistory.Clear();
                uncertain=false;blocked=true;appMode=-1;SelectAxis();UpdateHistoryButtons();
                Notify("已恢复初始手感，重新保存规则可开启自动切换。");
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,"恢复失败");}
            finally{applying=false;Enabled=true;RefreshHome();}
        }
        private async void StartCalibration()
        {
            if(applying||uncertain||appMode>=0)return;
            if(dirty){Notify("先在高级曲线里保留或清空预览，再校准。");return;}
            var before=Actual;bool entered=false;
            CurveModel result=null;applying=true;
            try
            {
                Enabled=false;RefreshHome();
                await Temporary(FeelComparison.Neutral(source));entered=true;
                Enabled=true;if(!emergency)result=CollectSamples();
            }
            catch(Exception ex){if(ex.InnerException is AggregateException)uncertain=true;Notify("校准未完成，"+ex.Message);}
            finally
            {
                sampleBuffer=null;Enabled=false;
                if(entered)try{await Temporary(before);}catch{uncertain=true;}
                Enabled=true;applying=false;RefreshHome();
            }
            if(result!=null&&!uncertain&&!emergency)await RunTrial(result,"个人校准");
        }
        private CurveModel CollectSamples()
        {
            using(var f=Sheet("校准我的手感",310,out var p))
            using(var timer=new Timer{Interval=100})
            {
                trialSheet=f;
                var step=CopyLabel(p,"第 1 步  /  2     慢慢移动",12,LightTheme.Accent,true);
                step.SetBounds(26,59,445,34);
                var guide=CopyLabel(p,"暂时切回原速。点击开始后，像选中文字一样缓慢移动鼠标。",10,LightTheme.Secondary);
                guide.SetBounds(26,100,445,56);
                var progress=new ProgressBar{Maximum=6000,Value=0};progress.SetBounds(28,177,440,9);p.Controls.Add(progress);
                var note=CopyLabel(p,"每步 6 秒，只在内存中统计速度。",9.5f,LightTheme.Muted);
                note.SetBounds(26,192,450,32);
                var cancel=ActionButton(p,"Cancel","取消",()=>f.Close());cancel.SetBounds(214,241,90,42);f.CancelButton=cancel;
                var go=ActionButton(p,"StartSample","开始慢移",()=>{},true);
                go.SetBounds(314,241,154,42);
                double[] slow=null;long start=0;CurveModel curve=null;
                go.Click+=(s,e)=>{
                    progress.Value=0;go.Enabled=false;start=uptime.ElapsedMilliseconds;
                    sampleBuffer=new List<double>();timer.Start();
                };
                timer.Tick+=(s,e)=>{
                    long elapsed=uptime.ElapsedMilliseconds-start;
                    progress.Value=(int)Math.Min(6000,elapsed);
                    note.Text="还剩 "+Math.Ceiling((6000-progress.Value)/1000.0)+" 秒  ·  "+(sampleBuffer.Count>12?"已收到鼠标移动":"请移动鼠标");
                    if(elapsed<6000)return;
                    timer.Stop();go.Enabled=true;
                    var samples=sampleBuffer.ToArray();sampleBuffer=null;
                    if(samples.Length<12){note.Text="移动数据不足，请重试这一步。";return;}
                    if(slow==null)
                    {
                        slow=samples;step.Text="第 2 步  /  2     快速横扫";guide.Text="像从一个窗口移向另一个窗口一样，来回轻扫几次。";
                        note.Text="准备好后开始。";go.Text="开始横扫";progress.Value=0;
                    }
                    else try{curve=RustCore.Calibrate(slow,samples,1);f.DialogResult=DialogResult.OK;}
                    catch(ArgumentException ex){note.Text=ex.Message+"  请再试一次。";}
                };
                try{return Present(f)==DialogResult.OK?curve:null;}
                finally{timer.Stop();trialSheet=null;sampleBuffer=null;}
            }
        }
    }
}
#endif
