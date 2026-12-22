// Max 2 multi-display viewer. Unofficial Vardian adaptation (Boost Software License 1.0).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
[assembly: AssemblyTitle("Rokid Max 2 多屏查看器 · 非官方 Vardian 移植版")]
[assembly: AssemblyVersion("5.2.0.0")]

internal sealed class Max2Viewer : Form {
    const string Title="Max 2 多屏 · Vardian for Max 2";
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,int modifiers,int key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Point p);
    bool homePending;
    IntPtr previousWindow;
    bool interacting {get{return spatial!=null && spatial.Pointer.Active;}}
    readonly Timer tick=new Timer{Interval=16};
    readonly Stopwatch time=Stopwatch.StartNew();
    readonly HeadPose pose=new HeadPose();
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly List<int> registered=new List<int>();
    readonly string[] names={"左侧虚拟屏","笔记本","右侧虚拟屏"};
    readonly string path=AppDomain.CurrentDomain.BaseDirectory;
    Display output;
    Display[] monitors;
    Overview renderer;
    SpatialCanvas spatial;
    SpatialScene scene;
    SpatialControls editor;
    readonly ViewExtras extras;
    readonly ToolStripMenuItem[] assist=new ToolStripMenuItem[4];
    bool editing {get{return editor!=null&&!editor.IsDisposed&&editor.Visible;}}
    readonly int launch;
    readonly bool diagnostics;
    string problem="";
    int selected=1,mode=0;
    bool closing,wasOnline,overviewReady;
    bool marked=true;
    long until,refreshAt=0,reportAt=1400;
    string badge;
    int frames,fails;
    ToolStripMenuItem flip,marker;
    static void Alert(string text){ MessageBox.Show(text,Title,MessageBoxButtons.OK,MessageBoxIcon.Information); }
    [STAThread] static void Main(string[] args){
        Display.SetProcessDpiAwarenessContext(new IntPtr(-4));
        if(args.Length==1 && (args[0]==DriverInstaller.Switch || args[0]==DriverInstaller.Refresh)){
            Environment.ExitCode=DriverInstaller.RunHelper(args[0]==DriverInstaller.Refresh);
            return;
        }
        if(args.Contains("--check")){
            try{Alert(new FirstRun().Check());}catch(Exception e){Alert(e.Message);}
            return;
        }
        int request=args.Contains("--home")?33:args.Contains("--off")?8:args.Contains("--overview")?4:args.Contains("--spatial")?11:12;
        bool stop=request==8;
        bool own;
        using(var guard=new System.Threading.Mutex(true,@"Local\VardianRokidMax2ThreeMonitors",out own)){
            if(!own){
                IntPtr hwnd=FindWindow(null,Title);
                if(hwnd!=IntPtr.Zero)PostMessage(hwnd,0x8052,new IntPtr(request),IntPtr.Zero);
                return;
            }
            if(request==33){
                if(Control.MouseButtons==MouseButtons.None)GoHome(Screen.PrimaryScreen.Bounds);
                return;
            }
            try{
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if(stop){Display.Arrange(true);return;}
                if(!FirstRun.Start())return;
                using(var view=new Max2Viewer(request,args.Contains("--diagnostics")))Application.Run(view);
            }catch(Exception e){Alert(e.Message);}
        }
    }
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {get{var cp=base.CreateParams;cp.ExStyle|=0x80;return cp;}}
    protected override void OnPaintBackground(PaintEventArgs e){}
    Max2Viewer(int request,bool diagnostics){
        launch=request;
        this.diagnostics=diagnostics;
        extras=new ViewExtras(path);
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
        ShowInTaskbar=false; TopMost=true; Text=Title; BackColor=Color.Black;
        if(!Bind())throw new Exception("未检测到完整的三屏工作区。请接好眼镜并选择扩展。");
        tray.Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray.Text="Max 2 多屏  |  双击打开控制台";
        ControlCapture.AttachMenu(menu);
        menu.Font=new Font("Microsoft YaHei UI",10);
        menu.Items.Add("空间悬停 · 面向前方回正    Ctrl+Alt+S",null,(s,e)=>Action(11));
        menu.Items.Add("打开多屏控制台                  Ctrl+Alt+K",null,(s,e)=>Action(12));
        menu.Items.Add("场景互动 · 移动和缩放       Ctrl+Alt+M",null,(s,e)=>Action(32));
        menu.Items.Add("鼠标回笔记本主屏             Ctrl+Alt+Q",null,(s,e)=>Action(33));
        menu.Items.Add("书桌全景 / 个人布局           Ctrl+Alt+D",null,(s,e)=>Action(26));
        menu.Items.Add("江畔书桌 / 江畔客厅           Ctrl+Alt+V",null,(s,e)=>Action(36));
        menu.Items.Add("紧凑三屏全览",null,(s,e)=>Action(29));
        menu.Items.Add("导入背景…                  Ctrl+Alt+I",null,(s,e)=>Action(30));
        menu.Items.Add("恢复内置夜景",null,(s,e)=>Action(31));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("三屏横排 · 鼠标放大    Ctrl+Alt+F",null,(s,e)=>Action(4));
        menu.Items.Add("三屏等宽横排              Ctrl+Alt+0",null,(s,e)=>Action(9));
        menu.Items.Add("大屏在左 · 两屏在右",null,(s,e)=>Action(10));
        menu.Items.Add("三屏横排 · 头转放大    Ctrl+Alt+R",null,(s,e)=>Action(0));
        menu.Items.Add(new ToolStripSeparator());
        for(int i=0;i<3;i++){int key=i+1;menu.Items.Add("单独查看"+names[i]+"     Ctrl+Alt+"+key,null,(s,e)=>Action(key));}
        menu.Items.Add(new ToolStripSeparator());
        pose.Inverted=File.Exists(Path.Combine(path,"invert-yaw.txt"));
        flip=new ToolStripMenuItem("反转左右头转方向"){Checked=pose.Inverted};
        flip.Click+=(s,e)=>Action(5);menu.Items.Add(flip);
        marker=new ToolStripMenuItem("显示点击位置圆环"){Checked=marked};
        marker.Click+=(s,e)=>Action(19);menu.Items.Add(marker);
        string[] labels={"激光指引    Ctrl+Alt+L","夜景客厅    Ctrl+Alt+B","键位图       Ctrl+Alt+T","低头显键    Ctrl+Alt+Y"};
        for(int j=0;j<4;j++){
            int id=20+j;
            assist[j]=new ToolStripMenuItem(labels[j]){Checked=extras.Get(id)};
            assist[j].Click+=(s,e)=>Action(id);menu.Items.Add(assist[j]);
        }
        menu.Items.Add("使用说明",null,(s,e)=>Action(6));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出查看器，保留虚拟屏",null,(s,e)=>Action(7));
        menu.Items.Add("停用两块虚拟屏并退出",null,(s,e)=>Action(8));
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>Action(12);
        tick.Tick+=(s,e)=>Frame();
    }
    bool Bind(){
        var all=Display.All();
        var g=all.FirstOrDefault(d=>d.Rokid && d.Live && !d.Primary);
        var main=all.FirstOrDefault(d=>d.Primary && !d.Rokid && !d.Virtual);
        var v=all.Where(d=>d.Virtual && d.Live).OrderBy(d=>d.Rect.X).ToList();
        if(g==null || main==null || v.Count!=2 || !ControlCapture.Disjoint(g.Rect,new[]{v[0],main,v[1]}))return false;
        bool restore=spatial!=null;
        LeaveSpace(false);
        output=g;monitors=new Display[]{v[0],main,v[1]};
        if(renderer!=null)renderer.Dispose();
        Bounds=g.Rect;renderer=new Overview(g.Rect.Size,monitors){Precise=marked,Extras=extras};overviewReady=false;
        if(scene==null){scene=new SpatialScene(monitors,Recenter,path);scene.UseRiverside(extras.Riverside!=0);scene.SetDesk(true,false);}
        else for(int j=0;j<3;j++)scene.panels[j].screen=monitors[j].Rect;
        if(restore)EnterSpace();
        return true;
    }
    protected override void OnShown(EventArgs e){
        base.OnShown(e);Bounds=output.Rect;ControlCapture.NoPeek(Handle);
        int[] keys={(int)Keys.R,(int)Keys.D1,(int)Keys.D2,(int)Keys.D3,(int)Keys.F};
        for(int i=0;i<keys.Length;i++)if(RegisterHotKey(Handle,100+i,0x4003,keys[i]))registered.Add(100+i);
        if(RegisterHotKey(Handle,109,0x4003,(int)Keys.D0))registered.Add(109);
        Keys[] extra={Keys.S,Keys.K,Keys.PageUp,Keys.PageDown,Keys.H};
        for(int j=0;j<extra.Length;j++){
            int mods=(j==2||j==3)?3:0x4003;
            int id=extra[j]==Keys.H?117:111+j;
            if(RegisterHotKey(Handle,id,mods,(int)extra[j]))registered.Add(id);
        }
        Keys[] options={Keys.L,Keys.B,Keys.T,Keys.Y};
        for(int j=0;j<options.Length;j++)if(RegisterHotKey(Handle,120+j,0x4003,(int)options[j]))registered.Add(120+j);
        if(RegisterHotKey(Handle,126,0x4003,(int)Keys.D))registered.Add(126);
        if(RegisterHotKey(Handle,130,0x4003,(int)Keys.I))registered.Add(130);
        if(RegisterHotKey(Handle,132,0x4003,(int)Keys.M))registered.Add(132);
        if(RegisterHotKey(Handle,133,0x4003,(int)Keys.Q))registered.Add(133);
        if(RegisterHotKey(Handle,136,0x4003,(int)Keys.V))registered.Add(136);
        tray.Visible=true;pose.Start();
        if(launch==11||launch==12)EnterSpace();
        if(launch==12)Action(12);
        if(launch==4)Action(4);
        tick.Start();
    }
    void Notify(string msg,int ms){badge=msg;until=time.ElapsedMilliseconds+ms;}
    void Recenter(){
        pose.Center();Notify("已回正",700);
    }
    void LeaveSpace(bool restore){
        StopInteraction(true);
        if(scene!=null)scene.Save(true);
        if(spatial!=null){spatial.Dispose();spatial=null;}
        if(restore && renderer==null)renderer=new Overview(output.Rect.Size,monitors){Precise=marked,Extras=extras};
        overviewReady=false;
        tick.Interval=16;
        if(mode==5)mode=0;
    }
    void Failed(Exception ex){
        problem=ex.GetType().Name+" "+ex.Message;
        LeaveSpace(true);
        if(editing)editor.Sync();
        Notify("空间视图启动失败，已恢复三屏总览",3500);
        reportAt=0;
    }
    bool EnterSpace(){
        if(spatial!=null)return true;
        try{
            if(renderer!=null){renderer.Dispose();renderer=null;}
            spatial=new SpatialCanvas(scene){Extras=extras};
            spatial.Dock=DockStyle.None;spatial.Size=output.Rect.Size;
            spatial.Visible=false;spatial.Output=Handle;
            spatial.Start();
            mode=5;tick.Interval=1;problem="";Recenter();return true;
        }catch(Exception ex){Failed(ex);return false;}
    }
    void OpenControls(){
        if(editing){editor.Activate();return;}
        editor=new SpatialControls(scene,Action,()=>mode,()=>pose.Inverted,()=>marked,extras.Get,()=>scene.AtDesk,()=>extras.BackgroundTitle);
        editor.TopMost=true;
        editor.Icon=tray.Icon;
        ControlCapture.Attach(editor);
        extras.Attach(editor);
        editor.Show();editor.Activate();
        if(ControlCapture.Excluded)until=0;
        else Notify("系统未能排除控制台，按 Esc 隐藏",3000);
    }
    void FocusControls(){
        Point saved;
        if(!editing || !ControlCapture.Excluded || Control.MouseButtons!=MouseButtons.None ||
           !Overview.GetPhysicalCursorPos(out saved) || editor.RectangleToScreen(editor.ClientRectangle).Contains(saved))return;
        // Only when explicitly opened via the hotkey from another desktop.
        // Put the pointer over the label. Never trap it or synthesize a click.
        var form=editor;
        var destination=form.PointToScreen(new Point(form.ClientSize.Width/5,form.ClientSize.Height/20));
        if(!ControlCapture.OverControls(destination)||!Overview.SetPhysicalCursorPos(destination.X,destination.Y))return;
        form.FormClosing+=delegate{
            Point p;
            if(!closing&&Control.MouseButtons==MouseButtons.None && Overview.GetPhysicalCursorPos(out p)
              && form.RectangleToScreen(form.ClientRectangle).Contains(p)&&ControlCapture.OverControls(p))
                Overview.SetPhysicalCursorPos(saved.X,saved.Y);
        };
    }
    void SpatialAction(int id){
        if(!EnterSpace())return;
        if(id==11){Recenter();return;}
        if(id==13||id==14||id==17){
            Point pt;
            if(!editing && Overview.GetPhysicalCursorPos(out pt))scene.Current=scene.UnderPointer(pt);
            var name=names[scene.Current];
            if(id==17){
                double yaw,pitch,roll;pose.Snapshot(out yaw,out pitch,out roll);
                scene.Azimuth=Math.Round(yaw);scene.Elevation=Math.Round(pitch);
                Notify(name+" 已固定    ·    水平 "+scene.Azimuth.ToString("0.#")+"°    高低 "+scene.Elevation+"°",1300);
            }else{
                scene.Distance=Math.Round(scene.Distance+(id==13?-.10:.10),2);
                if(scene.Linked)name="三屏联动";
                Notify(name+"    ·    "+scene.Distance.ToString("0.00")+" 米",900);
            }
        }
    }
    void Background(bool reset){
        if(extras.Picking)return;
        extras.Picking=true;
        try{
            string selectedPath=null;
            if(!reset){
                using(var picker=new OpenFileDialog{
                    Title="导入 JPG / PNG 背景    ·    2∶1 全景图可转头环顾",
                    Filter="背景图片 (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
                    Multiselect=false,CheckFileExists=true,RestoreDirectory=true}){
                    if(!editing)OpenControls();
                    if(picker.ShowDialog(editor)!=DialogResult.OK || closing)return;
                    selectedPath=picker.FileName;
                }
            }
            extras.SetBackground(selectedPath);
            scene.UseRiverside(false);
            assist[1].Checked=true;
            Notify("当前背景    ·    "+extras.BackgroundTitle,1200);
        }catch(Exception error){
            MessageBox.Show(editing?editor:null,error.Message,"背景导入失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{
            extras.Picking=false;
            if(editing)editor.Sync();
            reportAt=0;
        }
    }
    void VisitRiverside(int id){
        bool lounge=id==35 || (id==36 && extras.Riverside==1);
        try{
            extras.SelectRiverside(lounge);
            assist[1].Checked=true;
            scene.UseRiverside(true);
            scene.SetDesk(true,false);
            if(EnterSpace()){
                Recenter();
                Notify(extras.BackgroundTitle+"    ·    Ctrl + Alt + V 切换视角",1800);
            }
        }catch(Exception ex){
            Notify("未能加载江畔全景，请检查背景文件",2500);
            if(editing)MessageBox.Show(editor,ex.Message,"切换场景失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        if(editing)editor.Sync();
        reportAt=0;
    }
    void StartInteraction(){
        if(refreshAt>0||Control.MouseButtons!=MouseButtons.None||!EnterSpace())return;
        homePending=false;
        previousWindow=GetForegroundWindow();
        if(editing && previousWindow==editor.Handle)previousWindow=IntPtr.Zero;
        // Use a normal, explicitly focused output window. No global hooks,
        // click forwarding, synthesized button events or system cursor clipping.
        var p=new Point(ClientSize.Width/2,ClientSize.Height/2);
        Point target=PointToScreen(p);
        if(WindowFromPhysicalPoint(target)!=Handle || !output.Rect.Contains(target)){
            Notify("眼镜输出被其他窗口遮挡，请移开后再试",1900);return;
        }
        SetForegroundWindow(Handle);
        if(editing)editor.Close();
        spatial.Pointer.Begin(p);
        // An OS focus policy may defer activation until the first genuine
        // mouse press. Allow that press to land only on the viewer itself.
        spatial.Pointer.AwaitingClick=GetForegroundWindow()!=Handle;
        if(!Overview.SetPhysicalCursorPos(target.X,target.Y)){
            StopInteraction(true);Notify("无法进入场景互动",1700);return;
        }
        SetCursor(IntPtr.Zero);until=0;reportAt=0;
    }
    static bool GoHome(Rectangle primary){
        if(primary.Width<=0||primary.Height<=0)return false;
        Point check;
        return Overview.SetPhysicalCursorPos(primary.Left+primary.Width/2,primary.Top+primary.Height/2) &&
            Overview.GetPhysicalCursorPos(out check) && primary.Contains(check);
    }
    void ReturnHome(){
        homePending=Control.MouseButtons!=MouseButtons.None;
        if(homePending){Notify("松开鼠标后返回笔记本",1300);return;}
        bool ok=GoHome(monitors[1].Rect);
        Notify(ok?"鼠标已回到笔记本主屏":"鼠标归位失败，请检查显示设置",1250);
    }
    void StopInteraction(bool restore){
        if(!interacting)return;
        spatial.Pointer.End();
        if(Capture)Capture=false;
        Point pt;
        if(restore || (Overview.GetPhysicalCursorPos(out pt)&&output.Rect.Contains(pt))){
            SetCursor(Cursors.Arrow.Handle);
            ReturnHome();
        }
        if(restore&&GetForegroundWindow()==Handle&&previousWindow!=IntPtr.Zero&&previousWindow!=Handle)
            SetForegroundWindow(previousWindow);
        reportAt=0;
    }
    void Action(int id){
        if(closing)return;
        if(id==33){
            if(interacting)StopInteraction(true);else ReturnHome();
            return;
        }
        if(extras.Picking && id!=7)return;
        if(id==32){
            if(interacting)StopInteraction(true);else StartInteraction();
            return;
        }
        if(interacting && id!=11)StopInteraction(true);
        if(id==34||id==35||id==36){VisitRiverside(id);return;}
        if(id==30||id==31){Background(id==31);return;}
        if(id>=24 && id<=29){
            if(!EnterSpace())return;
            if(id==26)scene.SetDesk(!scene.AtDesk,false);
            else if(id==24 || id==28)scene.SetDesk(true,true);
            else if(id==25)scene.SetDesk(false,false);
            else{scene.SetDesk(true,false);scene.Preset(id==27);}
            Recenter();
            if(editing)editor.Sync();
            reportAt=time.ElapsedMilliseconds+500;return;
        }
        if(id==18){EnterSpace();reportAt=time.ElapsedMilliseconds+600;return;}
        if(id==6 || id==12){
            OpenControls();
            if(id==6)editor.ToggleHelp();
            reportAt=time.ElapsedMilliseconds+600;
            return;
        }
        if(id==11 || id==13 || id==14 || id==17){
            SpatialAction(id);
            if(editing)editor.Sync();
            reportAt=time.ElapsedMilliseconds+600;return;
        }
        if(spatial!=null && (id<=4||id==9||id==10))LeaveSpace(true);
        if(id==0){
            mode=1;pose.Center();selected=1;Notify("三屏同显 · 头转放大    /    Ctrl + Alt + F 恢复鼠标放大",1800);
        }else if(id>=1 && id<=3){
            mode=3;selected=id-1;Notify("单屏 · "+names[selected]+"    /    Ctrl + Alt + F 恢复三屏",1800);
        }else if(id==4){
            mode=0;Notify("三屏横排 · 鼠标放大",1400);
        }else if(id==9){
            mode=2;Notify("三屏等宽    /    Ctrl + Alt + F 恢复鼠标放大",1400);
        }else if(id==10){
            mode=4;Notify("一大两小    /    Ctrl + Alt + F 恢复横排",1400);
        }else if(id==5){
            pose.Inverted=!pose.Inverted;flip.Checked=pose.Inverted;
            try{var file=Path.Combine(path,"invert-yaw.txt");if(pose.Inverted)File.WriteAllText(file,"1");else if(File.Exists(file))File.Delete(file);}catch(IOException){}
            if(spatial!=null || mode==1)pose.Center();
        }else if(id==19){
            marked=!marked;marker.Checked=marked;
            if(renderer!=null)renderer.Precise=marked;
        }else if(id>=20&&id<=23){
            extras.Toggle(id);assist[id-20].Checked=extras.Get(id);
            until=0;
            if(id==23 && !editing)Notify(extras.Get(id)?"低头显示键位图，抬头收起":"已关闭低头显键",1250);
        }else if(id==7 || id==8){
            closing=true;tick.Stop();Hide();
            if(id==8)try{Display.Arrange(true);}catch(Exception e){Alert(e.Message);}
            Close();return;
        }
        if(editing)editor.Sync();
        reportAt=time.ElapsedMilliseconds+400;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x21 && !interacting){m.Result=new IntPtr(3);return;}
        if(interacting){
            int msg=m.Msg;
            if(msg==0x20){SetCursor(IntPtr.Zero);m.Result=new IntPtr(1);return;}
            if(msg==0x21){m.Result=new IntPtr(1);return;}
            if(msg==0x100 && m.WParam.ToInt32()==27){StopInteraction(true);return;}
            if(msg==6 && (m.WParam.ToInt64()&65535)!=0)spatial.Pointer.AwaitingClick=false;
            if(msg==0x215){spatial.Pointer.Up();}
            if(msg==0x7e || (msg==6 && (m.WParam.ToInt64()&65535)==0))StopInteraction(false);
            if(msg>=0x200 && msg<=0x20e){
                var input=spatial.Pointer;
                long lp=m.LParam.ToInt64();
                var pt=new Point((short)lp,(short)(lp>>16));
                if(msg==0x20a){
                    pt=PointToClient(pt);
                    if(!input.AwaitingClick && ClientRectangle.Contains(pt))input.Wheel(pt,(short)(m.WParam.ToInt64()>>16));
                }else if(msg==0x205){StopInteraction(true);}
                else if(msg==0x200){input.Move(pt);}
                else if(msg==0x201){
                    if(input.AwaitingClick){
                        SetForegroundWindow(Handle);
                        input.AwaitingClick=GetForegroundWindow()!=Handle;
                        if(input.AwaitingClick)return;
                    }
                    input.Down(pt,spatial.Now);
                    if(input.Drag!=0)Capture=true;
                }else if(msg==0x202){
                    input.Move(pt);input.Up();
                    if(Capture)Capture=false;
                }
                return;
            }
        }
        // A mouse can slip up from the right desktop onto the optical output.
        // Bring it home instead of leaving it on the narrow connection to the right desktop.
        if(m.Msg==0x200 && !closing && refreshAt==0 && output!=null && (renderer!=null||spatial!=null) && Control.MouseButtons==MouseButtons.None){
            Point p;
            if(Overview.GetPhysicalCursorPos(out p) && output.Rect.Contains(p)){
                ReturnHome();return;
            }
        }
        if(m.Msg==0x312 && registered!=null && registered.Contains(m.WParam.ToInt32())){
            int code=m.WParam.ToInt32()-100;
            if(extras.Picking&&code!=33)return;
            if(code==22&&editing)editor.Close();
            if(code==12 && editing){editor.Close();reportAt=0;}
            else {Action(code);if(code==12)FocusControls();}
            return;
        }
        if(m.Msg==0x8052){long id=m.WParam.ToInt64();if(id==4||id==8||id==11||id==12||id==33)Action((int)id);return;}
        if(m.Msg==0x7e && !closing && time!=null){refreshAt=time.ElapsedMilliseconds+900;}
        base.WndProc(ref m);
    }
    void Report(){
        if(!diagnostics)return;
        try{
            string s="Max 2 | USB="+pose.Online+" | packets="+pose.Count+" | frames="+frames+" | failed="+fails+
                " | console="+editing+" | excluded="+ControlCapture.Excluded+" | linked="+scene.Linked+
                " | panel="+extras.ConsoleBox+" laser="+extras.Laser+" room="+extras.Get(21)+" keys="+(extras.Map!=null)+" tilt="+extras.Get(23)+
                " deskView="+scene.AtDesk+" panorama="+(extras.Panorama!=null)+" riverside="+extras.Riverside+
                " | hotkeys="+String.Join(",",registered)+" | mode="+new[]{"mouse-triple","head-triple","equal","single","stacked","spatial"}[mode]+
                (spatial!=null?spatial.Diagnostic():" | capture="+renderer.Counts()+" | tiles="+String.Join(" ",renderer.Dest.Select(r=>r.ToString())))+
                (problem==""?"":" problem="+problem)+
                Environment.NewLine+String.Join(Environment.NewLine,monitors.Select(d=>d.ToString()))+Environment.NewLine+output;
            File.WriteAllText(Path.Combine(path,"viewer-status.txt"),s);
        }catch(Exception){}
    }
    void Frame(){
        if(closing)return;
        long now=time.ElapsedMilliseconds;
        if(refreshAt>0){
            if(now<refreshAt)return;
            refreshAt=0;
            if(!Bind()){Action(7);return;}
        }
        // A system move or DPI transition may relocate the actual output window
        // independently of the display list. Never present it on a captured area.
        if(RectangleToScreen(ClientRectangle)!=output.Rect){
            if(WindowState!=FormWindowState.Normal)WindowState=FormWindowState.Normal;
            Bounds=output.Rect;
            if(RectangleToScreen(ClientRectangle)!=output.Rect){refreshAt=now+500;return;}
        }
        if(homePending&&Control.MouseButtons==MouseButtons.None)ReturnHome();
        bool online=pose.Online;
        if(online!=wasOnline){
            if(!online && mode==1)Notify("未收到头转数据    /    临时跟随鼠标",2500);
            if(!online && mode==5)Notify("传感器暂时离线，空间视图已暂停头转",2400);
            if(online && mode==5)pose.Center();
            wasOnline=online;
        }
        double y,p,r;
        pose.Snapshot(out y,out p,out r);
        if(interacting){
            Point native;
            if((!spatial.Pointer.AwaitingClick && GetForegroundWindow()!=Handle) ||
               (!Capture && Overview.GetPhysicalCursorPos(out native) &&
               !output.Rect.Contains(native)))StopInteraction(false);
        }
        extras.Update(output.Rect.Size,now,p,online);
        if(spatial!=null){
            try{
                scene.Save(false);
                int revision=scene.revision;
                spatial.Frame(y,p,r,marked,now<until?badge:null,editing);
                if(editing && scene.revision!=revision)editor.Sync();
                frames++;
            }catch(Exception ex){fails++;Failed(ex);}
            if(now>reportAt){Report();reportAt=now+10000;}
            return;
        }
        if(mode==1 && online)selected=pose.Sector+1;
        if(renderer.Frame(Handle,mode==1 && !online?0:mode,selected,now<until?badge:null)){frames++;overviewReady=true;}
        else if(overviewReady)fails++;
        if(now>reportAt){Report();reportAt=now+30000;}
    }
    protected override void OnFormClosed(FormClosedEventArgs e){
        closing=true;tick.Stop();pose.Stop();
        foreach(int id in registered)UnregisterHotKey(Handle,id);
        if(editor!=null&&!editor.IsDisposed)editor.Close();
        LeaveSpace(false);
        Point last;
        if(monitors!=null && Overview.GetPhysicalCursorPos(out last) && !monitors[1].Rect.Contains(last) &&
          Control.MouseButtons==MouseButtons.None)GoHome(monitors[1].Rect);
        tray.Visible=false;tray.Dispose();menu.Dispose();tick.Dispose();if(renderer!=null)renderer.Dispose();
        extras.Dispose();
        base.OnFormClosed(e);
    }
}
