// Synthetic only. No registry, PnP, display or driver access.
using System;
using System.IO;
using System.Text;
using System.Xml;

internal static class VirtualDriverTests {
    static int tests;
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
        tests++;
    }
    static void Refused(Action action,string name){
        try{action();}
        catch(InvalidOperationException){tests++;return;}
        catch(XmlException){tests++;return;}
        throw new Exception(name);
    }
    static int Read(string xml){
        using(var input=new MemoryStream(Encoding.UTF8.GetBytes(xml)))return VirtualDriver.ParseCount(input);
    }
    static string Config(string value,string extra=""){
        return "<vdd_settings><monitors><count>"+value+"</count></monitors>"+extra+"</vdd_settings>";
    }
    static void Main(){
        Check(VirtualDriver.Matches("Other\0ROOT\\MTTVDD\0\0"),"REG_MULTI_SZ");
        Check(VirtualDriver.Matches("MttVDD\0\0"),"secondary hardware ID");
        Check(!VirtualDriver.Matches("ROOT\\MttVDD2\0Root\\Other\0"),"strict hardware ID");
        Check(Read(Config("0"))==0 && Read(Config("1"))==1 && Read(Config("2"))==2,"count");
        Check(Read(Config(" 1 ","<edid><CustomEdid>false</CustomEdid></edid>"))==1,"default EDID");
        Refused(()=>Read(Config("-1")),"negative");
        Refused(()=>Read(Config("")),"empty");
        Refused(()=>Read(Config("1","<count>1</count>")),"multiple count tags");
        Refused(()=>Read(Config("1","<edid><CustomDisplayId>true</CustomDisplayId></edid>")),"custom ID");
        Refused(()=>Read(Config("1","<edid><CustomEdid>1</CustomEdid></edid>")),"custom EDID");
        Refused(()=>Read(Config("1","<edid_integration><enabled>true</enabled></edid_integration>")),"EDID profile");
        Refused(()=>Read(Config("1","<edid other='preserve'>text</edid>")),"unsupported attributes");
        Refused(()=>Read(Config("1","<gpu><friendlyname/></gpu>")),"empty elements");
        Refused(()=>Read(Config("1","<gpu><![CDATA[text]]></gpu>")),"CDATA lost by driver");
        Refused(()=>Read("<!DOCTYPE vdd_settings [<!ENTITY hidden '1'>]>"+Config("&hidden;")),"no DTD");
        int writes=0;
        Func<bool> send=()=>{writes++;return true;};
        Refused(()=>VirtualDriver.SetTwo(()=>false,()=>true,()=>1,send),"not installed");
        Refused(()=>VirtualDriver.SetTwo(()=>true,()=>false,()=>1,send),"offline");
        Refused(()=>VirtualDriver.SetTwo(()=>true,()=>true,()=>3,send),"never reduce count");
        VirtualDriver.SetTwo(()=>true,()=>true,()=>2,send);
        Check(writes==0,"no needless reload");
        VirtualDriver.SetTwo(()=>true,()=>true,()=>1,send);
        Check(writes==1,"exactly one change");
        VirtualDriver.SetTwo(()=>true,()=>true,()=>0,send);
        Check(writes==2,"zero can be configured");
        Refused(()=>VirtualDriver.SetTwo(()=>true,()=>true,()=>1,()=>{writes++;throw new TimeoutException();}),"timeout");
        Refused(()=>VirtualDriver.SetTwo(()=>true,()=>true,()=>1,()=>{writes++;return false;}),"driver rejects");
        Check(writes==4,"no write retries");
        Console.WriteLine("PASS "+tests+" virtual driver checks");
    }
}
