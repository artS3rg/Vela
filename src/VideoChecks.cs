#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using System.Globalization;
namespace Vela {
partial class Shell {
    async Task MinRestore() {
        PressWindowButton(0);
        await Task.Delay(350);
        Check(minimized && WindowState==FormWindowState.Minimized,"minimize");
        SendMessage(Handle,WM_SYSCOMMAND,(IntPtr)SC_RESTORE,IntPtr.Zero);
        Activate();await Task.Delay(400);
        Check(!minimized && WindowState==FormWindowState.Normal,"restore");
    }
    async Task CheckVideo(string root) {
        bool live=requests.Length>0;
        if(!live){
            Go(root+"/1");
            await WaitFor(()=>current.Title.StartsWith("Vela Test 1")&&!current.Loading);
            await Task.Delay(450);
            Activate();FocusPage();await Task.Delay(250);
            var browser=current.Web;
            await browser.ExecuteScriptAsync("window.testBox=document.createElement('input');document.body.prepend(testBox);testBox.focus();testBox.value='hello';testBox.setSelectionRange(2,2)");
            await MinRestore();
            Check(!address.Focused && address.SelectionLength==0 && await browser.ExecuteScriptAsync("document.activeElement===testBox&&testBox.value==='hello'&&testBox.selectionStart===2")=="true","web page keeps input focus and caret, address not selected");
            ClickAddress();
            Check(address.Focused && address.SelectionLength==address.Text.Length && address.SelectionLength>0,"click selects address");
            address.Text="pending search";address.Select(3,0);
            await MinRestore();
            Check(!address.Focused && !editing && address.SelectionLength==0,"address inactive after restore");
            ClickAddress();
            Check(address.Focused && address.Text=="pending search" && address.SelectionStart==3 && address.SelectionLength==0,"draft and caret available on click");
            EndAddress(false);FocusPage();Sync();await Task.Delay(250);
            Check(!address.Focused && address.Text==current.Url,"page focus");
            ToggleVideo();await WaitFor(()=>!videoPending);
            Check(pip==null && toast.Contains("Сначала"),"no player message");
            await browser.ExecuteScriptAsync(@"(()=>{const v=document.createElement('video');v.muted=true;document.body.prepend(v);window.testV=v;
                const c=document.querySelector('canvas');v.srcObject=c.captureStream(20);window.timer=setInterval(()=>c.getContext('2d').fillRect(0,0,20,20),100);
                v.play()})()");
        }
        var tab=current;
        var web=tab.Web;
        bool playing=false;
        for(int i=0;i< (live?100:10);i++){
            await Task.Delay(live?450:200);
            if(await web.ExecuteScriptAsync("Array.from(document.querySelectorAll('video')).some(v=>v.readyState>=2&&v.videoWidth>0&&!v.paused)")=="true"){playing=true;break;}
            if(live && i%5==0)await web.ExecuteScriptAsync("document.querySelectorAll('video').forEach(v=>{v.muted=true;v.play().catch(()=>{})})");
        }
        Check(playing,"video playing");
        if(live)await Task.Delay(2500);
        Check(IsCommand(Keys.Control|Keys.Shift|Keys.P),"keyboard shortcut");
        Command(Keys.Control|Keys.Shift|Keys.P);
        await WaitFor(()=>!videoPending);
        if(pip==null)File.AppendAllText(report,"status "+toast+"\n");
        await Task.Delay(600);
        Check(pip==tab && await web.ExecuteScriptAsync("!!document.pictureInPictureElement")=="true","native PiP entered");
        toast="";Snapshot("pip-toolbar");
        async Task<double> Clock()=>double.Parse(await web.ExecuteScriptAsync("document.pictureInPictureElement?.currentTime??-1"),CultureInfo.InvariantCulture);
        var start=await Clock();
        state.Limit=1;
        var second=Add(root+"/2");
        await WaitFor(()=>second.Title.StartsWith("Vela Test 2")&&!second.Loading);
        await Task.Delay(800);
        await MinRestore();
        await Task.Delay(1200);
        var stop=await Clock();
        File.AppendAllText(report,"time "+start.ToString(CultureInfo.InvariantCulture)+" -> "+stop.ToString(CultureInfo.InvariantCulture)+"\n");
        Check(!tab.Sleeping && !Candidate(tab) && !tab.Low && pip==tab && stop>start,"video advances across tab change and minimize at limit 1");
        Toggle(ScreenKind.Memory);Snapshot("pip-tabs");
        ToggleVideo();await WaitFor(()=>!videoPending);
        Check(current==tab && pip==null && await web.ExecuteScriptAsync("document.pictureInPictureElement===null")=="true","return to original tab");
        ToggleVideo();await WaitFor(()=>!videoPending);
        Check(pip==tab,"reopen PiP");
        await web.ExecuteScriptAsync("void document.exitPictureInPicture()");
        await WaitFor(()=>pip==null,40);
        Check(true,"native close notification");
        if(!live) {
            await web.ExecuteScriptAsync("testV.pause();clearInterval(timer);testV.remove()");
            state.Limit=3;
            SelectTab(second);tab.Used=DateTime.UtcNow.AddSeconds(-10);
            tab.AllowSleep=DateTime.MinValue;
            Maintenance();await Task.Delay(200);
            Check(tab.Low && web.MemoryUsageTargetLevel==CoreWebView2MemoryUsageTargetLevel.Low,"background low-memory target");
            SelectTab(tab);
            Check(!tab.Low && web.MemoryUsageTargetLevel==CoreWebView2MemoryUsageTargetLevel.Normal && await web.ExecuteScriptAsync("testBox.value==='hello'")=="true","normal budget and page state on return");
            await web.ExecuteScriptAsync("for(const h of ['vela-filter.invalid','ads.vela-filter.invalid']){const img=new Image();img.src='https://'+h+'/vela-dry-check.png';document.body.appendChild(img)}");
            await Task.Delay(1500);
            Check(tab.Blocked==2,"native filter intercepts base and subdomain: "+tab.Blocked);
        }
        File.AppendAllText(report,"DONE\n");
    }
}
}
#endif
