'use strict';
const fs=require('node:fs'),path=require('node:path'),http=require('node:http'),cp=require('node:child_process'),assert=require('node:assert/strict');
const run=fs.mkdtempSync(path.join(__dirname,'privacy-'));
console.log(run);
let root;
const server=http.createServer((req,res)=>{
 const url=new URL(req.url,'http://127.0.0.1');
 res.setHeader('content-type','text/html');
 res.setHeader('cache-control','no-store');
 if(url.host==='vela-proxy-test.invalid'){res.end('<title>Vela local proxy</title>');return}
 if(url.pathname==='/home'){res.setHeader('Set-Cookie','primary=ok; Path=/');res.end('<title>Local home</title>');return}
 if(url.pathname==='/private'){res.end('<title>Private page</title>');return}
 if(url.pathname==='/seed'){res.setHeader('Set-Cookie','cross=yes; SameSite=None; Secure; Path=/');res.end('<title>Cookie seeded</title>');return}
 if(url.pathname==='/embed'){res.end('<script>onmessage=e=>document.title="Third party "+e.data</script><iframe src="'+root.replace('127.0.0.1','localhost')+'/frame"></iframe>');return}
 if(url.pathname==='/frame'){res.end('<script>parent.postMessage("'+((req.headers.cookie||'').includes('cross=yes')?'present':'absent')+'","*")</script>');return}
 res.writeHead(204);res.end();
});
async function launch(name){
 const loc=path.join(run,name),data=path.join(loc,'VelaData'),exe=path.join(loc,'VelaTests.exe');
 fs.mkdirSync(data,{recursive:true});
 fs.copyFileSync(path.join(__dirname,'../bin/VelaTests.exe'),exe);
 if(name==='proxy')fs.writeFileSync(path.join(data,'settings.json'),JSON.stringify({Proxy:root}));
 const child=cp.spawn(exe,['--portable'],{stdio:'ignore',windowsHide:false,env:{...process.env,VELA_FIXTURE:root,VELA_PRIVACY_TEST:'1',VELA_LOCAL_PROXY:String(+(name==='proxy'))}});
 const code=await new Promise(r=>child.on('close',r));
 const checks=fs.readFileSync(path.join(data,'checks.txt'),'utf8');console.log(checks);
 if(fs.existsSync(path.join(data,'failure.txt')))console.log(fs.readFileSync(path.join(data,'failure.txt'),'utf8'));
 assert.equal(code,0);assert(checks.endsWith('DONE\n')&&!checks.includes('FAIL'));
}
server.listen(0,'127.0.0.1',async()=>{
 root='http://127.0.0.1:'+server.address().port;
 try{await launch('proxy');await launch('normal');}finally{server.close();}
});
