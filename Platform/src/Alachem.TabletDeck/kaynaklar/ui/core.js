import{icon}from'./icons.js';export{icon};
import{DIL,cevir,dilSec}from'./dil.js';export{DIL,cevir};
export const MODULES={requirements:['Gerekli uygulamalar','check','Kurulum ve sürüm kontrolü'],favorites:['Oyun alanın','grid','Tek dokunuş uzağında'],system:['Sistemin nabzı','cpu','Canlı donanım ölçümleri'],music:['Müzik köşesi','music','Çaldığın yerden devam et'],display:['Güç ve ekranlar','monitor','Güç planı ve bağlı ekranlar'],controller:['Kumanda istasyonu','game','Canlı analog, tuş ve tetikler'],keyboard:['Klavye ışığın','keyboard','SteelSeries renkleri ve profilleri'],network:['Ağ trafiği','network','Uygulama başına trafik, siteler ve engelleme'],storage:['Depolama','disk','Disklerin ve temizlenebilir dosyalar'],fps:['Oyun performansı','chart','RTSS ve oyun içi gösterge'],updates:['Güncellemeler','download','Yerel sürücü raporları'],focus:['Odak ve mola','timer','PC ve iPad arasında eşlenen sayaç'],notes:['Aklında kalmasın','note','Notlar ve yapılacaklar'],sessions:['Oyun günlüğün','history','Otomatik oturum ve ölçüm özeti'],latency:['Bağlantı sağlığı','pulse','İsteğe bağlı TCP gecikmesi'],folders:['Dosya çekmecesi','folder','PC klasörlerine hızlı erişim'],routines:['Tek dokunuş rutinler','bolt','Uygulamalarını birlikte aç'],studio:['Ses stüdyosu','volume','Ekolayzır, hazır ayarlar ve ses görseli'],monitor:['Sistem izleyici','pulse','Canlı CPU, RAM, GPU, sıcaklık; masaüstü widget’ı']};
export const NEW_MODULES=['mixer','vault','smoothness','alerts','energy'];
Object.assign(MODULES,{mixer:['Uygulama sesleri','volume','Her uygulamanın sesini ayrı ayarla'],vault:['Kayıt kasası','archive','Seçtiğin oyun kayıtlarına yerel yedek'],smoothness:['Kare akıcılığı','chart','RTSS kare süreleri ve takılma analizi'],alerts:['Denge uyarıları','shield','Kalıcı sıcaklık ve bellek yükünü izle'],energy:['Pil ve enerji','battery','Pil durumu, ölçülen CPU+GPU enerjisi']});
export const state={apps:[],config:{slots:[],modules:{}},live:{},widgets:{},editing:false,hostHidden:false,visible:new Set(),selectedPad:null,controller:{pads:[]},lighting:{},audio:{},view:{theme:'dark',accent:'mint',density:'comfortable',columns:'auto',sizes:{},titles:{},collapsed:[],order:Object.keys(MODULES)}};
/** Bu ekran programın kurulu olduğu bilgisayarda mı? Hesap, cihaz bağlama ve güncelleme yalnız orada yönetilir. */
export const onPc=['localhost','127.0.0.1','[::1]'].includes(location.hostname);
/** Uzak cihazın kendi anahtarı; bilgisayarda onaylanınca gelir (baglan.js). */
export const CIHAZ='deck-cihaz';
const token=onPc?new URLSearchParams(location.hash.slice(1)).get('token')||sessionStorage.getItem('deck-token')||'':localStorage.getItem(CIHAZ)||'';if(onPc&&token)sessionStorage.setItem('deck-token',token);
export const $=(s,root=document)=>root.querySelector(s),$$=(s,root=document)=>[...root.querySelectorAll(s)];
export function el(tag,text='',cls=''){const n=document.createElement(tag);n.textContent=text;if(cls)n.className=cls;return n;}
/** Kullanıcının, oyunun, dosyanın adı: dil değişse de olduğu gibi kalır. Programın kendi koyduğu adlar çevrilir. */
const KENDI_ADI=new Set(['Sistem sesleri','Masaüstü','Belgeler','İndirilenler','Oyun','Uygulama','Windows çekirdeği (System)','Windows hizmetleri (svchost)','İsimsiz parça','Henüz bir şey çalmıyor','Medya oturumu bekleniyor','Spotify veya YouTube aç','Bir şeyler dinleyelim.','Spotify, YouTube veya medya uygulamanı aç.']);
export function ham(n){n.translate=KENDI_ADI.has(n.textContent);return n;}
/** TR | EN: seçim bu cihazda durur, sayfa o dille yeniden açılır. once: açılmadan önce biten iş; hata verirse dil değişmez. */
export function dilDugme(once){const n=el('div','','dil');n.translate=false;n.setAttribute('role','group');n.setAttribute('aria-label','Dil / Language');for(const[k,y,t]of[['tr','TR','Türkçe'],['en','EN','English']]){const b=el('button',y);b.type='button';b.title=t;b.setAttribute('aria-label',t);b.setAttribute('aria-pressed',String(DIL===k));b.onclick=safe(async()=>{if(DIL===k)return;await once?.();dilSec(k);});n.append(b);}return n;}
export function button(text,action='',symbol='',cls='secondary'){const n=el('button','',cls);if(text)n.setAttribute('aria-label',text);if(symbol)n.append(icon(symbol));n.append(el('span',text));if(action)n.dataset.action=action;return n;}
/** Widget'ın renkli görseli (assets/gorsel/<ad>.svg); yanında adı yazdığı için ekran okuyucuya söylenmez. */
export function gorsel(key){const n=el('img','','gorsel');n.src='/assets/gorsel/'+key+'.svg';n.alt='';n.draggable=false;return n;}
export function empty(text,symbol='info'){const n=el('div','', 'empty');n.append(icon(symbol),el('p',text));return n;}
export function field(label,node){const n=el('label','', 'field');if(node.matches('input,select,textarea'))node.setAttribute('aria-label',label);n.append(el('span',label),node);return n;}
export function input(value='',type='text',placeholder=''){const n=el('input');n.type=type;n.value=value;n.placeholder=placeholder;return n;}
export function select(items,value){const n=el('select');for(const [id,label]of items){const o=el('option',label);o.value=id;n.append(o);}n.value=value??'';return n;}
export function fmt(v,unit='',digits=0){return typeof v==='number'&&Number.isFinite(v)?v.toLocaleString('tr-TR',{minimumFractionDigits:digits,maximumFractionDigits:digits})+unit:'—';}
export function bytes(v){if(typeof v!=='number')return'—';const units=['B','KB','MB','GB','TB'];let i=0;while(v>=1024&&i<4){v/=1024;i++;}return fmt(v,' '+units[i],i>1?1:0);}
export function duration(v){v=Math.max(0,Math.floor(v||0));return v>=3600?Math.floor(v/3600)+' sa '+Math.floor(v%3600/60)+' dk':Math.floor(v/60)+':'+String(v%60).padStart(2,'0');}
export function notify(text){const n=$('#toast');n.textContent=text;if(n.showPopover){n.popover='manual';if(n.matches(':popover-open'))n.hidePopover();n.showPopover();}n.classList.add('show');clearTimeout(notify.timer);notify.timer=setTimeout(()=>n.classList.remove('show'),6500);}
export const safe=fn=>async(...args)=>{try{return await fn(...args);}catch(e){notify(e.message||'İşlem tamamlanamadı');}};
export async function api(path,body){const abort=new AbortController(),timeout=setTimeout(()=>abort.abort(),path==='destek/guncelleme/indir'||path==='destek/guncelleme/dosya'?600000:path.startsWith('yedek/')||path.startsWith('giris/')?60000:path.startsWith('destek/guncelleme')?30000:path.startsWith('spotify-ui')||path==='update-reports'||(path==='vault'&&body?.action==='verify')?30000:8000);try{const response=await fetch('/api/'+path,{method:body===undefined?'GET':'POST',headers:{'X-Deck-Token':token,'Content-Type':'application/json'},body:body===undefined||body instanceof Blob?body:JSON.stringify(body),signal:abort.signal});const value=await response.json();if(response.status===401&&!onPc&&token){localStorage.removeItem(CIHAZ);location.reload();}   // bilgisayardan kaldırıldı
  if(!response.ok)throw Object.assign(Error(value.error||'İşlem tamamlanamadı'),{status:response.status});return value;}catch(e){if(e.name==='AbortError')throw Error('PC zamanında yanıt vermedi. Yeniden denenecek.');if(e instanceof TypeError)throw Error('PC bağlantısı yok. Uygulamanın açık olduğundan emin ol.');throw e;}finally{clearTimeout(timeout);}}
