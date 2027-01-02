// Ayarlar sayfası: diğer ALACHEM uygulamalarındaki gibi soldaki menüden açılan, bölümleri solda listelenen tam sayfa.
// Eski "Kişiselleştir" penceresinin bütün ayarları burada; kaydetme aynı API'leri kullanır (widget('view'), config).
import{state,el,button,field,input,select,icon,api,widget,config,notify,safe,dialog,THEMES,$,$$}from'./core.js';
import{views}from'./dialogs.js';
import{renderers}from'./renderers.js';
import{isRunning,ham,dilDugme,DIL,cevir,onPc}from'./core.js';
import'./guncelleme.js';

const SECTIONS=[
  ['gorunum','Görünüm','sun','Tema, renk ve pano düzeni'],
  ['hesap','Hesap','user','Giriş ve kişiselleştirme eşitlemesi'],
  ['baslangic','Başlangıç ve kurulum','bolt','Windows açılışı, pencere, kurulum'],
  ['oyun','Oyun modu ve tuşlar','game','Oyun açılınca yapılanlar, kısayollar'],
  ['baglanti','Tablet ve telefon','tablet','Aynı ağdan ya da uzaktan bağlan'],
  ['gerekli','Gerekli uygulamalar','apps','Özelliklerin kullandığı programlar'],
  ['yedek','Sunucu hesabı ve yedek','history','Yedek alma ve geri yükleme'],
  ['destek','Güncelleme ve destek','download','Sürüm, geliştiriciye haber ver'],
  ['yasal','Gizlilik ve yasal','info','KVKK, çerezler, kullanım koşulları'],
];
let current='gorunum';
const reduced=()=>matchMedia('(prefers-reduced-motion:reduce)').matches;

function click(label,fn,symbol='',cls='secondary'){const b=button(label,'',symbol,cls);b.onclick=safe(async()=>{b.disabled=true;try{await fn();}finally{b.disabled=false;}});return b;}
function panel(title,desc,...nodes){const s=el('section','','settings-panel');const h=el('header');h.append(el('h2',title));if(desc)h.append(el('p',desc,'hint'));s.append(h,...nodes);return s;}
function row(...nodes){const n=el('div','','toolbar');n.append(...nodes);return n;}
function applyTheme(tone,accent){const r=document.documentElement;r.dataset.theme=tone==='system'?(matchMedia('(prefers-color-scheme:light)').matches?'light':'dark'):tone;r.dataset.accent=accent;}

function gorunum(){
  const view=structuredClone(state.view);
  const theme=select([['dark','Koyu'],['black','Siyah (tam karanlık)'],['light',DIL==='en'?'Light':'Açık'],['system','Cihazın temasını izle']],view.theme);
  const density=select([['comfortable','Ferah'],['compact','Sıkı']],view.density);
  const columns=select([['auto','İçeriğe göre'],['1','Tek sütun'],['2','İki sütun']],view.columns);
  const backdrop=select([['live','Canlı (renkler yavaşça kayar)'],['plain','Sade']],view.backdrop==='plain'?'plain':'live');
  backdrop.onchange=()=>{document.documentElement.dataset.backdrop=backdrop.value;};
  const name=input(state.config.profileName??localStorage.getItem('deck-greeting')??'','text','Örneğin Deneme');name.maxLength=40;
  const city=input(state.config.weatherCity||'','text','Örneğin İstanbul');city.maxLength=60;
  const gallery=el('div','','theme-gallery');gallery.setAttribute('aria-label',THEMES.length+' Alachem teması');
  const palette=el('div','','color-options');
  const mark=()=>{for(const b of gallery.children){const on=b.dataset.theme===theme.value&&b.dataset.accent===view.accent;b.classList.toggle('selected',on);b.setAttribute('aria-pressed',String(on));}for(const c of palette.children)c.classList.toggle('selected',c.dataset.accent===view.accent);applyTheme(theme.value,view.accent);};
  for(const[tone,accent,title,desc,bg,ink]of THEMES){const b=button('','','','theme-choice');b.dataset.theme=tone;b.dataset.accent=accent;const sw=el('div','','theme-swatch');sw.style.setProperty('--preview-bg',bg);sw.style.setProperty('--preview-accent',ink);sw.append(el('i'),el('i'),el('i'));b.append(sw,el('strong',title),el('small',desc));b.setAttribute('aria-label',title+' teması');b.onclick=()=>{theme.value=tone;view.accent=accent;mark();};gallery.append(b);}
  for(const[key,color,label]of[['mint','#b7ecd0','Nane'],['blue','#a5caff','Buz'],['violet','#c4b6f3','Lavanta'],['amber','#f0cf9b','Kehribar'],['rose','#edb8ca','Gül']]){const b=button('');b.style.background=color;b.dataset.accent=key;b.setAttribute('aria-label',label+' vurgu rengi');b.title=label;b.onclick=()=>{view.accent=key;mark();};palette.append(b);}
  theme.onchange=mark;mark();
  const economical=input('','checkbox');economical.checked=state.config.performance?.economical!==false;
  const save=click('Kaydet',async()=>{
    await widget('view',{view:{...view,theme:theme.value,density:density.value,columns:columns.value,backdrop:backdrop.value}});
    const sehirDegisti=(state.config.weatherCity||'')!==city.value.trim();await config({performance:{economical:economical.checked},profileName:name.value.slice(0,40),weatherCity:city.value.trim().slice(0,60)});if(sehirDegisti)state.havaYenile?.();
    localStorage.setItem('deck-greeting',name.value.slice(0,40));state.renderLayout();notify('Ayarlar kaydedildi.');
  },'check','primary');
  const undo=click('Vazgeç',()=>{draw('gorunum');applyTheme(state.view.theme,state.view.accent);document.documentElement.dataset.backdrop=state.view.backdrop==='plain'?'plain':'live';},'','secondary');
  const dil=el('div','','dil-satiri');dil.append(el('span','Yazılar bu cihazda seçtiğin dilde görünür.','hint'),dilDugme());
  return[
    panel('Dil','',dil),
    panel('Tema','Renk ve görünüm PC ile iPad arasında saklanır. Seçtiğin tema hemen önizlenir; kalıcı olması için Kaydet.',field('Alachem koleksiyonu · '+THEMES.length+' görünüm',gallery),field('Görünüm',theme),field('Vurgu rengi',palette),field('Arka plan',backdrop,'Canlı arka planda renkler müzik çalarken albüm kapağından, çalmıyorken günün saatinden gelir.')),
    panel('Pano','',field('Sana nasıl seslenelim?',name),field('Hava durumu için şehir',city),el('p','Panonun üstündeki karşılama satırında görünür. Boş bırakırsan hava durumu alınmaz; girersen Open-Meteo’dan 30 dakikada bir çekilir.','hint'),field('Kart yoğunluğu',density),field('Pano düzeni',columns),checkRow(economical,'Ekonomik mod','Ekranda görünmeyen kartlar sorgu yapmaz.')),
    row(save,undo),
  ];
}
// ===== Oyun modu: kapatılacak uygulamalar ve oyuna özel profiller =====
async function oyunAyari(govde){const r=await api('game-mode',govde);state.live.gameMode=r;return r;}
function kapatilacakPenceresi(){const{body:g}=dialog('Oyunda kapatılacak uygulamalar','Oyun modu açılınca bu uygulamalar kapatılır, oyun bitince yeniden açılır. Önce normal kapatılır; 5 saniyede kapanmazsa zorla kapatılır, kaydedilmemiş iş kaybolabilir.');
  const liste=el('div','','oyun-liste'),ciz=()=>{const l=state.live.gameMode?.settings?.closeList||[];liste.replaceChildren(...(l.length?l.map(ad=>{const c=el('span','','oyun-etiket');c.append(ham(el('b',ad)));const x=button('Kaldır','','close','icon-button');x.onclick=safe(async()=>{await oyunAyari({closeList:l.filter(y=>y!==ad)});ciz();});c.append(x);return c;}):[el('p','Henüz uygulama yok. Aşağıdan ekle.','hint')]));};
  const sec=select([['','Çalışan uygulamalardan seç…']],''),elle=input('','text','ya da süreç adı yaz: chrome, discord…');elle.maxLength=80;const ekle=button('Ekle','','plus','primary');
  ekle.onclick=safe(async()=>{const ad=(elle.value||sec.value).trim().replace(/\.exe$/i,'').toLowerCase();if(!ad)return;const l=state.live.gameMode?.settings?.closeList||[];if(!l.includes(ad))await oyunAyari({closeList:[...l,ad]});elle.value='';sec.value='';ciz();});
  api('processes').then(r=>{for(const a of(r.apps||[]).filter(a=>a.windows?.length).sort((x,y)=>x.name.localeCompare(y.name,'tr'))){const o=el('option',a.name);o.value=a.name;sec.append(o);}}).catch(()=>{});
  const f=el('div','','toolbar oyun-ekle');f.append(sec,elle,ekle);g.append(liste,f);ciz();}
