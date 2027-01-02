// Uzak cihazın (tablet, telefon) ilk bağlanması. Adresteki tek kullanımlık bilet hemen silinir, bilgisayara verilir; bilgisayarın ekranında onay beklenir.
// Onaydan sonra cihaz kendi anahtarını alır (deck-cihaz) ve bir daha sorulmaz. Bilgisayardan kaldırılan cihaz bu sayfaya döner.
import{el,dilDugme,CIHAZ,onPc}from'./core.js';
const bekle=ms=>new Promise(r=>setTimeout(r,ms));
async function sor(yol,govde){const r=await fetch('/api/'+yol,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(govde)}),v=await r.json();if(!r.ok)throw Error(v.error);return v;}

export async function baglantiKapisi(){
  if(onPc)return;
  const bilet=new URLSearchParams(location.hash.slice(1)).get('bilet');if(location.hash)history.replaceState(null,'','/');
  if(localStorage.getItem(CIHAZ))return;
  const sayfa=el('main','','bagla-sayfa'),kart=el('section','','giris-kart'),logo=el('img'),baslik=el('h1','Bu cihaz bağlı değil'),kod=el('strong','','bagla-kod'),yazi=el('p','Bilgisayarında TabletDeck’i aç, Ayarlar › Uzaktan erişim bölümündeki karekodu bu cihazla okut.');
  logo.src='/icon.svg';logo.alt='';yazi.setAttribute('role','status');kod.translate=false;kart.append(dilDugme(),logo,baslik,kod,yazi);sayfa.append(kart);document.body.replaceChildren(sayfa);
  if(bilet)try{
    baslik.textContent='Bağlanıyor';yazi.textContent='Bir dakika…';const i=await sor('bagla',{bilet});
    baslik.textContent='Bilgisayarında onayla';kod.textContent=i.kod.slice(0,3)+' '+i.kod.slice(3);yazi.textContent='Bilgisayarın ekranında aynı kodu görüyorsan “Bağlansın”a bas.';
    for(;;){
      await bekle(1500);let r;try{r=await sor('bagla/durum',{istek:i.istek});}catch{continue;}
      if(r.durum==='bekliyor')continue;
      if(r.durum==='tamam'){localStorage.setItem(CIHAZ,r.anahtar);location.reload();return new Promise(()=>{});}
      kod.textContent='';baslik.textContent=r.durum==='red'?'Bağlantı reddedildi':'Süre doldu';yazi.textContent=r.durum==='red'?'Bu cihaz bilgisayarda reddedildi.':'Bilgisayarda onay verilmedi. Karekodu yeniden okut.';break;
    }
  }catch(e){kod.textContent='';baslik.textContent='Bağlanamadı';yazi.textContent=e.message;}
  return new Promise(()=>{});   // bağlı olmayan cihazda panel açılmaz
}
