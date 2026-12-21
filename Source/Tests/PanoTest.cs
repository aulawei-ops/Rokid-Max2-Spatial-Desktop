// Compile with Source\*.cs /main:PanoTest. No desktop feeds, output HWND or sensor.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class PanoTest {
    const int W=640,H=360;
    const double Rad=Math.PI/180;
    const string GL="opengl32.dll";
    [DllImport(GL)] static extern void glReadPixels(int x,int y,int w,int h,uint format,uint type,[Out]byte[] pixel);
    [DllImport(GL)] static extern uint glGetError();
    [DllImport(GL)] static extern void glViewport(int x,int y,int w,int h);
    [DllImport(GL)] static extern void glMatrixMode(uint mode);
    [DllImport(GL)] static extern void glLoadIdentity();
    [DllImport(GL)] static extern void glFrustum(double l,double r,double b,double t,double n,double f);
    [DllImport(GL)] static extern void glClear(uint mask);
    static readonly MethodInfo draw=typeof(SpatialCanvas).GetMethod("Panorama",BindingFlags.NonPublic|BindingFlags.Instance);
    static int Channel(double v){return (int)Math.Round(128+110*v);}
    static void MakeSky(string path){
        // RGB encodes (right, up, forward), continuous at the back seam and poles.
        const int w=2048,h=1024;
        int[] pixels=new int[w*h];
        double[] sx=new double[w],cx=new double[w];
        for(int x=0;x<w;x++){
            double longitude=((x+.5)/w-.5)*2*Math.PI;
            sx[x]=Math.Sin(longitude);cx[x]=Math.Cos(longitude);
        }
        for(int y=0;y<h;y++){
            double lat=(.5-(y+.5)/h)*Math.PI,c=Math.Cos(lat);
            int green=Channel(Math.Sin(lat));
            for(int x=0;x<w;x++)
                pixels[y*w+x]=unchecked((int)0xff000000)|(Channel(sx[x]*c)<<16)|(green<<8)|Channel(cx[x]*c);
        }
        using(var image=new Bitmap(w,h,PixelFormat.Format32bppArgb)){
            var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,image.PixelFormat);
            try{Marshal.Copy(pixels,0,data.Scan0,pixels.Length);}
            finally{image.UnlockBits(data);}
            image.Save(path,ImageFormat.Png);
        }
    }
    static void Pose(SpatialCanvas canvas,double yaw,double pitch,double roll,double fov){
        var cam=new SpatialCamera(yaw,pitch,roll,fov,W,H);
        glViewport(0,0,W,H);glClear(0x4100);
        glMatrixMode(0x1701);glLoadIdentity();
        double n=SpatialCamera.Near;
        glFrustum(-n*cam.HalfWidth,n*cam.HalfWidth,-n*cam.HalfHeight,n*cam.HalfHeight,n,SpatialCamera.Far);
        glMatrixMode(0x1700);glLoadIdentity();
        draw.Invoke(canvas,new object[]{cam});
        double a=yaw*Rad,b=pitch*Rad,r=roll*Rad,t=Math.Tan(fov*.5*Rad);
        byte[] rgb=new byte[4];
        double worst=0;
        foreach(int i in new[]{W/8,W/2,W*7/8})foreach(int j in new[]{H/8,H/2,H*7/8}){
            glReadPixels(i,j,1,1,0x1908,0x1401,rgb);
            double x=(2*i+1-W)*t/W,y=(2*j+1-H)*t/W,d=Math.Sqrt(1+x*x+y*y);
            double side=x*Math.Cos(r)+y*Math.Sin(r),up=y*Math.Cos(r)-x*Math.Sin(r);
            double flat=Math.Cos(b)-up*Math.Sin(b);
            double[] ray={side*Math.Cos(a)+flat*Math.Sin(a),Math.Sin(b)+up*Math.Cos(b),flat*Math.Cos(a)-side*Math.Sin(a)};
            for(int c=0;c<3;c++)worst=Math.Max(worst,Math.Abs(rgb[c]-Channel(ray[c]/d)*(230.0/255)));
        }
        uint error=glGetError();
        Console.WriteLine("yaw={0} pitch={1} roll={2} fov={3} maxError={4:F2} GL={5}",yaw,pitch,roll,fov,worst,error);
        if(error!=0||worst>5)throw new Exception("Panorama direction or GL state mismatch.");
    }
    [STAThread] static int Main(){
        var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Pano-"+Guid.NewGuid().ToString("N"));
        string png=Path.Combine(dir,"background.png");
        Directory.CreateDirectory(dir);
        try{
            MakeSky(png);
            using(var extras=new ViewExtras(dir))
            using(var host=new Form())
            using(var canvas=new SpatialCanvas(null)){
                if(extras.Panorama==null||draw==null)throw new Exception("No panorama or draw method");
                host.ShowInTaskbar=false;host.AutoScaleMode=AutoScaleMode.None;host.ClientSize=new Size(W,H);
                host.Controls.Add(canvas);
                IntPtr handle=host.Handle; // Hidden window supplies the GL context, never shown.
                canvas.Size=new Size(W,H);
                canvas.Extras=extras;canvas.Start();
                Console.WriteLine("GPU="+canvas.Gpu);
                foreach(double yaw in new[]{0,90,-90,180})Pose(canvas,yaw,0,0,72);
                Pose(canvas,0,45,0,72);Pose(canvas,0,-45,0,72);
                Pose(canvas,179,21,14,44);Pose(canvas,-73,-35,-25,44);
                Console.WriteLine("PASS 8 orientations, 72 synthetic samples");
            }
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        finally{
            File.Delete(png);
            Directory.Delete(dir);
        }
    }
}
