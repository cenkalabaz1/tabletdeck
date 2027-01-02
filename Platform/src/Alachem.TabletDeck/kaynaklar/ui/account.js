// TabletDeck hesabı (isteğe bağlı): giriş / kayıt ve kişiselleştirmenin hesaba kaydı.
// Girişliyken state.personal etkindir (core.js): görünüm, kısayollar, not, yapılacaklar, odak, profiller, rutinler ve
// girişten sonraki oyun oturumları hesaba yazılır. Uygulama kataloğu, modül aç/kapa, entegrasyonlar ve bilgisayar
// ayarları panel geneline aittir; hesaba gitmez (sunucu da HesapVerisi.Alanlar dışını atar).
import{state,el,button,field,input,row,api,dialog,notify,safe,personalWidgets,versionLine,dilDugme}from'./core.js';
import{merge,snapshot}from'./merge.js';
import{refreshSettings,openSettings}from'./settings-page.js';

const SAVED=['Tema, renk, yoğunluk, sütun düzeni; kartların sırası, boyutu ve adları','Oyun alanındaki kısayol uygulamaları','Not, yapılacaklar ve odak sayacı','Görünüm profilleri ve rutinler','Girişten sonraki oyun oturumları'];
const NOT_SAVED=['Uygulama kataloğu ve yüklü uygulamalar listesi','Modülleri açma/kapama ve bilgisayar ayarları','Işık, kayıt kasası, gösterge gibi entegrasyonlar','iPad eşleştirme anahtarı'];

let lastSaved='',knownHash=null,saving=false,syncTimer=0,pullTimer=0;
state.account=null;

