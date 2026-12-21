// Max 2 viewer. Boost Software License 1.0, see LICENSE.txt.
// Distances in metres, angles in degrees. Camera space matches OpenGL:
// +X right, +Y up, forward -Z. The observer is at the origin.
using System;
using System.Drawing;

internal struct SpatialPoint {
    public readonly double X, Y, Z;
    public SpatialPoint(double x, double y, double z) { X=x; Y=y; Z=z; }
    public static SpatialPoint operator +(SpatialPoint a, SpatialPoint b) {
        return new SpatialPoint(a.X+b.X, a.Y+b.Y, a.Z+b.Z);
    }
    public static SpatialPoint operator -(SpatialPoint a, SpatialPoint b) {
        return new SpatialPoint(a.X-b.X, a.Y-b.Y, a.Z-b.Z);
    }
    public static SpatialPoint operator *(SpatialPoint a, double k) {
        return new SpatialPoint(a.X*k, a.Y*k, a.Z*k);
    }
    public double Dot(SpatialPoint b) { return X*b.X+Y*b.Y+Z*b.Z; }
    public SpatialPoint Cross(SpatialPoint b) {
        return new SpatialPoint(Y*b.Z-Z*b.Y, Z*b.X-X*b.Z, X*b.Y-Y*b.X);
    }
}

internal struct SpatialCamera {
    public const double Near=0.03, Far=100.0;
    // Frustum extents at unit depth. Multiply each by Near for glFrustum.
    public readonly double HalfWidth, HalfHeight;
    public readonly int PixelWidth, PixelHeight;
    readonly SpatialPoint right, up, forward;
    const double Rad=Math.PI/180.0;

    static void Basis(double az, double el, out SpatialPoint r, out SpatialPoint u, out SpatialPoint f) {
        double sa=Math.Sin(az*Rad), ca=Math.Cos(az*Rad);
        double se=Math.Sin(el*Rad), ce=Math.Cos(el*Rad);
        r=new SpatialPoint(ca, 0, sa);
        u=new SpatialPoint(-sa*se, ce, ca*se);
        f=new SpatialPoint(sa*ce, se, -ca*ce);
    }
    // Positive yaw looks right. Positive pitch looks up. Positive roll lowers the right ear.
    public SpatialCamera(double yaw, double pitch, double roll, double horizontalFov,
                         int pixelWidth, int pixelHeight) {
        if(!(horizontalFov>0 && horizontalFov<180))throw new ArgumentOutOfRangeException("horizontalFov");
        if(pixelWidth<=0 || pixelHeight<=0)throw new ArgumentOutOfRangeException("pixelWidth");
        PixelWidth=pixelWidth; PixelHeight=pixelHeight;
        HalfWidth=Math.Tan(horizontalFov*Rad*0.5);
        HalfHeight=HalfWidth*pixelHeight/pixelWidth;
        SpatialPoint r,u,f;
        Basis(yaw,pitch,out r,out u,out f);
        double c=Math.Cos(roll*Rad), s=Math.Sin(roll*Rad);
        right=r*c-u*s; up=u*c+r*s; forward=f;
    }
    internal SpatialPoint View(SpatialPoint world) {
        return new SpatialPoint(right.Dot(world),up.Dot(world),-forward.Dot(world));
    }
    // The same pixel centre and forward depth convention as SpatialQuad.TryUv.
    internal SpatialPoint Ray(Point pixel) {
        return forward+right*((2*(pixel.X+.5)/PixelWidth-1)*HalfWidth)
                      +up*((1-2*(pixel.Y+.5)/PixelHeight)*HalfHeight);
    }
    internal void ViewMatrix(double[] a) {
        a[0]=right.X;a[1]=up.X;a[2]=-forward.X;
        a[4]=right.Y;a[5]=up.Y;a[6]=-forward.Y;
        a[8]=right.Z;a[9]=up.Z;a[10]=-forward.Z;
        a[15]=1;
    }
    // A stationary panel faces the origin. Its size is independent of its distance.
    public SpatialQuad Panel(double azimuth,double elevation,double distance,double width,double aspect) {
        if(!(distance>0) || double.IsInfinity(distance))throw new ArgumentOutOfRangeException("distance");
        if(!(width>0) || double.IsInfinity(width))throw new ArgumentOutOfRangeException("width");
        if(!(aspect>0) || double.IsInfinity(aspect))throw new ArgumentOutOfRangeException("aspect");
        SpatialPoint r,u,f;
        Basis(azimuth,elevation,out r,out u,out f);
        return new SpatialQuad(this,View(f)*distance,View(r)*(width*0.5),View(u)*(width*0.5/aspect));
    }
}

