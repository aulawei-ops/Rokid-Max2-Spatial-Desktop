// Max 2 viewer for Windows. BSL-1.0, see LICENSE.txt.
// Source and output coordinates are physical screen pixels throughout.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

internal static class ViewLayout {
    public static Rectangle Fit(Rectangle slot,Size source){
        double k=Math.Min((double)slot.Width/source.Width,(double)slot.Height/source.Height);
        int w=Math.Min(slot.Width,Math.Max(1,(int)Math.Round(source.Width*k)));
        int h=Math.Min(slot.Height,Math.Max(1,(int)Math.Round(source.Height*k)));
        return new Rectangle(slot.X+(slot.Width-w)/2,slot.Y+(slot.Height-h)/2,w,h);
    }
    // mode 0 mouse, 1 head, 2 equal, 3 single screen, 4 large on left.
    public static void Arrange(Size canvas,Rectangle[] source,int mode,int active,Rectangle[] dst){
        int w=canvas.Width,h=canvas.Height;
        int gap=Math.Max(8,w/160),outer=gap;
        for(int i=0;i<3;i++)dst[i]=Rectangle.Empty;
        if(mode==3){dst[active]=Fit(new Rectangle(Point.Empty,canvas),source[active].Size);return;}
        if(mode==4){
            int l=(int)((w-3*gap)*0.59);
            int x=l+2*gap,r=w-gap-x,b=(h-3*gap)/2;
            dst[active]=Fit(new Rectangle(outer,gap,l,h-2*gap),source[active].Size);
            int line=0;
            for(int i=0;i<3;i++)if(i!=active)dst[i]=Fit(new Rectangle(x,gap+(line++)*(b+gap),r,b),source[i].Size);
            return;
        }
        int total=w-2*outer-2*gap;
        int side=mode==2?total/3:(int)Math.Round(total*0.20);
        int left=outer;
        for(int i=0;i<3;i++){
            int width=i==active?total-2*side:side;
            dst[i]=Fit(new Rectangle(left,outer,width,h-2*outer),source[i].Size);
            left+=width+gap;
        }
    }
    // Map pixel centres after integer rounding of each destination edge, including negative screen origins.
    static int Pixel(int p,int from,int to){return (int)(((2L*p+1)*to)/(2L*from));}
    public static Point Map(Point physical,Rectangle src,Rectangle dst){
        return new Point(dst.Left+Pixel(physical.X-src.Left,src.Width,dst.Width),
                         dst.Top+Pixel(physical.Y-src.Top,src.Height,dst.Height));
    }
    public static int Hit(Point pt,Rectangle[] src){
        for(int i=0;i<src.Length;i++)if(src[i].Contains(pt))return i;
        return -1;
    }
}

