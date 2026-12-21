// C# adaptation of Rokid.cpp and ViewportTracking.cpp from github-nico-code/Vardian.
// Boost Software License 1.0 (LICENSE.txt). Max 2 HID, sector mode and relative 3DoF.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

internal sealed class HeadPose {
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)] static extern uint CM_Get_Device_Interface_List_SizeW(out uint len,ref Guid g,string id,uint flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)] static extern uint CM_Get_Device_Interface_ListW(ref Guid g,string id,[Out] char[] buf,uint len,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode, SetLastError=true)] static extern SafeFileHandle CreateFile(string path,uint access,int share,IntPtr sa,int open,int flags,IntPtr template);
    [DllImport("kernel32.dll")] static extern bool ReadFile(SafeFileHandle h,byte[] buf,int len,out int n,IntPtr ov);
    [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h,IntPtr ov);
    readonly object sync=new object();
    readonly Stopwatch clock=Stopwatch.StartNew();
    long stamp, lastMs=-5000;
    bool haveStamp;
    const double Deg=180.0/Math.PI;
    // Hamilton quaternion from camera coordinates (right, up, back) to the recentered frame.
    double w=1,x,y,z;
    double vx,vy,vz,bx,by,bz,quietSeconds;
    // Unit accelerometer reference in the recentered frame, estimated after each recenter.
    double refX,refY,refZ,refSeconds;
    int sector;
    public int Count;
    public volatile bool Inverted;
    volatile bool done;
    SafeFileHandle device;
    public bool Online {get {lock(sync) return clock.ElapsedMilliseconds-lastMs<1000;}}
    public int Sector {get {lock(sync)return sector;}}
    public void Center(){
        lock(sync){
            w=1;x=y=z=0;vx=vy=vz=0;sector=0;
            refX=refY=refZ=refSeconds=quietSeconds=0;
            // Preserve the sensor bias across user-requested recentering.
        }
    }
    double Yaw(){
        return (Inverted?1:-1)*Deg*Math.Atan2(2*(x*z+w*y),1-2*(x*x+y*y));
    }
    // Degrees, positive to the right, up and right ear down respectively.
    // Camera-to-world rotation = Ry(-yaw) Rx(pitch) Rz(-roll) in right/up/back coordinates.
    public void Snapshot(out double yaw,out double pitch,out double roll){
        lock(sync){
            yaw=Yaw();
            pitch=Deg*Math.Asin(Math.Max(-1,Math.Min(1,2*(w*x-y*z))));
            roll=-Deg*Math.Atan2(2*(x*y+w*z),1-2*(x*x+z*z));
        }
    }
    static string Path(){
        Guid g=new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
        uint n;
        if(CM_Get_Device_Interface_List_SizeW(out n,ref g,null,0)!=0 || n>1048576) return null;
        char[] chars=new char[n];
        if(CM_Get_Device_Interface_ListW(ref g,null,chars,n,0)!=0)return null;
        foreach(var p in new string(chars).Split('\0'))
            if(p.StartsWith(@"\\?\hid#vid_04d2&pid_2002&mi_02#",StringComparison.OrdinalIgnoreCase))return p;
        return null;
    }
    public void Start(){new Thread(Run){IsBackground=true,Name="Max 2 IMU"}.Start();}
    public void Stop(){
        done=true;
        lock(sync){ if(device!=null && !device.IsInvalid && !device.IsClosed)CancelIoEx(device,IntPtr.Zero); }
    }
    void Run(){
        while(!done){
            var path=Path();
            if(path!=null)using(var h=CreateFile(path,0x80000000,3,IntPtr.Zero,3,0,IntPtr.Zero)){
                if(!h.IsInvalid){
                    lock(sync){device=h;haveStamp=false;bx=by=bz=0;Center();}
                    byte[] buf=new byte[64];int read;
                    while(!done && ReadFile(h,buf,64,out read,IntPtr.Zero)){
                        if(read==64 && buf[0]==17)Sample(BitConverter.ToInt64(buf,1),
                            BitConverter.ToSingle(buf,21),BitConverter.ToSingle(buf,25),BitConverter.ToSingle(buf,29),
                            BitConverter.ToSingle(buf,9),BitConverter.ToSingle(buf,13),BitConverter.ToSingle(buf,17));
                    }
                    lock(sync){device=null;lastMs=-5000;}
                }
            }
            if(!done)Thread.Sleep(1200);
        }
    }
    public void Sample(long ns,double gy){Sample(ns,0,gy,0);}
    public void Sample(long ns,double gx,double gy,double gz,double ax=0,double ay=0,double az=0){
        if(ns<0 || !(Math.Abs(gx)<=35 && Math.Abs(gy)<=35 && Math.Abs(gz)<=35))return;
        lock(sync){
            Count++;lastMs=clock.ElapsedMilliseconds;
            if(!haveStamp || ns<stamp || ns-stamp>100000000L){
                stamp=ns;haveStamp=true;vx=vy=vz=quietSeconds=0;return;
            }
            if(ns==stamp)return;
            double dt=(ns-stamp)*1e-9;stamp=ns;
            // Low-pass gyro rates over 6 ms. Estimate zero-rate drift only during sustained rest.
            double k=1-Math.Exp(-dt/0.006);
            double dx=gx-bx,dy=gy-by,dz=gz-bz;
            vx+=k*(dx-vx);vy+=k*(dy-vy);vz+=k*(dz-vz);
            double speed2=vx*vx+vy*vy+vz*vz;
            if(speed2<0.010*0.010 && dx*dx+dy*dy+dz*dz<0.032*0.032)quietSeconds+=dt;
            else quietSeconds=0;
            double rx=vx,ry=vy,rz=vz;
            if(quietSeconds>=0.12){
                k=1-Math.Exp(-dt/0.85);
                bx+=k*dx;by+=k*dy;bz+=k*dz;
                rx=ry=rz=0;
            }
            // Low-gain tilt correction only near 1g. A relative reference accommodates
            // mount angle and either accelerometer polarity. Gravity cannot observe yaw.
            double a=Math.Sqrt(ax*ax+ay*ay+az*az);
            if(a>9.1 && a<10.5 && speed2<0.45*0.45){
                ax/=a;ay/=a;az/=a;
                if(refSeconds<0.12){
                    // Transform the measurement into the recentered frame and average there.
                    double tx=2*(y*az-z*ay),ty=2*(z*ax-x*az),tz=2*(x*ay-y*ax);
                    refX+=dt*(ax+w*tx+y*tz-z*ty);
                    refY+=dt*(ay+w*ty+z*tx-x*tz);
                    refZ+=dt*(az+w*tz+x*ty-y*tx);
                    refSeconds+=dt;
                    if(refSeconds>=0.12){
                        double n=Math.Sqrt(refX*refX+refY*refY+refZ*refZ);
                        if(n<0.10)refX=refY=refZ=refSeconds=0;
                        else {refX/=n;refY/=n;refZ/=n;}
                    }
                }else{
                    // Predicted accelerometer direction in the moving sensor frame.
                    double tx=2*(z*refY-y*refZ),ty=2*(x*refZ-z*refX),tz=2*(y*refX-x*refY);
                    double px=refX+w*tx-y*tz+z*ty;
                    double py=refY+w*ty-z*tx+x*tz;
                    double pz=refZ+w*tz-x*ty+y*tx;
                    if(ax*px+ay*py+az*pz>0.985){
                        double gain=0.45*(1-Math.Abs(a-9.81)/0.72);
                        rx+=gain*(ay*pz-az*py);
                        ry+=gain*(az*px-ax*pz);
                        rz+=gain*(ax*py-ay*px);
                    }
                }
            }
            // Integrate a body-local angular increment. Re-normalize to keep long sessions stable.
            double rate=Math.Sqrt(rx*rx+ry*ry+rz*rz);
            if(rate>1e-12){
                double h=rate*dt*0.5,c=Math.Cos(h),s=Math.Sin(h)/rate;
                double nw=w*c-s*(x*rx+y*ry+z*rz);
                double nx=x*c+s*(w*rx+y*rz-z*ry);
                double ny=y*c+s*(w*ry+z*rx-x*rz);
                double nz=z*c+s*(w*rz+x*ry-y*rx);
                double scale=1/Math.Sqrt(nw*nw+nx*nx+ny*ny+nz*nz);
                w=nw*scale;x=nx*scale;y=ny*scale;z=nz*scale;
            }
            double yaw=Yaw();
            // A gap between thresholds keeps text stable while reading near a boundary.
            if(yaw>13) sector=1;
            else if(yaw< -13) sector=-1;
            else if(Math.Abs(yaw)<8) sector=0;
        }
    }
}