export function personalWidgets(snapshot){
  const own=state.personal;
  if(!own)return snapshot;
  const known=new Set(own.sessions.map(item=>item.id));
  const fresh=(snapshot.sessions||[]).filter(item=>item.start>=own.since&&!known.has(item.id));
  if(fresh.length){
    own.sessions=[...fresh,...own.sessions].slice(0,40);
  }
  settlePersonalFocus(own.focus);
  return {...snapshot,note:own.note,focus:own.focus,sessions:own.sessions,
    tasks:own.tasks,profiles:own.profiles,routines:own.routines,
    currentSession:snapshot.currentSession?.start>=own.since?snapshot.currentSession:null};
}

function settlePersonalFocus(focus){
  if(!focus.running)return;
  focus.remaining=Math.max(0,Math.ceil(focus.end-Date.now()/1000));
  if(!focus.remaining){
    Object.assign(focus,{running:false,end:null,completed:focus.completed+1});
  }
}

const accountWidgetActions=new Set([
  'task-add','task-toggle','task-delete','tasks-clear',
  'profile-save','profile-load','profile-delete','profile-import',
  'routine-save','routine-run','routine-delete',
]);

async function accountWidget(action,body){
  const own=state.personal;
  if(action==='tasks-clear'){
    own.tasks=own.tasks.filter(task=>!task.done);
  }else if(action==='profile-import'){
    if(!body.profile?.view||typeof body.profile.view!=='object'||Array.isArray(body.profile.view))throw Error('Profil geçersiz.');
    own.view={...own.view,...body.profile.view};
    state.view=own.view;
  }else{
    const [kind,operation]=action.split('-');
    const items={task:own.tasks,profile:own.profiles,routine:own.routines}[kind];
    if(operation==='add'||operation==='save'){
      const label=String(kind==='task'?body.text||'':body.name||'').trim();
      const limit=kind==='task'?50:8;
      if(!label||label.length>(kind==='task'?160:40)||items.length>=limit)throw Error('Adı veya kayıt sınırını kontrol et.');
      const id=Array.from(crypto.getRandomValues(new Uint8Array(16)),b=>b.toString(16).padStart(2,'0')).join(''); // randomUUID http ile açılan tablette yok
      if(kind==='task')items.push({id,text:label,done:false});
      else if(kind==='profile')items.push({id,name:label,view:structuredClone(own.view),modules:{}});
      else{
        const apps=Array.isArray(body.apps)?[...new Set(body.apps)]:[];
        const volume=body.volume??null;
        if(!apps.length||apps.length>5||apps.some(id=>!state.apps.some(app=>app.id===id))||
          (volume!==null&&(!Number.isFinite(volume)||volume<0||volume>100)))throw Error('Geçerli uygulama ve ses seviyesi seç.');
        items.push({id,name:label,apps,volume});
      }
    }else{
      const index=items.findIndex(item=>item.id===body.id);
      if(index<0)throw Error('Kayıt bulunamadı.');
      const item=items[index];
      if(operation==='delete')items.splice(index,1);
      else if(operation==='toggle')item.done=!item.done;
      else if(operation==='load'){own.view=structuredClone(item.view);state.view=own.view;}
      else{
        if(body.confirm!==true)throw Error('Rutini çalıştırma onayı gerekli.');
        const results=[];
        for(const id of item.apps){
          try{
            if(!state.apps.some(app=>app.id===id))throw Error('Uygulama bulunamadı.');
            await api('launch',{id});results.push({id,ok:true});
          }catch{results.push({id,ok:false});}
        }
        if(Number.isFinite(item.volume)&&item.volume>=0&&item.volume<=100){
          try{await api('audio-control',{key:'volume',value:item.volume});}
          catch{results.push({id:'volume',ok:false});}
        }
        return {results};
      }
    }
  }
  state.widgets={...state.widgets,tasks:own.tasks,profiles:own.profiles,routines:own.routines,view:own.view};
  return state.widgets;
}

