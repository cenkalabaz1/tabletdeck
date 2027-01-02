// Güncelleme ekranı: üst çubuktaki düğme, yenilikler penceresi ve ana sayfanın üstündeki şerit. Görünüşü BrickLab'ınkidir (pcguncelle.js, kullanıcı kararı).
// MissingBrick, TabletDeck ve Alachemin'de bayt bayt aynı dosyadır: biri değişirse üçü değişir; BrickLab'ın görünüşü değişirse burası da değişir.
// İndirme, imza ve kurulum programın işidir; burası gösterir ve kullanıcı isteyince başlatır. Kendi gölge ağacında durur: sayfanın stilleri karışmaz, yalnız renkler sayfadan gelir.
(() => {
'use strict';
const SONRA = 'guncelleme-sonra'; // Hatasına "Sonra" denen sürüm: pencere kapanana dek şerit çıkmaz, düğme durur
const STIL = `
:host{--k:var(--panel,var(--surface));--y:var(--text);--s:var(--muted);--c:color-mix(in srgb,var(--y) 11%,transparent);--u:var(--raised);--a:var(--accent);--ay:var(--ink,var(--accent-ink));--gv:var(--guncelleme-vurgu,var(--accent));--h:var(--red,var(--danger));
 display:block;font:400 15px/1.45 "Segoe UI Variable Text","Segoe UI",system-ui,sans-serif;letter-spacing:normal;color:var(--y)}
*{box-sizing:border-box}[hidden]{display:none!important}
button{display:inline-flex;align-items:center;justify-content:center;min-height:44px;padding:8px 14px;border:1px solid transparent;border-radius:12px;background:var(--u);color:var(--y);font:inherit;font-weight:600;cursor:pointer}
button:hover{background:color-mix(in srgb,var(--u) 82%,var(--y))}button:disabled{opacity:.5;cursor:default}
button.ana{background:var(--a);color:var(--ay)}button.ana:hover{background:color-mix(in srgb,var(--a) 92%,#000)}
button:focus-visible{outline:2px solid var(--gv);outline-offset:2px}
dialog{width:min(460px,100vw - 24px);max-height:92dvh;margin:auto;padding:0 18px;overflow-y:auto;border:1px solid var(--c);border-radius:18px;background:var(--k);color:var(--y);box-shadow:0 30px 150px #0008}
dialog::backdrop{background:#07090bc0;backdrop-filter:blur(5px)}
h2{position:sticky;top:0;display:flex;align-items:center;min-height:56px;margin:0 -18px 10px;padding:5px 18px;border-bottom:1px solid var(--c);background:var(--k);font:700 17px/1.3 "Segoe UI Variable Display","Segoe UI",system-ui,sans-serif;letter-spacing:-.02em}
.ic{display:grid;gap:10px}small{font-size:13px;color:var(--s)}ul{display:grid;gap:6px;margin:0;padding-left:20px}p{margin:0}
.alt{position:sticky;bottom:0;display:flex;gap:8px;margin:12px -18px 0;padding:12px 18px;border-top:1px solid var(--c);background:color-mix(in srgb,var(--u) 45%,var(--k))}.alt button{flex:1}
.serit{display:flex;flex-wrap:wrap;align-items:center;gap:8px;min-height:54px;margin-bottom:12px;padding:8px 8px 8px 14px;border:1px solid color-mix(in srgb,var(--s) 28%,var(--c));border-radius:16px;background:color-mix(in srgb,var(--gv) 11%,var(--k));font-size:15px}
.serit span{flex:1 1 12rem;min-width:0;font-weight:600;overflow-wrap:anywhere}.serit button{min-height:36px;padding:5px 12px;font-size:13px}.serit.hata span{color:var(--h)}
progress{flex:2 1 10rem;height:6px;appearance:none;border:0;border-radius:9px;overflow:hidden;background:var(--u)}progress::-webkit-progress-bar{background:var(--u)}progress::-webkit-progress-value{background:var(--a)}
@media(prefers-reduced-motion:no-preference){dialog[open]{animation:gel .18s ease-out}@keyframes gel{from{translate:0 16px;opacity:0}}}`;

// Şeridin hâli: {bicim:'yok|surer|hata', yazi, yuzde}. Yeni sürümü üstteki düğme söyler
function seritHali(d, sonra, ad) {
  if (!d?.var) return { bicim: 'yok', yazi: '' };
  if (d.durum === 'iniyor') return { bicim: 'surer', yazi: `İndiriliyor, %${d.yuzde || 0}`, yuzde: d.yuzde || 0 };
  if (d.durum === 'kuruluyor') return { bicim: 'surer', yazi: `Kuruluyor. ${ad} kapanıp yeniden açılacak.`, yuzde: 100 };
  if (d.durum === 'hata' && sonra !== d.surum) return { bicim: 'hata', yazi: `Güncellenemedi: ${d.hata || 'bilinmeyen neden'}` };
  return { bicim: 'yok', yazi: '' };
}
// Üst çubuktaki düğme: yeni sürüm varsa "Güncelleme", yoksa "Güncel"; denetlenmediyse sürüm yazar
function dugmeHali(d) {
  const s = `Sürüm ${d.kurulu}`, yazi = d.var ? 'Güncelleme' : d.denetlendi ? 'Güncel' : s, ipucu = d.var ? `Yeni sürüm ${d.surum}` : s, surer = d.var && (d.durum === 'iniyor' || d.durum === 'kuruluyor');
  return { yazi, ipucu, surer, yeni: !!d.var && !surer, durum: !d.var ? '' : d.durum === 'iniyor' ? `iniyor %${d.yuzde || 0}` : d.durum === 'kuruluyor' ? 'kuruluyor' : d.durum === 'hata' ? 'kurulamadı' : '' };
}

let a = null, son = null, kutu = null, seritKok = null, onceki = '', acik = null;
const sonraki = () => { try { return sessionStorage.getItem(SONRA); } catch { return null; } };
const sonrayaBirak = s => { try { s ? sessionStorage.setItem(SONRA, s) : sessionStorage.removeItem(SONRA); } catch { } };
const c = s => a.cevir ? a.cevir(s) : s;
const yap = (ad, sinif, yazi) => { const n = document.createElement(ad); if (sinif) n.className = sinif; if (yazi != null) n.textContent = yazi; return n; };
const dugme = (yazi, is, sinif) => { const b = yap('button', sinif, c(yazi)); b.type = 'button'; b.onclick = is; return b; };
let sayfaStili = null;
const stil = () => { if (!sayfaStili) { sayfaStili = new CSSStyleSheet(); sayfaStili.replaceSync(STIL); } return sayfaStili; }; // <style> değil: Alachemin'in sayfa güvenliği (CSP) onu engeller
function kok() { const e = document.createElement('div'), k = e.attachShadow({ mode: 'open' }); k.adoptedStyleSheets = [stil()]; return [e, k]; }

// Yeni sürüm yoksa kurulu sürümün notları görünür
async function ac() {
  if (acik || !son) return;
  const yeni = son.var, d = yeni ? son : await fetch('surum-notu.json').then(r => r.json()).catch(() => ({ surum: son.kurulu, notlar: [] }));
  if (acik) return;
  const p = acik = yap('dialog'), ic = yap('div', 'ic'), alt = yap('div', 'alt'), ul = yap('ul'), baslik = `${a.ad} ${d.surum}`;
  p.setAttribute('aria-label', baslik); ul.lang = 'tr'; ul.append(...d.notlar.map(x => yap('li', '', x)));
  if (d.tarih) ic.append(yap('small', '', new Date(d.tarih + 'T12:00:00').toLocaleDateString('tr-TR', { day: 'numeric', month: 'long', year: 'numeric' })));
  ic.append(ul); if (yeni) ic.append(yap('p', '', c(a.kurar === false ? 'Kurmak için programı kurulu olduğu bilgisayarda aç.' : `Güncellerken ${a.ad} kapanıp yeniden açılır. ${a.durur}`)));
  alt.append(dugme('Kapat', () => p.close()));
  if (yeni && a.kurar !== false && son.durum !== 'iniyor' && son.durum !== 'kuruluyor') alt.append(dugme('Güncelle', () => { p.close(); baslat(); }, 'ana'));
  p.append(yap('h2', '', baslik), ic, alt); p.onclose = () => { p.remove(); acik = null; };
  if (!kutu) { const [e, k] = kok(); kutu = k; document.body.append(e); }
  kutu.append(p); p.showModal();
}
async function baslat() {
  sonrayaBirak(null);
  try { await a.baslat(); } catch (e) { if (son?.var) goster({ ...son, durum: 'hata', hata: e.message }); }
}
function ciz() {
  const x = seritHali(son, sonraki(), a.ad); seritKok.host.hidden = x.bicim === 'yok';
  let e = seritKok.querySelector('.serit');
  if (x.bicim === 'surer' && onceki === 'surer') { e.querySelector('span').textContent = c(x.yazi); e.querySelector('progress').value = x.yuzde; return; } // düğmeler ve odak yerinde kalsın
  const imza = x.bicim === 'surer' ? 'surer' : x.bicim + x.yazi; if (imza === onceki) return; onceki = imza;
  e?.remove(); if (x.bicim === 'yok') return;
  const yazi = yap('span', '', c(x.yazi)); yazi.setAttribute('role', 'status'); e = yap('div', 'serit ' + x.bicim); e.append(yazi);
  if (x.bicim === 'surer') { const g = yap('progress'); g.max = 100; g.value = x.yuzde; g.setAttribute('aria-label', c('Güncelleme')); e.append(g); }
  else { e.append(dugme('Sonra', () => { sonrayaBirak(son.surum); ciz(); })); if (a.kurar !== false) e.append(dugme('Yeniden dene', baslat, 'ana')); }
  seritKok.append(e);
}
// d: {var, kurulu, denetlendi, surum, tarih, notlar, durum:'hazir|iniyor|kuruluyor|hata', yuzde, hata}
function goster(d) {
  son = d; const x = dugmeHali(d), b = a.dugme, [ad, durum] = [b.querySelector('b'), b.lastElementChild];
  b.hidden = false; b.classList.toggle('yeni', x.yeni); b.classList.toggle('suruyor', x.surer);
  ad.textContent = x.yazi; durum.textContent = x.durum; durum.hidden = !x.durum; b.title = x.ipucu; b.setAttribute('aria-label', `${x.yazi}. ${x.ipucu}`);
  ciz();
}
// ayar: {ad, durur: 'Ayarların durur.', dugme: üst çubuktaki düğme, once: şeridin üstünde duracağı öğe, baslat, kurar: false ise yalnız bilgi, cevir}
function kur(ayar) {
  a = ayar; const [e, k] = kok(); seritKok = k; e.hidden = true; a.once.before(e); a.dugme.addEventListener('click', ac);
}
globalThis.Guncelleme = { kur, goster, ac, baslat, seritHali, dugmeHali, get durum() { return son; } };
})();
