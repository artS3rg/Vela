#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace Vela {
partial class Shell {
    async Task ReleaseChecks(string phase) {
        Check(Start.Portable && Start.Folder.EndsWith("VelaData"),"portable");
        if(phase=="update" || phase=="online") {
            string signed=phase=="online"?Encoding.ASCII.GetString(await Releases.Latest()):File.ReadAllText(Path.Combine(Start.Folder,"Vela.update"));
            Version v=Releases.Verify(signed);
            var app=phase=="online"?await Releases.Fetch(v):File.ReadAllBytes(Path.Combine(Start.Folder,"Vela.next"));
            Check(Releases.Verify(signed,app)==v,"verified release "+v);
            void Reject(string text,byte[] file) {
                try { Releases.Verify(text,file); }
                catch(Exception) {Check(true,"tampering rejected");return;}
                Check(false,"accepted altered release");
            }
            Reject(signed.Replace(v.ToString(),"9.9.9.9"),app);
            app[200]^=1; Reject(signed,app);app[200]^=1;
            if(phase=="update") {
                Check(v>Releases.Running,"upgrade from "+Releases.Running);
                newProgram=app;newManifest=signed;
            } else Check(v==Releases.Running,"up to date");
            File.AppendAllText(report,"DONE\n");return;
        }
        Check(current.Home && current.View==null,"home");
        string[] names={"YouTube","SoundCloud","Twitch","GitHub","Википедия","Карты","Новости","Почта","Музыка","Десятая"};
        string[] hosts={"youtube.com","soundcloud.com","twitch.tv","github.com","wikipedia.org","maps.google.com","news.example.org","mail.example.org","music.example.org","example.org"};
        for(int i=0;i<names.Length;i++)state.Bookmarks.Add(new Item{Url="https://"+hosts[i]+"/",Title=names[i]});
        Sync();Snapshot("home");
        Check(hits.Count(h=>h.Tip.Contains("\nhttps://"))==9 && current.View==null,"nine home links without WebView");
        hits.Single(h=>h.Tip=="Следующие закладки").Click();Snapshot("page");
        Check(hits.Any(h=>h.Tip.StartsWith(names[9])),"bookmark pagination");
        homePage=0;
        var original=Size;Size=MinimumSize;LayoutNow();Snapshot("small");
        Check(hits.Any(h=>h.Tip.StartsWith(names[0])),"compact bookmarks");
        Size=original;LayoutNow();
        Toggle(ScreenKind.Settings);Snapshot("settings");Toggle(ScreenKind.Settings);
        const string id="ddkjiahejlhfcafbddmgiahcphecmpfh";
        const string url="https://chromewebstore.google.com/detail/ublock-origin-lite/"+id;
        Check(StorePackage.PageId(url+"?hl=ru")==id && StorePackage.PageId(url.Replace(".com/",".com.fake/"))==null &&
            StorePackage.PageId(url.Replace("https:","http:"))==null && StorePackage.PageId(url+"/other")==null,"store origin and ID");
        string root=Path.Combine(Start.Folder,"Store",id);
        foreach(var bad in new[]{"../bad","/root","folder\\file","C:/file","f:1","x/./a","f./a","NUL.txt"}) {
            bool refused=false;
            try {StorePackage.FilePath(root,bad);}catch(InvalidDataException){refused=true;}
            Check(refused,"invalid archive path");
        }
        if(phase=="store") {
            Go(url);
            await WaitFor(()=>current.Web!=null && !current.Loading && (StorePage==id || (Nav.Valid(current.Url) && new Uri(current.Url).IdnHost=="consent.google.com")),250);
            if(StorePage!=id) {
                var reply=await current.Web.ExecuteScriptAsync(@"(()=>{let b=Array.from(document.querySelectorAll('button')).find(b=>/^(reject all|отклонить все|alle ablehnen|tout refuser|rechazar todo|alles afwijzen|rifiuta tutto|odrzuć wszystko)$/i.test(b.innerText.trim()));if(b)b.click();return !!b})()");
                File.AppendAllText(report,"Reject optional cookies "+reply+"\n");
                await WaitFor(()=>!current.Loading && StorePage==id,200);
            }
            Check(StorePage==id,"Chrome Web Store listing and toolbar button");
            Snapshot("store");
        }
        var bytes=phase=="store"?await Download.Bytes(StoreUrl(id),48*1024*1024,true):File.ReadAllBytes(Path.Combine(Start.Folder,"test.crx"));
        Check(StorePackage.Verify(bytes,id,out _)>=16,"CRX3 store and developer proofs");
        bool Fail(string testId) {
            try { StorePackage.Verify(bytes,testId,out _);return false;}catch(InvalidDataException){return true;}
        }
        Check(Fail(new string('a',32)),"different extension ID rejected");
        bytes[bytes.Length-1]^=1;Check(Fail(id),"modified CRX rejected");bytes[bytes.Length-1]^=1;
        string manifest=await Task.Run(()=>StorePackage.Extract(bytes,id,root));
        Check(DescribeExtension(manifest).Length>20,"permission summary");
        await ManageExtensions(root,storeId:id);
        Check(extensionError=="" && extensions.Any(e=>e.Id==id && e.Enabled),"installed with correct ID");
        Check(extensions.Single(e=>e.Id==id).Name.Contains("uBlock"),"real uBlock Origin Lite");
        Toggle(ScreenKind.Extensions);await WaitFor(()=>!extensionsBusy);toast="";Snapshot("store-list");
        await ManageExtensions(item:extensions.Single(e=>e.Id==id),remove:true);
        Check(!extensions.Any(e=>e.Id==id),"remove after testing");
        File.AppendAllText(report,"DONE\n");
    }
}
}
#endif
