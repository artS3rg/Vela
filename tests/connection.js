'use strict';
const fs=require('node:fs'),path=require('node:path'),http=require('node:http'),cp=require('node:child_process'),assert=require('node:assert/strict');
const dir=fs.mkdtempSync(path.join(__dirname,'connection-')), data=path.join(dir,'VelaData');
const exe=path.join(dir,'VelaTests.exe');
fs.mkdirSync(data);
fs.copyFileSync(path.join(__dirname,'../bin/VelaTests.exe'),exe);
console.log(path.basename(dir));
let visits=[];
function host(name) {
 const server=http.createServer((req,res)=>{
  const p=new URL(req.url,'http://127.0.0.1/').pathname;
  if(['/helper','/page','/private','/entered'].includes(p))visits.push(name+p);
  res.writeHead(200,{'Content-Type':'text/html','Cache-Control':'no-store'});
  res.end('<title>'+name+'</title><body>test</body>');
 });
 server.on('connect',(_,sock)=>sock.destroy());
 return server;
}
const open=s=>new Promise(r=>s.listen(0,'127.0.0.1',()=>r('http://127.0.0.1:'+s.address().port)));
const origin=host('Direct'),proxy=host('Proxied');
(async()=>{
 const root=await open(origin),fake=await open(proxy);
 fs.writeFileSync(path.join(data,'settings.json'),JSON.stringify({Proxy:fake}));
 for(const phase of ['manual','direct','system']){
  visits=[];
  const env={...process.env,VELA_FIXTURE:root,VELA_CONNECTION_TEST:phase,VELA_TEST_SERVER:fake,
    WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS:'--proxy-bypass-list=<-loopback>'+(phase==='manual'?'':' --proxy-server='+fake)};
  if(phase==='system') {
   const file=path.join(data,'system-checks.txt');
   for(let i=0;i<180&&!fs.existsSync(file);i++)await new Promise(r=>setTimeout(r,100));
   assert(fs.existsSync(file),'automatic restart failed: '+fs.readFileSync(path.join(data,'checks.txt'),'utf8'));
   const report=fs.readFileSync(file,'utf8');
   console.log(phase,visits,report);
   assert(report.endsWith('DONE\n') && report.includes('PASS system selection persisted'));
   assert(visits.includes('Proxied/helper') && visits.includes('Proxied/entered'));
   break;
  }
  const child=cp.spawn(exe,['--portable'],{env,cwd:dir,stdio:'ignore',windowsHide:false});
  const code=await new Promise(r=>child.on('close',r));
  const record=path.join(data,phase+'-checks.txt');
  const result=fs.readFileSync(fs.existsSync(record)?record:path.join(data,'checks.txt'),'utf8');
  console.log(phase,visits,result);
  assert(code===0&&result.endsWith('DONE\n')&&!result.includes('FAIL'));
  const name=phase==='direct'?'Direct':'Proxied';
  assert(visits.includes(name+'/helper') && visits.every(v=>v.startsWith(name)));
  if(phase==='direct')assert(visits.includes('Direct/private') && visits.includes('Direct/page'));
  if(phase==='manual')await new Promise(resolve=>setTimeout(resolve,300));
 }
})().catch(err=>{console.error(err.message);process.exitCode=1}).finally(()=>{origin.close();proxy.close()});
