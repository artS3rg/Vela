using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace Vela {
partial class Shell {
    // Let the browser engine resolve tab icons, including remotely hosted and dynamic icons.
    async void ReadSiteIcon(Page tab) {
        if(ending || tab.View==null)return;
        int generation=tab.Generation, request=++tab.IconRequest;
        try {
            var browser=tab.Web;
            if(!Nav.Valid(browser.Source) || string.IsNullOrEmpty(browser.FaviconUri)) return;
            var host=new Uri(browser.Source).IdnHost;
            using(var stream=await browser.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png)) {
                if(stream==null || ending || tab.Generation!=generation || tab.IconRequest!=request || tab.View==null)return;
                if(!Nav.Valid(browser.Source) || new Uri(browser.Source).IdnHost!=host)return;
                if(stream.CanSeek)stream.Position=0;
                using(var data=new MemoryStream()) {
                    stream.CopyTo(data);
                    if(data.Length==0 || data.Length>2097152)return;
                    data.Position=0;
                    using(var image=Image.FromStream(data,false,true)){
                        var icon=new Bitmap(image,new Size(D(16),D(16)));
                        tab.SiteIcon?.Dispose();
                        tab.SiteIcon=icon;
                        tab.IconHost=host;
                        var saved=state.Bookmarks.FirstOrDefault(b=>b.Url==tab.Url);
                        if(saved!=null) {
                            string pixels=PackIcon(icon);
                            if(saved.Icon!=pixels){saved.Icon=pixels;Save();}
                        }
                        Invalidate();
                    }
                }
            }
        } catch(Exception ex){DebugIcon(ex);}
    }
    static void DebugIcon(Exception ex) {
        System.Diagnostics.Debug.WriteLine(ex);
#if CHECKS
        File.AppendAllText(Path.Combine(Start.Folder,"icon-errors.txt"),ex.Message+"\n");
#endif
    }
    // The page can see only a boolean flag. No values are captured or sent to the host.
    const string EditGuard=@"(()=>{let edited=false;
    addEventListener('input',e=>{if(e.isTrusted)edited=true},true);
    addEventListener('change',e=>{if(e.isTrusted)edited=true},true);
    addEventListener('submit',e=>{if(e.isTrusted&&!e.defaultPrevented)edited=false},false);
    Object.defineProperty(window,'__velaKeepPage',{get:()=>edited||!!document.pictureInPictureElement||Array.from(document.querySelectorAll('audio,video')).some(m=>!m.paused&&!m.ended)})})();";
    // Even an initially empty window must be a real browsing context:
    // sign-in pages can navigate it later and use opener.postMessage().
    static bool EmptyWindow(string uri) =>
        String.IsNullOrEmpty(uri) || String.Equals(uri,"about:blank",StringComparison.OrdinalIgnoreCase);
    async void RequestWindow(Page source,CoreWebView2NewWindowRequestedEventArgs request) {
        request.Handled=true;
        if(ending || current!=source || source.OpeningChild || mode!=ScreenKind.Web || !request.IsUserInitiated)return;
        var url=request.Uri;
        if(!EmptyWindow(url) && !Nav.Valid(url))return;
        var deferral=request.GetDeferral();
        Page child=null;
        source.OpeningChild=true;
        try {
            var features=request.WindowFeatures;
            bool ephemeral=EmptyWindow(url) || features.HasSize || features.HasPosition || !features.ShouldDisplayToolbar;
            child=new Page{Url="about:blank",Title="Новое окно",Opener=source,Auxiliary=ephemeral,CreatedByPage=true};
            pages.Add(child);
            int generation=source.Generation,document=source.Document;
            bool Valid()=>!ending && source.Generation==generation && source.Document==document &&
                current==source && mode==ScreenKind.Web && pages.Contains(source) && pages.Contains(child);
            await Wake(child,request,Valid);
            if(!Valid() || child.View==null || child.Opening || !child.Attached)return;
            SelectTab(child,false);
        } catch(Exception ex) {
            System.Diagnostics.Debug.WriteLine(ex);
        } finally {
            source.OpeningChild=false;
            try {deferral.Complete();}catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
            if(child!=null && (!child.Attached || child.Opening) && pages.Remove(child)) {
                Release(child);child.ClearIcon();
                if(!ending && current==child && pages.Contains(source))SelectTab(source,false);
                if(!ending && current==source){Sync();Info("Не удалось открыть окно сайта");}
            }
        }
    }
    async Task Wake(Page t,CoreWebView2NewWindowRequestedEventArgs request=null,Func<bool> validRequest=null) {
        if(t.Opening || t.View!=null || t.Home || ending) return;
        t.Opening=true; t.Error="";
        int token=++t.Generation;
        bool Alive()=>!ending && t.Generation==token && pages.Contains(t);
        Sync();
        try {
            var view=await NewController();
            var env=view.CoreWebView2.Environment;
            if(!Alive()){view.Close();return;}
            view.IsVisible=false; view.Bounds=surface.ClientRectangle;
            view.DefaultBackgroundColor=Bg;
            t.View=view;
            var web=view.CoreWebView2;
            web.Settings.AreHostObjectsAllowed=false;
            web.Settings.IsWebMessageEnabled=false;
            ApplyProfile(web.Profile);
            web.PermissionRequested+=(s,e)=>RequestPermission(t,e);
            web.Settings.IsGeneralAutofillEnabled=false;
            web.Settings.IsStatusBarEnabled=true;
            web.Settings.AreBrowserAcceleratorKeysEnabled=true;
            web.Settings.IsZoomControlEnabled=true;
            web.Settings.IsSwipeNavigationEnabled=true;
            web.ContainsFullScreenElementChanged+=(s,e)=> {
                if(Alive())Later(()=>{if(Alive())FullPageChanged(t);});
            };
            view.AcceleratorKeyPressed+=(s,e)=>{
                if(e.KeyEventKind!=CoreWebView2KeyEventKind.KeyDown && e.KeyEventKind!=CoreWebView2KeyEventKind.SystemKeyDown)return;
                Keys key=(Keys)e.VirtualKey;
                if(GetKeyState(17)<0)key|=Keys.Control;
                if(GetKeyState(16)<0)key|=Keys.Shift;
                if(GetKeyState(18)<0)key|=Keys.Alt;
                if(IsCommand(key)) {
                    e.Handled=true;
                    if(e.PhysicalKeyStatus.WasKeyDown==0)Later(()=>Command(key));
                }
            };
            web.NewWindowRequested+=(s,e)=>{if(Alive())RequestWindow(t,e);else e.Handled=true;};
            web.WindowCloseRequested+=(s,e)=>{
                if(t.CreatedByPage && Alive())Later(()=>{if(Alive())ClosePage(t);});
            };
            web.LaunchingExternalUriScheme+=(s,e)=>{e.Cancel=true;};
            web.NavigationStarting+=(s,e)=>{
                if(!Alive()||(!Nav.Valid(e.Uri)&&!(t.CreatedByPage&&EmptyWindow(e.Uri)))){e.Cancel=true;return;}
                if(!e.IsRedirected){t.Blocked=0;t.Document++;}
                t.Loading=true;t.Protected=false;t.Error="";t.NextCheck=DateTime.MinValue;
                SetBudget(t,false);
                if(current==t)Invalidate();
            };
            web.FaviconChanged+=(s,e)=>{if(Alive())ReadSiteIcon(t);};
            web.SourceChanged+=(s,e)=>{
                if(!Alive())return;
                if(Nav.Valid(web.Source)) {
                    if(e.IsNewDocument) {
                        if(fullPage==t)ExitFullPage(false);
                        ClearVideo(t);
                    }
                    if(e.IsNewDocument || t.IconHost!=new Uri(web.Source).IdnHost)t.ClearIcon();
                    t.Url=web.Source;
                } else if(t.CreatedByPage&&EmptyWindow(web.Source)) {
                    t.Url="about:blank";t.Title="Новое окно";t.ClearIcon();
                }
                if(current==t)Sync();
            };
            web.DocumentTitleChanged+=(s,e)=>{
                if(!Alive())return;
                string title=Nav.Label(web.DocumentTitle);
                if(title=="")title=Nav.Valid(t.Url)?new Uri(t.Url).Host:"Новое окно";
                if(t.Title==title)return;
                t.Title=title;
                if(!t.Auxiliary && state.History.Count>0 && state.History[0].Url==t.Url)state.History[0].Title=t.Title;
                if(current==t)Sync();else Invalidate(new Rectangle(0,0,Width,D(43)));
            };
            web.NavigationCompleted+=(s,e)=>{
                if(!Alive())return;
                t.Loading=false;
                if(e.IsSuccess && Nav.Valid(web.Source)) {
                    t.Url=web.Source;
                    ReadSiteIcon(t);
                    t.AllowSleep=DateTime.UtcNow.AddSeconds(2);
                    if(!isPrivate && !t.Auxiliary && t.Url.Length<=8192) {
                        state.History.RemoveAll(a=>a.Url==t.Url);
                        state.History.Insert(0,new Item{Title=t.Title,Url=t.Url,Time=DateTime.Now});
                        if(state.History.Count>500)state.History.RemoveRange(500,state.History.Count-500);
                        Save();
                    }
                }
                Sync(); Later(()=>{Trim();Sample();});
            };
            web.IsDocumentPlayingAudioChanged+=(s,e)=>{if(Alive()){t.Audio=web.IsDocumentPlayingAudio;t.NextCheck=DateTime.MinValue;if(t.Audio)SetBudget(t,false);Invalidate();}};
            web.DownloadStarting+=(s,e)=>{
                if(!Alive()){e.Cancel=true;return;}
                var op=e.DownloadOperation;
                t.Downloads++;SetBudget(t,false);
                bool counted=true;
                op.StateChanged+=(sender,ev)=>{
                    if(counted && op.State!=CoreWebView2DownloadState.InProgress){counted=false;t.Downloads--; }
                };
            };
            web.ProcessFailed+=(s,e)=>{
                if(!Alive())return;
                bool lost=e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited;
                if(!lost && e.ProcessFailedKind!=CoreWebView2ProcessFailedKind.RenderProcessExited)return;
                Later(()=>{
                    if(!Alive()) return;
                    if(lost) {if(isolated!=null)isolated=null;else environment=null;}
                    Release(t);t.Error="Процесс страницы остановился";Sync();
                });
            };
            await ApplyCookies(web);
            if(!Alive())return;
            await web.AddScriptToExecuteOnDocumentCreatedAsync(EditGuard);
            if(!Alive())return;
            await ApplyFilterScript(t);
            if(!Alive())return;
            if(request!=null) {
                if(!validRequest())return;
                // The WebView must share the environment/profile and must not have navigated.
                request.NewWindow=web;
                t.Attached=true;
            }
            AdFilter.Register(web);
            web.WebResourceRequested+=(s,e)=>{
                if(!Alive()||!state.Block)return;
                if(Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out var req) && AdFilter.Matches(req)) {
                    e.Response=env.CreateWebResourceResponse(null,403,"Blocked by Vela","Cache-Control: no-store\r\nContent-Type: text/plain");
                    t.Blocked++; if(t.Blocked<=5)Invalidate();
                }
            };
            t.Opening=false;
            if(request==null)web.Navigate(t.Url);
            Sync();
            if(t==current && !address.Focused && mode==ScreenKind.Web)FocusPage();
        } catch(Exception ex) {
            if(!Alive())return;
            Release(t);
            t.Error=ex is CookiePolicyException?"Не удалось применить правила cookie. Обновите WebView2.":"Не удалось открыть страницу. Проверьте WebView2.";
#if CHECKS
            File.AppendAllText(Path.Combine(Start.Folder,"failure.txt"),ex.ToString()+"\n");
#endif
            System.Diagnostics.Debug.WriteLine(ex);
            Sync();
        }
    }
    bool Candidate(Page t) => t!=current && t!=pip && !t.OpeningVideo && !t.OpeningChild && !t.Auxiliary &&
        !pages.Any(child=>child.Opener==t && child.Auxiliary) && t.View!=null && !t.Opening && !t.Loading && !t.Keep && !t.Audio && t.Downloads==0;
    static void SetBudget(Page t,bool low) {
        if(t.View==null || t.Low==low)return;
        try {
            t.Web.MemoryUsageTargetLevel=low?CoreWebView2MemoryUsageTargetLevel.Low:CoreWebView2MemoryUsageTargetLevel.Normal;
            t.Low=low;
        } catch { } // Older runtimes can continue using normal memory management.
    }
    DateTime nextSample;
    void Maintenance() {
        if(ending)return;
        var now=DateTime.UtcNow;
        foreach(var tab in pages) {
            if(tab.View==null || tab.Opening || tab.Loading)continue;
            bool hidden=tab!=current || minimized || mode!=ScreenKind.Web;
            SetBudget(tab,hidden && tab!=pip && !tab.OpeningVideo && !tab.Audio && tab.Downloads==0 &&
                now>=tab.AllowSleep && (tab==current || (now-tab.Used).TotalSeconds>=5));
        }
        if(pages.Count>1)Trim();
        if(!minimized && (mode==ScreenKind.Memory || now>=nextSample))Sample();
    }
    bool trimming;
    async void Trim() {
        if(trimming||ending)return;
        trimming=true;
        try {
            var now=DateTime.UtcNow;
            if(!pages.Any(a=>Candidate(a) && now>=a.NextCheck))return;
            foreach(var t in pages.Where(Candidate).OrderBy(a=>a.Used).ToArray()) {
                if(ending || !Candidate(t) || t.Checking || now<t.NextCheck || (t.SiteIcon==null && now<t.AllowSleep))continue;
                if(!Over(t))continue;
                await TrySleep(t,false);
            }
        } finally {trimming=false;}
    }
    bool Over(Page t) {
        if(state.Minutes>0 && (DateTime.UtcNow-t.Used).TotalMinutes>=state.Minutes)return true;
        if(state.Limit<1)return false;
        // A slow background load should not evict a more recently selected tab.
        return pages.Where(a=>a.View!=null).OrderByDescending(a=>a==current)
            .ThenByDescending(a=>a.Used).Skip(state.Limit).Contains(t);
    }
    async Task TrySleep(Page t,bool manual) {
        if(!Candidate(t) || t.Checking) { if(manual)Info("Эта вкладка сейчас занята");return; }
        int token=t.Generation; var last=t.Used; t.Checking=true;
        try {
            var guard=t.Web.ExecuteScriptAsync("window.__velaKeepPage === false");
            var completed=await Task.WhenAny(guard,Task.Delay(1800));
            if(ending||token!=t.Generation||!Candidate(t)||last!=t.Used||(!manual&&!Over(t)))return;
            if(completed!=guard || await guard!="true") {
                t.Protected=true;t.NextCheck=DateTime.UtcNow.AddSeconds(20);
                if(manual)Info("Сохраняем ввод или воспроизведение");
                return;
            }
            Release(t);Sync();
        } catch { if(t.Generation==token){t.Protected=true;t.NextCheck=DateTime.UtcNow.AddSeconds(20);} }
        finally { if(t.Generation==token)t.Checking=false;Invalidate(); }
    }
    bool clearing;
    async void ClearHistory(){
        if(clearing)return;
        if(MessageBox.Show(this,"Удалить историю посещений Vela? Закладки и входы на сайты сохранятся.","История",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        clearing=true;
        try {
            state.History.Clear();Save();offset=0;Invalidate();
            await WithProfile(profile=>profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.BrowsingHistory));
            if(!ending)Info("История очищена");
        } catch {if(!ending)Info("Движок не смог очистить свою историю");}
        finally{clearing=false;}
    }
    async void Sample() {
        if(sampling||ending||minimized)return;
        sampling=true;
        try {
            long sum=Meter.Bytes(ownId);
            var other=isPrivate?normal:incognito;
            bool changed=false;
            var environment=CurrentEnvironment;
            if(environment!=null && environment.Status==TaskStatus.RanToCompletion && (pages.Any(t=>t.View!=null) || (other?.pages.Any(t=>t.View!=null)??false))) {
                if(trimming||pages.Any(t=>t.Opening))return;
                var read=environment.Result.GetProcessExtendedInfosAsync();
                if(await Task.WhenAny(read,Task.Delay(1600))!=read)return;
                var infos=await read;
                if(ending)return;
                var tabs=pages.Where(t=>t.View!=null && !t.Opening).ToList();
                var map=tabs.GroupBy(t=>t.Web.FrameId).Where(g=>g.Key!=0).ToDictionary(g=>g.Key,g=>g.First());
                var weights=new Dictionary<Page,long>();
                var seen=new HashSet<int>();
                foreach(var entry in infos) {
                    int id=(int)entry.ProcessInfo.ProcessId;
                    if(!seen.Add(id))continue;
                    long bytes=Meter.Bytes(id); if(bytes<0)continue;
                    if(sum>=0)sum+=bytes;
                    var owners=new HashSet<Page>();
                    foreach(var f in entry.AssociatedFrameInfos) {
                        var root=f;
                        for(int i=0;i<32 && root.ParentFrameInfo!=null;i++)root=root.ParentFrameInfo;
                        if(map.TryGetValue(root.FrameId,out var p))owners.Add(p);
                    }
                    foreach(var tab in owners) {
                        weights.TryGetValue(tab,out var old);
                        weights[tab]=old+bytes/owners.Count;
                    }
                }
                foreach(var t in tabs) {
                    var value=weights.ContainsKey(t)?weights[t]:-1;
                    if(Meter.Format(value)!=Meter.Format(t.Memory))changed=true;
                    t.Memory=value;
                }
            }
            var second=other?.CurrentEnvironment;
            if(second!=null && second!=environment && second.Status==TaskStatus.RanToCompletion && other.pages.Any(t=>t.View!=null))
                foreach(var process in second.Result.GetProcessInfos()) {
                    long bytes=Meter.Bytes((int)process.ProcessId);
                    if(sum>=0 && bytes>0)sum+=bytes;
                }
            nextSample=DateTime.UtcNow.AddSeconds(mode==ScreenKind.Memory?3:9);
            bool totalChanged=Meter.Format(total)!=Meter.Format(sum);
            total=sum;
            if(mode==ScreenKind.Memory && (changed||totalChanged))Invalidate();
            else {
                if(changed)Invalidate(new Rectangle(0,0,Width,D(43)));
                if(totalChanged && mode==ScreenKind.Web && current!=null && current.Home)Invalidate(new Rectangle(D(18),D(H-49),D(128),D(36)));
            }
        } catch (Exception ex) {
#if CHECKS
            File.AppendAllText(report,"counter "+ex+"\n");
#endif
            System.Diagnostics.Debug.WriteLine(ex);
        }
        finally {sampling=false;}
    }
}
}
