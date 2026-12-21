using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace Vela {
static class AdFilter {
    public static readonly string Script=Encoding.UTF8.GetString(Start.Resource("YouTubeFilter"));
    static readonly string[] services={"youtube.com","youtube-nocookie.com","youtube.googleapis.com"};
    static readonly string[] paths={"/pagead/","/api/stats/ads","/get_midroll_info","/youtubei/v1/player/ad_break","/youtubei/v1/ads"};
    static bool Under(string host,string root) =>
        host.Equals(root,StringComparison.OrdinalIgnoreCase) || host.EndsWith("."+root,StringComparison.OrdinalIgnoreCase);

    public static bool Matches(Uri uri) {
        if(uri.Scheme!="https" && uri.Scheme!="http")return false;
        string host=uri.IdnHost.TrimEnd('.');
        if(Nav.IsAd(host))return true;
        foreach(var service in services) {
            if(!Under(host,service))continue;
            string path=uri.AbsolutePath;
            foreach(var prefix in paths) {
                if(path.StartsWith(prefix,StringComparison.Ordinal) &&
                    (prefix.EndsWith("/") || path.Length==prefix.Length || path[prefix.Length]=='/'))return true;
            }
        }
        return false;
    }

    public static void Register(CoreWebView2 web) {
        // Native preselection. Recheck host and path before blocking a match.
        void Rule(string pattern) => web.AddWebResourceRequestedFilter(pattern,
            CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
        foreach(string host in Nav.Ads)Rule("*://*"+host+"/*");
        foreach(var service in services)
            foreach(var path in paths)Rule("*://*"+service+path+"*");
    }
}
partial class Shell {
    // One registration per WebView. A rapid on/off change during AddScript is
    // resolved against the latest setting, even while a tab is waking up.
    async Task ApplyFilterScript(Page tab) {
        if(tab.FilterPending)return;
        var web=tab.Web;
        int token=tab.Generation;
        tab.FilterPending=true;
        try {
            if(state.Block && tab.FilterId==null) {
                string id=await web.AddScriptToExecuteOnDocumentCreatedAsync(AdFilter.Script);
                if(ending || tab.Generation!=token)return;
                tab.FilterId=id;
            }
            if(!state.Block && tab.FilterId!=null) {
                web.RemoveScriptToExecuteOnDocumentCreated(tab.FilterId);
                tab.FilterId=null;
            }
        } catch {
            if(!ending && token==tab.Generation)Info("Не удалось обновить фильтр YouTube. Откройте вкладку заново.");
        } finally { if(token==tab.Generation)tab.FilterPending=false; }
    }
}
}
