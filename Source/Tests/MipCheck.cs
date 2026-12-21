// Regression test for stale mipmaps on partial texture updates. All frames
// are synthetic. Does not capture any desktop, change displays or read USB.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Windows.Forms;
class MipCheck {
    const string gl="opengl32.dll";
    [DllImport(gl)]static extern void glViewport(int x,int y,int w,int h);
    [DllImport(gl)]static extern void glClear(uint mask);
    [DllImport(gl)]static extern void glBegin(uint mode);
    [DllImport(gl)]static extern void glEnd();
    [DllImport(gl)]static extern void glEnable(uint m);
    [DllImport(gl)]static extern void glVertex2d(double x,double y);
    [DllImport(gl)]static extern void glTexCoord2f(float u,float v);
    [DllImport(gl)]static extern uint glGetError();
    [DllImport(gl)]static extern void glReadPixels(int x,int y,int w,int h,uint format,uint type,byte[] b);
    static int bad;
    static readonly Color[] palette={Color.Red,Color.Lime,Color.Blue,Color.Yellow,Color.Cyan,Color.Magenta};
    static void Check(SpatialCanvas c,int tile,int width,int height){
        var upload=typeof(SpatialCanvas).GetMethod("Upload",BindingFlags.Instance|BindingFlags.NonPublic);
        using(var bmp=new Bitmap(width,height,PixelFormat.Format32bppArgb)){
            var rgb=new byte[4];
            int index=0;
            foreach(double d in new[]{.8,1.00,1.5,2.00,3.00,5.00,1.50,.8,1.50,1.50,1.50,2.50,2.50,2.50,5.00,5.00,5.00,.8}){
                Color color=palette[index++%palette.Length];
                using(var g=Graphics.FromImage(bmp))g.Clear(color);
                var info=bmp.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{upload.Invoke(c,new object[]{tile,info.Scan0,width,height});}
                finally{bmp.UnlockBits(info);}
                glViewport(0,0,c.Width,c.Height);
                glClear(0x4100);glEnable(0xde1);
                double x=.525/(d*Math.Tan(Math.PI*22/180)),y=x*c.Width*height/width/c.Height;
                glBegin(7);glTexCoord2f(0,0);glVertex2d(-x,-y);
                glTexCoord2f(0,1);glVertex2d(-x,y);
                glTexCoord2f(1,1);glVertex2d(x,y);
                glTexCoord2f(1,0);glVertex2d(x,-y);glEnd();
                glReadPixels(c.Width/2,c.Height/2,1,1,0x1908,0x1401,rgb);
                uint err=glGetError();
                bool ok=err==0&&Math.Abs(rgb[0]-color.R)+Math.Abs(rgb[1]-color.G)+Math.Abs(rgb[2]-color.B)<=5;
                if(!ok)bad++;
                Console.WriteLine("w={0} at {1:0.00}m sent {2} read rgb={3},{4},{5}, err={6}, {7}",width,d,color.Name,rgb[0],rgb[1],rgb[2],err,ok?"PASS":"FAIL");
            }
        }
    }
    [STAThread]static int Main(){
        Display.SetProcessDpiAwarenessContext(new IntPtr(-4));
        using(var c=new SpatialCanvas(null)){
            c.Dock=DockStyle.None;c.Size=new Size(1920,1080);c.Visible=false;c.Start();
            Console.WriteLine(c.Gpu);
            Check(c,1,2880,1800);Check(c,2,1920,1080);Check(c,0,1920,1080);
            // Fallback for contexts without glGenerateMipmap.
            typeof(SpatialCanvas).GetField("generate",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(c,null);
            Check(c,1,2880,1800);
        }
        Console.WriteLine("Scale regression failures: "+bad);
        return bad==0?0:1;
    }
}
