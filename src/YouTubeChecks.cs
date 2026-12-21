#if CHECKS
using System;
using System.IO;
using System.Threading.Tasks;
namespace Vela {
partial class Shell {
    async Task CheckYouTube() {
        Check(Start.Folder.EndsWith("VelaData"),"portable");
        foreach(var id in new[]{"aqz-KE-bpKQ","dQw4w9WgXcQ"}) {
            var url="https://www.youtube.com/watch?v="+id;
            Go(url);
            await WaitFor(()=>current.Web!=null);
            var web=current.Web;
            web.IsMuted=true;
            File.AppendAllText(report,"Video "+id+"\n");
            for(int i=0;i<5;i++) {
                await Task.Delay(i==0?5500:4000);
                if(i<3) {
                    var consent=await web.ExecuteScriptAsync(@"(()=>{
 const box=document.querySelector('ytd-consent-bump-v2-lightbox');
 if(!box)return 'absent';
 const buttons=Array.from(box.querySelectorAll('button'));
 const reject=buttons.find(b=>/^(reject all|отклонить все|alle ablehnen|tout refuser|rechazar todo|rifiuta tutto|alles afwijzen|odrzuć wszystko|відхилити всі|avvisa alla|hylkää kaikki|afvis alle|avvis alle|odmítnout vše|отклонить всё)$/i.test(b.innerText.trim()));
 if(reject){reject.click();return 'reject optional';}
 return buttons.map(b=>b.innerText.trim().slice(0,40));
})()");
                    if(consent!="\"absent\"")File.AppendAllText(report,"Consent "+consent+"\n");
                }
                var result=await web.ExecuteScriptAsync(@"(()=>{
 const v=document.querySelector('#movie_player video'), p=window.ytInitialPlayerResponse, pl=document.querySelector('#movie_player');
 const cards=Array.from(document.querySelectorAll('ytd-ad-slot-renderer,ytd-promoted-sparkles-web-renderer,ytd-display-ad-renderer,ytm-promoted-sparkles-web-renderer'));
 if(v){v.muted=true;if(v.paused&&!v.ended&&iFIRST&&!document.querySelector('ytd-consent-bump-v2-lightbox'))v.play().catch(()=>{});}
 return {site:location.hostname,ready:document.readyState,rawPlacement:(document.querySelector('script')&&Array.from(document.scripts).some(s=>!s.src&&s.textContent.includes('ytInitialPlayerResponse =')&&s.textContent.includes('""adPlacements"":['))),filter:!!document.getElementById('vela-yt-style'),initialAds:[p?.adPlacements?.length,p?.playerAds?.length,p?.adSlots?.length],status:p?.playabilityStatus?.status,ad:!!pl?.classList.contains('ad-showing'),time:v?.currentTime,seconds:isFinite(v?.duration)?Math.round(v.duration):0,frames:v?.getVideoPlaybackQuality().totalVideoFrames,size:v?.videoHeight,cards:cards.length,visible:cards.filter(e=>e.getClientRects().length).length,consent:!!document.querySelector('ytd-consent-bump-v2-lightbox')};
})()".Replace("iFIRST",i<3?"true":"false"));
                File.AppendAllText(report,"Network blocks "+current.Blocked+" "+result+"\n");
            }
        }
        File.AppendAllText(report,"DONE\n");
    }
}
}
#endif
