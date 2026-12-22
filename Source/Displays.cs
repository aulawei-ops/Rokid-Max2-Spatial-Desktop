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
    static Size PreferredMode(byte[] panel){
        // DISPLAYCONFIG_TARGET_PREFERRED_MODE, type 3, key = target LUID and ID.
        var t=new byte[80];Put(t,0,3);Put(t,4,t.Length);Buffer.BlockCopy(panel,20,t,8,12);
        if(DisplayConfigGetDeviceInfo(t)!=0 || Get(t,20)<=0 || Get(t,24)<=0)return Size.Empty;
        return new Size(Get(t,20),Get(t,24));
    }
    // A path is a possible (adapter, source) -> (adapter, target) pair. QDC_ALL_PATHS
    // can return several choices per target, including disconnected GDI adapters.
    internal sealed class SetupInfo {
        internal int Physical,Glasses,Virtual;
        internal bool SafePrimary,Cloned,Unsupported;
    }
    internal static SetupInfo InspectSetup(){return Layout.Read().Review(All());}
    static string Source(byte[] p){return BitConverter.ToString(p,0,12);}
    static string Target(byte[] p){return BitConverter.ToString(p,20,12);}
    static bool On(byte[] p){return (Get(p,68)&1)!=0;}
    static bool Panel(int tech){return tech==Int32.MinValue || tech==6 || tech==11 || tech==13;}
    internal sealed class Layout {
        internal readonly byte[] Active,Modes;
        internal readonly uint ModeCount;
        internal readonly string Devices;
        internal readonly int ActiveCount;
        readonly List<byte[]> paths;
        readonly SetupInfo state=new SetupInfo();
        readonly Size physicalSize,clonePreferred;
        readonly string monitor;
        readonly bool glassesAlias;
        internal Layout(List<byte[]> paths,byte[] modes,uint count,Func<byte[],string> name,Func<byte[],Size> preferred=null){
            this.paths=paths;Modes=modes;ModeCount=count;
            var active=paths.Where(On).ToList();
            Active=active.SelectMany(p=>p).ToArray();ActiveCount=active.Count;
            state.Cloned=active.Select(Source).Distinct().Count()<active.Count;
            state.Unsupported=paths.Any(p=>Get(p,60)==0) || active.Select(Target).Distinct().Count()!=active.Count;
            var names=new SortedDictionary<string,string>();
            string physical=null,glasses=null;
            foreach(var group in paths.GroupBy(Target)){
                var p=group.First();
                string path=(name(p)??"").ToUpperInvariant();
                names[group.Key]=path;
                string[] parts=path.Split('#');
                if(parts.Length<3 || parts[0]!=@"\\?\DISPLAY" || parts[1].Length!=7 || parts[2].Length==0 ||
                   !parts[1].Take(3).All(c=>c>='A' && c<='Z') || !parts[1].Skip(3).All(Uri.IsHexDigit)){
                    state.Unsupported=true;continue;
                }
                if(parts[1]=="LBT4754"){state.Glasses++;glasses=group.Key;}
                else if(parts[1]=="MTT1337")state.Virtual++;
                else{
                    state.Physical++;physical=group.Key;
                    monitor=@"MONITOR\"+parts[1]+@"\";
                    // Don't treat an indirect display or a custom MTT EDID as a laptop.
                    int tech=Get(p,36);
                    if(parts[1].StartsWith("MTT",StringComparison.Ordinal) ||
                       (!Panel(tech) && (tech<0 || tech>14)))state.Unsupported=true;
                }
            }
            Devices=String.Join("|",names.Select(kv=>kv.Key+"="+kv.Value));
            if(state.Physical!=1)return;
            var main=active.FirstOrDefault(p=>Target(p)==physical);
            if(main==null)return;
            // In a clone Windows can expose only the glasses to GDI. Trust the
            // underlying panel only when it is part of that same primary source.
            var same=active.Where(p=>Source(p)==Source(main)).ToList();
            if(same.Count>1 && (!Panel(Get(main,36)) || same.Any(p=>Get(p,12)!=Get(main,12))))return;
            glassesAlias=same.Any(p=>Target(p)==glasses);
            int index=Get(main,12);
            if(index<0 || index>=count || index>=modes.Length/64)return;
            int k=index*64;
            if(Get(modes,k)!=1 || Get(modes,k+4)!=Get(main,8) || BitConverter.ToInt64(modes,k+8)!=BitConverter.ToInt64(main,0)
               || Get(modes,k+28)!=0 || Get(modes,k+32)!=0)return;
            physicalSize=new Size(Get(modes,k+16),Get(modes,k+20));
            // Windows EXTEND may restore the panel's native resolution after a
            // lower-resolution clone. Never infer the native mode from size alone.
            if(same.Count>1 && preferred!=null)clonePreferred=preferred(main);
        }
        internal bool PreservesPrimary(Rectangle rect){
            return rect.Location==Point.Empty && (rect.Size==physicalSize ||
                (clonePreferred.Width>0 && clonePreferred.Height>0 && rect.Size==clonePreferred));
        }
        internal SetupInfo Review(List<Display> all){
            var live=all.Where(d=>d.Live).ToList();
            var primary=live.FirstOrDefault(d=>d.Primary);
            bool safe=primary!=null && live.Count(d=>d.Primary)==1 && !primary.Virtual &&
                physicalSize.Width>0 && physicalSize.Height>0 && primary.Rect==new Rectangle(Point.Empty,physicalSize) &&
                (primary.Rokid ? glassesAlias : primary.ID.Contains(monitor));
            bool unknown=state.Unsupported || live.Any(d=>d.Type=="Virtual Display Driver" && !d.Virtual) ||
                live.Any(d=>!d.Primary && !d.Rokid && !d.Virtual) ||
                live.Count(d=>d.Rokid)>state.Glasses || live.Count(d=>d.Virtual)>state.Virtual;
            return new SetupInfo{Physical=state.Physical,Glasses=state.Glasses,Virtual=state.Virtual,
                Cloned=state.Cloned,SafePrimary=safe && !unknown,Unsupported=unknown};
        }
        internal static Layout Read(){
            byte[] modes;uint count;
            var paths=ConnectedPaths(out modes,out count);
            return new Layout(paths,modes,count,TargetName,PreferredMode);
        }
        internal bool Unchanged(Layout next){
            return Devices==next.Devices && !next.state.Unsupported && clonePreferred==next.clonePreferred && Active.SequenceEqual(next.Active)
                && ModeCount==next.ModeCount && Modes.Take((int)ModeCount*64).SequenceEqual(next.Modes.Take((int)ModeCount*64));
        }
        // Keep every live source. A greedy choice can steal the only viable source
        // of another disabled target. There are never more than four targets here.
        internal byte[] WithInactive(){
            var chosen=paths.Where(On).ToList();
            var missing=paths.GroupBy(Target).Where(g=>!g.Any(On)).ToList();
            if(state.Cloned || chosen.Count+missing.Count!=4 || !Allocate(chosen,missing,0))
                throw new Exception("Windows 无法为四块屏幕分配独立输出，请按 Win + P 选择「扩展」后重试。");
            return chosen.SelectMany(p=>p).ToArray();
        }
        static bool Allocate(List<byte[]> chosen,List<IGrouping<string,byte[]>> missing,int n){
            if(n==missing.Count)return true;
            foreach(var candidate in missing[n]){
                if(chosen.Any(p=>Source(p)==Source(candidate)))continue;
                var path=(byte[])candidate.Clone();
                Put(path,12,-1);Put(path,32,-1);Put(path,68,1);
                chosen.Add(path);
                if(Allocate(chosen,missing,n+1))return true;
                chosen.RemoveAt(chosen.Count-1);
            }
            return false;
        }
    }
    const string Changed="显示器连接或布局发生变化，已停止自动扩展。";
    static void RequireWorkspace(SetupInfo s){
        if(s.Unsupported || !s.SafePrimary || s.Physical!=1)
            throw new Exception("请保留一块实体主屏，断开其他外接屏，并确认虚拟屏使用默认 EDID。");
        if(s.Glasses!=1)throw new Exception("请连接一副 Rokid Max 2，确认 Windows 能识别眼镜显示输出。");
        if(s.Virtual!=2)throw new Exception("Windows 识别到 "+s.Virtual+" 块兼容虚拟屏，空间桌面需要 2 块。");
    }
    internal static List<Display> Extend(List<Display> all,Func<Layout> inspect,
            Func<uint,byte[],uint,byte[],uint,int> configure,Func<List<Display>> enumerate,Action<int> wait){
        var original=inspect();var before=original;
        var info=before.Review(all);
        RequireWorkspace(info);
        const uint extend=4,validate=0x40,apply=0x80,supplied=0x20,save=0x200,allow=0x400;
        // Split a clone using Windows' saved topology, then attach any remaining
        // inactive VDD or Max 2 targets. Do not change an already extended setup.
        for(int pass=0;pass<2;pass++){
            if(!info.Cloned && before.ActiveCount==4)break;
            bool split=info.Cloned;
            var config=split?null:before.WithInactive();
            uint n=split?0u:4u,m=split?0u:before.ModeCount;
            var modes=split?null:before.Modes;
            uint flags=split?extend:supplied|allow;
            int rc=configure(n,config,m,modes,validate|flags);
            if(rc==0){
                if(!before.Unchanged(inspect()))throw new Exception(Changed);
                rc=configure(n,config,m,modes,apply|flags|(split?0:save));
            }
            if(rc!=0)throw new Exception("Windows 无法扩展显示，错误码 "+rc+"。请按 Win + P 选择「扩展」后重试。");
            for(int i=0;i<16;i++){
                wait(250);all=enumerate();
                if(all.Any(d=>d.Live && d.Primary && !d.Rokid && !d.Virtual && before.PreservesPrimary(d.Rect)) &&
                   all.Any(d=>d.Live && !d.Primary && d.Rokid) && (split || all.Count(d=>d.Virtual && d.Live)==2))break;
            }
            var after=inspect();
            info=after.Review(all);
            if(after.Devices!=original.Devices || info.Unsupported)throw new Exception(Changed);
            if(!info.Cloned && info.SafePrimary && before.PreservesPrimary(all.Single(d=>d.Live && d.Primary).Rect)
               && (split || after.ActiveCount==4) && all.Count(d=>d.Live)==after.ActiveCount){
                before=after;continue;
            }
            // Never roll back over a hot-plug or a concurrent mode change.
            rc=configure((uint)original.ActiveCount,original.Active,original.ModeCount,original.Modes,validate|supplied);
            if(rc==0){
                if(!after.Unchanged(inspect()))throw new Exception(Changed);
                rc=configure((uint)original.ActiveCount,original.Active,original.ModeCount,original.Modes,apply|supplied|save);
            }
            if(rc!=0)throw new Exception("无法恢复原显示布局，请检查 Windows 显示设置，错误码 "+rc);
            throw new Exception("扩展后主屏或分辨率不符合预期，已恢复原显示布局。");
        }
        if(all.Count(d=>d.Live)!=4 || all.Count(d=>d.Live && d.Virtual)!=2 || all.Count(d=>d.Live && d.Rokid)!=1)
            throw new Exception("未检测到四个独立显示区域，请使用默认虚拟屏 EDID 并在 Windows 中选择「扩展」。");
        return all;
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
    int Place(Rectangle r,uint flags,bool restore=false) {
        byte[] dm=DM();
        int fields=0x20;
        Put(dm,76,r.X);Put(dm,80,r.Y);
        if(restore || r.Size!=Rect.Size || !Live){
            fields|=0x180000;
            Put(dm,172,r.Width); Put(dm,176,r.Height);
            if(r.Width>0 && (!restore || Hz>1)){fields|=0x400000;Put(dm,184,restore?Hz:60);}
        }
        Put(dm,72,fields);
        return ChangeDisplaySettingsEx(Name,dm,IntPtr.Zero,flags,IntPtr.Zero);
    }
    public static void Arrange(bool disable) {
        var all=All();
        if(!disable)all=Extend(all,Layout.Read,SetDisplayConfig,All,Thread.Sleep);
        var main=all.SingleOrDefault(d=>d.Live && d.Primary);
        var glasses=all.SingleOrDefault(d=>d.Rokid && d.Live);
        var v=all.Where(d=>d.Virtual && d.Live).OrderBy(d=>d.Name).ToList();
        if(main==null || main.Rokid || main.Virtual || v.Count>2 || all.Any(x=>x.Live && !x.Primary && !x.Virtual && !x.Rokid))
            throw new Exception("当前主屏或外接屏布局有变化，已保留原布局。");
        var plan=new Dictionary<Display,Rectangle>();
        if(disable){
            foreach(var d in v)plan[d]=Rectangle.Empty;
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
        // Display names can be reassigned during an unplug. Check the exact GDI
        // mapping after mode tests, before staging any changes in the registry.
        var live=All().Where(d=>d.Live).ToList();
        if(live.Count!=all.Count(d=>d.Live) || live.Any(d=>!all.Any(a=>a.Live && a.Name==d.Name &&
            a.ID==d.ID && a.Type==d.Type && a.Primary==d.Primary && a.Rect==d.Rect && a.Hz==d.Hz)))
            throw new Exception(Changed);
        if(!disable){
            var current=Layout.Read().Review(live);
            RequireWorkspace(current);
            if(current.Cloned)throw new Exception(Changed);
        }
        try{
            foreach(var kv in changes){
                int code=kv.Key.Place(kv.Value,0x10000001);
                if(code!=0) throw new Exception("设置显示位置失败 "+kv.Key.Name+" "+code);
            }
            int apply=ChangeDisplaySettingsEx(null,null,IntPtr.Zero,0,IntPtr.Zero);
            if(apply!=0)throw new Exception("应用布局失败 "+apply);
        }catch{
            foreach(var kv in changes)kv.Key.Place(kv.Key.Rect,0x10000001,true);
            ChangeDisplaySettingsEx(null,null,IntPtr.Zero,0,IntPtr.Zero);
            throw;
        }
        Thread.Sleep(1000);
    }
}