internal struct SpatialQuad {
    public readonly SpatialPoint TL, TR, BR, BL;
    public readonly bool Visible;
    readonly double halfX,halfY;
    readonly int pixelsX,pixelsY;
    // Scratch space for clipping. A convex quadrilateral can gain at most one
    // vertex per clipping plane. Reuse per thread to avoid allocations per frame.
    [ThreadStatic] static SpatialPoint[] first;
    [ThreadStatic] static SpatialPoint[] second;

    internal SpatialQuad(SpatialCamera camera, SpatialPoint center, SpatialPoint dx, SpatialPoint dy) {
        halfX=camera.HalfWidth; halfY=camera.HalfHeight;
        pixelsX=camera.PixelWidth; pixelsY=camera.PixelHeight;
        TL=center-dx+dy; TR=center+dx+dy;
        BL=center-dx-dy; BR=center+dx-dy;
        Visible=false;
        Visible=IntersectsFrustum();
    }
    // UV origin is the top left. Interpolate in camera space BEFORE perspective
    // division so the pointer follows the same projective mapping as the texture.
    public SpatialPoint At(double u,double v) {
        return TL+(TR-TL)*u+(BL-TL)*v;
    }
    public bool Project(double u,double v,out PointF pixel) {
        pixel=PointF.Empty;
        SpatialPoint p=At(u,v);
        double z=-p.Z;
        if(!(z>=SpatialCamera.Near && z<=SpatialCamera.Far))return false;
        pixel=new PointF((float)(0.5*pixelsX*(1+p.X/(halfX*z))),
                         (float)(0.5*pixelsY*(1-p.Y/(halfY*z))));
        return pixel.X>=0 && pixel.X<pixelsX && pixel.Y>=0 && pixel.Y<pixelsY;
    }
    public bool ProjectPixel(Point physical,Rectangle source,out PointF pixel) {
        pixel=PointF.Empty;
        return source.Contains(physical) && Project((physical.X-source.Left+0.5)/source.Width,
                                                   (physical.Y-source.Top+0.5)/source.Height,out pixel);
    }
    // Inverse ray test. Use pixel index + 0.5 for a physical pixel centre.
    // If panels overlap, the smallest positive depth is nearest.
    public bool TryUv(double pixelX,double pixelY,out PointF uv,out double depth) {
        uv=PointF.Empty; depth=0;
        if(!Visible || pixelX<0 || pixelX>=pixelsX || pixelY<0 || pixelY>=pixelsY)return false;
        var ray=new SpatialPoint((2*pixelX/pixelsX-1)*halfX,(1-2*pixelY/pixelsY)*halfY,-1);
        var across=TR-TL; var down=BL-TL; var normal=across.Cross(down);
        double denom=normal.Dot(ray);
        if(denom==0)return false;
        double z=normal.Dot(TL)/denom;
        if(!(z>=SpatialCamera.Near && z<=SpatialCamera.Far))return false;
        var offset=ray*z-TL;
        double u=offset.Dot(across)/across.Dot(across), v=offset.Dot(down)/down.Dot(down);
        if(!(u>=-1e-9 && u<=1+1e-9 && v>=-1e-9 && v<=1+1e-9))return false;
        uv=new PointF((float)Math.Max(0,Math.Min(1,u)),(float)Math.Max(0,Math.Min(1,v)));
        depth=z;
        return true;
    }
    double Inside(SpatialPoint p,int plane) {
        switch(plane) {
            case 0: return -p.Z-SpatialCamera.Near;
            case 1: return SpatialCamera.Far+p.Z;
            case 2: return -p.Z*halfX+p.X;
            case 3: return -p.Z*halfX-p.X;
            case 4: return -p.Z*halfY+p.Y;
            default:return -p.Z*halfY-p.Y;
        }
    }
    // Clip against all six planes. Testing corners alone loses large nearby
    // panels covering the entire field and panels straddling the near plane.
    bool IntersectsFrustum() {
        if(first==null){first=new SpatialPoint[10];second=new SpatialPoint[10];}
        var a=first;var b=second;
        a[0]=TL;a[1]=TR;a[2]=BR;a[3]=BL;
        int n=4;
        for(int plane=0;plane<6;plane++){
            int m=0;
            var prev=a[n-1];double dp=Inside(prev,plane);
            for(int i=0;i<n;i++){
                var next=a[i];double dn=Inside(next,plane);
                if((dp<0 && dn>0)||(dp>0 && dn<0))
                    b[m++]=prev+(next-prev)*(dp/(dp-dn));
                if(dn>=0)b[m++]=next;
                prev=next;dp=dn;
            }
            if(m<3)return false;
            n=m;var swap=a;a=b;b=swap;
        }
        return true;
    }
}
