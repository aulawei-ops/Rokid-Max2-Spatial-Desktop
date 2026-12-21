// Max 2 multi-display companion, Boost Software License 1.0 (LICENSE.txt).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Linq;
using System.Threading;

internal class Display {
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct DD {
        public int size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string description;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string key;
        public static DD New(){return new DD{size=Marshal.SizeOf(typeof(DD))};}
    }
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint count,out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags,ref uint count,[Out] byte[] paths,ref uint modes,[Out] byte[] data,IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo([In,Out]byte[] data);
    [DllImport("user32.dll")] static extern int SetDisplayConfig(uint count,byte[] paths,uint modes,byte[] data,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string name,int i,ref DD d,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string name,int i,byte[] dm);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string name,byte[] mode,IntPtr window,uint flags,IntPtr param);
    public string Name,Type,ID;
    public Rectangle Rect;
    public bool Primary,Live;
    public int Hz;
    public bool Rokid {get{return ID.Contains(@"MONITOR\LBT4754\");}}
    public bool Virtual {get{return Type=="Virtual Display Driver" && (ID.Contains(@"MONITOR\MTT1337\") || (!Live && ID.Length==0));}}
    public override string ToString(){return Name+" "+Type+" "+(Rokid?"Rokid Max 2":Virtual?"VDD":Primary?"primary":"other")+" "+Rect+" "+Hz+"Hz "+(Live?"on":"off");}
    static byte[] DM(){var b=new byte[220]; b[68]=220;return b;}
    static int Get(byte[] b,int p){return BitConverter.ToInt32(b,p);}
    static void Put(byte[] b,int p,int v){BitConverter.GetBytes(v).CopyTo(b,p);}
    static List<byte[]> ConnectedPaths(out byte[] modes,out uint m){
        uint n;
        if(GetDisplayConfigBufferSizes(1,out n,out m)!=0)throw new Exception("无法读取显示配置。");
        var raw=new byte[n*72];modes=new byte[m*64];
        if(QueryDisplayConfig(1,ref n,raw,ref m,modes,IntPtr.Zero)!=0)throw new Exception("显示配置正在变化，请稍后重试。");
        var paths=new List<byte[]>();
        for(int i=0;i<n;i++){
            if(Get(raw,i*72+60)==0 && (Get(raw,i*72+68)&1)==0)continue;
            byte[] p=new byte[72];Buffer.BlockCopy(raw,i*72,p,0,72);
            paths.Add(p);
        }
        return paths;
    }
    static string TargetName(byte[] p){
        var t=new byte[420];Put(t,0,2);Put(t,4,420);Buffer.BlockCopy(p,20,t,8,12);
        return DisplayConfigGetDeviceInfo(t)==0?System.Text.Encoding.Unicode.GetString(t,164,256).TrimEnd('\0'):"";
    }
    static void EnableVirtual(){
        byte[] modes;uint m;
        var active=new List<byte[]>();var candidates=new List<byte[]>();
        foreach(var p in ConnectedPaths(out modes,out m)){
            if((Get(p,68)&1)!=0){active.Add(p);continue;}
            var path=TargetName(p);
            if(path.StartsWith(@"\\?\DISPLAY#MTT1337#",StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith(@"\\?\DISPLAY#LBT4754#",StringComparison.OrdinalIgnoreCase))candidates.Add(p);
        }
        foreach(var p in candidates){
            if(active.Any(a=> (BitConverter.ToInt64(p,20)==BitConverter.ToInt64(a,20) && Get(p,28)==Get(a,28)) ||
                (BitConverter.ToInt64(p,0)==BitConverter.ToInt64(a,0) && Get(p,8)==Get(a,8)))) continue;
            Put(p,12,-1); Put(p,32,-1); Put(p,68,1);
            active.Add(p);
        }
        if(active.Count!=4)throw new Exception("请接好 Max 2，并确认两块虚拟屏可用。");
        byte[] config=active.SelectMany(a=>a).ToArray();
        int rc=SetDisplayConfig((uint)active.Count,config,m,modes,0x460);
        if(rc==0)rc=SetDisplayConfig((uint)active.Count,config,m,modes,0x6a0);
        if(rc!=0)throw new Exception("Windows 无法恢复两块虚拟屏，错误码 "+rc);
    }
    // GDI can report a single primary named after the glasses when Windows has cloned
    // every output. Distinguish that case from a user who chose the glasses as primary.
    internal sealed class CloneLayout {
        internal readonly byte[] Active,Modes;
        internal readonly uint ModeCount;
        internal readonly string Devices;
        internal readonly bool SharedSource;
        internal readonly Size CloneSize;
        const string Laptop=@"\\?\DISPLAY#LEN8A10#", Glasses=@"\\?\DISPLAY#LBT4754#", Vdd=@"\\?\DISPLAY#MTT1337#";
        static string Target(byte[] path){return BitConverter.ToString(path,20,12);}
        internal CloneLayout(List<byte[]> paths,byte[] modes,uint count,Func<byte[],string> name){
            Modes=modes;ModeCount=count;
            var active=paths.Where(p=>(Get(p,68)&1)!=0).ToList();
            Active=active.SelectMany(p=>p).ToArray();
            // Both source and target IDs are local to their adapter LUID.
            SharedSource=active.Select(p=>BitConverter.ToString(p,0,12)).Distinct().Count()<active.Count;
            if(paths.Any(p=>Get(p,60)==0))return;
            var targets=paths.GroupBy(Target).ToDictionary(t=>t.Key,t=>name(t.First()).ToUpperInvariant());
            if(targets.Count!=4 || targets.Values.Count(s=>s.StartsWith(Laptop,StringComparison.Ordinal))!=1
               || targets.Values.Count(s=>s.StartsWith(Glasses,StringComparison.Ordinal))!=1
               || targets.Values.Count(s=>s.StartsWith(Vdd,StringComparison.Ordinal))!=2)return;
            Devices=String.Join("|",targets.OrderBy(t=>t.Key).Select(t=>t.Key+"="+t.Value));
            if((active.Count!=2 && active.Count!=4) || active.Select(Target).Distinct().Count()!=active.Count
               || !active.Any(p=>targets[Target(p)].StartsWith(Laptop,StringComparison.Ordinal) && Get(p,36)==Int32.MinValue)
               || !active.Any(p=>targets[Target(p)].StartsWith(Glasses,StringComparison.Ordinal))
               || active.Select(p=>BitConverter.ToString(p,0,16)).Distinct().Count()!=1)return;
            int index=Get(Active,12);
            if(index<0 || index>=count || index>=modes.Length/64)return;
            int k=index*64;
            if(Get(modes,k)!=1 || Get(modes,k+4)!=Get(Active,8) || BitConverter.ToInt64(modes,k+8)!=BitConverter.ToInt64(Active,0)
               || Get(modes,k+28)!=0 || Get(modes,k+32)!=0)return;
            CloneSize=new Size(Get(modes,k+16),Get(modes,k+20));
        }
        internal static CloneLayout Read(){
            byte[] modes;uint count;
            var paths=ConnectedPaths(out modes,out count);
            return new CloneLayout(paths,modes,count,TargetName);
        }
    }
    internal static List<Display> RecoverClone(bool disable,List<Display> all,Func<CloneLayout> inspect,
            Func<uint,byte[],uint,byte[],uint,int> configure,Func<List<Display>> enumerate,Action<int> wait){
        const string laptop=@"MONITOR\LEN8A10\";
        if(disable || all.Count(d=>d.Live)!=1 || all.Count(d=>d.Virtual)!=2)return all;
        var primary=all.FirstOrDefault(d=>d.Live && d.Primary && !d.Virtual);
        if(primary==null || !(primary.Rokid || primary.ID.Contains(laptop)))return all;
        var before=inspect();
        if(!before.SharedSource)return all;
        const string changed="显示器连接或布局发生变化，已停止自动扩展。";
        if(before.Devices==null || primary.Rect.Width<=0 || primary.Rect.Height<=0 || before.CloneSize!=primary.Rect.Size)
            throw new Exception(changed);
        const uint extend=4, validate=0x40, apply=0x80, supplied=0x20;
        int rc=configure(0,null,0,null,validate|extend);
        if(rc==0){
            // Recheck after validation. Never extend if a dock or another monitor appeared.
            var next=inspect();
            if(next.Devices!=before.Devices || next.CloneSize!=before.CloneSize || !next.Active.SequenceEqual(before.Active))
                throw new Exception(changed);
            rc=configure(0,null,0,null,apply|extend);
        }
        if(rc!=0)throw new Exception("Windows 无法从复制切换为扩展显示，错误码 "+rc);
        bool ready=false;
        for(int i=0;i<16;i++){
            wait(250);all=enumerate();
            ready=all.Any(d=>d.Live && d.Primary && d.ID.Contains(laptop) && !d.Rokid && d.Rect==primary.Rect)
               && all.Any(d=>d.Live && !d.Primary && d.Rokid);
            if(ready)break;
        }
        var after=inspect();
        if(after.Devices!=before.Devices)throw new Exception(changed);
        if(!after.SharedSource && ready)return all;
        // EXTEND recalls a saved topology. If it changed the laptop mode, restore the
        // captured paths and modes without allowing Windows to substitute another mode.
        uint n=(uint)(before.Active.Length/72);
        rc=configure(n,before.Active,before.ModeCount,before.Modes,validate|supplied);
        if(rc==0){
            var next=inspect();
            if(next.Devices!=after.Devices || !next.Active.SequenceEqual(after.Active)
               || next.ModeCount!=after.ModeCount || !next.Modes.Take((int)next.ModeCount*64).SequenceEqual(after.Modes.Take((int)after.ModeCount*64)))
                throw new Exception(changed);
            rc=configure(n,before.Active,before.ModeCount,before.Modes,apply|supplied|0x200);
        }
        if(rc!=0)throw new Exception("无法恢复原显示布局，请检查 Windows 显示设置，错误码 "+rc);
        throw new Exception("扩展后主屏或分辨率不符合预期，已恢复原显示布局。");
    }
    public static List<Display> All(){
        var list=new List<Display>();
        for(int i=0;i<64;i++){
            var a=DD.New();
            if(!EnumDisplayDevices(null,i,ref a,0))break;
            var d=new Display{Name=a.name,Type=a.description,Primary=(a.flags&4)!=0,Live=(a.flags&1)!=0,ID=""};
            for(int j=0;j<16;j++){
                var m=DD.New();
                if(!EnumDisplayDevices(a.name,j,ref m,0))break;
                if((m.flags&1)!=0 || !d.Live) d.ID+=m.id.ToUpperInvariant()+" ";
            }
            if(!d.Live && !d.Virtual) continue;
            var dm=DM();
            if(d.Live && EnumDisplaySettings(d.Name,-1,dm)){
                d.Rect=new Rectangle(Get(dm,76),Get(dm,80),Get(dm,172),Get(dm,176));
                d.Hz=Get(dm,184);
            }
            list.Add(d);
        }
        return list;
    }
    int Place(Rectangle r,uint flags) {
        byte[] dm=DM();
        int fields=0x20;
        Put(dm,76,r.X);Put(dm,80,r.Y);
        if(r.Size!=Rect.Size || !Live){
            fields|=0x180000;
            Put(dm,172,r.Width); Put(dm,176,r.Height);
            if(r.Width>0){fields|=0x400000;Put(dm,184,60);}
        }
        Put(dm,72,fields);
        return ChangeDisplaySettingsEx(Name,dm,IntPtr.Zero,flags,IntPtr.Zero);
    }
    public static void Arrange(bool disable) {
        var all=RecoverClone(disable,All(),CloneLayout.Read,SetDisplayConfig,All,Thread.Sleep);
        var main=all.SingleOrDefault(d=>d.Primary);
        var glasses=all.SingleOrDefault(d=>d.Rokid && d.Live);
        var v=all.Where(d=>d.Virtual).OrderBy(d=>d.Name).ToList();
        if(main==null || main.Rokid || main.Virtual || all.Any(x=>x.Live && !x.Primary && !x.Virtual && !x.Rokid))
            throw new Exception("当前主屏或外接屏布局有变化，已保留原布局。");
        if(!disable && v.Count!=2)throw new Exception("请确认已安装两块虚拟屏。");
        if(!disable && (glasses==null || v.Any(x=>!x.Live))){
            // Windows must allocate display paths before GDI can position an inactive IddCx output.
            EnableVirtual();
            for(int n=0;n<16;n++){
                Thread.Sleep(300);
                all=All();
                if(all.Count(d=>d.Virtual && d.Live)==2)break;
            }
            main=all.SingleOrDefault(d=>d.Primary);
            glasses=all.SingleOrDefault(d=>d.Rokid && d.Live);
            v=all.Where(d=>d.Virtual && d.Live).OrderBy(d=>d.Name).ToList();
            if(main==null || main.Virtual || main.Rokid || glasses==null || v.Count!=2 || all.Count(d=>d.Live)!=4)
                throw new Exception("扩展后未检测到预期的四个显示区域，请检查 Windows 显示设置。");
        }
        var plan=new Dictionary<Display,Rectangle>();
        if(disable){
            foreach(var d in v.Where(d=>d.Live))plan[d]=Rectangle.Empty;
            if(glasses!=null)plan[glasses]=new Rectangle(main.Rect.Right,main.Rect.Top,glasses.Rect.Width,glasses.Rect.Height);
        }else{
            int y=main.Rect.Top+(main.Rect.Height-1080)/2;
            plan[v[0]]=new Rectangle(main.Rect.Left-1920,y,1920,1080);
            plan[v[1]]=new Rectangle(main.Rect.Right,y,1920,1080);
            // The optical output touches the top of the right monitor at its far edge.
            plan[glasses]=new Rectangle(main.Rect.Right+1920-96,y-glasses.Rect.Height,glasses.Rect.Width,glasses.Rect.Height);
        }
        var changes=plan.Where(k=>k.Key.Rect!=k.Value).ToList();
        if(changes.Count==0)return;
        foreach(var kv in changes){
            int test=kv.Key.Place(kv.Value,2);
            if(test!=0)throw new Exception("显示模式测试失败 "+kv.Key.Name+" "+test);
        }
        try{
            foreach(var kv in changes){
                int code=kv.Key.Place(kv.Value,0x10000001);
                if(code!=0) throw new Exception("设置显示位置失败 "+kv.Key.Name+" "+code);
            }
            int apply=ChangeDisplaySettingsEx(null,null,IntPtr.Zero,0,IntPtr.Zero);
            if(apply!=0)throw new Exception("应用布局失败 "+apply);
        }catch{
            foreach(var kv in changes)kv.Key.Place(kv.Key.Rect,0x10000001);
            ChangeDisplaySettingsEx(null,null,IntPtr.Zero,0,IntPtr.Zero);
            throw;
        }
        Thread.Sleep(1000);
    }
}
