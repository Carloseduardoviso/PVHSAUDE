const fs=require('fs'),os=require('os'),path=require('path'),cp=require('child_process');
const wait=ms=>new Promise(r=>setTimeout(r,ms));
(async()=>{
 const profile=fs.mkdtempSync(path.join(os.tmpdir(),'pvh-responsive-'));
 const edge=cp.spawn('C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',['--headless','--disable-gpu','--ignore-certificate-errors','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'],{stdio:'ignore'});
 let fail=false;
 try{
  const file=path.join(profile,'DevToolsActivePort');
  for(let i=0;i<50&&!fs.existsSync(file);i++)await wait(300);
  if(!fs.existsSync(file))throw Error('Edge CDP unavailable');
  const port=fs.readFileSync(file,'utf8').trim().split(/\r?\n/)[0];
  const tabs=await(await fetch('http://127.0.0.1:'+port+'/json/list')).json();
  const ws=new WebSocket(tabs.find(t=>t.type==='page').webSocketDebuggerUrl);
  await new Promise(r=>ws.onopen=r);
  let id=0;const pending=new Map();
  ws.onmessage=e=>{const m=JSON.parse(e.data);if(pending.has(m.id)){pending.get(m.id)(m);pending.delete(m.id)}};
  const send=(method,params={})=>new Promise((resolve,reject)=>{pending.set(++id,m=>m.error?reject(Error(JSON.stringify(m.error))):resolve(m.result));ws.send(JSON.stringify({id,method,params}))});
  const ev=async expression=>(await send('Runtime.evaluate',{expression,returnByValue:true})).result.value;
  const routes=['Conta/Login','Administracao/Dashboard','Administracao/Financeiro','Administracao/Financeiro/Mensalidades','Administracao/Financeiro/Contratos'];
  for(const [width,height] of [[360,800],[390,844],[768,1024],[1366,768],[1920,1080]]){
   await send('Emulation.setDeviceMetricsOverride',{width,height,deviceScaleFactor:1,mobile:width<992});
   for(const route of routes){
    await send('Page.navigate',{url:'https://localhost:15042/'+route});
    await wait(900);
    let v=JSON.parse(await ev('JSON.stringify({url:location.pathname,admin:!!document.querySelector(".admin-shell"),client:document.documentElement.clientWidth,scroll:document.documentElement.scrollWidth,login:!!document.querySelector(".login-form"),menu:!!document.querySelector("#admin-menu")})'));
    if(v.scroll>v.client||(!v.login&&!v.admin))fail=true;
    console.log(JSON.stringify({width,route,...v}));
   }
  }
  ws.close();
 }finally{cp.spawnSync('taskkill',['/PID',String(edge.pid),'/T','/F'],{stdio:'ignore'})}
 if(fail)process.exitCode=1;
})().catch(e=>{console.error(e.stack||e);process.exitCode=1});