export async function widget(action,body={}){
  if(state.personal&&accountWidgetActions.has(action))return accountWidget(action,body);
  if(state.personal&&(action==='note'||action==='sessions-clear'||action.startsWith('focus-'))){
    const own=state.personal, focus=own.focus;
    const now=Date.now()/1000;
    settlePersonalFocus(focus);
    if(action==='note'){
      if(typeof body.text!=='string'||body.text.length>12000)throw Error('Not en fazla 12.000 karakter olabilir.');
      own.note=body.text;
    }else if(action==='sessions-clear'){
      if(body.confirm!==true)throw Error('Geçmişi silme onayı gerekli.');
      own.sessions=[];own.since=now;
    }else if(action==='focus-start'){
      const minutes=Number(body.minutes??25);
      if(!Number.isFinite(minutes)||minutes<1||minutes>180)throw Error('Süre 1–180 dakika olmalı.');
      const duration=Math.round(minutes*60);
      Object.assign(focus,{running:true,remaining:duration,duration,end:now+duration});
    }else if(action==='focus-pause'){
      Object.assign(focus,{running:false,end:null});
    }else if(action==='focus-resume'){
      if(!focus.remaining)throw Error('Yeni bir süre seç.');
      Object.assign(focus,{running:true,end:now+focus.remaining});
    }else if(action==='focus-reset'){
      Object.assign(focus,{running:false,remaining:focus.duration,end:null});
    }
    state.widgets={...state.widgets,note:own.note,focus,sessions:own.sessions};
    state.focusAt=performance.now();
    return state.widgets;
  }
  if(state.personal&&(action==='view'||action==='onboarding-complete')){
    state.personal.view=structuredClone(body.view);
    state.view=state.personal.view;
    if(action==='onboarding-complete'){
      state.personal.slots=[...(body.slots||[])];
      state.config.slots=state.personal.slots;
    }
    return {...state.widgets,view:state.view};
  }
  const result=await api('widgets',{action,...body});
  if(result.view){state.widgets=personalWidgets(result);state.view=state.personal?.view||result.view;state.focusAt=performance.now();}
  return state.personal?state.widgets:result;
}
let configQueue=Promise.resolve();
export function config(body){
  const task=configQueue.then(async()=>{
    if(state.personal){
      const {slots,...deviceSettings}=body;
      if(Object.keys(deviceSettings).length)state.config=await api('config',deviceSettings);
      if(Array.isArray(slots)){
        state.personal.slots=[...new Set(slots)].slice(0,20);
      }
      state.config.slots=state.personal.slots;
    }else{
      state.config=await api('config',body);
    }
    return state.config;
  });
  configQueue=task.catch(()=>{});
  return task;
}
const iconCache=new Map(),iconPending=new Map();let iconRequests=0;const iconQueue=[];
function iconLoad(app,node){if(!node.isConnected)return;if(iconCache.has(app.id)){replaceIcon(node,app,iconCache.get(app.id));return;}iconQueue.push({app,node});drainIcons();}
function replaceIcon(node,app,value){if(!value||!/^(data:image\/|https?:\/\/|\/)/i.test(value))return;const image=el('img');image.src=value;image.alt='';image.draggable=false;image.loading='lazy';image.onerror=()=>image.replaceWith(el('span',app.name?.slice(0,2)||'A','monogram'));node.replaceWith(image);}
function drainIcons(){while(iconRequests<3&&iconQueue.length){const{app,node}=iconQueue.shift();if(!node.isConnected)continue;iconRequests++;let request=iconPending.get(app.id);if(!request){request=api('app-icon?id='+encodeURIComponent(app.id)).then(r=>{iconCache.set(app.id,r.icon);while(iconCache.size>80)iconCache.delete(iconCache.keys().next().value);return r.icon;}).finally(()=>iconPending.delete(app.id));iconPending.set(app.id,request);}request.then(value=>replaceIcon(node,app,value)).catch(()=>{}).finally(()=>{iconRequests--;drainIcons();});}}
export function cleanIcons(root){for(const node of root.querySelectorAll('.monogram'))iconObserver.unobserve(node);}
const iconObserver=new IntersectionObserver(entries=>{for(const entry of entries)if(entry.isIntersecting){iconObserver.unobserve(entry.target);iconLoad(entry.target._app,entry.target);}},{rootMargin:'100px'});
export function appIcon(app){const node=el('span',app?.name?.slice(0,2)||'A','monogram');if(app?.icon&&/^(data:image\/|https?:\/\/|\/)/i.test(app.icon)){const image=el('img');image.src=app.icon;image.alt='';image.draggable=false;image.onerror=()=>image.replaceWith(el('span',app?.name?.slice(0,2)||'A','monogram'));return image;}else if(app?.hasIcon){node._app=app;if(iconCache.has(app.id)){const value=iconCache.get(app.id);if(value){const image=el('img');image.src=value;image.alt='';image.draggable=false;image.onerror=()=>image.replaceWith(el('span',app?.name?.slice(0,2)||'A','monogram'));return image;}}iconObserver.observe(node);}return node;}
/** Telefonda pencere sayfa gibi açılır: alt menü üstünde kalır ve çalışır (kipli pencere onu örterdi). */
const telefon=matchMedia('(max-width:700px)');
export function dialog(title,subtitle=''){const old=$('#main-dialog');old?.close();if(old)cleanIcons(old);old?.remove();const n=el('dialog');n.id='main-dialog';const head=el('header','', 'modal-header'),text=el('div');text.append(el('h2',title));if(subtitle)text.append(el('p',subtitle));const close=button('Kapat','','close','icon-button');close.setAttribute('aria-label','Kapat');close.onclick=()=>n.close();head.append(text,close);const content=el('div','', 'modal-content');n.append(head,content);$('#modal-root').append(n);if(telefon.matches){n.classList.add('sayfa');n.show();const arka=$('.deck-layout');arka.inert=true;n.addEventListener('close',()=>{arka.inert=!!document.querySelector('dialog.sayfa[open]');});n.addEventListener('keydown',e=>{if(e.key==='Escape')n.close();});}else n.showModal();new MutationObserver(()=>{for(const c of['genis','cok-genis'])if(n.scrollHeight>n.clientHeight+4)n.classList.add(c);}).observe(content,{childList:true,subtree:true});n.addEventListener('click',e=>{if(e.target===n){const r=n.getBoundingClientRect();if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)n.close();}});return{dialog:n,body:content};}
/** Giriş ve kayıt pencerelerinin altındaki soluk sürüm satırı. Var olan yetkili uçtan gelir; bağlı olmayan cihaza sürüm verilmez. */
export function versionLine(){const n=el('p','','surum-satiri');api('destek/kategoriler').then(r=>{n.textContent='Sürüm '+r.version;}).catch(()=>{});return n;}
/** Solunda bir ad duran satır. */
export function adSatiri(ad,value){const n=row(ad,value);ham(n.firstChild);return n;}
export function row(label,value){const n=el('div','', 'info-row');n.append(el('span',label),el('strong',value));return n;}
export function metric(label,value,unit='',kind=''){const n=el('div','', 'metric '+kind);n.append(el('span',label),el('strong',fmt(value,unit)));return n;}
export function active(){return!document.hidden&&!state.hostHidden;}
export function actionNode(n,action,data={}){n.dataset.action=action;for(const[k,v]of Object.entries(data))n.dataset[k]=v;return n;}
// Shared appearance and audio catalogue. All presets use existing validated APIs.
export const THEMES=[
 ['dark','mint','Aurora','Koyu · Nane','#101b19','#b7ecd0'],
 ['dark','blue','Gece','Koyu · Buz','#101722','#a5caff'],
 ['dark','violet','Nebula','Koyu · Lavanta','#191522','#c4b6f3'],
 ['dark','amber','Karbon','Koyu · Kehribar','#1c1914','#f0cf9b'],
 ['dark','rose','Gül kuvars','Koyu · Gül','#20161b','#edb8ca'],
 ['black','mint','Gece yarısı','Siyah · Nane','#000000','#b7ecd0'],
 ['light','mint','İnci','Açık · Adaçayı','#f0f6f2','#226947'],
 ['light','blue','Buzul','Açık · Mavi','#f0f4fa','#285f9e'],
 ['light','violet','Leylak','Açık · Mor','#f5f1fa','#6b51a1'],
 ['light','amber','Kum','Açık · Bal','#faf5ec','#92611e']
];