const clone=v=>v===undefined?undefined:structuredClone(v);
const list=v=>Array.isArray(v)?v:[];
function defaults(){
  const w=state.widgets||{};
  return{view:clone(w.view||state.view),slots:[...(state.config.slots||[])],note:typeof w.note==='string'?w.note:'',
    tasks:clone(list(w.tasks)),focus:{running:false,remaining:1500,duration:1500,end:null,completed:0},
    profiles:clone(list(w.profiles)),routines:clone(list(w.routines)),sessions:[],since:Date.now()/1000};
}
function normalize(d){
  const base=defaults();
  return{view:{...base.view,...(d.view&&typeof d.view==='object'?d.view:{})},slots:Array.isArray(d.slots)?d.slots:base.slots,
    note:typeof d.note==='string'?d.note:'',tasks:list(d.tasks),focus:{...base.focus,...(d.focus&&typeof d.focus==='object'?d.focus:{})},
    profiles:list(d.profiles),routines:list(d.routines),sessions:list(d.sessions),since:Number(d.since)||base.since};
}
const serialize=p=>JSON.stringify(snapshot(p));
/** p ekrana uygulanır; saved hesapta duran hâldir (birleştirmeden sonra p ondan farklı olabilir, fark bir sonraki kayıtta yazılır). */
function applyPersonal(p,saved=p){
  state.personal=p;
  lastSaved=serialize(saved);   // personalWidgets biten sayacı ve yeni oturumu işler: onlar da kaydedilecek değişikliktir
  state.config.slots=p.slots;
  state.widgets=personalWidgets(state.widgets||{});
  state.view=p.view;
  state.renderLayout?.();
}
/** Hesap bu cihazın bildiği hâlden (knownHash) farklıysa sunucu 409 döner: yeni hâl alınır, buradaki değişiklik üstüne uygulanır, yeniden yazılır. */
async function save(force=false){
  if(!state.personal||saving)return;
  if(!force&&serialize(state.personal)===lastSaved)return;
  saving=true;
  try{
    for(let i=0;;i++){
      const text=serialize(state.personal);
      try{const r=await api('hesap/veri',{data:JSON.parse(text),knownHash});knownHash=r.hash;lastSaved=text;if(state.account)state.account.savedAt=new Date();break;}
      catch(e){
        if(e.status!==409||i>=3)throw e;
        const r=await api('hesap/veri');if(!state.personal)return;
        knownHash=r.data?r.hash:null;
        if(r.data){const theirs=normalize(r.data);applyPersonal(normalize(merge(JSON.parse(lastSaved),snapshot(state.personal),snapshot(theirs))),theirs);}
      }
    }
  }catch(e){
    if(/oturum|giriş/i.test(e.message))await endSession('Oturumun süresi doldu; yeniden giriş yap.');
    else if(force)throw e;   // "Şimdi kaydet" başarısızken kaydedildi denmez
  }finally{saving=false;}
}
async function pull(){
  if(!state.personal||saving||serialize(state.personal)!==lastSaved)return;
  try{const r=await api('hesap/veri');
    // İstek sürerken burada değişiklik yapıldıysa ezilmez; save() 409 alıp birleştirir
    if(r.data&&r.hash&&r.hash!==knownHash&&!saving&&state.personal&&serialize(state.personal)===lastSaved){knownHash=r.hash;applyPersonal(normalize(r.data));}}catch{}
}
async function startSession(me){
  state.account={me,savedAt:null};
  const r=await api('hesap/veri');
  if(r.data){knownHash=r.hash;applyPersonal(normalize(r.data));}
  else{knownHash=null;applyPersonal(defaults());await save(true).catch(()=>{});}   // yazılamazsa 3 sn sonra yeniden denenir
  clearInterval(syncTimer);clearInterval(pullTimer);
  syncTimer=setInterval(()=>save(),3000);         // değişiklikten en geç 3 sn sonra hesaba yazılır
  pullTimer=setInterval(pull,30000);              // başka cihazda (iPad/PC) yapılan değişiklik alınır
  renderAccountButton();
}
async function endSession(message){
  clearInterval(syncTimer);clearInterval(pullTimer);
  state.account=null;state.personal=null;knownHash=null;lastSaved='';
  try{await state.loadLibrary();await state.widgetsRefresh();}catch{}
  state.renderLayout?.();renderAccountButton();
  if(message)notify(message);
}
export function renderAccountButton(){
  const b=document.querySelector('.deck-side [data-action=account]');
  if(!b)return;
  const me=state.account?.me;
  b.classList.toggle('signed-in',!!me);
  b.setAttribute('aria-label',me?`Hesap: ${me.name} (${me.username})`:'Hesap: giriş yapılmadı');
  b.title=b.getAttribute('aria-label');
  const av=b.querySelector('.deck-avatar'),nm=b.querySelector('.deck-user-info b'),sub=b.querySelector('.deck-user-info small');
  if(av)av.textContent=me?(me.name||me.username||'?').trim().charAt(0).toLocaleUpperCase('tr-TR'):'?';
  if(nm){nm.textContent=me?me.name:'Hesap';nm.translate=!me;}
  const dk=document.querySelector('.dock-account');   // tam ekran alt menüsündeki Profil
  if(dk){dk.classList.toggle('signed-in',!!me);dk.title=b.title;const s=dk.querySelector('span');s.textContent=me?(me.name||me.username).split(' ')[0]:'Profil';s.translate=!me;}
  if(sub)sub.textContent=me?'@'+me.username:'Giriş yapılmadı';
  refreshSettings();
}
/** "Hatırla" seçilmeden açılan oturum yalnız giriş yapılan pencere içindir (sessionStorage işareti pencere kapanınca silinir). */
const WINDOW_KEY='ks-pencere-tabletdeck';
function windowSession(){try{return sessionStorage.getItem(WINDOW_KEY)==='1';}catch{return true;}}
function markWindowSession(){try{sessionStorage.setItem(WINDOW_KEY,'1');}catch{}}
/** Açılışta: bu tarayıcıda hatırlanan oturum varsa kişiselleştirme hesaptan yüklenir; hatırlanmayan oturum yeni açılışta kapatılır. */
export async function accountInit(){
  try{const d=await api('hesap/durum');state.accountsOff=d.accounts===false;
    if(d.me&&!d.me.remembered&&!windowSession()){try{await api('hesap/cikis',{});}catch{}}
    else if(d.me)await startSession(d.me);}catch{}
  renderAccountButton();
}

function form(onSubmit){const f=el('form','','account-form');f.addEventListener('submit',e=>{e.preventDefault();safe(onSubmit)();});return f;}
function submitButton(text){const b=button(text,'','','primary');b.type='submit';return b;}
function passwordInput(auto){const n=input('','password');n.autocomplete=auto;n.maxLength=256;n.required=true;return n;}

