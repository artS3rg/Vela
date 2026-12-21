const http=require('node:http'), fs=require('node:fs'),path=require('node:path');
const children=require('node:child_process');
const log=new Map();
function html(i){
return '<!doctype html><html lang="ru"><meta charset="UTF-8"><title>Vela Test '+i+' | Панорама</title><style>'+
'body{margin:0;background:#f6f7fb;color:#102637;font:16px Segoe UI,sans-serif}main{max-width:980px;margin:auto;padding:30px}article{display:flex;align-items:center;gap:24px;padding:20px;margin-top:12px;background:white;border-radius:20px}canvas{width:192px;height:112px;border-radius:12px}h2{font-size:21px;margin:0}p{line-height:1.55}small{color:#327378}</style><main><h1>Панорама / выпуск '+i+'</h1></main>'+
'<script>const main=document.querySelector("main");'+
'for(let k=0;k<110;k++){const a=document.createElement("article");const img=document.createElement("canvas");img.width=384;img.height=224;const g=img.getContext("2d");'+
'let hue=('+i+'*32+k*7)%360;g.fillStyle="hsl("+hue+",52%,36%)";g.fillRect(0,0,384,224);for(let n=0;n<19;n++){g.fillStyle="hsla("+(hue+n*3)+",65%,70%,.18)";g.beginPath();g.arc(n*24,Math.cos(k+n)*48+110,62,0,Math.PI*2);g.fill()}'+
'a.append(img);let t=document.createElement("div");t.innerHTML="<small>ПУТЕШЕСТВИЯ / "+(k+1)+"</small><h2>Маршрут вдоль берега</h2><p>Панорамная тропа тянется от мыса до старого причала. За лесом открывается вид на остров и белый маяк.</p>";a.append(t);main.append(a)}'+
'function report(){fetch("/ok/'+i+'?visible="+Number(!document.hidden)+"&cards="+document.querySelectorAll("article").length,{cache:"no-store"}).catch(()=>{})}report();document.addEventListener("visibilitychange",report);setInterval(report,1800);</script></html>';
}
function serve(){
 const server=http.createServer((req,res)=>{
   const u=new URL(req.url,'http://127.0.0.1');
   res.setHeader('Cache-Control','no-store');
   if(/^\/[1-9]$/.test(u.pathname)){res.setHeader("Content-Type","text/html; charset=utf-8");res.end(html(+u.pathname.slice(1)));return}
   if(/^\/ok\/[1-9]$/.test(u.pathname)&&u.searchParams.get('cards')==='110') {
      log.set(+u.pathname.slice(-1),{last:Date.now(),visible:u.searchParams.get('visible')==='1'});
   }
   res.writeHead(204);res.end();
 });
 return new Promise(resolve=>server.listen(0,'127.0.0.1',()=>resolve({server,root:'http://127.0.0.1:'+server.address().port,log})));
}
module.exports=serve;
if(require.main===module) (async()=>{
 const {server,root}=await serve();
 const dir=fs.mkdtempSync(path.join(__dirname,'check-')),exe=path.join(dir,"VelaTests.exe");
 fs.copyFileSync(path.join(__dirname,'../bin/VelaTests.exe'),exe);
 console.log(dir);
 const args=['--portable'],env={...process.env,VELA_FIXTURE:root};
 if(env.VELA_LIVE_VIDEO==='1' && env.VELA_VIDEO_TEST==='1'){
    args.push('https://www.twitch.tv/videos/1584791903');
    env.WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS='--mute-audio --disable-backgrounding-occluded-windows';
 }
 const child=children.spawn(exe,args,{env,windowsHide:env.VELA_THEME_TEST!=='1'&&env.VELA_VIDEO_TEST!=='1'});
 child.on('exit',code=>{
    server.close();
    for(const n of ["checks.txt","failure.txt"]){const f=path.join(dir,"VelaData",n);if(fs.existsSync(f))console.log(fs.readFileSync(f,"utf8"))}
    console.log("exit",code);
 });
})()
