// 시험용: node cdp.mjs <포트> <주소 일부> <자바스크립트>  (WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=<포트> 로 켠 창)
const [port,part,code]=process.argv.slice(2);const L=await(await fetch(`http://127.0.0.1:${port}/json`)).json();
if(!part){console.log(L.map(t=>t.type+" "+t.title+" "+t.url).join("\n"));process.exit()}
const t=L.find(t=>t.url.includes(part));if(!t){console.log("없음",L.map(t=>t.url));process.exit(1)}
const w=new WebSocket(t.webSocketDebuggerUrl);await new Promise(r=>w.onopen=r);w.send(JSON.stringify({id:1,method:"Runtime.evaluate",params:{expression:`(async()=>{${code}})()`,awaitPromise:true,returnByValue:true,userGesture:true}}));
w.onmessage=e=>{const m=JSON.parse(e.data);if(m.id===1){console.log(JSON.stringify(m.result.result?.value??m.result.exceptionDetails??null,null,1));w.close();}};setTimeout(()=>process.exit(2),20000).unref();
