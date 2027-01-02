// /yasal.html: oturum gerektirmeyen "Gizlilik ve yasal" sayfası. #kvkk, #gizlilik, #kosullar, #lisans ile bölüm seçilir.
import { cevir, dilYukle } from '/ui/dil.js';
(() => {
  const Y = window.DECK_YASAL;
  const sekmeler = document.getElementById('yasalSekmeler'), metin = document.getElementById('yasalMetin');
  const goster = Y.ciz(sekmeler, metin, location.hash.slice(1) || Y.bolumler[0].id);
  sekmeler.addEventListener('ay-sekme', ev => history.replaceState(null, '', '#' + ev.detail));
  window.addEventListener('hashchange', () => goster(location.hash.slice(1)));
  document.title = `${Y.profil.ad} · Gizlilik ve yasal`;
  const alt = document.getElementById('yasalAlt');
  if (alt) alt.textContent = `© ${new Date().getFullYear()} ${Y.sirket.unvan} · Yasal metin sürümü ${Y.surum}`;
})();
dilYukle().then(() => { document.title = cevir(document.title); });