export const OSD_METRICS={fps:['FPS','',0,'game'],frameTime:['Kare süresi','ms',1,'game'],fpsLow:['%1 düşük','FPS',0,'game'],fpsLow01:['%0.1 düşük','FPS',0,'game'],gpu:['GPU','%',0,'gpu'],gpuClock:['GPU frekans','MHz',0,'gpu'],temperature:['GPU sıcaklık','°C',0,'gpu'],gpuPower:['GPU güç','W',1,'gpu'],gpuVoltage:['GPU voltaj','V',3,'gpu'],memoryClock:['VRAM frekans','MHz',0,'gpu'],vramUsed:['VRAM','GB',1,'gpu'],fanPercent:['GPU fan','%',0,'gpu'],cpu:['CPU','%',0,'cpu'],cpuClockLive:['CPU frekans','MHz',0,'cpu'],cpuTemperature:['CPU sıcaklık','°C',0,'cpu'],cpuPower:['CPU güç','W',1,'cpu'],ram:['RAM','%',0,'ram'],ramUsed:['RAM kullanım','GB',1,'ram'],latency:['Render gecikmesi','ms',1,'game']};
export function osdValue(key,live){let v=live[key];if(typeof v!=='number'||!Number.isFinite(v))return'—';if(key==='ramUsed')v/=1024**3;if(key==='vramUsed')v/=1024;const[,unit,digits]=OSD_METRICS[key];return v.toFixed(digits)+(unit?' '+unit:'');}
export function osdText(draft,live){const short=v=>v.replace(/ (%|MHz|°C|W|ms|GB|V)/g,'$1').replace('°C','C');const rows=draft.metrics.map(key=>({key,label:draft.labels?.[key]||cevir(OSD_METRICS[key][0]),value:osdValue(key,live)})).filter(r=>!draft.hideUnavailable||r.value!=='—');if(draft.layout==='detailed')return rows.map(r=>r.label+'  '+r.value).join('\n');if(draft.layout==='strip'){const values=rows.map(r=>r.label+' '+short(r.value)),lines=[];const n=draft.wrap||Math.max(1,values.length);for(let i=0;i<values.length;i+=n)lines.push(values.slice(i,i+n).join('  |  '));return lines.join('\n');}const groups=new Map(),prefix={fps:'FPS ',fpsLow:'1% ',fpsLow01:'0.1% ',memoryClock:'VRAM ',vramUsed:'VRAM ',gpuVoltage:'V ',fanPercent:'Fan ',ram:'RAM ',ramUsed:'RAM ',latency:'LAT '};for(const r of rows){const g=OSD_METRICS[r.key][3];if(!groups.has(g))groups.set(g,[]);groups.get(g).push((draft.labels?.[r.key]?r.label+' ':prefix[r.key]||'')+short(r.value));}const lines=[];for(const[g,values]of groups){const line=(g==='gpu'?'GPU  ':g==='cpu'?'CPU  ':'')+values.join('  |  ');if(g==='ram'&&lines.at(-1)?.startsWith('CPU  '))lines[lines.length-1]+='  |  '+line;else lines.push(line);}return lines.join('\n');}

