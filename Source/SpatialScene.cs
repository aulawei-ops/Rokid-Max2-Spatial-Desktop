// Three desktop panels. Only geometry and the linked-size preference persist.
using System;
using System.IO;
using System.Drawing;
using System.Globalization;
using System.Text;

internal sealed class SpatialPanel {
    internal double azimuth,elevation,distance,width;
    internal Rectangle screen;
    internal string Serialize(){
        return String.Format(CultureInfo.InvariantCulture,"{0:0.00} {1:0.00} {2:0.00####} {3:0.00}",distance,width,azimuth,elevation);
    }
}
internal sealed class SpatialScene:ISpatialEditor {
    internal readonly SpatialPanel[] panels=new SpatialPanel[3];
    readonly Action recenter;
    readonly string folder;
    string file;
    internal bool AtDesk{get;private set;}
    internal bool Riverside{get;private set;}
    long saveAt;
    bool dirty;
    internal int revision;
    const double limit=130, gap=1.5, rad=Math.PI/180.0;
    // Extra separation deliberately requested by moving an outer panel.
    // Automatic separation is recalculated at each zoom level.
    readonly double[] extra=new double[3];
    readonly double[] aspect=new double[3];
    bool linked=true;
    int current=1;
    public int Current{
        get{return current;}
        set{if(value>=0 && value<panels.Length)current=value;}
    }
    public string SizeLabel(int index){
        if(index<0 || index>=panels.Length)return "";
        var p=panels[index];
        return String.Format(CultureInfo.InvariantCulture,"距 {0:0.00} 米   宽 {1:0.00} 米",p.distance,p.width);
    }
    internal SpatialScene(Display[] displays,Action center,string folder){
        this.folder=folder;file=Path.Combine(folder,"SpatialLayout.txt");recenter=center;Current=1;
        for(int i=0;i<3;i++){
            panels[i]=new SpatialPanel{screen=displays[i].Rect};
            aspect[i]=Ratio(displays[i].Rect.Size);
        }
        ReadLayout();
    }
    string DeskFile{get{return Riverside?"RiversideLayout.txt":"DeskLayout.txt";}}
    internal void UseRiverside(bool enabled){
        if(enabled==Riverside)return;
        Save(true);
        Riverside=enabled;
        if(AtDesk){
            file=Path.Combine(folder,DeskFile);
            ReadLayout();
        }
    }
    internal void SetDesk(bool desk,bool reset){
        if(AtDesk==desk&&!reset)return;
        Save(true);
        AtDesk=desk;Current=1;
        file=Path.Combine(folder,desk?DeskFile:"SpatialLayout.txt");
        if(desk && reset){Defaults();return;}
        ReadLayout();
    }
    internal void Defaults(){
        linked=true;
        if(!AtDesk){Preset(true);return;}
        for(int i=0;i<3;i++){
            var p=panels[i];
            p.distance=1.55;p.width=.55;p.elevation=p.azimuth=extra[i]=0;
        }
        Arrange(true);Modified();
    }
    void ReadLayout(){
        Defaults();dirty=false;
        try{
            if(!File.Exists(file))return;
            string[] lines=File.ReadAllLines(file);
            if(lines.Length!=4 && lines.Length!=5)return;
            // Parse panes separately: an in-progress load must not trigger linkage.
            for(int i=0;i<3;i++){
                string[] f=Fields(lines[i]);
                if(f.Length!=4)throw new FormatException();
                var p=panels[i];
                p.distance=Clamp(Read(f[0]),.6,5);
                p.width=Clamp(Read(f[1]),.12,3);
                p.azimuth=Clamp(Read(f[2]),-limit,limit);
                p.elevation=Clamp(Read(f[3]),-45,45);
            }
            string[] meta=Fields(lines[lines.Length-1]);
            bool legacy=lines.Length==4 && meta.Length==4 && meta[0]!="linked";
            if(!legacy){
                if(meta.Length!=4 || meta[0]!="linked" || (meta[1]!="0" && meta[1]!="1"))throw new FormatException();
                linked=meta[1]=="1";
                extra[0]=Clamp(Read(meta[2]),0,2*limit);
                extra[2]=Clamp(Read(meta[3]),0,2*limit);
            }else{
                // v3 has four numeric rows and no linkage bit. Convert known
                // factory sizes to the reading preset, retain custom layouts.
                foreach(string field in meta)Read(field);
                if(OldSize(panels[0]) && OldSize(panels[2]) &&
                   (OldSize(panels[1]) || panels[1].distance==.80)){
                    if(panels[1].distance!=.80)panels[1].width=1.05;
                    panels[1].distance=.80;
                }else{
                    linked=Array.TrueForAll(panels,p=>p.distance==panels[1].distance && p.width==panels[1].width);
                }
            }
            if(legacy || lines.Length==5)Modified();
            double left=panels[0].azimuth,right=panels[2].azimuth;
            if(linked)CopySize(1);
            Repair();
            if(legacy){
                // Preserve deliberate outer spacing if it is safe in the new layout.
                extra[0]=Math.Max(0,panels[0].azimuth-left);
                extra[2]=Math.Max(0,right-panels[2].azimuth);
                Arrange(true);
            }
        }catch(Exception){Defaults();dirty=false;}
    }
    static bool OldSize(SpatialPanel p){
        return (p.distance==1.80 && p.width==1.05) || (p.distance==2.45 && p.width==.55);
    }
    static string[] Fields(string s){return s.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);}
    static double Clamp(double x,double lo,double hi){return Math.Max(lo,Math.Min(hi,x));}
    static double Ratio(Size size){return size.Width>0 && size.Height>0?(double)size.Width/size.Height:16.0/9.0;}
    static double Read(string s){double v=Double.Parse(s,CultureInfo.InvariantCulture);if(Double.IsNaN(v)||Double.IsInfinity(v))throw new FormatException();return v;}
    void Modified(){dirty=true;saveAt=DateTime.UtcNow.Ticks+4500000;revision++;}
    public void Save(bool force){
        if(!dirty || (!force && DateTime.UtcNow.Ticks<saveAt))return;
        try{
            string[] lines=Array.ConvertAll(panels,p=>p.Serialize());
            Array.Resize(ref lines,4);
            lines[3]=String.Format(CultureInfo.InvariantCulture,"linked {0} {1:0.######} {2:0.######}",linked?1:0,extra[0],extra[2]);
            File.WriteAllLines(file,lines,Encoding.ASCII);dirty=false;
        }catch(IOException){saveAt=DateTime.UtcNow.AddSeconds(10).Ticks;}
        catch(UnauthorizedAccessException){dirty=false;}
    }
    public void Preset(bool wide){
        for(int i=0;i<3;i++){
            var p=panels[i];
            extra[i]=0;
            p.azimuth=0;
            p.elevation=0;
            p.distance=.8;p.width=wide?1.05:.18;
        }
        Arrange(true);
        Modified();
    }
    public void CenterView(){recenter();}
    void CopySize(int from){
        var p=panels[from];
        for(int i=0;i<3;i++){panels[i].distance=p.distance;panels[i].width=p.width;}
    }
    public bool Linked {
        get{return linked;}
        set{
            if(value==linked)return;
            linked=value;
            if(linked){
                CopySize(Current);
                Repair();
            }else Arrange(true);
            Modified();
        }
    }
    // The laptop and the two virtual displays have different aspect ratios.
    // Give linked frames equal bounds, but keep native content and pointer UVs.
    internal double FrameAspect(int i,double content){
        if(!linked || i<0 || i>=panels.Length)return content;
        for(int j=0;j<3;j++)content=Math.Min(content,Ratio(panels[j].screen.Size));
        return content;
    }
    // An elevated panel's near horizontal edge spans *more* longitude than
    // its centre line. Use the most extreme corner so unequal heights are safe.
    double Half(int i){
        var p=panels[i];
        double e=Math.Abs(p.elevation)*rad;
        double radius=p.distance*Math.Cos(e)-.5*p.width/FrameAspect(i,aspect[i])*Math.Sin(e);
        return Math.Atan2(.5*p.width,radius)/rad;
    }
    bool Spacing(out double left,out double right,out double maxSpan){
        double a=Half(0),b=Half(1),c=Half(2);
        // The compact 0.18/0.80 preset fits at exactly 14 degrees.
        bool overview=true;
        for(int i=0;i<3;i++){
            var p=panels[i];
            if(p.width!=.18 || p.distance!=.8 || p.elevation!=0)overview=false;
        }
        left=overview?14:a+b+gap;right=overview?14:b+c+gap;
        maxSpan=360-a-c-gap;
        return Math.Max(a,Math.Max(b,c))<89;
    }
    bool Arrange(bool apply){
        var middle=panels[1];
        double left,right,maxSpan;
        if(!Spacing(out left,out right,out maxSpan))return false;
        double start=middle.azimuth-left,end=middle.azimuth+right;
        // Also keep the back edges apart when panels extend behind the viewer.
        double remaining=maxSpan-(end-start);
        if(start < -limit-1e-8 || end>limit+1e-8 || remaining < -1e-8)return false;
        if(!apply)return true;
        double l=Math.Min(extra[0],Math.Max(0,start+limit));
        double r=Math.Min(extra[2],Math.Max(0,limit-end));
        if(l+r>0 && l+r>remaining){
            double k=Math.Max(0,remaining)/(l+r);
            l*=k;r*=k;
        }
        panels[0].azimuth=Math.Max(-limit,start-l);
        panels[2].azimuth=Math.Min(limit,end+r);
        return true;
    }
    bool DragFits(out double left,out double right,out double maxSpan){
        // A centre rounded outside the legal interval would force Repair to shrink
        // the screens on the next launch. Reserve a representable point inside it.
        return Spacing(out left,out right,out maxSpan) && left+right<=maxSpan &&
            Math.Ceiling((-limit+left)*1e6)<=Math.Floor((limit-right)*1e6);
    }
    internal void Place(int index,double azimuth,double elevation){
        if(index<0 || index>=panels.Length || Double.IsNaN(azimuth) || Double.IsInfinity(azimuth)
           || Double.IsNaN(elevation) || Double.IsInfinity(elevation))return;
        var p=panels[index];
        double old=p.elevation,left,right,maxSpan;
        double l=panels[0].azimuth,c=panels[1].azimuth,r=panels[2].azimuth;
        p.elevation=Math.Round(Clamp(elevation,-45,45),2);
        if(!DragFits(out left,out right,out maxSpan)){
            // At steep elevations keep all sizes and the other two heights fixed.
            int sign=Math.Sign(p.elevation),lo=0,hi=(int)Math.Round(Math.Abs(p.elevation)*100);
            while(lo<hi){
                int mid=(lo+hi+1)/2;
                p.elevation=sign*mid/100.0;
                if(DragFits(out left,out right,out maxSpan))lo=mid;else hi=mid-1;
            }
            p.elevation=sign*lo/100.0;
            if(!DragFits(out left,out right,out maxSpan)){p.elevation=old;return;}
        }
        // Fix the dragged centre first. A neighbour stays put until a front or
        // wraparound edge reaches it, then moves only to the nearest legal angle.
        if(index==0){
            l=Clamp(azimuth,-limit,limit-left-right);
            c=Clamp(c,l+left,Math.Min(limit,l+maxSpan)-right);
        }else if(index==2){
            r=Clamp(azimuth,-limit+left+right,limit);
            c=Clamp(c,Math.Max(-limit,r-maxSpan)+left,r-right);
        }else c=Clamp(azimuth,-limit+left,limit-right);
        if(Math.Round(c,6)<-limit+left)c=Math.Ceiling((-limit+left)*1e6)/1e6;
        if(Math.Round(c,6)>limit-right)c=Math.Floor((limit-right)*1e6)/1e6;
        panels[1].azimuth=c;
        double spare=maxSpan-left-right;
        extra[0]=Clamp(c-left-l,0,spare);
        extra[2]=Clamp(r-c-right,0,spare);
        if(index==0)extra[2]=Math.Min(extra[2],spare-extra[0]);
        if(index==2)extra[0]=Math.Min(extra[0],spare-extra[2]);
        Arrange(true);
        Modified();
    }
    // An extremely tall desktop can cross the pole when elevated. Only lower
    // the affected panel(s), keeping other elevations and sizes intact.
    bool TryLower(int mask){
        for(int i=0;i<3;i++){
            if((mask & (1<<i))==0)continue;
            var p=panels[i];
            if(p.elevation==0)continue;
            double sign=Math.Sign(p.elevation);
            int n=(int)Math.Ceiling(Math.Abs(p.elevation));
            while(n>0){
                p.elevation=sign*--n;
                if(Arrange(true))return true;
            }
        }
        return false;
    }
    // A linked size may exceed the available angular range. Keep the existing
    // elevations and centre and solve for the largest fitting width first.
    void Repair(int changedSources=0){
        if(Arrange(true) || TryLower(changedSources))return;
        double[] original={panels[0].width,panels[1].width,panels[2].width};
        for(int i=0;i<3;i++)panels[i].width=.12;
        if(!Arrange(false) && !TryLower(7)){
            // If even the minimum width no longer fits after relinking at a
            // much shorter distance, nudge the anchor only as far as necessary.
            double b=Half(1);
            panels[1].azimuth=Clamp(panels[1].azimuth,-limit+Half(0)+b+gap,limit-Half(2)-b-gap);
        }
        int lo=0,hi=10000;
        while(lo<hi){
            int mid=(lo+hi+1)/2;
            for(int i=0;i<3;i++)panels[i].width=Math.Round(.12+(original[i]-.12)*mid/10000,2);
            if(Arrange(false))lo=mid;else hi=mid-1;
        }
        for(int i=0;i<3;i++)panels[i].width=Math.Round(.12+(original[i]-.12)*lo/10000,2);
        Arrange(true);
    }
    internal void UpdateAspects(){
        int changed=0;
        for(int i=0;i<3;i++){
            double next=Ratio(panels[i].screen.Size);
            if(aspect[i]!=next){aspect[i]=next;changed|=1<<i;}
        }
        if(changed!=0){Repair(linked?7:changed);Modified();}
    }
    // Property edits are monotone from the current feasible geometry. Clamp
    // only the edited quantity, at the precision displayed by the controls.
    void Edit(double old,double target,int scale,Action<double> assign){
        if(Double.IsNaN(target) || old==target)return;
        assign(target);
        if(!Arrange(true)){
            assign(old);
            int dir=Math.Sign(target-old),lo=0,hi=(int)Math.Floor(Math.Abs(target-old)*scale+1e-8);
            while(lo<hi){
                int mid=(lo+hi+1)/2;
                assign(old+dir*mid/(double)scale);
                if(Arrange(false))lo=mid;else hi=mid-1;
            }
            assign(old+dir*lo/(double)scale);
            Arrange(true);
        }
        Modified();
    }
    public double Distance{
        get{return panels[Current].distance;}
        set{Edit(Distance,Math.Round(Clamp(value,.6,5),2),100,delegate(double v){
            panels[Current].distance=v;
            if(linked)CopySize(Current);
        });}
    }
    public double PanelWidth{
        get{return panels[Current].width;}
        set{Edit(PanelWidth,Math.Round(Clamp(value,.12,3),2),100,delegate(double v){
            panels[Current].width=v;
            if(linked)CopySize(Current);
        });}
    }
    public double Azimuth{
        get{return panels[Current].azimuth;}
        set{
            if(Double.IsNaN(value))return;
            double target=Clamp(value,-limit,limit);
            if(Current==0 || Current==2){
                int i=Current;
                extra[i]=0;
                Arrange(true);
                extra[i]=Math.Max(0,(target-panels[i].azimuth)*(i-1));
                Arrange(true);
                Modified();
            }else Edit(Azimuth,target,1,v=>panels[Current].azimuth=v);
        }
    }
    public double Elevation{
        get{return panels[Current].elevation;}
        set{Edit(Elevation,Clamp(value,-45,45),1,v=>panels[Current].elevation=v);}
    }
    internal int UnderPointer(Point pt){
        for(int i=0;i<3;i++)if(panels[i].screen.Contains(pt))return i;
        return Current;
    }
}
