// View-space controls, key map and workspace background. Never samples an application window.
// The control image comes from our own form's paint code. Windows retains all input handling.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

internal sealed class ViewExtras : IDisposable {
    readonly string file;
    readonly bool[] enabled={true,true,false,false};
    Bitmap keys,console,raw;
    readonly BackgroundLibrary library;
    public Bitmap Panorama{get{return enabled[1]?library.Panorama:null;}}
    public string BackgroundTitle{get{return library.Label;}}
    public int Riverside{get{return library.Riverside;}}
    public int BackgroundVersion{get;private set;}
    public bool Picking;
    public void SetBackground(string source){
        if(String.IsNullOrEmpty(source))library.Reset();else library.Import(source);
        ChangedRoom();
    }
    public void SelectRiverside(bool lounge){
        library.SelectRiverside(lounge);
        ChangedRoom();
    }
    void ChangedRoom(){
        BackgroundVersion++;
        if(!enabled[1])Toggle(21);
        dirty=true;
    }
    Form controls;
    Rectangle window,client;
    bool lowered,dirty,keysOnTop;
    long refresh,entered=-1;
    int revision;
    public Rectangle ConsoleBox {get;private set;}
    public Rectangle KeyBox {get;private set;}
    public int Revision{get{return revision;}}
    public bool Laser{get{return enabled[0];}}
    public Bitmap Desk{get{return enabled[1]?library.Picture:null;}}
    public Bitmap Map{get{return KeyBox.IsEmpty?null:keys;}}
    public Bitmap Panel{get{return ConsoleBox.IsEmpty?null:console;}}
    public bool AutoLowered{get{return lowered;}}
    public bool Get(int code){return code>=20&&code<=23&&enabled[code-20];}
    public ViewExtras(string folder){
        library=new BackgroundLibrary(folder);
        file=Path.Combine(folder,"ViewOptions.txt");
        try{
            if(File.Exists(file)){
                string s=File.ReadAllText(file).Trim();
                if(s.Length==4 && s.Trim('0','1').Length==0)for(int i=0;i<4;i++)enabled[i]=s[i]=='1';
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public void Toggle(int code){
        if(code<20||code>23)return;
        enabled[code-20]=!enabled[code-20];
        if(code==23){lowered=false;entered=-1;}
        if(code==22)keysOnTop=false;
        try{File.WriteAllText(file,String.Concat(Array.ConvertAll(enabled,x=>x?"1":"0")));}
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void Changed(object sender,EventArgs e){dirty=true;}
    void Observe(Control c){
        c.Invalidated+=delegate{dirty=true;};
        c.TextChanged+=Changed;c.VisibleChanged+=Changed;
        c.GotFocus+=Changed;c.LostFocus+=Changed;
        foreach(Control child in c.Controls)Observe(child);
    }
    public void Attach(Form form){
        controls=form;dirty=true;refresh=0;
        Observe(form);
        form.FormClosed+=delegate{if(controls==form){controls=null;ConsoleBox=Rectangle.Empty;ReleaseConsole();}};
    }
    void ReleaseConsole(){
        if(raw!=null){raw.Dispose();raw=null;}
        if(console!=null){console.Dispose();console=null;}
    }
    static Rectangle Fit(Size source,int maxWidth,int maxHeight,int cx,int cy){
        double k=Math.Min(maxWidth/(double)source.Width,maxHeight/(double)source.Height);
        int w=Math.Max(1,(int)Math.Round(k*source.Width)),h=Math.Max(1,(int)Math.Round(k*source.Height));
        return new Rectangle(cx-w/2,cy-h/2,w,h);
    }
    public void Tilt(double pitch,bool online,long now){
        // Delay and different in/out thresholds avoid repeatedly covering the desktop while typing.
        if(!enabled[3]||!online){lowered=false;entered=-1;return;}
        if(pitch>=-10){lowered=false;entered=-1;}
        else if(!lowered && pitch<=-19){
            if(entered<0)entered=now;
            if(now-entered>=180)lowered=true;
        }else if(!lowered)entered=-1;
    }
    public void Update(Size output,long now,double pitch,bool online){
        Tilt(pitch,online,now);
        KeyBox=ConsoleBox=Rectangle.Empty;
        if(Picking)return;
        int w=output.Width,h=output.Height;
        var f=controls;
        if(f!=null&&!f.IsDisposed&&f.Visible&&f.IsHandleCreated&&ControlCapture.Excluded){
            Rectangle src=f.RectangleToScreen(f.ClientRectangle);
            if(src.Width>0 && src.Height>0){
                Rectangle dest=Fit(src.Size,(int)(w*.80),(int)(h*.865),w/2,h/2);
                bool resized=console==null||src!=client||window!=f.Bounds||console.Size!=dest.Size;
                window=f.Bounds;client=src;
                if(resized || (dirty && now>=refresh)){
                    PaintConsole(f,dest);
                    refresh=now+35;
                }
                if(console!=null)ConsoleBox=dest;
            }
        }
        if(!ConsoleBox.IsEmpty||!(enabled[2]||lowered))return;
        if(keys==null)keys=KeyMap.Render();
        var kb=Fit(keys.Size,(int)(w*.79),(int)(h*.34),w/2,h/2);
        kb.Y=keysOnTop?18:h-kb.Height-18;
        KeyBox=kb;
    }
    // Keep the reference out of the cursor's way without altering the caret,
    // layout or focus. A wide dead zone separates the two positions.
    public void AvoidPointer(Size view,PointF p){
        var box=KeyBox;
        if(box.IsEmpty || !box.Contains(Point.Round(p)))return;
        keysOnTop=!keysOnTop;
        box.Y=keysOnTop?18:view.Height-box.Height-18;
        KeyBox=box;
    }
    void PaintConsole(Form f,Rectangle dest){
        if(raw==null||raw.Size!=window.Size){
            if(raw!=null)raw.Dispose();
            raw=new Bitmap(window.Width,window.Height,PixelFormat.Format32bppRgb);
        }
        if(console==null||console.Size!=dest.Size){
            if(console!=null)console.Dispose();
            console=new Bitmap(dest.Width,dest.Height,PixelFormat.Format32bppArgb);
        }
        dirty=false;
        f.DrawToBitmap(raw,new Rectangle(Point.Empty,window.Size));
        var crop=new Rectangle(client.X-window.X,client.Y-window.Y,client.Width,client.Height);
        using(var g=Graphics.FromImage(console)){
            g.InterpolationMode=InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(raw,new Rectangle(Point.Empty,console.Size),crop,GraphicsUnit.Pixel);
            using(var pen=new Pen(Color.FromArgb(89,179,180),2))g.DrawRectangle(pen,1,1,dest.Width-2,dest.Height-2);
        }
        revision++;
    }
    public bool PanelPoint(Point physical,out Point point){
        point=Point.Empty;
        if(ConsoleBox.IsEmpty || !client.Contains(physical) || !ControlCapture.OverControls(physical))return false;
        point=ViewLayout.Map(physical,client,ConsoleBox);
        return true;
    }
    public void Dispose(){
        controls=null;
        ReleaseConsole();
        library.Dispose();
        if(keys!=null)keys.Dispose();
        keys=null;
    }
}
