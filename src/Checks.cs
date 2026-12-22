#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
namespace Vela {
partial class Shell {
    string report=>Path.Combine(Start.Folder,"checks.txt");
    void Check(bool success,string label) {
        File.AppendAllText(report,(success?"PASS ":"FAIL ")+label+"\n");
        if(!success)throw new Exception(label);
    }
    async Task WaitFor(Func<bool> ready,int times=120) {
        while(times-->0 && !ready())await Task.Delay(100);
        if(!ready())throw new TimeoutException("Page or test state timed out. "+string.Join(" | ",pages.Select(t=>t.Title+" "+t.Caption+" "+t.Error)));
    }
    void Snapshot(string file) {
        using(var b=new Bitmap(ClientSize.Width,ClientSize.Height)) {
            using(var g=Graphics.FromImage(b)) {
                OnPaint(new PaintEventArgs(g,ClientRectangle));
                foreach(var field in new[]{address,search,proxyField}) if(field?.Visible==true){
                    TextRenderer.DrawText(g,field.Text==""?field.Hint:field.Text,field.Font,field.Bounds,field.Text==""?Mute:Ink,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
                }
            }
            b.Save(Path.Combine(Start.Folder,file+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    async Task RunChecks() {
        try {
            string root=Environment.GetEnvironmentVariable("VELA_FIXTURE");
            File.WriteAllText(report,"Checks\n");
            var connectionPhase=Environment.GetEnvironmentVariable("VELA_CONNECTION_TEST");
            if(!String.IsNullOrEmpty(connectionPhase)){await CheckConnection(root,connectionPhase);return;}
            var releasePhase=Environment.GetEnvironmentVariable("VELA_RELEASE_TEST");
            if(!String.IsNullOrEmpty(releasePhase)){await ReleaseChecks(releasePhase);return;}
            string extensionPhase=Environment.GetEnvironmentVariable("VELA_EXTENSION_TEST");
            if(!String.IsNullOrEmpty(extensionPhase)){await CheckExtensions(root,extensionPhase);return;}
            if(Environment.GetEnvironmentVariable("VELA_YOUTUBE_TEST")=="1") {await CheckYouTube();return;}
            if(Environment.GetEnvironmentVariable("VELA_POPUP_TEST")=="1") {await CheckPopups(root);return;}
            // Reserve a non-resolving test host for the native filter (checks builds only).
            if(requests.Length==0)Nav.Ads[Nav.Ads.Length-1]="vela-filter.invalid";
            if(Environment.GetEnvironmentVariable("VELA_VIDEO_TEST")=="1") {await CheckVideo(root);return;}
            if(Environment.GetEnvironmentVariable("VELA_PRIVACY_TEST")=="1") {await CheckPrivacy(root);return;}
            string phase=Environment.GetEnvironmentVariable("VELA_SESSION_TEST");
            if(!String.IsNullOrEmpty(phase)) {
                await CheckSession(phase,root);
                return;
            }
            if(requests.Length>0) {
                state.Limit=0;
                await WaitFor(()=>pages.All(t=>!t.Loading && t.SiteIcon!=null),240);
                await Task.Delay(750);
                Toggle(ScreenKind.Memory);await Task.Delay(400);Snapshot("sites");
                foreach(var t in pages) Check(t.SiteIcon!=null && t.IconHost==new Uri(t.Url).IdnHost,"favicon "+t.IconHost);
                Toggle(ScreenKind.Memory);state.Limit=3;Trim();
                await WaitFor(()=>pages.Count(t=>t.Sleeping)==3);
                Check(pages.All(t=>t.SiteIcon!=null),"favicons survive unloading");
                Toggle(ScreenKind.Memory);await Task.Delay(500);Snapshot("sleeping");
                File.AppendAllText(report,"DONE\n");
                return;
            }
            await Task.Delay(300);Snapshot("home");
            if(Environment.GetEnvironmentVariable("VELA_THEME_TEST")=="1")await TestFrame();
            Check(Nav.Parse("пример.рф",state.Engine).StartsWith("https://"),"domain");
            Check(state.Engine=="Google" && Nav.Parse("тест запрос",state.Engine)=="https://www.google.com/search?q="+Uri.EscapeDataString("тест запрос"),"Google default and Cyrillic query");
            var old=new State{Engine="Яндекс",Limit=5,SearchRevision=0};
            old.Bookmarks.Add(new Item{Url="https://example.org/",Title="test"});
            old.Save();
            var updated=State.Read();
            Check(updated.Engine=="Google" && updated.Limit==5 && updated.Bookmarks.Count==1,"v1 profile migration");
            updated.Engine="Яндекс";updated.Save();
            Check(State.Read().Engine=="Яндекс","later explicit choice persists");
            state.Save();
            Check(!Nav.Valid("javascript:alert(1)") && !Nav.Valid("file:///C:/test") && !Nav.Valid("https://example.com@evil.org"),"unsafe address rejection");
            Check(Nav.IsAd("foo.doubleclick.net")&&!Nav.IsAd("notdoubleclick.net"),"domain boundaries");
            Check(total>0,"native memory "+total);
            Toggle(ScreenKind.Settings);Snapshot("settings");Toggle(ScreenKind.Settings);
            state.Limit=3;state.Block=true;state.History.Clear();state.Bookmarks.Clear();
            Go(root+"/1");
            await WaitFor(()=>current.Title.StartsWith("Vela Test 1")&&!current.Loading);
            Check(current.Web!=null,"navigation, "+environment.Result.BrowserVersionString);
            var original=current;
            Mark();
            Check(State.Read().Bookmarks.Count==1,"bookmark file");
            if(Environment.GetEnvironmentVariable("VELA_THEME_TEST")=="1") {
                for(int i=2;i<=4;i++) {
                    var tab=Add(root+"/"+i);
                    await WaitFor(()=>tab.Title.StartsWith("Vela Test "+i) && !tab.Loading);
                }
                await WaitFor(()=>original.Sleeping);
                await Task.Delay(350);
                toast="";
                Toggle(ScreenKind.Memory);await Task.Delay(350);Snapshot("memory");
                Toggle(ScreenKind.Favorites);Snapshot("bookmarks");
                Toggle(ScreenKind.History);Snapshot("history");
                Check(pages.Count==4 && state.History.Count==4,"theme screens with four local pages");
                PressWindowButton(2);
                Check(ending,"window close button");
                File.AppendAllText(report,"DONE\n");
                return;
            }
            await current.Web.ExecuteScriptAsync("let a=new Image();a.src='https://ads.vela-filter.invalid/vela-dry-check.png';document.body.appendChild(a)");
            await WaitFor(()=>original.Blocked>0,40);
            Check(true,"ad request intercepted "+original.Blocked);
            for(int i=2;i<=5;i++) {
                var t=Add(root+"/"+i);
                await WaitFor(()=>t.Title.StartsWith("Vela Test "+i)&&!t.Loading);
            }
            await WaitFor(()=>pages.Count(t=>t.Sleeping)==2);
            Check(original.Sleeping,"LRU limit");
            Check(State.Read().History.Count==5,"history file");
            await Task.Delay(750);Sample();
            await WaitFor(()=>pages.Where(t=>!t.Sleeping).All(t=>t.Memory>0));
            Toggle(ScreenKind.Memory);await Task.Delay(300);toast="";Snapshot("memory");
            Check(pages.Where(t=>!t.Sleeping).All(t=>t.Memory>0),"renderer memory "+string.Join(", ",pages.Select(t=>t.Caption))+" total "+Meter.Format(total));
            original.Title="Waiting";
            SelectTab(original);
            await WaitFor(()=>original.Title.StartsWith("Vela Test 1")&&!original.Loading);
            Check(!original.Sleeping,"restore on click");
            original.Keep=true;
            var six=Add(root+"/6");
            await WaitFor(()=>six.Title.StartsWith("Vela Test 6")&&!six.Loading);
            state.Limit=1;Trim();
            await WaitFor(()=>pages.Count(t=>!t.Sleeping)<=2);
            Check(original.View!=null,"pin protection");
            original.Keep=false;
            await original.Web.ExecuteScriptAsync("let v=document.createElement('video');document.body.appendChild(v);Object.defineProperty(v,'paused',{value:false})");
            await TrySleep(original,false);
            Check(original.View!=null && original.Protected,"media guard");
            await original.Web.ExecuteScriptAsync("v.remove()");
            await TrySleep(original,false);
            Check(original.Sleeping,"release after media");
            Go(root+"/7");await WaitFor(()=>six.Title.StartsWith("Vela Test 7")&&!six.Loading);
            Back();await WaitFor(()=>six.Title.StartsWith("Vela Test 6")&&!six.Loading);
            Forward();await WaitFor(()=>six.Title.StartsWith("Vela Test 7")&&!six.Loading);
            Check(true,"back and forward");
            Command(Keys.Control|Keys.T); Check(current.Home,"new tab");
            Command(Keys.Control|Keys.W); Check(current==six,"close tab");
            Mark(); Toggle(ScreenKind.Favorites);Snapshot("bookmarks");
            Toggle(ScreenKind.History);Snapshot("history");
            Toggle(ScreenKind.History);
            Command(Keys.Control|Keys.T);
            await Task.Delay(200);
            BeginAddress();address.Text="https://example.org/";Submit(address);
            await WaitFor(()=>current.Title.Contains("Example Domain"),160);
            Check(current.Url.StartsWith("https://example.org/"),"public HTTPS test page");
            Add();
            search.Text="web browser";Submit(search);
            await WaitFor(()=>current.Web!=null && current.Web.Source.StartsWith("https://www.google.com/search?") && !current.Loading,200);
            Check(current.Web.Source.Contains("q=web%20browser")||current.Web.Source.Contains("q=web+browser"),"home search to Google");
            BeginAddress();address.Text="solar system";Submit(address);
            await WaitFor(()=>current.Web!=null && (current.Web.Source.Contains("q=solar%20system")||current.Web.Source.Contains("q=solar+system"))&&!current.Loading,200);
            Check(new Uri(current.Web.Source).Host=="www.google.com","omnibox search to Google");
            File.AppendAllText(report,"DONE\n");
        } catch(Exception e) {
            File.AppendAllText(report,e.ToString()+"\n"+string.Join("\n",pages.Select(t=>t.Title+" icon="+(t.SiteIcon!=null)+" uri="+t.Web?.FaviconUri)));
            if(requests.Length>0) {Toggle(ScreenKind.Memory);Snapshot("partial");}
        }
        finally {Close();}
    }
}
}
#endif
