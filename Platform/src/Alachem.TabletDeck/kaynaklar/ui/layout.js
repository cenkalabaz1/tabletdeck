// Pano yerleşimi: kartlar kullanıcının sırasıyla, sayfa sayfa ekrana sığdırılır; sayfa aşağı kaymaz, yana geçilir. DOM'suz; testi yerlesim.test.mjs.
// Genişlik 60 birimdir: 1-5 sütuna ve kullanıcının seçtiği ⅓ · ½ · ⅔ · tam boyutlara tam bölünür. Yükseklik ekranı dolduran eşit satırlardır.
export const GAP=12;
const UNITS=60,SIZE={third:20,half:30,wide:40,full:60},ROWS={s:1,m:1.5,l:2,xl:2.5},HEAD=56;   // HEAD: küçültülmüş kart, yalnız başlık
const AUTO={system:2,network:2,notes:2},TOUCH={music:1.5,fps:1.5,latency:1.5};   // içeriği uzun kartlar, kullanıcı boy seçmediyse; dokunmatikte düğmeler 44 px

function width(card,columns,W){
  if(!card.size||card.size==='auto')return UNITS/columns*(card.key==='favorites'?Math.min(2,columns):1);
  if(columns===1)return UNITS;
  return W<900?(SIZE[card.size]>UNITS/2?UNITS:UNITS/2):SIZE[card.size];
}
/** Kartları sırayla ilk boş yere koyar; sığmayan kart ve sonrası sonraki sayfaya geçer. */
function place(cards,columns,W,H){
  const pages=[];let page,sky;const open=()=>{page=[];sky=Array(UNITS).fill(0);pages.push(page);};open();
  for(const card of cards){
    const w=width(card,columns,W);let best=null;
    for(let turn=0;turn<2&&!best;turn++){
      for(const x of new Set([0,...page.map(c=>c.x+c.w)])){
        if(x+w>UNITS)continue;const y=Math.max(...sky.slice(x,x+w));
        if(y+card.h<=H&&(!best||y<best.y||y===best.y&&x<best.x))best={x,y};
      }
      if(!best)open();
    }
    page.push({...card,...best,w});sky.fill(best.y+card.h+GAP,best.x,best.x+w);
  }
  return pages;
}
const step=H=>(H+GAP)/Math.max(1,Math.floor((H+GAP)/(260+GAP))),tall=(H,rows)=>Math.floor(Math.min(H,rows*step(H)-GAP));
/** Kullanıcının seçebildiği yükseklikler, bu ekranda kaç piksel: [['s',294],…] */
export const heights=H=>Object.entries(ROWS).map(([k,r])=>[k,tall(H,r)]);
/** cards: [{key,size,height,collapsed}] · dönen: [[{key,left,top,width,height}]] (sayfa sayfa, piksel) */
export function layout(cards,{W,H,columns='auto',touch=false}){
  const most=Math.max(1,Math.min(5,Math.floor((W+GAP)/(320+GAP)))),count=columns==='auto'?most:Math.min(most,Number(columns)||1),least=columns==='auto'?Math.min(count,Math.ceil(W/700)):count;
  const list=cards.map(c=>({key:c.key,size:c.size,fixed:!!c.collapsed||!!ROWS[c.height],h:c.collapsed?HEAD:tall(H,ROWS[c.height]||AUTO[c.key]||touch&&TOUCH[c.key]||1)}));
  return place(list,count,W,H).filter(p=>p.length).map(page=>{
    // Az kartlı sayfada kartlar genişler: sayfaya hâlâ sığan en az sütun
    const own=page.map(c=>list.find(x=>x.key===c.key));
    for(let n=least;n<count;n++){const p=place(own,n,W,H);if(p.length===1){page=p[0];break;}}
    // Altı boş kalan kart sayfanın dibine kadar uzar
    for(const c of page)if(!c.fixed){const below=page.filter(o=>o.y>c.y&&o.x<c.x+c.w&&c.x<o.x+o.w).map(o=>o.y-GAP);c.h=Math.min(H,...below)-c.y;}
    const unit=(W+GAP)/UNITS;
    return page.map(c=>({key:c.key,left:Math.round(c.x*unit),top:c.y,width:Math.round(c.w*unit)-GAP,height:c.h}));
  });
}
