using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Media.Ocr;

internal sealed class App : Form
{
    const int RetryDelaySeconds=10;
    readonly TableLayoutPanel layout=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, ColumnCount=2, Padding=new Padding(12) };
    readonly ComboBox preset=new ComboBox {Width=200};
    readonly TextBox target=new TextBox(), first=new TextBox(), second=new TextBox();
    readonly BindingBox key=new BindingBox();
    readonly NumericUpDown interval=Number(1), timeout=Number(1), minutes=Number(0), limit1=Number(0), limit2=Number(0);
    readonly CheckBox meds=new CheckBox {Text="自动服药（测试）",AutoSize=true};
    readonly ComboBox drug=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=120};
    readonly Label status=new Label {AutoSize=true,Text="尚未启动"};
    readonly TextBox log=new TextBox {Multiline=true,ReadOnly=true,Height=110,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
    readonly Button start=new Button {Text="开始采集",AutoSize=true}, stop=new Button {Text="停止",Enabled=false,AutoSize=true};
    readonly Button elevate=new Button {Text="以管理员身份重开",AutoSize=true,Visible=false};
    readonly Dictionary<string,Options> presets;
    CancellationTokenSource running;
    bool closeAfterStop;
    static NumericUpDown Number(int min) {return new NumericUpDown {Minimum=min,Maximum=Int32.MaxValue,Width=120,Value=min};}
    static FlowLayoutPanel Row(params Control[] controls) {
        var row=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,Margin=Padding.Empty};
        row.Controls.AddRange(controls); return row;
    }
    void Field(string label,Control control)
    {
        int y=layout.RowCount++;
        layout.Controls.Add(new Label {Text=label,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(3,5,16,5)},0,y);
        layout.Controls.Add(control,1,y);
    }
    Button ActionButton(string title,Action fn) {
        var button=new Button {Text=title,AutoSize=true};
        button.Click+=delegate {try { fn(); } catch(Exception e) {Log(e.Message);} }; return button;
    }
    App()
    {
        Text="燕云十六声采集助手"; Font=new Font("Microsoft YaHei UI",9);
        AutoScaleMode=AutoScaleMode.Dpi; AutoScroll=true; ClientSize=new Size(620,670);
        MinimumSize=new Size(490,390); StartPosition=FormStartPosition.CenterScreen;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        target.Width=190;
        first.Width=120; second.Width=120;
        Field("预设名称",preset);
        Field("",Row(ActionButton("保存预设",delegate{
            string name=preset.Text.Trim(); if(name=="") throw new ArgumentException("请填写预设名称。");
            var options=Values(); presets[name]=options; Preferences.Save("Presets",presets); RefreshPresets(name); Log("已保存预设 "+name);
        }),ActionButton("载入",delegate{ Options o; if(!presets.TryGetValue(preset.Text,out o)) throw new ArgumentException("请选择已有预设。"); ShowValues(o); Log("已载入预设"); }),
           ActionButton("删除",delegate{if(presets.Remove(preset.Text)){Preferences.Save("Presets",presets);RefreshPresets("");Log("已删除预设");}})));
        Field("采集物名称",target); Field("采集按键",key);
        Field("",new Label {AutoSize=true,Text="点击上框，再按一下游戏里绑定的键或鼠标侧键。"});
        Field("采集间隔（秒）",interval);Field("弹条识别等待（秒）",timeout);
        Field("统计物品 1 / 数量上限",Row(first,limit1)); Field("统计物品 2 / 数量上限",Row(second,limit2));
        Field("时长上限（分钟）",minutes);
        Field("",new Label {AutoSize=true,Text="只统计上方填写的物品。数量和时长上限填 0 表示不限。"});
        drug.Items.AddRange(new object[]{"螺蛳肉","酱炒田螺"});drug.SelectedIndex=0;
        Field("背包",Row(meds,drug));
        Field("",Row(ActionButton("保存设置",delegate{Preferences.Save("Settings",Values());Log("已保存设置");}),start,stop,elevate));
        Field("运行状态",status); Field("日志",log); Controls.Add(layout);
        try { presets=Preferences.Presets(); ShowValues(Preferences.Load()); }
        catch(Exception err) {presets=new Dictionary<string,Options>();ShowValues(new Options());Log("读取设置失败："+err.Message);}
        RefreshPresets("");
        start.Click+=async delegate { await Run(); };
        elevate.Click+=delegate {
            try {
                Preferences.Save("Settings",Values());
                using(var elevated=Process.Start(new ProcessStartInfo(Application.ExecutablePath){Verb="runas",UseShellExecute=true})) { }
                Close();
            } catch(System.ComponentModel.Win32Exception err) { Log(err.NativeErrorCode==1223?"已取消管理员授权。":err.Message); }
              catch(Exception err) {Log(err.Message);}
        };
        stop.Click+=delegate {if(running!=null) running.Cancel();};
        FormClosing+=delegate(object sender,FormClosingEventArgs e) {
            if(running!=null) {e.Cancel=true;closeAfterStop=true;running.Cancel();}
        };
    }
    void RefreshPresets(string name) {preset.Items.Clear();preset.Items.AddRange(presets.Keys.OrderBy(n=>n).ToArray());preset.Text=name;}
    static void SetNumber(NumericUpDown field,int value) {field.Value=Math.Max(field.Minimum,Math.Min(field.Maximum,value));}
    void ShowValues(Options o) {
        target.Text=o.collectible_name;key.Value=o.collect_key;first.Text=o.goods_name_1;second.Text=o.goods_name_2;
        SetNumber(interval,o.collect_interval_seconds);SetNumber(timeout,o.collect_confirm_timeout_seconds);SetNumber(minutes,o.stop_after_minutes);
        SetNumber(limit1,o.goods1_threshold);SetNumber(limit2,o.goods2_threshold);
    }
    Options Values() {
        var o=new Options {collectible_name=target.Text.Trim(),collect_key=key.Value,collect_interval_seconds=(int)interval.Value,
            collect_confirm_timeout_seconds=(int)timeout.Value,goods_name_1=first.Text.Trim(),goods_name_2=second.Text.Trim(),
            stop_after_minutes=(int)minutes.Value,goods1_threshold=(int)limit1.Value,goods2_threshold=(int)limit2.Value};
        o.Validate();return o;
    }
    void Log(string text) {
        if(IsDisposed) return;
        if(log.Lines.Length>200) log.Lines=log.Lines.Skip(40).ToArray();
        log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+text+Environment.NewLine);
    }
    async Task<double> Collect(IntPtr hwnd,OcrEngine engine,Options o,Binding binding,PickupReader reader,RunTotals totals,Stopwatch run,CancellationToken t)
    {
        string name=PickupReader.Normalize(o.collectible_name);
        var observations=new PickupWindow(await Game.LeftReport(hwnd,engine,reader,t));
        await Game.Tap(hwnd,binding,t);
        Log("Windows 已发送 "+binding.Label+"（按下、松开），等待“"+o.collectible_name+"”弹条");
        double firstConfirmation=-1, deadline=run.Elapsed.TotalSeconds+o.collect_confirm_timeout_seconds;
        double lastDeadline=deadline+1.25;
        double nextSample=run.Elapsed.TotalMilliseconds;
        do {
            int wait=(int)(nextSample-run.Elapsed.TotalMilliseconds);
            if(wait>0) await Task.Delay(wait,t);
            nextSample=run.Elapsed.TotalMilliseconds+65;
            List<PickupLine> frame;
            try {frame=await Game.LeftReport(hwnd,engine,reader,t);}
            catch(FocusChanged) {Log("游戏已切出，本轮播报识别结束");break;}
            var changes=observations.Update(frame);
            if(changes.Count==0) continue;
            if(changes.ContainsKey(name) && firstConfirmation<0) {
                totals.Confirmed++;
                firstConfirmation=run.Elapsed.TotalSeconds;
            }
            string counted=totals.Add(changes);
            if(counted.Length>0) Log("左侧获取播报："+counted);
            double settleUntil=Math.Min(lastDeadline,run.Elapsed.TotalSeconds+1.25);
            deadline=totals.LimitReached(o) ? settleUntil : Math.Max(deadline,settleUntil);
        } while(run.Elapsed.TotalSeconds<deadline);
        if(firstConfirmation>=0) return firstConfirmation+o.collect_interval_seconds;
        if(!totals.LimitReached(o))
            Log("本轮未确认获得“"+o.collectible_name+"”，"+RetryDelaySeconds+" 秒后重试。");
        return run.Elapsed.TotalSeconds+RetryDelaySeconds;
    }
    async Task Run()
    {
        if(running!=null) return;
        var totals=new RunTotals(first.Text,second.Text);
        var watch=Stopwatch.StartNew();
        using(var timer=new System.Windows.Forms.Timer {Interval=500})
        using(var cancel=new CancellationTokenSource()) {
            running=cancel; start.Enabled=false; stop.Enabled=true; key.Enabled=false;
            try {
                var o=Values(); var binding=Binding.Parse(o.collect_key);
                var reader=new PickupReader(o.collectible_name,o.goods_name_1,o.goods_name_2);
                elevate.Visible=false;
                var processes=Process.GetProcessesByName("yysls");
                try {if(processes.Any(p=>Game.NeedsElevation(p.Id))) {ShowElevationRequired();return;}}
                finally {foreach(var process in processes) process.Dispose();}
                var engine=Game.Chinese(); Preferences.Save("Settings",o); var token=cancel.Token;
                string phase="等待游戏窗口";
                timer.Tick+=delegate {
                    status.Text=String.Format("{0}  ·  {1:mm\\:ss}\n{2}",phase,watch.Elapsed,totals.Summary());
                    if(o.stop_after_minutes>0 && watch.Elapsed.TotalMinutes>=o.stop_after_minutes) cancel.Cancel();
                };
                timer.Start();Log("任务已启动，请切到游戏窗口。");
                double nextCollect=0,nextMed=0; string lastWindow=null;
                while(true) {
                    token.ThrowIfCancellationRequested(); string detail; var hwnd=Game.Foreground(out detail);
                    if(hwnd==IntPtr.Zero) {
                        phase="等待游戏窗口";
                        if(lastWindow!=detail) Log(phase+"，"+detail);
                        lastWindow=detail; await Task.Delay(300,token);continue;
                    }
                    if(lastWindow!=detail) {
                        if(Game.NeedsElevation(hwnd)) {ShowElevationRequired();break;}
                        Log("已识别游戏窗口："+detail);
                    }
                    lastWindow=detail;
                    phase="游戏在前台，距离下轮采集 "+Math.Max(0,(int)Math.Ceiling(nextCollect-watch.Elapsed.TotalSeconds))+" 秒";
                    try {
                        if(watch.Elapsed.TotalSeconds>=nextCollect) {
                            phase="游戏在前台，正在识别左侧获取提示";
                            Log("开始本轮采集，先读取左侧提示");
                            nextCollect=await Collect(hwnd,engine,o,binding,reader,totals,watch,token);
                            if(totals.LimitReached(o)) {Log("达到物品数量上限");break;}
                        }
                        if(totals.Confirmed>0 && meds.Checked && watch.Elapsed.TotalSeconds>=nextMed) {
                            phase="游戏在前台，正在服药";
                            try { await Medicine.Use(hwnd,engine,drug.SelectedIndex,token); }
                            catch(InvalidOperationException e) {Log("服药已关闭："+e.Message);meds.Checked=false;}
                            nextMed=watch.Elapsed.TotalSeconds+600;
                        }
                    } catch(FocusChanged) {Log("游戏已切出，暂停操作");nextCollect=Math.Max(nextCollect,watch.Elapsed.TotalSeconds+1);}
                    await Task.Delay(250,token);
                }
            } catch(OperationCanceledException) {Log("任务已停止");}
              catch(Exception e) {Log(e.Message);}
            finally {
                timer.Stop();running=null;
                if(!IsDisposed) {start.Enabled=true;stop.Enabled=false;key.Enabled=true;status.Text="已停止\n"+totals.Summary();}
                if(closeAfterStop && !IsDisposed) BeginInvoke(new Action(Close));
            }
        }
    }
    void ShowElevationRequired()
    {
        elevate.Visible=true;
        Log("游戏是管理员权限，助手是普通权限。请点击“以管理员身份重开”，在 Windows 提示中确认后再次点击“开始采集”。");
    }
    [STAThread] static void Main() {
        Game.SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new App());
    }
}