function profilPenceresi(anahtar){const gm=state.live.gameMode||{},oyunlar=gm.games||[],prof={...(gm.settings?.profiles||{})};
  const{body:g}=dialog('Oyun profilleri','Her oyun için oyun modunun ne yapacağını ayrı seç. Profili olmayan oyunlarda genel ayarlar kullanılır.');
  if(!oyunlar.length){g.append(el('p','Henüz oyun bulunamadı. Oyunu kütüphaneye ekle ya da bir kez aç; burada görünür.','hint'));return;}
  const secim=select(oyunlar.map(o=>[o.key,o.name+(prof[o.key]?' · profil var':'')]),anahtar||oyunlar.find(o=>prof[o.key])?.key||oyunlar[0].key),govde=el('div','','oyun-profil');g.append(field('Oyun',secim),govde);
  const uc=v=>v===true?'on':v===false?'off':'';
  const ciz=()=>{const k=secim.value,p=prof[k]||{};
    const s3=(lbl,key)=>{const s=select([['','Genel ayarı kullan'],['on','Açık'],['off','Kapalı']],uc(p[key]));s.dataset.k=key;return field(lbl,s);};
    const sesAc=input('','checkbox');sesAc.checked=typeof p.volume==='number';const ses=input(String(p.volume??50),'range');ses.min=0;ses.max=100;ses.setAttribute('aria-label','Ses seviyesi');const sesYazi=el('em',(p.volume??50)+'%');ses.oninput=()=>{sesYazi.textContent=ses.value+'%';};ses.disabled=!sesAc.checked;sesAc.onchange=()=>{ses.disabled=!sesAc.checked;};
    const sesSatir=el('div','','oyun-ses');sesSatir.append(ses,sesYazi);
    const sus=input('','checkbox');sus.checked=!!p.muteOthers;const izin=input((p.allowAudio||['discord']).join(', '),'text','discord, spotify');izin.maxLength=600;
    const kaydet=button('Profili kaydet','','check','primary'),sil=button('Profili sil','','trash','secondary');sil.hidden=!prof[k];
    kaydet.onclick=safe(async()=>{const y={};for(const s of govde.querySelectorAll('select[data-k]'))y[s.dataset.k]=s.value==='on'?true:s.value==='off'?false:null;y.volume=sesAc.checked?Number(ses.value):null;y.muteOthers=sus.checked;y.allowAudio=izin.value.split(/[,\s]+/).map(x=>x.trim().replace(/\.exe$/i,'').toLowerCase()).filter(Boolean).slice(0,40);prof[k]=y;await oyunAyari({profiles:prof});notify('Profil kaydedildi.');profilPenceresi(k);});
    sil.onclick=safe(async()=>{delete prof[k];await oyunAyari({profiles:prof});notify('Profil silindi.');profilPenceresi(k);});
    govde.replaceChildren(s3('Güç planını yüksek performansa al','powerPlan'),s3('RAM’i boşalt','ramTrim'),s3('Arka plan uygulamalarını kapat','closeApps'),
      checkRow(sesAc,'Ses seviyesini ayarla','Oyun modu kapanınca eski seviyeye döner.'),sesSatir,
      checkRow(sus,'Diğer uygulamaların sesini kapat','Oyun ve aşağıdakiler dışında ses çıkaran her şey susturulur; oyun bitince sesleri geri açılır.'),field('Sesi açık kalacaklar (virgülle)',izin),row(kaydet,sil));};
  secim.onchange=ciz;ciz();}
