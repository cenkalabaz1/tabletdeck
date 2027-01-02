// Ağ trafiği: ALACHEM ağ izleyicisinin kartı ve ayrıntılı penceresi (GlassWire'ın yerine).
// Veriyi PC'deki yönetici yardımcısı toplar (uygulama başına indirme/yükleme, siteler, oturumlar); bu modül yalnız gösterir ve istek gönderir.
import{state,el,button,empty,select,input,field,fmt,bytes,icon,api,dialog,notify,safe,ham}from'./core.js';

const PERIODS=[['1','Son 1 saat'],['24','Son 24 saat'],['168','Son 7 gün'],['720','Son 30 gün']];
const DAYS=['Pzt','Sal','Çar','Per','Cum','Cmt','Paz'];
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
const speed=v=>bytes(v||0)+'/s';
const toolbar=(...n)=>{const t=el('div','','toolbar');t.append(...n);return t;};
function click(label,fn,symbol='',cls='secondary'){const b=button(label,'',symbol,cls);b.onclick=safe(async()=>{b.disabled=true;try{await fn();}finally{b.disabled=false;}});return b;}
export function ago(t){if(!t)return'—';const s=Date.now()/1000-t;if(s<90)return'az önce';if(s<3600)return Math.round(s/60)+' dk önce';if(s<86400)return Math.round(s/3600)+' sa önce';if(s<86400*30)return Math.round(s/86400)+' gün önce';return new Date(t*1000).toLocaleDateString('tr-TR');}
export function minutes(m){m=Math.round(m||0);return m>=60?Math.floor(m/60)+' sa '+(m%60?m%60+' dk':''):m+' dk';}
function badge(name){const n=el('span',(name||'?').replace(/[^\p{L}\p{N}]/gu,'').slice(0,2)||'?','net-mono');let h=0;for(const c of name||'')h=(h*31+c.charCodeAt(0))%360;n.style.setProperty('--h',h);return n;}
function label(t,bucket){const d=new Date(t*1000);return bucket>=86400?d.toLocaleDateString('tr-TR',{day:'numeric',month:'short'}):bucket>=3600?d.toLocaleString('tr-TR',{weekday:'short',hour:'2-digit'}):d.toLocaleTimeString('tr-TR',{hour:'2-digit',minute:'2-digit'});}

/** İndirme (vurgu) ve yükleme (mavi) yığılmış sütun grafiği; her sütunda ipucu. */
export function timeline(series,bucket,h=150){
  const n=el('div','','net-timeline');if(!series?.length){n.append(empty('Bu dönemde ölçüm yok.','chart'));return n;}
  const W=Math.max(300,series.length*8),max=Math.max(1,...series.map(s=>s.down+s.up)),bw=W/series.length;
  let bars='';series.forEach((s,i)=>{const hd=s.down/max*(h-18),hu=s.up/max*(h-18),x=i*bw+bw*.12,w=bw*.76;
    bars+=`<g><title>${esc(label(s.t,bucket))} · ↓ ${esc(bytes(s.down))} · ↑ ${esc(bytes(s.up))}</title><rect x="${x}" y="0" width="${w}" height="${h}" fill="transparent"/>`+
      (hd>0?`<rect class="d" x="${x}" y="${h-hd}" width="${w}" height="${hd}" rx="1.5"/>`:'')+(hu>0?`<rect class="u" x="${x}" y="${h-hd-hu}" width="${w}" height="${hu}" rx="1.5"/>`:'')+'</g>';});
  n.innerHTML=`<svg viewBox="0 0 ${W} ${h}" preserveAspectRatio="none" role="img" aria-label="Zaman çizelgesi">${bars}</svg>`;
  const axis=el('div','','net-axis');for(const i of[0,Math.floor(series.length/2),series.length-1])axis.append(el('span',label(series[i].t,bucket)));
  const legend=el('div','','net-legend');legend.append(el('span','İndirme','d'),el('span','Yükleme','u'),el('small','En yüksek '+bytes(max)+' / '+(bucket>=86400?'gün':bucket>=3600?'saat':bucket>=900?'15 dk':'dk')));
  n.append(axis,legend);return n;
}

