// Only receives mouse messages for the glasses output window during explicit interaction.
// Scene rays, frame handles and the animated prop share SpatialCanvas's actual camera.
using System;
using System.Drawing;
using System.Runtime.InteropServices;

internal sealed class ScenePointer {
    const string GL="opengl32.dll";
    [DllImport(GL)] static extern void glPushMatrix();
    [DllImport(GL)] static extern void glPopMatrix();
    [DllImport(GL)] static extern void glTranslated(double x,double y,double z);
    [DllImport(GL)] static extern void glScaled(double x,double y,double z);
    [DllImport(GL)] static extern void glRotated(double deg,double x,double y,double z);
    [DllImport(GL)] static extern void glLoadMatrixd(double[] m);
    [DllImport(GL)] static extern void glEnable(uint cap);
    [DllImport(GL)] static extern void glDisable(uint cap);
    [DllImport(GL)] static extern void glBegin(uint mode);
    [DllImport(GL)] static extern void glEnd();
    [DllImport(GL)] static extern void glColor4ub(byte r,byte g,byte b,byte a);
    [DllImport(GL)] static extern void glVertex3d(double x,double y,double z);
    const double Rad=Math.PI/180;
    internal static readonly SpatialPoint Can=new SpatialPoint(.335,-.249,-.885);
    internal static readonly SpatialPoint Glass=new SpatialPoint(.526,-.237,-.842);
    int station;
    bool Iced{get{return station==1;}}
    bool HasDrink{get{return scene.AtDesk&&station!=2&&station!=-1;}}
    internal void SetStation(int id){
        if(id==station)return;
        station=id;sip=-1;Remaining=Iced?4:3;HoverCan=false;
    }
    readonly SpatialQuad[] faces=new SpatialQuad[3];
    readonly Point[] dots=new Point[3];
    readonly bool[] shown=new bool[3];
    readonly double[] matrix=new double[16];
    readonly SpatialScene scene;
    SpatialCamera camera;
    internal Point Cursor,ScaleAt,MoveAt;
    internal int Menu=-1,Drag,Remaining=3;
    int wheelPanel=-1,wheelDelta;
    long opened,sip=-1,now,captionUntil;
    string caption;
    Point origin,hub;
    double startWidth,startX,startY,azimuth,elevation;
    internal bool Active,HoverCan,AwaitingClick;
    bool ready;
    double sweep;
    internal ScenePointer(SpatialScene model){scene=model;}
    internal void Begin(Point p){
        Cursor=p;Active=true;ready=false;Menu=-1;Drag=0;wheelPanel=-1;wheelDelta=0;
        captionUntil=0;HoverCan=false;
    }
    internal void End(){Up();Active=false;Menu=-1;ready=false;sip=-1;}
    static int Delta(Point p,Point q){int dx=p.X-q.X,dy=p.Y-q.Y;return dx*dx+dy*dy;}
    internal bool Open(int i){return shown[i];}
    internal Point Corner(int i){return dots[i];}
    internal int Button(Point p){
        if(Menu<0 || sweep<.85)return 0;
        if(Delta(p,ScaleAt)<=36*36)return 1;
        if(Delta(p,MoveAt)<=36*36)return 2;
        return 0;
    }
    int PanelAt(Point p,out double nearest){
        nearest=Double.PositiveInfinity;int result=-1;
        for(int i=0;i<3;i++){
            PointF uv;double z;
            if(faces[i].TryUv(p.X+.5,p.Y+.5,out uv,out z) && z<nearest){nearest=z;result=i;}
        }
        return result;
    }
    // Intersect the finite vertical cylinder, including the top and bottom.
    bool HitsCan(Point p){
        if(!ready || !HasDrink || sip>=0)return false;
        var at=Iced?Glass:Can;
        double radius=Iced?.046:.033,half=Iced?.073:.061;
        SpatialPoint d=camera.Ray(p);
        double a=d.X*d.X+d.Z*d.Z,b=d.X*at.X+d.Z*at.Z,c=at.X*at.X+at.Z*at.Z-radius*radius;
        double det=b*b-a*c;
        if(a<1e-9 || det<0 || d.Y>=0)return false;
        double z=Math.Max((b-Math.Sqrt(det))/a,(at.Y+half)/d.Y);
        double back=Math.Min((b+Math.Sqrt(det))/a,(at.Y-half)/d.Y);
        if(z<SpatialCamera.Near||z>back)return false;
        double desktop;
        PanelAt(p,out desktop);
        return z<desktop;
    }
    static double Yaw(SpatialPoint d){return Math.Atan2(d.X,-d.Z)/Rad;}
    static double Pitch(SpatialPoint d){return Math.Atan2(d.Y,Math.Sqrt(d.X*d.X+d.Z*d.Z))/Rad;}
    static double Wrap(double a){return a>180?a-360:a< -180?a+360:a;}
    internal void Move(Point p){
        Cursor=p;
        if(Drag==0 || !Active || !ready)return;
        scene.Current=Menu;
        if(Drag==1){
            double k=((p.X-origin.X)+.55*(p.Y-origin.Y))*1920.0/camera.PixelWidth;
            scene.PanelWidth=startWidth*Math.Pow(2,k/360);
        }else{
            SpatialPoint ray=camera.Ray(p);
            scene.Place(Menu,azimuth+Wrap(Yaw(ray)-startX),elevation+Pitch(ray)-startY);
        }
    }
    internal void Down(Point p,long time){
        if(!Active || !ready || Drag!=0)return;
        Cursor=p;
        int hit=Button(p);
        if(hit!=0){
            Drag=hit;scene.Current=Menu;origin=p;
            var q=scene.panels[Menu];startWidth=q.width;azimuth=q.azimuth;elevation=q.elevation;
            SpatialPoint ray=camera.Ray(p);startX=Yaw(ray);startY=Pitch(ray);
            return;
        }
        if(Menu>=0)return;
        if(HitsCan(p)){
            if(Remaining==0){Remaining=Iced?4:3;caption=Iced?"已加满    ·    还剩 4 口":"已换一罐    ·    还剩 3 口";captionUntil=time+1250;}
            else{Remaining--;sip=time;}
        }
    }
    internal void Up(){
        if(Drag==0)return;
        Drag=0;Menu=-1;scene.Save(true);
    }
    internal void Wheel(Point p,int delta){
        if(!Active || !ready || Drag!=0 || HitsCan(p))return;
        double depth;
        int i=Menu>=0?Menu:PanelAt(p,out depth);
        if(i<0)return;
        if(wheelPanel!=i){wheelPanel=i;wheelDelta=0;}
        wheelDelta+=delta;
        int steps=wheelDelta/120;wheelDelta%=120;
        if(steps==0)return;
        scene.Current=i;scene.PanelWidth=scene.PanelWidth*Math.Pow(1.08,steps);
        caption=Name(i)+"    ·    "+scene.SizeLabel(i);captionUntil=now+1100;
        Menu=-1;
    }
    string Name(int i){return scene.Linked?"三屏联动":i==0?"左屏":i==1?"中屏":"右屏";}
    internal void Update(SpatialCamera cam,SpatialQuad[] borders,long time){
        now=time;camera=cam;ready=true;
        if(sip>=0 && now-sip>=1720){sip=-1;caption=Remaining==0?(Iced?"喝完了    ·    再点一次加满":"喝完了    ·    再点一次换新罐"):"还剩 "+Remaining+" 口";captionUntil=time+1100;}
        int w=cam.PixelWidth,h=cam.PixelHeight;
        for(int i=0;i<3;i++){
            faces[i]=borders[i];var q=faces[i];PointF f;
            shown[i]=q.Visible;
            if(!shown[i])continue;
            if(!q.Project(1.012,1.023,out f)){
                // For a magnified screen keep the handle at the last visible corner.
                if(-q.At(1.012,1.023).Z<SpatialCamera.Near){shown[i]=false;continue;}
                f.X=Math.Max(24,Math.Min(w-24,f.X));f.Y=Math.Max(24,Math.Min(h-24,f.Y));
                PointF uv;double z;
                if(!q.TryUv(f.X,f.Y,out uv,out z)){shown[i]=false;continue;}
            }
            dots[i]=new Point(Math.Max(21,Math.Min(w-21,(int)f.X)),Math.Max(21,Math.Min(h-21,(int)f.Y)));
        }
        // Freeze the open menu in view space. Small head motions must not
        // move a button out from under the cursor as the user approaches it.
        if(Drag==0){
            if(Menu>=0 && (!shown[Menu] || Delta(Cursor,hub)>146*146 || Delta(dots[Menu],hub)>158*158))Menu=-1;
            if(Menu<0){
                int best=47*47;
                for(int i=0;i<3;i++){
                    int d=Delta(Cursor,dots[i]);
                    if(shown[i]&&d<best){best=d;Menu=i;}
                }
                if(Menu>=0){opened=now;hub=dots[Menu];}
            }
        }
        if(Menu>=0 && Drag==0){
            sweep=1-Math.Pow(Math.Max(0,1-(now-opened)/155.0),3);
            int sx=hub.X<155?1:-1,sy=hub.Y<155?1:-1;
            ScaleAt=new Point(hub.X+(int)(sx*95*sweep),hub.Y+(int)(sy*20*sweep));
            MoveAt=new Point(hub.X+(int)(sx*20*sweep),hub.Y+(int)(sy*95*sweep));
        }
        HoverCan=Drag==0 && Menu<0 && HitsCan(Cursor);
    }
    internal string Hint(){
        if(AwaitingClick)return "请先在眼镜画面内单击，激活场景互动    ·    右键退出";
        if(Drag==1)return Name(Menu)+"    ·    "+scene.SizeLabel(Menu)+"    ·    松开保存";
        if(Drag==2){
            var q=scene.panels[Menu];
            return "移动"+(Menu==0?"左屏":Menu==1?"中屏":"右屏")+"    ·    水平 "+q.azimuth.ToString("0.#")+"°    高低 "+q.elevation.ToString("0.#")+"°    ·    松开保存";
        }
        if(sip>=0)return "喝一口    ·    还剩 "+Remaining+" 口";
        if(now<captionUntil)return caption;
        if(Menu>=0)return "按住「缩放」向右拖大、向左拖小    ·    按住「移动」摆放    ·    右键退出";
        if(HoverCan)return Remaining==0?(Iced?"空杯    ·    点击加满":"空罐    ·    点击换一罐"):"冰可乐    ·    点击喝一口    ·    还剩 "+Remaining+" 口";
        return "场景互动    ·    靠近屏幕右下角展开菜单    ·    滚轮缩放    ·    右键或 Ctrl + Alt + Q 回主屏";
    }
    static double Smooth(double x){x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);}
    internal void DrawGlassAtRest(SpatialCamera cam){
        if(!Iced || !HasDrink)return;
        camera=cam;HoverCan=false;DrawProp();
    }
    internal void DrawProp(){
        if(!HasDrink)return;
        var at=Iced?Glass:Can;
        double t=sip<0?0:(now-sip)*.001;
        double lift=Smooth(t/.61)*(1-Smooth((t-1.09)/.63));
        double tilt=Smooth((t-.34)/.41)*(1-Smooth((t-1)/.38));
        glPushMatrix();
        camera.ViewMatrix(matrix);glLoadMatrixd(matrix);
        glEnable(0x0be2);
        for(int j=0;j<6;j++){
            double r=Iced?.048+.013*j:.037+.004*j;
            glColor4ub(12,6,4,(byte)((1-lift*.91)*(58-j*10)));glBegin(6);
            for(int i=0;i<=36;i++){
                double angle=i*Math.PI/18;
                glVertex3d(at.X+r*Math.Cos(angle)-(Iced?.006*j:0),-.31+j*.0001,at.Z+(Iced?.046+.006*j:r)*Math.Sin(angle));
            }
            glEnd();
        }
        glDisable(0x0be2);
        if(lift>0){
            // Rise in an arc from a world anchor toward the viewer, then tip
            // the tab toward the mouth. Return to the original table point.
            SpatialPoint eye=camera.View(at);
            SpatialPoint q=eye*(1-lift)+new SpatialPoint(.027,-.088,-.238)*lift;
            glPopMatrix();glPushMatrix();
            glTranslated(q.X,q.Y+.09*lift*(1-lift),q.Z);
            glRotated(76*tilt,1,0,0);
            glRotated(-20*(1-lift),0,1,0);
        }else{
            glTranslated(at.X,at.Y,at.Z);
            glRotated(Iced?-32:-20,0,1,0);
        }
        if(Iced){
            glScaled(.046/.04,.073/.064,.046/.04);
            IceCola.Draw(HoverCan,sip>=0 && t<.77?Remaining+1:Remaining);
        }else ColaMesh.Draw(HoverCan,Remaining);
        glPopMatrix();
    }
    internal void DrawHandles(Action<int,Point,bool> icon){
        if(!ready||Drag!=0)return;
        for(int i=0;i<3;i++)if(shown[i]&&Menu!=i)icon(0,dots[i],false);
        if(Menu<0)return;
        // Dark fan backing for contrast on bright Windows content.
        glColor4ub(9,19,27,173);glBegin(6);glVertex3d(hub.X,hub.Y,0);
        int sx=ScaleAt.X>hub.X?1:-1,sy=ScaleAt.Y>hub.Y?1:-1;
        for(int j=0;j<=32;j++){
            double a=(j*3.375-9)*Rad;
            glVertex3d(hub.X+sx*118*sweep*Math.Cos(a),hub.Y+sy*118*sweep*Math.Sin(a),0);
        }
        glEnd();
        if(sweep>.20){
            icon(1,ScaleAt,Button(Cursor)==1);
            icon(2,MoveAt,Button(Cursor)==2);
        }
        icon(0,hub,true);
    }
}
