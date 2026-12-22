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
        bool direct=phase=="direct";
        string fake=Environment.GetEnvironmentVariable("VELA_TEST_SERVER");
        Check(new Uri(fake).IsLoopback,"loopback proxy");
        await Task.Delay(350);
        bool Idle()=>!editing && !address.Focused && !address.Visible && ActiveControl!=address && address.SelectionLength==0;
        Check(Idle(),"address inactive at startup");
        Check(DirectConnection==direct && state.PrivateCopy().NoProxy==direct,"connection mode");
        if(phase=="manual" || direct)Check(state.Proxy==fake,"preserved manual server");
        if(direct)Check(activeProxy=="","direct takes precedence");
        string expected=direct?"Direct":"Proxied";
        var handler=Download.Handler();
        Check(handler.UseProxy==!direct,"application download proxy mode");
        WebRequest.DefaultWebProxy=new FixtureProxy{Endpoint=new Uri(fake)};
        if(handler.UseProxy)handler.Proxy=WebRequest.DefaultWebProxy;
        using(var client=new HttpClient(handler)) {
            client.Timeout=TimeSpan.FromSeconds(5);
            string url=direct?root:"http://vela-transport.invalid";
            Check((await client.GetStringAsync(url+"/helper")).Contains(expected),"updates and extension transport "+expected);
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
                second.Show();second.Activate();
                await WaitFor(()=>ActiveForm==second,35);
                await Task.Delay(150);
                Check(Idle(),"editing ends on deactivation");
                Activate();await WaitFor(()=>ActiveForm==this,35);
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
            } finally {incognito?.Close();}
            await WaitFor(()=>incognito==null);
        }
        Toggle(ScreenKind.Network);
        Invalidate();Update();
        int w=Math.Min(850,W-78),x=(W-w)/2,y=TopBar+80+NavHeight(H);
        if(phase=="manual") {
            Check(proxyType==1 && proxyField.Visible,"legacy HTTP selection");
            ClickShell(x+42,y+18);
            Check(proxyType==DirectMode && !proxyField.Visible,"choose direct connection");
            ClickShell(x+w-80,y+73);
            var saved=State.Read();
            Check(saved.NoProxy && saved.Proxy==fake && NetworkPending && !DirectConnection,"save for restart");
            Snapshot("pending");
        } else if(direct) {
            Check(proxyType==DirectMode && !proxyField.Visible && !NetworkPending,"direct selection persisted");
            Snapshot("direct");
            ClickShell(x+2*(w/5)+37,y+18);
            Check(proxyType==1 && proxyField.Visible && proxyField.Text==new Uri(fake).Authority,"manual address restored");
            ClickShell(x+(w/5)+37,y+18);
            ClickShell(x+w-80,y+73);
            Check(proxyType==0 && !State.Read().NoProxy && State.Read().Proxy=="" && NetworkPending,"switch back to system");
        } else Check(proxyType==0 && !DirectConnection && !NetworkPending,"system selection persisted");
        File.AppendAllText(report,"DONE\n");
        File.Copy(report,Path.Combine(Start.Folder,phase+"-checks.txt"),true);
        if(direct) {
            Environment.SetEnvironmentVariable("VELA_CONNECTION_TEST","system");
            RestartAfterNetworkChange();
        }
    }
}
}
#endif
