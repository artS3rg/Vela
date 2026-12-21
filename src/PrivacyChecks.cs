#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Kind=Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind;
using Decision=Microsoft.Web.WebView2.Core.CoreWebView2PermissionState;
namespace Vela {
partial class Shell {
    async Task CheckPrivacy(string root) {
        Check(Start.Folder.EndsWith("VelaData"),"portable");
        Check(Origin("https://пример.рф:440/path")=="https://xn--e1afmkfd.xn--p1ai:440" && Origin("http://insecure.example")==null,"origins");
        Check(ProxyAddress("socks5://127.0.0.1:1080",out _) && ProxyAddress("https://[::1]:443",out _) &&
            new[]{"http://host:0","http://host:123456","ftp://test:80","http://a:444 --bad","http://user:pass@x:80","http://a:80/path"}.All(a=>!ProxyAddress(a,out _)),"proxy validation");
        Check(Nav.IsAd("data.google-analytics.com") && !Nav.IsAd("notgoogle-analytics.com") && !Nav.IsAd("google-analytics.com.test"),"tracker suffix filter");
        Check(!Hello.Required,"no Hello prompts by default");
        try { File.AppendAllText(report,"Windows Hello availability query complete: "+await Hello.Available()+"\n"); }
        catch(Exception e){ File.AppendAllText(report,"Windows Hello API error "+e.GetType().Name+"\n"); }
        if(Environment.GetEnvironmentVariable("VELA_LOCAL_PROXY")=="1") {
            Go("http://vela-proxy-test.invalid/ok");
            await WaitFor(()=>current.Title=="Vela local proxy");
            Check(true,"http proxy served isolated test domain");
            File.AppendAllText(report,"DONE\n");return;
        }
        Go(root+"/home");
        await WaitFor(()=>current.Title=="Local home"&&!current.Loading);
        var web=current.Web;
        var profile=web.Profile;
        Check(profile.IsPasswordAutosaveEnabled && !web.Settings.IsGeneralAutofillEnabled && !profile.IsInPrivateModeEnabled,"normal native password save/update, general forms off");
        Check(profile.PreferredTrackingPreventionLevel==CoreWebView2TrackingPreventionLevel.Strict,"strict prevention");
        UpdateProfile(false,false);
        Check(!web.Settings.IsPasswordAutosaveEnabled && profile.PreferredTrackingPreventionLevel==CoreWebView2TrackingPreventionLevel.None,"disable settings");
        await profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.PasswordAutosave);
        Check(true,"clear passwords on empty test profile");
        UpdateProfile(true,true);
        await profile.SetPermissionStateAsync(Kind.Camera,root,Decision.Deny);
        await profile.SetPermissionStateAsync(Kind.Geolocation,root,Decision.Deny);
        Toggle(ScreenKind.Permissions);await WaitFor(()=>!permissionBusy);
        Check(site==root && sites[site][0]==Decision.Deny && sites[site][2]==Decision.Deny,"view camera and geolocation denials");
        toast="";Snapshot("permissions");
        ReadPermissions(root,1,2);await WaitFor(()=>!permissionBusy);
        Check(sites[site][1]==Decision.Deny,"deny microphone");
        ReadPermissions(root,1,0);await WaitFor(()=>!permissionBusy);
        Check(sites[site][1]==Decision.Default,"restore ask");
        Toggle(ScreenKind.Passwords);Snapshot("passwords");
        Toggle(ScreenKind.Network);proxyType=3;PositionProxy();Snapshot("proxy");
        Toggle(ScreenKind.Privacy);toast="";Snapshot("privacy");
        Toggle(ScreenKind.Privacy);
        Check(await web.ExecuteScriptAsync("document.cookie.includes('primary=ok')")=="true","first-party cookie");
        await web.ExecuteScriptAsync("localStorage.setItem('test','regular')");
        state.Save();SaveSession();
        var original=File.ReadAllText(SessionPath);var settings=File.ReadAllText(Path.Combine(Start.Folder,"settings.json"));
        Command(Keys.Control|Keys.Shift|Keys.N);
        try {
            await WaitFor(()=>incognito?.current!=null);
            var p=incognito;
            Check(p.pages.Count==1 && p.current.Home,"private opens empty");
            p.Snapshot("private");
            p.Go(root+"/private");await WaitFor(()=>p.current.Title=="Private page"&&!p.current.Loading);
            Check(p.current.Web.Profile.IsInPrivateModeEnabled && !p.current.Web.Profile.IsPasswordAutosaveEnabled,"inprivate / autosave disabled");
            Check(await p.current.Web.ExecuteScriptAsync("document.cookie===''&&localStorage.getItem('test')===null")=="true","cookie and DOM storage separated");
            await p.current.Web.ExecuteScriptAsync("document.cookie='private=1';localStorage.setItem('test','private')");
            p.Mark();p.SaveSession();
            Check(p.state.History.Count==0 && p.state.Bookmarks.Count==1 && original==File.ReadAllText(SessionPath) && settings==File.ReadAllText(Path.Combine(Start.Folder,"settings.json")),"private history, bookmarks and session not written");
        } finally {incognito?.Close();}
        await WaitFor(()=>incognito==null);
        Check(await web.ExecuteScriptAsync("!document.cookie.includes('private=')&&localStorage.getItem('test')==='regular'")=="true","normal unchanged");
        Command(Keys.Control|Keys.Shift|Keys.N);
        try {
            await WaitFor(()=>incognito?.current!=null);
            var p=incognito;
            p.Go(root+"/private");await WaitFor(()=>p.current.Title=="Private page"&&!p.current.Loading);
            Check(await p.current.Web.ExecuteScriptAsync("document.cookie===''&&localStorage.getItem('test')===null")=="true","reopened private window has fresh storage");
        } finally {incognito?.Close();}
        await WaitFor(()=>incognito==null);
        UpdateProfile(false,true);
        Go(root.Replace("127.0.0.1","localhost")+"/seed");
        await WaitFor(()=>current.Title=="Cookie seeded"&&!current.Loading);
        Check(await web.ExecuteScriptAsync("document.cookie.includes('cross=yes')")=="true","cross-site fixture cookie seeded");
        async Task<string> Probe(bool block) {
            ChangeCookies(block);await WaitFor(()=>!changingCookies);
            Go(root+"/embed?block="+block);
            await WaitFor(()=>current.Title.StartsWith("Third party ")&&!current.Loading);
            File.AppendAllText(report,"block="+block+" -> "+current.Title+"\n");
            return current.Title;
        }
        var yes=await Probe(true);
        var no=await Probe(false);
        var again=await Probe(true);
        Check(yes=="Third party absent" && no=="Third party present" && again==yes,"cross-site cookies blocked, allowed, blocked again");
        UpdateProfile(true,true);
        File.AppendAllText(report,"DONE\n");
    }
}
}
#endif
