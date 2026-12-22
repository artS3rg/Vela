using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;

namespace Vela {
static class Download {
    static bool Allowed(Uri uri,bool store) {
        if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="")return false;
        string host=uri.IdnHost;
        return store ? host=="clients2.google.com" || host=="clients2.googleusercontent.com" ||
            host.EndsWith(".gvt1.com",StringComparison.Ordinal) || host.EndsWith(".googleusercontent.com",StringComparison.Ordinal)
            : host=="github.com" || host=="release-assets.githubusercontent.com" || host=="objects.githubusercontent.com";
    }

    internal static HttpClientHandler Handler()=>new HttpClientHandler {
        AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,UseProxy=!Shell.DirectConnection
    };
    public static async Task<byte[]> Bytes(string address,int limit,bool store=false) {
        var next=new Uri(address);
        using(var stop=new CancellationTokenSource(TimeSpan.FromSeconds(90)))
        using(var client=new HttpClient(Handler())) {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Vela/1.6 (Windows)");
            for(int step=0;step<6 && Allowed(next,store);step++) {
                using(var reply=await client.GetAsync(next,HttpCompletionOption.ResponseHeadersRead,stop.Token).ConfigureAwait(false)) {
                    if((int)reply.StatusCode>=300 && (int)reply.StatusCode<400 && reply.Headers.Location!=null) {
                        next=new Uri(next,reply.Headers.Location);
                        continue;
                    }
                    if(reply.StatusCode!=HttpStatusCode.OK)throw new IOException("HTTP "+(int)reply.StatusCode);
                    long length=reply.Content.Headers.ContentLength??0;
                    if(length>limit)throw new InvalidDataException();
                    using(var input=await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(var output=new MemoryStream((int)length)) {
                        var buffer=new byte[65536];
                        int n;
                        while((n=await input.ReadAsync(buffer,0,buffer.Length,stop.Token).ConfigureAwait(false))!=0) {
                            if(output.Length+n>limit)throw new InvalidDataException();
                            output.Write(buffer,0,n);
                        }
                        if(output.Length==0 || length>0 && output.Length!=length)throw new InvalidDataException();
                        return output.ToArray();
                    }
                }
            }
        }
        throw new InvalidDataException("Недопустимый адрес загрузки.");
    }
}

partial class Shell {
    bool storeBusy;
    string StorePage=>!isPrivate && mode==ScreenKind.Web && current!=null && current.View!=null &&
        !current.Loading && !current.Opening && !current.Auxiliary ? StorePackage.PageId(current.Url):null;
    internal static string StoreUrl(string id) {
        var runtime=Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString().Split(' ')[0];
        return "https://clients2.google.com/service/update2/crx?response=redirect&prodversion="+Version.Parse(runtime)+
            "&acceptformat=crx3&x=id%3D"+id+"%26installsource%3Dondemand%26uc";
    }
    async void InstallFromStore() {
        string id=StorePage;
        if(storeBusy || extensionsBusy || id==null || BuiltIn(id) || id!=StorePackage.PageId(current.Web?.Source))return;
        var origin=current;
        string folder=Path.Combine(Start.Folder,"Store",id+"-"+Guid.NewGuid().ToString("N"));
        bool keep=false;
        storeBusy=true;
        Invalidate();
        try {
            var bytes=await Download.Bytes(StoreUrl(id),48*1024*1024,true);
            if(ending || current!=origin || StorePage!=id)return;
            var manifest=await Task.Run(()=>StorePackage.Extract(bytes,id,folder));
            if(ending || current!=origin || StorePage!=id || extensionsBusy)return;
            string description="Chrome Web Store   ·   "+id+Environment.NewLine+DescribeExtension(manifest);
            if(!ConfirmExtension(description,true) || ending || current!=origin || StorePage!=id)return;
            await ManageExtensions(folder,storeId:id);
            keep=extensionError=="" && extensions.Any(e=>e.Id==id);
            if(!ending) {
                if(keep)Info("Установлено · Ctrl+Shift+E для управления");
                else MessageBox.Show(this,"WebView2 не смог загрузить это расширение. Проверьте совместимость.","Установка расширения");
            }
        } catch(Exception ex) {
            Debug.WriteLine(ex);
            if(!ending)MessageBox.Show(this,ex is NotSupportedException?ex.Message:
                ex is InvalidDataException?"Проверка пакета не пройдена. Установка отменена.":
                "Не удалось получить расширение из Chrome Web Store. Проверьте подключение и доступность расширения.",
                "Расширения Vela",MessageBoxButtons.OK,MessageBoxIcon.Information);
        } finally {
            if(!keep)try {if(Directory.Exists(folder))Directory.Delete(folder,true);}catch{}
            storeBusy=false;
            if(!ending)Invalidate();
        }
    }
}
}
