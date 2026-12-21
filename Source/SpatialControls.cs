// Max 2 viewer. Boost Software License 1.0, see LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal interface ISpatialEditor {
    int Current { get; set; }
    bool Linked { get; set; }
    double Distance { get; set; }
    double PanelWidth { get; set; }
    double Azimuth { get; set; }
    double Elevation { get; set; }
    void CenterView();
    void Preset(bool wide);
    string SizeLabel(int index);
}

internal sealed class SpatialControls : Form {
    static readonly Color Paper = Color.FromArgb(20,28,39);
    static readonly Color Subtle = Color.FromArgb(29,40,54);
    static readonly Color Raised = Color.FromArgb(44,58,73);
    static readonly Color TextInk = Color.FromArgb(238,244,250);
    static readonly Color Dim = Color.FromArgb(169,188,207);
    static readonly Color Mint = Color.FromArgb(103,226,198);
    static readonly Color DarkInk = Color.FromArgb(9,41,41);
    static readonly string[] Titles = {"左屏","笔记本","右屏"};
    static readonly string[] Modes = {"鼠标放大","头转放大","等宽横排","单屏查看","一大两小","空间悬停"};
    static readonly string[] FeatureNames={"激光指引","场景背景","键位图","低头显键"};
    static readonly string[] FeatureKeys={"L","B","T","Y"};
    const int FormWidth=696, FormHeight=708;
    readonly ISpatialEditor editor;
    readonly Action<int> command;
    readonly Func<int> getMode;
    readonly Func<bool> getInverted,getMarked,atDesk;
    readonly Func<int,bool> getOption;
    readonly Func<string> backgroundName;
    readonly LinkChoice[] features=new LinkChoice[FeatureNames.Length];
    readonly Button[] modes=new Button[6];
    readonly Button[] tabs = new Button[Titles.Length];
    readonly Label[] sizes=new Label[Titles.Length];
    readonly Button center,deskView,personalView,riverDesk,riverLounge;
    readonly Label note,status,single,background;
    readonly LinkChoice linked=new LinkChoice();
    readonly Panel helpPage=new Panel();
    Button yawToggle,markToggle,back;
    bool buildingHelp,helpOpen;
    readonly List<Axis> axes = new List<Axis>();
    readonly List<Font> fonts = new List<Font>();
    bool syncing,ready;
    double scale;
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();

