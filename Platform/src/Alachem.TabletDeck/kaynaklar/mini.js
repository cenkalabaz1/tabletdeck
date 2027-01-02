// Hızlı panel (DeckHost "drop" kipi). Kapalıyken şerit; şeride basınca pencere aşağı açılır ve DeckHost "state open" bildirir.
// Açıkken /api/status 1,5 sn'de bir okunur (kapalıyken hiç istek yapılmaz, böylece arka planda ölçüm de durur).
const token=new URLSearchParams(location.hash.slice(1)).get('token')||'';
import{DIL,dilYukle,dilSec}from'/ui/dil.js';
dilYukle();
const host=window.chrome?.webview;
document.body.dataset.side=new URLSearchParams(location.search).get('side')||'top';
const $=id=>document.getElementById(id);
let acik=false,zaman=0,artKey='',son={},izleyiciAcik=false;

async function api(yol,govde){
  const r=await fetch('/api/'+yol,{method:govde?'POST':'GET',headers:{'X-Deck-Token':token,'Content-Type':'application/json'},body:govde?JSON.stringify(govde):undefined});
  const v=await r.json().catch(()=>({}));if(!r.ok)throw Error(v.error||'İşlem yapılamadı');return v;
}
const n=v=>typeof v==='number'&&isFinite(v);
const hiz=b=>!n(b)?'—':b>=1048576?(b/1048576).toFixed(1)+' MB/s':b>=1024?Math.round(b/1024)+' KB/s':Math.round(b)+' B/s';
const seviye=(v,s)=>!n(v)?'':v>=s[1]?'kotu':v>=s[0]?'uyari':'';
function halka(id,v,alt){const h=$(id);h.style.setProperty('--v',n(v)?Math.max(0,Math.min(100,v)):0);h.className='halka '+seviye(v,[75,90]);h.querySelector('b').innerHTML=n(v)?Math.round(v)+'<small>%</small>':'—';$(id+'-alt').textContent=alt||'';}
function saat(){const d=new Date();$('saat').textContent=d.toLocaleTimeString('tr-TR',{hour:'2-digit',minute:'2-digit'});$('tarih').textContent=d.toLocaleDateString('tr-TR',{weekday:'long',day:'numeric',month:'long'});}

function ciz(d){
  son=d;
  const gb=b=>n(b)?(b/1073741824).toFixed(1)+' GB':'';
  halka('cpu',d.cpu,n(d.cpuClockLive)?Math.round(d.cpuClockLive)+' MHz':(d.hardware?.cpu||'').replace(/\(R\)|\(TM\)|CPU|@.*$/g,'').trim().slice(0,24));
  halka('ram',d.ram,n(d.ramUsed)&&n(d.ramTotal)?gb(d.ramUsed)+' / '+gb(d.ramTotal):'');
  const t=(id,v)=>{const e=$(id);e.textContent=n(v)?Math.round(v)+'°':'—';e.className='deger '+seviye(v,[80,90]);};
  t('t-cpu',d.cpuTemperature);t('t-gpu',d.temperature);$('gpu').textContent=n(d.gpu)?Math.round(d.gpu)+'%':'—';
  $('indir').textContent=hiz(d.download);$('yukle').textContent=hiz(d.upload);
  const m=d.media||{};
  $('parca').translate=!(m.available&&m.title);$('sanatci').translate=!m.available;$('parca').textContent=m.available&&m.title?m.title:'Müzik çalmıyor';$('sanatci').textContent=m.available?(m.artist||m.source||''):'Spotify veya bir medya uygulamasını aç';
  if(m.artKey!==artKey){artKey=m.artKey||'';const k=$('kapak');if(m.art&&/^(data:image\/|https?:\/\/)/.test(m.art)){const i=document.createElement('img');i.src=m.art;i.alt='';i.id='kapak';k.replaceWith(i);}else if(!m.art&&!artKey&&k.tagName==='IMG'){const x=document.createElement('div');x.className='kapak';x.id='kapak';x.textContent='♪';k.replaceWith(x);}}
  $('oynat').innerHTML=m.playing?'<svg viewBox="0 0 24 24"><path d="M7 4h4v16H7zM13 4h4v16h-4z"/></svg>':'<svg viewBox="0 0 24 24"><path d="M7 4v16l13-8z"/></svg>';
  for(const b of document.querySelectorAll('[data-medya]'))b.disabled=!m.available;
  const a=d.audioControl||{};const s=$('seviye');if(document.activeElement!==s&&n(a.volume))s.value=a.volume;
  $('seviye-yazi').textContent=n(a.volume)?Math.round(a.volume)+'%':'—';$('sessiz').classList.toggle('kapali',!!a.muted);s.disabled=!a.available;
  izleyiciAcik=!!d.monitor?.settings?.desktop;$('izleyici').lastChild.textContent=izleyiciAcik?'İzleyiciyi gizle':'Sistem izleyici';
  $('ram-bosalt').disabled=!d.monitor?.helper&&d.monitor?.helper!==undefined;
  const f=d.focus||{},kalan=f.running&&typeof f.end==='number'?Math.max(0,Math.ceil(f.end-Date.now()/1000)):Math.max(0,f.remaining??1500),sure=f.duration||1500,yarim=!f.running&&kalan>0&&kalan<sure;
  $('odak-sure').textContent=Math.floor(kalan/60)+':'+String(kalan%60).padStart(2,'0');$('odak-kutu').classList.toggle('calisiyor',!!f.running);
  $('odak-bas').textContent=f.running?'Duraklat':yarim?'Devam et':'25 dk başlat';$('odak-bas').dataset.eylem=f.running?'focus-pause':yarim?'focus-resume':'focus-start';
  const om=!!d.gameMode?.active;$('oyun-modu').classList.toggle('acik',om);$('oyun-modu').lastChild.textContent=om?'Oyun modu açık':'Oyun modu';
}
async function yenile(){if(!acik)return;try{ciz(await api('status'+(artKey?'?art='+encodeURIComponent(artKey):'')));}catch{not('Bağlantı yok, değerler eski.');}}
function dongu(){clearInterval(zaman);if(acik){saat();yenile();zaman=setInterval(()=>{saat();yenile();},1500);}}
function not(t){$('not').textContent=t;clearTimeout(not.z);not.z=setTimeout(()=>{$('not').textContent='';},6000);}

