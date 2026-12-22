// MttVDD 26.12.3. Read-only discovery and one narrowly scoped, local command.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Xml;
using Microsoft.Win32;

internal static class VirtualDriver {
    [StructLayout(LayoutKind.Sequential)]
    struct Device { public int size; public Guid cls; public uint devInst; public IntPtr reserved; }
    [DllImport("setupapi.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid cls,string enumerator,IntPtr parent,uint flags);
    [DllImport("setupapi.dll", SetLastError=true)]
    static extern bool SetupDiEnumDeviceInfo(IntPtr set,uint index,ref Device device);
    [DllImport("setupapi.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set,ref Device device,uint property,
        out uint type,[Out] byte[] data,int capacity,out int used);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [StructLayout(LayoutKind.Sequential)]
    struct PropertyChange {public int headerSize,function,change,scope,profile;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct InstallParams {
        public int size,flags,flagsEx;
        public IntPtr parent,handler,context,queue,privateData;
        public int reserved;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string path;
    }
    [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern bool SetupDiSetClassInstallParams(IntPtr set,ref Device d,ref PropertyChange parameters,int size);
    [DllImport("setupapi.dll",SetLastError=true)]
    static extern bool SetupDiCallClassInstaller(int function,IntPtr set,ref Device d);
    [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern bool SetupDiGetDeviceInstallParams(IntPtr set,ref Device d,ref InstallParams parameters);

    // Apply a pending count only to the unique MttVDD devnode. DICS_PROPCHANGE
    // requests a device restart, never a whole-machine reboot or a GPU reset.
    internal static int ApplySavedCount(){
        bool reboot=false;
        bool found=Find(delegate(IntPtr set,Device target){
            var info=Display.InspectSetup();
            if(info.Virtual==2)return;
            if(FirstRun.Blocker(info)!=null || ConfiguredCount()!=2 || !Online())
                throw new Win32Exception(50);
            var change=new PropertyChange{headerSize=8,function=0x12,change=3,scope=1};
            var parameters=new InstallParams{size=Marshal.SizeOf(typeof(InstallParams))};
            if(!SetupDiSetClassInstallParams(set,ref target,ref change,Marshal.SizeOf(typeof(PropertyChange))) ||
               !SetupDiCallClassInstaller(change.function,set,ref target) ||
               !SetupDiGetDeviceInstallParams(set,ref target,ref parameters))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            reboot=(parameters.flags&0x180)!=0;
        });
        if(!found)return 50;
        return reboot?3010:0;
    }

    internal static bool Matches(string ids){
        foreach(string id in ids.Split('\0'))
            if(String.Equals(id,@"Root\MttVDD",StringComparison.OrdinalIgnoreCase) ||
               String.Equals(id,"MttVDD",StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    static Exception EnumerationError(int code){
        return new InvalidOperationException("无法确认已安装的显示适配器，已停止自动安装。Windows 错误码 "+code+"。");
    }
    // Do not use DIGCF_PRESENT. An existing disabled or disconnected driver must
    // never be mistaken for permission to register another root display device.
    internal static bool Installed(){return Find(null);}
    static bool Find(Action<IntPtr,Device> use){
        var cls=new Guid("4D36E968-E325-11CE-BFC1-08002BE10318");
        IntPtr set=SetupDiGetClassDevs(ref cls,null,IntPtr.Zero,0);
        if(set==new IntPtr(-1))throw EnumerationError(Marshal.GetLastWin32Error());
        try{
            const int NoMoreItems=259,RegMultiSz=7,InvalidData=13;
            const uint HardwareId=1;
            var buffer=new byte[65536];
            Device? found=null;
            for(uint i=0;;i++){
                var dev=new Device{size=Marshal.SizeOf(typeof(Device))};
                if(!SetupDiEnumDeviceInfo(set,i,ref dev)){
                    int error=Marshal.GetLastWin32Error();
                    if(error==NoMoreItems){
                        if(found.HasValue && use!=null)use(set,found.Value);
                        return found.HasValue;
                    }
                    throw EnumerationError(error);
                }
                uint type; int used;
                if(!SetupDiGetDeviceRegistryProperty(set,ref dev,HardwareId,out type,buffer,buffer.Length,out used))
                    throw EnumerationError(Marshal.GetLastWin32Error());
                if(type!=RegMultiSz || used<4 || (used&1)!=0 || used>buffer.Length)
                    throw EnumerationError(InvalidData);
                if(!Matches(Encoding.Unicode.GetString(buffer,0,used)))continue;
                if(found.HasValue)throw new InvalidOperationException("发现多个 MttVDD 适配器。请先在设备管理器中检查，已保留原设置。");
                found=dev;
            }
        }finally{SetupDiDestroyDeviceInfoList(set);}
    }

    const string Manual="无法安全读取虚拟屏配置。请在 Virtual Driver Control 中将虚拟屏总数设为 2，再重试。";
    const string Custom="检测到自定义显示器标识，已保留原设置。请在 Virtual Driver Control 中确认使用默认 EDID 后重试。";
    static void RequireDefault(object value){
        if(value==null)return;
        string text=value.ToString().Trim();
        if(text!="0" && !String.Equals(text,"false",StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Custom);
    }
    // GETSETTINGS only reports logging flags. Inspect the driver's own path and
    // known overrides without rewriting XML. Windows is the authority on live outputs.
    internal static int ConfiguredCount(){
        try{
            string folder=@"C:\VirtualDisplayDriver"; // upstream fallback when VDDPATH is absent
            using(var key=Registry.LocalMachine.OpenSubKey(DriverInstaller.Key)){
                if(key!=null){
                    folder=key.GetValue("VDDPATH",folder,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    foreach(string flag in new[]{"CUSTOMEDID","CUSTOMDISPLAYID","PREVENTMONITORSPOOF","EDIDINTEGRATION"})
                        RequireDefault(key.GetValue(flag));
                }
            }
            if(String.IsNullOrEmpty(folder) || folder.Length>=260 || folder.Length<3 || folder[1]!=':' ||
                folder[2]!='\\' || new DriveInfo(folder.Substring(0,3)).DriveType!=DriveType.Fixed)
                throw new InvalidOperationException(Manual);
            using(var stream=File.OpenRead(Path.Combine(folder,"vdd_settings.xml")))return ParseCount(stream);
        }catch(InvalidOperationException){throw;}
        catch(Exception e){throw new InvalidOperationException(Manual,e);}
    }
    internal static int ParseCount(Stream input){
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576};
        var doc=new XmlDocument{XmlResolver=null};
        using(var reader=XmlReader.Create(input,settings))doc.Load(reader);
        // Upstream's count writer replaces every <count>, cannot round-trip
        // self-closing elements, and drops attributes and CDATA.
        foreach(XmlElement element in doc.GetElementsByTagName("*")){
            if(element.HasAttributes || element.IsEmpty)throw new InvalidOperationException(Manual);
            foreach(XmlNode node in element.ChildNodes)
                if(node.NodeType==XmlNodeType.CDATA || node.NodeType==XmlNodeType.ProcessingInstruction)
                    throw new InvalidOperationException(Manual);
        }
        XmlNode count=doc.SelectSingleNode("/vdd_settings/monitors/count");
        int value;
        if(count==null || doc.GetElementsByTagName("count").Count!=1 || count.ChildNodes.Count!=1 ||
           count.FirstChild.NodeType!=XmlNodeType.Text ||
           !Int32.TryParse(count.InnerText.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out value))
            throw new InvalidOperationException(Manual);
        foreach(XmlNode node in doc.SelectNodes("//CustomEdid | //CustomDisplayId | //PreventSpoof | //edid_integration/enabled"))
            RequireDefault(node.InnerText);
        return value;
    }

    // One connection per command. Queue the read before writing; MttVDD closes
    // the pipe immediately after its response and may interleave optional log messages.
    static void Wait(IAsyncResult pending,Stopwatch clock,int timeout){
        int left=timeout-(int)clock.ElapsedMilliseconds;
        if(left<=0 || !pending.AsyncWaitHandle.WaitOne(left))throw new TimeoutException();
    }
    static bool Exchange(bool set){
        int timeout=set?6000:1000;
        var clock=Stopwatch.StartNew();
        using(var pipe=new NamedPipeClientStream(".","MTTVirtualDisplayPipe",PipeDirection.InOut,
            PipeOptions.Asynchronous,TokenImpersonationLevel.Anonymous)){
            pipe.Connect(timeout);
            byte[] command=Encoding.Unicode.GetBytes(set?"SETDISPLAYCOUNT 2":"PING");
            var buffer=new byte[4096];
            var pending=pipe.BeginRead(buffer,0,buffer.Length,null,null);
            var write=pipe.BeginWrite(command,0,command.Length,null,null);
            Wait(write,clock,timeout);
            pipe.EndWrite(write);
            // Successful writes may have no reply when driver logging is off.
            for(int total=0;total<65536;){
                Wait(pending,clock,timeout);
                int length=pipe.EndRead(pending);
                if(length==0)return set;
                total+=length;
                string text=Encoding.ASCII.GetString(buffer,0,length);
                if(!set && text.Contains("PONG"))return true;
                if(set && text.Contains("Failed to update display count"))return false;
                if(!pipe.IsConnected)return set;
                pending=pipe.BeginRead(buffer,0,buffer.Length,null,null);
            }
            return false;
        }
    }
    internal static bool Online(){
        try{return Exchange(false);}
        catch(TimeoutException){return false;}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(InvalidOperationException){return false;}
    }
    internal static void SetTwo(){
        SetTwo(Installed,Online,ConfiguredCount,delegate{return Exchange(true);});
    }
    // The protocol has no reliable success acknowledgement. The caller must
    // wait for two MTT1337 targets, never repeat the command on timeout.
    internal static void SetTwo(Func<bool> installed,Func<bool> online,Func<int> count,Func<bool> send){
        if(!installed() || !online())
            throw new InvalidOperationException("虚拟显示驱动未响应。请在 Virtual Driver Control 中确认驱动在线，再重试。");
        int previous=count();
        if(previous==2)return;
        if(previous<0 || previous>2)
            throw new InvalidOperationException("虚拟屏数量不适合自动调整，已保留原设置。请在 Virtual Driver Control 中确认虚拟屏总数为 2。");
        const string failed="无法确认虚拟屏数量调整结果。请在 Virtual Driver Control 中检查虚拟屏总数，等待显示稳定后重试。";
        try{if(send())return;}
        catch(Exception e){throw new InvalidOperationException(failed,e);}
        throw new InvalidOperationException(failed);
    }
}
