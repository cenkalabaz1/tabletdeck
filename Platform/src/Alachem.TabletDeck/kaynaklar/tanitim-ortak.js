// Giriş ekranının yanındaki tanıtım ve ilk girişten sonraki adım adım tanıtım. Dört uygulamada ve Kontrol'de bayt bayt aynıdır (tanitim-ortak.css de).
// Metinler tanitim-veri.js'te, hareketli çizimler tanitim-1..4.svg'dedir (tools/tanitim/cizim.mjs üretir).
//   Tanitim.kur(aside): giriş ekranına kurar   Tanitim.ilk(hesap): bu cihazda yeni giren hesaba bir kez açar   Tanitim.ac(): yeniden izlet
(() => {
'use strict';
const NS = 'http://www.w3.org/2000/svg', ANAHTAR = 'tanitim-goren', GIRIS = 'tanitim-giris';
const yap = (ad, sinif, ...ic) => { const e = document.createElement(ad); if (sinif) e.className = sinif; e.append(...ic); return e; };
const resim = (sinif, src) => { const e = yap('img', sinif); e.src = src; e.alt = ''; return e; };
const simge = d => { const s = document.createElementNS(NS, 'svg'), p = document.createElementNS(NS, 'path'); s.setAttribute('viewBox', '0 0 24 24'); s.setAttribute('aria-hidden', 'true'); p.setAttribute('d', d); s.append(p); return s; };
const dugme = (sinif, yazi, is) => { const b = yap('button', sinif, yazi); b.type = 'button'; b.addEventListener('click', is); return b; };
const V = () => globalThis.TANITIM, cizim = n => resim('tcizim', `${V().kok}tanitim-${n}.svg`);
const marka = () => { const m = yap('div', 'tmarka', resim('', V().ikon), yap('div', '', yap('b', '', V().ad), yap('small', '', 'ALACHEM'))); m.translate = false; return m; };
const oku = (yer, a) => { try { return yer.getItem(a); } catch { return null; } };

function kur(kok) {
  try { sessionStorage.setItem(GIRIS, '1'); } catch { /* yalnız ilk girişteki tanıtım çıkmaz */ }
  const v = V(); kok.classList.add('tanitim'); kok.setAttribute('aria-label', 'Tanıtım');
  kok.replaceChildren(marka(), yap('div', 'tyazi', yap('h2', '', v.baslik), yap('p', '', v.yazi)), yap('div', 'tsahne', cizim(1)),
    yap('ul', 'tozellik', ...v.adim.map(a => yap('li', '', simge(a.simge), yap('span', '', yap('b', '', a.ad), yap('small', '', a.alt))))));
  return kok;
}
// Oturum açıkken uygulama her açıldığında çağrılır. Bu cihazda ilk kez giren hesaba bir kez çıkar.
// Giriş ekranından geçmeden açılan hesap (eski sürümde girmiş, sonra güncellemiş) sessizce "gördü" sayılır.
function ilk(hesap) {
  const k = '@' + hesap; let g; try { g = JSON.parse(oku(localStorage, ANAHTAR)) || []; } catch { g = []; }
  if (g.includes(k)) return null;
  try { localStorage.setItem(ANAHTAR, JSON.stringify([...g, k])); } catch { return null; } // yazılamıyorsa her açılışta çıkmasın
  return oku(sessionStorage, GIRIS) ? ac() : null;
}
function ac() {
  const adim = V().adim, d = yap('dialog', 'tgezi'), sahne = yap('div', 'tsahne'), metin = yap('div', 'tmetin'), sayi = yap('small', 'tsayi');
  const noktalar = yap('div', 'tnokta', ...adim.map(() => yap('i'))), geri = dugme('tgeri', 'Geri', () => git(n - 1)), ileri = dugme('tileri', 'Devam', () => n < adim.length - 1 ? git(n + 1) : d.close()), gec = dugme('tgec', 'Geç', () => d.close());
  let n = 0;
  function git(y) {
    if (y < 0 || y >= adim.length) return;
    const a = adim[y], son = y === adim.length - 1, baslik = yap('h2', '', a.baslik), ic = yap('div', y < n ? 'tic geriden' : 'tic', yap('span', 'tad', simge(a.simge), a.ad), baslik, yap('p', '', a.yazi), yap('ol', '', ...a.madde.map(m => yap('li', '', yap('span', '', m))))); n = y;
    baslik.tabIndex = -1; sahne.replaceChildren(cizim(n + 1)); metin.replaceChildren(ic); metin.scrollTop = 0;
    geri.hidden = !n; gec.hidden = son; ileri.textContent = son ? 'Başla' : 'Devam'; sayi.textContent = `${n + 1} / ${adim.length}`; [...noktalar.children].forEach((e, i) => e.classList.toggle('acik', i === n));
    if (d.open) baslik.focus({ preventScroll: true });
  }
  noktalar.setAttribute('aria-hidden', 'true'); sayi.setAttribute('role', 'status'); d.setAttribute('aria-label', `${V().ad} tanıtımı`);
  let x0 = null; d.addEventListener('touchstart', e => { x0 = e.touches.length === 1 ? e.touches[0].clientX : null; }, { passive: true });
  d.addEventListener('touchend', e => { const dx = x0 === null ? 0 : e.changedTouches[0].clientX - x0; if (Math.abs(dx) > 60) git(n + (dx < 0 ? 1 : -1)); x0 = null; }, { passive: true });
  d.addEventListener('keydown', e => { if (e.key === 'ArrowRight') git(n + 1); if (e.key === 'ArrowLeft') git(n - 1); });
  d.addEventListener('close', () => d.remove()); d.append(sahne, metin, yap('div', 'tayak', noktalar, sayi, gec, geri, ileri)); git(0); document.body.append(d); d.showModal(); ileri.focus(); return d;
}
globalThis.Tanitim = { kur, ac, ilk };
})();
