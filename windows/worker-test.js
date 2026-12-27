// Simulate two user clicks and tab navigation without opening or reading Chrome.
const vm=require('vm'),fs=require('fs'),assert=require('assert');
let click,removed,updated,nativeMessage,messages=[],sent=[],contexts=[],activated=[],focused=[],scriptCalls=[];
const chrome={
 runtime:{id:'test',getContexts:async()=>contexts,getURL:p=>p,connectNative:()=>({postMessage:m=>messages.push(m),onMessage:{addListener:f=>nativeMessage=f},onDisconnect:{addListener:()=>{}},disconnect:()=>{}}),sendMessage:async m=>{sent.push(m);return {ok:true};},onMessage:{addListener:()=>{}}},
 action:{onClicked:{addListener:f=>click=f},setBadgeText:async()=>{},setTitle:async()=>{},setBadgeBackgroundColor:async()=>{}},
 offscreen:{createDocument:async()=>{contexts=[{}]}},
 tabCapture:{getMediaStreamId:async({targetTabId})=>'stream-'+targetTabId},
 scripting:{executeScript:async call=>{scriptCalls.push(call);return [{result:call.args[0]==='inspect'?{crop:{x:0,y:0,w:1,h:1},message:'Playing'}:{message:'OK'}}]}},
 tabs:{onRemoved:{addListener:f=>removed=f},onUpdated:{addListener:f=>updated=f},update:async(id,options)=>{activated.push({id,options});return {windowId:id+100};}}, windows:{update:async(id,options)=>{focused.push({id,options});}}
};
const makeVideo=(time,paused,w=640,range=[[0,60]])=>({currentTime:time,paused,ended:false,isConnected:true,getBoundingClientRect:()=>({width:w,height:360,left:0,top:0,right:w,bottom:360}),seekable:{length:range.length,start:i=>range[i][0],end:i=>range[i][1]},play(){this.paused=false;return Promise.resolve();},pause(){this.paused=true;}});
const main=makeVideo(25,false),other=makeVideo(40,true,500);
const sandbox={chrome,console,document:{querySelectorAll:()=>[other,main]},innerWidth:1000,innerHeight:500,setTimeout,clearTimeout};
vm.createContext(sandbox);vm.runInContext(fs.readFileSync('extension/worker.js','utf8'),sandbox);
(async()=>{await click({id:11});await click({id:12});assert.deepEqual(messages.filter(m=>m.type==='open').map(m=>m.tabId),[11,12]);updated(99,{status:'loading'});assert.equal(messages.filter(m=>m.type==='close').length,0);updated(11,{status:'loading'});await new Promise(r=>setImmediate(r));assert.equal(messages.filter(m=>m.type==='close')[0].tabId,11);await click({id:12});assert.equal(messages.filter(m=>m.type==='close')[1].tabId,12);assert(sent.some(m=>m.type==='start'&&m.streamId==='stream-11'));await click({id:21});await click({id:22});nativeMessage({type:'return',tabId:21});await new Promise(r=>setImmediate(r));assert.equal(activated.length,1);assert.equal(activated[0].id,21);assert.equal(activated[0].options.active,true);assert.equal(focused[0].id,121);assert.equal(focused[0].options.focused,true);assert(sent.some(m=>m.type==='stop'&&m.tabId===21));assert(!sent.some(m=>m.type==='stop'&&m.tabId===22));assert(messages.some(m=>m.type==='close'&&m.tabId===21));assert(!messages.some(m=>m.type==='close'&&m.tabId===22));nativeMessage({type:'return',tabId:99});await new Promise(r=>setImmediate(r));assert.equal(activated.length,1);await click({id:22});assert(messages.some(m=>m.type==='close'&&m.tabId===22));console.log('Original mock checks + 11 return-to-tab checks passed');
await click({id:31});await click({id:32});
nativeMessage({type:'transport',tabId:31,command:'toggle'});
nativeMessage({type:'transport',tabId:32,command:'back10'});
nativeMessage({type:'transport',tabId:31,command:'forward10'});
nativeMessage({type:'transport',tabId:999,command:'toggle'});
nativeMessage({type:'transport',tabId:31,command:'invalid'});
await new Promise(r=>setImmediate(r));
assert.deepEqual(scriptCalls.filter(c=>c.args[0]!=='inspect').map(c=>[c.target.tabId,c.args[0]]),[[31,'toggle'],[32,'back10'],[31,'forward10']]);
assert.equal(messages.filter(m=>m.type==='transportStatus').length,3);
assert.equal(activated.length,1); // does not activate Chrome tabs
const action=vm.runInContext('mediaAction',sandbox);
assert.equal((await action('inspect')).message,'Playing');
assert.equal((await action('toggle')).message,'Paused');assert.equal(main.paused,true);
assert.equal((await action('back10')).message,'−10s');assert.equal(main.currentTime,15);assert.equal(other.currentTime,40);
assert.equal((await action('forward10')).message,'+10s');assert.equal(main.currentTime,25);
assert.equal((await action('toggle')).message,'Playing');assert.equal(main.paused,false);
main.currentTime=3;await action('back10');assert.equal(main.currentTime,0);
main.currentTime=57;await action('forward10');assert.equal(main.currentTime,60);
main.seekable={length:0};assert.equal((await action('back10')).message,'Seeking unavailable');assert.equal(main.currentTime,60);
main.isConnected=false;sandbox.document.querySelectorAll=()=>[other];
await action('back10');assert.equal(other.currentTime,30);
other.isConnected=false;sandbox.document.querySelectorAll=()=>[];assert.equal((await action('toggle')).message,'No controllable video');
await click({id:31});nativeMessage({type:'transport',tabId:31,command:'back10'});await new Promise(r=>setImmediate(r));assert.equal(messages.filter(m=>m.type==='transportStatus').length,3);
console.log('Playback routing, independent tabs, pause/resume, +/-10s, bounds, live and disconnected video checks passed');})().catch(e=>{console.error(e);process.exit(1)});
