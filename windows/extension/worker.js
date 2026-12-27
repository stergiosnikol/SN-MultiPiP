const HOST = 'com.snproductions.multipip_tabs';
const active = new Map();
const pending = new Set();
const transportQueues = new Map();
let port = null, creating = null;
async function badge(tabId, text, title) {
  try { await chrome.action.setBadgeText({tabId, text}); await chrome.action.setTitle({tabId,title}); await chrome.action.setBadgeBackgroundColor({tabId,color:text==='ERR'?'#ca3232':'#1668bf'}); } catch {}
}
async function offscreen() {
  if((await chrome.runtime.getContexts({contextTypes:['OFFSCREEN_DOCUMENT'],documentUrls:[chrome.runtime.getURL('capture.html')]})).length) return;
  if(!creating) creating=chrome.offscreen.createDocument({url:'capture.html', reasons:['USER_MEDIA'], justification:'Preview explicitly selected tabs in separate local floating video windows.'}).finally(()=>creating=null);
  await creating;
}
function connect() {
  if(port)return port;
  const p=chrome.runtime.connectNative(HOST);port=p;
  p.onMessage.addListener(msg=>{
    if(msg.type==='stop' && Number.isInteger(msg.tabId)) stop(msg.tabId,false);
    if(msg.type==='return' && Number.isInteger(msg.tabId)) returnToTab(msg.tabId);
    if(msg.type==='transport' && Number.isInteger(msg.tabId) && ['toggle','back10','forward10'].includes(msg.command)) queueTransport(msg.tabId,msg.command);
    if(msg.type==='ack' && active.has(msg.tabId)) chrome.runtime.sendMessage({target:'offscreen',type:'ack',tabId:msg.tabId}).catch(()=>{});
  });
  p.onDisconnect.addListener(()=>{
    const reason=chrome.runtime.lastError?.message || 'Native helper disconnected';
    if(port!==p)return;port=null;
    for(const id of active.keys()){chrome.runtime.sendMessage({target:'offscreen',type:'stop',tabId:id}).catch(()=>{});badge(id,'ERR',reason);}
    active.clear();transportQueues.clear();
  });
  return p;
}
async function stop(tabId, notify=true){
  const existed=active.delete(tabId);pending.delete(tabId);transportQueues.delete(tabId);
  if(existed) await chrome.runtime.sendMessage({target:'offscreen',type:'stop',tabId}).catch(()=>{});
  if(notify && port && existed){try{port.postMessage({type:'close',tabId});}catch{}}
  badge(tabId,'','SN MultiPiP: open or close this tab preview');
  if(active.size===0 && port && pending.size===0){const p=port;port=null;p.disconnect();}
}
async function returnToTab(tabId){
  // The original video still plays in its source tab: activate that exact tab,
  // focus its own browser window, then stop only its floating preview.
  if(!active.has(tabId))return;
  try {
    const tab=await chrome.tabs.update(tabId,{active:true});
    if(Number.isInteger(tab?.windowId))await chrome.windows.update(tab.windowId,{focused:true});
  } catch {} finally {await stop(tabId);}
}
// The functions injected by scripting run in the extension's isolated world.
async function mediaAction(command){
  const key='__snMultiPiPSelectedVideo';
  let video=command==='inspect'?null:globalThis[key];
  if(!video?.isConnected){
    const candidates=[...document.querySelectorAll('video')]
      .map(v=>({v,r:v.getBoundingClientRect(),playing:!v.paused&&!v.ended}))
      .filter(({r})=>r.width>32&&r.height>24);
    candidates.sort((a,b)=>(b.playing-a.playing)||b.r.width*b.r.height-a.r.width*a.r.height);
    video=candidates[0]?.v;
    globalThis[key]=video;
  }
  if(command==='inspect'){
    if(!video||!innerWidth||!innerHeight)return {crop:null,message:'No video detected'};
    const r=video.getBoundingClientRect(),vw=innerWidth,vh=innerHeight;
    const x=Math.max(0,r.left),y=Math.max(0,r.top),x2=Math.min(vw,r.right),y2=Math.min(vh,r.bottom);
    const crop=x2-x>32&&y2-y>24?{x:x/vw,y:y/vh,w:(x2-x)/vw,h:(y2-y)/vh}:null;
    return {crop,message:video.paused?'Paused':'Playing'};
  }
  if(!video)return {message:'No controllable video'};
  try{
    if(command==='toggle'){
      if(video.paused||video.ended){
        const outcome=await Promise.race([Promise.resolve(video.play()).then(()=>true),new Promise(resolve=>setTimeout(()=>resolve(false),1800))]);
        return {message:outcome?'Playing':'Playback pending'};
      }
      video.pause();return {message:'Paused'};
    }
    if(command!=='back10'&&command!=='forward10')return {message:'Unsupported command'};
    const ranges=video.seekable;
    if(!ranges||!ranges.length||!Number.isFinite(video.currentTime))return {message:'Seeking unavailable'};
    const target=video.currentTime+(command==='back10'?-10:10);
    let next=null,best=Infinity;
    for(let i=0;i<ranges.length;i++){
      const lo=ranges.start(i),hi=ranges.end(i);
      if(!Number.isFinite(lo)||!Number.isFinite(hi)||hi<lo)continue;
      const candidate=Math.min(hi,Math.max(lo,target)),distance=Math.abs(candidate-target);
      if(distance<best){best=distance;next=candidate;}
    }
    if(next===null)return {message:'Seeking unavailable'};
    const delta=next-video.currentTime;
    video.currentTime=next;
    return {message:Math.abs(delta)<.05?'At playback limit':(delta<0?'−':'+')+Math.round(Math.abs(delta))+'s'};
  }catch{return {message:'Playback control unavailable'};}
}
function queueTransport(tabId,command){
  const token=active.get(tabId),p=port;
  if(!token||!p)return;
  const previous=transportQueues.get(tabId)||Promise.resolve();
  const next=previous.catch(()=>{}).then(async()=>{
    if(active.get(tabId)!==token||port!==p)return;
    let message='Playback control unavailable';
    try{
      const result=(await chrome.scripting.executeScript({target:{tabId},func:mediaAction,args:[command]}))[0]?.result;
      if(typeof result?.message==='string')message=result.message;
    }catch{}
    if(active.get(tabId)===token&&port===p)try{p.postMessage({type:'transportStatus',tabId,message});}catch{}
  });
  transportQueues.set(tabId,next);
  next.finally(()=>{if(transportQueues.get(tabId)===next)transportQueues.delete(tabId);});
}
chrome.action.onClicked.addListener(async tab=>{
  const tabId=tab.id;if(!Number.isInteger(tabId)||pending.has(tabId))return;
  if(active.has(tabId)){await stop(tabId);return;}
  if(active.size>=6){badge(tabId,'ERR','Maximum six previews');return;}
  pending.add(tabId);
  try {
    await offscreen();
    const streamId=await chrome.tabCapture.getMediaStreamId({targetTabId:tabId});
    let crop=null,mediaStatus='Playback control unavailable';
    try{const info=(await chrome.scripting.executeScript({target:{tabId},func:mediaAction,args:['inspect']}))[0]?.result;crop=info?.crop||null;mediaStatus=info?.message||mediaStatus;}catch{}
    if(!pending.has(tabId))return;
    const p=connect();active.set(tabId,Symbol('preview'));
    p.postMessage({type:'open',tabId,crop,mediaStatus});
    const result=await chrome.runtime.sendMessage({target:'offscreen',type:'start',tabId,streamId});
    if(!result?.ok || !active.has(tabId))throw new Error(result?.error||'Tab preview could not start');
    badge(tabId,'ON','SN MultiPiP: click again to close this tab preview');
  } catch(e){await stop(tabId);badge(tabId,'ERR',String(e.message||e));}
  finally{pending.delete(tabId);}
});
chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
  if(sender.id!==chrome.runtime.id||msg.target!=='worker')return;
  if(msg.type==='frame'){if(active.has(msg.tabId)&&port&&typeof msg.jpeg==='string'&&msg.jpeg.length<1500000){try{port.postMessage({type:'frame',tabId:msg.tabId,jpeg:msg.jpeg});reply({ok:true});}catch{reply({ok:false});stop(msg.tabId);}}else{reply({ok:false});}}
  if(msg.type==='ended')stop(msg.tabId);
});
chrome.tabs.onRemoved.addListener(tabId=>{if(active.has(tabId)||pending.has(tabId))stop(tabId);});
chrome.tabs.onUpdated.addListener((tabId,change)=>{if((change.status==='loading'||change.url)&&(active.has(tabId)||pending.has(tabId)))stop(tabId);});
