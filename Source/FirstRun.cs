// Max2Viewer 5.2. Automatic setup is only entered for a normal viewer launch.
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

internal sealed class FirstRun {
    internal Func<Display.SetupInfo> Inspect=Display.InspectSetup;
    internal Func<bool> Installed=VirtualDriver.Installed,Online=VirtualDriver.Online;
    internal Func<int> Count=VirtualDriver.ConfiguredCount;
    internal Action Install=DriverInstaller.Request, Add=VirtualDriver.SetTwo, Refresh=DriverInstaller.RefreshCount;
    internal Action Arrange=delegate{Display.Arrange(false);};
    internal Action<int> Wait=Thread.Sleep;
    internal Action<int,string> Report=delegate{};
    internal string Status="正在读取显示设备…";

    internal static string Blocker(Display.SetupInfo s){
        if(s.Glasses==0)return "未检测到 Max 2 的视频输出。请接好支持视频传输的 USB-C 线，确认 Windows 能识别眼镜，再点重试。";
        if(s.Glasses!=1 || s.Physical!=1)return "请只连接一台电脑主屏和一副 Max 2。暂时断开其他外接显示器，再点重试。";
        if(s.Unsupported)return "无法确认显示器身份。请检查虚拟驱动是否使用默认 EDID，并在 Windows 中选择扩展显示。";
        if(!s.SafePrimary)return "请在 Windows 显示设置中将电脑实体屏设为主显示器，按 Win + P 选择扩展，再点重试。";
        if(s.Virtual>2)return "检测到多于两块虚拟屏，已保留原配置。请在 Virtual Driver Control 中把虚拟显示器总数设为 2。";
        return null;
    }
    internal static string Summary(Display.SetupInfo s){
        string glasses=s.Glasses==0?"未连接":s.Glasses==1?"已连接":s.Glasses+" 副";
        return "实体屏 "+s.Physical+" 块   ·   Max 2 "+glasses+"   ·   虚拟屏 "+s.Virtual+" / 2"+(s.Cloned?"   ·   复制模式":"");
    }
    Display.SetupInfo Probe(){
        var s=Inspect();
        Status=Summary(s);
        return s;
    }
    Display.SetupInfo Valid(){
        var s=Probe();
        var error=Blocker(s);
        if(error!=null)throw new InvalidOperationException(error);
        return s;
    }
    // During a restart Windows can temporarily remove the display paths, and
    // QueryDisplayConfig can race the new target count. Never send the command twice.
    void WaitForTwo(bool existing){
        int stable=0;
        for(int i=0;i<60;i++){
            Wait(250);
            Display.SetupInfo s;
            try{s=Probe();}catch(Exception){stable=0;continue;}
            if(s.Virtual>2 || s.Physical>1 || s.Glasses>1)break;
            if(s.Virtual==2 && Blocker(s)==null){
                if(++stable==2)return;
            }else stable=0;
            // Some versions save the count but keep the old adapter alive. Only
            // refresh an online, previously installed driver with a verified XML.
            if(existing && (i==15 || i==23) && s.Virtual<2 && Blocker(s)==null){
                if(Count()==2 && Online() && Valid().Virtual<2){
                    Report(1,"两屏配置已保存。请允许 Windows 刷新虚拟显示驱动");
                    Refresh();
                    Report(1,"正在重新识别两块虚拟屏");
                    existing=false;
                }
            }
        }
        var now=Valid();
        if(now.Virtual!=2)throw new Exception("Windows 目前只识别到 "+now.Virtual+" 块虚拟屏。请保存工作并重启 Windows，再打开 Max2Viewer。若仍未恢复，请检查设备管理器中的 Virtual Display Driver。");
    }
    internal void Run(){
        Report(0,"检查 Max 2 和电脑主屏");
        var s=Valid();
        if(s.Virtual<2){
            bool installed=Installed();
            if(!installed){
                if(s.Virtual!=0 || Online())throw new Exception("检测到正在运行的其他显示驱动，已停止重复安装。请确认设备管理器中的虚拟显示适配器。");
                Report(1,"首次安装虚拟显示驱动，请允许 Windows 的管理员请求");
                if(Valid().Virtual!=0)throw new Exception("显示器数量已变化，请点重试。");
                Install();
            }else{
                Report(1,"检查已安装的虚拟显示驱动");
                int count=Count();
                if(count<0 || count>2)throw new Exception("已保留原驱动的屏幕数量。请在 Virtual Driver Control 中将虚拟显示器总数设为 2。");
                if(count<2){
                    bool ready=Online();
                    for(int i=0;!ready && i<5;i++){Wait(400);ready=Online();}
                    if(!ready)throw new Exception("已安装 Virtual Display Driver，但驱动未响应。请在设备管理器中启用它，或重启 Windows 后重试。");
                    Report(1,"把虚拟显示器总数设为 2，保留其他设置");
                    if(Valid().Virtual<2){
                        try{Add();}
                        catch(InvalidOperationException){
                            // The driver may disconnect on reload before the reply arrives.
                            Wait(350);
                            if(Count()!=2)throw;
                        }
                    }
                }
            }
            Report(1,"等待 Windows 识别两块虚拟屏");
            WaitForTwo(installed);
        }
        Report(2,"扩展显示并排列左、中、右三个桌面");
        var final=Valid();
        if(final.Virtual!=2)throw new Exception("显示设备刚刚发生变化，请点重试。");
        Arrange();
    }
    internal string Check(){
        var s=Probe();
        string detail;
        try{
            bool installed=Installed();
            detail=installed?"已安装":"未安装";
            if(installed)detail+="，"+(Online()?"在线":"未响应")+"，配置数量 "+Count();
        }catch(Exception e){detail=e.Message;}
        return Status+"\n虚拟显示驱动    "+detail+"\n\n"+(Blocker(s)??(s.Virtual==2?"已检测到所需设备。正常启动时将检查并排列桌面。":"正常启动时将准备两块虚拟屏。")).Replace("再点重试","再打开程序");
    }
    internal static bool Start(){
        var setup=new FirstRun();
        try{
            var s=setup.Probe();
            if(s.Virtual==2 && !s.Cloned && Blocker(s)==null){
                setup.Arrange();
                return true;
            }
        }catch(Exception e){
            // A failing layout transaction must not be retried without a user action.
            using(var dialog=new SetupDialog(setup,e.Message))return dialog.ShowDialog()==DialogResult.OK;
        }
        using(var dialog=new SetupDialog(setup,null))return dialog.ShowDialog()==DialogResult.OK;
    }
}

