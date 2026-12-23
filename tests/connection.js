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
  if(p.startsWith('/probe/')||['/helper','/page','/private','/entered'].includes(p))visits.push(name+p);
  res.writeHead(200,{'Content-Type':'text/html','Cache-Control':'no-store'});
  res.end('<title>'+name+'</title><body>test</body>');
 });
 server.on('connect',(_,sock)=>sock.destroy());
 return server;
}
const open=s=>new Promise(r=>s.listen(0,'127.0.0.1',()=>r('http://127.0.0.1:'+s.address().port)));
const origin=host('Direct'),proxy=host('Proxied'),socksSite=host('Socks');
// Fixed loopback fixture. Terminate the SOCKS5 handshake and serve a local response.
// Never open an outbound connection, regardless of the requested destination.
const socks=require('node:net').createServer(socket=>{
 let bytes=Buffer.alloc(0),greeting=true;
 socket.on('error',()=>socket.destroy());
 function read(data){
  bytes=Buffer.concat([bytes,data]);
  if(greeting){
   if(bytes.length<2 || bytes.length<2+bytes[1])return;
   if(bytes[0]!==5)return socket.destroy();
   bytes=bytes.subarray(2+bytes[1]);
   socket.write(Buffer.from([5,0]));greeting=false;
  }
  if(bytes.length<5)return;
  const n=bytes[3]===1?10:bytes[3]===3?7+bytes[4]:22;
  if(bytes.length<n)return;
  if(bytes[1]!==1 || bytes.readUInt16BE(n-2)!==origin.address().port)return socket.destroy();
  socket.removeListener('data',read);
  socket.write(Buffer.from([5,0,0,1,127,0,0,1,0,0]));
  if(bytes.length>n)socket.unshift(bytes.subarray(n));
  socksSite.emit('connection',socket);
 }
 socket.on('data',read);
});
(async()=>{
 const root=await open(origin),fake=await open(proxy),socksUrl=(await open(socks)).replace('http:', 'socks5:');
 fs.writeFileSync(path.join(data,'settings.json'),JSON.stringify({Proxy:fake}));
 for(const phase of ['manual','direct','system']){
  visits=[];
  const env={...process.env,VELA_FIXTURE:root,VELA_CONNECTION_TEST:phase,VELA_TEST_SERVER:fake,VELA_TEST_SOCKS:socksUrl,
    WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS:'--proxy-bypass-list=<-loopback>'+(phase==='direct'?' --proxy-server='+fake:'')};
  const child=cp.spawn(exe,['--portable'],{env,cwd:dir,stdio:'ignore',windowsHide:false});
  const code=await new Promise(r=>child.on('close',r));
  const record=path.join(data,phase+'-checks.txt');
  const result=fs.readFileSync(fs.existsSync(record)?record:path.join(data,'checks.txt'),'utf8');
  console.log(phase,visits,result);
  assert(code===0&&result.endsWith('DONE\n')&&!result.includes('FAIL'));
  const expected={
   manual:['Proxied/helper','Proxied/page','Direct/probe/disabled','Direct/private','Proxied/probe/enabled','Proxied/probe/rollback','Direct/probe/settings'],
   direct:['Direct/helper','Direct/page','Direct/private','Direct/entered','Proxied/probe/resume','Direct/probe/off','Socks/probe/socks','Direct/probe/windows'],
   system:['Proxied/helper','Direct/entered','Direct/probe/systemOff','Direct/probe/systemOn']
  };
  for(const entry of expected[phase])assert(visits.includes(entry),'missing '+entry);
  assert.deepEqual(visits.filter(v=>v.includes('/probe/')),expected[phase].filter(v=>v.includes('/probe/')));
  await new Promise(resolve=>setTimeout(resolve,300));
 }
})().catch(err=>{console.error(err.message);process.exitCode=1}).finally(()=>{origin.close();proxy.close();socks.close()});
