// Çalıştırma: node --test tests/Alachem.TabletDeck.Testler/birlestir.test.mjs
import test from'node:test';import assert from'node:assert/strict';import{readFile}from'node:fs/promises';
// Proje kökünde package.json yok; modül .js uzantısıyla da ESM olarak okunsun
const kaynak=await readFile(new URL('../../src/Alachem.TabletDeck/kaynaklar/ui/merge.js',import.meta.url),'utf8');
const{merge,snapshot}=await import('data:text/javascript,'+encodeURIComponent(kaynak));

const kok=()=>({view:{theme:'dark',accent:'mint',order:['a','b','c'],sizes:{a:'half'},collapsed:[]},slots:['x'],note:'bir\niki',
  tasks:[{id:'1',text:'ekmek',done:false},{id:'2',text:'süt',done:false}],focus:{running:false,remaining:1500,duration:1500,end:null,completed:0},
  profiles:[],routines:[],sessions:[{id:'s1',start:10}],since:5});
const degis=f=>{const k=kok();f(k);return k;};

test('iki cihazın ayrı değişiklikleri birlikte kalır',()=>{
  const ben=degis(k=>{k.view.theme='light';k.view.sizes.b='full';k.tasks[0].done=true;k.tasks.push({id:'3',text:'benim',done:false});});
  const o=degis(k=>{k.view.accent='rose';k.view.sizes.c='third';k.slots=['x','y'];k.tasks.push({id:'4',text:'onun',done:false});k.note='bir\niki\nüç';});
  const s=merge(kok(),ben,o);
  assert.deepEqual(s.view,{theme:'light',accent:'rose',order:['a','b','c'],sizes:{a:'half',b:'full',c:'third'},collapsed:[]});
  assert.deepEqual(s.slots,['x','y']);assert.equal(s.note,'bir\niki\nüç');
  assert.deepEqual(s.tasks.map(t=>[t.id,t.done]),[['1',true],['2',false],['4',false],['3',false]]);
});
test('silinen kayıt geri gelmez, değiştirilmiş kayıt silinmez',()=>{
  const s=merge(kok(),degis(k=>{k.tasks.shift();k.sessions=[];}),degis(k=>{k.tasks[0].done=true;k.tasks.pop();}));
  assert.deepEqual(s.tasks,[]);assert.deepEqual(s.sessions,[]);
  const y=merge(kok(),degis(k=>{k.tasks[1].text='yulaf sütü';}),degis(k=>{k.tasks.pop();}));
  assert.deepEqual(y.tasks.map(t=>t.text),['ekmek','yulaf sütü']);
});
test('iki yerde değişen notta iki tarafın satırları kalır',()=>{
  assert.equal(merge(kok(),degis(k=>{k.note='bir\niki\nbenim';}),degis(k=>{k.note='bir\nonun';})).note,'bir\nonun\nbenim');
});
test('aynı alan iki yerde değişince son yazan kazanır, silinen boyut silinir',()=>{
  const s=merge(kok(),degis(k=>{k.view.order=['c','b','a'];delete k.view.sizes.a;}),degis(k=>{k.view.order=['b','a','c'];}));
  assert.deepEqual(s.view.order,['c','b','a']);assert.deepEqual(s.view.sizes,{});
});
test('burada değişiklik yoksa hesaptaki aynen alınır; veritabanının anahtar sırası değişiklik sayılmaz',()=>{
  const ters=v=>Array.isArray(v)?v.map(ters):v&&typeof v==='object'?Object.fromEntries(Object.entries(v).reverse().map(([a,b])=>[a,ters(b)])):v;
  const o=degis(k=>{k.view.theme='black';});assert.deepEqual(merge(kok(),kok(),ters(o)),o);
  const ben=degis(k=>{k.focus={...k.focus,duration:300};});assert.deepEqual(merge(kok(),ben,ters(kok())),ben);
});
test('çalışan sayaçta kalan süre yazılmaz, duran sayaçta yazılır',()=>{
  const k=kok();k.focus={running:true,remaining:900,duration:1500,end:99,completed:0};
  const a=JSON.stringify(snapshot(k));k.focus.remaining=880;assert.equal(JSON.stringify(snapshot(k)),a);assert.equal(k.focus.remaining,880);
  assert.ok(!('remaining'in snapshot(k).focus));assert.equal(snapshot(kok()).focus.remaining,1500);
});
