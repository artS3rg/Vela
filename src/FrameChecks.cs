#if CHECKS
using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Linq;
namespace Vela {
partial class Shell {
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr hdc,int flags);
    static IntPtr Packed(Point p)=>(IntPtr)unchecked((int)((ushort)p.X|((ushort)p.Y<<16)));
    int CheckHit(int x,int y)=>(int)SendMessage(Handle,WM_NCHITTEST,IntPtr.Zero,Packed(PointToScreen(new Point(D(x),D(y)))));
    void CaptureFrame(string name) {
        using(var b=new Bitmap(Width,Height)) {
            using(var g=Graphics.FromImage(b)) {
                var dc=g.GetHdc();try{ PrintWindow(Handle,dc,2); }finally{g.ReleaseHdc(dc);}
            }
            b.Save(Path.Combine(Start.Folder,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    void PressWindowButton(int key){
        var pos=new Point(D(W-WindowKeys+key*WindowKeyWidth+23),D(21));
        if(key==1)SendMessage(Handle,WM_NCLBUTTONDOWN,(IntPtr)HTMAXBUTTON,Packed(PointToScreen(pos)));
        else SendMessage(Handle,0x201,(IntPtr)1,Packed(pos));
        SendMessage(Handle,0x202,IntPtr.Zero,Packed(pos));
    }
    void DoubleCaption(){
        var pos=new Point(D(W-WindowKeys-18),D(22));
        SendMessage(Handle,WM_NCLBUTTONDBLCLK,(IntPtr)HTCAPTION,Packed(PointToScreen(pos)));
    }
    async Task TestFrame() {
        var before=Bounds;
        var origin=PointToScreen(Point.Empty);
        File.AppendAllText(report,"frame "+Bounds+" area "+ClientSize+" top "+(origin.Y-Top)+" scale "+scale+"\n");
        CaptureFrame("native");
        Check(origin.Y-Top<=D(3),"tabs start at window top");
        Check(CheckHit(80,21)==HTCLIENT && CheckHit(W-WindowKeys-20,21)==HTCAPTION,"tabs and drag gap");
        Check(CheckHit(W-68,21)==HTMAXBUTTON && CheckHit(W-25,21)==HTCLIENT && CheckHit(W-117,21)==HTCLIENT,"caption button regions");
        Check(CheckHit(W/2,1)==HTTOP,"top resize hit");
        DoubleCaption();await Task.Delay(350);
        Check(WindowState==FormWindowState.Maximized,"double click maximize");
        var work=Screen.FromHandle(Handle).WorkingArea;
        var max=RectangleToScreen(ClientRectangle);
        File.AppendAllText(report,"max "+max+" work "+work+"\n");
        Check(Math.Abs(max.Top-work.Top)<=2 && Math.Abs(max.Bottom-work.Bottom)<=2 && Math.Abs(max.Left-work.Left)<=2 && Math.Abs(max.Right-work.Right)<=2,"maximized bounds");
        Snapshot("max");
        DoubleCaption();await Task.Delay(320);
        File.AppendAllText(report,"restored "+WindowState+" "+Bounds+" area "+ClientSize+" target "+before+"\n");
        Check(WindowState==FormWindowState.Normal && Size==before.Size,"double click restore");
        PressWindowButton(1);await Task.Delay(320);
        Check(WindowState==FormWindowState.Maximized,"maximize button");
        PressWindowButton(1);await Task.Delay(320);
        Check(WindowState==FormWindowState.Normal,"restore button");
        PressWindowButton(0);await Task.Delay(260);
        Check(WindowState==FormWindowState.Minimized,"minimize button");
        SendMessage(Handle,WM_SYSCOMMAND,(IntPtr)SC_RESTORE,IntPtr.Zero);
        await Task.Delay(300);
        Check(WindowState==FormWindowState.Normal,"restore from taskbar command");
        Bounds=before;
        var main=current;
        for(int i=0;i<11;i++)Add();
        Size=new Size(D(660),D(505));await Task.Delay(250);
        Snapshot("narrow");
        Check(Capacity>=2 && At(new Point(W-WindowKeys-12,22))==null && hits.Where(a=>a.Box.Top<42).All(a=>a.Box.Right<=W-WindowKeys-40),"overflow and drag gap at small width");
        int rightmost=first;
        OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,D(120),D(22),120));
        Check(first==rightmost-1,"scroll to earlier tabs");
        OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,D(120),D(22),-120));
        Check(first==rightmost,"scroll back to selected tab");
        foreach(var p in pages.ToArray())if(p!=main)ClosePage(p);
        Bounds=before;await Task.Delay(270);
        Check(pages.Count==1 && main==current,"close extra tabs");
    }
}
}
#endif
