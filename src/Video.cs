using System;
using ResultMap=System.Collections.Generic.Dictionary<string,object>;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

namespace Vela {
partial class Shell {
    Page pip;
    int videoEpoch;
    bool videoPending;

    // Run only on an explicit user command. Keep the existing decoder, media session and playback position.
    // The isolated world shares the DOM but never grants page scripts any Vela or debugger APIs.
    const string VideoCommand=@"(async()=>{
      const candidates=[],docs=[document];
      for(let i=0;i<docs.length&&i<32;i++){
        const doc=docs[i];
        if(doc.pictureInPictureElement){await doc.exitPictureInPicture();return 'closed'}
        for(const f of doc.querySelectorAll('iframe')) {
          if(docs.length>=32)break;
          try {if(f.contentDocument)docs.push(f.contentDocument)}catch{}
        }
        for(const v of doc.querySelectorAll('video')){
          if(v.readyState<1||!v.videoWidth||!v.videoHeight)continue;
          const r=v.getBoundingClientRect();
          candidates.push({v,area:r.width*r.height,playing:!v.paused&&!v.ended});
        }
      }
      if(!candidates.length)return 'none';
      candidates.sort((a,b)=>Number(b.playing)-Number(a.playing)||b.area-a.area);
      const v=candidates[0].v;
      if(!v.ownerDocument.pictureInPictureEnabled||v.disablePictureInPicture||!v.requestPictureInPicture)return 'denied';
      try{
        await v.requestPictureInPicture();
        globalThis.__velaVideo=v;
        return 'active';
      }catch(e){return 'denied'}
    })()";
    const string VideoLeave=@"new Promise(resolve=>{
      const v=globalThis.__velaVideo;
      if(!v || v.ownerDocument.pictureInPictureElement!==v){delete globalThis.__velaVideo;resolve('closed');return}
      v.addEventListener('leavepictureinpicture',()=>{
        if(globalThis.__velaVideo===v)delete globalThis.__velaVideo;
        resolve('closed');
      },{once:true});
    })";
    const string VideoReturn=@"(async()=>{
      const doc=globalThis.__velaVideo?.ownerDocument;
      if(doc?.pictureInPictureElement)await doc.exitPictureInPicture();
      return 'closed';
    })()";
    int videoContext;
    static async Task<ResultMap> DevCall(CoreWebView2 web,string method,object args) {
        var json=new JavaScriptSerializer();
        var result=await web.CallDevToolsProtocolMethodAsync(method,json.Serialize(args));
        return json.Deserialize<ResultMap>(result);
    }
    static async Task<int> CreateVideoContext(CoreWebView2 web) {
        var tree=await DevCall(web,"Page.getFrameTree",new {});
        var id=((ResultMap)((ResultMap)tree["frameTree"])["frame"])["id"];
        var world=await DevCall(web,"Page.createIsolatedWorld",new {frameId=id,worldName="Vela.Player"});
        return Convert.ToInt32(world["executionContextId"]);
    }
    static async Task<string> RunVideo(CoreWebView2 web,int contextId,string expression,bool userGesture=false) {
        var result=await DevCall(web,"Runtime.evaluate",new {expression,contextId,userGesture,awaitPromise=true,returnByValue=true});
        if(result.ContainsKey("exceptionDetails"))throw new InvalidOperationException();
        return (string)((ResultMap)result["result"])["value"];
    }
    void ClearVideo(Page t) {
        if(pip!=t || t==null)return;
        pip=null;videoEpoch++;videoContext=0;t.NextCheck=DateTime.MinValue;
        if(!ending)Invalidate();
    }
    async void WatchVideo(Page t,int stamp,int contextId) {
        try {await RunVideo(t.Web,contextId,VideoLeave);}
        catch { } // Navigating or closing the page destroys its execution context.
        if(!ending && stamp==videoEpoch && pip==t)ClearVideo(t);
    }
    async void ToggleVideo() {
        if(ending || videoPending)return;
        var tab=pip??current;
        if(tab?.View==null || tab.Opening || (pip==null && mode!=ScreenKind.Web)){
            Info("Откройте страницу и запустите видео");return;
        }
        var web=tab.Web;
        int token=tab.Generation;
        bool Alive()=>!ending && tab.Generation==token && pages.Contains(tab);
        videoPending=tab.OpeningVideo=true;
        SetBudget(tab,false);
        try {
            if(pip!=null) {
                var ctx=videoContext;
                SelectTab(tab);
                await RunVideo(web,ctx,VideoReturn);
                ClearVideo(tab);
                return;
            }
            int context=await CreateVideoContext(web);
            if(!Alive() || current!=tab)return;
            string state=await RunVideo(web,context,VideoCommand,true);
            if(!Alive())return;
            if(state=="active") {
                pip=tab;videoContext=context;Invalidate();
                WatchVideo(tab,++videoEpoch,context);
            } else if(state!="closed")Info(state=="none"?"Сначала запустите видео на странице":"Плеер не поддерживает вынос видео");
        } catch { if(Alive()){ClearVideo(tab);Info("Не удалось переключить режим видео");} }
        finally {videoPending=false;if(Alive())tab.OpeningVideo=false;}
    }
}
}
