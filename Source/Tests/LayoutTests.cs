// Synthetic DisplayConfig and GDI snapshots only. Never calls Windows display APIs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Layout=Display.Layout;

class LayoutTests {
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    static void Put(byte[] b,int at,int n){BitConverter.GetBytes(n).CopyTo(b,at);}
    static int Get(byte[] b,int at){return BitConverter.ToInt32(b,at);}
    static int Height(int width){return width==2880?1800:width==1920?1080:1600;}
    static List<Display> Monitors(int live=4,bool clone=false,int width=2560){
        var list=new List<Display>{
            new Display{Live=true,Primary=true,Rect=new Rectangle(0,0,width,Height(width)),ID=clone?@"MONITOR\LBT4754\A":@"MONITOR\BOE0ABC\A"}
        };
        if(live>=2 && !clone)list.Add(new Display{Live=true,ID=@"MONITOR\LBT4754\A"});
        // Extra stale GDI slots are not connected targets.
        for(int i=2;i<=4;i++)list.Add(new Display{Live=!clone && i<live,Type="Virtual Display Driver",
            ID=i<live?@"MONITOR\MTT1337\A":""});
        return list;
    }
    static Layout Snapshot(int live=4,bool clone=false,int targets=4,string fault="",int width=2560,int preferred=0){
        var paths=new List<byte[]>();
        string[] models={"BOE0ABC","LBT4754","MTT1337","MTT1337","ACR0999"};
        if(fault=="custom")models[2]="MTT9999";
        if(fault=="missing")models[1]="";
        if(fault=="extra")targets++;
        if(fault=="no-glasses")models[1]="MTT1337";
        var modes=new byte[targets*64];
        for(int i=0;i<targets;i++){
            bool on=i<live;
            int src=clone && on?0:i;
            var p=new byte[72];
            // Source and target IDs overlap between adapters.
            Put(p,0,src<2?100:200);Put(p,8,src%2);
            Put(p,12,on?src:-1);
            Put(p,20,i<2?100:200);Put(p,28,i<2?i:i-2);Put(p,32,-1);
            Put(p,36,i==0 && fault!="external"?11:5);
            Put(p,60,fault=="unavailable" && i==3?0:1);Put(p,68,on?1:0);
            if(fault=="wrong-mode" && i==1)Put(p,12,1);
            if(fault=="conflict" && i==3)Put(p,8,0);
            paths.Add(p);
            // Alternate route for target 2. Target 3 can only use source 0 in 'conflict'.
            if(i!=3){
                var alternate=(byte[])p.Clone();Put(alternate,68,0);Put(alternate,8,1-src%2);
                paths.Add(alternate);
            }
            int k=i*64;
            Put(modes,k,1);Put(modes,k+4,i%2);Put(modes,k+8,i<2?100:200);
            Put(modes,k+16,width);Put(modes,k+20,Height(width));
            Put(modes,k+28,i*width+(fault=="shifted"?1:0));
        }
        return new Layout(paths,modes,(uint)targets,p=>{
            int i=Get(p,28)+(Get(p,20)==100?0:2);
            return @"\\?\DISPLAY#"+models[i]+"#target"+i;
        },p=>Get(p,36)==11 && preferred>0?new Size(preferred,Height(preferred)):Size.Empty);
    }
    static void Exercise(string test,Layout before,List<Display> prior,string expected,bool ok){
        Layout current=before;
        int reads=0;
        var calls=new List<string>();
        Func<Layout> inspect=delegate{
            reads++;
            if((test=="hotplug" && reads>=2) || (test=="after" && reads>=3))return Snapshot(fault:"extra");
            if(test=="rollback race" && reads==4)return Snapshot();
            return current;
        };
        int width=test.StartsWith("rollback")?1920:test.StartsWith("native")?2880:2560;
        Func<uint,byte[],uint,byte[],uint,int> set=(n,config,m,modes,flags)=>{
            calls.Add(flags.ToString("x"));
            if(flags==0x44 || flags==0x84){
                Check(n==0 && m==0 && config==null && modes==null,test+" topology");
                if(flags==0x84)current=test.EndsWith("two passes")?Snapshot(2,width:width):Snapshot(width:width);
            }else if(flags==0x460 || flags==0x6a0){
                Check(n==4 && config.Length==288 && m==4 && modes==current.Modes,test+" supplied");
                if(flags==0x6a0)current=Snapshot(width:width);
            }else {
                Check(n==before.ActiveCount && config==before.Active && modes==before.Modes,test+" rollback source");
            }
            return test=="rejected"?87:0;
        };
        bool success;
        try{
            var result=Display.Extend(prior,inspect,set,()=>Monitors(current.ActiveCount,false,width),ms=>{});
            success=result.Count(d=>d.Live)==4;
        }catch(Exception e){
            if(ok || e.Message.StartsWith(test))throw;
            success=false;
        }
        Check(success==ok && String.Join(",",calls)==expected,test+" "+String.Join(",",calls));
    }
    public static void Main(){
        for(int n=0;n<=2;n++){
            var setup=Snapshot(2,false,2+n).Review(Monitors(2));
            Check(setup.SafePrimary && !setup.Unsupported && setup.Physical==1 && setup.Glasses==1 &&
                  !setup.Cloned && setup.Virtual==n,"unique targets "+n);
            var clone=Snapshot(2,true,2+n).Review(Monitors(2,true));
            Check(clone.SafePrimary && clone.Cloned && clone.Virtual==n,"clone before setup "+n);
        }
        Check(!Snapshot(4,true,4,"external").Review(Monitors(4,true)).SafePrimary,"ambiguous clone");
        Check(!Snapshot(fault:"shifted").Review(Monitors()).SafePrimary,"origin moved");
        Check(Snapshot(fault:"extra").Review(Monitors()).Physical==2,"extra physical screen");
        Check(Snapshot(1,false,3,"no-glasses").Review(Monitors(1)).Glasses==0,"unplugged");
        var plan=Snapshot(2,false,4,"conflict").WithInactive();
        Check(Get(plan,2*72+8)==1 && Get(plan,3*72+8)==0 && Get(plan,2*72+12)==-1,"alternate route");
        Exercise("already extended",Snapshot(),Monitors(),"",true);
        Exercise("recover inactive",Snapshot(1),Monitors(1),"460,6a0",true);
        Exercise("one inactive",Snapshot(3),Monitors(3),"460,6a0",true);
        Exercise("clone",Snapshot(4,true),Monitors(4,true),"44,84",true);
        var native=Snapshot(2,true,width:1920,preferred:2880);
        Check(!native.PreservesPrimary(new Rectangle(1,0,2880,1800)),"native mode at wrong origin");
        Check(!native.PreservesPrimary(new Rectangle(0,0,2880,1600)),"native width with wrong height");
        Exercise("native",native,Monitors(2,true,1920),"44,84",true);
        Exercise("native two passes",native,Monitors(2,true,1920),"44,84,460,6a0",true);
        Exercise("native unverified",Snapshot(2,true,width:1920),Monitors(2,true,1920),"44,84,60,2a0",false);
        Exercise("native not cloned",Snapshot(2,width:1920,preferred:2880),Monitors(2,false,1920),"460,6a0,60,2a0",false);
        Exercise("unexpected size",native,Monitors(2,true,1920),"44,84,60,2a0",false);
        Exercise("two passes",Snapshot(2,true),Monitors(2,true),"44,84,460,6a0",true);
        Exercise("rejected",Snapshot(2),Monitors(2),"460",false);
        Exercise("hotplug",Snapshot(2),Monitors(2),"460",false);
        Exercise("after",Snapshot(2),Monitors(2),"460,6a0",false);
        Exercise("rollback",Snapshot(4,true),Monitors(4,true),"44,84,60,2a0",false);
        Exercise("rollback race",Snapshot(2),Monitors(2),"460,6a0,60",false);
        foreach(var fault in new[]{"custom","extra","missing","unavailable","wrong-mode","no-glasses"})
            Exercise(fault,Snapshot(4,true,4,fault),Monitors(4,true),"",false);
        var wrong=Monitors();wrong[0].Primary=false;wrong[1].Primary=true;
        Exercise("wrong primary",Snapshot(),wrong,"",false);
        Console.WriteLine("PASS "+checks+" display setup and layout checks");
    }
}
