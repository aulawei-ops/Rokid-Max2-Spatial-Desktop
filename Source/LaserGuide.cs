// Max 2 viewer. BSL-1.0, see LICENSE.txt. Screen coordinates are physical pixels.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

internal static class LaserGuide {
    const string GL="opengl32.dll";
    [DllImport(GL)] static extern void glPushAttrib(uint mask);
    [DllImport(GL)] static extern void glPopAttrib();
    [DllImport(GL)] static extern void glEnable(uint cap);
    [DllImport(GL)] static extern void glBlendFunc(uint source,uint destination);
    [DllImport(GL)] static extern void glBegin(uint primitive);
    [DllImport(GL)] static extern void glEnd();
    [DllImport(GL)] static extern void glColor4ub(byte r,byte g,byte b,byte a);
    [DllImport(GL)] static extern void glVertex2f(float x,float y);

    static readonly Color Shadow=Color.FromArgb(2,28,42), Glow=Color.FromArgb(0,216,245),
                          Cyan=Color.FromArgb(0,229,250), Light=Color.FromArgb(209,255,255);

    internal static void Draw(Graphics g,Size canvas,PointF target,bool offscreen){
        var state=g.Save();
        try{
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.CompositingMode=CompositingMode.SourceOver;
            Paint(g,canvas.Width,canvas.Height,target,offscreen);
        }finally{g.Restore(state);}
    }

    // Caller has set a top-left orthographic projection and disabled depth and texturing.
    internal static void DrawGL(int width,int height,PointF target,bool offscreen){
        glPushAttrib(0x4001); // GL_COLOR_BUFFER_BIT | GL_CURRENT_BIT
        try{
            glEnable(0x0be2);glBlendFunc(0x302,0x303);
            Paint(null,width,height,target,offscreen);
        }finally{glPopAttrib();}
    }

    static void Paint(Graphics g,int w,int h,PointF target,bool offscreen){
        if(w<=0||h<=0||!(target.X>=0&&target.X<=w&&target.Y>=0&&target.Y<=h))return;
        PointF origin=new PointF(w*.5f,h);
        float x=target.X-origin.X,y=target.Y-origin.Y;
        float length=(float)Math.Sqrt(x*x+y*y);
        float gap=offscreen?17:11;
        PointF[] corners=g==null?null:new PointF[4];
        if(length>gap+2){
            PointF end=new PointF(target.X-x*gap/length,target.Y-y*gap/length);
            var beam=new Stroke(origin,end);
            beam.Layer(g,corners,Glow,16,8,5,28);
            beam.Layer(g,corners,Glow,9,5,10,51);
            beam.Layer(g,corners,Shadow,4.8f,3.4f,28,169);
            beam.Layer(g,corners,Cyan,2.8f,1.55f,55,248);
            beam.Layer(g,corners,Light,1.05f,.72f,12,189);
        }
        if(!offscreen)return;
        // The cue points away from the centre of the view, even at the bottom edge.
        y=target.Y-h*.5f;
        length=(float)Math.Sqrt(x*x+y*y);
        if(length<1)return;
        x/=length;y/=length;
        // Paint each layer across both arms so the shadow cannot split the tip.
        var left=new Stroke(new PointF(target.X-11*x-8*y,target.Y-11*y+8*x),target);
        var right=new Stroke(new PointF(target.X-11*x+8*y,target.Y-11*y-8*x),target);
        Chevron(g,corners,left,right,Glow,9,43);
        Chevron(g,corners,left,right,Shadow,5.4f,211);
        Chevron(g,corners,left,right,Cyan,3,255);
        Chevron(g,corners,left,right,Light,1,206);
    }

    static void Chevron(Graphics g,PointF[] corners,Stroke left,Stroke right,Color color,float width,int alpha){
        left.Layer(g,corners,color,width,width,alpha,alpha);
        right.Layer(g,corners,color,width,width,alpha,alpha);
    }

    struct Stroke {
        readonly PointF start,end;
        readonly float nx,ny;
        internal Stroke(PointF a,PointF b){
            start=a;end=b;
            float dx=b.X-a.X,dy=b.Y-a.Y;
            float n=(float)Math.Sqrt(dx*dx+dy*dy);
            nx=-dy/n;ny=dx/n;
        }
        PointF Offset(PointF p,float d){return new PointF(p.X+d*nx,p.Y+d*ny);}
        void Pair(Color c,float a,float b,int alphaA,int alphaB){
            glColor4ub(c.R,c.G,c.B,(byte)alphaA);
            glVertex2f(start.X+a*nx,start.Y+a*ny);
            glColor4ub(c.R,c.G,c.B,(byte)alphaB);
            glVertex2f(end.X+b*nx,end.Y+b*ny);
        }
        internal void Layer(Graphics g,PointF[] corners,Color color,float wa,float wb,int alphaA,int alphaB){
            float a=wa*.5f,b=wb*.5f;
            if(g!=null){
                corners[0]=Offset(start,-a);corners[1]=Offset(start,a);
                corners[2]=Offset(end,b);corners[3]=Offset(end,-b);
                using(var brush=new LinearGradientBrush(start,end,Color.FromArgb(alphaA,color),Color.FromArgb(alphaB,color))){
                    brush.WrapMode=WrapMode.TileFlipXY;
                    g.FillPolygon(brush,corners);
                }
                return;
            }
            // Fade the last pixel on either side, independent of driver line smoothing.
            float innerA=Math.Max(.001f,a-.5f),innerB=Math.Max(.001f,b-.5f);
            alphaA=(int)(alphaA*Math.Min(1,wa));alphaB=(int)(alphaB*Math.Min(1,wb));
            glBegin(8); // GL_QUAD_STRIP
            Pair(color,-a-.5f,-b-.5f,0,0);
            Pair(color,-innerA,-innerB,alphaA,alphaB);
            Pair(color,innerA,innerB,alphaA,alphaB);
            Pair(color,a+.5f,b+.5f,0,0);
            glEnd();
        }
    }
}