// ===== Kısayol tuşları: oyun modu, hızlı panel, odak sayacı =====
const TUSLAR={0x20:'Boşluk',0x0D:'Enter',0x09:'Tab',0x2D:'Insert',0x2E:'Delete',0x24:'Home',0x23:'End',0x21:'PgUp',0x22:'PgDn',0x25:'←',0x26:'↑',0x27:'→',0x28:'↓',0xBC:',',0xBE:'.',0xBF:'/',0xBA:';',0xDE:"'",0xDB:'[',0xDD:']',0xDC:'\\',0xBD:'-',0xBB:'='};
const tusAdi=k=>k>=0x70&&k<=0x87?'F'+(k-0x6F):k>=0x30&&k<=0x5A?String.fromCharCode(k):k>=0x60&&k<=0x69?'Num '+(k-0x60):TUSLAR[k]||'Tuş '+k;
const birlesim=(m,k)=>[m&2&&'Ctrl',m&1&&'Alt',m&4&&'Shift',m&8&&'Win',tusAdi(k)].filter(Boolean).join(' + ');
function kisayolPaneli(){const ADLAR=[['gameMode','Oyun modunu aç / kapat'],['quickPanel','Hızlı paneli aç / kapat'],['focus','Odak sayacını başlat / duraklat']];
  const durumYazi=v=>!v?.enabled?'Kapalı':v.status==='busy'?'Başka bir uygulama bu birleşimi kullanıyor; başka bir tuş seç.':v.status==='ok'?'Çalışıyor':'Uygulama yeniden açılınca etkinleşir';
  const satirlar=ADLAR.map(([ad,baslik])=>{const v=()=>state.live.hotkeys?.[ad]||{},c=input('','checkbox');c.checked=!!v().enabled;const b=button(birlesim(v().modifiers,v().key),'','keyboard','secondary'),d=el('small',durumYazi(v()),'kisayol-durum');d.classList.toggle('uyari',v().enabled&&v().status==='busy');
    const goster=()=>{b.lastChild.textContent=birlesim(v().modifiers,v().key);d.textContent=durumYazi(v());d.classList.toggle('uyari',!!v().enabled&&v().status==='busy');c.checked=!!v().enabled;};
    const kaydet=async govde=>{try{state.live.hotkeys=await api('hotkeys',{[ad]:govde});}catch(e){notify(e.message);}goster();};
    c.onchange=()=>kaydet({enabled:c.checked});
    b.onclick=()=>{b.lastChild.textContent='Tuşlara bas… (Esc: vazgeç)';const dinle=e=>{e.preventDefault();e.stopPropagation();if(['Control','Alt','Shift','Meta','AltGraph','OS'].includes(e.key))return;window.removeEventListener('keydown',dinle,true);
      if(e.key==='Escape'){goster();return;}const m=(e.altKey?1:0)|(e.ctrlKey?2:0)|(e.shiftKey?4:0)|(e.metaKey?8:0);if(!m){notify('Ctrl, Alt, Shift ya da Win tuşlarından en az biriyle birlikte bas.');goster();return;}kaydet({modifiers:m,key:e.keyCode,enabled:true});};
      window.addEventListener('keydown',dinle,true);};
    const s=el('div','','kisayol-satir'),t=el('div');t.append(el('b',baslik),d);s.append(c,t,b);return s;});
  return panel('Kısayol tuşları','Bilgisayarın her yerinde çalışır. Değiştirmek için düğmeye, sonra yeni birleşime bas. Yalnız bu birleşimler dinlenir; başka hiçbir tuş okunmaz. Türkçe klavyede Ctrl+Alt, AltGr ile aynıdır: @, € gibi karakterlerin tuşlarını seçme.',...satirlar);}
function checkRow(box,title,desc){const l=el('label','','settings-check');const t=el('span');t.append(el('b',title));if(desc)t.append(el('small',desc));l.append(box,t);return l;}

function hesap(){
  const me=state.account?.me;
  const info=el('div','','settings-account');
  const av=el('span',(me?.name||me?.username||'?').trim().charAt(0).toLocaleUpperCase('tr-TR'),'deck-avatar big');
  const t=el('div');t.append(me?ham(el('b',me.name)):el('b','Giriş yapılmadı'),el('small',me?'@'+me.username:'Hesap isteğe bağlıdır. Giriş yaparsan kişiselleştirmen hesabına kaydedilir; PC panelinde ve iPad’de aynı hesapla geri gelir.'));
  info.append(av,t);
  return[panel('Hesap','',info,row(click(me?'Hesabı yönet':'Giriş yap veya kayıt ol',()=>views.account(),'user','primary')))];
}

function baslangic(){
  const out=[];
  if(document.documentElement.dataset.platform!=='linux'){
    const start=input('','checkbox');start.checked=!!state.live.desktop?.startup;start.onchange=safe(()=>api('desktop-startup',{enabled:start.checked}));
    out.push(panel('Windows','',checkRow(start,'Windows açıldığında TabletDeck’i başlat',''),row(click('Windows başlangıçları',()=>views.startup(),'apps'))));
    // Pencereyi kapatınca: sor, tamamen kapat ya da arka planda çalışmaya devam et (tepsi simgesinden yeniden açılır).
    const d=state.live.desktop||{};
    const kapat=select([['ask','Her seferinde sor'],['quit','Tamamen kapat'],['background','Arka planda çalışmaya devam et']],d.closeAction||'ask');
    kapat.onchange=safe(async()=>{const r=await api('desktop-settings',{closeAction:kapat.value});state.live.desktop={...state.live.desktop,...r};notify(kapat.value==='ask'?'Pencereyi kapatınca TabletDeck ne yapacağını soracak.':kapat.value==='background'?'Pencere kapatılınca TabletDeck arka planda çalışacak.':'Pencere kapatılınca TabletDeck tamamen kapanacak.');});
    // Hızlı panel: ekranın üst ortasında şerit; basınca telefon boyutunda mini widget'lar açılır.
    const cek=input('','checkbox');cek.checked=d.dropPanel!==false;
    cek.onchange=safe(async()=>{const r=await api('desktop-settings',{dropPanel:cek.checked});state.live.desktop={...state.live.desktop,...r};});
    const yer=select([['right','Ekranın sağ kenarı'],['left','Ekranın sol kenarı'],['top','Ekranın üst ortası']],d.dropSide||'right');
    yer.onchange=safe(async()=>{const r=await api('desktop-settings',{dropSide:yer.value});state.live.desktop={...state.live.desktop,...r};notify('Hızlı panel yeni yerinde açılıyor.');});
    out.push(panel('Pencere ve hızlı panel','',field('Pencereyi kapatınca',kapat),
      checkRow(cek,'Hızlı panel','Ekranın kenarındaki ince tutamağa bas: saat, müzik, ses, CPU/RAM, sıcaklık, ağ ve alt menü küçük kutular halinde açılır. Fare çıkınca kapanır; tam ekran oyunda tutamak gizlenir.'),field('Hızlı panelin yeri',yer)));
  }
  out.push(panel('Kurulum ve kontroller','Seçili gösterge kısayolu dışında klavye tuşları okunmaz. Yönetici yetkisi ve ekran kaydı otomatik başlatılmaz.',
    row(click('Kurulumu yeniden düzenle',()=>views.onboarding(),'settings'),click('Gerekli uygulamalar',()=>views.requirements(),'download'),click('Tuş atama',()=>views.shortcut(),'keyboard'),click('Çalışma kontrolleri',()=>views.work(),'pause'),click('Görünümler',()=>views.profiles(),'grid'))));
  out.push(panel('Kapat','TabletDeck ve ona ait yardımcılar kapanır.',row(click('Tamamen kapat',async()=>{if(confirm('TabletDeck ve ona ait yardımcılar kapatılsın mı?')){await api('quit',{});notify('TabletDeck kapatıldı.');}},'close','quiet danger'))));
  return out;
}

