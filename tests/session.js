'use strict';
const fs=require('node:fs'),path=require('node:path'),http=require('node:http'),cp=require('node:child_process'),assert=require('node:assert/strict');
const dir=fs.mkdtempSync(path.join(__dirname,'resume-')), data=path.join(dir,'VelaData');
const exe=path.join(dir,'VelaTests.exe'),release=path.join(dir,'Vela.exe');
const report=path.join(dir,'session-checks.txt'),state=path.join(data,'session.json');
const icon=fs.readFileSync(path.join(__dirname,'../src/Vela.ico'));
const wait=ms=>new Promise(resolve=>setTimeout(resolve,ms));
let step='',visits=[];
function log(msg){console.log(msg);fs.appendFileSync(report,msg+'\n')}
function copy(name){fs.copyFileSync(path.join(__dirname,'../bin',name),path.join(dir,name))}
function json(){return JSON.parse(fs.readFileSync(state,'utf8').replace(/^\uFEFF/,''))}
const server=http.createServer((req,res)=>{
   const u=new URL(req.url,'http://127.0.0.1');
   res.setHeader('Cache-Control','no-store');
   if(/^\/[1-9]$/.test(u.pathname)){
      let id=+u.pathname.slice(1);
      const later=step==='resume' && fs.existsSync(path.join(data,'before-click'));
      visits.push(later?'clicked '+id:String(id));
      res.setHeader('Content-Type','text/html; charset=utf-8');
      res.end('<!doctype html><meta charset="utf-8"><title>Страница '+id+'</title><link rel="icon" href="/icon-'+id+'.ico"><h1>Страница '+id+'</h1>');
   }else if(u.pathname.endsWith('.ico')){
      res.setHeader('Content-Type','image/x-icon');res.end(icon);
   } else {res.writeHead(204);res.end()}
});
async function check(root,name,expected){
   step=name;visits=[];
   const child=cp.spawn(exe,['--portable'],{stdio:'ignore',windowsHide:true,env:{...process.env,VELA_FIXTURE:root,VELA_SESSION_TEST:name}});
   const code=await new Promise(resolve=>child.on('close',resolve));
   const checks=fs.readFileSync(path.join(data,'checks.txt'),'utf8');
   log(name+' | requests '+JSON.stringify(visits)+'\n'+checks);
   assert.equal(code,0);assert(checks.endsWith('DONE\n') && !checks.includes('FAIL'));
   assert.deepEqual(visits,expected);
}
async function smoke(root) {
   const before=json();
   const probe=path.join(__dirname,'Probe.exe');
   if(!fs.existsSync(probe))throw Error('Compile Probe.cs before session.js');
   const proc=cp.spawn(release,['--portable'],{windowsHide:false,stdio:'ignore'});
   const exited=new Promise(resolve=>proc.on('close',resolve));
   try {
      for(let i=0;i<80 && !visits.length && proc.exitCode===null;i++)await wait(150);
      await wait(3400);
      assert.equal(proc.exitCode,null);
      assert.deepEqual(visits,['3']);
   } finally {
      if(proc.exitCode===null)cp.execFileSync(probe,[String(proc.pid),'Vela.exe','close'],{windowsHide:true});
      const code=await exited;
      assert.equal(code,0);
   }
   const persisted=json();
   assert.equal(persisted.Active,2);assert.equal(persisted.Tabs.length,6);
   assert.equal(persisted.Tabs[0].Keep,true);
   assert(persisted.Tabs.every((t,i)=>i===before.Active||t.Icon===before.Tabs[i].Icon),'sleeping tab icon changed');
   log('PASS release EXE | only page 3 requested | six entries retained after second close');
}
(async()=>{
   console.log(dir);copy('VelaTests.exe');copy('Vela.exe');
   await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
   const root='http://127.0.0.1:'+server.address().port;
   await check(root,'save',['1','2','3','4','5','2','6']);
   const saved=json();
   assert.equal(saved.Tabs.length,6);assert.equal(saved.Active,2);
   assert(saved.Tabs.every(t=>t.Icon && t.Title));
   step='smoke';visits=[];await smoke(root);
   await check(root,'resume',['3','clicked 1']);
   await check(root,'blank',[]);assert.equal(json().Tabs.length,0);
   await check(root,'empty',[]);
   fs.writeFileSync(state,JSON.stringify({Version:1,Active:0,Tabs:[{Url:'javascript:void(0)'},{Url:root+'/2',Icon:'bad'}]}));
   await check(root,'invalid',[]);
   fs.writeFileSync(state,'{"Tabs":[');
   await check(root,'damaged',[]);
   log('SESSION PASS');
})().catch(err=>{console.error(err);process.exitCode=1}).finally(()=>{server.close();server.closeAllConnections()});