export const PAUSABLE=['requirements','system','music','studio','monitor','display','controller','keyboard','network','storage','fps','updates','sessions','latency',...NEW_MODULES];
export const isPaused=key=>(state.config.pausedModules||[]).includes(key);
export const isRunning=key=>state.config.modules?.[key]!==false&&!isPaused(key);
export function shortcutLabel(h){if(!h?.enabled)return'Atanmamış';const key=h.key>=112?'F'+(h.key-111):String.fromCharCode(h.key);return[[2,'Ctrl'],[1,'Alt'],[4,'Shift']].filter(([bit])=>h.modifiers&bit).map(([,name])=>name).concat(key).join(' + ');}

export const SYSTEM_DEFAULT={gauges:['cpu','gpu','ram','vram'],metrics:['gpu','gpuClock','temperature','vramUsed','memoryClock','gpuPower','cpuTemperature','cpuClockLive','cpuPower','fps','frameTime','ramUsed'],hideUnavailable:false};
export function systemValue(key,d=state.live){return key==='cpuClockLive'?(d.cpuClockLive??d.cpuClock):d[key];}
export function missingReason(key){return key==='fanPercent'?'Fan yüzdesi kaynaklardan gelmiyor; donanım desteğine ve sensörün açık olmasına bağlı.':key==='gpuVoltage'?'Sensör kaynağı GPU voltajını vermiyor.':key==='latency'?'Oyundan RTSS Reflex zaman damgası gelmiyor.':key==='fpsLow'||key==='fpsLow01'?'RTSS’de yeterli gerçek kare örneği bekleniyor.':key==='vramUsed'?'GPU bellek ölçümü bekleniyor.':'Sensör veya oyun kaynağından ölçüm bekleniyor.';}

