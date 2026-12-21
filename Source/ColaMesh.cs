// Original miniature aluminium can, centred on the origin. Dimensions below are in mm.
using System;
using System.Runtime.InteropServices;

internal static class ColaMesh {
    const string GL="opengl32.dll";
    [DllImport(GL)] static extern void glBegin(uint mode);
    [DllImport(GL)] static extern void glEnd();
    [DllImport(GL)] static extern void glColor3ub(byte r,byte g,byte b);
    [DllImport(GL)] static extern void glVertex3f(float x,float y,float z);
    const int N=48;
    const double Tau=Math.PI*2;
    const int Cream=0xffefc5,Metal=0xf2f0e9,Red=0xeb1927;
    static readonly double[] sx=new double[N+1],sz=new double[N+1],light=new double[N+1];
    static ColaMesh(){
        for(int i=0;i<=N;i++){
            double t=i*Tau/N;
            sx[i]=Math.Sin(t);sz[i]=Math.Cos(t);
            light[i]=.36+.48*Math.Max(0,Math.Cos(t+.5))+.38*Math.Pow(Math.Max(0,Math.Cos(t-1.4)),10)
                +.44*Math.Pow(Math.Max(0,Math.Cos(t+.94)),65)+.22*Math.Pow(Math.Max(0,Math.Cos(t-.48)),90);
        }
    }
    static byte Byte(double x){return (byte)Math.Min(255,Math.Max(0,x));}
    static void Ink(int c,double k,double shine=0){
        glColor3ub(Byte((c>>16)*k+shine),Byte(((c>>8)&255)*k+shine),Byte((c&255)*k+shine));
    }
    static void Vertex(double x,double y,double z){
        glVertex3f((float)(.001*x),(float)(.001*y),(float)(.001*z));
    }
    static void Band(double y0,double r0,double y1,double r1,int c,double lower,double upper){
        glBegin(8);
        for(int i=0;i<=N;i++){
            double l=light[i],shine=c==Red?Math.Max(0,l-.85)*135:0;
            Ink(c,l*upper,shine);Vertex(r1*sx[i],y1,r1*sz[i]);
            Ink(c,l*lower,shine);Vertex(r0*sx[i],y0,r0*sz[i]);
        }
        glEnd();
    }
    static void Oval(double x,double z,double y,double w,double h,int c){
        Ink(c,1);glBegin(6);Vertex(x,y,z);
        for(int i=0;i<=N;i+=2)Vertex(x+w*sx[i],y,z+h*sz[i]);
        glEnd();
    }
    static void Print(double x,double y,double r){
        double t=x/33;
        Vertex(r*Math.Sin(t),y,r*Math.Cos(t));
    }
    static void Ribbon(double y,double width,int color){
        glBegin(8);
        for(int i=0;i<=N;i++){
            double a=i*Tau/N,b=y+sz[i]*2.5+5*Math.Sin(2*a-.4);
            Ink(color,.7+.3*light[i]);
            Print(a*33,b+width,33.12);Print(a*33,b,33.12);
        }
        glEnd();
    }
    // Italic strokes follow the curvature, including the crossbar and counters.
    static void Stroke(double x,double a,double b,double c,double d,double width){
        double dx=c-a,dy=d-b,n=width*.5/Math.Sqrt(dx*dx+dy*dy);
        double u=-dy*n,v=dx*n;
        int steps=1+(int)(Math.Abs(dx)/2);
        glBegin(8);
        for(int j=0;j<=steps;j++){
            double k=(double)j/steps,px=x+a+k*dx,py=b+k*dy;
            Print(px+u+.13*(py+v),py+v+2,33.26);
            Print(px-u+.13*(py-v),py-v+2,33.26);
        }
        glEnd();
    }
    static void RoundLetter(double x,bool closed){
        glBegin(8);
        for(int i=closed?0:4;i<=(closed?N:N-4);i++){
            double y=sz[i],z=sx[i];
            Print(x+7*y+1.56*z,2+12*z,33.31);
            Print(x+3*y+1.04*z,2+8*z,33.31);
        }
        glEnd();
    }
    static void Lettering(int servings){
        Ink(Cream,1);
        RoundLetter(-23,false);RoundLetter(-7,true);
        Stroke(9,-5,-12,-5,12,4.5);
        Stroke(9,-6,-10,5,-10,4);
        Stroke(22,-6,-12,-.6,11.8,4.2);
        Stroke(22,6,-12,.6,11.8,4.2);
        Stroke(22,-4,-4,4,-4,3.6);
        for(int m=0;m<3;m++){
            double x=(m-1)*7;
            Ink(Cream,1);glBegin(6);Print(x,-21,33.25);
            for(int j=0;j<=N;j+=3)Print(x+2.4*sz[j],-21+2.4*sx[j],33.25);
            glEnd();
            if(m>=servings){
                Ink(0x7d111c,1);glBegin(6);Print(x,-21,33.45);
                for(int j=0;j<=N;j+=3)Print(x+1.6*sz[j],-21+1.6*sx[j],33.45);
                glEnd();
            }
        }
    }
    internal static void Draw(bool hover,int servings){
        double glow=hover?1.26:1;
        int rim=hover?0xffeab2:Metal;
        Band(-61,0,-61,25,Metal,.38,.41);
        Band(-61,25,-60,27,rim,.52,1.1);
        Band(-60,27,-58,27,rim,1.25,.52);
        Band(-58,27,-54,32,Red,.43,.75);
        Band(-54,32,-51,33,Red,.75,.92*glow);
        Band(-51,33,47,33,Red,.92*glow,1.15*glow);
        Band(47,33,50,32.5,Red,1.15*glow,1.28*glow);
        Band(50,32.5,56,28,Red,1.28*glow,.92);
        Band(56,28,58,27.6,Red,.92,.6);
        Band(58,27.6,59,28.8,rim,.45,1.32);
        Band(59,28.8,60.5,28.8,rim,1.26,.88);
        Band(60.5,28.8,61,28,rim,.88,1.56);
        Band(61,28,60.5,26.6,rim,1.56,.93);
        Band(60.5,26.6,57.5,25.8,Metal,.88,.38);
        Oval(0,0,57.5,25.9,25.9,0x625e57);
        Oval(0,0,57.8,24.1,24.1,0xbab9b1);
        Oval(0,12,58,9.2,8.3,0x655f58);
        Oval(0,12,58.2,8.5,7.6,servings<3?0x1b1512:0xa9a99f);
        Oval(0,-4,58.4,7.7,12.6,0x504f4c);
        Oval(0,-4,59,7.4,12.3,0xf4f1e6);
        Oval(0,-8,59.2,4.9,5.1,0x7d7c74);
        Oval(0,-8,59.4,4.4,4.3,0xbab9b1);
        Oval(0,1,59.5,2.7,2.7,0x85847c);
        Oval(0,1,59.9,2,2,0xe1ddd0);
        Ribbon(26,3.5,Cream);Ribbon(32,.85,0xfac281);
        Ribbon(-39,1.0,Cream);Ribbon(-35,2.1,0xfac281);
        Lettering(Math.Max(0,Math.Min(3,servings)));
        glColor3ub(255,255,255);
    }
}
