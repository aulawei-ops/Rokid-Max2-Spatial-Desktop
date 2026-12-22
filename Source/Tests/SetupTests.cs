// Fixed input only. The real installer and display APIs are never called by this test.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

class SetupTests {
    static int passed;
    static void Assert(bool ok,string name){
        if(!ok)throw new Exception("FAIL "+name);
        passed++;
    }
    class Rig {
        internal int installs,edits,layouts,polls,onlineChecks,counts,inventory,detected,refreshes;
        internal bool installed=true,online=true,denied,disconnected,skip,change,cached,lostAck;
        internal int count=1;
        internal Display.SetupInfo s=new Display.SetupInfo{Physical=1,Glasses=1,SafePrimary=true,Virtual=1};
        internal FirstRun Flow(){
            return new FirstRun{
                Inspect=delegate{
                    if(change && ++detected==2)s.Physical++;
                    if(disconnected && polls>0)s.Glasses=0;
                    if((installs+edits)>0 && polls==1)throw new Exception("Display re-enumeration");
                    if(polls>3 && !skip && (!cached || refreshes==1))s.Virtual=2;
                    return s;
                },
                Installed=delegate{inventory++;return installed;},
                Count=delegate{counts++;return count;},
                Online=delegate{onlineChecks++;return online;},
                Install=delegate{installs++;if(denied)throw new Exception(DriverInstaller.Reason(1223));},
                Add=delegate{edits++;count=2;if(lostAck)throw new InvalidOperationException();},
                Refresh=delegate{refreshes++;},
                Arrange=delegate{layouts++;},
                Wait=delegate(int ms){polls++;}
            };
        }
        internal bool Unchanged {get{return installs+edits+layouts+refreshes==0;}}
        internal void Error(string match){
            try{Flow().Run();}
            catch(Exception e){Assert(e.Message.Contains(match) && layouts==0,match+" / "+e.Message);return;}
            throw new Exception("Unexpected success "+match);
        }
    }
    static void Main(){
        var p=DriverInstaller.Embedded();
        var files=DriverInstaller.Payload(p);
        Assert(files.Count==4 && files["MttVDD.dll"].Length==388440,"pinned payload");
        string xml=Encoding.UTF8.GetString(files["vdd_settings.xml"]);
        Assert(xml.Contains("<count>2</count>") && !xml.Contains("<count>1</count>") && xml.Contains("<width>1920</width>") && xml.Contains("<height>1080</height>"),"defaults");
        Assert(Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains("DriverLicense"),"MIT notice");
        p[0]^=1;bool rejected=false;
        try{DriverInstaller.Payload(p);}catch(InvalidDataException){rejected=true;}
        Assert(rejected,"modified data");
        var r=new Rig{installed=false,online=false};r.s.Virtual=0;r.Flow().Run();
        Assert(r.installs==1 && r.edits==0 && r.layouts==1 && r.polls==5,"new driver starts with two");
        r=new Rig{installed=false,online=false,denied=true};r.s.Virtual=0;r.Error("已取消");
        Assert(r.installs==1 && r.edits==0,"declined UAC");
        r=new Rig{installed=false,online=true};r.s.Virtual=0;r.Error("停止重复安装");
        Assert(r.Unchanged,"unknown online device");
        r=new Rig{installed=false};r.Error("停止重复安装");
        Assert(r.Unchanged,"unidentified display");
        r=new Rig();r.s.Virtual=2;r.Flow().Run();
        Assert(r.inventory==0 && r.edits==0 && r.installs==0 && r.layouts==1,"idempotent");
        r=new Rig{count=0};r.s.Virtual=0;r.Flow().Run();
        Assert(r.installs==0 && r.edits==1 && r.layouts==1,"zero to two");
        r=new Rig();r.s.Cloned=true;r.Flow().Run();
        Assert(r.edits==1 && r.layouts==1 && r.installs==0,"one to two and extend");
        r=new Rig{count=2};r.Flow().Run();
        Assert(r.edits==0 && r.layouts==1,"wait for second target without reload");
        r=new Rig{count=3};r.Error("保留");Assert(r.Unchanged,"do not shrink");
        r=new Rig{online=false};r.Error("未响应");Assert(r.Unchanged,"offline");
        r=new Rig{change=true};r.Error("外接");Assert(r.Unchanged,"hotplug pre-write");
        r=new Rig{disconnected=true};r.Error("未检测到");Assert(r.edits==1 && r.installs==0,"hot-unplug");
        r=new Rig{skip=true};r.Error("只识别到");Assert(r.edits==1 && r.refreshes==1 && r.polls==60,"one write and one refresh on timeout");
        r=new Rig{count=2,cached=true};r.Flow().Run();
        Assert(r.refreshes==1 && r.edits==0 && r.layouts==1,"old count cached until restart");
        r=new Rig{lostAck=true};r.Flow().Run();
        Assert(r.refreshes==0 && r.edits==1 && r.layouts==1,"broken pipe after save");
        r=new Rig();r.s.Glasses=0;r.Error("未检测到");Assert(r.Unchanged && r.inventory==0,"no output");
        r=new Rig();r.s.SafePrimary=false;r.Error("主显示器");Assert(r.Unchanged,"primary");
        r=new Rig();r.s.Physical=2;r.Error("外接");Assert(r.Unchanged,"external monitor");
        r=new Rig();r.s.Virtual=3;r.Error("多于两块");Assert(r.Unchanged,"extra virtual display");
        r=new Rig();r.s.Unsupported=true;r.Error("EDID");Assert(r.Unchanged,"custom EDID");
        r=new Rig();string check=r.Flow().Check();
        Assert(check.Contains("1 / 2") && r.Unchanged,"read only");
        Assert(DriverInstaller.Reason(3010).Contains("重启"),"restart required");
        Console.WriteLine("PASS first launch: "+passed+" assertions, no device changes");
    }
}
