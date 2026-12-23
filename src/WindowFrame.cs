using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Vela {
partial class Shell {
    const int CaptionHeight=42, WindowKeyWidth=46, WindowKeys=WindowKeyWidth*3;
    const int HTCLIENT=1, HTCAPTION=2, HTMAXBUTTON=9, HTTOP=12, HTTOPLEFT=13, HTTOPRIGHT=14;
    const int WM_NCCALCSIZE=0x83,WM_NCHITTEST=0x84,WM_NCMOUSEMOVE=0xa0,WM_NCLBUTTONDOWN=0xa1,WM_NCLBUTTONUP=0xa2;
    const int WM_NCMOUSELEAVE=0x2a2, WM_NCLBUTTONDBLCLK=0xa3, WM_SYSCOMMAND=0x112;
    const int SC_MINIMIZE=0xf020,SC_MAXIMIZE=0xf030,SC_RESTORE=0xf120;
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
    [StructLayout(LayoutKind.Sequential)] struct MouseWatch {
        public int size, flags;
        public IntPtr handle;
        public int time;
    }
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref MouseWatch info);
    int windowHover=-1,windowPress=-1;
    bool restoring;
    protected override void SetBoundsCore(int x,int y,int width,int height,BoundsSpecified specified) {
        if(restoring && Width==width && WindowState==FormWindowState.Normal) {
            // Windows restores the correct bounds first. WinForms then tries
            // to add the old non-client caption on top of that restored size.
            var frame=base.SizeFromClientSize(Size.Empty);
            int caption=frame.Height-frame.Width/2;
            if(height==Height+caption)height=Height;
        }
        base.SetBoundsCore(x,y,width,height,specified);
    }
    int CaptionKey(Point pt) {
        if(pt.Y<0 || pt.Y>=CaptionHeight || pt.X<W-WindowKeys)return -1;
        return Math.Min(2,(pt.X-W+WindowKeys)/WindowKeyWidth);
    }
    void WindowAction(int key) {
        if(ending)return;
        if(key==2) {Close();return;}
        int code=key==0?SC_MINIMIZE:IsZoomed(Handle)?SC_RESTORE:SC_MAXIMIZE;
        SendMessage(Handle,WM_SYSCOMMAND,(IntPtr)code,IntPtr.Zero);
    }
    void HoverKey(int n) {
        if(windowHover==n)return;
        windowHover=n;
        Invalidate(new Rectangle(D(W-WindowKeys),0,D(WindowKeys+1),D(CaptionHeight)));
    }
    void DrawWindowKeys(Graphics g) {
        bool zoom=WindowState==FormWindowState.Maximized;
        for(int i=0;i<3;i++) {
            int left=W-WindowKeys+WindowKeyWidth*i;
            int x=left+WindowKeyWidth/2, y=CaptionHeight/2;
            if(windowHover==i)Fill(g,i==2?C("C42B1C"):windowPress==i?Sel:Hover,left,0,WindowKeyWidth+1,CaptionHeight);
            using(var pen=new Pen(i==2 && windowHover==2?Color.White:Ink,1.05f)) {
                if(i==0)g.DrawLine(pen,x-5,y,x+5,y);
                else if(i==1 && !zoom)g.DrawRectangle(pen,x-5,y-5,10,10);
                else if(i==1) {
                    g.DrawRectangle(pen,x-5,y-3,8,8);
                    g.DrawLines(pen,new[]{new Point(x-3,y-3),new Point(x-3,y-5),new Point(x+5,y-5),new Point(x+5,y+3),new Point(x+3,y+3)});
                } else {
                    g.DrawLine(pen,x-5,y-5,x+5,y+5);
                    g.DrawLine(pen,x-5,y+5,x+5,y-5);
                }
            }
        }
    }
    static Point DecodePoint(IntPtr packed) {
        int n=unchecked((int)packed.ToInt64());
        return new Point((short)n,(short)(n>>16));
    }
    int TopHit(Point pt) {
        if(!IsZoomed(Handle) && pt.Y<D(5)) {
            if(pt.X<D(9))return HTTOPLEFT;
            if(pt.X>=ClientSize.Width-D(9))return HTTOPRIGHT;
            return HTTOP;
        }
        var p=new Point((int)(pt.X/scale),(int)(pt.Y/scale));
        int button=CaptionKey(p);
        if(button>=0)return button==1?HTMAXBUTTON:HTCLIENT;
        if(At(p)!=null)return HTCLIENT;
        return HTCAPTION;
    }
    protected override void WndProc(ref Message m) {
        if(fullPage!=null) {
            if(m.Msg==WM_NCHITTEST) {m.Result=(IntPtr)HTCLIENT;return;}
            if(m.Msg==WM_SYSCOMMAND && ((int)m.WParam&0xfff0)==SC_MAXIMIZE)return;
        }
        if(started && !ending && ((m.Msg==WM_SYSCOMMAND && ((int)m.WParam&0xfff0)==SC_MINIMIZE)
            || (m.Msg==5 && (int)m.WParam==1)))RememberFocus();
        if(m.Msg==0x46 && started && !ending) { // WM_WINDOWPOSCHANGING
            restoring=WindowState!=FormWindowState.Normal && !IsZoomed(m.HWnd) && !IsIconic(m.HWnd);
        }
        if(m.Msg==0x47 && restoring) { // WM_WINDOWPOSCHANGED
            try {base.WndProc(ref m);}
            finally {restoring=false;}
            return;
        }
        // Keep the system's side and bottom resize borders. Reclaim only the caption.
        if(m.Msg==WM_NCCALCSIZE && m.LParam!=IntPtr.Zero) {
            int left=Marshal.ReadInt32(m.LParam),top=Marshal.ReadInt32(m.LParam,4);
            base.WndProc(ref m);
            int frame=Math.Max(0,Marshal.ReadInt32(m.LParam)-left);
            Marshal.WriteInt32(m.LParam,4,top+(IsZoomed(m.HWnd)?frame:0));
            m.Result=IntPtr.Zero;
            return;
        }
        if(started && !ending) {
            if(m.Msg==WM_NCHITTEST) {
                var point=PointToClient(DecodePoint(m.LParam));
                if(point.X>=0 && point.X<ClientSize.Width && point.Y>=0 && point.Y<D(CaptionHeight)) {
                    m.Result=(IntPtr)TopHit(point);return;
                }
            }
            if(m.Msg==WM_NCMOUSEMOVE && (int)m.WParam==HTMAXBUTTON) {
                if(windowHover!=1){
                    var tracker=new MouseWatch{size=Marshal.SizeOf(typeof(MouseWatch)),flags=0x12,handle=m.HWnd};
                    TrackMouseEvent(ref tracker);
                }
                HoverKey(1);m.Result=IntPtr.Zero;return;
            }
            if(m.Msg==WM_NCMOUSELEAVE && windowHover==1) HoverKey(-1);
            if(m.Msg==WM_NCMOUSEMOVE && (int)m.WParam!=HTMAXBUTTON)HoverKey(-1);
            if((m.Msg==WM_NCLBUTTONDOWN || m.Msg==WM_NCLBUTTONDBLCLK) && (int)m.WParam==HTMAXBUTTON) {
                windowPress=1;Capture=true;HoverKey(1);m.Result=IntPtr.Zero;return;
            }
            if(m.Msg==WM_NCLBUTTONUP && windowPress==1) {
                windowPress=-1;Capture=false;HoverKey(-1);
                if((int)m.WParam==HTMAXBUTTON)WindowAction(1);
                m.Result=IntPtr.Zero;return;
            }
            if(m.Msg==WM_NCLBUTTONDBLCLK && (int)m.WParam==HTCAPTION) {
                WindowAction(1);m.Result=IntPtr.Zero;return;
            }
        }
        base.WndProc(ref m);
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        int pressed=windowPress;windowPress=-1;
        if(pressed<0 || ending || e.Button!=MouseButtons.Left)return;
        Capture=false;
        HoverKey(-1);
        if(CaptionKey(Pt(e))==pressed)WindowAction(pressed);
    }
    protected override void OnMouseCaptureChanged(EventArgs e) {
        base.OnMouseCaptureChanged(e);
        if(!Capture && windowPress!=-1){windowPress=-1;HoverKey(-1);}
    }
}
}
