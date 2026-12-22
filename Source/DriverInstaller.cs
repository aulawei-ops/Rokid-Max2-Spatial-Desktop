// First installation and targeted refresh only. No shell scripts, downloads, certificate changes,
// external paths from the caller, forced updates or administrator privileges in the viewer.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

internal static class DriverInstaller {
    internal const string Switch="--install-bundled-mttvdd";
    internal const string Refresh="--apply-mttvdd-count";
    internal const string Key=@"SOFTWARE\MikeTheTech\VirtualDisplayDriver";
    const string Hardware=@"Root\MttVDD";
    const string Digest="9238068C6288E05445381E7BFB111D71E1A554D44F5F9293D5156D181C83C066";
    const string Config="vdd_settings.xml";
    const int Restart=3010, Already=183, Cancelled=1223, Unsupported=50, Invalid=13;
    static readonly string[] Files={"MttVDD.cat","MttVDD.dll","MttVDD.inf",Config};
    [StructLayout(LayoutKind.Sequential)]
    struct DevInfo {public int size;public Guid cls;public uint devInst;public IntPtr reserved;}
    [DllImport("setupapi.dll",SetLastError=true)] static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid cls,IntPtr hwnd);
    [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool SetupDiCreateDeviceInfo(IntPtr set,string name,ref Guid cls,string desc,IntPtr parent,int flags,ref DevInfo d);
    [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool SetupDiSetDeviceRegistryProperty(IntPtr set,ref DevInfo d,uint prop,byte[] data,int len);
    [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiCallClassInstaller(int f,IntPtr set,ref DevInfo d);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("newdev.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool UpdateDriverForPlugAndPlayDevices(IntPtr owner,string hwid,string inf,int flags,out bool reboot);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CreateDirectory(string name,IntPtr security);
    [DllImport("kernel32.dll")] static extern void GetNativeSystemInfo([Out] byte[] info);

    static void Check(bool ok){if(!ok)throw new Win32Exception(Marshal.GetLastWin32Error());}
    internal static byte[] Embedded(){
        using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("DriverPackage"))
        using(var copy=new MemoryStream()){
            if(input==null)throw new InvalidDataException("缺少内置驱动。请使用完整的 x64 版。");
            input.CopyTo(copy);
            return copy.ToArray();
        }
    }
    internal static Dictionary<string,byte[]> Payload(byte[] data){
        using(var hash=SHA256.Create()){
            if(BitConverter.ToString(hash.ComputeHash(data)).Replace("-","")!=Digest)
                throw new InvalidDataException("内置驱动校验失败，已停止。请重新解压完整安装包。");
        }
        var files=new Dictionary<string,byte[]>();
        using(var archive=new ZipArchive(new MemoryStream(data,false),ZipArchiveMode.Read)){
            if(archive.Entries.Count!=Files.Length)throw new InvalidDataException();
            foreach(string name in Files){
                var entry=archive.GetEntry(name);
                if(entry==null)throw new InvalidDataException();
                using(var file=entry.Open())using(var bytes=new MemoryStream()){
                    file.CopyTo(bytes);files[name]=bytes.ToArray();
                }
            }
        }
        string xml=Encoding.UTF8.GetString(files[Config]);
        if(!xml.Contains("<count>1</count>"))throw new InvalidDataException();
        files[Config]=Encoding.UTF8.GetBytes(xml.Replace("<count>1</count>","<count>2</count>"));
        return files;
    }

    // A new device stores its persistent settings under the protected Program Files
    // directory. The portable viewer can later be moved without breaking the driver.
    static string Root {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Max2Viewer-VDD");}}
    static bool Reserved(){
        using(var k=Registry.LocalMachine.OpenSubKey(Key))if(k!=null)return true;
        return Directory.Exists(Root) || File.Exists(@"C:\VirtualDisplayDriver\vdd_settings.xml");
    }
    internal static void Request(){
        byte[] info=new byte[64];GetNativeSystemInfo(info);
        if(BitConverter.ToUInt16(info,0)!=9)throw new Exception("内置驱动仅适用于 x64 Windows。请手动安装适用于此电脑的驱动。");
        if(Reserved())throw new Exception(Reason(Already));
        Payload(Embedded()); // Verify before showing UAC, then verify again in the helper.
        Elevate(Switch);
    }
    internal static void RefreshCount(){Elevate(Refresh);}
    static void Elevate(string action){
        var start=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,action){
            UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
        };
        int code;
        try{
            using(var p=Process.Start(start)){
                if(p==null)throw new Exception("未启动安装程序。请重新打开 Max2Viewer。");
                if(!p.WaitForExit(180000))throw new Exception("Windows 仍在处理安装。请等待系统提示结束，再打开 Max2Viewer。");
                code=p.ExitCode;
            }
        }catch(Win32Exception e){throw new Exception(Reason(e.NativeErrorCode));}
        if(action==Refresh && code!=0 && code!=Restart)
            throw new Exception("两屏配置已保存，驱动尚未刷新（"+code+"）。请保存工作并重启 Windows，随后重新打开 Max2Viewer，无需重装。");
        if(code!=0)throw new Exception(Reason(code));
    }
    internal static string Reason(int code){
        switch(code){
            case Already:return "电脑上已有虚拟显示驱动的配置或安装记录，已保留。请用 Virtual Driver Control 检查或修复原安装，再点重试。";
            case Restart:return "Windows 要求重启才能启用新驱动。请保存工作并重启电脑，再打开 Max2Viewer。";
            case Cancelled:return "已取消驱动安装。需要两块虚拟屏才能继续，请重试并允许 Windows 的安装请求。";
            case Unsupported:return "连接情况已变化。请只连接电脑主屏和 Max 2，然后重试。";
            case 5:return "Windows 未允许安装驱动。请确认有管理员权限。";
            case Invalid:return "驱动包不可用，请重新解压完整的 Max2Viewer。";
            default:return "Windows 没有完成虚拟显示驱动安装（0x"+code.ToString("X8")+"）。请检查设备管理器中的显示适配器。";
        }
    }
    // Invoked only by the separately elevated process. It never launches a viewer.
    internal static int RunHelper(bool refresh){
        try{
            using(var identity=WindowsIdentity.GetCurrent()){
                if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return 5;
            }
            if(refresh)return VirtualDriver.ApplySavedCount();
            if(VirtualDriver.Installed() || Reserved())return Already;
            var info=Display.InspectSetup();
            if(info.Physical!=1 || info.Glasses!=1 || info.Virtual!=0 || !info.SafePrimary || info.Unsupported)return Unsupported;
            var payload=Payload(Embedded());
            return Register(payload);
        }catch(Win32Exception e){return e.NativeErrorCode!=0?e.NativeErrorCode:1;}
        catch(UnauthorizedAccessException){return 5;}
        catch(InvalidDataException){return Invalid;}
        catch(Exception e){return e.HResult!=0?e.HResult:1;}
    }
    static int Register(Dictionary<string,byte[]> files){
        string root=Root,settings=Path.Combine(root,"Settings");
        Guid cls=new Guid("4D36E968-E325-11CE-BFC1-08002BE10318");
        DevInfo dev=new DevInfo();dev.size=Marshal.SizeOf(typeof(DevInfo));
        IntPtr set=SetupDiCreateDeviceInfoList(ref cls,IntPtr.Zero);
        Check(set!=new IntPtr(-1));
        bool created=false,registered=false,configured=false,installed=false;
        try{
            // Atomic create avoids following stale directories or replacing third-party files.
            Check(CreateDirectory(root,IntPtr.Zero));created=true;
            Check(CreateDirectory(settings,IntPtr.Zero));
            foreach(string name in Files){
                using(var f=new FileStream(Path.Combine(name==Config?settings:root,name),FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    f.Write(files[name],0,files[name].Length);
            }
            // UMDF runs as LocalService. Only its data folder needs write access.
            var acl=Directory.GetAccessControl(settings);
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalServiceSid,null),
                FileSystemRights.Modify,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,
                PropagationFlags.None,AccessControlType.Allow));
            Directory.SetAccessControl(settings,acl);
            if(VirtualDriver.Installed())return Already;
            Check(SetupDiCreateDeviceInfo(set,"Display",ref cls,null,IntPtr.Zero,1,ref dev));
            var bytes=Encoding.Unicode.GetBytes(Hardware+"\0\0");
            Check(SetupDiSetDeviceRegistryProperty(set,ref dev,1,bytes,bytes.Length));
            using(var original=Registry.LocalMachine.OpenSubKey(Key))if(original!=null)return Already;
            using(var k=Registry.LocalMachine.CreateSubKey(Key)){
                if(k.ValueCount!=0 || k.SubKeyCount!=0)return Already;
                k.SetValue("VDDPATH",settings,RegistryValueKind.String);
                configured=true;
            }
            Check(SetupDiCallClassInstaller(0x19,set,ref dev));registered=true;
            bool reboot;
            Check(UpdateDriverForPlugAndPlayDevices(IntPtr.Zero,Hardware,Path.Combine(root,"MttVDD.inf"),0,out reboot));
            installed=true;
            return reboot?Restart:0;
        }finally{
            bool keep=installed || (registered && !SetupDiCallClassInstaller(5,set,ref dev));
            SetupDiDestroyDeviceInfoList(set);
            if(created && !keep){
                if(configured)UndoPath(settings);
                // Remove only the four files in the newly created directory. Never recurse.
                foreach(string name in Files)try{File.Delete(Path.Combine(name==Config?settings:root,name));}catch(IOException){}catch(UnauthorizedAccessException){}
                foreach(string path in new[]{settings,root})try{Directory.Delete(path,false);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    static void UndoPath(string settings){
        using(var k=Registry.LocalMachine.OpenSubKey(Key,true)){
            if(k==null || !Object.Equals(k.GetValue("VDDPATH"),settings))return;
            k.DeleteValue("VDDPATH",false);
            if(k.ValueCount!=0 || k.SubKeyCount!=0)return;
        }
        Registry.LocalMachine.DeleteSubKey(Key,false);
    }
}