let mixerQueue=Promise.resolve();
export function mixerCommand(body){state.mixerPending=(state.mixerPending||0)+1;const job=mixerQueue.then(()=>api('mixer',body)).then(data=>{state.mixer=data;return data;}).finally(()=>{state.mixerPending--;});mixerQueue=job.catch(()=>{});return job;}

// AUDIO_SPECTRUM_HELPERS
// Ten real bands, compositor transitions only; no synthetic signal or frame loop.
export function audioVisible(state,active,failed=0){return active&&failed===0&&state.visible.has('studio')&&state.config.modules?.studio!==false&&!state.config.pausedModules?.includes('studio')&&!state.view.collapsed.includes('studio');}
export function audioInterval(state,visible,errors=0){if(!visible||errors)return 2500;if(state.live.gameDetection?.active)return 250;return state.config.performance?.economical!==false?160:120;}
export function paintSpectrum(bars,audio){const bands=audio.available===false?[]:audio.bands||[];for(let i=0;i<bars.length;i++){const value=typeof bands[i]==='number'&&Number.isFinite(bands[i])?bands[i]:0;const scale=Math.round(Math.max(.025,Math.min(1,value))*100)/100,bar=bars[i],previous=Number(bar.dataset.level||.03);if(bar.dataset.level===String(scale))continue;bar.style.transitionDuration=scale>previous?'90ms':'180ms';bar.style.transform=`scaleY(${scale})`;bar.dataset.level=String(scale);}}
