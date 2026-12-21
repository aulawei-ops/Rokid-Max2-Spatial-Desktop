// Open highball glass. Local geometry in mm, +Y up, +Z toward the seated viewer.
using System;
using System.Runtime.InteropServices;

internal static class IceCola {
    const string GL="opengl32.dll";
    [DllImport(GL)] static extern void glPushAttrib(uint mask);
    [DllImport(GL)] static extern void glPopAttrib();
    [DllImport(GL)] static extern void glEnable(uint cap);
    [DllImport(GL)] static extern void glDepthMask(byte write);
    [DllImport(GL)] static extern void glBegin(uint mode);
    [DllImport(GL)] static extern void glEnd();
    [DllImport(GL)] static extern void glColor4ub(byte r,byte g,byte b,byte a);
    [DllImport(GL)] static extern void glVertex3f(float x,float y,float z);
    [DllImport(GL)] static extern void glPushMatrix();
    [DllImport(GL)] static extern void glPopMatrix();
    [DllImport(GL)] static extern void glTranslatef(float x,float y,float z);
    [DllImport(GL)] static extern void glRotatef(float angle,float x,float y,float z);

    const int N=64;
    static readonly double[] x=new double[N+1],z=new double[N+1],shine=new double[N+1];
    static readonly double[] bx={-1,-.7,.7,1,1,.7,-.7,-1,-1},bz={.7,1,1,.7,-.7,-1,-1,-.7,.7};
    static IceCola(){
        for(int i=0;i<=N;i++){
            double t=i*(Math.PI*2/N)-Math.PI/2;
            x[i]=Math.Sin(t);z[i]=Math.Cos(t);
            shine[i]=.13+.54*Math.Pow(Math.Abs(x[i]),14)
                +.72*Math.Pow(Math.Max(0,Math.Cos(t+1.08)),210)
                +.52*Math.Pow(Math.Max(0,Math.Cos(t-.79)),230);
        }
    }
    static byte B(double v){return (byte)Math.Min(255,Math.Max(0,v));}
    static void Color(int c,double a,double k=1){
        glColor4ub(B((c>>16)*k),B(((c>>8)&255)*k),B((c&255)*k),B(a));
    }
    static void V(double u,double y,double v){glVertex3f((float)(.001*u),(float)(.001*y),(float)(.001*v));}
    // A half shell is used for each side so the rear reflections are behind the drink.
    static void Glass(int first,double r0,double y0,double r1,double y1,int tint,double opacity){
        glBegin(8);
        for(int i=first;i<=first+N/2;i++){
            Color(tint,opacity*shine[i]);
            V(r0*x[i],y0,r0*z[i]);V(r1*x[i],y1,r1*z[i]);
        }
        glEnd();
    }
    static void Shell(int side,bool hover){
        int edge=hover?0x97fff0:0xffe2ba;
        Glass(side,37.8,-64,39,-62.6,edge,245);
        Glass(side,39,-62.6,39,-56,0x8da0bd,128);
        Glass(side,39,-56,40,63.2,0xb3caff,54);
        Glass(side,36.7,-55,38.1,63.2,0xffd095,36);
        Glass(side,38.1,63.2,38.9,64,edge,hover?440:190);
        Glass(side,38.9,64,40,63.2,edge,hover?510:255);
        Glass(side,36.7,-55,39,-58,0xffdf9b,165);
    }
    static void Liquid(double r0,double y0,int a,double r1,double y1,int b,double opacity){
        glBegin(8);
        for(int i=0;i<=N;i++){
            double k=.77+.56*Math.Pow(Math.Abs(x[i]),5)+.24*x[i];
            Color(a,opacity,k);V(r0*x[i],y0,r0*z[i]);
            Color(b,opacity,k);V(r1*x[i],y1,r1*z[i]);
        }
        glEnd();
    }
    static void IceBand(double r0,double y0,double r1,double y1,int a,int b,double alpha){
        glBegin(8);
        for(int i=0;i<9;i++){
            double k=.79+.16*bx[i]+.13*bz[i];
            Color(a,alpha,k);V(bx[i]*r0,y0,bz[i]*r0);
            Color(b,alpha,k);V(bx[i]*r1,y1,bz[i]*r1);
        }
        glEnd();
    }
    static void Cube(float u,float y,float v,float spin,float tilt,double size,bool dry){
        glPushMatrix();
        glTranslatef(u*.001f,y*.001f,v*.001f);
        glRotatef(spin,0,1,0);glRotatef(tilt,1,0,1);
        int baseColor=dry?0x8bacbe:0x8f562e;
        IceBand(.72*size,-size,size,-.72*size,baseColor,0xedc59a,155);
        IceBand(size,-.72*size,size,.76*size,baseColor,0xbad7e2,138);
        IceBand(size,.76*size,.74*size,size,0xd2e3e0,0xffe1ae,211);
        IceBand(.74*size,size,0,size,0xc0d5e3,0xffefce,175);
        glPopMatrix();
    }
    static void Fizz(double level){
        glBegin(4);
        for(int i=0;i<54;i++){
            int n=2+(i*17+i/5)%29;
            double y=-52+((i*47)%103);
            if(y>level-1)continue;
            double u=36.75*x[n],v=36.75*z[n],r=.26+(i%5)*.104;
            Color(0xffca78,54+i%4*23);V(u-r,y,v);V(u+r,y,v);
            Color(0xffedc7,183);V(u,y+r*1.85,v);
        }
        glEnd();
    }
    internal static void Draw(bool hover,int servings){
        servings=Math.Max(0,Math.Min(4,servings));
        // Match the 146 mm scene glass (10 mm base, 26 mm per sip).
        double level=-64+(10+26*servings)*(128.0/146);
        glPushAttrib(0x4101); // current color, depth state and blending
        try{
            glEnable(0x0be2);glDepthMask(0);
            Shell(N/2,hover);
            Liquid(0,-63,0x747274,37.8,-63,0xe4be91,95);
            Liquid(0,-55,0xc9d9e7,36.7,-55,0x665b50,91);
            glDepthMask(1);
            if(servings>0){
                double r=36.4+(level+55)*.011;
                Liquid(36.4,-55,0x913d0f,36.5,-50,0x481404,237);
                Liquid(36.5,-50,0x481404,r,level,0x331004,244);
                Liquid(0,level,0x472012,r-.9,level,0x8f4718,232);
                Liquid(r-.9,level,0x994814,r,level+.94,0xe7aa5c,206);
                Fizz(level);
            }
            float ice=(float)Math.Max(-41,level-2);
            Cube(-12,ice,-13,25,14,10.8,servings==0);
            Cube(12,ice+1,-9,63,-19,10,servings==0);
            Cube(-4,ice+2,13,-13,21,11.2,servings==0);
            glDepthMask(0);
            Shell(0,hover);
        }finally{glPopAttrib();}
    }
}
