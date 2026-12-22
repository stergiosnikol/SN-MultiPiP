const sources=new Map(), requested=new Map();
function stop(tabId){requested.delete(tabId);const s=sources.get(tabId);if(!s)return;sources.delete(tabId);clearInterval(s.timer);s.stream.getTracks().forEach(t=>t.stop());s.video.srcObject=null;s.video.remove();}
async function start(tabId,streamId){
  stop(tabId);const request=Symbol();requested.set(tabId,request);
  const stream=await navigator.mediaDevices.getUserMedia({audio:false,video:{mandatory:{chromeMediaSource:'tab',chromeMediaSourceId:streamId}}});
  if(requested.get(tabId)!==request){stream.getTracks().forEach(t=>t.stop());throw new Error('Cancelled');}
  const video=document.createElement('video');video.muted=true;video.playsInline=true;video.srcObject=stream;document.body.appendChild(video);
  const state={stream,video,canvas:document.createElement('canvas'),pending:false,last:0};sources.set(tabId,state);
  stream.getVideoTracks()[0].addEventListener('ended',()=>{stop(tabId);chrome.runtime.sendMessage({target:'worker',type:'ended',tabId}).catch(()=>{});});
  try{await video.play();}catch(e){stop(tabId);throw e;}
  if(requested.get(tabId)!==request){stop(tabId);throw new Error('Cancelled');}
  const render=async(now)=>{
    if(sources.get(tabId)!==state)return;
    if(state.pending||now-state.last<56||video.readyState<2||!video.videoWidth)return;
    state.pending=true;state.last=now;
    try{
      const scale=Math.min(1,960/video.videoWidth,540/video.videoHeight),w=Math.max(1,Math.round(video.videoWidth*scale)),h=Math.max(1,Math.round(video.videoHeight*scale));
      if(state.canvas.width!==w||state.canvas.height!==h){state.canvas.width=w;state.canvas.height=h;}
      state.canvas.getContext('2d',{alpha:false}).drawImage(video,0,0,w,h);
      const jpeg=state.canvas.toDataURL('image/jpeg',.72).split(',')[1];
      const result=await chrome.runtime.sendMessage({target:'worker',type:'frame',tabId,jpeg});if(!result?.ok)throw new Error('Preview disconnected');
    }catch{stop(tabId);chrome.runtime.sendMessage({target:'worker',type:'ended',tabId}).catch(()=>{});}
  };
  state.timer=setInterval(()=>render(performance.now()),80);
  render(performance.now());
}
chrome.runtime.onMessage.addListener((m,sender,reply)=>{
  if(m.target!=='offscreen'||sender.id!==chrome.runtime.id)return;
  if(m.type==='start'){start(m.tabId,m.streamId).then(()=>reply({ok:true}),e=>reply({ok:false,error:String(e.message||e)}));return true;}
  if(m.type==='stop'){stop(m.tabId);reply({ok:true});}
  if(m.type==='ack'){const s=sources.get(m.tabId);if(s)s.pending=false;}
});
