// Max 2 viewer. BSL-1.0, see LICENSE.txt.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static class OrbitIcons {
    const int Size=76,Scale=4;
    const float Center=Size/2f;

    internal static Bitmap Make(int button,bool hover){
        if(button<0||button>2)throw new ArgumentOutOfRangeException("button");
        using(var large=new Bitmap(Size*Scale,Size*Scale,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(large)){
                g.ScaleTransform(Scale,Scale);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                Paint(g,button,hover);
            }
            var tile=new Bitmap(Size,Size,PixelFormat.Format32bppArgb);
            try{
                using(var g=Graphics.FromImage(tile)){
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(large,new Rectangle(0,0,Size,Size),0,0,large.Width,large.Height,GraphicsUnit.Pixel);
                }
                return tile;
            }catch{tile.Dispose();throw;}
        }
    }
    static void Paint(Graphics g,int button,bool hover){
        bool small=button==0,move=button==2;
        float r=small?17:34;
        var accent=move?Color.FromArgb(255,193,100):Color.FromArgb(81,236,214);
        var highlight=move?Color.FromArgb(255,222,164):Color.FromArgb(151,255,240);
        var dark=Color.FromArgb(10,25,38);
        var light=Color.FromArgb(245,251,255);
        var ink=hover?dark:accent;
        var label=hover?dark:light;
        // Fill concentric discs to keep the outside edge inside the hit radius.
        var bounds=new RectangleF(Center-r,Center-r,2*r,2*r);
        using(var rim=new SolidBrush(hover?light:accent))g.FillEllipse(rim,bounds);
        bounds.Inflate(small?-1.35f:-1.65f,small?-1.35f:-1.65f);
        using(var body=new LinearGradientBrush(bounds,hover?highlight:Color.FromArgb(34,54,72),
                                              hover?accent:dark,LinearGradientMode.Vertical))
            g.FillEllipse(body,bounds);
        if(small){
            using(var dot=new SolidBrush(label)){
                for(int i=-1;i<=1;i++)g.FillEllipse(dot,Center+7*i-2,Center-2,4,4);
            }
            return;
        }
        var saved=g.Save();
        g.TranslateTransform(Center,27.5f);
        using(var pen=new Pen(ink,move?2.4f:2.7f)){
            pen.StartCap=pen.EndCap=LineCap.Round;
            pen.LineJoin=LineJoin.Round;
            if(!move)g.RotateTransform(45);
            int count=move?4:2;
            for(int i=0;i<count;i++){
                g.DrawLine(pen,0,0,0,-10.5f);
                float arm=move?3.7f:5.3f;
                g.DrawLines(pen,new[]{new PointF(-arm,-10.5f+arm),new PointF(0,-10.5f),new PointF(arm,-10.5f+arm)});
                g.RotateTransform(360f/count);
            }
        }
        g.Restore(saved);
        // Center by the contours of the two glyphs, excluding the font's line gap.
        using(var font=new Font("Microsoft YaHei UI",16,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var family=font.FontFamily)
        using(var format=StringFormat.GenericTypographic)
        using(var path=new GraphicsPath())
        using(var brush=new SolidBrush(label)){
            path.AddString(move?"移动":"缩放",family,(int)font.Style,font.Size,Point.Empty,format);
            var box=path.GetBounds();
            g.TranslateTransform(Center-box.Left-box.Width*.5f,51-box.Top-box.Height*.5f);
            g.FillPath(brush,path);
        }
    }
}
