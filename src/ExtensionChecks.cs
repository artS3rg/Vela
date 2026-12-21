#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Vela {
partial class Shell {
    async Task CheckExtensions(string root,string phase) {
        Check(Start.Folder.EndsWith("VelaData") && root.StartsWith("http://127.0.0.1:"),"isolated profile");
        string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture");
        const string marker="document.documentElement.dataset.velaFixture==='yes'";
        async Task Visit(string route,bool expected) {
            Go(root+"/"+route);
            await WaitFor(()=>current.Title==route && !current.Loading);
            Check((await current.Web.ExecuteScriptAsync(marker))==(expected?"true":"false"),route+" content script");
            await current.Web.ExecuteScriptAsync("fetch('/vela-test-banner').then(r=>document.title='allowed',()=>document.title='blocked');void 0");
            await WaitFor(()=>current.Title=="allowed" || current.Title=="blocked");
            Check(current.Title==(expected?"blocked":"allowed"),route+" declarativeNetRequest "+current.Title);
        }
        Check(DescribeExtension(Path.Combine(folder,"manifest.json")).Contains("http://127.0.0.1/*"),"preview shows site access");
        try {
            DescribeExtension(Path.Combine(folder,"invalid","manifest.json"));
            Check(false,"malformed manifest accepted");
        } catch(InvalidDataException){Check(true,"invalid manifest rejected");}
        Command(Keys.Control|Keys.Shift|Keys.E);
        await WaitFor(()=>mode==ScreenKind.Extensions && !extensionsBusy);
        Check(extensionError=="","profile extension list");
        if(phase=="install") {
            Check(extensions.Count==0,"no extensions by default");
            Snapshot("empty");
            await ManageExtensions(folder);
            Check(extensionError=="" && extensions.Count==1 && extensions[0].Enabled,"install from blank tab");
            toast="";Snapshot("extensions");
            Size=MinimumSize;LayoutNow();Snapshot("small");
            await Visit("installed",true);
            await ManageExtensions(item:extensions[0]);
            Check(extensionError=="" && !extensions[0].Enabled,"turn off");
            await Visit("disabled",false);
        } else if(phase=="resume") {
            Check(extensions.Count==1 && !extensions[0].Enabled,"disabled after restart");
            await ManageExtensions(item:extensions[0]);
            Check(extensionError=="" && extensions[0].Enabled,"turn on");
            await Visit("enabled",true);
            Command(Keys.Control|Keys.Shift|Keys.N);
            try {
                await WaitFor(()=>incognito?.current!=null);
                var other=incognito;
                other.Go(root+"/private");await WaitFor(()=>other.current.Title=="private" && !other.current.Loading);
                Check(await other.current.Web.ExecuteScriptAsync(marker)=="false","private window has no normal extension content script");
                other.Toggle(ScreenKind.Extensions);
                Check(!other.extensionsBusy && other.extensions.Count==0,"no private extension management");
            } finally {incognito?.Close();}
            await WaitFor(()=>incognito==null);
        } else if(phase=="remove") {
            Check(extensions.Count==1 && extensions[0].Enabled,"enabled after restart");
            await Visit("resumed",true);
            await ManageExtensions(item:extensions[0],remove:true);
            Check(extensionError=="" && extensions.Count==0,"remove");
            await Visit("removed",false);
            Check(File.Exists(Path.Combine(folder,"manifest.json")),"source folder intact");
            await CheckAdFilter();
        } else throw new Exception("Unknown phase");
        File.AppendAllText(report,"DONE\n");
    }

