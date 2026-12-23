using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Kind=Microsoft.Web.WebView2.Core.CoreWebView2PermissionKind;
using Decision=Microsoft.Web.WebView2.Core.CoreWebView2PermissionState;

namespace Vela {
partial class Shell {
    internal static bool ProxyAddress(string input,out string address) {
        address="";
        if(String.IsNullOrEmpty(input))return true;
        if(input.Length>290 || !Regex.IsMatch(input,@"\A(?:http|https|socks5)://(?:[a-z0-9][a-z0-9.-]*|\[[a-f0-9:]+\]):[0-9]{1,5}\z",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase))return false;
        if(!Uri.TryCreate(input,UriKind.Absolute,out var uri) || uri.Port<1 || uri.Port>65535 ||
            uri.UserInfo!="" || uri.HostNameType==UriHostNameType.Basic || uri.HostNameType==UriHostNameType.Unknown)return false;
        address=uri.Scheme+"://"+uri.Host+":"+uri.Port;
        return true;
    }
    static Task profileClosing=Task.CompletedTask;
    // InPrivate ignores regular extension proxy settings. Keep sharing the engine
    // while its startup arguments still match. Otherwise start InPrivate with
    // the selected route in a separate data folder, without restarting normal tabs.
    static string startupRoute;
    Task<CoreWebView2Environment> isolated;
    Task<CoreWebView2Environment> CurrentEnvironment=>isolated??environment;
    static Task<CoreWebView2Environment> StartEnvironment(string folder) {
        if(!ProxyAddress(activeProxy,out var proxy))throw new InvalidOperationException("Проверьте адрес прокси");
        var opt=new CoreWebView2EnvironmentOptions{AreBrowserExtensionsEnabled=true,EnableTrackingPrevention=true};
        if(DirectConnection)opt.AdditionalBrowserArguments="--no-proxy-server";
        else if(proxy!="")opt.AdditionalBrowserArguments="--proxy-server="+proxy;
        return CoreWebView2Environment.CreateAsync(null,Path.Combine(Start.Folder,folder),opt);
    }
    async Task<CoreWebView2Environment> GetEnvironment() {
        await profileClosing;
        if(isolated!=null && !isolated.IsFaulted)return await isolated;
        if(environment==null || environment.IsFaulted) {
            startupRoute=RouteKey;
            syncProxy=Directory.Exists(ProxyFolder);
            environment=StartEnvironment("Profile");
        } else if(isPrivate && startupRoute!=RouteKey) {
            isolated=StartEnvironment("PrivateProfile");
            return await isolated;
        }
        return await environment;
    }
    async Task<CoreWebView2Controller> NewController() {
        await networkGate.WaitAsync();
        try {
            var env=await GetEnvironment();
            if(ending)throw new OperationCanceledException();
            if(isPrivate) {
                var options=env.CreateCoreWebView2ControllerOptions();
                options.ProfileName="VelaPrivate";options.IsInPrivateModeEnabled=true;
                return await env.CreateCoreWebView2ControllerAsync(surface.Handle,options);
            }
            var view=await env.CreateCoreWebView2ControllerAsync(surface.Handle);
            view.IsVisible=false;
            if(syncProxy) {
                try {await ApplyConnection(env,DirectConnection,activeProxy);syncProxy=false;}
                catch {view.Close();throw;}
            }
            return view;
        } finally {networkGate.Release();}
    }
    async Task WithProfile(Func<CoreWebView2Profile,Task> action) {
        var existing=pages.FirstOrDefault(t=>t.View!=null)?.View;
        if(existing!=null) {await action(existing.CoreWebView2.Profile);return;}
        var view=await NewController();
        var env=view.CoreWebView2.Environment;
        try {
            view.IsVisible=false;
            if(!ending)await action(view.CoreWebView2.Profile);
        } finally {
            // With a blank start page this may be the last controller. Starting
            // another while its browser process exits can lose the first Navigate.
            var other=isPrivate?normal:incognito;
            if(!ending && !pages.Any(t=>t.View!=null || t.Opening) &&
                !(other?.pages.Any(t=>t.View!=null || t.Opening)??false))
                profileClosing=WaitForProfileExit(env);
            view.Close();
        }
    }
    static async Task WaitForProfileExit(CoreWebView2Environment env) {
        var exited=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<CoreWebView2BrowserProcessExitedEventArgs> done=(s,e)=>exited.TrySetResult(true);
        env.BrowserProcessExited+=done;
        try {await Task.WhenAny(exited.Task,Task.Delay(3000));}
        finally {env.BrowserProcessExited-=done;}
    }
    void ApplyProfile(CoreWebView2Profile profile) {
        if(profile.IsInPrivateModeEnabled!=isPrivate)throw new InvalidOperationException();
        profile.IsPasswordAutosaveEnabled=!isPrivate && state.SavePasswords;
        profile.PreferredTrackingPreventionLevel=state.Block?CoreWebView2TrackingPreventionLevel.Strict:CoreWebView2TrackingPreventionLevel.None;
    }
    void UpdateProfile(bool filter,bool autosave) {
        bool oldBlock=state.Block,oldSave=state.SavePasswords;
        state.Block=filter;state.SavePasswords=!isPrivate && autosave;
        try {
            var tab=pages.FirstOrDefault(t=>t.View!=null);
            if(tab!=null)ApplyProfile(tab.Web.Profile);
            if(oldBlock!=filter)foreach(var page in pages.ToArray())
                if(page.View!=null && !page.Opening) _=ApplyFilterScript(page);
            Save();
            Info(oldBlock!=filter?(filter?"Фильтр включён · обновите страницу":"Фильтр выключен · обновите страницу"):"Настройки паролей изменены");
        } catch { state.Block=oldBlock;state.SavePasswords=oldSave;Info("Не удалось изменить настройки"); }
    }
    class CookiePolicyException : Exception {}
    // Browser-level controls per target. No debugging server or JS access to cookies.
    async Task ApplyCookies(CoreWebView2 web) {
        try {
            string flag=state.BlockCookies?"true":"false";
            if(state.BlockCookies)await web.CallDevToolsProtocolMethodAsync("Network.enable","{\"maxTotalBufferSize\":0,\"maxResourceBufferSize\":0,\"maxPostDataSize\":0}");
            await web.CallDevToolsProtocolMethodAsync("Network.setCookieControls",
                "{\"enableThirdPartyCookieRestriction\":"+flag+",\"disableThirdPartyCookieMetadata\":"+flag+",\"disableThirdPartyCookieHeuristics\":"+flag+"}");
            if(!state.BlockCookies)await web.CallDevToolsProtocolMethodAsync("Network.disable","{}");
        } catch {if(state.BlockCookies)throw new CookiePolicyException();}
    }
    bool changingCookies;
    async void ChangeCookies(bool block) {
        if(changingCookies || state.BlockCookies==block)return;
        changingCookies=true;
        state.BlockCookies=block;Save();Invalidate();
        bool failed=false;
        try {
            foreach(var t in pages.ToArray()) {
                if(t.View==null || ending)continue;
                int token=t.Generation;
                try {await ApplyCookies(t.Web);}
                catch {
                    if(t.Generation!=token || ending)continue;
                    failed=true;
                    Release(t);t.Error="Не удалось ограничить сторонние cookie. Обновите WebView2.";
                }
            }
        } finally {
            changingCookies=false;
            if(!ending){Sync();Info(failed?"Обновите WebView2":"Правило изменено · обновите страницы");}
        }
    }
    async void ErasePasswords() {
        if(isPrivate || clearing || verifying)return;
        if(MessageBox.Show(this,"Удалить все сохранённые в Vela пароли? Восстановить их будет нельзя. Текущие входы на сайты сохранятся.",
            "Пароли Vela",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(Hello.Required && !await VerifyHello("Удалить сохранённые пароли Vela"))return;
        clearing=true;
        try {
            await WithProfile(profile=>profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.PasswordAutosave));
            if(!ending)Info("Сохранённые пароли удалены");
        } catch {if(!ending)Info("Не удалось удалить пароли");}
        finally {clearing=false;}
    }
    static readonly Kind[] kinds={Kind.Camera,Kind.Microphone,Kind.Geolocation};
    static readonly string[] kindsText={"Камера","Микрофон","Геопозиция"};
    static readonly Decision[] decisions={Decision.Default,Decision.Allow,Decision.Deny};
    static string Origin(string input) {
        if(!Nav.Valid(input))return null;
        var u=new Uri(input);
        if(u.Scheme!="https" && !u.IsLoopback)return null;
        return u.GetComponents(UriComponents.SchemeAndServer,UriFormat.UriEscaped)
            .Replace(u.Host,u.HostNameType==UriHostNameType.IPv6?u.Host:u.IdnHost);
    }
    bool asking;
    void RequestPermission(Page tab,CoreWebView2PermissionRequestedEventArgs e) {
        int idx=Array.IndexOf(kinds,e.PermissionKind);
        if(idx<0)return;
        e.SavesInProfile=false;
        e.State=Decision.Deny;
        string origin=Origin(e.Uri);
        if(asking || ending || tab!=current || mode!=ScreenKind.Web || origin==null || origin!=Origin(tab.Web?.Source))return;
        int token=tab.Generation;
        var pending=e.GetDeferral();
        asking=true;
        BeginInvoke(new Action(()=>{
            try {
                bool Same()=>!ending && tab==current && token==tab.Generation && mode==ScreenKind.Web && origin==Origin(tab.Web?.Source);
                if(!Same())return;
                var answer=MessageBox.Show(this,origin+"\n\nРазрешить доступ к функции «"+kindsText[idx]+"»?\n\n"+
                    (isPrivate?"Ответ действует до закрытия приватного профиля.":"Vela запомнит ответ для этого сайта.")+
                    "\n«Отмена» отклонит только этот запрос.","Разрешения сайта · Vela",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
                if(!Same() || answer==DialogResult.Cancel)return;
                e.State=answer==DialogResult.Yes?Decision.Allow:Decision.Deny;
                e.SavesInProfile=true;
            } catch { }
            finally {asking=false;try {pending.Complete();}catch{}}
        }));
    }
    readonly SortedDictionary<string,Decision[]> sites=new SortedDictionary<string,Decision[]>(StringComparer.Ordinal);
    string site;
    bool permissionBusy;
    string permissionError="";
    async Task LoadPermissions(string prefer) {
        sites.Clear();
        var active=Origin(current?.Web?.Source);
        if(active!=null)sites[active]=new Decision[3];
        await WithProfile(async profile=>{
            var rules=await profile.GetNonDefaultPermissionSettingsAsync();
            foreach(var r in rules) {
                int i=Array.IndexOf(kinds,r.PermissionKind);
                var key=Origin(r.PermissionOrigin);
                if(i<0 || key==null)continue;
                if(!sites.ContainsKey(key))sites[key]=new Decision[3];
                sites[key][i]=r.PermissionState;
            }
        });
        site=prefer!=null && sites.ContainsKey(prefer)?prefer:active??sites.Keys.FirstOrDefault();
    }
    async void ReadPermissions(string change=null,int idx=0,int value=0) {
        if(permissionBusy)return;
        permissionBusy=true;permissionError="";Invalidate();
        try {
            if(change!=null)await WithProfile(p=>p.SetPermissionStateAsync(kinds[idx],change,decisions[value]));
            await LoadPermissions(change);
            if(change!=null && !ending)Info("Разрешение изменено · обновите сайт");
        } catch {permissionError="Не удалось получить разрешения. Проверьте WebView2.";}
        finally {permissionBusy=false;if(!ending)Invalidate();}
    }
}
}
