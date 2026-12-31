// Çalıştırma: node --test tests/Alachem.TabletDeck.Testler/yerlesim.test.mjs
import test from'node:test';import assert from'node:assert/strict';import{readFile}from'node:fs/promises';
const kaynak=await readFile(new URL('../../src/Alachem.TabletDeck/kaynaklar/ui/layout.js',import.meta.url),'utf8');
const{layout,GAP}=await import('data:text/javascript,'+encodeURIComponent(kaynak));
const ADLAR=['favorites','system','music','display','controller','keyboard','network','storage','fps','updates','focus','notes','sessions','latency','folders','routines','studio','monitor','mixer','vault','smoothness','alerts','energy'];
const EKRAN=[[1244,600],[1884,880],[1004,560],[748,816],[370,620]],BOY=[undefined,'auto','third','half','wide','full'],YUK=[undefined,'s','m','l','xl'];
const kart=(tohum=0)=>ADLAR.map((key,i)=>tohum?{key,size:BOY[(i*7+tohum)%6],height:YUK[(i*5+tohum)%5],collapsed:(i+tohum)%7===0}:{key});

test('her ekranda bütün kartlar bir kez, sırayla, sayfanın içinde ve üst üste binmeden',()=>{
  for(const[W,H]of EKRAN)for(const columns of['auto','1','2'])for(let t=0;t<12;t++){
    const s=layout(kart(t),{W,H,columns,touch:t%2===1});assert.deepEqual(s.flat().map(c=>c.key),ADLAR);
    for(const p of s)for(const c of p){
      assert.ok(c.left>=0&&c.top>=0&&c.left+c.width<=W+1&&c.top+c.height<=H,`${W}x${H} ${JSON.stringify(c)}`);
      for(const o of p)if(o!==c)assert.ok(c.left+c.width<=o.left||o.left+o.width<=c.left||c.top+c.height<=o.top||o.top+o.height<=c.top,`${W}x${H} ${c.key} / ${o.key}`);
    }
  }
});
test('kullanıcının genişliği ve yükseklik oranı korunur, boş kalan yer yalnız ölçüsüz karta gider',()=>{
  const[p]=layout([{key:'system',size:'wide',height:'m'},{key:'music',size:'third',height:'s'},{key:'fps',size:'third'}],{W:1244,H:600});
  assert.deepEqual(p.map(c=>c.height),[447,294,294]);assert.equal(p[0].width,Math.round(1256*2/3)-GAP);assert.equal(p[1].left,p[0].width+GAP);
});
test('küçültülmüş kart başlığı kadar kalır; tek sütun seçilince kartlar tam genişliktir',()=>{
  const s=layout([{key:'system',collapsed:true},{key:'music'}],{W:1244,H:600,columns:'1'});assert.equal(s[0][0].height,56);assert.ok(s.flat().every(c=>c.width===1244));
});