    async Task CheckAdFilter() {
        bool Match(string text)=>AdFilter.Matches(new Uri(text));
        Check(Match("https://www.youtube.com/pagead/a") && Match("https://www.youtube.com/get_midroll_info?x=1")
            && Match("https://m.youtube.com/api/stats/ads") && Match("https://youtube.googleapis.com/youtubei/v1/player/ad_break?x=1")
            && Match("https://www.youtube-nocookie.com/youtubei/v1/ads/foo") && Match("https://x.triplelift.com/a"),"ad domains and paths");
        Check(!Match("https://notyoutube.com/pagead/ad") && !Match("https://youtube.com.invalid/api/stats/ads")
            && !Match("https://www.youtube.com/youtubei/v1/player") && !Match("https://www.youtube.com/api/stats/adsense")
            && !Match("https://www.youtube.com/watch?v=/pagead/x") && !Match("https://r1.googlevideo.com/videoplayback")
            && !Match("https://nottriplelift.com/") && !Match("https://i.ytimg.com/vi/a"),"domain boundaries, player, media, thumbnails");
        var web=current.Web;
        Check(await web.ExecuteScriptAsync("!document.getElementById('vela-yt-style') && !Object.hasOwn(window,'ytInitialPlayerResponse')")=="true","no YouTube hooks on local origin");
        // Serve a local deterministic document in a clean test-only WebView.
        const string path="https://www.youtube.com/vela-filter-test";
        const string ad="https://www.youtube.com/pagead/vela-filter-test.gif";
        const string fixture=@"<!doctype html><meta charset=utf-8><title>wait</title>
<ytd-rich-item-renderer id='row'><ytd-ad-slot-renderer>Ad</ytd-ad-slot-renderer></ytd-rich-item-renderer>
<div id='movie_player'>Player</div><script>
var ytInitialPlayerResponse = {playabilityStatus:{status:'OK'},adPlacements:[1,2],playerAds:[1],adSlots:[1],streamingData:{formats:[{height:1080}]}};
const json=JSON.stringify({playerResponse:{videoDetails:{videoId:'a'},adPlacements:[1],playerAds:[2]}});
const parsed=JSON.parse(json).playerResponse;
new Response(json).json().then(r=>{
    window.probe=[ytInitialPlayerResponse.adPlacements.length,ytInitialPlayerResponse.playerAds.length,ytInitialPlayerResponse.adSlots.length,parsed.playerAds.length,r.playerResponse.adPlacements.length,
    getComputedStyle(document.getElementById('row')).display==='none',!!document.getElementById('movie_player').offsetHeight,ytInitialPlayerResponse.streamingData.formats[0].height,
    JSON.parse('{""adSlots"":[1]}').adSlots.length];
    document.title=location.search.slice(1);
});
</script>";
        var env=await GetEnvironment();
        web.AddWebResourceRequestedFilter(path+"*",CoreWebView2WebResourceContext.Document,CoreWebView2WebResourceRequestSourceKinds.All);
        web.WebResourceRequested+=(s,e)=>{
            if(e.Request.Uri.StartsWith(path,StringComparison.Ordinal))
                e.Response=env.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(fixture)),200,"OK","Cache-Control: no-store\r\nContent-Type: text/html; charset=utf-8");
            if(e.Request.Uri==ad && e.Response==null)
                e.Response=env.CreateWebResourceResponse(null,204,"No Content","Cache-Control: no-store");
        };
        async Task Visit(string key,bool on) {
            Go(path+"?"+key);
            await WaitFor(()=>current.Title==key&&!current.Loading);
            var result=await web.ExecuteScriptAsync("window.probe");
            Check(result==(on?"[0,0,0,0,0,true,true,1080,1]":"[2,1,1,1,1,false,true,1080,1]"),key+" response, CSS and media "+result);
            await web.ExecuteScriptAsync("fetch('"+ad+"').then(r=>document.title='status'+r.status);void 0");
            await WaitFor(()=>current.Title.StartsWith("status"));
            Check(current.Title==(on?"status403":"status204") && current.Blocked==(on?1:0),key+" native network rule and counter");
        }
        await Visit("on",true);
        UpdateProfile(false,state.SavePasswords);
        await Visit("off",false);
        UpdateProfile(true,state.SavePasswords);
        UpdateProfile(false,state.SavePasswords);
        UpdateProfile(true,state.SavePasswords);
        await WaitFor(()=>!current.FilterPending);
        await Visit("on-again",true);
    }
}
}
#endif
