using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

namespace Vela {
partial class Shell {
    // Stable public key identifies the same component even in a relocated portable profile.
    const string ProxyExtension="fcjfbknbkeldojlfeflmfnmahdcfbian";
    const string ProxyKey="MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA5oxDtMw3BJqIxb2dsKhHUio8nKkb9GMFsze0U5Pe6R4raS8ADowEFQbkHkR2jLX9X4/8RKz3urvnYV/97pie82UWFhDbRWgZWnmeKficqD++o8jzsl0OCQZyoxAwy4XJnP9yX5a59By3Z6o5K1TcYG7L0RY8JTt5++gqCmGgp6kH7ScsYeA7/BDJ472syYDTcxozrUTle7wb+giTc7uNW3qTe8rjxnBo5spV4JxtdUysjWUpbX+5rSMLPwY8fBn8enLDVf85kqFn6DBVCrwhEjeZR7JmKnVcBIPaDB4/L2Fj4LrkfXlKvcA/Eaj7XlBcHV1mkS+TmdnZPqLiGPf5TQIDAQAB";
    static string ProxyFolder=>Path.Combine(Start.Folder,"Network");
    static string ProxyConfig(bool direct,string address) {
        var json=new JavaScriptSerializer();
        if(direct || String.IsNullOrEmpty(address))return json.Serialize(new {mode=direct?"direct":"system"});
        if(!ProxyAddress(address,out var server))throw new ArgumentException();
        var uri=new Uri(server);
        string[] bypass=new string[0];
#if CHECKS
        if(Start.Portable && Environment.GetEnvironmentVariable("VELA_CONNECTION_TEST")!=null)bypass=new[]{"<-loopback>"};
#endif
        return json.Serialize(new {mode="fixed_servers",rules=new {
            singleProxy=new {scheme=uri.Scheme,host=uri.IdnHost,port=uri.Port},bypassList=bypass}});
    }
    static async Task InstallProxyControl(CoreWebView2Profile profile) {
        var manifest=new JavaScriptSerializer().Serialize(new {
            manifest_version=3,name="Vela Network",version="1.0",key=ProxyKey,
            permissions=new[]{"proxy"},action=new {default_popup="index.html"}
        });
        Directory.CreateDirectory(ProxyFolder);
        string path=Path.Combine(ProxyFolder,"manifest.json"),page=Path.Combine(ProxyFolder,"index.html");
        const string html="<!doctype html><title>Vela</title>";
        var existing=(await profile.GetBrowserExtensionsAsync()).FirstOrDefault(e=>e.Id==ProxyExtension);
        if(existing==null || !File.Exists(path) || File.ReadAllText(path)!=manifest ||
            !File.Exists(page) || File.ReadAllText(page)!=html) {
            File.WriteAllText(path,manifest);
            File.WriteAllText(page,html);
            existing=await profile.AddBrowserExtensionAsync(ProxyFolder);
        }
        if(existing.Id!=ProxyExtension)throw new InvalidOperationException("Unexpected network extension ID "+existing.Id);
        if(!existing.IsEnabled)await existing.EnableAsync(true);
    }
    async Task ApplyConnection(CoreWebView2Environment env,bool direct,string server) {
        var view=await env.CreateCoreWebView2ControllerAsync(surface.Handle);
        try {
            view.IsVisible=false;
            var web=view.CoreWebView2;
            web.Settings.AreHostObjectsAllowed=false;
            web.Settings.IsWebMessageEnabled=false;
            await InstallProxyControl(web.Profile);
            const string page="chrome-extension://"+ProxyExtension+"/index.html";
            var loaded=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            web.NavigationStarting+=(s,e)=>e.Cancel=e.Uri!=page;
            web.NavigationCompleted+=(s,e)=>loaded.TrySetResult(e.IsSuccess);
            web.Navigate(page);
            if(await Task.WhenAny(loaded.Task,Task.Delay(5000))!=loaded.Task || !await loaded.Task || web.Source!=page)
                throw new InvalidOperationException("Cannot load proxy page "+web.Source);
            string script=@"(config=>{
                const p=chrome.proxy.settings;
                window.statusProxy='pending';
                p.set({value:config,scope:'regular'},()=>{
                    if(chrome.runtime.lastError){window.statusProxy=chrome.runtime.lastError.message;return}
                    p.get({incognito:false}, v=>{
                        const actual=v?.value, a=actual?.rules?.singleProxy, b=config.rules?.singleProxy;
                        window.statusProxy=v?.levelOfControl==='controlled_by_this_extension' &&
                            actual?.mode===config.mode && (!b || (a?.host?.replace(/^\[|\]$/g,'')===b.host && a?.port===b.port && a?.scheme===b.scheme))
                            ?'ok':JSON.stringify(v);
                    });
                });
                return true;
            })("+ProxyConfig(direct,server)+")";
            if(await web.ExecuteScriptAsync(script)!="true")throw new InvalidOperationException("No proxy API");
            for(int i=0;i<100;i++) {
                await Task.Delay(25);
                string result=await web.ExecuteScriptAsync("window.statusProxy");
                if(result=="\"ok\"")return;
                if(result!="\"pending\"")throw new InvalidOperationException("Proxy status "+result);
            }
            throw new TimeoutException("Proxy control");
        } finally {view.Close();}
    }
    // Serialize the first navigation in a profile with changes made from the toolbar.
    static readonly SemaphoreSlim networkGate=new SemaphoreSlim(1,1);
    static bool networkBusy,syncProxy;
    static string RouteKey=>DirectConnection?"direct":activeProxy;
    static string RouteName=>DirectConnection?"без прокси":activeProxy==""?"системные настройки Windows":activeProxy;
    void ToggleProxy() {
        if(isPrivate) {Toggle(ScreenKind.Network);return;}
        ChangeNetwork(!DirectConnection,state.Proxy);
    }
    void NotifyRoute(string message) {
        if(ending)return;
        if(mode==ScreenKind.Network)proxyMessage=message;
        else Info(message);
        Invalidate();
    }
    async void ChangeNetwork(bool direct,string address) {
        if(networkBusy || isPrivate || ending)return;
        if(!ProxyAddress(address,out var server)) {NotifyRoute("Проверьте адрес прокси в настройках");return;}
        if(incognito!=null && (incognito.isolated!=null || incognito.pages.Any(p=>p.Opening || p.View!=null))) {
            NotifyRoute("Чтобы сменить подключение, закройте приватное окно");
            return;
        }
        networkBusy=true;
        proxyMessage="Переключаем подключение…";
        Invalidate();
        await networkGate.WaitAsync();
        bool applied=false;
        try {
            if(ending)return;
            if(pages.Any(p=>p.View!=null)) {
                applied=true;
                await ApplyConnection(await GetEnvironment(),direct,server);
            }
            string previous=state.Proxy;
            bool oldDirect=state.NoProxy;
            state.Proxy=server;
            state.NoProxy=direct;
            if(!state.Save()) {
                state.Proxy=previous;
                state.NoProxy=oldDirect;
                throw new IOException();
            }
            SetActiveNetwork(state);
            // No renderer on the start page. Reconcile a dormant profile before its next navigation.
            syncProxy=!applied && environment!=null;
            if(mode==ScreenKind.Network)ShowProxy();
            NotifyRoute(DirectConnection?"Прямое подключение без прокси":activeProxy==""?
                "Включены настройки Windows":"Прокси включён · "+activeProxy);
        } catch(Exception ex) {
#if CHECKS
            if(!(ex is IOException))File.AppendAllText(report,"network "+ex+"\n");
#endif
            System.Diagnostics.Debug.WriteLine(ex);
            if(applied) {
                try {await ApplyConnection(await GetEnvironment(),DirectConnection,activeProxy);}
                catch {
                    syncProxy=true;
                    NotifyRoute("Не удалось подтвердить режим. Проверьте настройки прокси");
                    return;
                }
            }
            NotifyRoute("Не удалось сменить подключение. Сохранён прежний режим");
        } finally {
            networkBusy=false;
            networkGate.Release();
            if(!ending)Invalidate();
            incognito?.Invalidate();
        }
    }
}
}
