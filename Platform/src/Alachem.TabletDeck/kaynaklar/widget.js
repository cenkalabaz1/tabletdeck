// Masaüstü Sistem izleyici (DeckHost "widget" kipi). /api/monitor her 1,5 sn okunur.
const token=new URLSearchParams(location.hash.slice(1)).get('token')||'';
import{DIL,dilYukle,dilSec}from'/ui/dil.js';
dilYukle();
const host=window.chrome?.webview;
const $=id=>document.getElementById(id);
const ADLAR={cpu:'İşlemci',ram:'Bellek',gpu:'Ekran kartı',disk:'Disk (sistem)',net:'Ağ',cpuTemperature:'CPU sıcaklığı',temperature:'GPU sıcaklığı',cpuPower:'CPU gücü',gpuPower:'GPU gücü',vram:'VRAM',fps:'FPS'};
let son={},mesgul=false,koptu=false,odakSon=null;

async function api(yol,govde){
  const r=await fetch('/api/'+yol,{method:govde?'POST':'GET',headers:{'X-Deck-Token':token,'Content-Type':'application/json'},body:govde?JSON.stringify(govde):undefined});
  const v=await r.json();if(!r.ok)throw Error(v.error||'İşlem yapılamadı');return v;
}
const n=v=>typeof v==='number'&&isFinite(v);
const hiz=b=>!n(b)?'—':b>=1048576?(b/1048576).toFixed(1)+' MB/s':b>=1024?(b/1024).toFixed(0)+' KB/s':Math.round(b)+' B/s';
const kisa=b=>!n(b)?'—':b>=1048576?(b/1048576).toFixed(1)+'M':b>=1024?Math.round(b/1024)+'K':Math.round(b)+'B';
function seviye(k,v){if(!n(v))return'';const s=k.endsWith('emperature')||k==='temperature'?[80,90]:[75,90];return v>=s[1]?'kotu':v>=s[0]?'uyari':'';}
function deger(k,d){
  switch(k){
    case'cpu':case'gpu':case'ram':case'disk':case'vram':return{y:d[k],m:n(d[k])?Math.round(d[k])+'%':'—'};
    case'cpuTemperature':case'temperature':return{y:d[k],m:n(d[k])?Math.round(d[k])+'°C':'—'};
    case'cpuPower':case'gpuPower':return{y:n(d[k])?Math.min(100,d[k]/3):null,m:n(d[k])?Math.round(d[k])+' W':'—'};
    case'fps':return{y:n(d.fps)?Math.min(100,d.fps/2.4):null,m:n(d.fps)?Math.round(d.fps)+'':'—'};
    case'net':return{y:null,m:'↓ '+hiz(d.download)+'  ↑ '+hiz(d.upload)};
  }
  return{y:null,m:'—'};
}
function halka(id,v){
  const h=$(id),c=h.querySelector('.dolu'),r=19,cevre=2*Math.PI*r;
  c.style.strokeDasharray=cevre;c.style.strokeDashoffset=cevre*(1-Math.max(0,Math.min(100,n(v)?v:0))/100);
  h.querySelector('b').textContent=n(v)?Math.round(v)+'%':'—';h.className='halka '+seviye('x',v);
}
function ciz(d){
  son=d;const olculer=d.settings?.metrics||['cpu','ram'];
  halka('h-cpu',d.cpu);halka('h-ram',d.ram);
  const oz=$('ozet');oz.replaceChildren();
  const t=[n(d.cpuTemperature)?'CPU '+Math.round(d.cpuTemperature)+'°':null,n(d.temperature)?'GPU '+Math.round(d.temperature)+'°':null].filter(Boolean).join(' · ');
  const a=document.createElement('strong');a.textContent=t||(n(d.gpu)?'GPU '+Math.round(d.gpu)+'%':'Sistem izleyici');
  const b=document.createElement('span');b.textContent='↓ '+kisa(d.download)+'/s   ↑ '+kisa(d.upload)+'/s';
  const c=document.createElement('span');c.textContent=[n(d.gpu)?'GPU '+Math.round(d.gpu)+'%':null,n(d.disk)?'Disk '+Math.round(d.disk)+'%':null].filter(Boolean).join(' · ');
  const f=d.focus||{},kalan=f.running&&typeof f.end==='number'?Math.max(0,Math.ceil(f.end-Date.now()/1000)):0;
  if(f.running){c.textContent='⏱ Odak '+Math.floor(kalan/60)+':'+String(kalan%60).padStart(2,'0');c.className='odak';}
  if(odakSon&&odakSon.running&&odakSon.end===f.end&&kalan===0){document.body.classList.add('bitti');$('not').textContent='⏰ Süre doldu!';c.textContent='⏰ Süre doldu';c.className='odak';setTimeout(()=>document.body.classList.remove('bitti'),12000);}
  odakSon={running:f.running,end:f.end};
  oz.append(a,b,c);
  const l=$('satirlar');l.replaceChildren();
  for(const k of olculer){
    const v=deger(k,d),s=document.createElement('div');s.className='satir '+seviye(k,v.y);
    const ad=document.createElement('span');ad.textContent=ADLAR[k]||k;
    const serit=document.createElement('div');serit.className='serit';const i=document.createElement('i');i.style.width=(n(v.y)?Math.max(0,Math.min(100,v.y)):0)+'%';serit.append(i);
    if(k==='net')serit.style.visibility='hidden';
    const em=document.createElement('em');em.textContent=v.m;if(k==='net')em.style.gridColumn='2 / 4';
    s.append(ad,...(k==='net'?[em]:[serit,em]));l.append(s);
  }
  oyunCiz(!!d.gameMode);
  $('hizlandir').disabled=mesgul||!d.helper;$('hizlandir').title=d.helper?'Uygulamaların kullanmadığı belleği bırakır':'ALACHEM yardımcısı kurulu değil';
  boyut();
}
function boyut(){const k=$('kok');host?.postMessage({type:'size',w:Math.ceil(k.offsetWidth),h:Math.ceil(k.offsetHeight)});}
async function yenile(){const kopuk='Bağlantı yok, değerler eski.';try{ciz(await api('monitor'));if(koptu){koptu=false;$('not').textContent='';boyut();}}catch{koptu=true;$('not').textContent=kopuk;boyut();}}

