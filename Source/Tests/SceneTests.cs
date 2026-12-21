// Synthetic projection and input. No desktop feeds, hardware or operating system clicks.
using System;
using System.Drawing;
using System.Linq;
using System.IO;
class SceneTests{
    static void Check(bool ok,string what){if(!ok)throw new Exception(what);Console.WriteLine("PASS "+what);}
    internal static SpatialQuad[] Borders(SpatialScene scene,SpatialCamera cam){
        return scene.panels.Select(v=>cam.Panel(v.azimuth,v.elevation,v.distance,v.width,1.6)).ToArray();
    }
    internal static SpatialScene Model(){
        var displays=new[]{new Display{Rect=new Rectangle(0,0,1920,1080)},new Display{Rect=new Rectangle(0,0,2880,1800)},new Display{Rect=new Rectangle(0,0,1920,1080)}};
        var s=new SpatialScene(displays,delegate{},Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"nonexistent-"+Guid.NewGuid()));
        s.SetDesk(true,true);return s;
    }
    static Point CanPixel(SpatialCamera cam){
        var v=cam.View(ScenePointer.Can);
        return new Point((int)((1-v.X/v.Z/cam.HalfWidth)*cam.PixelWidth*.5),(int)((1+v.Y/v.Z/cam.HalfHeight)*cam.PixelHeight*.5));
    }
    static void Main(){
        var s=Model(); var h=new ScenePointer(s);
        var cam=new SpatialCamera(0,0,0,72,1920,1080);
        long t=0;
        h.Begin(new Point(960,540));
        for(int i=0;i<3;i++){
            s.Defaults();
            var boxes=Borders(s,cam);
            h.Update(cam,boxes,t+=200);
            Check(h.Open(i),"corner "+i);
            h.Move(h.Corner(i));h.Update(cam,boxes,t+=100);
            h.Update(cam,boxes,t+=200);
            Check(h.Menu==i&&h.Button(h.MoveAt)==2&&h.Button(h.ScaleAt)==1,"open both buttons "+i);
            var p=h.ScaleAt;
            h.Down(p,t);h.Move(new Point(p.X+115,p.Y));h.Up();
            Check(s.panels.All(a=>a.width>.65&&a.width==s.panels[i].width),"linked resize "+i);
            s.Defaults();s.Linked=false;
            h.Move(h.Corner(i));h.Update(cam,boxes,t+=100);h.Update(cam,boxes,t+=200);
            h.Down(h.ScaleAt,t);h.Move(new Point(h.ScaleAt.X-150,h.ScaleAt.Y));h.Up();
            Check(s.panels.Count(a=>a.width<.55)==1&&s.panels[i].width<.55,"independent resize "+i);
            s.Defaults();
            h.Move(h.Corner(i));h.Update(cam,boxes,t+=100);h.Update(cam,boxes,t+=200);
            h.Down(h.MoveAt,t);h.Move(new Point(h.MoveAt.X+35,h.MoveAt.Y-90));h.Up();
            Check(s.panels[i].elevation>2&&s.panels.Count(a=>a.elevation!=0)==1,"move "+i);
        }
        s.Defaults();h.Update(cam,Borders(s,cam),t+=100);
        h.Wheel(new Point(960,540),120);
        Check(s.panels.All(a=>a.width>.55),"wheel resize");
        h.Wheel(new Point(960,540),-120);
        Check(s.panels.All(a=>Math.Abs(a.width-.55)<.01),"wheel down");
        foreach(var view in new[]{cam,new SpatialCamera(20,-15,11,72,1920,1080),new SpatialCamera(8,-8,-9,72,1920,1080)}){
            Point can=CanPixel(view);
            h.Move(can);h.Update(view,Borders(s,view),t+=1900);
            Check(h.HoverCan,"can hit "+can);
            var old=h.Remaining;h.Down(can,t);h.Down(can,t+90);
            Check(h.Remaining==old-1,"one serving per sip");
        }
        Point target=CanPixel(cam);h.Update(cam,Borders(s,cam),t+=1900);
        h.Down(target,t);Check(h.Remaining==3,"refill");
        var obstruct=Borders(s,cam);obstruct[1]=cam.Panel(20.73,-14.74,.6,.45,1.6);
        h.Move(target);h.Update(cam,obstruct,t+=200);h.Down(target,t);
        Check(h.Remaining==3&&!h.HoverCan,"screen occludes drink");
        h.Update(new SpatialCamera(180,0,0,72,1920,1080),new SpatialQuad[3],t+=180);
        h.Down(target,t);Check(h.Remaining==3&&!h.HoverCan,"no through-back hit");
        h.End();h.Down(target,t);
        Check(h.Remaining==3&&!h.Active,"passive after exit");
    }
}