// Oyun modu: oyun açılınca (ya da elle) güç planı, RAM ve hızlı panel ayarları.
function oyun(){
  const out=[];
  {const g=state.live.gameMode?.settings||{},kutu=(k,baslik,alt)=>{const c=input('','checkbox');c.checked=g[k]!==false;c.onchange=safe(async()=>{const r=await api('game-mode',{[k]:c.checked});state.live.gameMode=r;});return checkRow(c,baslik,alt);};
    out.push(panel('Oyun modu','Oyun modu üst çubuktaki oyun kolu simgesinden, hızlı panelden ya da masaüstü sistem izleyiciden elle de açılıp kapatılır. Oyun bitince her şey eski haline döner.',
      kutu('auto','Oyun açılınca kendiliğinden aç','Oyun algılanınca açılır, oyun kapanınca kapanır.'),
      kutu('powerPlan','Güç planını yüksek performansa al','Oyun modu kapanınca önceki güç planı geri yüklenir.'),
      kutu('ramTrim','RAM’i boşalt','Açılırken arka plandaki uygulamaların kullanmadığı bellek boşaltılır.'),
      kutu('hidePanel','Hızlı paneli gizle','Ekran kenarındaki tutamak oyun boyunca görünmez.'),
      kutu('closeApps','Arka plan uygulamalarını kapat',(g.closeList?.length?g.closeList.join(', ')+' · ':'Henüz uygulama seçilmedi · ')+'oyun bitince yeniden açılırlar.'),
      row(click('Kapatılacak uygulamalar…',()=>kapatilacakPenceresi(),'apps'),click('Oyun profilleri…',()=>profilPenceresi(),'game'))));
    if(document.documentElement.dataset.platform!=='linux')out.push(kisayolPaneli());}
  return out;
}

function baglanti(){
  const st=$('#connection')?.textContent?.trim()||'Yerel panel';
  return[panel('Tablet ve telefon','Cihaz doğrudan bu bilgisayara bağlanır, sunucu gerekmez. Bağlantı anahtar içerir; paylaşma.',el('p','Durum: '+st,'hint'),row(click('Cihaz bağla',()=>views.pair(),'tablet','primary'),click('Çalışan uygulamalar',()=>views.processes(),'apps'))),uzaktan()];
}

// Uzaktan bağlantı rehberi: program yalnız yolu gösterir, bağlantıyı herkes kendi Tailscale hesabıyla kurar.
function uzaktan(){
  const durum=el('p','Bu bilgisayarda uzaktan bağlantı: denetleniyor…','uzak-durum');durum.setAttribute('role','status');
  const yenile=async()=>{
    let hazir=false,metin='durum okunamadı';
    try{hazir=!!(await api('pair')).uzak?.length;metin=hazir?'hazır':'Tailscale kapalı';}catch{}
    const yazi='Bu bilgisayarda uzaktan bağlantı: '+metin;if(durum.textContent!==yazi)durum.textContent=yazi;durum.classList.toggle('hazir',hazir);
  };
  yenile();
  // Tailscale açılınca durum kendiliğinden güncellensin; bölüm kapanınca sayaç durur.
  const sayac=setInterval(()=>{if(!durum.isConnected)clearInterval(sayac);else if(!document.hidden&&durum.offsetParent)yenile();},5000);

  const indir=el('a','Tailscale’i indir');indir.href='https://tailscale.com/download';indir.target='_blank';indir.rel='noreferrer';
  const adim=(metin,...ek)=>{const li=el('li');li.append(el('span',metin),...ek);return li;};
  const ADIMLAR={
    pc:['Bilgisayar','apps',()=>[
      adim('Tailscale hesabı aç (Google, Apple ya da Microsoft hesabıyla olur) ve programı bu bilgisayara kur.',indir),
      adim('Tailscale’de aynı hesapla gir.'),
      adim('Yukarıdaki durum “hazır” olunca bitti; dışarıdan bağlanırken bilgisayar açık kalmalı.')]],
    mobil:['Tablet / telefon','tablet',()=>[
      adim('App Store ya da Google Play’den Tailscale’i kur.'),
      adim('Bilgisayardakiyle aynı hesapla gir.'),
      adim('“Bağlantıyı göster”e bas ve “Uzaktan” altındaki adresi cihazda aç.',click('Bağlantıyı göster',()=>views.pair(),'tablet','primary')),
      adim('Ana ekrana ekle: iPhone ve iPad’de Paylaş, Android’de tarayıcı menüsü.')]],
  };
  const liste=el('ol','','uzak-adimlar');liste.hidden=true;
  const secim=row();secim.classList.add('uzak-secim');secim.setAttribute('role','group');secim.setAttribute('aria-label','Hangi cihazı kuruyorsun?');
  for(const[ad,simge,adimlar]of Object.values(ADIMLAR)){
    const b=button(ad,'',simge,'secondary');b.setAttribute('aria-pressed','false');
    b.onclick=()=>{for(const x of secim.children)x.setAttribute('aria-pressed',String(x===b));liste.replaceChildren(...adimlar());liste.hidden=false;yenile();};
    secim.append(b);
  }
  return panel('Uzaktan bağlantı','Dışarıdayken de bağlanmak için cihazını seç.',durum,secim,liste,
    el('p','Bağlantı yalnız sana özeldir, bizim sunucumuzdan geçmez, içeriğini biz göremeyiz.','hint'));
}

function destek(){
  const b=(label,action,symbol)=>{const n=button(label,action,symbol,'secondary');return n;};   // genel tıklama işleyicisi (app.js) çalıştırır
  const paket=button('Paket dosyası seç','','folder','secondary');paket.onclick=paketSec;
  return[panel('Güncelleme ve destek','',row(b('Güncellemeleri denetle','destek-update','download'),...(onPc?[paket]:[]),b('Geliştiriciye haber ver','destek-report','info'),b('TabletDeck hakkında','about','apps')))];
}