/** Haftanın günü × saat kullanım haritası. */
export function heatmap(grid){
  const n=el('div','','net-heat'),max=Math.max(1,...grid.flat());n.append(el('span'));
  for(let h=0;h<24;h++)n.append(el('small',h%3===0?String(h):''));
  grid.forEach((row,g)=>{n.append(el('small',DAYS[g]));row.forEach((v,h)=>{const c=el('i');c.style.setProperty('--a',v?Math.max(.12,Math.sqrt(v/max)):0);c.title=`${DAYS[g]} ${String(h).padStart(2,'0')}:00 · ${bytes(v)}`;n.append(c);});});
  return n;
}

function share(a,b,la,lb){const n=el('div','','net-share'),t=a+b||1,bar=el('div','','net-share-bar'),i=el('i');i.style.width=(a/t*100)+'%';bar.append(i);const lg=el('div','','net-share-legend');lg.append(el('span',`${la} · ${bytes(a)}`),el('span',`${lb} · ${bytes(b)}`));n.append(bar,lg);return n;}

/** Yardımcı kurulu değilken: ne yaptığını anlatan kurulum kapısı. */
export function trafficGate(t){
  const g=el('div','','studio-gate net-gate'),ic=el('div','','studio-gate-icon'),tx=el('div');ic.append(icon('network'));
  const job=t?.job||{},running=job.state==='running';
  tx.append(el('strong',t?.installed?'Ağ izleyicisi çalışmıyor':'Ağ izleyicisini kur'),el('p',t?.installed?'Yardımcı kurulu ama şu an veri yazmıyor. Yeniden kurmak onarır; oturumu kapatıp açmak da başlatır.':'Hangi uygulamanın ne kadar indirip yüklediğini, ne zaman ve ne sıklıkla internete çıktığını, hangi sitelere bağlandığını gösterir; istediğin uygulamanın internetini kapatabilirsin. Windows bir kez yönetici izni ister; yardımcı oturum açılışında arka planda çalışır.','hint'));
  if(job.message&&job.state!=='idle')tx.append(el('p',job.message,job.state==='error'?'hint danger-text':'hint'));
  const b=button(running?'Windows izni bekleniyor…':t?.installed?'Yeniden kur':'Kur ve başlat','traffic-install','download','primary');b.disabled=running;
  g.append(ic,tx,toolbar(b));return g;
}

/** Pano kartı: canlı hızlar, son dakikanın grafiği, şu an ağı kullananlar, bugünkü toplam. */
export function trafficCard(n){
  const d=state.live,t=d.traffic||{},live=t.running;
  const stats=el('div','','stats');
  const m=(l,v,k='')=>{const x=el('div','','metric '+k);x.append(el('span',l),el('strong',v));return x;};
  stats.append(m('İndirme',speed(live?t.down:d.download),'net-d'),m('Yükleme',speed(live?t.up:d.upload),'net-u'),m('Bugün',t.todayDown!=null?bytes((t.todayDown||0)+(t.todayUp||0)):'—'));
  n.append(stats);
  const hist=(d.networkHistory||[]).slice(-45),c=el('div','','traffic-chart net-mini');const mx=Math.max(1,...hist.map(v=>(v.download||v.down||0)+(v.upload||v.up||0)));
  for(const v of hist){const dn=v.download||v.down||0,up=v.upload||v.up||0,col=el('i');col.style.height=Math.max(2,(dn+up)/mx*100)+'%';col.style.setProperty('--u',((up/((dn+up)||1))*100)+'%');c.append(col);}
  if(!hist.length)c.append(el('span','Henüz ölçüm yok','hint'));n.append(c);
  if(!t.installed||!live){n.append(trafficGate(t));return;}
  if(t.updateAvailable){const u=button('Ağ izleyicisinin yeni sürümü hazır · güncelle (Windows izni ister)','traffic-install','download','net-alert');n.append(u);}
  if(t.alerts>0){const a=button(t.alerts+' yeni uyarı · ilk kez ağa çıkan uygulama','network-details','bell','net-alert');a.dataset.tab='events';n.append(a);}
  const list=el('div','','net-now');list.append(el('h3','Şu an ağı kullananlar'));
  const apps=(t.apps||[]).filter(a=>a.down+a.up>0).slice(0,5),top=Math.max(1,...apps.map(a=>a.down+a.up));
  for(const a of apps){const r=el('div','','net-app'),txt=el('div'),bar=el('div','','net-bar'),i=el('i');i.style.width=((a.down+a.up)/top*100)+'%';bar.append(i);
    txt.append(ham(el('strong',a.name)),el('small',`↓ ${speed(a.down)} · ↑ ${speed(a.up)}${a.connections?' · '+a.connections+' bağlantı':''}`),bar);r.append(badge(a.name),txt);list.append(r);}
  if(!apps.length)list.append(el('p','Şu an ağ kullanan uygulama yok.','hint'));
  n.append(list);
  if(t.todayTop?.length)n.append(el('p','Bugün en çok: '+t.todayTop.map(x=>x.name+' '+bytes(x.bytes)).join(' · '),'hint'));
  n.append(toolbar(button('Ayrıntılı trafik','network-details','chart')));
}

