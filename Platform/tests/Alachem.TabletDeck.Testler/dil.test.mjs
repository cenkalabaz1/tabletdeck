// Çalıştırma: node --test tests/Alachem.TabletDeck.Testler/dil.test.mjs
import test from'node:test';import assert from'node:assert/strict';import{readFile}from'node:fs/promises';
// Proje kökünde package.json yok; modüller .js uzantısıyla da ESM olarak okunsun
const KOK=new URL('../../src/Alachem.TabletDeck/',import.meta.url),oku=f=>readFile(new URL(f,KOK),'utf8'),modul=async f=>import('data:text/javascript,'+encodeURIComponent(await oku('kaynaklar/ui/'+f)));
const D=await modul('dil.js'),en=(await modul('en.js')).default,c=x=>D.cevir(x,'en');D.sozlukKur(en);
const TR=/[çğıöşüÇĞİÖŞÜ]/;

test('Sözlükte çift, boş ve eksik {} yok; İngilizce tarafta Türkçe harf kalmaz',()=>{
  assert.equal(new Set(en.map(x=>x[0])).size,en.length);
  for(const[t,e]of en){assert.ok(t&&typeof e==='string'&&e.trim(),t);assert.equal((t.match(/\{\}/g)||[]).length,(e.match(/\{\}/g)||[]).length,t);assert.ok(!TR.test(e),t+' → '+e);}
});
test('Tam yazı, kalıp, birleşik cümle; Türkçede dokunulmaz',()=>{
  assert.equal(D.cevir('Ayarlar','tr'),'Ayarlar');assert.equal(c('Ayarlar'),'Settings');assert.equal(c(' Ayarlar '),' Settings ');
  assert.equal(c('3 dosya'),'3 files');assert.equal(c('FPS yukarı'),'FPS up');assert.equal(c('Pzt: oyun yok'),'Mon: no games');
  assert.equal(c('discord.exe: zaten kapanmış'),'discord.exe: already closed');assert.equal(c('GG yanıt vermedi: 500'),"GG didn't respond: 500");
  assert.equal(c('42'),'42');assert.equal(c('Cyberpunk 2077'),'Cyberpunk 2077');
});
// Kaynaktaki Türkçe harfli her yazının sözlükte karşılığı olur. Yeni yazı ekleyen en.js'e de ekler.
test('Ekran kaynaklarındaki Türkçe yazıların İngilizcesi var',async()=>{
  const ATLA=new Set(['Türkçe']),eksik=[];   // dil düğmesinin kendi adı
  for(const f of['app.js','mini.js','widget.js','yasal-sayfa.js','tanitim-veri.js','tanitim-ortak.js','index.html','mini.html','widget.html','yasal.html',...['account','baglan','core','giris','guncelleme','dialogs','onboarding','renderers','settings-page','traffic'].map(x=>'ui/'+x+'.js')]){
    const s=(await oku('kaynaklar/'+f)).replace(/^\s*\/\/.*$|(?<=[;{}] *)\/\/ .*$|\s{2,}\/\/ .*$|\/\*[^]*?\*\/|<!--[^]*?-->|<style[^]*?<\/style>/gm,'');
    const yazi=f.endsWith('.html')?[...s.matchAll(/>([^<>]+)</g),...s.matchAll(/(?:aria-label|title|placeholder|alt)="([^"]*)"/g)]:[...s.matchAll(/'((?:[^'\\\n]|\\.)*)'|"((?:[^"\\\n]|\\.)*)"/g)].map(m=>[0,m[1]??m[2]]);
    for(const m of yazi){const t=m[1].replace(/\\n/g,'\n').replace(/\\(.)/g,'$1').replace(/&amp;/g,'&').replace(/\s+/g,' ').replace(/^ ?· /,'').trim();
      // Birleştirilen cümlenin parçası (' sesini aç') sözlükte kalıbın içinde durur
      if(TR.test(t)&&!ATLA.has(t)&&TR.test(c(t))&&!en.some(([k])=>k.includes(t)))eksik.push(f+': '+t);}
  }
  assert.deepEqual(eksik,[]);
});
test('Sunucunun ekrana yolladığı hata iletilerinin İngilizcesi var',async()=>{
  const eksik=[];
  for(const f of['AgTrafik','Araclar','Cihazlar','Depolama','Guncelleme','Hava','HesapVerisi','Isik','Izleyici','Kasa','Katman','Kisayollar','Kurulum','Kutuphane','OyunModu','PcKontrol','Ses','SesStudyosu','SunucuBaglantisi','SunucuYedek','Uclar','UzakCihaz'])
    for(const m of(await oku(f+'.cs')).matchAll(/DeckHatasi\(\$?"((?:[^"\\]|\\.)*)"/g)){const t=m[1].replace(/\{[^{}]*\}/g,'7').replace(/\\(.)/g,'$1').trim();if(TR.test(t)&&[t,t+' 7','7 '+t].every(x=>TR.test(c(x))))eksik.push(f+': '+t);}
  assert.deepEqual(eksik,[]);
});
