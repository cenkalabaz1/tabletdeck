// Dil: arayüz Türkçe yazılır, İngilizce seçilince ekrana gelen yazılar sözlükten (en.js) çevrilir. Seçim bu cihazda durur, düğmeye basınca sayfa o dille yeniden açılır.
// Kullanıcının, oyunun, dosyanın adı çevrilmez: onları taşıyan öğe translate="no" taşır (core.js ham).
export const DIL=(()=>{try{return localStorage.getItem('dil')==='en'?'en':'tr';}catch{return 'tr';}})();
const ATLA='[translate=no],textarea,script,style',OZ=['aria-label','title','placeholder','alt'];
let sozluk=new Map(),kalip=[],parca=null;
// Tam yazı, sonra kalıplar ("{} ürün"), sonra " · " ve satır parçaları ayrı ayrı
export function cevir(s,dil=DIL){
 if(dil==='tr'||!s||!/\p{L}/u.test(s))return s;
 const [,b,m,a]=s.match(/^(\s*)([^]*?)(\s*)$/),y=bul(m);return y==null?s:b+y+a;
}
function bul(m){
 const t=sozluk.get(m);if(t!=null)return t;
 for(const [re,y] of kalip){const e=re.exec(m);if(e)return y.replace(/\{(\d)\}/g,(_,i)=>{const p=e[+i+1]??'';return bul(p)??p;});}
 if(m.includes(' · ')){let var_=false;const l=m.split(' · ').map(p=>{const y=bul(p.trim());if(y!=null)var_=true;return y??p;});if(var_)return l.join(' · ');}
 if(m.startsWith('· ')){const y=bul(m.slice(2));if(y!=null)return '· '+y;}
 // Birleştirilerek yazılan cümle: içindeki bilinen parçalar, uzunundan başlanarak çevrilir
 let var_=false;const y=m.replace(parca,x=>{var_=true;return sozluk.get(x);});return var_?y:null;
}
export function sozlukKur(l){
 sozluk=new Map();kalip=[];
 for(const [t,e] of l){
  if(!t.includes('{}')){sozluk.set(t,e);continue;}
  let n=0;const re=new RegExp('^'+t.split('{}').map(x=>x.replace(/[.*+?^${}()|[\]\\]/g,'\\$&')).join('([^]+?)')+'$','u');kalip.push([re,e.replace(/\{\}/g,()=>'{'+n+++'}'),t.replaceAll('{}','').length]);
 }
 const l2=[...sozluk.keys()].filter(x=>x.length>4&&/[\p{L}:,.)…]$/u.test(x)).sort((a,b)=>b.length-a.length).map(x=>x.replace(/[.*+?^${}()|[\]\\]/g,'\\$&'));
 parca=l2.length?new RegExp('(?:'+l2.map(x=>(/^[\p{L}\d]/u.test(x)?'(?<![\\p{L}\\d])':'')+x).join('|')+')(?!\\p{L})','gu'):/(?!)/g;
 kalip.sort((a,b)=>b[2]-a[2]); // önce en belirgin olan
}
function gez(d){
 if(d.nodeType===3){const p=d.parentElement;if(p&&!p.closest(ATLA)){const y=cevir(d.data);if(y!==d.data)d.data=y;}return;}
 if(d.nodeType!==1)return;oznitelik(d);
 for(const e of d.querySelectorAll('['+OZ.join('],[')+']'))oznitelik(e);
 const w=document.createTreeWalker(d,4);for(let n;n=w.nextNode();)gez(n);
}
function oznitelik(e){if(!e.closest('[translate=no]'))for(const a of OZ){const v=e.getAttribute(a);if(v){const y=cevir(v);if(y!==v)e.setAttribute(a,y);}}}
export async function dilYukle(){
 document.documentElement.lang=DIL;if(DIL==='tr')return;
 sozlukKur((await import('./en.js')).default);
 // Tarihler de seçilen dille yazılır; sayı ve tutar biçimi değişmez
 for(const k of ['toLocaleString','toLocaleDateString','toLocaleTimeString']){const f=Date.prototype[k];Date.prototype[k]=function(d,o){return f.call(this,'en-GB',o);};}
 new MutationObserver(l=>{for(const m of l)if(m.type==='childList')m.addedNodes.forEach(gez);else if(m.type==='characterData')gez(m.target);else oznitelik(m.target);}).observe(document.documentElement,{childList:true,subtree:true,characterData:true,attributes:true,attributeFilter:OZ});
 gez(document.body);
}
export function dilSec(d){try{localStorage.setItem('dil',d);}catch{}location.reload();}
