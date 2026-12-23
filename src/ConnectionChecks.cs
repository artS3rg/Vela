#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Vela {
partial class Shell {
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SetActiveWindow(IntPtr window);
    // WebProxy bypasses loopback even when bypassOnLocal is false.
    sealed class FixtureProxy:IWebProxy {
        public Uri Endpoint;
        public ICredentials Credentials {get;set;}
        public bool IsBypassed(Uri uri)=>false;
        public Uri GetProxy(Uri uri)=>Endpoint;
    }
    void ClickShell(int x,int y) {
        Update();
        IntPtr point=Packed(new Point(D(x),D(y)));
        SendMessage(Handle,0x201,(IntPtr)1,point);
        SendMessage(Handle,0x202,IntPtr.Zero,point);
    }
    void ClickAddress()=>ClickShell(215,69);
    async Task CheckConnection(string root,string phase) {
        Check(Start.Portable && new Uri(root).IsLoopback,"isolated profile");
        bool direct=phase=="direct", system=phase=="system";
        string fake=Environment.GetEnvironmentVariable("VELA_TEST_SERVER");
        Check(new Uri(fake).IsLoopback,"loopback proxy");
        await Task.Delay(350);
        bool Idle()=>!editing && !address.Focused && !address.Visible && ActiveControl!=address && address.SelectionLength==0;
        Check(Idle(),"address inactive at startup");
        Check(DirectConnection==direct && state.PrivateCopy().NoProxy==direct,"connection mode");
        if(phase=="manual" || direct)Check(state.Proxy==fake,"preserved manual server");
        if(direct)Check(activeProxy=="","direct takes precedence");
        string expected=direct || system?"Direct":"Proxied";
        var handler=Download.Handler();
        Check(handler.UseProxy==!direct,"application download proxy mode");
        WebRequest.DefaultWebProxy=new FixtureProxy{Endpoint=new Uri(fake)};
        if(handler.UseProxy)handler.Proxy=WebRequest.DefaultWebProxy;
        using(var client=new HttpClient(handler)) {
            client.Timeout=TimeSpan.FromSeconds(5);
            string url=direct?root:"http://vela-transport.invalid";
            Check((await client.GetStringAsync(url+"/helper")).Contains(direct?"Direct":"Proxied"),"updates and extension transport "+(direct?"Direct":"Proxied"));
        }
        if(phase=="manual"){
            Check(current.Home && environment==null,"cold home");
            ClickShell(W-177,69);await WaitFor(()=>!networkBusy);
            Check(DirectConnection && environment==null && state.Proxy==fake,"disable on blank page without loading engine");
            ClickShell(W-177,69);await WaitFor(()=>!networkBusy);
            Check(!DirectConnection && environment==null && activeProxy==fake,"restore manual proxy on home");
        }
        if(current.Home)Go(root+"/page");
        await WaitFor(()=>current.Title==expected && !current.Loading);
        Check(Idle(),"page transport "+expected+" with inactive address");
        if(direct) {
            Check(current.Url==root+"/page","restored page after restart");
            Activate();await Task.Delay(150);
            ClickAddress();
            Check(editing && address.Focused && address.Text==current.Url,"edit only after click");
            address.Text="local draft";address.Select(4,0);
            using(var second=new Form{Size=new Size(220,100),Text="Vela test"}) {
                // Keep this focus test within our own UI thread even when another app is foreground.
                second.Show(this);SetActiveWindow(second.Handle);
                await WaitFor(()=>ActiveForm==second,35);
                await Task.Delay(150);
                Check(Idle(),"editing ends on deactivation");
                SetActiveWindow(Handle);await WaitFor(()=>ActiveForm==this,35);
                await Task.Delay(200);
                Check(Idle() && address.Text==current.Url,"switch back without focus");
                ClickAddress();
                Check(address.Focused && address.Text=="local draft" && address.SelectionStart==4,"resume draft only by click");
                EndAddress(false);
                second.Close();
            }
            await MinRestore();
            Check(Idle(),"address idle after minimize and restore");
            ClickAddress();
            address.Text=root+"/entered";Submit(address);
            await WaitFor(()=>current.Url==root+"/entered" && !current.Loading);
            Check(Idle(),"manual navigation releases address");
            var tab=current;Add();Check(Idle(),"new tab");
            SelectTab(tab);Check(Idle(),"switch tab");
            Toggle(ScreenKind.Settings);Toggle(ScreenKind.Settings);
            Check(Idle(),"settings return");
            Command(Keys.Control|Keys.Shift|Keys.N);
            try {
                await WaitFor(()=>incognito?.current!=null);
                var other=incognito;
                other.Go(root+"/private");await WaitFor(()=>other.current.Title==expected && !other.current.Loading);
                Check(!other.editing && !other.address.Focused,"private browsing direct without address focus");
                ToggleProxy();
                Check(!networkBusy && DirectConnection && State.Read().NoProxy,"prevent mixed routes with active InPrivate tabs");
            } finally {incognito?.Close();}
            await WaitFor(()=>incognito==null);
        }
        var original=current;
        var view=current.View;
        var browser=current.Web.BrowserProcessId;
        await current.Web.ExecuteScriptAsync("window.draft=document.body.appendChild(document.createElement('input'));draft.value='unsaved'");
        async Task Probe(string route,string name) {
            await WaitFor(()=>!networkBusy);
            Check(current==original && current.View==view && current.Web.BrowserProcessId==browser &&
                await current.Web.ExecuteScriptAsync("window.draft?.value==='unsaved'")=="true",name+" same tab, renderer state and browser");
            await current.Web.ExecuteScriptAsync("fetch('/probe/"+name+"',{cache:'no-store'}).then(r=>r.text()).then(s=>document.title='"+name+" '+new DOMParser().parseFromString(s,'text/html').title).catch(()=>document.title='"+name+" Error');void 0");
            await WaitFor(()=>current.Title.StartsWith(name+" "));
            Check(current.Title==name+" "+route,name+" fetch "+route);
        }
        async Task Switch(bool off,string route,string name) {
            ClickShell(W-177,69);
            await Probe(route,name);
            var saved=State.Read();
            using(var downloads=Download.Handler())Check(DirectConnection==off && saved.NoProxy==off && saved.Proxy==(system?"":fake) &&
                !address.Focused && !editing && downloads.UseProxy!=off,name+" mode saved, toolbar and downloads");
        }
        int w=Math.Min(850,W-78),x=(W-w)/2,y=TopBar+80+NavHeight(H);
        if(phase=="manual") {
            await Switch(true,"Direct","disabled");
            Command(Keys.Control|Keys.Shift|Keys.N);
            try {
                await WaitFor(()=>incognito?.current!=null);
                var other=incognito;
                other.Go(root+"/private");await WaitFor(()=>other.current.Title=="Direct" && !other.current.Loading);
                Check(other.current.Web.Profile.IsInPrivateModeEnabled && other.isolated!=null,"private follows changed route");
            } finally {incognito?.Close();}
            await WaitFor(()=>incognito==null);
            Activate();await Task.Delay(150);
            await Switch(false,"Proxied","enabled");
            using(var locked=File.Open(Path.Combine(Start.Folder,"settings.json"),FileMode.Open,FileAccess.Read,FileShare.Read)) {
                ClickShell(W-177,69);
                await Probe("Proxied","rollback");
                Check(!DirectConnection && !State.Read().NoProxy && state.Proxy==fake,"restore previous route after settings write failure");
            }
            SendMessage(Handle,0x204,(IntPtr)2,Packed(new Point(D(W-177),D(69))));
            Check(mode==ScreenKind.Network && proxyType==1 && proxyField.Visible,"right click proxy settings");
            ClickShell(x+42,y+18);
            Check(proxyType==DirectMode && !proxyField.Visible,"choose direct connection");
            ClickShell(x+w-80,y+73);
            await Probe("Direct","settings");
            var saved=State.Read();
            Check(saved.NoProxy && saved.Proxy==fake && DirectConnection,"settings apply and preserve server");
            Check((await current.Web.Profile.GetBrowserExtensionsAsync()).Any(e=>e.Id==ProxyExtension && BuiltIn(e.Id)),"internal network component");
            toast="";proxyMessage="";Snapshot("direct");
            Toggle(ScreenKind.Network);
            Toggle(ScreenKind.Settings);Update();Snapshot("settings");
            ClickShell(x+w-447,TopBar+45);
            Check(mode==ScreenKind.History,"history from settings");
            Command(Keys.Control|Keys.H);Check(mode==ScreenKind.Web,"history hotkey");
            Size=new Size(D(650),D(470));Toggle(ScreenKind.Settings);Update();Snapshot("small");
            ClickShell((W+Math.Min(850,W-78))/2-350,TopBar+45);
            Check(mode==ScreenKind.History,"history from compact settings");
        } else if(direct) {
            await Switch(false,"Proxied","resume");
            await Switch(true,"Direct","off");
            Toggle(ScreenKind.Network);
            Check(proxyType==DirectMode && !proxyField.Visible,"direct selection persisted");
            ClickShell(x+2*(w/5)+37,y+18);
            Check(proxyType==1 && proxyField.Visible && proxyField.Text==new Uri(fake).Authority,"manual address restored");
            proxyField.Text="invalid:0";ClickShell(x+w-80,y+73);
            Check(!networkBusy && DirectConnection && State.Read().Proxy==fake,"invalid manual entry leaves route intact");
            string socks=Environment.GetEnvironmentVariable("VELA_TEST_SOCKS");
            Check(new Uri(socks).IsLoopback,"loopback SOCKS5 fixture");
            foreach(string route in new[]{socks,"https://[::1]:443","http://127.0.0.1:80",fake}) {
                ChangeNetwork(false,route);await WaitFor(()=>!networkBusy);
                Check(activeProxy==route && State.Read().Proxy==route,"profile confirms "+new Uri(route).Scheme);
                if(route==socks)await Probe("Socks","socks");
            }
            ClickShell(x+(w/5)+37,y+18);
            ClickShell(x+w-80,y+73);
            await Probe("Direct","windows");
            Check(proxyType==0 && !State.Read().NoProxy && State.Read().Proxy=="","switch back to system");
        } else {
            Check(!DirectConnection && activeProxy=="" && State.Read().Proxy=="","system selection persisted");
            await Switch(true,"Direct","systemOff");
            await Switch(false,"Direct","systemOn");
        }
        Check(state.History.All(i=>!i.Url.StartsWith("chrome-extension:")),"no controller page in history");
        File.AppendAllText(report,"DONE\n");
        File.Copy(report,Path.Combine(Start.Folder,phase+"-checks.txt"),true);
    }
}
}
#endif
