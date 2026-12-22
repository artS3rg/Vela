using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Text;
using System.Diagnostics;
using System.Threading;
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:AssemblyTitle("Vela")]
[assembly:AssemblyProduct("Vela")]
[assembly:AssemblyDescription("Vela • мини-браузер")]
[assembly:AssemblyVersion("1.6.2.0")]

namespace Vela {
static class Start {
    internal static string Folder;
    internal static bool Portable,RestartForNetwork;
    internal static byte[] Resource(string name) {
        using (var src=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var dest=new MemoryStream()) { src.CopyTo(dest); return dest.ToArray(); }
    }
    static Assembly core;
    [STAThread] static void Main(string[] args) {
        // Use the OS TLS policy for GitHub and Google on .NET Framework.
        AppContext.SetSwitch("Switch.System.Net.DontEnableSchUseStrongCrypto",false);
        AppContext.SetSwitch("Switch.System.Net.DontEnableSystemDefaultTlsVersions",false);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try {
            bool portable=Portable=args.Contains("--portable");
            if(Releases.ApplyCommand(args))return;
            Folder=Path.Combine(portable?AppDomain.CurrentDomain.BaseDirectory:Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), portable?"VelaData":"VelaBrowser");
            Directory.CreateDirectory(Folder);
            using (var fileLock=new FileStream(Path.Combine(Folder,"active.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)) {
                AppDomain.CurrentDomain.AssemblyResolve += (s,e) => new AssemblyName(e.Name).Name=="Microsoft.Web.WebView2.Core" ? (core??(core=Assembly.Load(Resource("WebCore")))) : null;
                string dir=Path.Combine(Folder,"Runtime-1.0.4402.50");
                Directory.CreateDirectory(dir);
                string target=Path.Combine(dir,"WebView2Loader.dll");
                var loader=Resource("WebLoader");
                if (!File.Exists(target) || !File.ReadAllBytes(target).SequenceEqual(loader)) File.WriteAllBytes(target,loader);
                Run(dir,args);
            }
            if(RestartForNetwork) {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath,portable?"--portable":""){UseShellExecute=false})?.Dispose();
            }
        } catch(Exception e) {
#if CHECKS
            File.WriteAllText(Path.Combine(Folder,"failure.txt"),e.ToString());
#else
            MessageBox.Show("Не удалось запустить Vela. Если браузер уже открыт, перейдите в его окно.\n\n"+e.Message,"Vela",MessageBoxButtons.OK,MessageBoxIcon.Information);
#endif
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run(string dir,string[] args) {
        Microsoft.Web.WebView2.Core.CoreWebView2Environment.SetLoaderDllFolderPath(dir);
        var context=new ApplicationContext();
        Shell.Launch(context,args);
        Application.Run(context);
    }
}
public class Item {
    public string Icon {get;set;}
    public string Url {get;set;}
    public string Title {get;set;}
    public DateTime Time {get;set;}
}
public class State {
    public List<Item> Bookmarks {get;set;}=new List<Item>();
    public List<Item> History {get;set;}=new List<Item>();
    public int Limit {get;set;}=3;
    public bool Block {get;set;}=true;
    public bool BlockCookies {get;set;}=true;
    public bool SavePasswords {get;set;}=true;
    public string Proxy {get;set;}="";
    public bool NoProxy {get;set;}
    public State PrivateCopy()=>new State{Limit=Limit,Block=Block,BlockCookies=BlockCookies,
        SavePasswords=false,Proxy=Proxy,NoProxy=NoProxy,Minutes=Minutes,Engine=Engine,SearchRevision=1};
    public int Minutes {get;set;}=15;
    public string Engine {get;set;}="Google";
    public int SearchRevision {get;set;}
    static string FileName=>Path.Combine(Start.Folder,"settings.json");
    static JavaScriptSerializer Json()=>new JavaScriptSerializer {MaxJsonLength=16*1024*1024};
    public static State Read() {
        try {
            var s=Json().Deserialize<State>(File.ReadAllText(FileName));
            if (s.SearchRevision<1) {
                if(s.Engine=="Яндекс")s.Engine="Google";
                s.SearchRevision=1;
            }
            if(s.Engine!="Google" && s.Engine!="Яндекс" && s.Engine!="DuckDuckGo")s.Engine="Google";
            s.History.RemoveAll(a=>a==null||!Nav.Valid(a.Url));
            s.Bookmarks.RemoveAll(a=>a==null||!Nav.Valid(a.Url));
            return s;
        } catch { return new State {SearchRevision=1}; }
    }
    public bool Save() {
        try {
            string temp=FileName+".tmp";
            File.WriteAllText(temp,Json().Serialize(this),Encoding.UTF8);
            if(File.Exists(FileName)) File.Replace(temp,FileName,null);
            else File.Move(temp,FileName);
            return true;
        } catch {return false;}
    }
}
static class Nav {
    public static bool Valid(string input) {
        Uri u;
        return Uri.TryCreate(input,UriKind.Absolute,out u) && (u.Scheme=="http"||u.Scheme=="https") && !String.IsNullOrEmpty(u.Host) && String.IsNullOrEmpty(u.UserInfo);
    }
    public static string Parse(string text,string engine) {
        string v=text.Trim();
        if (v==""||v.Length>8192) return null;
        if (Valid(v)) return new Uri(v).AbsoluteUri;
        if (v.IndexOf("://",StringComparison.Ordinal)>=0 || System.Text.RegularExpressions.Regex.IsMatch(v,@"^(javascript|file|data|blob|vbscript|about|mailto|shell):",System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return null;
        if (!v.Any(char.IsWhiteSpace)) {
            Uri u;
            if (Uri.TryCreate("https://"+v,UriKind.Absolute,out u) && Valid(u.AbsoluteUri) && (u.IsLoopback||u.Host.Contains(".")||u.Host.Contains(":"))) {
                if (u.IsLoopback) return new Uri("http://"+v).AbsoluteUri;
                return u.AbsoluteUri;
            }
        }
        var endpoint=engine=="Яндекс"?"https://yandex.ru/search/?text=":engine=="DuckDuckGo"?"https://duckduckgo.com/?q=":"https://www.google.com/search?q=";
        return endpoint+Uri.EscapeDataString(v);
    }
    public static string Label(string title) {
        if(string.IsNullOrWhiteSpace(title)) return "";
        return new string(title.Where(c=>!char.IsControl(c)&&!(c>=0x202a&&c<=0x202e)&&!(c>=0x2066&&c<=0x2069)).Take(180).ToArray()).Trim();
    }
    // Domain boundaries matter. A similarly named site must not be blocked.
    public static readonly string[] Ads=(@"doubleclick.net googlesyndication.com googleadservices.com
googletagservices.com adservice.google.com adservice.google.ru adfox.ru adfox.com
an.yandex.ru yabs.yandex.ru ad.mail.ru ads.vk.com ads.yahoo.com ads.linkedin.com
ads-twitter.com adsrvr.org adform.net adroll.com adriver.ru
adsystem.com amazon-adsystem.com adnxs.com rubiconproject.com pubmatic.com
openx.net openx.com casalemedia.com indexww.com smartadserver.com media.net
moatads.com scorecardresearch.com advertising.com adzerk.net criteo.com
criteo.net taboola.com outbrain.com mgid.com revcontent.com yieldmo.com
trafficjunky.net propellerads.com popads.net chartboost.com unityads.unity3d.com
adnxs-simple.com bingads.microsoft.com
ads.youtube.com serving-sys.com admanmedia.com admixer.net
ads.betweendigital.com adhigh.net auctioneer.tech
google-analytics.com analytics.google.com googletagmanager.com
mc.yandex.ru mc.yandex.com mc.webvisor.org top.mail.ru top100.rambler.ru counter.yadro.ru
counter.rambler.ru counter.liveinternet.ru stats.wp.com pixel.wp.com hotjar.com hotjar.io
api.mixpanel.com cdn.mxpnl.com api.amplitude.com api2.amplitude.com clarity.ms
bat.bing.com analytics.tiktok.com snap.licdn.com
cdn.segment.com api.segment.io cdn.heapanalytics.com rs.fullstory.com edge.fullstory.com
quantserve.com imrworldwide.com demdex.net omtrdc.net 2o7.net bluekai.com
everesttech.net mathtag.com rlcdn.com tapad.com bidswitch.net contextweb.com
smartclip.net teads.tv yieldlab.net adriver.com exoclick.com adsterra.com
popcash.net doubleverify.com adresult.jp adserver.org adtech.de adtechus.com
rtbhouse.com adlooxtracking.com adsafeprotected.com lijit.com sovrn.com
doubleclick.com 2mdn.net adservice.google.co.uk adservice.google.de adservice.google.fr
adsafeprotected.net adextent.com aaxads.com aps.amazon.com
adnxs.net adition.com adkernel.com admatic.com.tr admanmedia.es admarketplace.net
adpushup.com adscale.de adskeeper.com adtelligent.com adup-tech.com adx1.com
an.yandex.com ads.tiktok.com ads.reddit.com
ads-api.twitter.com ads.pinterest.com connectad.io
creativecdn.com disqusads.com districtm.io e-planning.net ezoic.net
freewheel.tv fwmrm.net gumgum.com imasdk.googleapis.com innovid.com
ipredictive.com kargo.com lkqd.net loopme.me pagead.l.google.com
prebid.media pubnative.net sharethrough.com
spotxchange.com spotx.tv springserve.com stickyadstv.com synacd.com
tremorhub.com triplelift.com turn.com undertone.com unrulymedia.com
videoamp.com vidazoo.com viantinc.com yieldmanager.com zeotap.com").Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
    public static bool IsAd(string host) {
        host=host.TrimEnd('.');
        foreach(string rule in Ads) {
            int boundary=host.Length-rule.Length;
            if((boundary==0 || boundary>0 && host[boundary-1]=='.') && host.EndsWith(rule,StringComparison.OrdinalIgnoreCase))return true;
        }
        return false;
    }
}
static class Meter {
    [StructLayout(LayoutKind.Sequential)] struct Counters {
        public uint Size,Faults;
        public ulong PeakWS,WS,PeakPP,PP,PeakNP,NP,Page,PeakPage,Commit,PrivateWS,Shared;
    }
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr h,ref Counters c,int size);
    public static long Bytes(int id) {
        IntPtr h=OpenProcess(0x1000,false,id);
        if(h==IntPtr.Zero) return -1;
        try {
            var c=new Counters {Size=(uint)Marshal.SizeOf(typeof(Counters))};
            if(GetProcessMemoryInfo(h,ref c,(int)c.Size) && c.PrivateWS>0 && c.PrivateWS <= c.WS) return (long)c.PrivateWS;
            return -1;
        } finally {CloseHandle(h);}
    }
    public static string Format(long bytes) => bytes<0?"—":Math.Round(bytes/1048576d)+" МБ";
}
}
