// Capture a single full desktop into a top-down DIB.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed class SpatialFeed:IDisposable {
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,int op);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,[In] int[] bmi,uint usage,out IntPtr bits,IntPtr sec,uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    sealed class Surface:IDisposable {
        public IntPtr dc,ptr;
        public int width,height;
        IntPtr old,bmp;
        public Surface(int w,int h){
            if(w<=0||h<=0||w>8192||h>8192||w*h>20000000)throw new ArgumentException("画面分辨率超出范围");
            width=w;height=h;
            int[] bmi=new int[11];bmi[0]=40;bmi[1]=w;bmi[2]=-h;bmi[3]=0x00200001;
            dc=CreateCompatibleDC(IntPtr.Zero);
            bmp=CreateDIBSection(dc,bmi,0,out ptr,IntPtr.Zero,0);
            if(bmp==IntPtr.Zero || ptr==IntPtr.Zero || dc==IntPtr.Zero){Dispose();throw new Exception("无法创建画面缓冲区");}
            old=SelectObject(dc,bmp);
        }
        public void Dispose(){
            if(dc!=IntPtr.Zero){if(old!=IntPtr.Zero)SelectObject(dc,old);DeleteDC(dc);dc=IntPtr.Zero;}
            if(bmp!=IntPtr.Zero){DeleteObject(bmp);bmp=IntPtr.Zero;}
        }
    }
    readonly object sync=new object();
    readonly AutoResetEvent wake=new AutoResetEvent(false);
    readonly Thread thread;
    readonly Rectangle screen;
    Surface back,front;
    volatile int delay=80;
    volatile bool stopped;
    public volatile string Error;
    public int Count,Missed;
    public SpatialFeed(Rectangle bounds){
        screen=bounds;
        thread=new Thread(Run){IsBackground=true,Name="Spatial input"};thread.Start();
    }
    public void Throttle(bool visible,bool focused){
        int n=visible?(focused?28:75):350;
        int old=delay;
        delay=n;
        if(n<old)wake.Set();
    }
    public bool Upload(ref int previous,Action<IntPtr,int,int> submit){
        lock(sync){
            if(front==null)return false;
            if(Count!=previous){
                submit(front.ptr,front.width,front.height);
                previous=Count;
            }
            return true;
        }
    }
    void Run(){
        try{
            var sw=new Stopwatch();
            while(!stopped){
                sw.Restart();
                if(back==null)back=new Surface(screen.Width,screen.Height);
                var dc=GetDC(IntPtr.Zero);bool ok;
                try{
                    ok=BitBlt(back.dc,0,0,back.width,back.height,dc,screen.X,screen.Y,0x00cc0020);
                    GdiFlush();
                }finally{ReleaseDC(IntPtr.Zero,dc);}
                if(ok){lock(sync){var old=front;front=back;back=old;Count++;}}
                else Missed++;
                wake.WaitOne(Math.Max(1,delay-(int)sw.ElapsedMilliseconds));
            }
        }catch(Exception ex){Error=ex.GetType().Name+" "+ex.HResult.ToString("X8");}
        finally {
            if(back!=null)back.Dispose();
            lock(sync){if(front!=null)front.Dispose();front=null;}
        }
    }
    public void Dispose(){stopped=true;wake.Set();if(thread.Join(160))wake.Dispose();}
}
