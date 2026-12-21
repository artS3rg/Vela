'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),http=require('node:http'),assert=require('node:assert/strict');
process.chdir(path.join(__dirname,'..'));
const dir=fs.mkdtempSync(path.resolve('tests/popup-'));
const exe=path.join(dir,'VelaTests.exe'),file=path.join(dir,'VelaData','checks.txt');
const head='<meta charset=utf-8><style>body{margin:0}button,a{display:block;width:256px;height:60px}</style>';
let origin,other,rogue=0;
const server=http.createServer((req,res)=>{
 res.setHeader('content-type','text/html; charset=utf-8');
 res.setHeader('cache-control','no-store');
 if(req.url==='/start')return res.end(head+'<title>Ready</title>'+`
 <button id="empty">empty first</button><button id="direct">direct</button>
 <a href="/regular" target="_blank">new tab</a><button id="external">unsupported URI</button>
 <script>
 let n=0;
 onmessage=e=>{if(e.origin===${JSON.stringify(other)}&&e.source===window.child&&e.data==='ok')document.title='Done'+(++n)};
 empty.onclick=()=>{window.child=window.open('','_blank','width=480,height=600');if(window.child)window.child.location='${other}/callback?test=1'};
 direct.onclick=()=>{window.child=window.open('${other}/callback?test=2','_blank','popup,width=480,height=600')};
 document.getElementById("external").onclick=()=>window.open('data:text/plain,blocked');
 setTimeout(()=>window.open('/unwanted'),50);
 </script>`);
 if(req.url==='/regular')return res.end('<title>Regular</title>');
 if(req.url==='/unwanted')rogue++;
 res.writeHead(204);res.end();
});
const callback=http.createServer((req,res)=>{
 res.setHeader('content-type','text/html; charset=utf-8');
 res.end(head+'<title>Callback</title><button onclick="opener.postMessage(\'ok\',\''+origin+'\');window.close()">Return</button>');
});
const open=server=>new Promise(resolve=>server.listen(0,'127.0.0.1',()=>resolve('http://127.0.0.1:'+server.address().port)));
(async()=>{
 origin=await open(server);other=await open(callback);
 fs.copyFileSync('bin/VelaTests.exe',exe);
 const env={...process.env,VELA_FIXTURE:origin,VELA_POPUP_TEST:'1'};
 const proc=cp.spawn(exe,['--portable'],{cwd:dir,env,stdio:'ignore'});console.log(path.basename(dir));
 const exit=await new Promise(r=>proc.on('close',r));
 const report=fs.readFileSync(file,'utf8');console.log(report);fs.unlinkSync(exe);
 assert(exit===0&&report.endsWith('DONE\n')&&!report.includes('FAIL')&&rogue===0);
 fs.writeFileSync('tests/popup.txt',report);
})().catch(e=>{console.error(e.message);process.exitCode=1}).finally(()=>{server.close();callback.close()});