internal sealed class SetupDialog : Form {
    readonly FirstRun setup;
    readonly Label heading=new Label(),message=new Label(),status=new Label();
    readonly Button retry=new Button(),quit=new Button();
    readonly ProgressBar progress=new ProgressBar();
    bool busy;
    internal SetupDialog(FirstRun flow,string error){
        setup=flow;
        SuspendLayout();
        Font=new Font("Microsoft YaHei UI",10);
        Text="Max2Viewer  ·  三屏设置";
        FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;ClientSize=new Size(540,292);
        BackColor=Color.FromArgb(22,29,41);ForeColor=Color.FromArgb(238,244,250);
        heading.Font=new Font(Font.FontFamily,15,FontStyle.Bold);
        heading.SetBounds(26,23,492,40);status.SetBounds(28,67,488,28);
        status.ForeColor=Color.FromArgb(140,214,209);
        progress.SetBounds(30,103,480,4);
        message.SetBounds(28,125,486,96);
        retry.Text="重试";quit.Text="关闭";
        retry.SetBounds(406,232,104,38);quit.SetBounds(292,232,100,38);
        foreach(Button b in new[]{retry,quit}){
            b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
            b.BackColor=Color.FromArgb(51,65,85);
        }
        retry.BackColor=Color.FromArgb(21,118,110);
        retry.Click+=delegate{Begin();};quit.Click+=delegate{Close();};
        Controls.AddRange(new Control[]{heading,status,progress,message,retry,quit});
        AutoScaleDimensions=new SizeF(96,96);
        AutoScaleMode=AutoScaleMode.Dpi;
        ResumeLayout(true);
        AcceptButton=retry;CancelButton=quit;
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        Shown+=delegate{if(error==null)Begin();else Finish(error);};
    }
    void Begin(){
        if(busy)return;
        busy=true;retry.Visible=quit.Visible=false;
        heading.Text="正在准备空间桌面";message.Text="正在读取设备…";status.Text=setup.Status;
        progress.Visible=true;progress.Style=ProgressBarStyle.Marquee;
        setup.Report=delegate(int step,string text){
            string snapshot=setup.Status;
            BeginInvoke((Action)delegate{
                heading.Text=(step+1)+" / 3    "+new[]{"检查设备","准备虚拟屏","排列桌面"}[step];
                message.Text=text;status.Text=snapshot;
            });
        };
        var thread=new Thread(delegate(){
            string problem=null;
            try{setup.Run();}catch(Exception e){problem=e.Message;}
            BeginInvoke((Action)delegate{Finish(problem);});
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
    void Finish(string error){
        busy=false;
        if(error==null){DialogResult=DialogResult.OK;return;}
        heading.Text="暂时无法进入三屏";status.Text=setup.Status;message.Text=error;
        progress.Visible=false;progress.Style=ProgressBarStyle.Blocks;retry.Visible=quit.Visible=true;retry.Focus();
    }
}