    public SpatialControls(ISpatialEditor editor,Action<int> command,Func<int> getMode,
                           Func<bool> inverted=null,Func<bool> marked=null,Func<int,bool> option=null,
                           Func<bool> atDesk=null,Func<string> backgroundName=null) {
        this.editor=editor;
        this.command=command;
        this.getMode=getMode;
        getInverted=inverted;
        getMarked=marked;
        getOption=option;
        this.atDesk=atDesk;
        this.backgroundName=backgroundName;
        Text="Max 2 · 多屏控制台";
        AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        ShowInTaskbar=false;
        MaximizeBox=false;MinimizeBox=false;
        StartPosition=FormStartPosition.Manual;
        BackColor=Paper; ForeColor=TextInk;
        DoubleBuffered=true;
        AccessibleName=Text;
        Rectangle work=Screen.PrimaryScreen.WorkingArea;
        scale=Fit(GetDpiForSystem(),work);
        SuspendLayout();
        ClientSize=new Size(P(FormWidth),P(FormHeight));
        Location=new Point(work.Left+(work.Width-Width)/2,work.Top+(work.Height-Height)/2);
        Font=MakeFont(14,false);
        Caption("多屏控制台",20,9,198,34,22,TextInk,true);
        status=Caption("",21,42,197,23,13,Dim,false);
        var interact=Command("场景互动",226,18,118,38,delegate{Run(32);});
        interact.AccessibleDescription="Ctrl + Alt + M 进入或退出场景互动，右键退出";
        interact.BackColor=Color.FromArgb(79,57,39);
        interact.ForeColor=Color.FromArgb(255,214,154);
        interact.FlatAppearance.MouseOverBackColor=Color.FromArgb(106,74,45);
        interact.FlatAppearance.MouseDownBackColor=Color.FromArgb(63,44,32);
        center=Command("面向前方回正",352,18,136,38,delegate{Run(11);});
        Command("帮助与设置",496,18,94,38,delegate{Run(6);});
        Command("隐藏",598,18,76,38,Close);

        var side=Caption("",0,76,188,428,13,Dim,false);side.BackColor=Subtle;side.SendToBack();
        Caption("显示模式",18,90,150,28,14,Dim,true).BackColor=Subtle;
        int[] order={5,0,2,4,1};
        int[] ids={11,4,9,10,0};
        for(int i=0;i<order.Length;i++){
            int mode=order[i],id=ids[i];
            modes[mode]=Command(Modes[mode],16,126+i*43,156,36,delegate{Run(id);});
        }
        single=Caption("单屏查看",18,354,150,28,14,Dim,true);
        single.BackColor=Subtle;
        for(int i=0;i<3;i++){
            int id=i+1;
            Command(new[]{"左","中","右"}[i],16+i*54,388,48,34,delegate{Run(id);}).AccessibleName="单独查看"+Titles[i];
        }
        Caption("拉近 / 推远",18,442,166,25,13,TextInk,true).BackColor=Subtle;
        Caption("Ctrl + Alt + PgUp / PgDn",18,466,167,25,12,Dim,false).BackColor=Subtle;

        Caption("空间布局",210,90,205,34,17,TextInk,true);
        linked.FlatStyle=FlatStyle.Flat;
        linked.Text="联动三屏大小";
        linked.AccessibleName="联动三屏大小，同步调节三个桌面的远近和宽度";
        linked.Font=MakeFont(14,true);
        linked.AutoSize=false;
        linked.Cursor=Cursors.Hand;
        linked.CheckedChanged+=delegate{
            if(syncing)return;
            bool value=linked.Checked;
            Edit(delegate{editor.Linked=value;});
        };
        Place(linked,512,89,162,34);

        for(int i=0;i<tabs.Length;i++){
            int panel=i;
            int left=210+i*157;
            Action select=delegate{editor.Current=panel;Sync();};
            tabs[i]=Command(Titles[i],left,136,150,39,select);
            sizes[i]=Caption("",left,175,150,36,12,Dim,false);
            sizes[i].TextAlign=ContentAlignment.MiddleCenter;
            sizes[i].Cursor=Cursors.Hand;
            sizes[i].Click+=delegate{if(!syncing)select();};
        }
        note=Caption("",210,223,464,26,13,Dim,false);
        Line(257);

        AddAxis("远近","近","远","米",0.60m,5m,0.05m,2,delegate{return editor.Distance;},v=>editor.Distance=v);
        AddAxis("宽度","窄","宽","米",0.12m,3m,0.01m,2,delegate{return editor.PanelWidth;},v=>editor.PanelWidth=v);
        AddAxis("左右","左","右","°",-130m,130m,1m,0,delegate{return editor.Azimuth;},v=>editor.Azimuth=v);
        AddAxis("高低","低","高","°",-45m,45m,1m,0,delegate{return editor.Elevation;},v=>editor.Elevation=v);
        Line(434);
        Caption("预设",210,453,46,33,14,TextInk,true);
        deskView=Command("书桌全景",258,451,98,36,delegate{Run(24);});
        personalView=Command("个人布局",364,451,98,36,delegate{Run(25);});
        deskView.AccessibleDescription="在书桌上同时查看三屏，Ctrl + Alt + D 切换布局";
        personalView.AccessibleDescription="恢复个人设置的屏幕大小和位置，Ctrl + Alt + D 切换布局";
        Command("0.8 米阅读",470,451,98,36,delegate{Run(27);});
        Command("恢复默认",576,451,98,36,delegate{Run(28);});
        var rule=new Panel{BackColor=Raised};
        Place(rule,0,504,FormWidth,1);
        var shortcutFont=MakeFont(12,false);
        var titleFont=MakeFont(15,true);
        for(int i=0;i<features.Length;i++){
            int id=i+20;
            var feature=new LinkChoice {
                Text=FeatureNames[i],AccessibleName=FeatureNames[i],
                Shortcut="Ctrl + Alt + "+FeatureKeys[i], ShortcutFont=shortcutFont,Font=titleFont,
                FlatStyle=FlatStyle.Flat, AutoSize=false, AutoCheck=false,
                Cursor=Cursors.Hand, Enabled=option!=null
            };
            feature.AccessibleDescription=feature.Shortcut;
            feature.Click+=delegate{if(!syncing)Run(id);};
            features[i]=feature;
            Place(feature,20+166*i,518,156,59);
        }
        background=Caption("",20,586,228,23,14,TextInk,true);
        background.AutoEllipsis=true;
        background.AccessibleName="当前背景";
        Caption("Ctrl + Alt + V 切换江畔视角",20,609,228,23,13,Dim,false);
        riverDesk=Command("江畔书桌",258,590,98,38,delegate{Run(34);});
        riverLounge=Command("江畔客厅",364,590,98,38,delegate{Run(35);});
        riverDesk.AccessibleDescription="江畔夜读的书桌视角，Ctrl + Alt + V 切换视角";
        riverLounge.AccessibleDescription="江畔夜读的客厅视角，Ctrl + Alt + V 切换视角";
        var import=Command("导入背景…",470,590,98,38,delegate{Run(30);});
        import.AccessibleDescription="Ctrl + Alt + I，选择 JPG 或 PNG 背景图片";
        Command("恢复内置",576,590,98,38,delegate{Run(31);}).AccessibleDescription="恢复内置背景";
        var footer=Caption("",0,644,FormWidth,64,13,Dim,false);
        footer.BackColor=Subtle;
        footer.SendToBack();
        Caption("Ctrl + Alt + Q 鼠标回主屏     Esc 隐藏",20,658,317,36,13,Dim,false).BackColor=Subtle;
        Command("退出并保留虚拟屏",344,658,157,36,delegate{Run(7);});
        var end=Command("停用虚拟屏并退出",509,658,165,36,delegate{Run(8);});
        end.ForeColor=Color.FromArgb(255,198,174);
        BuildHelp();
        ResumeLayout(false);
        ready=true;
        Sync();
    }
    void Run(int id){
        // Commands may request a synchronous refresh while changing the scene.
        // Read the final state once, after the command has finished.
        if(syncing)return;
        syncing=true;
        try{command(id);}
        finally{syncing=false;Sync();}
    }
    void BuildHelp(){
        helpPage.Dock=DockStyle.Fill;
        helpPage.BackColor=Paper;
        helpPage.Visible=false;
        helpPage.AccessibleName="帮助与设置";
        Controls.Add(helpPage);
        helpPage.SuspendLayout();
        buildingHelp=true;
        Caption("帮助与设置",20,9,312,34,22,TextInk,true);
        Caption("按住 Ctrl + Alt，再按下方对应的键。",21,43,398,24,14,Dim,false);
        back=Command("返回控制台",466,18,126,38,ToggleHelp);
        Accent(back,true);
        Command("隐藏",600,18,74,38,Close);

        var shortcuts=Caption("",0,81,FormWidth,264,14,Dim,false);
        shortcuts.BackColor=Subtle;shortcuts.SendToBack();
        Caption("显示模式与控制台",22,92,292,30,16,TextInk,true).BackColor=Subtle;
        Caption("空间辅助与位置",352,92,296,30,16,TextInk,true).BackColor=Subtle;
        string[] keys={"S","F","0","1 / 2 / 3","R","K","H","D","L","B","T","Y","PgUp","PgDn"};
        string[] descriptions={
            "进入空间模式，面向前方回正","放大鼠标所在的屏幕","三屏等宽横排","单独查看左屏、中屏、右屏","转头放大对应屏幕",
            "打开或隐藏控制台","把所选屏幕固定在当前朝向",
            "切换书桌全景与个人布局","切换激光指引","显示或隐藏场景背景","固定显示或收起键位图","切换低头显键","拉近选中的屏幕","推远选中的屏幕"};
        for(int i=0;i<keys.Length;i++){
            int left=i<7?22:352,y=124+30*(i%7),keyWidth=i<7?82:74;
            Caption(keys[i],left,y,keyWidth,29,14,Mint,true).BackColor=Subtle;
            Caption(descriptions[i],left+keyWidth,y,326-keyWidth,29,14,TextInk,false).BackColor=Subtle;
        }
        HelpLine(0,"场景互动","Ctrl + Alt + M 进出。左键点可乐，右键退出。Ctrl + Alt + Q 鼠标回主屏。");
        HelpLine(1,"移动与缩放","移到每屏右下角展开按钮，按住按钮拖动可移动或缩放。滚轮也能缩放。");
        HelpLine(2,"键位图","标准 QWERTY 静态参考图，标出 F、J 两个定位键，不读取按键。");
        HelpLine(3,"低头显键","需头转传感器。面向前方回正后，低头显示键位图，抬头收起。");
        HelpLine(4,"书桌全景","在书桌上同时查看三屏。切回“个人布局”可恢复原来的大小和位置。");
        HelpLine(5,"0.8 米阅读","三屏环绕排列，虚拟距离 0.8 米、宽度 1.05 米。转头查看左右屏。");
        HelpLine(6,"单独调节","关闭“联动三屏大小”，选中目标屏幕后分别调节远近和宽度。");
        HelpLine(7,"江畔夜读","Ctrl + Alt + V 切换书桌与客厅。Ctrl + Alt + I 导入 JPG 或 PNG 全景图或照片。");
        var options=Caption("",0,604,FormWidth,104,14,Dim,false);
        options.BackColor=Subtle;options.SendToBack();
        yawToggle=Command("反转左右方向",21,619,196,39,delegate{Run(5);});
        markToggle=Command("显示点击圆环",228,619,196,39,delegate{Run(19);});
        Caption("点按按钮切换设置",445,619,228,39,13,Dim,false).BackColor=Subtle;
        Caption("眼镜内同步显示控制台。按 Esc 返回控制台，再按 Esc 隐藏。",21,666,655,29,13,Dim,false).BackColor=Subtle;
        buildingHelp=false;
        helpPage.ResumeLayout(false);
    }
    void HelpLine(int index,string title,string detail){
        int y=351+31*index;
        Caption(title,21,y,109,29,14,Mint,true);
        Caption(detail,134,y,542,29,14,TextInk,false);
    }
    public void ToggleHelp(){
        if(!ready || Disposing || IsDisposed)return;
        SuspendLayout();
        helpOpen=!helpOpen;
        foreach(Control child in Controls)if(child!=helpPage)child.Visible=!helpOpen;
        helpPage.Visible=helpOpen;
        if(helpOpen)helpPage.BringToFront();
        ResumeLayout(true);
        Sync();
        if(Visible)(helpOpen?back:center).Focus();
    }
    void OptionState(Button button,string title,Func<bool> read){
        bool enabled=read!=null && read();
        button.Text=read==null?title:title+(enabled?"    已开启":"    已关闭");
        Accent(button,enabled);
    }
    // Capture the intended edit before changing modes. The viewer may notify us
    // synchronously while preparing the spatial canvas or resolving overlap.
    void Edit(Action commit){
        if(!ready||syncing||Disposing||IsDisposed)return;
        syncing=true;
        try{
            if(getMode()!=5)command(18);
            if(ready && !IsDisposed && getMode()==5)commit();
        }finally{
            syncing=false;
            Sync();
        }
    }

