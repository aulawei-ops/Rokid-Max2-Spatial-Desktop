// Static ANSI reference for use with the light shield. Never polls or logs typing.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

internal static class KeyMap {
    const int Unit=80, Pad=18, Step=62;
    static readonly Color Paper=Color.FromArgb(10,19,30),Stroke=Color.FromArgb(61,89,109),
        Ink=Color.FromArgb(236,245,252),Slate=Color.FromArgb(159,181,201),
        Mint=Color.FromArgb(97,238,210),Gold=Color.FromArgb(255,193,107);
    static GraphicsPath Round(RectangleF r,int radius){
        var p=new GraphicsPath();
        int d=radius*2;
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);
        p.CloseFigure();return p;
    }
    // Rows span exactly 15 key units. Secondary symbols show Shift.
    static readonly string[] rows={
        "~!@#$%^&*()_+","QWERTYUIOP{}|","ASDFGHJKL:"+ "\"","ZXCVBNM<>?"
    };
    public static Bitmap Render(){
        int width=15*Unit+Pad*2, height=Step*5+74;
        var bmp=new Bitmap(width,height,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(bmp))
        using(var mark=new Font("Microsoft YaHei UI",20,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var text=new Font("Segoe UI",23,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var small=new Font("Microsoft YaHei UI",16,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var title=new Font("Microsoft YaHei UI",17,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var alpha=new Font("Segoe UI",29,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(Paper))
        using(var edge=new Pen(Stroke,1.5f))
        using(var align=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap}){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.Clear(Paper);
            g.DrawRectangle(edge,1,1,width-3,height-3);
            brush.Color=Mint;g.FillRectangle(brush,22,19,4,22);
            g.DrawString("键位参考",mark,brush,37,14);
            brush.Color=Slate;g.DrawString("QWERTY",title,brush,142,16);
            brush.Color=Mint;g.DrawString("左手食指   F",title,brush,452,16);
            brush.Color=Gold;g.DrawString("J   右手食指",title,brush,676,16);
            brush.Color=Slate;g.DrawString("Ctrl + Alt + T     固定 / 收起",small,brush,999,17);
            int row=0;float start=0;
            Action<string,float,string> draw=delegate(string label,float n,string upper){
                var r=new RectangleF(Pad+start*Unit+3,55+row*Step+3,n*Unit-6,Step-6);
                start+=n;
                bool left=label=="F",right=label=="J",home=left||right,mod=label.Length>1;
                Color key=left?Mint:right?Gold:mod?Color.FromArgb(23,37,53):row==2?Color.FromArgb(41,60,79):Color.FromArgb(34,50,68);
                using(var shape=Round(r,8)){
                    brush.Color=key;g.FillPath(brush,shape);
                    edge.Color=home?key:Stroke;g.DrawPath(edge,shape);
                }
                brush.Color=home?Paper:mod?Color.FromArgb(185,205,221):Ink;
                if(upper.Length!=0){
                    g.DrawString(label,text,brush,new RectangleF(r.X+7,r.Y+4,r.Width*.55f,r.Height-4),align);
                    brush.Color=Slate;
                    g.DrawString(upper,small,brush,new RectangleF(r.Right-31,r.Top+1,28,27),align);
                }else g.DrawString(label,mod?mark:alpha,brush,r,align);
                if(home)g.FillRectangle(brush,r.X+r.Width*.5f-12,r.Bottom-8,24,3);
            };
            Action<string,int> letters=delegate(string s,int at){
                for(int j=0;j<s.Length;j++)draw(s[j].ToString(),1,j<at?"":rows[row][j].ToString());
            };
            letters("\u00601234567890-=",0);draw("Backspace",2,"");
            row++;start=0;draw("Tab",1.5f,"");letters("QWERTYUIOP[]",10);draw("\\",1.5f,"|");
            row++;start=0;draw("Caps",1.75f,"");letters("ASDFGHJKL;'",9);draw("Enter",2.25f,"");
            row++;start=0;draw("Shift",2.25f,"");letters("ZXCVBNM,./",7);draw("Shift",2.75f,"");
            row++;start=0;draw("Ctrl",1.25f,"");draw("Win",1.25f,"");draw("Alt",1.25f,"");draw("空 格",6.25f,"");
            draw("Alt",1.25f,"");draw("Win",1.25f,"");draw("Menu",1.25f,"");draw("Ctrl",1.25f,"");
        }
        return bmp;
    }
}
