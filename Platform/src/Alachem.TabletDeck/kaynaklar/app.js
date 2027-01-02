import{personalWidgets,DIL,cevir,ham,dilDugme,onPc}from'./ui/core.js';
import{dilYukle}from'./ui/dil.js';
import{PAUSABLE,isPaused,isRunning,NEW_MODULES,audioVisible,audioInterval}from'/ui/core.js';
import{state,MODULES,$,$$,el,button,icon,gorsel,api,widget,config,notify,safe,active,dialog}from'/ui/core.js';
import{renderCard,renderAll,renderAudio}from'/ui/renderers.js';
import{duration}from'/ui/core.js';
import{layout,heights,GAP}from'/ui/layout.js';
import{show,views}from'/ui/dialogs.js';
import{accountDialog,accountInit}from'/ui/account.js';
import{openSettings,showDashboard,updatePill,uzakOnay}from'/ui/settings-page.js';
import{girisEkrani}from'/ui/giris.js';
import{baglantiKapisi}from'/ui/baglan.js';
await dilYukle();
await baglantiKapisi();
if(DIL==='en'){const sor=window.confirm.bind(window);window.confirm=s=>sor(s.split('\n').map(x=>cevir(x)).join('\n'));}
window.chrome?.webview?.postMessage({type:'dil',dil:DIL});   // PC penceresi: hızlı panel, masaüstü izleyici, tepsi menüsü ve oyun içi gösterge aynı dile geçer
views.account=accountDialog;
views.settings=()=>openSettings();   // Ayarlar artık pencere değil, sol menüden açılan sayfa

let audioTimer=0,audioBusy=false,audioErrors=0;
const dashboard=$('#dashboard'),cards=new Map();let catalogStatus='',failed=0,widgetsBusy=false,padBusy=false,lightingBusy=false,suppressUntil=0;
$('.brand').addEventListener('click',event=>{event.preventDefault();showDashboard();goPage(0);});
state.renderCard=renderCard;
const observer=new IntersectionObserver(entries=>{let audioEntered=false;for(const e of entries){if(e.isIntersecting){state.visible.add(e.target.dataset.key);renderCard(e.target.dataset.key);}else state.visible.delete(e.target.dataset.key);if(e.target.dataset.key==='music'&&e.isIntersecting)audioEntered=true;}if(audioEntered)audioTick();},{rootMargin:'100px'});
function updateClock(){const now=new Date();$('#clock').textContent=now.toLocaleTimeString('tr-TR',{hour:'2-digit',minute:'2-digit'});$('#date').textContent=now.toLocaleDateString('tr-TR',{day:'numeric',month:'long',weekday:'short'});}
// Canlı arka plan: panonun arkasında yavaşça kayan üç renk lekesi. Müzik çalarken renkler albüm kapağından,
// çalmıyorken günün saatinden gelir. Renk geçişi CSS'te (@property) yumuşak yapılır; hareket yalnız transform'dur.
const ZAMAN_RENK=[[0,['#3b2f7a','#1d4a6e','#5b2a5e']],[6,['#2f6f66','#a8664a','#3a5a8c']],[11,['#2d6b8a','#3f7f5f','#6a5a9a']],[17,['#8a4b3a','#6a3a6e','#b07a3a']],[22,['#3b2f7a','#1d4a6e','#5b2a5e']]];
let zeminAnahtar='',zeminIs=0;
function zeminBoya(r){const z=document.getElementById('canli-zemin');if(!z)return;r.forEach((c,i)=>z.style.setProperty('--z'+(i+1),c));}
function kapakRenkleri(src){return new Promise(ok=>{const img=new Image();img.onload=()=>{try{const n=24,c=document.createElement('canvas');c.width=c.height=n;const x=c.getContext('2d',{willReadFrequently:true});x.drawImage(img,0,0,n,n);const p=x.getImageData(0,0,n,n).data,kova=new Map();
  for(let i=0;i<p.length;i+=4){const r=p[i],g=p[i+1],b=p[i+2],mx=Math.max(r,g,b),mn=Math.min(r,g,b);if(mx<28)continue;const doy=mx?(mx-mn)/mx:0,a=(r>>5)<<6|(g>>5)<<3|(b>>5),o=kova.get(a)||{n:0,r:0,g:0,b:0,s:0};o.n++;o.r+=r;o.g+=g;o.b+=b;o.s+=doy;kova.set(a,o);}
  const aday=[...kova.values()].map(o=>({r:o.r/o.n,g:o.g/o.n,b:o.b/o.n,puan:o.n*(.35+o.s/o.n)})).sort((a,b)=>b.puan-a.puan),secim=[];
  for(const a of aday){if(secim.every(s=>Math.hypot(s.r-a.r,s.g-a.g,s.b-a.b)>70))secim.push(a);if(secim.length===3)break;}
  if(!secim.length)return ok(null);while(secim.length<3)secim.push(secim[secim.length-1]);
  ok(secim.map(s=>{const m=Math.max(s.r,s.g,s.b,1),f=Math.min(1.6,190/m);return`rgb(${Math.round(Math.min(255,s.r*f))} ${Math.round(Math.min(255,s.g*f))} ${Math.round(Math.min(255,s.b*f))})`;}));}catch{ok(null);}};img.onerror=()=>ok(null);img.src=src;});}
function zemin(){if(document.documentElement.dataset.backdrop!=='live')return;const m=state.live?.media||{},kapak=m.available&&m.playing&&typeof m.art==='string'&&/^data:image\//.test(m.art),saat=new Date().getHours(),anahtar=kapak?'k:'+(m.artKey||m.art.length):'s:'+saat;if(anahtar===zeminAnahtar)return;zeminAnahtar=anahtar;const is=++zeminIs,zaman=ZAMAN_RENK.filter(([h])=>h<=saat).pop()[1];
  if(!kapak)return zeminBoya(zaman);kapakRenkleri(m.art).then(r=>{if(is===zeminIs)zeminBoya(r||zaman);});}
