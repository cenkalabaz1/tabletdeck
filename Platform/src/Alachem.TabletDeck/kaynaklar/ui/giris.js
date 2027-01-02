// TabletDeck hesabı: açılıştaki tam sayfa giriş ekranı ve hesap gereken yerlerden ("Uzaktan bağlan", Ayarlar › Hesap) açılan aynı ekran.
// İki yol vardır: hesapla giriş (uzaktan bağlanma ve sunucudaki yedek açılır) ya da Atla (program bu bilgisayarda hesapsız çalışır, seçim hatırlanır).
// Parola yalnız bu bilgisayardaki programa, oradan HTTPS ile sunucuya gider; burada saklanmaz.
import{el,input,api,dilDugme,versionLine}from'./core.js';

const NEDEN={
  'tailscale-yok':['Sunucuya Tailscale üzerinden ulaşılır. Bu bilgisayarda Tailscale kurulu değil. Kur, aç, sonra yeniden dene.',true],
  'tailscale-kapali':['Tailscale kapalı ya da giriş yapılmamış. Aç, giriş yap, sonra yeniden dene.',false],
  ulasilamadi:['Sunucuya ulaşılamadı. Tailscale davetini kabul ettiğini ve açık olduğunu denetle, sonra yeniden dene.',false],
};
const YASAL=()=>window.DECK_YASAL;