// Sunucuya yedekle: isteğe bağlı, kapalı başlar. Yalnız bu bilgisayardan yönetilir (iPad'de yalnız açıklama çıkar).
function yedek(){
  const tarih=s=>s?new Date(s*1000).toLocaleString('tr-TR',{dateStyle:'medium',timeStyle:'short'}):'Henüz yok',boy=b=>b<1048576?Math.max(1,Math.round(b/1024))+' KB':(b/1048576).toFixed(1)+' MB';
  const ANLAT='Düzen, düğme, profil ve ayarların kendi TabletDeck sunucunda da dursun. Parolan, oturumun ve iPad eşleştirme anahtarın yedeğe girmez. Sunucu kapalıyken TabletDeck aynen çalışır. Tablet ve telefonun bağlanması sunucudan geçmez.';
  const n=el('div','','yedek');n.append(el('p','Yükleniyor…','hint'));
  const geri=async g=>{if(!confirm('Bugünkü düzen ve ayarların yedektekiyle değişecek. Önce bugünkü hâli bu bilgisayara yedeklenir, sonra TabletDeck yeniden açılır. Sürsün mü?'))return;await api('yedek/geri',{...g,confirm:true});n.replaceChildren(panel('Sunucu hesabı ve yedek','',el('p','Yedek geri yükleniyor. TabletDeck yeniden açılıyor…')));};
  const yereller=d=>{if(!d.yerel.length)return[];const l=el('div','','yedek-liste');for(const ad of d.yerel){const m=ad.match(/^yerel-(\d{4})(\d\d)(\d\d)-(\d\d)(\d\d)/),s=el('div','','yedek-satir'),t=el('span');t.append(el('b',`${m[3]}.${m[2]}.${m[1]} ${m[4]}:${m[5]}`),el('small','Geri yüklemeden önceki hâl'));s.append(t,row(click('Geri yükle',()=>geri({yerel:ad}))));l.append(s);}return[panel('Bu bilgisayardaki yedekler','Geri yüklemeden önce kendiliğinden alınır; son 10 tanesi durur.',l)];};
  // Şifremi unuttum: istek yöneticiye gider, onun verdiği kodla yeni şifre konur. Adres giriş ekranında yazılandır.
  const sifre=(d,kod)=>{
    const kim=input(d.kullanici||'','text',''),mesaj=el('p'),f=el('form','','sifre-form');kim.autocomplete='username';kim.spellcheck=false;kim.maxLength=100;kim.required=true;mesaj.setAttribute('role','status');
    const yaz=(t,hata)=>{mesaj.className=hata?'yedek-hata':'yedek-tamam';mesaj.textContent=t;},git=b=>()=>sifre({...d,kullanici:kim.value.trim()},b);
    const gonder=button(kod?'Şifreyi değiştir':'İstek gönder','','','primary'),geriDon=click('Geri',()=>bagla({...d,kullanici:kim.value.trim()}));gonder.type='submit';geriDon.type='button';
    const alan=(ad,tur,oto,uzun)=>{const g=input('',tur);g.autocomplete=oto;g.maxLength=uzun;g.required=true;g.spellcheck=false;return[field(ad,g),g];};
    const[kodAlani,kodu]=alan('Kod','text','one-time-code',20),[yeniAlani,yeni]=alan('Yeni şifre','password','new-password',256),[tekrarAlani,tekrar]=alan('Yeni şifre (tekrar)','password','new-password',256);
    kodu.placeholder='XXXX-XXXX';kodu.className='kod';yeni.placeholder='En az 15 karakter';
    f.onsubmit=async e=>{e.preventDefault();yaz('');const username=kim.value.trim();
      if(kod&&yeni.value!==tekrar.value)return yaz('Şifreler aynı değil.',true);
      gonder.disabled=true;try{
        if(kod){await api('yedek/sifre-yenile',{adres:d.adres,username,code:kodu.value,password:yeni.value});bagla({...d,kullanici:username,sonHata:''},'Şifren değişti. Yeni şifrenle gir.');}
        else{await api('yedek/sifre-unuttum',{adres:d.adres,username});yaz('İsteğin yöneticiye gitti. Sana 8 haneli bir kod verecek.');}
      }catch(h){yaz(h.message,true);}finally{gonder.disabled=false;}};
    const gecis=click(kod?'Kodum yok':'Kodum var',git(!kod));gecis.type='button';
    f.append(field('Kullanıcı adı',kim),...(kod?[kodAlani,yeniAlani,tekrarAlani]:[]),mesaj,row(gonder,gecis,geriDon));
    n.replaceChildren(panel('Şifremi unuttum',kod?'Yöneticinin verdiği kodu ve yeni şifreni yaz. Kod 30 dakika geçerlidir.':'Kullanıcı adını yaz. Yöneticin sana 30 dakika geçerli bir kod verecek.',f));(kod&&kim.value?kodu:kim).focus();
  };
  const bagla=(d,ileti='')=>{
    const kod=input('','text','6 hane ya da yedek kod'),kodAlani=field('Doğrulama kodu',kod);kod.autocomplete='one-time-code';kod.maxLength=20;kod.spellcheck=false;kodAlani.hidden=true;
    const adres=input(d.adres||'','text','https://ad.ağ.ts.net:49754'),kim=input(d.kullanici||'','text',''),parola=input('','password','');adres.spellcheck=false;kim.autocomplete='username';parola.autocomplete='current-password';
    n.replaceChildren(panel('Sunucu hesabı ve yedek',ANLAT,field('Sunucu adresi',adres),field('Kullanıcı adı',kim),field('Parola',parola),kodAlani,...(ileti?[el('p',ileti,'yedek-tamam')]:[]),el('p',d.sonHata||'Hesap sunucuda açılır. Parola saklanmaz; oturum bu Windows hesabına bağlı şifreli tutulur.','hint'),
      row(click('Bağlan',async()=>{const r=await api('yedek/baglan',{adres:adres.value.trim(),username:kim.value.trim(),password:parola.value,code:kod.value});
          if(r.kod){kodAlani.hidden=false;kod.focus();return notify(r.ileti);}parola.value='';ciz(r);},'','primary'),
        click('Şifremi unuttum',()=>{if(!adres.value.trim()){adres.focus();throw Error('Önce sunucu adresini yaz.');}sifre({...d,adres:adres.value.trim(),kullanici:kim.value.trim()},false);},'','sifre-unuttum'))),...yereller(d));
  };
  // Sunucu hesabı: açık oturumlar, parola, verilerimi indir, hesabı sil
  const hesabim=ciz=>{
    const bolum=(ad,...ic)=>{const x=el('details','','account-close');x.append(el('summary',ad),...ic);return x;};
    const parolaAlani=tur=>{const p=input('','password');p.autocomplete=tur;p.maxLength=256;return p;};
    const liste=el('div','','yedek-liste'),hepsi=click('Diğerlerini kapat',async()=>goster(await api('yedek/oturum-kapat',{id:''}).then(()=>api('yedek/oturumlar'))));
    const goster=r=>{hepsi.hidden=r.list.length<2;liste.replaceChildren(...r.list.map(o=>{
      const s=el('div','','yedek-satir'),t=el('span'),pc=/; ([^)]+)\)/.exec(/^TabletDeck/.test(o.tarayici||'')?o.tarayici:'')?.[1];
      t.append(pc?ham(el('b',pc)):el('b','Bilinmeyen cihaz'),ham(el('small',tarih(Date.parse(o.son_kullanim)/1000)+(o.ip?' · '+o.ip:''))));
      s.append(t,o.bu?el('small','Bu bilgisayar'):click('Kapat',async()=>{await api('yedek/oturum-kapat',{id:o.id});goster(await api('yedek/oturumlar'));}));return s;}));};
    const oturum=bolum('Açık oturumlar',el('p','Tanımadığın cihaz varsa kapat ve parolanı değiştir.','hint'),liste,row(hepsi));hepsi.hidden=true;
    oturum.ontoggle=()=>{if(oturum.open)api('yedek/oturumlar').then(goster).catch(e=>liste.replaceChildren(el('p',e.message,'hint')));};
    const eski=parolaAlani('current-password'),yeni=parolaAlani('new-password'),yeni2=parolaAlani('new-password'),sil=parolaAlani('current-password');
    // İki adımlı giriş: kapalıysa parola → karekod ve ilk kod → yedek kodlar, açıksa kapatma
    const iki=bolum('İki adımlı giriş'),ikiKutu=el('div'),ikiKod=()=>{const k=input('','text','6 hane ya da yedek kod');k.autocomplete='one-time-code';k.maxLength=20;k.spellcheck=false;return k;},tekKod=t=>{const x=ham(el('pre',t));x.style.cssText='user-select:all;white-space:pre-wrap;line-height:1.7';return x;};iki.append(ikiKutu);
    const ikiCiz=kalan=>{const p=parolaAlani('current-password'),k=ikiKod();
      if(kalan!==null)return ikiKutu.replaceChildren(el('p',`Açık. Kalan yedek kod: ${kalan}`,'hint'),field('Parolan',p),field('Doğrulama kodu',k),row(click('Kapat',async()=>{await api('yedek/iki-adim/kapat',{password:p.value,code:k.value});notify('İki adımlı giriş kapandı.');ikiCiz(null);})));
      ikiKutu.replaceChildren(el('p','Girişte parolandan sonra telefonundaki doğrulama uygulamasının kodu da sorulur. Google Authenticator, Microsoft Authenticator gibi bir uygulama yeter.','hint'),field('Parolan',p),row(click('Devam',async()=>{
        const b=await api('yedek/iki-adim/baslat',{password:p.value}),kare=document.importNode(new DOMParser().parseFromString(b.qr,'image/svg+xml').documentElement,true);kare.style.cssText='display:block;width:200px;height:200px;border-radius:8px;stroke:none';
        ikiKutu.replaceChildren(el('p','Karekodu doğrulama uygulamanla okut. Okutamıyorsan anahtarı elle yaz:','hint'),kare,tekKod(b.secret.match(/.{4}/g).join(' ')),field('Doğrulama kodu',k),row(click('Etkinleştir',async()=>{
          const kodlar=(await api('yedek/iki-adim/ac',{code:k.value})).codes.join('\n');
          ikiKutu.replaceChildren(el('p','Yedek kodların: telefonun yanında yoksa bunlarla girersin. Her biri bir kez geçer. Şimdi sakla, bir daha gösterilmez.','hint'),tekKod(kodlar),row(click('Dosyaya kaydet',()=>{const a=el('a');a.href=URL.createObjectURL(new Blob([kodlar],{type:'text/plain'}));a.download='tabletdeck-yedek-kodlar.txt';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),60000);})));},'','primary')));k.focus();})));};
    iki.ontoggle=()=>{if(iki.open)api('yedek/iki-adim').then(r=>ikiCiz(r.kalan)).catch(e=>ikiKutu.replaceChildren(el('p',e.message,'hint')));};
    return panel('Sunucu hesabım','Yalnız sunucudaki hesabını etkiler; TabletDeck hesapsız da çalışır.',oturum,iki,
      bolum('Parolayı değiştir',field('Şimdiki parola',eski),field('Yeni parola (en az 15 karakter)',yeni),field('Yeni parola, yeniden',yeni2),row(click('Parolayı değiştir',async()=>{
        if(yeni.value!==yeni2.value)throw Error('Parolalar aynı değil.');
        await api('yedek/parola',{current:eski.value,password:yeni.value});eski.value=yeni.value=yeni2.value='';notify('Parola değişti; diğer oturumlar kapatıldı.');}))),
      bolum('Verilerim ve hesabı silme',el('p','Sunucudaki hesap bilgilerin, oturumların ve yedeklerin tek dosyada iner.','hint'),row(click('Verilerimi indir',async()=>{
        const a=el('a');a.href=URL.createObjectURL(new Blob([JSON.stringify(await api('yedek/verilerim'),null,2)],{type:'application/json'}));a.download='tabletdeck-verilerim.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),60000);})),
        el('p','Hesabın hemen kapanır; hesabın ve sunucudaki bütün yedeklerin 30 gün sonra kalıcı olarak silinir. Bu sürede giriş yaparsan silmekten vazgeçmiş olursun. Bu bilgisayardaki ayarların kalır.','hint'),field('Parolan',sil),row(click('Hesabımı sil',async()=>{
        if(!confirm('Hesabın kapansın ve sunucudaki verin 30 gün sonra silinsin mi?'))return;const d=await api('yedek/hesap-sil',{password:sil.value});notify('Hesap kapandı, 30 gün sonra silinecek.');ciz(d);}))));
  };
  const ciz=d=>{
    if(!d.bagli)return bagla(d);
    const oto=input('','checkbox');oto.checked=d.otomatik;oto.onchange=safe(async()=>{ciz(await api('yedek/otomatik',{enabled:oto.checked}));});
    const son=el('p',`Son yedek: ${tarih(d.sonYedek)}`),liste=el('div','','yedek-liste'),sunucu=el('p','','hint');liste.append(el('p','Yükleniyor…','hint'));
    n.replaceChildren(panel('Sunucu hesabı ve yedek',ANLAT,ham(el('p',`${d.kullanici} · ${d.adres}`,'yedek-adres')),son,...(d.sonHata?[el('p',d.sonHata,'yedek-hata')]:[]),checkRow(oto,'Günde bir kendiliğinden yedekle','TabletDeck açıkken çalışır.'),
      row(click('Şimdi yedekle',async()=>{const r=await api('yedek/simdi',{});notify(r.ayni?'Son yedekten beri değişiklik yok.':'Yedek alındı.');ciz(await api('yedek'));},'','primary'),click('Bağlantıyı kes',async()=>ciz(await api('yedek/cik',{})))),sunucu),
      panel('Sunucudaki yedekler','Son 30 yedek durur.',liste),hesabim(ciz),...yereller(d));
    api('yedek/liste').then(r=>liste.replaceChildren(...(r.yedekler.length?r.yedekler.map(y=>{const s=el('div','','yedek-satir'),t=el('span');t.append(el('b',tarih(Date.parse(y.zaman)/1000)),el('small',`${y.bilgisayar} · sürüm ${y.surum} · ${boy(y.boy)}`));
      s.append(t,row(click('Geri yükle',()=>geri({id:y.id})),click('Sil',async()=>{if(!confirm('Bu yedek sunucudan silinsin mi? Geri alınamaz.'))return;await api('yedek/sil',{id:y.id});ciz(await api('yedek'));})));return s;}):[el('p','Henüz yedek yok.','hint')]))).catch(e=>liste.replaceChildren(el('p',e.message,'hint')));
    // Yalnız sunucunun yöneticisine: sunucunun kendi yeni sürümü
    api('yedek/depo').then(r=>{sunucu.textContent=r.yeni?`Sunucunun yeni sürümü var: ${r.yeni} (kurulu ${r.surum}). Kurulumu sunucunun başında yapılır.`:r.acik?(r.hata||''):'Sunucuda GitHub’dan alma kapalı; yeni sürümü elle seçilen paketten kurabilirsin.';}).catch(()=>{});
  };
  api('yedek').then(ciz).catch(e=>n.replaceChildren(panel('Sunucu hesabı ve yedek',ANLAT,el('p',e.message,'hint'))));
  return[n];
}

function yasal(){
  const wrap=el('div','','settings-legal');const tabs=el('nav','','sekmeler');tabs.setAttribute('role','tablist');tabs.setAttribute('aria-label','Yasal metinler');const text=el('article','','yasal-metin');text.tabIndex=0;
  const kap=el('div','','sekmeli');kap.append(tabs,text);wrap.append(kap);
  const Y=window.DECK_YASAL;if(Y?.ciz)queueMicrotask(()=>Y.ciz(tabs,text,'kvkk'));else wrap.replaceChildren(el('p','Yasal metinler yüklenemedi.','hint'));
  return[panel('Gizlilik ve yasal','',wrap)];
}

// Gerekli uygulamalar: eskiden panoda kart olan liste (bütün dış programlar, durum, Kur/İndir/Aç). Sayfa açıkken yenilenir.
function gerekli(){
  const n=el('div','','req-page');
  const ciz=()=>{if(n.dataset.ilk&&!n.isConnected){if(state.renderSetupPage===ciz)state.renderSetupPage=null;return;}n.dataset.ilk='1';n.replaceChildren();renderers.requirements(n);};
  state.renderSetupPage=ciz;ciz();
  (async()=>{try{if(!isRunning('requirements'))await config({modules:{requirements:true},pausedModules:(state.config.pausedModules||[]).filter(k=>k!=='requirements')});await state.loadSetup();if(!state.setup?.checked)await api('setup',{action:'refresh'});}catch{}})();
  return[panel('Gerekli uygulamalar','TabletDeck özelliklerinin kullandığı bütün programlar: hangisi hangi özelliği çalıştırıyor, kurulu mu, güncel mi.',n)];
}

const BUILD={gorunum,hesap,baslangic,oyun,baglanti,gerekli,yedek,destek,yasal};
function draw(section){
  current=BUILD[section]?section:'gorunum';
  const page=$('#settings-view');page.replaceChildren();
  const layout=el('div','','settings-layout');
  const nav=el('nav','','settings-nav');nav.setAttribute('aria-label','Ayar bölümleri');
  for(const[id,title,sym,desc]of SECTIONS){const b=el('button','',id===current?'on':'');b.type='button';b.dataset.section=id;b.append(icon(sym));const t=el('span');t.append(el('b',title),el('small',desc));b.append(t);if(id===current)b.setAttribute('aria-current','true');b.onclick=()=>openSettings(id);nav.append(b);}
  const body=el('div','','settings-body'),cols=el('div','','settings-cols');cols.append(...BUILD[current]());body.append(cols);
  layout.append(nav,body);page.append(layout);
}

function setView(name){
  const settings=name==='settings';
  if(!settings)state.renderSetupPage=null;
  $('#dashboard-view').hidden=settings;$('#settings-view').hidden=!settings;
  $('#page-title').textContent=settings?'Ayarlar':'Pano';
  for(const b of $$('.deck-nav [data-view],.deck-dock [data-view]')){const on=b.dataset.view===name;b.classList.toggle('on',on);if(on)b.setAttribute('aria-current','page');else b.removeAttribute('aria-current');}
  if(!settings)applyTheme(state.view.theme,state.view.accent);   // kaydedilmemiş önizleme geri alınır
  sideOpen(false);
}
export function openSettings(section){draw(section||current);setView('settings');const on=$('.settings-nav .on'),nav=on.parentNode;nav.scrollLeft=on.offsetLeft-(nav.clientWidth-on.offsetWidth)/2;}
export function showDashboard(){setView('dashboard');}
/** Hesap durumu değişince açık Hesap bölümü yenilenir. */
export function refreshSettings(){if(!$('#settings-view').hidden&&current==='hesap')draw('hesap');}

// Sol menü: geniş ekranda düğmeyle simge şeridine daralır (seçim hatırlanır; dokunmatik ekranda/iPad'de baştan dar → pano tam ekran).
// Dar ekranda (≤1000px) soldan açılan menüdür.
const narrow=()=>matchMedia('(max-width:1000px)').matches;
function sideMini(on,save){document.body.classList.toggle('side-mini',on);const t=$('.deck-menu-btn');if(t)t.setAttribute('aria-label',on?'Menüyü genişlet':'Menüyü daralt');if(save)localStorage.setItem('deck-side',on?'mini':'full');}
for(const b of $$('.deck-nav button')){for(const n of[...b.childNodes])if(n.nodeType===3&&n.textContent.trim()){const sp=document.createElement('span');sp.textContent=n.textContent.trim();n.replaceWith(sp);}b.title=b.textContent.trim();}
{const k=localStorage.getItem('deck-side');sideMini(k?k==='mini':matchMedia('(pointer:coarse)').matches,false);}
// Arayüz her zaman tek düzendedir: sol menü ve üst çubuk yok, kartlar ve alttaki menü (Pano · Araçlar · Ara · Ayarlar · Profil) var.
const dock=$('.deck-dock');
for(const n of $$('.deck-dock [data-icon]'))n.prepend(icon(n.dataset.icon));
document.body.classList.add('dash-mode');if(dock)dock.hidden=false;
// Telefonda Araçlar, Ara ve Profil sayfa gibi açılır: alt menüde açık olan yanar; Pano ve Ayarlar açık sayfayı kapatır.
const dockYak=b=>{for(const x of dock.children){x.classList.toggle('on',x===b);if(x===b)x.setAttribute('aria-current','page');else x.removeAttribute('aria-current');}};
dock.addEventListener('click',e=>{const b=e.target.closest('button');if(!b)return;if(b.dataset.view)$('#main-dialog')?.close();else if(matchMedia('(max-width:700px)').matches)dockYak(b);},true);
$('#modal-root').addEventListener('close',()=>{if(!$('#main-dialog[open]'))dockYak(dock.querySelector(`[data-view=${$('#settings-view').hidden?'dashboard':'settings'}]`));},true);
// Alt menüdeki "Araçlar": sol menüdeki ve karşılama alanındaki bütün pencereler tek sayfada (normal arayüzle aynı özellikler).
function toolsSheet(){
  const{body,dialog:d}=dialog('Araçlar','TabletDeck’in bütün pencereleri ve bölümleri.');
  d.classList.add('tools-sheet');
  const groups=[
    ['Pano bölümleri',[['jump','favorites','game','Kısayollar'],['jump','system','cpu','Sistem'],['jump','music','music','Müzik'],['jump','focus','timer','Odak'],['jump','notes','note','Notlar']]],
    ['Pano',[['action','search','search','Ara'],['action','widgets','plus','Widget ekle'],['action','edit','edit',state.editing?'Düzenlemeyi bitir':'Düzenle'],['action','profiles','sun','Görünümler'],['action','work-controls','pulse','Çalışma kontrolleri']]],
    ['Bilgisayar ve iPad',[['settings','gerekli','download','Gerekli uygulamalar'],['action','processes','apps','Çalışan uygulamalar'],['action','pair','tablet','iPad eşleştir'],['settings','baslangic','settings','Başlangıç ve kurulum'],['settings','baglanti','tablet','Tablet ve telefon']]],
    ['Hesap ve destek',[['action','account','user','Hesap'],['action','destek-update','download','Güncelleme'],['action','destek-report','info','Geliştiriciye haber ver'],['action','about','grid','TabletDeck hakkında'],['settings','yasal','info','Gizlilik ve yasal']]],
  ];
  for(const[title,items]of groups){
    const g=el('section','','tools-group');g.append(el('h3',title));const grid=el('div','','tools-grid');
    for(const[kind,key,sym,label]of items){
      const b=el('button','','tools-tile');b.type='button';b.append(icon(sym),el('span',label));
      if(kind==='action')b.dataset.action=key;else if(kind==='jump')b.dataset.jump=key;
      else b.onclick=()=>{d.close();openSettings(key);};
      grid.append(b);
    }
    g.append(grid);body.append(g);
  }
  // Pencere açan öğeler bu sayfanın yerine açılır; bölüme gitme ve Düzenle bu sayfayı kapatır.
  d.addEventListener('click',e=>{if(e.target.closest('.tools-tile[data-action],.tools-tile[data-jump]'))d.close();});
}
// Güncelleme: görünüşü guncelleme.js'tedir (dört uygulamada aynı). Durum her cihaza /api/status ile gelir; denetleme açılışta ve 6 saatte birdir. Yalnız programın kurulu olduğu bilgisayardan kurulur.
let pillKey='',kurHata='',sonDurum=null;
export function updatePill(a){
  if(!a)return;const key=JSON.stringify([a,kurHata]);if(key===pillKey)return;pillKey=key;sonDurum=a;
  Guncelleme.goster({var:!!a.version,kurulu:a.current,denetlendi:a.checked,surum:a.version,tarih:a.date,notlar:a.notes,durum:a.state||(kurHata?'hata':'hazir'),yuzde:a.percent,hata:a.error||kurHata});
  for(const x of $$('.deck-update,.dock-update')){x.classList.toggle('has-update',!!a.version);x.querySelector('.deck-badge').hidden=!a.version;}
  $('#deck-version').textContent=$('#surum-yeri').title;
}
async function updateBadge(){const d=await api('destek/guncelleme');updatePill(d.app);return d;}
Guncelleme.kur({ad:'TabletDeck',durur:'Ayarların ve iPad eşleştirmen durur.',dugme:$('#surum-yeri'),once:$('.karsilama'),cevir,kurar:onPc,baslat:async()=>{
  kurHata='';
  try{const d=await api('destek/guncelleme');if(d.ready!==d.app.version){updatePill({...d.app,state:'iniyor',percent:0});await api('destek/guncelleme/indir',{});}window.chrome?.webview?.postMessage({type:'guncelle'});await api('destek/guncelleme/kur',{});}
  catch(e){kurHata=e.message;updatePill({...sonDurum,state:null});}
}});
views.destekUpdate=async()=>{await updateBadge().catch(()=>{});Guncelleme.ac();};
function paketSec(){const f=el('input');f.type='file';f.accept='.tar';f.onchange=safe(async()=>{if(!f.files[0])return;await api('destek/guncelleme/dosya',f.files[0]);await views.destekUpdate();});f.click();}
$('.deck-update-ico')?.append(icon('download'));
setTimeout(()=>updateBadge().catch(()=>{}),1500);setInterval(()=>updateBadge().catch(()=>{}),6*60*60*1000);
// PC penceresi (DeckHost): başlık çubuğu temayla aynı renkte olsun diye tema her değiştiğinde zemin/yazı rengi pencereye bildirilir.
// (Yoksa Windows açık temadaysa çubuk beyaz kalır.) Tarayıcıda/iPad'de chrome.webview yoktur, bir şey yapılmaz.
function hostTheme(){
  const w=window.chrome?.webview;if(!w)return;
  const cs=getComputedStyle(document.documentElement),bg=cs.getPropertyValue('--bg').trim(),text=cs.getPropertyValue('--text').trim();
  w.postMessage({type:'theme',bg,text,dark:document.documentElement.dataset.theme!=='light'});
}
new MutationObserver(hostTheme).observe(document.documentElement,{attributes:true,attributeFilter:['data-theme','data-accent']});
hostTheme();
function sideOpen(open){document.body.classList.toggle('side-open',open);const s=$('.deck-scrim');if(s)s.hidden=!open;}
document.addEventListener('click',e=>{
  const v=e.target.closest('[data-view]');if(v){e.preventDefault();v.dataset.view==='settings'?openSettings():showDashboard();return;}
  if(e.target.closest('[data-dock=tools]')){toolsSheet();return;}
  const s=e.target.closest('[data-side]');if(s){if(s.dataset.side==='toggle'&&!narrow())sideMini(!document.body.classList.contains('side-mini'),true);else sideOpen(s.dataset.side==='toggle'?!document.body.classList.contains('side-open'):false);return;}
  // Bölüm kısayolu ayarlardayken önce panoya döner (kaydırma app.js'te).
  if(e.target.closest('[data-jump]')){if(!$('#dashboard-view').hidden){sideOpen(false);return;}showDashboard();}
},true);
document.addEventListener('keydown',e=>{
  if(e.key!=='Escape')return;
  if(document.body.classList.contains('side-open'))sideOpen(false);
});
export{reduced};
