const HOST = 'com.snproductions.multipip_tabs';
const active = new Map();
const pending = new Set();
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
    if(msg.type==='ack' && active.has(msg.tabId)) chrome.runtime.sendMessage({target:'offscreen',type:'ack',tabId:msg.tabId}).catch(()=>{});
  });
  p.onDisconnect.addListener(()=>{
    const reason=chrome.runtime.lastError?.message || 'Native helper disconnected';
    if(port!==p)return;port=null;
    for(const id of active.keys()){chrome.runtime.sendMessage({target:'offscreen',type:'stop',tabId:id}).catch(()=>{});badge(id,'ERR',reason);}
    active.clear();
  });
  return p;
}
async function stop(tabId, notify=true){
  const existed=active.delete(tabId);pending.delete(tabId);
  if(existed) await chrome.runtime.sendMessage({target:'offscreen',type:'stop',tabId}).catch(()=>{});
  if(notify && port && existed){try{port.postMessage({type:'close',tabId});}catch{}}
  badge(tabId,'','SN MultiPiP: open or close this tab preview');
  if(active.size===0 && port && pending.size===0){const p=port;port=null;p.disconnect();}
}
function videoRegion(){
  const vw=innerWidth,vh=innerHeight;
  if(!vw||!vh)return null;
  const items=[...document.querySelectorAll('video')].map(v=>({r:v.getBoundingClientRect(),playing:!v.paused})).filter(({r})=>r.width>32&&r.height>24);
  items.sort((a,b)=>(b.playing-a.playing)||b.r.width*b.r.height-a.r.width*a.r.height);
  const r=items[0]?.r;
  if(!r)return null;
  const x=Math.max(0,r.left),y=Math.max(0,r.top),x2=Math.min(vw,r.right),y2=Math.min(vh,r.bottom);
  return x2-x>32&&y2-y>24?{x:x/vw,y:y/vh,w:(x2-x)/vw,h:(y2-y)/vh}:null;
}
chrome.action.onClicked.addListener(async tab=>{
  const tabId=tab.id;if(!Number.isInteger(tabId)||pending.has(tabId))return;
  if(active.has(tabId)){await stop(tabId);return;}
  if(active.size>=6){badge(tabId,'ERR','Maximum six previews');return;}
  pending.add(tabId);
  try {
    await offscreen();
    const streamId=await chrome.tabCapture.getMediaStreamId({targetTabId:tabId});
    let crop=null;
    try{crop=(await chrome.scripting.executeScript({target:{tabId},func:videoRegion}))[0]?.result||null;}catch{}
    if(!pending.has(tabId))return;
    const p=connect();active.set(tabId,true);
    p.postMessage({type:'open',tabId,crop});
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