host?.addEventListener('message',e=>{const m=e.data;if(m?.action==='dil'&&m.dil!==DIL)dilSec(m.dil);if(m?.action==='state'){acik=!!m.open;document.body.classList.toggle('acik',acik);dongu();if(acik)notOku();}});
$('serit').onclick=()=>host?.postMessage({type:'open'});
$('kapat').onclick=()=>host?.postMessage({type:'close'});
for(const b of document.querySelectorAll('[data-medya]'))b.onclick=()=>api('media',{key:b.dataset.medya}).then(yenile).catch(e=>not(e.message));
$('seviye').oninput=e=>{$('seviye-yazi').textContent=e.target.value+'%';};
$('seviye').onchange=e=>api('audio-control',{key:'volume',value:Number(e.target.value)}).catch(x=>not(x.message));
$('sessiz').onclick=()=>api('audio-control',{key:'mute',value:!son.audioControl?.muted}).then(yenile).catch(e=>not(e.message));
$('ram-bosalt').onclick=async()=>{not('Boşaltılıyor…');const once=son.ramUsed;try{const r=await api('monitor',{action:'boost'});not(r.message||'Tamam');await new Promise(z=>setTimeout(z,2500));const s=await api('status'),fark=typeof once==='number'?once-(s.ramUsed??once):0;if(fark>=64*1048576)not('🎉 '+(fark>=1073741824?(fark/1073741824).toLocaleString('tr-TR',{maximumFractionDigits:1})+' GB':Math.round(fark/1048576)+' MB')+' bellek boşaldı!');}catch(e){not(e.message);}};
$('odak-bas').onclick=()=>api('widgets',{action:$('odak-bas').dataset.eylem||'focus-start',minutes:25}).then(yenile).catch(e=>not(e.message));
$('odak-sifirla').onclick=()=>api('widgets',{action:'focus-reset'}).then(yenile).catch(e=>not(e.message));
// Hızlı not: panel açılınca sunucudaki not okunur; yazmayı bırakınca 1 sn sonra kaydedilir.
let notZaman=0,notYukl=false;
async function notOku(){if(document.activeElement===$('hizli-not'))return;try{const w=await api('widgets');$('hizli-not').value=w.note||'';notYukl=true;$('not-durum').textContent='Kendiliğinden kaydedilir';}catch{}}
$('hizli-not').oninput=()=>{if(!notYukl)return;$('not-durum').textContent='Yazılıyor…';clearTimeout(notZaman);notZaman=setTimeout(async()=>{try{await api('widgets',{action:'note',text:$('hizli-not').value});$('not-durum').textContent='Kaydedildi';}catch(e){$('not-durum').textContent=e.message;}},1000);};
$('oyun-modu').onclick=async()=>{try{const r=await api('game-mode',{active:!son.gameMode?.active});son.gameMode=r;$('oyun-modu').classList.toggle('acik',!!r.active);$('oyun-modu').lastChild.textContent=r.active?'Oyun modu açık':'Oyun modu';not(r.active?'Oyun modu açık'+(r.note?' · '+r.note:''):'Oyun modu kapandı');yenile();}catch(e){not(e.message);}};
$('panel-ac').onclick=()=>{api('desktop-open',{}).catch(()=>{});host?.postMessage({type:'close'});};
for(const b of document.querySelectorAll('[data-git]'))b.onclick=()=>{api('desktop-open',{view:b.dataset.git}).catch(e=>not(e.message));host?.postMessage({type:'close'});};
$('izleyici').onclick=()=>api('monitor',{desktop:!izleyiciAcik}).then(yenile).catch(e=>not(e.message));
document.addEventListener('keydown',e=>{if(e.key==='Escape')host?.postMessage({type:'close'});});
document.addEventListener('contextmenu',e=>e.preventDefault());