$('tutamak').addEventListener('mousedown',e=>{if(e.button===0&&!e.target.closest('button'))host?.postMessage({type:'drag'});});
$('ac').onclick=()=>{document.body.classList.toggle('acik');$('ac').textContent=document.body.classList.contains('acik')?'▴':'▾';boyut();};
function oyunCiz(a){const b=$('oyun');b.classList.toggle('acik',a);b.setAttribute('aria-pressed',a);b.title=a?'Oyun modu açık · kapatmak için bas':'Oyun modu kapalı · açmak için bas';}
$('oyun').onclick=async()=>{const ac=!$('oyun').classList.contains('acik');oyunCiz(ac);
  try{const r=await api('game-mode',{active:ac});oyunCiz(!!r.active);$('not').textContent=r.active?'Oyun modu açık'+(r.note?' · '+r.note:''):'Oyun modu kapandı';}catch(e){oyunCiz(!ac);$('not').textContent=e.message;}
  boyut();setTimeout(()=>{$('not').textContent='';boyut();},6000);};
$('panel').onclick=()=>api('desktop-open',{}).catch(()=>{});
$('gizle').onclick=()=>api('monitor',{desktop:false}).catch(()=>{});
$('hizlandir').onclick=async()=>{mesgul=true;$('hizlandir').disabled=true;$('hizlandir').textContent='Boşaltılıyor…';$('not').textContent='';
  try{const r=await api('monitor',{action:'boost'});$('not').textContent=r.message;}catch(e){$('not').textContent=e.message;}
  mesgul=false;$('hizlandir').textContent="RAM'i boşalt";await yenile();setTimeout(()=>{$('not').textContent='';boyut();},8000);};
// Sağ tık: DeckHost'un koyu menüsünü açar. Menüden gelen komutlar: kompakt/ayrıntılı, boşaltılıyor, yenile.
document.addEventListener('contextmenu',e=>{e.preventDefault();host?.postMessage({type:'menu',acik:document.body.classList.contains('acik')});});
host?.addEventListener('message',e=>{const m=e.data||{};
  if(m.action==='compact'){document.body.classList.toggle('acik',!m.on);$('ac').textContent=m.on?'▾':'▴';boyut();}
  else if(m.action==='dil'&&m.dil!==DIL)dilSec(m.dil);
  else if(m.action==='boosting'){$('not').textContent='Bellek boşaltılıyor…';boyut();}
  else if(m.action==='refresh'){yenile();$('not').textContent='Bellek boşaltıldı.';setTimeout(()=>{$('not').textContent='';boyut();},6000);}});
yenile();setInterval(yenile,1500);
