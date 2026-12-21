'use strict';
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),http=require('node:http'),assert=require('node:assert/strict');
const dir=fs.mkdtempSync(path.join(__dirname,'extensions-'));
console.log(path.basename(dir));
const exe=path.join(dir,'VelaTests.exe'),folder=path.join(dir,'fixture');
fs.copyFileSync(path.join(__dirname,'..','bin','VelaTests.exe'),exe);
fs.mkdirSync(path.join(folder,'invalid'),{recursive:true});
fs.writeFileSync(path.join(folder,'invalid','manifest.json'),'{}');
fs.writeFileSync(path.join(folder,'manifest.json'),JSON.stringify({
  manifest_version:3,name:'Vela Test',version:'1.0',
  permissions:['declarativeNetRequest'],
  declarative_net_request:{rule_resources:[{id:'one',enabled:true,path:'rules.json'}]},
  content_scripts:[{matches:['http://127.0.0.1/*'],js:['fixture.js'],run_at:'document_end'}]
}));
fs.writeFileSync(path.join(folder,'rules.json'),JSON.stringify([{
 id:1,priority:1,action:{type:'block'},condition:{requestDomains:['127.0.0.1'],urlFilter:'/vela-test-banner',resourceTypes:['xmlhttprequest']}
}]));
fs.writeFileSync(path.join(folder,'fixture.js'),"document.documentElement.dataset.velaFixture='yes';");
const server=http.createServer((req,res)=>{
 res.setHeader('content-type','text/html; charset=utf-8');
 res.setHeader('cache-control','no-store');
 const name=/^\/[a-z]+$/.test(req.url)?req.url.slice(1):'none';
 res.end('<!doctype html><title>'+name+'</title><p>'+name+'</p>');
});
server.listen(0,'127.0.0.1',async()=>{
 const root='http://127.0.0.1:'+server.address().port;
 let log='';
 try {
  for(const phase of ['install','resume','remove']){
    const env={...process.env,VELA_FIXTURE:root,VELA_EXTENSION_TEST:phase};
    const proc=cp.spawn(exe,['--portable'],{cwd:dir,env,windowsHide:true,stdio:'ignore'});
    const code=await new Promise(r=>proc.on('close',r));
    const checks=fs.readFileSync(path.join(dir,'VelaData','checks.txt'),'utf8');
    console.log(phase,checks);
    log+=phase+' '+checks;
    assert(code===0&&checks.endsWith('DONE\n')&&!checks.includes('FAIL'));
    await new Promise(resolve=>setTimeout(resolve,300));
  }
  fs.writeFileSync(path.join(dir,'test-report.txt'),log);
 } catch(e){console.error(e.message);process.exitCode=1}
 finally {server.close()}
});