setInterval(zemin,60000);
// Müzik çalarken müzik kartının simgesi ses dalgasına döner; işlemci/ekran kartı zorlanınca sistem kartının kenarı parlar.
function kartDurum(){const d=state.live||{},m=d.media||{},n=v=>typeof v==='number'&&isFinite(v)?v:0;document.querySelector('.widget[data-key=music]')?.classList.toggle('caliyor',!!(m.available&&m.playing));const s=document.querySelector('.widget[data-key=system]');if(s){const yuk=Math.max(n(d.cpu),n(d.gpu)),isi=Math.max(n(d.cpuTemperature),n(d.temperature));s.classList.toggle('zorlaniyor',yuk>=85||isi>=85);s.classList.toggle('cok',yuk>=95||isi>=92);if(isi>=85||yuk>=95)s.style.setProperty('--ton','var(--danger)');else if(isi>=70||yuk>=75)s.style.setProperty('--ton','var(--amber)');else s.style.removeProperty('--ton');}
  // Müzik kartı albüm kapağının renklerini alır.
  const mk=document.querySelector('.widget[data-key=music]');if(mk){const ak=m.available&&typeof m.art==='string'&&/^data:image\//.test(m.art)?(m.artKey||String(m.art.length)):'';if((mk.dataset.kapak||'')!==ak){mk.dataset.kapak=ak;if(!ak){mk.classList.remove('kapakli');mk.style.removeProperty('--ton');mk.style.removeProperty('--ton2');}else kapakRenkleri(m.art).then(r=>{if(mk.dataset.kapak!==ak)return;if(!r){mk.classList.remove('kapakli');return;}mk.style.setProperty('--ton',r[0]);mk.style.setProperty('--ton2',r[1]);mk.classList.add('kapakli');});}}}
// Karşılama satırı: saate göre selam ve ad; altında hava durumu, açık oyun, çalan şarkı ve bilgisayarın durumu.
let hava=null,havaZaman=0;
const HAVA=[[0,DIL==='en'?'Clear':'Açık','☀️'],[1,'Az bulutlu','🌤️'],[2,'Parçalı bulutlu','⛅'],[3,DIL==='en'?'Overcast':'Kapalı','☁️'],[45,'Sisli','🌫️'],[51,'Çisenti','🌦️'],[56,'Dondurucu çisenti','🌧️'],[61,'Yağmurlu','🌧️'],[66,'Dondurucu yağmur','🌧️'],[71,'Karlı','🌨️'],[77,'Kar taneleri','🌨️'],[80,'Sağanak','🌦️'],[85,'Kar sağanağı','🌨️'],[95,'Gök gürültülü','⛈️']];
async function havaAl(){havaZaman=Date.now();try{hava=await api('weather');}catch{hava=null;}karsilama();const p=document.getElementById('main-dialog');if(p?.open&&p.classList.contains('hava-penceresi'))havaPenceresi();}
const havaBul=(code,gunduz=true)=>{let h=HAVA[0];for(const x of HAVA)if((code??0)>=x[0])h=x;return!gunduz&&(code??0)<=2?[h[0],code===0?'Açık (gece)':h[1],code===0?'🌙':'☁️']:h;};
const YON=DIL==='en'?['N','NE','E','SE','S','SW','W','NW']:['K','KD','D','GD','G','GB','B','KB'],yuzde=v=>DIL==='en'?v+'%':'%'+v,yon=d=>typeof d==='number'?YON[Math.round(d/45)%8]:'';
const saatYaz=t=>typeof t==='string'?t.slice(11,16):'—';
// Üst çubuktaki hava düğmesi: TabletDeck adının hemen yanında. Basınca ayrıntılı önizleme açılır.
function havaDugme(){const b=document.getElementById('pano-hava');if(!b)return;const n=v=>typeof v==='number'&&isFinite(v),ik=b.querySelector('.pano-hava-ikon'),y=b.querySelector('.pano-hava-yazi');
  if(hava?.city&&n(hava.temp)){const h=havaBul(hava.code,hava.isDay!==false);ik.textContent=h[2];y.replaceChildren(el('b',Math.round(hava.temp)+'°'),ham(el('small',hava.city)));b.title=h[1]+(n(hava.high)?' · '+Math.round(hava.low)+'° / '+Math.round(hava.high)+'°':'')+' · ayrıntılar için bas';b.classList.remove('bos');}
  else{ik.textContent='⛅';y.replaceChildren(el('b','Hava'),el('small',hava?.error?'Alınamadı':'Şehir seç'));b.title=hava?.error||'Hava durumu için şehir seç';b.classList.add('bos');}}
document.getElementById('pano-hava')?.addEventListener('click',()=>havaPenceresi(true));
function havaPenceresi(yeni){const n=v=>typeof v==='number'&&isFinite(v),r=v=>n(v)?Math.round(v):'—';let d=document.getElementById('main-dialog'),govde;
  if(yeni||!d?.open||!d.classList.contains('hava-penceresi')){const x=dialog('Hava durumu',hava?.city?[hava.city,hava.region,hava.country].filter(Boolean).filter((v,i,a)=>a.indexOf(v)===i).join(', '):'Şehrini seç, 7 günlük tahmin burada görünsün.');d=x.dialog;d.classList.add('hava-penceresi');govde=x.body;}else govde=d.querySelector('.modal-content');const alt=d.querySelector('.modal-header p');if(alt)alt.translate=!hava?.city;if(alt)alt.textContent=hava?.city?[hava.city,hava.region,hava.country].filter(Boolean).filter((v,i,a)=>a.indexOf(v)===i).join(', '):'Şehrini seç, 7 günlük tahmin burada görünsün.';
  govde.replaceChildren();
  if(hava?.city&&n(hava.temp)){const h=havaBul(hava.code,hava.isDay!==false),bugun=hava.daily?.[0]||{};
    const ust=el('div','','hava-ust');const ik=el('div',h[2],'hava-buyuk-ikon'),sol=el('div');sol.append(el('strong',r(hava.temp)+'°','hava-derece'),el('span',h[1],'hava-aciklama'),el('small','Hissedilen '+r(hava.feels)+'° · En yüksek '+r(hava.high)+'° · En düşük '+r(hava.low)+'°'));ust.append(ik,sol);govde.append(ust);
    const ay=el('div','','hava-ayrinti');const kutu=(a,v,alt='')=>{const k=el('div','','hava-kutu');k.append(el('span',a),el('b',v));if(alt)k.append(el('small',alt));ay.append(k);};
    kutu('Nem',yuzde(r(hava.humidity)));kutu('Rüzgâr',r(hava.wind)+' km/s',yon(hava.windDir)+(n(hava.gusts)?' · hamle '+r(hava.gusts):''));kutu('Yağış ihtimali',yuzde(r(bugun.rain)),n(bugun.rainSum)?bugun.rainSum.toLocaleString('tr-TR',{maximumFractionDigits:1})+' mm bugün':'');kutu('Basınç',r(hava.pressure)+' hPa');
    kutu('Bulut',yuzde(r(hava.clouds)));kutu('UV',n(bugun.uv)?bugun.uv.toLocaleString('tr-TR',{maximumFractionDigits:1}):'—',n(bugun.uv)?(bugun.uv>=8?'Çok yüksek':bugun.uv>=6?'Yüksek':bugun.uv>=3?'Orta':'Düşük'):'');kutu('Gün doğumu',saatYaz(bugun.sunrise));kutu('Gün batımı',saatYaz(bugun.sunset));govde.append(ay);
    if(hava.hourly?.length){govde.append(el('h3','24 saat','hava-baslik'));const s=el('div','','hava-saatler');hava.hourly.forEach((x,i)=>{const k=el('div','','hava-saat');k.append(el('span',i===0?'Şimdi':saatYaz(x.time)),el('i',havaBul(x.code,x.isDay)[2]),el('b',r(x.temp)+'°'),el('small',n(x.rain)&&x.rain>0?'💧'+r(x.rain)+'%':''));s.append(k);});govde.append(s);}
    if(hava.daily?.length){govde.append(el('h3','7 günlük tahmin','hava-baslik'));const lo=Math.min(...hava.daily.map(x=>x.min).filter(n)),hi=Math.max(...hava.daily.map(x=>x.max).filter(n)),aralik=Math.max(1,hi-lo),liste=el('div','','hava-gunler');
      hava.daily.forEach((x,i)=>{const g=el('div','','hava-gun'),hb=havaBul(x.code);const ad=i===0?'Bugün':i===1?'Yarın':new Date(x.date+'T12:00').toLocaleDateString('tr-TR',{weekday:'long'});const ac=el('div','','hava-gun-ad');ac.append(el('b',ad),el('small',hb[1]));
        const bar=el('div','','hava-bar'),dol=el('i');if(n(x.min)&&n(x.max)){dol.style.left=((x.min-lo)/aralik*100)+'%';dol.style.right=((hi-x.max)/aralik*100)+'%';}bar.append(dol);
        g.append(el('span',hb[2],'hava-gun-ikon'),ac,el('span',n(x.rain)&&x.rain>0?'💧'+r(x.rain)+'%':'','hava-gun-yagis'),el('span',r(x.min)+'°','hava-min'),bar,el('span',r(x.max)+'°','hava-max'));g.title='Rüzgâr en çok '+r(x.wind)+' km/s · UV '+(n(x.uv)?x.uv.toLocaleString('tr-TR',{maximumFractionDigits:1}):'—')+' · Gün doğumu '+saatYaz(x.sunrise)+', batımı '+saatYaz(x.sunset);liste.append(g);});govde.append(liste);}
  }else if(hava?.error)govde.append(el('p',hava.error+(hava.city?' ('+hava.city+')':'')+'. Şehir adını kontrol et.','hava-hata'));
  else govde.append(el('p','Henüz şehir seçilmedi. Aşağıya şehrini yaz; anlık durum, 24 saatlik ve 7 günlük tahmin burada görünür.','hint'));
  const form=el('form','','hava-form'),giris=document.createElement('input');giris.type='text';giris.maxLength=60;giris.placeholder='Şehir, örneğin İstanbul';giris.value=state.config.weatherCity||'';giris.setAttribute('aria-label','Şehir');const kaydet=button('Göster','','search','secondary');kaydet.type='submit';form.append(giris,kaydet);
  form.onsubmit=async e=>{e.preventDefault();kaydet.disabled=true;try{await config({weatherCity:giris.value.trim().slice(0,60)});hava=null;await havaAl();havaPenceresi();}catch(x){notify(x.message);}finally{kaydet.disabled=false;}};
  govde.append(form,el('p','Veri: Open-Meteo · 30 dakikada bir yenilenir'+(n(hava?.updated)?' · son '+new Date(hava.updated*1000).toLocaleTimeString('tr-TR',{hour:'2-digit',minute:'2-digit'}):''),'hava-kaynak'));}
state.havaYenile=()=>{hava=null;havaAl();};
function karsilama(){const b=document.getElementById('karsilama-baslik'),c=document.getElementById('karsilama-cipler');if(!b)return;if(Date.now()-havaZaman>15*60000)havaAl();
  const s=new Date().getHours(),ad=(state.config?.profileName??localStorage.getItem('deck-greeting')??'').trim(),selam=s<5?'İyi geceler':s<11?'Günaydın':s<17?'İyi günler':s<22?'İyi akşamlar':'İyi geceler';b.textContent=ad?selam+', '+ad:selam;
  const cip=[],d=state.live||{},m=d.media||{},n=v=>typeof v==='number'&&isFinite(v);
  havaDugme();
  const om=d.gameMode;if(om&&'active' in om){if(oyunModuOnce!==null&&oyunModuOnce!==om.active)notify(om.active?'⚡ Oyun modu açıldı'+(om.game?' · '+om.game:'')+(om.note?' · '+om.note:''):'⚡ Oyun modu kapandı'+(om.note?' · '+om.note:''));oyunModuOnce=om.active;
    oyunLogosu(om);}
  if(d.gameDetection?.active)cip.push(['oyun','🎮 '+(d.gameDetection.game?.name||'Oyun')+' açık','İyi oyunlar']);
  const hs=haftaOzeti();if(hs.toplam>=60)cip.push(['hafta','🏆 Bu hafta '+duration(hs.toplam)+' oyun','Haftalık özet ve rozetler']);
  if(m.available&&m.playing&&m.title)cip.push(['muzik','♪ '+m.title+(m.artist?' — '+m.artist:''),cevir('Müzik köşesine git')]);
  const tipler=cip.map(x=>x[0]).join('|');if(c.dataset.tip===tipler&&c.children.length===cip.length){[...c.children].forEach((e,i)=>{if(e.textContent!==cip[i][1])e.textContent=cip[i][1];e.title=cip[i][2]||'';});return;}c.dataset.tip=tipler;
  c.replaceChildren(...cip.map(([tur,yazi,alt])=>{const e=document.createElement('button');e.type='button';e.className='karsilama-cip '+tur;if(tur==='muzik')e.translate=false;e.textContent=yazi;if(alt)e.title=alt;
    e.onclick=()=>{if(tur==='muzik')state.goTo('music');else if(tur.startsWith('hava'))openSettings('gorunum');else if(tur==='hafta')haftaPenceresi();};return e;}));}
setInterval(karsilama,60000);
// ===== Oyun modu: güç planı yüksek performans, RAM boşaltma, hızlı paneli gizleme; oyun bitince geri alır =====
var oyunModuOnce=null;
// ===== Odak sayacı: üst çubukta kalan süre; basınca küçük pencere. Süre dolunca bildirim. =====
let odakOnce=null;
function odakKalan(f){if(!f)return 0;return f.running&&typeof f.end==='number'?Math.max(0,Math.ceil(f.end-Date.now()/1000)):Math.max(0,f.remaining??0);}
function odakDugme(){const b=document.getElementById('pano-odak');if(!b)return;const lf=state.live?.focus,wf=state.widgets.focus;if(!state.personal&&lf&&(!wf||lf.running!==wf.running||lf.end!==wf.end||lf.duration!==wf.duration||(!lf.running&&lf.remaining!==wf.remaining)))state.widgets={...state.widgets,focus:lf};
  const f=state.widgets.focus,kalan=odakKalan(f),sure=f?.duration||1500,yarim=!f?.running&&kalan>0&&kalan<sure;
  b.classList.toggle('calisiyor',!!f?.running);b.classList.toggle('yarim',yarim);b.querySelector('.pano-odak-yazi').textContent=f?.running||yarim?duration(kalan):'';
  b.title=f?.running?'Odak: '+duration(kalan)+' kaldı · ayrıntı için bas':yarim?'Odak duraklatıldı · '+duration(kalan)+' kaldı':'Odak ve mola sayacı';
  if(odakOnce&&odakOnce.running&&f?.running&&odakOnce.end===f.end&&kalan===0&&odakOnce.kalan>0)odulBildir('⏰ Süre doldu! '+(sure<=600?'Mola bitti, odaklanma zamanı.':'Kısa bir mola ver, gözlerini dinlendir.'));
  odakOnce=f?{running:f.running,end:f.end,kalan}:null;
  const p=document.getElementById('main-dialog');if(p?.open&&p.classList.contains('odak-penceresi'))odakCiz(p);}
function odakCiz(p){const f=state.widgets.focus,kalan=odakKalan(f),sure=f?.duration||1500;p.querySelector('.odak-buyuk').textContent=duration(kalan);p.querySelector('.odak-serit i').style.width=Math.max(0,Math.min(100,(1-kalan/sure)*100))+'%';
  const yarim=!f?.running&&kalan>0&&kalan<sure,a=p.querySelector('.odak-ana');a.lastChild.textContent=f?.running?'Duraklat':yarim?'Devam et':'Başlat';const ik=f?.running?'pause':'play';if(a.dataset.ikon!==ik){a.firstElementChild?.replaceWith(icon(ik));a.dataset.ikon=ik;}a.dataset.eylem=f?.running?'focus-pause':yarim?'focus-resume':'focus-start';}
function odakPenceresi(){const{dialog:d,body:g}=dialog('Odak ve mola','Süre dolunca bildirim gelir. Hızlı panelde ve masaüstü izleyicide de görünür.');d.classList.add('odak-penceresi');
  const yap=async(eylem,govde={})=>{try{await widget(eylem,govde);if(!state.personal)state.live.focus=state.widgets.focus;odakDugme();}catch(e){notify(e.message);}};
  const hazir=el('div','','odak-hazir');for(const[m,ad]of[[25,'25 dk odak'],[5,'5 dk mola'],[15,'15 dk mola'],[50,'50 dk derin']]){const x=button(ad,'','timer','secondary');x.onclick=()=>yap('focus-start',{minutes:m});hazir.append(x);}
  const serit=el('div','','odak-serit');serit.append(el('i'));const ana=button('Başlat','','play','primary');ana.classList.add('odak-ana');ana.onclick=()=>yap(ana.dataset.eylem,{minutes:25});const sifir=button('Sıfırla','','history','secondary');sifir.onclick=()=>yap('focus-reset');
  const alt=el('div','','toolbar');alt.append(ana,sifir);g.append(el('div','25:00','odak-buyuk'),serit,hazir,alt);odakCiz(d);}
document.getElementById('pano-odak')?.addEventListener('click',odakPenceresi);
setInterval(odakDugme,1000);
function oyunLogosu(om){const b=document.getElementById('pano-oyun');if(!b)return;const a=!!om?.active;b.classList.toggle('acik',a);b.setAttribute('aria-pressed',a);
  b.title=a?'Oyun modu açık'+(om.game?' · '+om.game:'')+(om.note?' · '+om.note:'')+' · kapatmak için bas':'Oyun modu kapalı · açmak için bas (güç planı yüksek performans, RAM boşaltma, hızlı paneli gizleme)';
  if(!b.onclick)b.onclick=()=>{b.classList.add('basildi');setTimeout(()=>b.classList.remove('basildi'),450);oyunModuDegistir(!b.classList.contains('acik'));};}
async function oyunModuDegistir(ac){try{const r=await api('game-mode',{active:ac});state.live.gameMode=r;oyunModuOnce=r.active;oyunLogosu(r);karsilama();notify(r.active?'⚡ Oyun modu açıldı'+(r.note?' · '+r.note:''):'⚡ Oyun modu kapandı'+(r.note?' · '+r.note:''));}catch(e){notify(e.message);}}
// ===== Küçük ödüller: RAM boşaltınca kazanılan bellek, oyun süresi eşikleri, haftalık özet ve rozetler =====
function odulBildir(metin){notify(metin);const t=$('#toast');t.classList.add('odul');clearTimeout(odulBildir.z);odulBildir.z=setTimeout(()=>t.classList.remove('odul'),6500);}
const haftaBasi=(z=new Date())=>{const d=new Date(z);d.setHours(0,0,0,0);d.setDate(d.getDate()-((d.getDay()+6)%7));return d.getTime()/1000;};
function odulKaydi(){try{const k=JSON.parse(localStorage.getItem('deck-odul')||'{}'),h=haftaBasi();if(k.hafta!==h)return{hafta:h,ram:0,bosaltma:0,gecmisRam:k.ram||0};return k;}catch{return{hafta:haftaBasi(),ram:0,bosaltma:0};}}
async function ramOdulu(once){if(typeof once!=='number')return;await new Promise(r=>setTimeout(r,2500));try{const s=await api('status'),fark=once-(s.ramUsed??once);if(fark<64*1048576)return;const k=odulKaydi();k.ram=(k.ram||0)+fark;k.bosaltma=(k.bosaltma||0)+1;localStorage.setItem('deck-odul',JSON.stringify(k));
  const gb=b=>(b/1073741824).toLocaleString('tr-TR',{maximumFractionDigits:1});odulBildir('🎉 '+(fark>=1073741824?gb(fark)+' GB':Math.round(fark/1048576)+' MB')+' bellek boşaldı! Bu hafta toplam '+gb(k.ram)+' GB kazandın.');}catch{}}
let oyunGoruldu=0;
function oyunOdulu(){const o=state.widgets?.currentSession,d=state.live?.gameDetection;if(!o&&!d?.active){oyunGoruldu=0;return;}const bas=o?.start||(oyunGoruldu||=Date.now()/1000),sure=Date.now()/1000-bas,saat=Math.floor(sure/3600);if(saat<1)return;
  const anahtar='deck-odul-oyun:'+Math.round(bas)+':'+saat;if(localStorage.getItem(anahtar))return;localStorage.setItem(anahtar,'1');const ad=o?.name||d?.game?.name||'Oyun';
  odulBildir(saat>=3?'🔥 '+ad+' · '+saat+' saattir oyundasın! Maraton rozeti senin. Biraz su iç, gözlerini dinlendir.':'🎮 '+ad+' · '+saat+' saattir oyundasın. Gözlerini dinlendirmek için kısa bir mola iyi gelir.');}
function haftaOzeti(){const h=haftaBasi(),onceki=h-7*86400,list=[...(state.widgets?.sessions||[])],o=state.widgets?.currentSession;if(o)list.unshift({...o,duration:o.duration??(Date.now()/1000-o.start)});
  const bu=list.filter(s=>s.start>=h),gecen=list.filter(s=>s.start>=onceki&&s.start<h),top=a=>a.reduce((t,s)=>t+(s.duration||0),0),gun=Array(7).fill(0),oyunlar=new Map();
  for(const s of bu){gun[Math.min(6,Math.floor((s.start-h)/86400))]+=s.duration||0;oyunlar.set(s.name||'Oyun',(oyunlar.get(s.name||'Oyun')||0)+(s.duration||0));}
  return{bu,toplam:top(bu),gecen:top(gecen),gun,oyunlar:[...oyunlar].sort((a,b)=>b[1]-a[1]),enUzun:bu.reduce((m,s)=>Math.max(m,s.duration||0),0),fps:(()=>{const f=bu.map(s=>s.averageFps).filter(v=>typeof v==='number');return f.length?f.reduce((a,b)=>a+b,0)/f.length:null;})(),hepsi:list};}
function haftaPenceresi(){const z=haftaOzeti(),k=odulKaydi(),{dialog:d,body:g}=dialog('Bu hafta','Pazartesiden bu yana oyun süren, rekorların ve rozetlerin.');d.classList.add('hafta-penceresi');
  const ust=el('div','','hafta-ust');const kutu=(a,v,alt='')=>{const x=el('div','','hafta-kutu');x.append(el('span',a),el('b',v));if(alt)x.append(el('small',alt));ust.append(x);};
  const deg=z.gecen?Math.round((z.toplam-z.gecen)/z.gecen*100):null;kutu('Toplam oyun',duration(z.toplam),deg===null?'Geçen hafta kayıt yok':(deg>=0?'▲ %'+deg:'▼ %'+Math.abs(deg))+' geçen haftaya göre');kutu('Oturum',String(z.bu.length),z.enUzun?'En uzunu '+duration(z.enUzun):'');kutu('Ortalama FPS',typeof z.fps==='number'?String(Math.round(z.fps)):'—','RTSS ölçümü varsa');kutu('Boşaltılan bellek',((k.ram||0)/1073741824).toLocaleString('tr-TR',{maximumFractionDigits:1})+' GB',(k.bosaltma||0)+' kez');g.append(ust);
  g.append(el('h3','Günlere göre','hafta-baslik'));const cubuk=el('div','','hafta-cubuk'),mx=Math.max(1,...z.gun),bugun=(new Date().getDay()+6)%7;['Pzt','Sal','Çar','Per','Cum','Cmt','Paz'].forEach((ad,i)=>{const s=el('div','','hafta-gun'+(i===bugun?' bugun':''));const b=el('i');b.style.height=Math.max(3,z.gun[i]/mx*100)+'%';const sut=el('div','','hafta-sutun');sut.append(b);s.title=ad+': '+(z.gun[i]?duration(z.gun[i]):'oyun yok');s.append(sut,el('span',ad));cubuk.append(s);});g.append(cubuk);
  if(z.oyunlar.length){g.append(el('h3','En çok oynadıkların','hafta-baslik'));const l=el('div','','hafta-oyunlar');z.oyunlar.slice(0,5).forEach(([ad,s],i)=>{const r=el('div','','hafta-oyun');r.append(el('b',['🥇','🥈','🥉','4.','5.'][i]),ham(el('span',ad)),el('small',duration(s)));l.append(r);});g.append(l);}
  const saatOf=s=>new Date(s.start*1000).getHours(),gunSay=new Set(z.bu.map(s=>new Date(s.start*1000).toDateString())).size;
  const rozet=[['🏃','Maraton','3 saatten uzun bir oturum',z.hepsi.some(s=>(s.duration||0)>=10800)],['📅','Haftanın oyuncusu','Bu hafta 5 farklı gün oyna',gunSay>=5],['🌙','Gece kuşu','Gece 02:00 ile 05:00 arası oyna',z.hepsi.some(s=>{const h=saatOf(s);return h>=2&&h<5;})],['🌅','Erken kuş','Sabah 09:00’dan önce oyna',z.hepsi.some(s=>{const h=saatOf(s);return h>=5&&h<9;})],['🧹','Temiz bellek','Bu hafta 2 GB bellek boşalt',(k.ram||0)>=2*1073741824],['🎯','Akıcı oyun','Ortalama 120 FPS üstü bir oturum',z.hepsi.some(s=>(s.averageFps||0)>=120)],['🧘','Dengeli hafta','Bu hafta 10 saatin altında oyun ve en az 1 oturum',z.bu.length>0&&z.toplam<36000],['🏆','Oyun gurmesi','Bu hafta 3 farklı oyun',z.oyunlar.length>=3]];
  g.append(el('h3','Rozetler · '+rozet.filter(r=>r[3]).length+'/'+rozet.length,'hafta-baslik'));const rz=el('div','','rozetler');for(const[i,ad,ac,ok]of rozet){const r=el('div','','rozet'+(ok?' kazanildi':''));r.title=ac;r.append(el('i',i),el('b',ad),el('small',ok?'Kazanıldı':ac));rz.append(r);}g.append(rz);}
document.body.classList.add('ilk-acilis');setTimeout(()=>document.body.classList.remove('ilk-acilis'),2500);
function theme(){const v=state.view,root=document.documentElement;root.dataset.theme=v.theme==='system'?(matchMedia('(prefers-color-scheme:light)').matches?'light':'dark'):v.theme;root.dataset.accent=v.accent;root.dataset.density=v.density;root.dataset.columns=v.columns;root.dataset.backdrop=v.backdrop==="plain"?"plain":"live";zemin();const name=state.config.profileName??localStorage.getItem('deck-greeting');karsilama();$('#greeting').textContent=name?'SENİN ALANIN, '+name.toLocaleUpperCase('tr-TR'):'ALACHEM · KENDİ RİTMİNDE';}
state.renderLayout=function(){theme();document.body.classList.toggle('editing',state.editing);$('#edit-hint').hidden=!state.editing;for(const edit of $$('[data-action=edit]')){const t=edit.querySelector('span')||edit;t.textContent=state.editing?'Düzenlemeyi bitir':'Düzenle';edit.classList.toggle('on',state.editing);}let count=0;const order=[...state.view.order,...Object.keys(MODULES).filter(k=>!state.view.order.includes(k))];for(const key of order){if(!MODULES[key]||key==='requirements')continue;let card=cards.get(key);if(state.config.modules?.[key]===false){if(card){observer.unobserve(card);card.remove();cards.delete(key);state.visible.delete(key);}continue;}count++;if(!card){card=el('section','','widget '+key);card.dataset.key=key;const head=el('div','','widget-header'),symbol=el('span','','widget-icon');symbol.append(gorsel(key));card.style.setProperty('--gorsel',`url(/assets/gorsel/${key}.svg)`);const title=el('div','','widget-title');title.append(el('h2'));title.title=MODULES[key][2];const actions=el('div','','widget-actions');head.dataset.drag='card';const more=button('Kartı düzenle','card-menu','more','icon-button');more.dataset.key=key;more.setAttribute('aria-label',MODULES[key][0]+' menüsü');const run=button('Durdur','module-toggle','pause','secondary small module-run');run.dataset.key=key;if(PAUSABLE.includes(key))actions.append(run);actions.append(more);head.append(symbol,title,actions);const rs=el('button','','size-handle');rs.type='button';rs.dataset.resize='card';rs.title='Sürükle: boyutlandır · çift tıkla: içeriğe göre';rs.setAttribute('aria-label',MODULES[key][0]+' kartını boyutlandır');card.append(head,el('div','','widget-body'),rs);cards.set(key,card);observer.observe(card);}card.dataset.size=state.view.sizes[key]||'auto';const hh=(state.view.heights||{})[key];if(hh)card.dataset.height=hh;else delete card.dataset.height;card.classList.toggle('collapsed',state.view.collapsed.includes(key));{const h=$('h2',card),ad=state.view.titles[key]||MODULES[key][0];h.translate=ad===MODULES[key][0];h.textContent=ad;}card.classList.toggle('paused',isPaused(key));const run=card.querySelector('.module-run');if(run){run.replaceChildren(icon(isPaused(key)?'play':'pause'),el('span',isPaused(key)?'Çalıştır':'Durdur'));run.setAttribute('aria-label',MODULES[key][0]+' '+(isPaused(key)?'çalıştır':'durdur'));run.setAttribute('aria-pressed',String(!isPaused(key)));}dashboard.append(card);renderCard(key);}$('#empty-dashboard').hidden=!!count;arrange();};
state.loadLibrary=async()=>{const value=await api('library?compact=1');state.apps=value.apps||[];state.config=value.config||{slots:[],modules:{}};if(state.personal)state.config.slots=state.personal.slots;};
state.widgetsRefresh=async()=>{if(widgetsBusy)return;widgetsBusy=true;try{const previous=state.widgets.version;state.widgets=personalWidgets(await api('widgets'));state.focusAt=performance.now();state.view=state.personal?.view||state.widgets.view;if(previous!==state.widgets.version)state.renderLayout();else for(const key of['focus','sessions','latency'])if(state.visible.has(key)&&!state.view.collapsed.includes(key))renderCard(key);}finally{widgetsBusy=false;}};
state.launchNamed=async regex=>{const app=state.apps.find(a=>regex.test(a.name));if(!app)throw Error('Bu uygulama yüklü uygulama listesinde bulunamadı. Kısayollardan özel EXE ekleyebilirsin.');await api('launch',{id:app.id});};
// Kartlar ekrana sayfa sayfa sığar (ui/layout.js); sayfalar yana kayar, alttaki kartlar için aşağı kaydırma gerekmez.
let pages=[],shown=0,pageW=0,donus=Number(sessionStorage.getItem('pano-sayfa'))||0;sessionStorage.removeItem('pano-sayfa');   // dil üst çubuktan değişince aynı pano sayfasına dönülür
const pager=$('#pano-sayfa');
function arrange(){
  const W=dashboard.clientWidth,H=dashboard.clientHeight;if(!W||H<120)return;
  pages=layout($$('#dashboard>.widget').map(n=>({key:n.dataset.key,size:n.dataset.size,height:n.dataset.height,collapsed:n.classList.contains('collapsed')})),{W,H,columns:state.view.columns,touch:matchMedia('(pointer:coarse)').matches});
  pages.forEach((page,i)=>page.forEach((c,j)=>Object.assign(cards.get(c.key).style,{left:i*(W+GAP)+c.left+'px',top:c.top+'px',width:c.width+'px',height:c.height+'px',scrollSnapAlign:j?'':'start'})));
  dashboard.style.setProperty('--sayfa',pages.length);pageW=W;if(donus&&donus<pages.length){shown=donus;donus=0;}shown=Math.min(shown,Math.max(0,pages.length-1));
  if(Math.abs(dashboard.scrollLeft-shown*(W+GAP))>1&&!drag)dashboard.scrollTo({left:shown*(W+GAP),behavior:'instant'});
  pager.hidden=pages.length<2;
  const kinds=pages.map(p=>p.map(c=>c.key).join()).join('|');
  if(pager.dataset.kinds!==kinds){pager.dataset.kinds=kinds;pager.replaceChildren(...pages.map((p,i)=>{const b=el('button');b.type='button';b.title=p.map(c=>$('h2',cards.get(c.key)).textContent).join(' · ');b.setAttribute('aria-label','Sayfa '+(i+1)+': '+b.title);b.append(...p.map(c=>icon(MODULES[c.key][1])));b.onclick=()=>goPage(i);return b;}));}
  markPage();
}
function markPage(){[...pager.children].forEach((b,i)=>{const on=i===shown;b.classList.toggle('on',on);on?b.setAttribute('aria-current','page'):b.removeAttribute('aria-current');if(on)pager.scrollLeft=b.offsetLeft-(pager.clientWidth-b.offsetWidth)/2;});}
function goPage(i){if(i<0||i>=pages.length)return false;dashboard.scrollTo({left:i*(pageW+GAP),behavior:matchMedia('(prefers-reduced-motion:reduce)').matches?'instant':'smooth'});return true;}
state.goTo=key=>cards.has(key)&&goPage(pages.findIndex(p=>p.some(c=>c.key===key)));
dashboard.addEventListener('scroll',()=>{if(dashboard.clientWidth!==pageW)return;const i=Math.round(dashboard.scrollLeft/(pageW+GAP));if(i!==shown){shown=i;markPage();}},{passive:true});
// Fare tekerleği: kendi içinde kayan kart dışında sayfa çevirir
let wheelAt=0;dashboard.addEventListener('wheel',e=>{if(e.ctrlKey||Math.abs(e.deltaX)>Math.abs(e.deltaY))return;for(let n=e.target;n&&n!==dashboard;n=n.parentElement)if(n.scrollHeight>n.clientHeight+1&&/auto|scroll/.test(getComputedStyle(n).overflowY))return;if(performance.now()-wheelAt<350)return;wheelAt=performance.now();goPage(shown+Math.sign(e.deltaY));},{passive:true});
new ResizeObserver(()=>arrange()).observe(dashboard);
// Hesap ve yedek sunucusunun ışığı. Sunucusuz da her şey çalışır: giriş yapılmadıysa sarı, girişliyken ulaşılamıyorsa kırmızı.
// Durum penceresi: ışığın altında açılır, dört uygulamada aynı. veri() satırları, notları ve düğmeleri verir; ciz() açık pencereyi tazeler.
const durumPen = { d: null, veri: null,
  ac(isik, veri) {
    this.d?.close(); const yap = (ad, sinif, ...ic) => { const n = document.createElement(ad); if (sinif) n.className = sinif; n.append(...ic); return n; };
    const d = this.d = yap('dialog', 'durum-pen'), kapat = yap('button', 'durum-kapat'), k = isik.getBoundingClientRect(); this.veri = veri; this.yap = yap;
    kapat.type = 'button'; kapat.setAttribute('aria-label', 'Kapat'); kapat.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18"/></svg>'; kapat.onclick = () => d.close();
    d.setAttribute('aria-label', 'Durum'); d.append(yap('div', 'durum-bas', yap('h2', '', 'Durum'), kapat), this.ic = yap('div'), this.alt = yap('div', 'durum-dugme'));
    d.style.setProperty('--x', Math.max(12, Math.min(k.left, innerWidth - 356)) + 'px'); d.style.setProperty('--y', k.bottom + 8 + 'px');
    d.addEventListener('close', () => { d.remove(); if (this.d === d) this.d = null; }); d.addEventListener('click', e => { if (e.target !== d) return; const r = d.getBoundingClientRect(); if (e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom) d.close(); });
    for (const [yazi, is, ana] of veri().dugme) { const b = yap('button', ana ? 'primary' : 'secondary', yazi); b.type = 'button'; b.onclick = async () => { b.disabled = true; try { await is(d); } finally { b.disabled = false; this.ciz(); } }; this.alt.append(b); }
    document.body.append(d); this.ciz(); d.showModal();
  },
  ciz() {
    if (!this.d) return; const { yap } = this, v = this.veri(), dl = yap('dl');
    for (const [ad, deger] of v.satir) dl.append(yap('dt', '', ad), yap('dd', '', deger));
    this.ic.replaceChildren(dl, ...v.not.filter(Boolean).map(y => yap('p', '', y)));
  } };
let sunucu=null;
function sunucuIsigi(s){sunucu=s;const n=$('#pano-sunucu'),yok=!s.connected&&s.hesap,yazi=s.connected?'Sunucu bağlı':yok?'Sunucuya ulaşılamıyor, uygulama çalışır':'Sunucu bağlı değil, uygulama çalışır';n.dataset.d=s.connected?'yesil':yok?'kirmizi':'sari';n.title=yazi;if(n.lastChild.textContent!==yazi)n.lastChild.textContent=yazi;durumPen.ciz();}
$('#pano-sunucu').addEventListener('click',e=>durumPen.ac(e.currentTarget,()=>{const h=state.account,me=sunucu?.hesap;return{
  satir:[['Sunucu',!sunucu?'Bağlanıyor':sunucu.connected?'Bağlı':me?'Ulaşılamıyor':'Bağlı değil'],['Hesap',me||'Giriş yapılmadı'],['Son kayıt',h?.savedAt?h.savedAt.toLocaleTimeString('tr-TR',{hour:'2-digit',minute:'2-digit'}):'Bu açılışta yok'],['Ayarlar','Bu bilgisayarda']],
  not:sunucu?.connected?[]:[me?'Sunucu yanıt vermiyor. Açık ve internete bağlı olduğunu denetle.':'Sunucu hesap, uzaktan bağlanma ve yedek içindir.','Sunucu olmadan da bu bilgisayarda her şey çalışır.'],
  dugme:[['Hesap',d=>{d.close();openSettings('hesap');}],['Yeniden dene',async()=>{await api('status?sunucu=1');await new Promise(r=>setTimeout(r,1500));await refresh();},true]]};}));
let refreshTimer=0,refreshing=false;
function kopuk(metin){const n=$('#kopuk');document.body.classList.toggle('pc-kopuk',!!metin);if(metin)n.firstElementChild.textContent=metin+' Ekrandaki değerler eski.';n.hidden=!metin;}
$('#kopuk-dene').addEventListener('click',()=>refresh());
addEventListener('online',()=>refresh());document.addEventListener('visibilitychange',()=>{if(active())refresh();});
async function refresh(){if(refreshing)return;refreshing=true;clearTimeout(refreshTimer);if(active())try{const started=performance.now(),d=await api('status?art='+encodeURIComponent(state.live.media?.artKey||'')+'&history='+(state.visible.has('network')?60:0));if(d.media&&!Object.hasOwn(d.media,'art')&&d.media.artKey===state.live.media?.artKey)d.media.art=state.live.media.art;state.live=d;updatePill(state.live.appUpdate);uzakOnay(d.uzakBekleyen);sunucuIsigi(d.server);zemin();kartDurum();karsilama();oyunOdulu();if(typeof d.overlay?.enabled==='boolean')state.overlay=d.overlay;let workChanged=false;if(d.modules&&JSON.stringify(d.modules)!==JSON.stringify(state.config.modules)){state.config.modules=d.modules;workChanged=true;}if(d.pausedModules&&JSON.stringify(d.pausedModules)!==JSON.stringify(state.config.pausedModules||[])){state.config.pausedModules=d.pausedModules;workChanged=true;}if(workChanged)state.renderLayout();if(d.catalogStatus&&d.catalogStatus!==catalogStatus){catalogStatus=d.catalogStatus;state.loadLibrary().then(()=>renderCard('favorites',true)).catch(()=>{});}const connection=$('#connection');connection.className='connection online';connection.lastChild.textContent='PC bağlı';kopuk('');$('#footer-status').textContent=`Yerel bağlantı · ${Math.round(performance.now()-started)} ms panel yanıtı`;$('#summary').textContent=d.gameDetection?.active?(d.gameDetection.game?.name||'Oyun')+' açık. İyi oyunlar.':'Bilgisayarın, müziğin ve sana ait küçük araçlar.';for(const key of['system','music','display','network','storage','fps','updates','alerts','energy','smoothness'])if(state.visible.has(key)&&!state.view.collapsed.includes(key))renderCard(key);failed=0;}catch(error){failed++;const connection=$('#connection');connection.className='connection offline';connection.lastChild.textContent='PC çevrimdışı';$('#footer-status').textContent=error.message;kopuk(error.message);}refreshing=false;refreshTimer=setTimeout(refresh,active()?Math.min(15000,failed?2500*failed:state.config.performance?.economical!==false?3000:1800):6000);}
state.loadSetup=async()=>{state.setup=await api('setup');renderCard('requirements');state.renderSetupDialog?.();state.renderSetupPage?.();};
async function setupTick(){if(active()&&failed===0&&(isRunning('requirements')&&(state.renderSetupPage||document.querySelector('dialog.setup-dialog[open]'))))try{await state.loadSetup();}catch{}setTimeout(setupTick,state.setup?.checking||state.setup?.versionsChecking||!state.setup?.checked?2500:20000);}
async function widgetTick(){if(active()&&failed===0)try{await state.widgetsRefresh();}catch{}setTimeout(widgetTick,6000);}
async function padsTick(){if(active()&&failed===0&&state.visible.has('controller')&&isRunning('controller')&&!state.view.collapsed.includes('controller')&&!padBusy){padBusy=true;try{const data=await api('controller');if(isRunning('controller')){state.controller=data;renderCard('controller');}}catch{}finally{padBusy=false;}}setTimeout(padsTick,active()&&state.visible.has('controller')&&isRunning('controller')&&state.controller.pads?.some(p=>p.connected&&p.readable)?(state.config.performance?.economical!==false?200:100):1500);}
async function audioTick(){clearTimeout(audioTimer);if(audioBusy)return;const visible=audioVisible(state,active(),failed);if(visible){audioBusy=true;try{const sample=await api('audio');audioErrors=0;if(audioVisible(state,active(),failed)){state.audio=sample;renderAudio();}}catch{audioErrors++;}finally{audioBusy=false;}}audioTimer=setTimeout(audioTick,audioInterval(state,audioVisible(state,active(),failed),audioErrors));}
document.addEventListener('visibilitychange',()=>audioTick());
async function lightTick(){if(active()&&failed===0&&state.visible.has('keyboard')&&isRunning('keyboard')&&!lightingBusy&&!state.view.collapsed.includes('keyboard')){lightingBusy=true;try{state.lighting=await api('lighting');renderCard('keyboard');}catch{}finally{lightingBusy=false;}}setTimeout(lightTick,5000);}
const dialogs={account:'account','new-tools':'tools','monitor-settings':'monitorSettings',mixer:'mixer',vault:'vault',alerts:'alerts',energy:'energy',smoothness:'smoothness','work-controls':'work',requirements:'requirements',search:'search',pair:'pair',widgets:'widgets',profiles:'profiles',settings:'settings',library:'library',sensors:'sensors','system-customize':'system',overlay:'overlay',shortcut:'shortcut',lighting:'lighting',studio:'studio',devices:'devices',processes:'processes',startup:'startup','controller-details':'controller','storage-scan':'scan',junk:'junk','network-details':'network','updates-details':'updates','sessions-details':'sessions','folders-edit':'folders','routines-edit':'routines',about:'about','destek-update':'destekUpdate','destek-report':'destekReport'};
const handlers={
'module-toggle':async n=>{const key=n.dataset.key;if(!PAUSABLE.includes(key))return;const paused=new Set(state.config.pausedModules||[]);paused.has(key)?paused.delete(key):paused.add(key);await config({pausedModules:[...paused]});if(key==='controller')state.controller={pads:[]};state.renderLayout();notify(MODULES[key][0]+(isPaused(key)?' durduruldu.':' çalışıyor.'));},
'setup-local':async()=>{await api('setup',{action:'refresh'});await state.loadSetup();notify('Yerel kurulum kontrolü başlatıldı.');},
'setup-versions':async()=>{await api('setup',{action:'versions'});await state.loadSetup();notify('Sürüm kontrolü başlatıldı; kurulum yapılmaz.');},
'setup-install':async n=>{const id=n.dataset.id;await api('setup',{action:'install',id});(state.setupInstalling||=new Set()).add(id);renderCard('requirements',true);state.renderSetupPage?.();notify('Kuruluyor. Windows izin isterse onayla; bitince liste güncellenir.');const until=performance.now()+15*60*1000;const poll=async()=>{if(performance.now()>until){state.setupInstalling.delete(id);renderCard('requirements',true);state.renderSetupPage?.();return;}try{await state.loadSetup();}catch{}if(state.setup?.apps?.find(r=>r.id===id)?.installed){state.setupInstalling.delete(id);renderCard('requirements',true);state.renderSetupPage?.();notify('Kurulum tamamlandı.');return;}setTimeout(poll,8000);};setTimeout(poll,8000);},
'setup-site':async n=>{await api('setup',{action:'site',id:n.dataset.id});notify('Resmî site PC tarayıcısında açılıyor.');},
'setup-open':async n=>{await api('setup',{action:'open',id:n.dataset.id});notify('Uygulama PC’de açılıyor.');},
'card-menu':n=>show('card',{key:n.dataset.key}),edit:()=>{state.editing=!state.editing;state.renderLayout();},
'app-launch':async n=>{if(state.editing)return;await api('launch',{id:n.dataset.id});notify('Uygulama PC’de açılıyor.');},
'app-remove':async n=>{await config({slots:state.config.slots.filter(v=>v!==n.dataset.id)});state.renderLayout();},
'studio-install':async()=>{state.studio=await api('studio',{action:'install'});renderCard('studio',true);const until=performance.now()+15*60*1000;const poll=async()=>{if(performance.now()>until)return;try{state.studio=await api('studio');renderCard('studio',true);}catch{}const st=state.studio?.install?.state;if(st==='downloading'||st==='launched'&&!state.studio.available)setTimeout(poll,2500);};setTimeout(poll,2500);},
'studio-power':async()=>{state.studio=await api('studio',{action:'power',value:!state.studio?.power});renderCard('studio',true);},
'studio-preset':async n=>{state.studio=await api('studio',{action:'preset',value:n.dataset.name});renderCard('studio',true);notify(n.dataset.name+' uygulandı.');},
media:async n=>{const key=n.dataset.key,m=state.live.media||{};await api('media',{key,value:key==='shuffle'?!m.shuffle:key==='repeat'?((m.repeat||0)+1)%3:undefined});},
mute:()=>api('audio-control',{key:'mute',value:!state.live.audioControl?.muted}),
'spotify-open':()=>api('media-app',{name:'spotify'}),'youtube-open':()=>api('media-app',{name:'youtube'}),'spotify-save':()=>show('spotify',{mode:'save'}),'spotify-devices':()=>show('spotify',{mode:'devices'}),
'gpu-settings':()=>api('settings',{name:'graphics'}),'display-settings':()=>api('settings',{name:'display'}),
'pad-select':n=>{state.selectedPad=n.dataset.id;renderCard('controller',true);},
'dsx-open':()=>state.launchNamed(/^dsx/i),'gg-open':()=>state.launchNamed(/steelseries.*gg/i),
'disk-open':n=>api('disk-open',{path:n.dataset.path}),
'monitor-desktop':async()=>{const on=!state.live.monitor?.settings?.desktop;state.live.monitor=await api('monitor',{desktop:on});renderCard('monitor',true);notify(on?'Sistem izleyici masaüstünün sağ üst köşesinde.':'Masaüstü widget’ı kapatıldı.');},
'monitor-boost':async()=>{notify('Bellek boşaltılıyor…');const once=state.live?.ramUsed,r=await api('monitor',{action:'boost'});notify(r.message);ramOdulu(once);},
'rtss-install':async()=>{await api('setup',{action:'install',id:'rtss'});state.rtssInstall=performance.now();renderCard('fps',true);notify('RTSS kuruluyor. Windows izin isterse onayla.');const until=performance.now()+15*60*1000;const poll=async()=>{if(performance.now()>until){state.rtssInstall=0;return;}try{const d=await api('status');state.live.rtss=d.rtss;if(d.rtss?.installed){state.rtssInstall=0;renderCard('fps',true);notify('RTSS kuruldu.');return;}}catch{}setTimeout(poll,5000);};setTimeout(poll,5000);},
'traffic-install':async()=>{const t=await api('traffic',{action:'install'});state.live.traffic=t;renderCard('network',true);notify('Windows izni isteniyor. Onayladıktan sonra ağ izleyicisi arka planda başlar.');const until=performance.now()+180000;const poll=async()=>{if(performance.now()>until||!state.visible.has('network'))return;try{const x=await api('traffic');state.live.traffic=x;renderCard('network',true);if(x.job?.state==='running'||x.installed&&!x.running)setTimeout(poll,2500);}catch{}};setTimeout(poll,2500);},
'updates-refresh':async()=>{await api('update-reports',{reportOnly:true});notify('Yerel güncelleme raporları yenilendi.');},
'rtss-open':()=>api('rtss-open',{}),
'osd-toggle':async()=>{state.overlay=await api('overlay',{enabled:!state.overlay?.enabled});renderCard('fps',true);notify(state.overlay.enabled?'Oyun içi RTSS göstergesi açıldı.':'Oyun içi gösterge kapatıldı.');},
'focus-start':async n=>{await widget('focus-start',{minutes:Number(n.dataset.minutes||25)});state.focusAt=performance.now();renderCard('focus',true);},
'focus-pause':async()=>{await widget('focus-pause');state.focusAt=performance.now();renderCard('focus',true);},
'focus-resume':async()=>{await widget('focus-resume');state.focusAt=performance.now();renderCard('focus',true);},
'focus-reset':async()=>{await widget('focus-reset');state.focusAt=performance.now();renderCard('focus',true);},
'note-save':async()=>{await widget('note',{text:$('[data-control=note]')?.value||''});notify('Notun kaydedildi.');},
'task-delete':async n=>{await widget('task-delete',{id:n.dataset.id});renderCard('notes',true);},
'tasks-clear':async()=>{await widget('tasks-clear');renderCard('notes',true);},
'health-toggle':async()=>{await widget('health',{enabled:!state.widgets.health?.enabled,target:state.widgets.health?.target||'cloudflare'});renderCard('latency',true);},
'folder-defaults':async()=>{await widget('folder-defaults');renderCard('folders',true);},
'folder-open':n=>widget('folder-open',{id:n.dataset.id}),
'routine-run':async n=>{const routine=state.widgets.routines.find(v=>v.id===n.dataset.id);if(state.editing){notify('Rutini çalıştırmak için düzenleme modundan çık.');return;}if(!routine)throw Error('Rutin artık bulunamıyor.');const result=await widget('routine-run',{id:n.dataset.id,confirm:true});const failed=result.results.filter(v=>!v.ok).length;notify(failed?`${failed} işlem tamamlanamadı. Diğer uygulamalar açıldı.`:'Rutinin çalıştırıldı.');}
};
document.addEventListener('click',safe(async event=>{const jump=event.target.closest('[data-jump]');if(jump){if(!state.goTo(jump.dataset.jump))notify('Bu kart kapalı. Widget galerisinden ekleyebilirsin.');return;}const n=event.target.closest('button[data-action]');if(!n||performance.now()<suppressUntil||n.disabled)return;const action=n.dataset.action;if(dialogs[action])return show(dialogs[action],n.dataset.tab?{tab:n.dataset.tab}:undefined);if(handlers[action]){n.disabled=true;try{await handlers[action](n);}finally{n.disabled=false;}}}));
document.addEventListener('change',safe(async event=>{const n=event.target,key=n.dataset.control;if(!key)return;if(key==='volume')await api('audio-control',{key:'volume',value:Number(n.value)});else if(key==='output')await api('audio-control',{key:'output',id:n.value});else if(key==='seek')await api('media',{key:'seek',value:Number(n.value)});else if(key==='media-session')await api('media',{key:'session',value:n.value});else if(key==='power-plan')await api('power-plan',{id:n.value});else if(key==='task'){await widget('task-toggle',{id:n.dataset.id});renderCard('notes',true);}else if(key==='health-target'){await widget('health',{enabled:!!state.widgets.health?.enabled,target:n.value});renderCard('latency',true);}}));
let noteTimer,bekleyenNot=null;async function notuYaz(){clearTimeout(noteTimer);const text=bekleyenNot;if(text===null)return;await widget('note',{text});if(bekleyenNot===text)bekleyenNot=null;}
document.addEventListener('input',event=>{if(event.target.dataset.control!=='note')return;clearTimeout(noteTimer);bekleyenNot=event.target.value;noteTimer=setTimeout(safe(notuYaz),1000);});
$('.pano-duzenle').before(dilDugme(async()=>{await notuYaz();sessionStorage.setItem('pano-sayfa',shown);}));
document.addEventListener('submit',safe(async event=>{if(event.target.dataset.form!=='task')return;event.preventDefault();const task=event.target.elements.task;await widget('task-add',{text:task.value});renderCard('notes',true);$('.task-form input')?.focus();}));

let drag=null,hold=null;
document.addEventListener('pointerdown',event=>{if(event.button!==0)return;const grip=state.editing&&!event.target.closest('button,input,select,textarea,a')?event.target.closest('[data-drag=card]'):null,favorite=event.target.closest('.favorite[data-app]');if(!grip&&!favorite)return;const target=grip?.closest('.widget')||favorite;const started={target,kind:grip?'card':'app',pointer:event.pointerId,x:event.clientX,y:event.clientY,node:grip||favorite,active:false};const act=()=>{drag=started;drag.active=true;state.editing=true;document.body.classList.add('editing');$('#edit-hint').hidden=false;target.classList.add('dragging');started.node.setPointerCapture?.(event.pointerId);suppressUntil=performance.now()+700;};drag=started;if(grip)act();else hold=setTimeout(act,state.editing?80:420);});
document.addEventListener('pointermove',event=>{if(!drag||drag.pointer!==event.pointerId)return;if(!drag.active){if(Math.hypot(event.clientX-drag.x,event.clientY-drag.y)>12){clearTimeout(hold);drag=null;}return;}event.preventDefault();drag.moved=true;suppressUntil=performance.now()+700;const hit=document.elementFromPoint(event.clientX,event.clientY),target=hit?.closest(drag.kind==='card'?'.widget':'.favorite[data-app]');if(drag.kind==='card'&&target!==drag.last)drag.last=null;if(target&&target!==drag.target&&target!==drag.last&&target.parentNode===drag.target.parentNode){if(drag.kind==='card')drag.last=target;const r=target.getBoundingClientRect(),after=drag.kind==='card'?!!(drag.target.compareDocumentPosition(target)&Node.DOCUMENT_POSITION_FOLLOWING):event.clientX>r.left+r.width/2;target.parentNode.insertBefore(drag.target,after?target.nextSibling:target);if(drag.kind==='card')arrange();}if(drag.kind==='card'&&performance.now()-(drag.turned||0)>700){const yon=event.clientX<28?-1:event.clientX>innerWidth-28?1:0;if(yon){drag.turned=performance.now();goPage(shown+yon);}}},{passive:false});
// Boyutlandırma (düzenlemede, kartın sağ alt köşesi): genişlik ⅓ · ½ · ⅔ · tam, yükseklik ekranın satırlarına oturur.
// Bir yönde az oynatılırsa o yön değişmez. Çift tıklama kartı içeriğe göre boyuta döndürür.
let rsz=null;const SIZES=[['third',1/3],['half',1/2],['wide',2/3],['full',1]];
const nearest=(list,v)=>list.reduce((a,b)=>Math.abs(b[1]-v)<Math.abs(a[1]-v)?b:a);
document.addEventListener('pointerdown',e=>{const h=e.target.closest('[data-resize=card]');if(!h||e.button!==0||!state.editing)return;e.preventDefault();e.stopPropagation();const card=h.closest('.widget'),r=card.getBoundingClientRect(),box=$('#dashboard').getBoundingClientRect();rsz={card,key:card.dataset.key,left:r.left,top:r.top,W:box.width,x:e.clientX,y:e.clientY,pointer:e.pointerId,size0:card.dataset.size||'auto',height0:card.dataset.height||''};rsz.size=rsz.size0;rsz.height=rsz.height0;h.setPointerCapture?.(e.pointerId);card.classList.add('resizing');},true);
document.addEventListener('pointermove',e=>{if(!rsz||e.pointerId!==rsz.pointer)return;e.preventDefault();const c=rsz.card;rsz.size=Math.abs(e.clientX-rsz.x)<24?rsz.size0:nearest(SIZES,(e.clientX-rsz.left)/rsz.W)[0];rsz.height=Math.abs(e.clientY-rsz.y)<24?rsz.height0:nearest(heights(dashboard.clientHeight),e.clientY-rsz.top)[0];const en=SIZES.find(([k])=>k===rsz.size)?.[1],boy=heights(dashboard.clientHeight).find(([k])=>k===rsz.height)?.[1];if(en)c.style.width=Math.round(en*(rsz.W+GAP)-GAP)+'px';if(boy)c.style.height=boy+'px';},{passive:false});
async function endResize(e){if(!rsz||e.pointerId!==rsz.pointer)return;const r=rsz;rsz=null;r.card.classList.remove('resizing');suppressUntil=performance.now()+400;if(r.size===r.size0&&r.height===r.height0)return arrange();const heights={...(state.view.heights||{})};if(r.height)heights[r.key]=r.height;else delete heights[r.key];await widget('view',{view:{...state.view,sizes:{...state.view.sizes,[r.key]:r.size},heights}});state.renderLayout();}
document.addEventListener('pointerup',endResize);document.addEventListener('pointercancel',endResize);
document.addEventListener('dblclick',safe(async e=>{const h=e.target.closest('[data-resize=card]');if(!h)return;const key=h.closest('.widget').dataset.key,sizes={...state.view.sizes},heights={...(state.view.heights||{})};delete sizes[key];delete heights[key];await widget('view',{view:{...state.view,sizes,heights}});state.renderLayout();}));
async function finishDrag(event){clearTimeout(hold);if(!drag||drag.pointer!==event.pointerId)return;const current=drag;drag=null;if(!current.active)return;current.target.classList.remove('dragging');if(current.kind==='card'&&!current.moved)return;suppressUntil=performance.now()+450;if(current.kind==='card'){const order=$$('#dashboard>.widget').map(n=>n.dataset.key);await widget('view',{view:{...state.view,order:[...order,...state.view.order.filter(k=>!order.includes(k))]}});}else{const slots=$$('.favorite[data-app]',current.target.parentNode).map(n=>n.dataset.app);await config({slots});}state.renderLayout();}
document.addEventListener('pointerup',safe(finishDrag));document.addEventListener('pointercancel',event=>{clearTimeout(hold);if(drag){drag.target.classList.remove('dragging');drag=null;state.renderLayout();}});
for(const n of $$('.deck-nav [data-icon],.pano-arac [data-icon]'))n.prepend(icon(n.dataset.icon));$('.deck-menu-btn').append(icon('grid'));$('.deck-search').prepend(icon('grid'));
matchMedia('(prefers-color-scheme:light)').addEventListener('change',theme);
if(window.chrome?.webview){window.chrome.webview.addEventListener('message',event=>{if(event.data?.action==='hostVisibility')state.hostHidden=!event.data.visible;if(event.data?.action==='showPair')safe(()=>show('pair'))();if(event.data?.action==='askClose')safe(()=>views.kapatSor())();if(event.data?.action==='goto'&&event.data.view==='monitor'){safe(()=>views.monitorSettings())();return;}if(event.data?.action==='goto'){const sec={dashboard:'[data-view=dashboard]',tools:'[data-dock=tools]',search:'[data-action=search]',settings:'[data-view=settings]',account:'[data-action=account]'}[event.data.view];if(sec)document.querySelector('.deck-dock '+sec)?.click();}});window.chrome.webview.postMessage({type:'panelReady'});}
updateClock();setInterval(updateClock,1000);setInterval(()=>{if(active()&&state.visible.has('focus')&&state.widgets.focus?.running)renderCard('focus');},1000);
if(onPc){try{const g=await api('giris'),r=g.goster?await girisEkrani({acilis:true}):null,kim=r?.kullanici||(g.goster?'':g.kullanici)||(state.config.onboardingComplete===false?'hesapsiz':'');const t=kim&&Tanitim.ilk(kim);if(t)await new Promise(b=>t.addEventListener('close',b));}catch(error){notify(error.message);}}
const startupResults = await Promise.allSettled([
  state.loadLibrary(),
  api('overlay').then(value => { state.overlay = value; }),
  state.widgetsRefresh(),
]);
state.renderLayout();
const startupError = startupResults.find(result => result.status === 'rejected');
if(startupError) notify(startupError.reason.message);
if(startupResults[0].status === 'fulfilled' && state.config.onboardingComplete === false){
  try { await show('onboarding'); }
  catch(error) { notify(error.message); }
}
await accountInit();
refresh();setupTick();widgetTick();padsTick();audioTick();lightTick();setInterval(()=>{if(active()&&failed===0)state.loadLibrary().catch(()=>{});},90000);

document.addEventListener('keydown',event=>{if((event.ctrlKey||event.metaKey)&&event.key.toLowerCase()==='k'){event.preventDefault();safe(()=>show('search'))();}});

document.addEventListener('contextmenu',event=>{if(event.target.closest('.favorite,[data-drag]'))event.preventDefault();});

async function toolsTick(){if(active()&&failed===0){if(state.visible.has('studio')&&isRunning('studio')&&!state.view.collapsed.includes('studio')&&performance.now()-(state.studioAt||0)>15000&&!document.querySelector('.studio-dialog[open]')){state.studioAt=performance.now();try{state.studio=await api('studio');}catch(e){state.studio={available:false,reason:e.message};}renderCard('studio');}if(state.visible.has('mixer')&&isRunning('mixer')&&!state.mixerPending&&!state.view.collapsed.includes('mixer')&&performance.now()-(state.mixerWriteAt||0)>800)try{state.mixer=await api('mixer');renderCard('mixer');}catch(e){state.mixer={sessions:[],reason:e.message};renderCard('mixer');}if(state.visible.has('vault')&&isRunning('vault')&&!document.querySelector('dialog[data-tool=vault][open]'))try{state.vault=await api('vault');renderCard('vault');}catch{}}setTimeout(toolsTick,4000);}
toolsTick();
