using System;
using System.Drawing;
using System.Windows.Forms;

namespace Vela {
partial class Shell {
    Page fullPage;
    Rectangle windowBounds;
    FormWindowState windowState;
    FormBorderStyle windowBorder;

    // One WebView, one native window. Only their bounds change during playback.
    void FullPageChanged(Page tab) {
        if(tab.Web==null)return;
        if(!tab.Web.ContainsFullScreenElement) {
            if(fullPage==tab)ExitFullPage(false);
            return;
        }
        if(tab!=current || mode!=ScreenKind.Web || minimized || !surface.Visible) {
            LeaveDocument(tab);
            return;
        }
        if(fullPage!=null)return;
        var screen=Screen.FromHandle(Handle).Bounds;
        windowState=WindowState;
        windowBounds=windowState==FormWindowState.Normal?Bounds:RestoreBounds;
        windowBorder=FormBorderStyle;
        EndAddress(true);
        hint.Hide(this);
        windowHover=windowPress=-1;
        fullPage=tab;
        WindowState=FormWindowState.Normal;
        FormBorderStyle=FormBorderStyle.None;
        Bounds=screen;
        LayoutNow();
        FocusPage();
    }
    static async void LeaveDocument(Page tab) {
        try {
            await tab.Web.ExecuteScriptAsync("if(document.fullscreenElement)document.exitFullscreen().catch(()=>{})");
        } catch { } // The tab may already be navigating or closing.
    }
    void ExitFullPage(bool leaveDocument) {
        var tab=fullPage;
        if(tab==null)return;
        fullPage=null;
        if(leaveDocument)LeaveDocument(tab);
        bool hidden=WindowState==FormWindowState.Minimized;
        if(!hidden)WindowState=FormWindowState.Normal;
        FormBorderStyle=windowBorder;
        Bounds=windowBounds;
        if(!hidden)WindowState=windowState;
        LayoutNow();
    }
}
}