    double Fit(uint dpi,Rectangle area) {
        double preferred=dpi>0?dpi/96.0:1;
        return Math.Max(0.75,Math.Min(preferred,Math.Min((area.Width-56)/(double)FormWidth,(area.Height-55*preferred)/FormHeight)));
    }
    int P(double n){return (int)Math.Round(n*scale);}
    Font MakeFont(int n,bool bold){
        var f=new Font("Microsoft YaHei UI",P(n),bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        fonts.Add(f);return f;
    }
    void Place(Control c,int x,int y,int w,int h){
        c.Bounds=new Rectangle(P(x),P(y),P(w),P(h));
        c.Margin=Padding.Empty;
        if(buildingHelp)helpPage.Controls.Add(c);
        else Controls.Add(c);
    }
    Label Caption(string text,int x,int y,int w,int h,int size,Color color,bool bold){
        Label l=new Label{Text=text,ForeColor=color,BackColor=Paper,Font=MakeFont(size,bold),
            AutoSize=false,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};
        Place(l,x,y,w,h);return l;
    }
    void Line(int y){
        var l=new Panel{BackColor=Raised};Place(l,210,y,464,1);
    }
    sealed class ControlButton:Button {
        protected override void OnPaint(PaintEventArgs e){
            if(Enabled){base.OnPaint(e);return;}
            e.Graphics.Clear(Subtle);
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Color.FromArgb(134,151,168),
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
        }
    }
    Button Command(string text,int x,int y,int w,int h,Action click){
        Button b=new ControlButton{Text=text,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,Cursor=Cursors.Hand,
            Font=MakeFont(14,true),Padding=Padding.Empty};
        b.FlatAppearance.BorderSize=0;
        Accent(b,false);
        b.Click+=delegate{if(!syncing)click();};
        Place(b,x,y,w,h);return b;
    }
    static void Accent(Button b,bool selected){
        b.BackColor=selected?Mint:Raised;
        b.ForeColor=selected?DarkInk:TextInk;
        b.FlatAppearance.MouseOverBackColor=selected?Color.FromArgb(139,237,214):Color.FromArgb(58,75,94);
        b.FlatAppearance.MouseDownBackColor=selected?Color.FromArgb(75,206,179):Color.FromArgb(68,91,111);
    }
    sealed class LinkChoice:CheckBox {
        internal string Shortcut;
        internal Font ShortcutFont;
        bool hover;
        public LinkChoice(){
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            bool tile=Shortcut!=null;
            int mid=Height/2,r=Math.Max(6,tile?Height*9/59:Height/4);
            int pad=tile?Height/5:2,x=Width-4*r-pad;
            bool on=Enabled && Checked;
            var surface=on?(hover?Color.FromArgb(32,81,82):Color.FromArgb(25,67,67)):(hover?Raised:Subtle);
            g.Clear(tile?surface:Paper);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var brush=new SolidBrush(on?Mint:tile?Color.FromArgb(70,88,106):Raised)){
                g.FillRectangle(brush,x+r,mid-r,2*r,2*r);
                g.FillEllipse(brush,x,mid-r,2*r,2*r);
                g.FillEllipse(brush,x+2*r,mid-r,2*r,2*r);
                brush.Color=on?DarkInk:tile?TextInk:Dim;
                int inset=Math.Max(2,r/5);
                g.FillEllipse(brush,x+(on?2*r:0)+inset,mid-r+inset,2*(r-inset),2*(r-inset));
            }
            const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
            if(tile){
                int w=x-pad-2;
                TextRenderer.DrawText(g,Text,Font,new Rectangle(pad,Height/10,w,Height*2/5),
                    on?Mint:Enabled?TextInk:Dim,flags|TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g,Shortcut,ShortcutFont,new Rectangle(pad,mid,w,Height*2/5),
                    Dim,flags|TextFormatFlags.NoPadding);
            }else TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-r,Height),on?Mint:Dim,flags|TextFormatFlags.Right);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle,TextInk,Paper);
        }
    }

    public void Sync(){
        if(!ready || syncing || IsDisposed || Disposing)return;
        syncing=true;
        try{
            OptionState(yawToggle,"反转左右方向",getInverted);
            OptionState(markToggle,"显示点击圆环",getMarked);
            string scene=backgroundName==null?null:backgroundName();
            background.Text="当前背景  ·  "+(String.IsNullOrWhiteSpace(scene)?"内置夜景":scene);
            Accent(riverDesk,scene=="江畔夜读 · 书桌");
            Accent(riverLounge,scene=="江畔夜读 · 客厅");
            if(getOption!=null)for(int i=0;i<features.Length;i++)features[i].Checked=getOption(i+20);
            int current=editor.Current;
            if(current<0 || current>=tabs.Length)return;
            int mode=getMode();
            bool showLayout=mode==5 && atDesk!=null;
            bool desk=showLayout && atDesk();
            Accent(deskView,desk);
            Accent(personalView,showLayout && !desk);
            for(int i=0;i<modes.Length;i++)if(modes[i]!=null)Accent(modes[i],mode==i);
            single.ForeColor=mode==3?Mint:Dim;
            status.Text="当前视图    ·    "+(mode>=0 && mode<Modes.Length?Modes[mode]:"正在切换");
            center.Text=mode==5?"面向前方回正":"进入空间并回正";
            Accent(center,true);
            for(int i=0;i<tabs.Length;i++){
                bool chosen=current==i;
                Accent(tabs[i],chosen);
                sizes[i].BackColor=chosen?Color.FromArgb(25,67,67):Subtle;
                sizes[i].ForeColor=chosen?Mint:Dim;
                sizes[i].Text=editor.SizeLabel(i);
                tabs[i].AccessibleDescription=sizes[i].Text;
            }
            linked.Checked=editor.Linked;
            if(mode!=5)note.Text="调整空间参数或使用预设时，会自动进入空间悬停。";
            else note.Text=editor.Linked?"三屏同步调整远近和宽度，自动留出间距以避免重叠。":"单独调节当前屏幕的大小，其他屏幕会自动避让。";
            foreach(var a in axes)a.Read();
        }finally{syncing=false;}
    }
    sealed class Axis {
        public Rail Slider;
        public NumericUpDown Number;
        public Func<double> ReadValue;
        public Action<double> WriteValue;
        public void Read(){
            double current=ReadValue();
            if(Double.IsNaN(current)||Double.IsInfinity(current))return;
            decimal v=Math.Max(Number.Minimum,Math.Min(Number.Maximum,Math.Round((decimal)current,Number.DecimalPlaces)));
            Number.Value=v; Slider.Value=v;
        }
    }
    void AddAxis(string name,string low,string high,string unit,decimal min,decimal max,decimal step,int digits,
                 Func<double> read,Action<double> write){
        int y=270+axes.Count*39;
        var a=new Axis{ReadValue=read,WriteValue=write};
        Caption(name,210,y,45,31,14,TextInk,true);
        Caption(low,260,y,25,31,13,Dim,false);
        Caption(high,534,y,25,31,13,Dim,false);
        a.Slider=new Rail(min,max,step){AccessibleName=name+"滑块"};
        Place(a.Slider,282,y,246,31);
        a.Number=new NumericUpDown{DecimalPlaces=digits,Minimum=min,Maximum=max,Increment=step,
            BorderStyle=BorderStyle.FixedSingle,BackColor=Subtle,ForeColor=TextInk,Font=MakeFont(15,false),
            TextAlign=HorizontalAlignment.Right,AccessibleName=name+"（"+unit+"）"};
        Place(a.Number,566,y+2,78,27);
        Caption(unit,652,y,22,31,14,Dim,false);
        a.Slider.Edited+=delegate(decimal value){if(!syncing)a.Number.Value=value;};
        a.Number.ValueChanged+=delegate{
            if(syncing)return;
            double value=(double)a.Number.Value;
            Edit(delegate{a.WriteValue(value);});
        };
        axes.Add(a);
    }
    sealed class Rail : Control {
        readonly decimal minimum,maximum,step;
        decimal value;
        public event Action<decimal> Edited;
        public decimal Value{
            get{return value;}
            set{if(this.value!=value){this.value=value;Invalidate();}}
        }
        public Rail(decimal min,decimal max,decimal increment){
            minimum=min;maximum=max;step=increment;value=min;
            Cursor=Cursors.Hand;
            BackColor=Paper;TabStop=true;AccessibleRole=AccessibleRole.Slider;
            SetStyle(ControlStyles.Selectable|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
        }
        int MarginWidth{get{return Math.Max(6,Height/3);}}
        int RangeWidth{get{return Math.Max(1,Width-2*MarginWidth);}}
        int Loc(decimal v){return MarginWidth+(int)Math.Round((v-minimum)*RangeWidth/(maximum-minimum));}
        void Change(decimal v){
            var next=Math.Max(minimum,Math.Min(maximum,v));
            if(next!=value && Edited!=null)Edited(next);
        }
        void MoveTo(int x){
            decimal rel=(maximum-minimum)*(x-MarginWidth)/RangeWidth;
            Change(minimum+Math.Round(rel/step)*step);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Left){Focus();Capture=true;MoveTo(e.X);}
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(Capture && e.Button==MouseButtons.Left)MoveTo(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(e.Button==MouseButtons.Left)Capture=false;
            base.OnMouseUp(e);
        }
        protected override bool IsInputKey(Keys key){
            if(key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down||key==Keys.Home||key==Keys.End)return true;
            return base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.Modifiers!=Keys.None){base.OnKeyDown(e);return;}
            switch(e.KeyCode){
                case Keys.Left:case Keys.Down:Change(value-step);break;
                case Keys.Right:case Keys.Up:Change(value+step);break;
                case Keys.Home:Change(minimum);break;
                case Keys.End:Change(maximum);break;
                default:base.OnKeyDown(e);return;
            }
            e.Handled=true;
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int x=Loc(value),mid=Height/2,r=Math.Max(4,Height/5);
            int start=minimum<0?Loc(0):MarginWidth;
            using(var line=new Pen(Raised,Math.Max(3,Height/8)))
            using(var fill=new SolidBrush(Mint)){
                line.StartCap=line.EndCap=LineCap.Round;
                g.DrawLine(line,MarginWidth,mid,Width-MarginWidth,mid);
                line.Color=Mint;
                if(start!=x)g.DrawLine(line,start,mid,x,mid);
                if(minimum<0)g.FillRectangle(Brushes.White,start-1,mid-r/2,2,r);
                g.FillEllipse(fill,x-r,mid-r,2*r,2*r);
                if(Focused && ShowFocusCues)g.DrawEllipse(Pens.White,x-r-3,mid-r-3,2*r+6,2*r+6);
            }
        }
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key){
        if(key==Keys.Escape){
            if(helpOpen)ToggleHelp();else Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg,key);
    }
    void ResizeFonts(Control parent,float ratio){
        foreach(Control c in parent.Controls){
            if(c==helpPage){ResizeFonts(c,ratio);continue;}
            if(c.Font==null)continue;
            var font=new Font(c.Font.FontFamily,c.Font.Size*ratio,c.Font.Style,GraphicsUnit.Pixel);
            fonts.Add(font);c.Font=font;
        }
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x02E0 && ready){
            var b=(NativeRect)Marshal.PtrToStructure(m.LParam,typeof(NativeRect));
            var area=Screen.FromPoint(new Point(b.Left,b.Top)).WorkingArea;
            var next=Fit((uint)(m.WParam.ToInt64()&65535),area);
            if(Math.Abs(next-scale)>0.001){
                float ratio=(float)(next/scale);
                SuspendLayout();
                Scale(new SizeF(ratio,ratio));
                ResizeFonts(this,ratio);
                scale=next;
                Font shortcut=MakeFont(12,false);
                foreach(var feature in features)feature.ShortcutFont=shortcut;
                ClientSize=new Size(P(FormWidth),P(FormHeight));
                ResumeLayout(true);
            }
            Location=new Point(b.Left,b.Top);
            m.Result=IntPtr.Zero;return;
        }
        base.WndProc(ref m);
    }
    [StructLayout(LayoutKind.Sequential)] struct NativeRect{public int Left,Top,Right,Bottom;}
    protected override void Dispose(bool disposing){
        ready=false;
        base.Dispose(disposing);
        if(disposing){foreach(var f in fonts)f.Dispose();fonts.Clear();}
    }
}
