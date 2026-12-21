// 3DoF mono projection onto the glasses. Local OpenGL compatibility context.
// Keep original desktops at native resolution; quad UV interpolation accounts for perspective.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Text;

internal sealed class SpatialCanvas:Control {

    [DllImport("opengl32.dll")] static extern void glReadPixels(int x,int y,int w,int h,uint format,uint type,IntPtr p);
    [DllImport("gdi32.dll")] static extern int SetDIBitsToDevice(IntPtr dc,int x,int y,uint w,uint h,int u,int v,uint start,uint lines,IntPtr data,int[] bmi,uint type);
    IntPtr pixels=IntPtr.Zero; int[] info=new int[11];internal IntPtr Output;
    const string lib="opengl32.dll";
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w,IntPtr dc);
    [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr dc,byte[] desc);
    [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr dc,int n,byte[] desc);
    [DllImport(lib)] static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport(lib)] static extern bool wglMakeCurrent(IntPtr dc,IntPtr rc);
    [DllImport(lib)] static extern bool wglDeleteContext(IntPtr rc);
    [DllImport(lib,CharSet=CharSet.Ansi,ExactSpelling=true)] static extern IntPtr wglGetProcAddress(string name);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void GenerateMipmaps(uint target);
    [DllImport(lib)] static extern IntPtr glGetString(uint name);
    [DllImport(lib)] static extern void glViewport(int x,int y,int w,int h);
    [DllImport(lib)] static extern void glClear(uint mask);
    [DllImport(lib)] static extern void glClearColor(float r,float g,float b,float a);
    [DllImport(lib)] static extern void glMatrixMode(uint target);
    [DllImport(lib)] static extern void glLoadIdentity();
    [DllImport(lib)] static extern void glLoadMatrixd(double[] m);
    [DllImport(lib)] static extern uint glGenLists(int count);
    [DllImport(lib)] static extern void glNewList(uint id,uint mode);
    [DllImport(lib)] static extern void glEndList();
    [DllImport(lib)] static extern void glCallList(uint id);
    [DllImport(lib)] static extern void glFrustum(double l,double r,double b,double t,double n,double f);
    [DllImport(lib)] static extern void glOrtho(double l,double r,double b,double t,double n,double f);
    [DllImport(lib)] static extern void glEnable(uint flag);
    [DllImport(lib)] static extern void glDisable(uint flag);
    [DllImport(lib)] static extern void glBlendFunc(uint a,uint b);
    [DllImport(lib)] static extern void glBindTexture(uint target,uint id);
    [DllImport(lib)] static extern void glTexParameteri(uint target,uint name,int value);
    [DllImport(lib)] static extern void glTexImage2D(uint target,int level,int format,int width,int height,int border,uint source,uint type,IntPtr ptr);
    [DllImport(lib)] static extern void glTexSubImage2D(uint target,int level,int x,int y,int w,int h,uint source,uint type,IntPtr ptr);
    [DllImport(lib)] static extern void glColor3ub(byte r,byte g,byte b);
    [DllImport(lib)] static extern void glBegin(uint mode);
    [DllImport(lib)] static extern void glEnd();
    [DllImport(lib)] static extern void glLineWidth(float n);
    [DllImport(lib)] static extern void glTexCoord2f(float u,float v);
    [DllImport(lib)] static extern void glVertex3d(double x,double y,double z);
    [DllImport(lib)] static extern void glVertex2d(double x,double y);
    [DllImport(lib)] static extern uint glGetError();
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CI info);
    [StructLayout(LayoutKind.Sequential)] struct CI { public int size,flags;public IntPtr cursor;public Point point; }
    const uint Tex=0x0de1,Depth=0x0b71,Bgra=0x80e1,Blend=0x0be2,Bytes=0x1401;
    const uint MinFilter=0x2801;
    const int Linear=0x2601,Trilinear=0x2703;
    const double FieldOfView=44.0;
    IntPtr dc,rc,hwnd;
    internal string Gpu;
    readonly SpatialScene scene;
    const int Desktops=3;
    const uint HudTexture=Desktops+1;
    const uint RoomTexture=5,KeysTexture=6,ConsoleTexture=7;
    internal ViewExtras Extras;
    internal readonly ScenePointer Pointer;
    readonly SpatialQuad[] borders=new SpatialQuad[Desktops];
    readonly System.Diagnostics.Stopwatch timer=System.Diagnostics.Stopwatch.StartNew();
    internal long Now {get{return timer.ElapsedMilliseconds;}}
    bool iconsLoaded;
    int consoleRevision=-1;
    bool roomLoaded,mapLoaded;
    int backgroundVersion=-1;
    uint sphere;
    readonly double[] rotation=new double[16];
    readonly SpatialQuad[] quads=new SpatialQuad[Desktops];
    readonly SpatialFeed[] feed=new SpatialFeed[Desktops];
    readonly Size[] texture=new Size[Desktops];
    readonly int[] serial=new int[Desktops];
    GenerateMipmaps generate;
    readonly bool[] mipmapped=new bool[Desktops];
    internal int Presented,Errors;
    internal int LastVisible;
    internal string Status;
    readonly Font font=new Font("Microsoft YaHei UI",20,FontStyle.Bold,GraphicsUnit.Pixel);
    string hudText;
    int hudW;
    bool released;
    protected override CreateParams CreateParams{
        get{var cp=base.CreateParams;cp.ClassStyle|=0x20;cp.ExStyle|=0x08000000;return cp;}
    }
    public SpatialCanvas(SpatialScene model){
        scene=model;Pointer=new ScenePointer(model);TabStop=false;
        SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint,true);
        Dock=DockStyle.Fill;BackColor=Color.Black;
    }
    protected override void OnPaint(PaintEventArgs e){}
    protected override void OnPaintBackground(PaintEventArgs e){}
    static GenerateMipmaps FindGenerator(){
        foreach(var name in new[]{"glGenerateMipmap","glGenerateMipmapEXT"}){
            var ptr=wglGetProcAddress(name);
            long value=ptr.ToInt64();
            if(value!=-1 && (value<0 || value>3))
                return (GenerateMipmaps)Marshal.GetDelegateForFunctionPointer(ptr,typeof(GenerateMipmaps));
        }
        return null;
    }
    public void Start(){
        pixels=Marshal.AllocHGlobal(4*Width*Height);info[0]=40;info[1]=Width;info[2]=Height;info[3]=0x200001;hwnd=Handle;dc=GetDC(hwnd);
        byte[] fmt=new byte[40];fmt[0]=40;fmt[2]=1;fmt[4]=0x25;fmt[9]=32;fmt[23]=24;
        int n=ChoosePixelFormat(dc,fmt);
        if(n==0||!SetPixelFormat(dc,n,fmt))throw new Exception("显卡无法设置空间视图格式");
        rc=wglCreateContext(dc);
        if(rc==IntPtr.Zero||!wglMakeCurrent(dc,rc))throw new Exception("无法启动 OpenGL");
        Gpu=Marshal.PtrToStringAnsi(glGetString(0x1f01));
        if(String.IsNullOrEmpty(Gpu)||Gpu.Contains("GDI Generic"))throw new Exception("当前会话没有可用的硬件 OpenGL");
        glClearColor(0,0,0,1);
        glBlendFunc(0x302,0x303);
        generate=FindGenerator();
        for(uint i=1;i<=ConsoleTexture+6;i++){
            glBindTexture(Tex,i);
            glTexParameteri(Tex,0x2802,0x812F);glTexParameteri(Tex,0x2803,0x812F);
            glTexParameteri(Tex,0x2800,0x2601);
            // A base-only texture must never sample the previous frame's smaller levels.
            glTexParameteri(Tex,MinFilter,Linear);
        }
        uint error=glGetError();if(error!=0)throw new Exception("OpenGL 初始化错误 "+error);
    }
    protected override void Dispose(bool disposing){
        if(!released && disposing){
            released=true;if(pixels!=IntPtr.Zero)Marshal.FreeHGlobal(pixels);
            for(int i=0;i<Desktops;i++)if(feed[i]!=null)feed[i].Dispose();
            if(rc!=IntPtr.Zero){wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);wglDeleteContext(rc);rc=IntPtr.Zero;}
            if(dc!=IntPtr.Zero){ReleaseDC(hwnd,dc);dc=IntPtr.Zero;}
            font.Dispose();
        }
        base.Dispose(disposing);
    }
    void Upload(int i,IntPtr ptr,int w,int h){
        glBindTexture(Tex,(uint)i+1);
        if(texture[i].Width!=w||texture[i].Height!=h){
            glTexImage2D(Tex,0,0x1907,w,h,0,Bgra,Bytes,ptr);texture[i]=new Size(w,h);
        }else glTexSubImage2D(Tex,0,0,0,w,h,Bgra,Bytes,ptr);
        uint err=glGetError();
        if(err!=0)throw new Exception("桌面纹理更新失败 "+err);
        // On Intel Arc, legacy GL_GENERATE_MIPMAP left the first image in levels
        // 1..N on glTexSubImage2D. Rebuild from this frame while still bound.
        if(generate!=null){
            generate(Tex);
            if(glGetError()!=0)generate=null;
        }
        if(mipmapped[i]!=(generate!=null)){
            mipmapped[i]=generate!=null;
            glTexParameteri(Tex,MinFilter,mipmapped[i]?Trilinear:Linear);
        }
    }
    static void Point3(SpatialPoint p){glVertex3d(p.X,p.Y,p.Z);}
    static void Quad(SpatialQuad q){
        glBegin(7);
        glTexCoord2f(0,0);Point3(q.TL);
        glTexCoord2f(1,0);Point3(q.TR);
        glTexCoord2f(1,1);Point3(q.BR);
        glTexCoord2f(0,1);Point3(q.BL);
        glEnd();
    }
    static void Outline(SpatialQuad q,bool selected){
        if(selected)glColor3ub(73,218,188);else glColor3ub(49,76,91);
        glLineWidth(selected?2:1);
        glBegin(2);
        Point3(q.At(-.002,-.002));Point3(q.At(1.002,-.002));
        Point3(q.At(1.002,1.002));Point3(q.At(-.002,1.002));
        glEnd();
    }
    static void Circle(double cx,double cy,double r){
        glBegin(6);glVertex2d(cx,cy);
        for(int j=0;j<=32;j++){
            double a=j*(Math.PI/16);glVertex2d(cx+Math.Cos(a)*r,cy+Math.Sin(a)*r);
        }
        glEnd();
    }
    internal bool PointerPixel(Point p,out PointF pixel){
        pixel=PointF.Empty;
        if(ControlCapture.OverControls(p))return false;
        int i=scene.UnderPointer(p);
        var panel=scene.panels[i];
        if(feed[i]==null||texture[i].IsEmpty||!quads[i].Visible)return false;
        Rectangle src=panel.screen;
        if(!quads[i].ProjectPixel(p,src,out pixel))return false;
        PointF uv;double z;
        if(!quads[i].TryUv(pixel.X,pixel.Y,out uv,out z))return false;
        for(int k=0;k<Desktops;k++){
            double z2;
            if(i!=k && quads[k].TryUv(pixel.X,pixel.Y,out uv,out z2) && z2<z-0.0001)return false;
        }
        return true;
    }
    bool Aim(out PointF pt,out bool offscreen){
        CI ci=new CI{size=Marshal.SizeOf(typeof(CI))};
        Point p,panelPoint;
        pt=PointF.Empty;offscreen=false;
        if(!GetCursorInfo(ref ci)||(ci.flags&3)!=1||!Overview.GetPhysicalCursorPos(out p))return false;
        if(Extras!=null&&Extras.PanelPoint(p,out panelPoint)){pt=panelPoint;return true;}
        if(ControlCapture.OverControls(p))return false;
        if(PointerPixel(p,out pt)){
            if(Extras!=null && Extras.ConsoleBox.Contains(Point.Round(pt)))return false;
            return true;
        }
        if(Extras==null || !Extras.Laser || Extras.Panel!=null)return false;
        int index=scene.UnderPointer(p);
        var screen=scene.panels[index].screen;
        if(!screen.Contains(p))return false;
        // Use the actual cursor ray even for points behind the observer. Do not
        // reflect the ray over the near plane or show a false click target.
        var dir=quads[index].At((p.X-screen.Left+.5)/screen.Width,(p.Y-screen.Top+.5)/screen.Height);
        double length=Math.Max(Math.Abs(dir.X)/(Width*.5-20),Math.Abs(dir.Y)/(Height*.5-20));
        if(length<1e-8)return false;
        pt=new PointF((float)(Width*.5+dir.X/length),(float)(Height*.5-dir.Y/length));
        offscreen=true;return true;
    }
    void DrawCursor(bool precise,PointF pt,bool offscreen){
        double x=Math.Floor(pt.X)+.5,y=Math.Floor(pt.Y)+.5;
        if(Extras!=null && Extras.Laser)LaserGuide.DrawGL(Width,Height,new PointF((float)x,(float)y),offscreen);
        if(offscreen)return;
        if(precise){
            glColor3ub(3,11,17);Circle(x,y,8);
            glColor3ub(78,238,201);Circle(x,y,6.5);
            glColor3ub(1,12,14);Circle(x,y,4.6);
        }else{glColor3ub(0,0,0);Circle(x,y,4);}
        glColor3ub(255,255,255);Circle(x,y,1.8);
    }
    static void LayerTexture(uint id,Bitmap bitmap,bool alpha=false){
        glBindTexture(Tex,id);
        var bits=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{glTexImage2D(Tex,0,alpha?0x1908:0x1907,bitmap.Width,bitmap.Height,0,Bgra,Bytes,bits.Scan0);}
        finally{bitmap.UnlockBits(bits);}
    }
    static void Layer(uint id,Rectangle dest,byte color,float u=0,float v=0,float du=1,float dv=1){
        glColor3ub(color,color,color);glEnable(Tex);glBindTexture(Tex,id);
        glBegin(7);
        glTexCoord2f(u,v);glVertex2d(dest.Left,dest.Top);
        glTexCoord2f(u+du,v);glVertex2d(dest.Right,dest.Top);
        glTexCoord2f(u+du,v+dv);glVertex2d(dest.Right,dest.Bottom);
        glTexCoord2f(u,v+dv);glVertex2d(dest.Left,dest.Bottom);
        glEnd();glDisable(Tex);glColor3ub(255,255,255);
    }
    void Flat(){
        glDisable(Depth);glMatrixMode(0x1701);glLoadIdentity();glOrtho(0,Width,Height,0,-1,1);
        glMatrixMode(0x1700);glLoadIdentity();
    }
    static void SphereVertex(int row,int col){
        double u=col/128.0,v=row/64.0;
        double a=(u-.5)*2*Math.PI,b=(.5-v)*Math.PI,d=10*Math.Cos(b);
        glTexCoord2f((float)u,(float)v);
        glVertex3d(d*Math.Sin(a),10*Math.Sin(b),-d*Math.Cos(a));
    }
    void Panorama(SpatialCamera cam){
        if(!roomLoaded){
            LayerTexture(RoomTexture,Extras.Panorama);roomLoaded=true;
            glTexParameteri(Tex,0x2802,0x2901);
        }
        if(sphere==0){
            sphere=glGenLists(1);
            if(sphere==0)throw new Exception("全景纹理初始化失败");
            glNewList(sphere,0x1300);
            for(int row=0;row<64;row++){
                glBegin(8);
                for(int col=0;col<=128;col++){SphereVertex(row,col);SphereVertex(row+1,col);}
                glEnd();
            }
            glEndList();
        }
        cam.ViewMatrix(rotation);glLoadMatrixd(rotation);
        glDisable(Depth);glEnable(Tex);glBindTexture(Tex,RoomTexture);
        if(Extras.Riverside!=0)glColor3ub(255,255,255);else glColor3ub(230,230,230);
        glCallList(sphere);
        glColor3ub(255,255,255);glDisable(Tex);glLoadIdentity();glEnable(Depth);
    }
    void Room(double yaw,double pitch){
        if(Extras==null || Extras.Desk==null)return;
        if(backgroundVersion!=Extras.BackgroundVersion){
            backgroundVersion=Extras.BackgroundVersion;roomLoaded=false;
        }
        if(Extras.Panorama!=null)return;
        Flat();
        if(!roomLoaded){
            LayerTexture(RoomTexture,Extras.Desk);
            glTexParameteri(Tex,0x2802,0x812F);
            roomLoaded=true;
        }
        float u=.036f+.035f*(float)Math.Sin(yaw*Math.PI/180);
        float v=.036f-.035f*(float)Math.Sin(pitch*Math.PI/180);
        Layer(RoomTexture,new Rectangle(0,0,Width,Height),211,u,v,.928f,.928f);
    }
    // The screen frame is kept separate from the room so moving a Windows
    // desktop never exposes a second, pre-rendered copy of its monitor.
    static void Trim(SpatialQuad plane,double l,double t,double r,double b,byte red,byte green,byte blue){
        glColor3ub(red,green,blue);
        glBegin(7);
        Point3(plane.At(l,t));Point3(plane.At(r,t));
        Point3(plane.At(r,b));Point3(plane.At(l,b));glEnd();
    }
    static void FrameTrim(SpatialQuad plane,SpatialPanel p,double frameAspect){
        if(Math.Abs(p.elevation)<.01 && p.width/frameAspect*.5<.30){
            double baseY=.5+.31*frameAspect/p.width;
            Trim(plane,.464,1,.536,baseY,33,34,39);
            Trim(plane,.464,1,.473,baseY,113,99,84);
            Trim(plane,.30,baseY-.02,.70,baseY+.009,29,29,33);
            Trim(plane,.30,baseY-.02,.70,baseY-.013,120,107,94);
        }
        Trim(plane,-.013,-.020,1.013,0,28,30,35);
        Trim(plane,-.013,0,0,1.036,24,26,30);
        Trim(plane,1,0,1.013,1.036,22,24,27);
        Trim(plane,0,1,1,1.036,36,38,42);
    }
    void Foreground(){
        if(Extras==null)return;
        if(Extras.Panel!=null){
            if(consoleRevision!=Extras.Revision){
                LayerTexture(ConsoleTexture,Extras.Panel);
                consoleRevision=Extras.Revision;
            }
            Layer(ConsoleTexture,Extras.ConsoleBox,255);
        }else if(Extras.Map!=null){
            if(!mapLoaded){LayerTexture(KeysTexture,Extras.Map);mapLoaded=true;}
            Layer(KeysTexture,Extras.KeyBox,255);
        }
    }
    void DrawIcon(int type,Point pt,bool hot){
        uint id=ConsoleTexture+1+(uint)(type*2+(hot?1:0));
        Layer(id,new Rectangle(pt.X-38,pt.Y-38,76,76),255);
    }
    void Interact(bool precise){
        if(!iconsLoaded){
            for(int i=0;i<6;i++)using(var image=OrbitIcons.Make(i/2,i%2!=0))
                LayerTexture(ConsoleTexture+1+(uint)i,image,true);
            iconsLoaded=true;
        }
        glEnable(Blend);Pointer.DrawHandles(DrawIcon);glDisable(Blend);
        Banner(Pointer.Hint());
        DrawCursor(precise,Pointer.Cursor,false);
    }
    void Banner(string text){
        if(String.IsNullOrEmpty(text))return;
        if(hudText!=text){
            using(var bmp=new Bitmap(1152,56,PixelFormat.Format32bppArgb)){
                using(var g=Graphics.FromImage(bmp)){
                    g.Clear(Color.Transparent);
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    hudW=Math.Min(bmp.Width,(int)Math.Ceiling(g.MeasureString(text,font).Width)+48);
                    using(var b=new SolidBrush(Color.FromArgb(239,17,31,44)))g.FillRectangle(b,0,0,hudW,56);
                    g.FillRectangle(Brushes.Aquamarine,0,0,4,56);
                    g.DrawString(text,font,Brushes.White,23,13);
                }
                var bits=bmp.LockBits(new Rectangle(0,0,bmp.Width,bmp.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{glBindTexture(Tex,HudTexture);glTexImage2D(Tex,0,0x1908,bmp.Width,bmp.Height,0,Bgra,Bytes,bits.Scan0);}
                finally{bmp.UnlockBits(bits);}
            }
            hudText=text;
        }
        int x=(Width-hudW)/2,y=28;
        glColor3ub(255,255,255);glEnable(Blend);glEnable(Tex);glBindTexture(Tex,HudTexture);glBegin(7);
        glTexCoord2f(0,0);glVertex2d(x,y);glTexCoord2f(1,0);glVertex2d(x+1152,y);
        glTexCoord2f(1,1);glVertex2d(x+1152,y+56);glTexCoord2f(0,1);glVertex2d(x,y+56);
        glEnd();glDisable(Tex);glDisable(Blend);
    }
    internal void Frame(double yaw,double pitch,double roll,bool precise,string hint,bool editing){
        if(released||Width<=0||Height<=0)return;
        if(!wglMakeCurrent(dc,rc))throw new Exception("无法恢复图形上下文");
        int w=Width,h=Height;
        var cam=new SpatialCamera(yaw,pitch,roll,scene.AtDesk?72:FieldOfView,w,h);
        glViewport(0,0,w,h);glDisable(Blend);glClear(0x4100);
        Room(yaw,pitch);glEnable(Depth);
        glMatrixMode(0x1701);glLoadIdentity();
        const double n=SpatialCamera.Near;
        glFrustum(-n*cam.HalfWidth,n*cam.HalfWidth,-n*cam.HalfHeight,n*cam.HalfHeight,n,SpatialCamera.Far);
        glMatrixMode(0x1700);glLoadIdentity();
        int station=Extras==null?0:Extras.Riverside;
        bool riverside=station!=0;
        Pointer.SetStation(riverside&&Extras.Desk==null?-1:station);
        if(Extras!=null && Extras.Panorama!=null){
            // The lounge window faces 19 degrees left of the desk. Keep the
            // horizon level and both workspaces centred on the same head pose.
            Panorama(station==2?new SpatialCamera(yaw-19,pitch,roll,scene.AtDesk?72:FieldOfView,w,h):cam);
        }
        if(!Pointer.Active && station==1){
            Pointer.DrawGlassAtRest(cam);
            // A resized desktop must stay clickable in front of the scenery.
            glClear(0x100);
        }
        Point cursor;int active=!Pointer.Active&&Overview.GetPhysicalCursorPos(out cursor)&&!ControlCapture.OverControls(cursor)?scene.UnderPointer(cursor):scene.Current;
        int total=0;
        Status=null;
        scene.UpdateAspects();
        for(int i=0;i<Desktops;i++){
            var panel=scene.panels[i];
            borders[i]=quads[i]=default(SpatialQuad);
            if(feed[i]==null)feed[i]=new SpatialFeed(panel.screen);
            var f=feed[i];
            if(f.Error!=null){Status="无法读取桌面，请检查显示设置";continue;}
            double aspect=(double)panel.screen.Width/panel.screen.Height;
            var q=cam.Panel(panel.azimuth,panel.elevation,panel.distance,panel.width,aspect);
            quads[i]=q;
            f.Throttle(q.Visible,i==active);
            if(!q.Visible)continue;
            total++;
            if(f.Upload(ref serial[i],(p,tw,th)=>Upload(i,p,tw,th))){
                glEnable(Tex);glBindTexture(Tex,(uint)i+1);glColor3ub(255,255,255);Quad(q);glDisable(Tex);
            }else{
                glColor3ub(15,26,35);Quad(q);
            }
            double frameAspect=riverside?aspect:scene.FrameAspect(i,aspect);
            var border=frameAspect==aspect?q:cam.Panel(panel.azimuth,panel.elevation,panel.distance,panel.width,frameAspect);
            borders[i]=border;
            if(!riverside && scene.AtDesk && Extras!=null && Extras.Desk!=null){
                FrameTrim(border,panel,frameAspect);
                if(frameAspect<aspect){
                    double margin=(1-frameAspect/aspect)*.5;
                    Trim(border,0,0,1,margin,2,3,4);
                    Trim(border,0,1-margin,1,1,2,3,4);
                }
            }
            if(!riverside || editing || Pointer.Active)Outline(border,i==(editing?scene.Current:active));
        }
        LastVisible=total;
        if(Pointer.Active){
            Pointer.Update(cam,borders,Now);
            Pointer.DrawProp();
        }
        Flat();
        if(Pointer.Active)Interact(precise);
        else{
            if(total==0 && Status==null)Status="转头查看桌面，或按 Ctrl + Alt + S 回正";
            PointF pt;bool offscreen;
            bool cursorVisible=Aim(out pt,out offscreen);
            if(Extras!=null&&cursorVisible&&!offscreen)Extras.AvoidPointer(Size,pt);
            Foreground();
            if(Extras==null || (Extras.Panel==null && Extras.Map==null))
                Banner(!String.IsNullOrEmpty(hint)?hint:total==0?Status:null);
            if(cursorVisible)DrawCursor(precise,pt,offscreen);
        }
        uint err=glGetError();
        if(err!=0){Errors++;throw new Exception("OpenGL 绘制错误 "+err);}

        // Present the GL back buffer through the glasses HWND. On Intel display outputs,
        // swapping an embedded OpenGL child can leave the desktop compositor unchanged.
        if(w!=info[1]||h!=info[2]||Output==IntPtr.Zero)throw new Exception("眼镜输出尺寸已变化");
        glReadPixels(0,0,w,h,Bgra,Bytes,pixels);
        err=glGetError();
        if(err!=0){Errors++;throw new Exception("读取当前帧失败 "+err);}
        var target=GetDC(Output);
        try{
            int rows=SetDIBitsToDevice(target,0,0,(uint)w,(uint)h,0,0,0,(uint)h,pixels,info,0);
            if(rows!=h)throw new Exception("眼镜输出中断");
        }finally{ReleaseDC(Output,target);}
        Presented++;
    }
    internal string Diagnostic(){
        var s=new StringBuilder(" GPU="+Gpu+" views="+Presented+" visible="+LastVisible+" glErrors="+Errors+
            " interactive="+Pointer.Active+" scale="+(generate==null?"base":"rebuild")+" inputs=");
        for(int i=0;i<Desktops;i++){
            var f=feed[i];
            if(f!=null)s.AppendFormat("{0}:{1}x{2}/captured={3}/uploaded={4}/missed={5}/{6} ",i,scene.panels[i].screen.Width,scene.panels[i].screen.Height,f.Count,serial[i],f.Missed,f.Error??"ok");
        }
        return s.ToString();
    }
}