/** Ayrıntılı pencere: Genel bakış · Uygulamalar · Canlı · Siteler · Uyarılar, uygulama ayrıntısı ve engelleme. */
export async function trafficView(opts={}){
  const{body,dialog:d}=dialog('Uygulama trafiği','ALACHEM ağ izleyicisi · bu bilgisayarda toplanır, dışarı gönderilmez.');d.classList.add('net-dialog');
  let t=await api('traffic');state.live.traffic=t;
  if(!t.installed||!t.running){body.append(trafficGate(t));const p=setInterval(safe(async()=>{if(!d.open)return clearInterval(p);t=await api('traffic');if(t.installed&&t.running){clearInterval(p);trafficView(opts);}else{body.replaceChildren(trafficGate(t));}}),2500);d.addEventListener('close',()=>clearInterval(p),{once:true});return;}
  const tabs=el('div','','net-tabs'),period=select(PERIODS,localStorage.getItem('net-period')||'24'),content=el('div','','net-content');
  const T=[['overview','Genel bakış'],['apps','Uygulamalar'],['live','Canlı'],['hosts','Siteler'],['events','Uyarılar']];
  let tab=opts.tab||'overview',report=null,timer=0,detail=null,sort='total',filter='',hideSys=localStorage.getItem('net-hide-sys')==='1';
  for(const[k,l]of T){const b=button(l,'','','net-tab');b.dataset.tab=k;if(k==='events'&&t.alerts)b.append(el('b',String(t.alerts),'net-count'));b.onclick=()=>{tab=k;detail=null;draw();};tabs.append(b);}
  const head=el('div','','net-head');head.append(tabs,field('Dönem',period));body.append(head,content);
  period.onchange=safe(async()=>{localStorage.setItem('net-period',period.value);report=null;await draw();});
  d.addEventListener('close',()=>clearInterval(timer),{once:true});
  async function rep(){if(!report||report.hours!==+period.value)report=await api('traffic/report?hours='+period.value);return report;}
  async function draw(){
    clearInterval(timer);for(const b of tabs.children)b.classList.toggle('active',b.dataset.tab===tab&&!detail);
    head.querySelector('.field').hidden=tab==='live'||tab==='events';
    try{
      if(detail)return await appDetail(detail);
      if(tab==='overview')await overview();else if(tab==='apps')await appsTab();else if(tab==='live'){await liveTab();timer=setInterval(safe(()=>d.open&&tab==='live'&&!detail&&liveTab()),2000);}else if(tab==='hosts')await hostsTab();else await eventsTab();
    }catch(e){content.replaceChildren(empty(e.message,'info'));}
  }
  async function overview(){
    const r=await rep();const s=el('div','','stats');
    const m=(l,v,k='')=>{const x=el('div','','metric '+k);x.append(el('span',l),el('strong',v));return x;};
    s.append(m('İndirilen',bytes(r.down),'net-d'),m('Yüklenen',bytes(r.up),'net-u'),m('Uygulama',String(r.apps.filter(a=>a.down+a.up>0).length)));
    const top=r.apps.slice(0,6),mx=Math.max(1,...top.map(a=>a.down+a.up)),list=el('div','','net-rank');
    for(const a of top){const row=appRow(a,mx,true);list.append(row);}
    content.replaceChildren(s,timeline(r.series,r.bucket),el('h3','Yerel ağ / internet'),share(r.lan.internet,r.lan.local,'İnternet','Yerel ağ'),el('h3','En çok kullanan uygulamalar'),list);
    if(r.apps.length>6)content.append(click('Tüm uygulamalar ('+r.apps.length+')',async()=>{tab='apps';await draw();},'apps','quiet'));
    if(!r.apps.length)content.append(empty('Bu dönemde trafik yok. Ağ izleyicisi yeni kurulduysa birkaç dakika bekle.','chart'));
  }
  function appRow(a,mx,compact=false){
    const r=el('button','','net-row'+(a.blocked?' blocked':'')),txt=el('div','','net-row-text'),bar=el('div','','net-bar'),i=el('i'),j=el('i','','u');
    i.style.width=(a.down/mx*100)+'%';j.style.width=(a.up/mx*100)+'%';bar.append(i,j);
    const freq=a.sessions!=null?a.sessions+' oturum':a.days+' gün';
    txt.append(ham(el('strong',a.name)),el('small',compact?`${minutes(a.activeMinutes)} aktif · ${freq}`:`${minutes(a.activeMinutes)} aktif · ${freq} · son ${ago(a.last)}`),bar);
    const val=el('div','','net-row-val');val.append(el('strong',bytes(a.down+a.up)),el('small',`↓ ${bytes(a.down)} · ↑ ${bytes(a.up)}`));
    r.append(badge(a.name),txt,val);if(a.blocked)r.append(el('span','Engelli','net-chip danger'));
    r.onclick=()=>{detail=a.id;draw();};return r;
  }
  async function appsTab(){
    const r=await rep();const q=input(filter,'search','Uygulama ara'),so=select([['total','Toplam'],['down','İndirme'],['up','Yükleme'],['active','Aktif süre'],['freq','Sıklık'],['last','Son kullanım'],['name','Ad']],sort),sys=input('','checkbox');sys.checked=hideSys;
    const list=el('div','','net-rank');const tools=el('div','','net-filter');tools.append(q,so,field('Windows bileşenlerini gizle',sys));
    const key={total:a=>-(a.down+a.up),down:a=>-a.down,up:a=>-a.up,active:a=>-a.activeMinutes,freq:a=>-(a.sessions??a.days),last:a=>-a.last};
    function fill(){list.replaceChildren();let l=r.apps.filter(a=>(!hideSys||!a.system)&&(!filter||(a.name+' '+a.path).toLocaleLowerCase('tr').includes(filter.toLocaleLowerCase('tr'))));
      l=sort==='name'?l.sort((a,b)=>a.name.localeCompare(b.name,'tr')):l.sort((a,b)=>key[sort](a)-key[sort](b));const mx=Math.max(1,...l.map(a=>a.down+a.up));
      for(const a of l)list.append(appRow(a,mx));if(!l.length)list.append(empty('Eşleşen uygulama yok.','apps'));}
    q.oninput=()=>{filter=q.value;fill();};so.onchange=()=>{sort=so.value;fill();};sys.onchange=()=>{hideSys=sys.checked;localStorage.setItem('net-hide-sys',hideSys?'1':'0');fill();};
    content.replaceChildren(tools,el('p',r.hours<=24?'Aktif süre: 2 KB üstü trafik olan dakikalar · oturum: aralarında 5 dakikadan uzun boşluk olmayan kullanım.':'Aktif süre: trafik olan dakikalar · sıklık: kullanıldığı gün sayısı.','hint'),list);fill();
  }
  async function liveTab(){
    t=await api('traffic');state.live.traffic=t;if(!d.open||tab!=='live'||detail)return;
    const s=el('div','','stats');const m=(l,v,k)=>{const x=el('div','','metric '+k);x.append(el('span',l),el('strong',v));return x;};s.append(m('İndirme',speed(t.down),'net-d'),m('Yükleme',speed(t.up),'net-u'),m('Bağlantı',String((t.apps||[]).reduce((a,b)=>a+(b.connections||0),0)),''));
    const list=el('div','','net-rank'),mx=Math.max(1,...(t.apps||[]).map(a=>a.down+a.up));
    for(const a of t.apps||[]){const r=el('div','','net-row live'),txt=el('div','','net-row-text'),bar=el('div','','net-bar'),i=el('i'),j=el('i','','u');i.style.width=(a.down/mx*100)+'%';j.style.width=(a.up/mx*100)+'%';bar.append(i,j);
      txt.append(ham(el('strong',a.name)),ham(el('small',a.path)),bar);const v=el('div','','net-row-val');v.append(el('strong','↓ '+speed(a.down)),el('small','↑ '+speed(a.up)+(a.connections?' · '+a.connections+' bağlantı':'')));r.append(badge(a.name),txt,v);list.append(r);}
    if(!t.apps?.length)list.append(empty('Şu an ağ kullanan uygulama yok.','network'));
    content.replaceChildren(s,el('p','Her 2 saniyede yenilenir · son birkaç saniyede ağı kullanan ya da bağlantısı açık uygulamalar.','hint'),list);
  }
  async function hostsTab(){
    const r=await rep(),list=el('div','','net-rank'),mx=Math.max(1,...r.hosts.map(h=>h.down+h.up));
    for(const h of r.hosts){const row=el('div','','net-row'),txt=el('div','','net-row-text'),bar=el('div','','net-bar'),i=el('i'),j=el('i','','u');i.style.width=(h.down/mx*100)+'%';j.style.width=(h.up/mx*100)+'%';bar.append(i,j);
      txt.append(ham(el('strong',h.host)),el('small',(h.lan?'Yerel ağ':'İnternet')+' · '+h.apps+' uygulama'),bar);const v=el('div','','net-row-val');v.append(el('strong',bytes(h.down+h.up)),el('small',`↓ ${bytes(h.down)} · ↑ ${bytes(h.up)}`));row.append(badge(h.host),txt,v);list.append(row);}
    if(!r.hosts.length)list.append(empty('Bu dönemde site kaydı yok.','network'));
    content.replaceChildren(el('p','Ad, Windows DNS çözümlemesinden alınır; bulunamazsa IP adresi gösterilir. Kayıtlar gün bazındadır.','hint'),list);
  }
  async function eventsTab(){
    const e=await api('traffic/events'),list=el('div','','net-events');
    for(const x of e.events||[]){const r=el('div','','net-event'+(x.new?' new':''));const txt=el('div');txt.append(el('strong',x.text||x.name||''),el('small',new Date(x.t*1000).toLocaleString('tr-TR')+(x.path?' · '+x.path:'')));r.append(icon(x.kind==='first'?'bell':'info'),txt);
      if(x.app){const b=button('Ayrıntı','','arrow','quiet small');b.onclick=()=>{detail=x.app;draw();};r.append(b);}list.append(r);}
    if(!e.events?.length)list.append(empty('Henüz uyarı yok. Bir uygulama ilk kez ağa çıktığında burada görünür.','bell'));
    content.replaceChildren(list);
    if((e.events||[]).some(x=>x.new)){await api('traffic',{action:'seen'}).catch(()=>{});const c=tabs.querySelector('.net-count');c?.remove();}
  }
  async function appDetail(id){
    const a=await api(`traffic/app?id=${id}&hours=${period.value}`);if(!d.open)return;
    const top=el('div','','net-detail-head'),txt=el('div');txt.append(ham(el('h3',a.name)),ham(el('small',a.path)));
    const back=button('Geri','','back','quiet small');back.onclick=()=>{detail=null;draw();};top.append(back,badge(a.name),txt);
    if(a.blocked)top.append(el('span','İnterneti kapalı','net-chip danger'));
    const s=el('div','','stats');const m=(l,v,k='')=>{const x=el('div','','metric '+k);x.append(el('span',l),el('strong',v));return x;};
    s.append(m('İndirilen',bytes(a.down),'net-d'),m('Yüklenen',bytes(a.up),'net-u'),m('Şu an',a.live?'↓ '+speed(a.live.down):'—'));
    const month=el('div','','net-facts');for(const[l,v]of[['Son 30 gün',bytes(a.month.down+a.month.up)],['Aktif süre (30 gün)',minutes(a.month.activeMinutes)],['Kullanılan gün',a.month.days+' / 30'],['İlk görülme',a.first?new Date(a.first*1000).toLocaleDateString('tr-TR'):'—'],['Son görülme',ago(a.last)],['Oturum (3 gün)',String(a.sessions.length)]]){const f=el('div');f.append(el('span',l),el('strong',v));month.append(f);}
    const sess=el('div','','net-sessions');for(const o of a.sessions.slice(0,12)){const r=el('div','','info-row'),st=new Date(o.start*1000);r.append(el('span',st.toLocaleString('tr-TR',{weekday:'short',hour:'2-digit',minute:'2-digit'})+' · '+minutes((o.end-o.start)/60)),el('strong',`↓ ${bytes(o.down)} · ↑ ${bytes(o.up)}`));sess.append(r);}
    if(!a.sessions.length)sess.append(el('p','Son 3 günde oturum yok.','hint'));
    const hosts=el('div','','net-rank'),hx=Math.max(1,...a.hosts.map(h=>h.down+h.up));
    for(const h of a.hosts.slice(0,20)){const r=el('div','','net-row small'),tx=el('div','','net-row-text'),bar=el('div','','net-bar'),i=el('i'),j=el('i','','u');i.style.width=(h.down/hx*100)+'%';j.style.width=(h.up/hx*100)+'%';bar.append(i,j);tx.append(ham(el('strong',h.host||h.ip)),el('small',(h.host?h.ip+' · ':'')+(h.lan?'Yerel ağ':'İnternet')),bar);const v=el('div','','net-row-val');v.append(el('strong',bytes(h.down+h.up)));r.append(tx,v);hosts.append(r);}
    if(!a.hosts.length)hosts.append(el('p','Bu dönemde site kaydı yok.','hint'));
    content.replaceChildren(top,s,timeline(a.series,a.bucket,120),month,el('h3','Ne zaman kullanıyor · son 30 gün'),heatmap(a.heatmap),el('h3','Son oturumlar'),sess,el('h3','Bağlandığı siteler'),hosts);
    if(a.canBlock){const b=click(a.blocked?'İnternete izin ver':'İnterneti kapat',async()=>{
      if(!a.blocked&&!confirm(`${a.name} uygulamasının internet erişimi kapatılsın mı?\n\nWindows Güvenlik Duvarı'na "ALACHEM engel" kuralı eklenir (gelen ve giden). Buradan istediğin zaman geri açabilirsin.`))return;
      const r=await api('traffic',{action:a.blocked?'unblock':'block',path:a.path,confirm:true});notify(r.message||'Tamam');report=null;await draw();},a.blocked?'check':'close',a.blocked?'primary':'quiet danger');content.append(toolbar(b));}
    else content.append(el('p','Windows bileşenlerinin interneti buradan kapatılamaz.','hint'));
  }
  const foot=el('div','','net-foot');foot.append(el('small',`Ağ izleyicisi ${t.helperVersion||''}`.trim()),click('Ağ izleyicisini kaldır',async()=>{if(!confirm('Ağ izleyicisi kaldırılsın mı?\n\nZamanlanmış görev, program klasörü ve ALACHEM güvenlik duvarı engelleri silinir. Toplanan trafik geçmişi bu bilgisayarda kalır.'))return;await api('traffic',{action:'uninstall'});notify('Windows izni isteniyor…');d.close();},'trash','quiet danger small'));
  body.append(foot);
  await draw();
}