/** Döner: giriş yapıldıysa hesap durumu, vazgeçildiyse null. uzak: uzaktan bağlanmak isteyen hesapsız kişi; "Atla" yerine "Geri" görür. */
export async function girisEkrani({uzak=false,acilis=false}={}){
  const d=await api('giris');let adres=d.adres||'',kapa;const bitti=new Promise(r=>kapa=r),onceki=document.activeElement;
  const sayfa=el('dialog','','giris-sayfa'),kart=el('section','','giris-kart'),bas=el('div','','giris-bas'),form=el('div'),mesaj=el('p','','giris-mesaj');mesaj.setAttribute('role','status');sayfa.setAttribute('aria-label','Giriş');
  const de=(t,hata)=>{mesaj.className='giris-mesaj'+(hata?' err':'');mesaj.textContent=t;};
  const alan=(ad,tur,oto,ek='',zorunlu=true)=>{const n=el('label','','giris-alan'),b=el('span',ad),g=input('',tur);if(ek)b.append(' ',el('small',ek));g.autocomplete=oto;g.maxLength=tur==='password'?256:120;g.required=zorunlu;g.spellcheck=false;g.autocapitalize='none';n.append(b,g);return[n,g];};
  const baglanti=(yazi,is)=>{const b=el('button',yazi,'giris-link');b.type='button';b.onclick=is;return b;};
  const kur=(dugme,is,...ic)=>{const f=el('form'),b=el('button',dugme,'giris-dugme');b.type='submit';f.append(...ic,b);f.onsubmit=async e=>{e.preventDefault();b.disabled=true;de('');try{if(!adres)await ara();if(!adres)return;await is();}catch(h){de(h.message,true);}finally{b.disabled=false;}};return f;};
  const girildi=r=>{if(r.yeniden){kart.replaceChildren(bas,el('p','Hesabının verisiyle yeniden açılıyor…','giris-mesaj'));return;}bitir(r);};
  let kim=d.kullanici||'';

  const giris=(ileti='')=>{
    const[ka,ku]=alan('Kullanıcı adı ya da e-posta','text','username'),[pa,pr]=alan('Parola','password','current-password'),[da,kod]=alan('Doğrulama kodu','text','one-time-code','6 hane ya da yedek kod',false);ku.value=kim;da.hidden=true;
    const f=kur('Giriş yap',async()=>{kim=ku.value.trim();const r=await api('yedek/baglan',{adres,username:kim,password:pr.value,code:kod.value});if(r.kod){da.hidden=false;kod.focus();return de(r.ileti);}pr.value='';girildi(r);},ka,pa,da);
    f.append(baglanti('Şifremi unuttum',()=>{kim=ku.value.trim();ciz(()=>sifre(false));}));ciz(()=>f,0);de(ileti);(kim?pr:ku).focus();
  };
  const kayit=()=>{
    const[na,ad]=alan('Ad soyad','text','name'),[ea,ep]=alan('E-posta','email','email','İsteğe bağlı',false),[ka,ku]=alan('Kullanıcı adı','text','username','Küçük harf, rakam ve . _ - ; Türkçe harf yok'),[pa,p1]=alan('Parola','password','new-password','En az 15'),[ta,p2]=alan('Parola (tekrar)','password','new-password');p1.minLength=15;
    const onay=el('label','','giris-onay'),kutu=input('','checkbox'),yazi=el('span'),link=(t,k)=>{const a=el('a',t);a.href='/yasal.html#'+k;return a;};kutu.required=true;   // yasal.js bağlantıyı pencerede açar
    yazi.append(link('Kullanım koşullarını','kosullar'),document.createTextNode(' okudum, kabul ediyorum; '),link('KVKK aydınlatma metnini','kvkk'),document.createTextNode(' okudum.'));onay.append(kutu,yazi);
    const f=kur('Hesap aç',async()=>{if(p1.value!==p2.value)throw Error('Parolalar aynı değil.');kim=ku.value.trim();const r=await api('yedek/kayit',{adres,username:kim,name:ad.value.trim(),email:ep.value.trim()||null,password:p1.value,consent:YASAL()?.surum||d.legal});p1.value=p2.value='';girildi(r);},na,ea,ka,pa,ta,onay);
    f.className='giris-iki';ciz(()=>f,1);ad.focus();
  };
  // Şifremi unuttum: istek yöneticiye gider, onun verdiği kodla yeni şifre konur
  const sifre=kodla=>{
    const[ka,ku]=alan('Kullanıcı adı ya da e-posta','text','username'),[oa,kod]=alan('Kod','text','one-time-code'),[ya,y1]=alan('Yeni şifre','password','new-password','En az 15 karakter'),[ta,y2]=alan('Yeni şifre (tekrar)','password','new-password');ku.value=kim;kod.placeholder='XXXX-XXXX';y1.minLength=15;
    const f=kur(kodla?'Şifreyi değiştir':'İstek gönder',async()=>{kim=ku.value.trim();
      if(!kodla){await api('yedek/sifre-unuttum',{adres,username:kim});return de('Bu adla bir hesap varsa isteğin yöneticiye gitti; sana 8 haneli bir kod verecek. Kod gelmezse yazdığın adı denetle.');}
      if(y1.value!==y2.value)throw Error('Şifreler aynı değil.');await api('yedek/sifre-yenile',{adres,username:kim,code:kod.value,password:y1.value});giris('Şifren değişti. Yeni şifrenle gir.');
    },el('p',kodla?'Yöneticinin verdiği kodu ve yeni şifreni yaz. Kod 30 dakika geçerlidir.':'Kullanıcı adını ya da e-postanı yaz. Yöneticin sana 30 dakika geçerli bir kod verecek.','giris-not'),ka,...(kodla?[oa,ya,ta]:[]));
    f.append(baglanti(kodla?'Kodum yok':'Kodum var',()=>{kim=ku.value.trim();ciz(()=>sifre(!kodla));}),baglanti('Geri',()=>giris()));return f;
  };

  // Sunucu kendiliğinden bulunur; bulunamazsa nedeni ve yapılacağı yazar
  const durum=el('div','','giris-sunucu'),elle=el('details','','giris-elle'),adresKutusu=input(adres,'text','https://ad.ağ.ts.net:49754');durum.setAttribute('role','status');adresKutusu.spellcheck=false;adresKutusu.setAttribute('aria-label','Sunucu adresi');
  elle.append(el('summary','Sunucu adresi'),adresKutusu,el('p','Boş bırak: sunucu kendiliğinden bulunur.','giris-not'));adresKutusu.onchange=()=>ara();
  const ara=async()=>{
    durum.className='giris-sunucu';durum.replaceChildren(el('span','Sunucu aranıyor…'));let r;
    try{r=await api('giris/ara',{adres:adresKutusu.value.trim()});}catch(e){durum.classList.add('err');durum.replaceChildren(el('span',e.message));adres='';return;}
    adres=r.durum==='hazir'?r.adres:'';if(adres){durum.replaceChildren();return;}
    const[yazi,indir]=NEDEN[r.durum]||NEDEN.ulasilamadi,s=[el('span',yazi)];
    if(indir){const a=el('a','Tailscale’i indir');a.href='https://tailscale.com/download';a.target='_blank';a.rel='noreferrer';s.push(a);}
    durum.classList.add('err');durum.replaceChildren(...s,baglanti('Yeniden dene',()=>ara()));
  };

  const sekme=el('div','','giris-sekme'),g1=el('button','Giriş yap'),g2=el('button','Hesap aç');sekme.setAttribute('role','tablist');sekme.setAttribute('aria-label','Giriş ya da kayıt');for(const b of[g1,g2]){b.type='button';b.setAttribute('role','tab');}g1.onclick=()=>giris();g2.onclick=kayit;sekme.append(g1,g2);
  const ciz=(yap,hangi=-1)=>{de('');g1.setAttribute('aria-selected',String(hangi===0));g2.setAttribute('aria-selected',String(hangi===1));form.replaceChildren(yap());};
  const logo=el('img');logo.src='/icon.svg';logo.alt='';
  bas.append(dilDugme(),logo,el('h2',uzak?'Uzaktan bağlanmak için giriş yap':'Hoş geldin'),el('p',uzak?'Tablet ve telefon yalnız aynı hesapla bağlanır. Böylece başka kimse bilgisayarına giremez.':'Hesabınla gir ya da hesapsız devam et.'));
  const atla=el('button',acilis?'Atla, hesapsız devam et':'Geri','giris-atla');atla.type='button';atla.onclick=async()=>{if(acilis)await api('giris/atla',{}).catch(()=>{});bitir(null);};
  const yasal=el('p','','giris-not'),y=el('a','Gizlilik ve yasal');y.href='/yasal.html#kvkk';yasal.append(y);
  const bitir=r=>{sayfa.close();sayfa.remove();onceki?.focus?.();kapa(r);};
  kart.append(bas,sekme,form,mesaj,durum,elle,atla,yasal,versionLine());sayfa.append(Tanitim.kur(el('aside')),kart);document.body.append(sayfa);
  sayfa.addEventListener('cancel',e=>{e.preventDefault();if(!acilis)bitir(null);});   // açılışta Esc seçim sayılmaz
  sayfa.showModal();giris();ara();return bitti;
}