export async function accountDialog(){
  const{body,dialog:d}=dialog('Hesap',state.accountsOff?'İsteğe bağlı.':'İsteğe bağlı. Giriş yaparsan kişiselleştirmen hesabına kaydedilir; PC panelinde ve iPad’de aynı hesapla geri gelir.');
  if(state.accountsOff){
    body.append(el('p','TabletDeck hesapsız tam çalışır. Ayarların bu bilgisayarda durur, iPad aynı paneli gösterir.'),el('p','Ayarlarını kendi sunucundaki hesabına yedeklemek istersen bilgisayardaki TabletDeck’te Ayarlar › Sunucuya yedekle bölümünü kullan.','hint'));
    const go=button('Sunucuya yedekle','','','primary');go.onclick=()=>{d.close();openSettings('yedek');};body.append(go,versionLine());return;
  }
  const me=state.account?.me;
  if(me){
    body.append(row('Hesap',`${me.name} · @${me.username}${me.admin?' · yönetici':''}`));
    body.append(el('p',state.account.savedAt?`Son kayıt: ${state.account.savedAt.toLocaleTimeString('tr-TR')}. Değişiklikler birkaç saniye içinde hesaba yazılır.`:'Değişiklikler birkaç saniye içinde hesaba yazılır.','hint'));
    const bar=el('div','','toolbar');
    const now=button('Şimdi kaydet','','','secondary');now.onclick=safe(async()=>{await save(true);notify('Hesaba kaydedildi.');});
    const out=button('Çıkış yap','','','secondary');out.onclick=safe(async()=>{await save();await api('hesap/cikis',{});d.close();await endSession('Çıkış yapıldı. Panelin ortak görünümü gösteriliyor.');});
    const del=button('Hesaptaki kişiselleştirmeyi sil','','','secondary');del.onclick=safe(async()=>{if(!confirm('Hesabındaki kişiselleştirme silinsin ve çıkış yapılsın mı? Panelin ortak verileri değişmez.'))return;await api('hesap/veri/sil',{});await api('hesap/cikis',{});d.close();await endSession('Hesaptaki kişiselleştirme silindi, çıkış yapıldı.');});
    bar.append(now,out,del);body.append(bar);
    const close=el('details','','account-close');close.append(el('summary','Hesabı kapat'),el('p','Hesap ve hesaptaki kişiselleştirme silinir; panelin ortak verileri kalır. Bu işlem geri alınamaz.','hint'));
    const pass=passwordInput('current-password');
    const f=form(async()=>{if(!confirm('Hesabın kapatılsın mı? Bu işlem geri alınamaz.'))return;await api('hesap/veri/hesabi-kapat',{password:pass.value});d.close();await endSession('Hesap kapatıldı.');});
    f.append(field('Parolan',pass),submitButton('Hesabımı kapat'));close.append(f);body.append(close);
  }else{
    // Kartın görünümü style.css ".giris-kart" içindedir
    const kart=el('div','','giris-kart'),bas=el('div','','giris-bas'),logo=el('img');logo.src='/icon.svg';logo.alt='';
    bas.append(dilDugme(),logo,el('h2','Hoş geldin'),el('p','Hesabınla giriş yap. İstersen hesapsız da kullanabilirsin.'));
    const tabs=el('div','','giris-sekme'),loginTab=el('button','Giriş yap'),registerTab=el('button','Kayıt ol');
    tabs.setAttribute('role','tablist');tabs.setAttribute('aria-label','Giriş ya da kayıt');for(const t of[loginTab,registerTab])t.setAttribute('role','tab');tabs.append(loginTab,registerTab);
    const msg=el('p','','giris-mesaj');msg.setAttribute('role','status');
    const alan=(ad,girdi,ek)=>{const n=el('label','','giris-alan'),b=el('span',ad+(ek?' ':''));if(ek)b.append(el('small',ek));n.append(b,girdi);return n;};
    const dugme=t=>{const b=el('button',t,'giris-dugme');b.type='submit';return b;};
    const formu=is=>{const f=el('form');f.addEventListener('submit',async e=>{e.preventDefault();const b=f.querySelector('.giris-dugme');b.disabled=true;msg.className='giris-mesaj';msg.textContent='';try{await is();}catch(h){msg.className='giris-mesaj err';msg.textContent=h.message;}finally{b.disabled=false;}});return f;};
    // Giriş
    const lu=input('','text');lu.autocomplete='username';lu.maxLength=100;lu.required=true;lu.spellcheck=false;
    const lp=passwordInput('current-password');
    const rememberLabel=el('label','','giris-onay'),remember=input('','checkbox');remember.checked=true;rememberLabel.append(remember,el('span','Beni hatırla'));
    const login=formu(async()=>{await api('hesap/giris',{username:lu.value.trim(),password:lp.value,remember:remember.checked});markWindowSession();lp.value='';const s=await api('hesap/durum');if(!s.me)throw Error('Giriş doğrulanamadı.');await startSession(s.me);d.close();notify(`Hoş geldin, ${s.me.name}. Kişiselleştirmen hesabından yüklendi.`);});
    login.append(alan('Kullanıcı adı',lu),alan('Parola',lp),rememberLabel,dugme('Giriş yap'));
    // Kayıt
    const rn=input('','text');rn.autocomplete='name';rn.maxLength=80;rn.required=true;
    const ru=input('','text');ru.autocomplete='username';ru.maxLength=100;ru.required=true;ru.spellcheck=false;
    const re=input('','email');re.autocomplete='email';re.maxLength=120;
    const rp=passwordInput('new-password'),rp2=passwordInput('new-password');rp.minLength=15;
    const consentLabel=el('label','','giris-onay'),consent=input('','checkbox'),ctext=el('span');
    const link=(t,k)=>{const a=el('a',t);a.href='/yasal.html#'+k;a.onclick=ev=>{if(window.DECK_YASAL?.ac){ev.preventDefault();window.DECK_YASAL.ac(k);}};return a;};
    ctext.append(link('Kullanım koşullarını','kosullar'),document.createTextNode(' okudum, kabul ediyorum; '),link('KVKK aydınlatma metnini','kvkk'),document.createTextNode(' okudum.'));consentLabel.append(consent,ctext);
    const register=formu(async()=>{
      if(rp.value!==rp2.value)throw Error('Parolalar aynı değil.');
      if(!consent.checked)throw Error('Kayıt için kullanım koşullarını ve KVKK aydınlatma metnini onaylamalısın.');
      const r=await api('hesap/kayit',{username:ru.value.trim(),name:rn.value.trim(),email:re.value.trim()||null,password:rp.value,consent:window.DECK_YASAL?.surum||'2027-01-02'});
      if(r.status==='etkin'){await api('hesap/giris',{username:ru.value.trim(),password:rp.value,remember:true});rp.value=rp2.value='';const s=await api('hesap/durum');await startSession(s.me);d.close();notify('Hesap açıldı. Bu paneldeki kişiselleştirmen hesabına kaydedildi.');}
      else{rp.value=rp2.value='';show(false);lu.value=ru.value.trim();msg.textContent='Kayıt alındı; şimdi buradan giriş yapabilirsin.';}
    });
    register.className='giris-iki';
    register.append(alan('Ad soyad',rn),alan('E-posta',re,'İsteğe bağlı'),alan('Kullanıcı adı',ru,'Küçük harf, rakam ve . _ - ; Türkçe harf yok'),alan('Parola',rp,'En az 15'),alan('Parola (tekrar)',rp2),consentLabel,dugme('Kayıt ol'));
    register.hidden=true;
    const show=reg=>{login.hidden=reg;register.hidden=!reg;loginTab.setAttribute('aria-selected',String(!reg));registerTab.setAttribute('aria-selected',String(reg));msg.className='giris-mesaj';msg.textContent='';};
    loginTab.type=registerTab.type='button';loginTab.onclick=()=>show(false);registerTab.onclick=()=>show(true);
    show(false);kart.append(bas,tabs,login,register,msg,el('p','Parolan hiçbir yerde düz saklanmaz.','giris-not'),versionLine());body.append(kart);
  }
  const cols=el('div','','account-scope');
  const col=(title,items)=>{const c=el('div');c.append(el('p',title,'eyebrow'));const ul=el('ul','','account-list');for(const t of items)ul.append(el('li',t));c.append(ul);return c;};
  cols.append(col('Hesaba kaydedilenler',SAVED),col('Kaydedilmeyenler',NOT_SAVED));body.append(cols);
}
