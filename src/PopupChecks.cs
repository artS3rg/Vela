#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Web.WebView2.Core;
namespace Vela {
partial class Shell {
    void PopLog(string msg) {File.AppendAllText(report,msg+"\n");}
    async Task PopClick(Page p,int x,int y) {
        foreach(string type in new[]{"mousePressed","mouseReleased"})
            await p.Web.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                "{\"type\":\""+type+"\",\"x\":"+x+",\"y\":"+y+",\"button\":\"left\",\"clickCount\":1}");
    }
    void PopEvents(Page p){
        p.Web.NewWindowRequested+=(s,e)=>PopLog("request host "+(Nav.Valid(e.Uri)?new Uri(e.Uri).IdnHost:"blank/other")+
            " click "+e.IsUserInitiated+" size "+e.WindowFeatures.HasSize+" toolbar "+e.WindowFeatures.ShouldDisplayToolbar);
    }
    async Task CheckPopups(string root){
        state.Limit=1;
        var parent=current;
        Go(root+"/start");
        await WaitFor(()=>parent.Web!=null && !parent.Loading && parent.Title=="Ready");
        PopEvents(parent);
        await Task.Delay(350);
        Check(pages.Count==1,"unsolicited window blocked");
        for(int i=0;i<2;++i){
            await PopClick(parent,40,30+60*i);
            await WaitFor(()=>pages.Count==2 && current!=parent && current.Title=="Callback" && !current.Loading);
            var child=current;
            Check(child.Auxiliary && child.Opener==parent && parent.View!=null,"same tab group, parent retained at limit 1");
            Check(await child.Web.ExecuteScriptAsync("!!window.opener")=="true","window.opener available");
            Check(await parent.Web.ExecuteScriptAsync("!!window.child&&!window.child.closed")=="true","returned window handle");
            Check(!Candidate(parent)&&!Candidate(child),"temporary tab and opener protected from unloading");
            Check(!state.History.Any(a=>a.Url.Contains("callback")),"temporary URL excluded from Vela history");
            Check(SaveSession()&&!File.ReadAllText(SessionPath).Contains("callback"),"temporary URL excluded from session");
            await PopClick(child,40,30);
            await WaitFor(()=>pages.Count==1 && current==parent && parent.Title=="Done"+(i+1));
            Check(await parent.Web.ExecuteScriptAsync("window.child.closed")=="true","postMessage, close, return to opener");
        }
        await PopClick(parent,40,150);
        await WaitFor(()=>pages.Count==2 && current!=parent && current.Title=="Regular");
        Check(!current.Auxiliary,"target blank opens a regular tab");
        ClosePage(current);
        await WaitFor(()=>current==parent && parent.Web!=null && !parent.Loading);
        await PopClick(parent,40,210);await Task.Delay(500);
        Check(pages.Count==1,"unsupported URI cannot open a new tab");
        PopLog("DONE");
    }
}
}
#endif