// İki cihaz aynı hesabı değiştirdiğinde: ortak kök (base), bu cihazdaki hâl (mine) ve hesaptaki yeni hâl (theirs) birleşir.
// Kural: burada değişmeyen her şeyde hesaptaki geçerlidir. Aynı alan iki yerde de değiştiyse son yazan (bu cihaz) kazanır;
// notta ise iki tarafın satırları da kalır. DOM'suz tutulur; testi tests/Alachem.TabletDeck.Testler/birlestir.test.mjs.
const plain=v=>v!==null&&typeof v==='object'&&!Array.isArray(v);
const sorted=(_,v)=>plain(v)?Object.fromEntries(Object.entries(v).sort(([a],[b])=>a<b?-1:1)):v;
const same=(a,b)=>JSON.stringify(a,sorted)===JSON.stringify(b,sorted);   // veritabanı (jsonb) anahtarların sırasını değiştirir
const byId=v=>Array.isArray(v)&&v.every(x=>plain(x)&&x.id!==undefined);

function records(base,mine,theirs){
  const old=new Map(base.map(x=>[x.id,x])),own=new Map(mine.map(x=>[x.id,x])),known=new Set(theirs.map(x=>x.id)),out=[];
  for(const x of theirs){const o=own.get(x.id),b=old.get(x.id);if(!o){if(!b)out.push(x);continue;}out.push(b&&same(o,b)?x:o);}   // burada silinen geri gelmez
  // Orada silinen kayıt yalnız burada değiştirildiyse kalır
  for(const x of mine)if(!known.has(x.id)&&(!old.has(x.id)||!same(x,old.get(x.id))))out.push(x);
  return out;
}
function note(base,mine,theirs){
  const seen=new Set([...base.split('\n'),...theirs.split('\n')]),extra=mine.split('\n').filter(x=>x.trim()&&!seen.has(x));
  return[theirs,...extra].filter(Boolean).join('\n').slice(0,12000);
}
function value(base,mine,theirs,key){
  if(same(mine,base)||same(mine,theirs))return theirs;
  if(same(theirs,base))return mine;
  if(key==='note'&&typeof mine==='string'&&typeof theirs==='string')return note(base||'',mine,theirs);
  if(key!=='focus'&&plain(mine)&&plain(theirs))return merge(plain(base)?base:{},mine,theirs);
  if(byId(mine)&&byId(theirs)&&(mine.length||theirs.length))return records(byId(base)?base:[],mine,theirs);
  return mine;
}
export function merge(base,mine,theirs){
  const out={...theirs};
  for(const key of new Set([...Object.keys(theirs),...Object.keys(mine)])){const v=value(base[key],mine[key],theirs[key],key);if(v===undefined)delete out[key];else out[key]=v;}
  if(Array.isArray(out.sessions))out.sessions=[...out.sessions].sort((a,b)=>b.start-a.start).slice(0,40);
  return structuredClone(out);
}
/** Karşılaştırılan ve kaydedilen hâl. Çalışan sayaçta kalan süre bitiş anından bulunur; yazılsaydı her cihaz hesabı 3 saniyede bir değiştirirdi. */
export function snapshot(personal){
  const focus={...personal.focus};if(focus.running)delete focus.remaining;
  return{...personal,focus};
}
