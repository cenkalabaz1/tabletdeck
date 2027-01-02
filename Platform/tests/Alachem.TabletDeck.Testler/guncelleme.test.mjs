// Güncelleme ekranı (guncelleme.js): şerit ve düğme hâlleri, sürüm notu dosyası. Çalıştırma: node --test tests/Alachem.TabletDeck.Testler/guncelleme.test.mjs
import test from 'node:test';import assert from 'node:assert/strict';import { readFileSync } from 'node:fs';import { createHash } from 'node:crypto';
const oku = f => readFileSync(new URL('../../src/' + f, import.meta.url), 'utf8');
(0, eval)(oku('Alachem.TabletDeck/kaynaklar/ui/guncelleme.js'));
const { seritHali, dugmeHali } = globalThis.Guncelleme, d = { var: true, kurulu: '1.0.0', surum: '1.0.1', durum: 'hazir', yuzde: 0 };
test('şerit yalnız inerken, kurulurken ve hatada görünür; Sonra denen hata gizlenir', () => {
  assert.equal(seritHali({ var: false }, null, 'X').bicim, 'yok'); assert.equal(seritHali(d, null, 'X').bicim, 'yok');
  assert.deepEqual(seritHali({ ...d, durum: 'iniyor', yuzde: 7 }, null, 'X'), { bicim: 'surer', yazi: 'İndiriliyor, %7', yuzde: 7 });
  assert.equal(seritHali({ ...d, durum: 'kuruluyor' }, '1.0.1', 'X').bicim, 'surer');
  const h = { ...d, durum: 'hata', hata: 'neden' }; assert.equal(seritHali(h, null, 'X').yazi, 'Güncellenemedi: neden'); assert.equal(seritHali(h, '1.0.1', 'X').bicim, 'yok'); assert.equal(seritHali(h, '1.0.0', 'X').bicim, 'hata');
});
test('düğme: Sürüm, Güncel, Güncelleme', () => {
  assert.equal(dugmeHali({ var: false, kurulu: '1.0.0' }).yazi, 'Sürüm 1.0.0'); assert.equal(dugmeHali({ var: false, kurulu: '1.0.0', denetlendi: true }).yazi, 'Güncel');
  const y = dugmeHali(d); assert.deepEqual([y.yazi, y.ipucu, y.yeni, y.surer], ['Güncelleme', 'Yeni sürüm 1.0.1', true, false]);
  const i = dugmeHali({ ...d, durum: 'iniyor', yuzde: 5 }); assert.deepEqual([i.durum, i.yeni, i.surer], ['iniyor %5', false, true]);
});
test('dosya MissingBrick ve Alachemin ile aynı; değiştirdiysen üçüne kopyala, üç testte özeti yenile', () => assert.equal(createHash('sha256').update(oku('Alachem.TabletDeck/kaynaklar/ui/guncelleme.js').replaceAll('\r', '')).digest('hex'), '185ee67e70f4ead5ad3e79fdeb673123f37c45ce12c58ccf488a37e064d72436'));
test('surum-notu.json programın sürümüdür', () => {
  const n = JSON.parse(oku('Alachem.TabletDeck/kaynaklar/surum-notu.json')); assert.ok(oku('Alachem.TabletDeck/Alachem.TabletDeck.csproj').includes(`<Version>${n.surum}<`)); assert.match(n.tarih, /^\d{4}-\d\d-\d\d$/); assert.ok(n.notlar.length);
});