internal sealed class Overview : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct CursorInfo {public int size,flags; public IntPtr cursor;public Point pos;}
    [StructLayout(LayoutKind.Sequential)] struct IconInfo {public int icon,x,y;public IntPtr mask,color;}
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo ci);
    [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h,out IconInfo i);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr c,int w,int h,int n,IntPtr b,int f);
    [DllImport("user32.dll")] internal static extern bool GetPhysicalCursorPos(out Point pt);
    [DllImport("user32.dll")] internal static extern bool SetPhysicalCursorPos(int x,int y);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,int op);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
    [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc,int x,int y,IntPtr p);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,int sw,int sh,int op);
    [DllImport("gdi32.dll")] static extern bool PatBlt(IntPtr dc,int x,int y,int w,int h,int op);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc,int w,int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    const int Copy=0x00cc0020;
    sealed class Surface : IDisposable {
        public IntPtr dc;
        IntPtr bmp,old;
        public Size size;
        public Surface(Size s){
            size=s;
            IntPtr screen=GetDC(IntPtr.Zero);
            try{
                dc=CreateCompatibleDC(screen);bmp=CreateCompatibleBitmap(screen,s.Width,s.Height);
                if(dc==IntPtr.Zero||bmp==IntPtr.Zero){Dispose();throw new Exception("无法创建屏幕缓冲区。");}
                old=SelectObject(dc,bmp);
                SetStretchBltMode(dc,4);SetBrushOrgEx(dc,0,0,IntPtr.Zero);
            }finally{ReleaseDC(IntPtr.Zero,screen);}
        }
        public void Dispose(){
            if(dc!=IntPtr.Zero){if(old!=IntPtr.Zero)SelectObject(dc,old);DeleteDC(dc);dc=IntPtr.Zero;}
            if(bmp!=IntPtr.Zero){DeleteObject(bmp);bmp=IntPtr.Zero;}
        }
    }
    // Slow desktop reads and downsampling run off the presentation thread.
    // The cursor is sampled again immediately before each presentation.
    sealed class Feed : IDisposable {
        readonly Rectangle src;
        readonly object sync=new object();
        readonly AutoResetEvent changed=new AutoResetEvent(false);
        readonly Thread worker;
        Size desired;
        int interval=100;
        volatile bool stop;
        Surface front;
        public int Frames,Errors;
        public Feed(Rectangle r){
            src=r;worker=new Thread(Capture){IsBackground=true,Name="Max2 desktop "+r.X};worker.Start();
        }
        public void Request(Size size,bool focus){
            lock(sync){
                int delay=focus?25:132;
                if(desired!=size || interval!=delay){desired=size;interval=delay;changed.Set();}
            }
        }
        public bool Paint(IntPtr dst,Rectangle rect){
            lock(sync){
                if(front==null)return false;
                try {
                    if(front.size==rect.Size)return BitBlt(dst,rect.X,rect.Y,rect.Width,rect.Height,front.dc,0,0,Copy);
                    // The last snapshot fills the new rectangle while the first full-resolution frame arrives.
                    return StretchBlt(dst,rect.X,rect.Y,rect.Width,rect.Height,front.dc,0,0,front.size.Width,front.size.Height,Copy);
                }finally{GdiFlush();}
            }
        }
        void Capture(){
            Surface back=null;
            var sw=Stopwatch.StartNew();
            try{
                while(!stop){
                    Size size; int delay;
                    lock(sync){size=desired;delay=interval;}
                    if(size.IsEmpty){changed.WaitOne(300);continue;}
                    sw.Restart();
                    if(back==null||back.size!=size){if(back!=null)back.Dispose();back=new Surface(size);}
                    bool ok;
                    var desktop=GetDC(IntPtr.Zero);
                    try{
                        ok=size==src.Size?BitBlt(back.dc,0,0,size.Width,size.Height,desktop,src.X,src.Y,Copy):
                            StretchBlt(back.dc,0,0,size.Width,size.Height,desktop,src.X,src.Y,src.Width,src.Height,Copy);
                        GdiFlush();
                    }finally{ReleaseDC(IntPtr.Zero,desktop);}
                    if(ok){
                        lock(sync){var old=front;front=back;back=old;Frames++;}
                    }else{Errors++;delay=120;}
                    changed.WaitOne(Math.Max(1,delay-(int)sw.ElapsedMilliseconds));
                }
            }catch(Exception){Errors++;}
            finally{
                if(back!=null)back.Dispose();
                lock(sync){if(front!=null)front.Dispose();front=null;}
            }
        }
        public void Dispose(){stop=true;changed.Set();if(worker.Join(500))changed.Dispose();}
    }
    readonly Surface frame;
    Surface background;
    int backgroundVersion=-1;
    internal ViewExtras Extras;
    readonly Feed[] feeds=new Feed[3];
    internal readonly Rectangle[] Sources=new Rectangle[3];
    internal readonly Rectangle[] Dest=new Rectangle[3];
    readonly Font label=new Font("Microsoft YaHei UI",18,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly string[] names={"左屏","笔记本","右屏"};
    readonly Pen accent=new Pen(Color.FromArgb(76,225,195),2);
    readonly Pen muted=new Pen(Color.FromArgb(58,72,86),1);
    readonly Brush tint=new SolidBrush(Color.FromArgb(115,236,211));
    readonly Brush grey=new SolidBrush(Color.FromArgb(168,184,199));
    readonly Pen ring=new Pen(Color.Black,4);
    public int HotScreen=-1;
    public int Shown=-1;
    public bool Precise=true;
    public Overview(Size size,Display[] monitors){
        frame=new Surface(size);
        SetStretchBltMode(frame.dc,3);
        for(int i=0;i<3;i++){Sources[i]=monitors[i].Rect; feeds[i]=new Feed(Sources[i]);}
    }
    public string Counts(){
        return String.Format("{0},{1},{2} errors={3}",feeds[0].Frames,feeds[1].Frames,feeds[2].Frames,feeds[0].Errors+feeds[1].Errors+feeds[2].Errors);
    }
    public void Dispose(){
        foreach(var feed in feeds)if(feed!=null)feed.Dispose();
        if(background!=null)background.Dispose();
        frame.Dispose();label.Dispose();accent.Dispose();muted.Dispose();tint.Dispose();grey.Dispose();ring.Dispose();
    }
    internal static void Mark(Graphics g,Point p,Pen dark,Pen bright){
        g.DrawEllipse(dark,p.X-6,p.Y-6,12,12);
        g.DrawEllipse(bright,p.X-6,p.Y-6,12,12);
        g.FillRectangle(Brushes.Black,p.X-1,p.Y-1,3,3);
        g.FillRectangle(Brushes.White,p.X,p.Y,1,1);
    }
    void Pointer(int which,Point pt){
        CursorInfo ci=new CursorInfo{size=Marshal.SizeOf(typeof(CursorInfo))};
        if(!GetCursorInfo(ref ci) || (ci.flags&3)!=1)return;
        Point target=Point.Empty;
        bool console=Extras!=null&&Extras.PanelPoint(pt,out target);
        if(!console){
            if(which<0||Dest[which].IsEmpty||ControlCapture.OverControls(pt))return;
            target=ViewLayout.Map(pt,Sources[which],Dest[which]);
            if(Extras!=null && Extras.ConsoleBox.Contains(target))return;
        }
        if(Extras!=null && Extras.Laser)
            using(var g=Graphics.FromHdc(frame.dc))LaserGuide.Draw(g,frame.size,target,false);
        IconInfo icon;
        if(GetIconInfo(ci.cursor,out icon)){
            try{DrawIconEx(frame.dc,target.X-icon.x,target.Y-icon.y,ci.cursor,0,0,0,IntPtr.Zero,3);}
            finally{if(icon.mask!=IntPtr.Zero)DeleteObject(icon.mask);if(icon.color!=IntPtr.Zero)DeleteObject(icon.color);}
        }
        if(Precise)using(var g=Graphics.FromHdc(frame.dc))Mark(g,target,ring,accent);
    }
    void Caption(int mode,int focus,string badge){
        if(mode==3 && String.IsNullOrEmpty(badge))return;
        using(var g=Graphics.FromHdc(frame.dc)){
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            if(mode!=3)for(int i=0;i<3;i++){
                Rectangle r=Dest[i];
                bool hot=i==focus;
                g.DrawRectangle(hot?accent:muted,r.X-2,r.Y-2,r.Width+3,r.Height+3);
                if(mode==4)continue;
                var text=names[i];
                var w=g.MeasureString(text,label).Width;
                g.DrawString(text,label,hot?tint:grey,r.X+(r.Width-w)/2,r.Bottom+13);
            }
            if(!String.IsNullOrEmpty(badge)){
                var sw=(int)Math.Ceiling(g.MeasureString(badge,label).Width)+44;
                int l=(frame.size.Width-sw)/2;
                g.FillRectangle(Brushes.Black,l,14,sw,42);
                g.DrawString(badge,label,tint,l+22,22);
            }
        }
    }
    public bool Frame(IntPtr hwnd,int mode,int selected,string badge){
        Point pt;
        int which=GetPhysicalCursorPos(out pt)&&!ControlCapture.OverControls(pt)?ViewLayout.Hit(pt,Sources):-1;
        if(which>=0)HotScreen=which;
        if((mode==0||mode==2||mode==4)&&HotScreen>=0)selected=HotScreen;
        Shown=selected;
        ViewLayout.Arrange(frame.size,Sources,mode,selected,Dest);
        if(Extras!=null&&Extras.Desk!=null){
            if(background==null||backgroundVersion!=Extras.BackgroundVersion){
                if(background==null)background=new Surface(frame.size);
                backgroundVersion=Extras.BackgroundVersion;
                using(var g=Graphics.FromHdc(background.dc)){
                    g.DrawImage(Extras.Desk,new Rectangle(Point.Empty,frame.size));
                    using(var shade=new SolidBrush(Color.FromArgb(38,2,6,12)))g.FillRectangle(shade,0,0,frame.size.Width,frame.size.Height);
                }
            }
            BitBlt(frame.dc,0,0,frame.size.Width,frame.size.Height,background.dc,0,0,Copy);
        }else PatBlt(frame.dc,0,0,frame.size.Width,frame.size.Height,0x42);
        bool ready=true;
        for(int i=0;i<3;i++){
            feeds[i].Request(Dest[i].Size,i==selected || i==which);
            if(!Dest[i].IsEmpty)ready=feeds[i].Paint(frame.dc,Dest[i]) && ready;
        }
        Caption(mode,selected,badge);
        bool havePoint=GetPhysicalCursorPos(out pt);
        which=havePoint?ViewLayout.Hit(pt,Sources):-1;
        if(Extras!=null && (Extras.Panel!=null||Extras.Map!=null)){
            using(var g=Graphics.FromHdc(frame.dc)){
                if(Extras.Panel!=null)g.DrawImageUnscaled(Extras.Panel,Extras.ConsoleBox.Location);
                else {
                    if(which>=0 && !Dest[which].IsEmpty)Extras.AvoidPointer(frame.size,ViewLayout.Map(pt,Sources[which],Dest[which]));
                    g.DrawImage(Extras.Map,Extras.KeyBox);
                }
            }
        }
        if(havePoint)Pointer(which,pt);
        var outDC=GetDC(hwnd);
        try{return BitBlt(outDC,0,0,frame.size.Width,frame.size.Height,frame.dc,0,0,Copy) && ready;}
        finally{ReleaseDC(hwnd,outDC);}
    }
}
