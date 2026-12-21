// Keep viewer controls off the local screen capture used for the glasses.
// Do not change system preview settings or other applications.
using System;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;

internal static class ControlCapture {
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr hwnd,out uint affinity);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int length);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    static IntPtr editor,menu;
    public static bool Excluded{get;private set;}
    public static void NoPeek(IntPtr window){
        if(window==IntPtr.Zero)return;
        int yes=1;
        DwmSetWindowAttribute(window,11,ref yes,4);
        DwmSetWindowAttribute(window,12,ref yes,4);
    }
    public static bool Omit(IntPtr window){
        if(window==IntPtr.Zero)return false;
        NoPeek(window);
        uint actual;
        return SetWindowDisplayAffinity(window,0x11)&&GetWindowDisplayAffinity(window,out actual)&&actual==0x11;
    }
    public static void AttachMenu(ContextMenuStrip popup){
        popup.Opening+=delegate {menu=popup.Handle;Omit(menu);};
        popup.Closed+=delegate {menu=IntPtr.Zero;};
    }
    public static void Attach(Form form){
        EventHandler protect=delegate {
            editor=form.Handle;
            Excluded=Omit(editor);
        };
        form.HandleCreated+=protect;
        form.HandleDestroyed+=delegate {editor=IntPtr.Zero;Excluded=false;};
        if(form.IsHandleCreated)protect(form,EventArgs.Empty);
    }
    public static bool OverControls(Point p){
        if(menu==IntPtr.Zero&&(editor==IntPtr.Zero||!IsWindowVisible(editor)))return false;
        var w=WindowFromPhysicalPoint(p);
        if(w==IntPtr.Zero)return false;
        var top=GetAncestor(w,2);
        if(top==IntPtr.Zero)return false;
        return top==editor || top==menu || (editor!=IntPtr.Zero&&GetAncestor(w,3)==editor);
    }
    public static bool Disjoint(Rectangle glass,Display[] monitors){
        if(glass.Width<1||glass.Height<1||monitors==null||monitors.Length!=3)return false;
        for(int i=0;i<3;i++){
            var m=monitors[i];
            if(m==null||m.Rect.Width<1||m.Rect.Height<1||m.Rokid||m.Rect.IntersectsWith(glass))return false;
            for(int j=0;j<i;j++)if(m.Rect.IntersectsWith(monitors[j].Rect))return false;
        }
        return true;
    }
}
