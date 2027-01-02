import{dilDugme,ham,THEMES,MODULES,appIcon,api,button,dialog,el,field,icon,input,notify,safe,select,state,widget}from'./core.js';

const steps=['Başlangıç','Görünüm','Favoriler','Modüller'];
const presets={
  Oyun:['requirements','favorites','system','music','fps','controller','sessions'],
  Günlük:['requirements','favorites','system','music','focus','notes','folders'],
  Sade:['requirements','favorites','music','notes'],
};
const favoriteLimit=20;
const delay=ms=>new Promise(resolve=>setTimeout(resolve,ms));

function action(label,fn,symbol='',style='secondary'){
  const control=button(label,'',symbol,style);
  control.onclick=safe(async()=>{
    control.disabled=true;
    try{await fn();}finally{control.disabled=false;}
  });
  return control;
}

export function showOnboarding(){
  const fresh=state.config.onboardingComplete===false;
  const {body,dialog:window}=dialog('TabletDeck kurulumu');
  window.classList.add('onboarding');
  if(fresh){
    window.querySelector('header button').hidden=true;
    // The generic dialog closes on backdrop clicks, so intercept them first.
    window.addEventListener('click',event=>{
      if(event.target===window)event.stopImmediatePropagation();
    },true);
    window.addEventListener('cancel',event=>event.preventDefault());
  }

  let step=0,searchTerm='',scanPending=false,scanError='',inspection=null;
  const draft={
    name:state.config.profileName||'',
    view:structuredClone(state.view),
    slots:[...(state.config.slots||[])],
    modules:Object.fromEntries(Object.keys(MODULES).map(key=>[key,state.config.modules?.[key]!==false])),
  };
  const progress=el('nav','','setup-progress');
  progress.setAttribute('aria-label','Kurulum adımları');
  const panel=el('section','','setup-panel');
  const footer=el('div','','setup-footer');
  body.append(progress,panel,footer);

  function preview(){
    const root=document.documentElement;
    const {theme,accent}=draft.view;
    root.dataset.theme=theme==='system'?(matchMedia('(prefers-color-scheme:light)').matches?'light':'dark'):theme;
    root.dataset.accent=accent;
  }
  window.addEventListener('close',()=>state.renderLayout(),{once:true});

  async function checkApps(refresh=false){
    if(scanPending)return;
    scanPending=true;
    scanError='';
    renderInspection();
    try{
      let snapshot=await api('setup');
      if(!snapshot.checking&&(refresh||!snapshot.checked)){
        const previous=snapshot.checked;
        snapshot=await api('setup',{action:'refresh'});
        for(let attempt=0;attempt<32&&window.open&&(snapshot.checking||snapshot.checked===previous);attempt++){
          await delay(250);
          snapshot=await api('setup');
        }
      }else{
        for(let attempt=0;attempt<32&&window.open&&snapshot.checking;attempt++){
          await delay(250);
          snapshot=await api('setup');
        }
      }
      state.setup=snapshot;
      if(!snapshot.checked||snapshot.checking)scanError='Kontrol henüz tamamlanmadı. Yeniden deneyebilirsin.';
    }catch(error){
      scanError=error.message;
    }finally{
      scanPending=false;
      renderInspection();
    }
  }

  function renderInspection(){
    if(!inspection||!window.open||step!==0)return;
    const apps=state.setup?.apps||[];
    const summary=el('div','','setup-check-summary');
    const title=el('div');
    title.append(el('h3','Uygulama kontrolü'));
    const installed=apps.filter(item=>item.installed).length;
    const message=scanPending?'Windows’taki uygulamalar kontrol ediliyor…':
      scanError||(!apps.length?'Kurulum bilgisi bekleniyor.':installed+' kurulu · '+(apps.length-installed)+' bulunamadı');
    const status=el('p',message,'hint');
    status.setAttribute('role','status');
    title.append(status);
    const retry=action('Yeniden kontrol et',()=>checkApps(true),'history','quiet');
    retry.disabled=scanPending;
    summary.append(title,retry);
    const results=el('div','','setup-check-list');
    for(const item of apps){
      const row=el('div','','setup-check-row'),copy=el('div');
      copy.append(el('strong',item.name),el('small',item.feature));
      const badge=el('span',item.installed?'Kurulu':'Bulunamadı','badge'+(item.installed?' live':''));
      row.append(copy,badge);
      if(!item.installed){
        row.append(action('İndirme sitesi',()=>api('setup',{action:'site',id:item.id}),'download','quiet'));
      }
      results.append(row);
    }
    inspection.replaceChildren(summary,results);
  }

  function welcome(){
    const intro=el('div','','setup-welcome'),logo=el('img','','setup-logo');
    logo.src='/icon.svg';logo.alt='';
    const copy=el('div');
    copy.append(el('h2','Hoş geldin'),el('p','Görünümü, favorilerini ve kullanacağın modülleri seç.','hint'));
    intro.append(logo,copy,dilDugme());
    inspection=el('section','','setup-inspection');
    panel.append(intro,inspection);
    renderInspection();
  }

  function appearance(){
    const name=input(draft.name,'text','Adın veya takma adın');
    name.maxLength=40;
    name.oninput=()=>draft.name=name.value;
    const columns=select([['auto','Otomatik'],['1','Tek sütun'],['2','İki sütun']],draft.view.columns);
    columns.onchange=()=>draft.view.columns=columns.value;
    const fields=el('div','','setup-fields');
    fields.append(field('Profil adı (isteğe bağlı)',name),field('Pano düzeni',columns));
    const gallery=el('div','','setup-themes');
    gallery.setAttribute('aria-label','Temalar');
    for(const [tone,accent,title,,background,ink] of THEMES){
      const choice=button(title,'','','setup-theme');
      choice.dataset.theme=tone;
      choice.dataset.accent=accent;
      const swatch=el('span','','setup-swatch');
      swatch.style.setProperty('--swatch-bg',background);
      swatch.style.setProperty('--swatch-ink',ink);
      choice.prepend(swatch);
      choice.onclick=()=>{
        draft.view.theme=tone;draft.view.accent=accent;
        preview();
        markSelection();
      };
      gallery.append(choice);
    }
    function markSelection(){
      for(const choice of gallery.children){
        choice.setAttribute('aria-pressed',String(choice.dataset.theme===draft.view.theme&&choice.dataset.accent===draft.view.accent));
      }
    }
    panel.append(el('h2','Görünüm'),fields,el('h3','Tema'),gallery);
    markSelection();preview();
  }

  function favorites(){
    const search=input(searchTerm,'search','Uygulama veya oyun ara');
    search.setAttribute('aria-label','Uygulama veya oyun ara');
    const count=el('span','','setup-count');
    count.setAttribute('aria-live','polite');
    const bar=el('div','','setup-favorite-bar'),list=el('div','','setup-favorites');
    const refresh=action('Listeyi yenile',async()=>{await state.loadLibrary();renderList();},'history','quiet');
    bar.append(search,count,refresh);
    panel.append(el('h2','Favoriler'),el('p','Panoya en fazla 20 uygulama veya oyun ekle.','hint'),bar,list);

    function updateSelection(){
      count.textContent=draft.slots.length+' / '+favoriteLimit;
      for(const check of list.querySelectorAll('input')){
        check.disabled=!check.checked&&draft.slots.length>=favoriteLimit;
      }
    }
    function renderList(){
      list.replaceChildren();
      const term=searchTerm.trim().toLocaleLowerCase('tr');
      const found=state.apps.filter(item=>item.name.toLocaleLowerCase('tr').includes(term)).slice(0,160);
      for(const item of found){
        const label=el('label','','setup-option'),check=input('','checkbox');
        check.checked=draft.slots.includes(item.id);
        check.onchange=()=>{
          draft.slots=check.checked?[...draft.slots,item.id]:draft.slots.filter(id=>id!==item.id);
          updateSelection();
        };
        label.append(appIcon(item),ham(el('span',item.name)),check);
        list.append(label);
      }
      if(!found.length)list.append(el('p','Uygulama bulunamadı.','hint'));
      updateSelection();
    }
    search.oninput=()=>{searchTerm=search.value;renderList();};
    renderList();
  }

  function modules(){
    panel.append(el('h2','Modüller'),el('p','Panoda görmek istediğin kartları seç.','hint'));
    const bar=el('div','','setup-presets'),list=el('div','','setup-modules');
    const checks=new Map();
    for(const [name,keys] of Object.entries(presets)){
      const choice=action(name,()=>{
        for(const [key,check] of checks){
          draft.modules[key]=keys.includes(key);
          check.checked=draft.modules[key];
        }
        syncPresets();
      },'','quiet');
      bar.append(choice);
    }
    for(const [key,[title,symbol]] of Object.entries(MODULES)){
      const label=el('label','','setup-option'),check=input('','checkbox');
      check.checked=draft.modules[key];
      check.onchange=()=>{draft.modules[key]=check.checked;syncPresets();};
      checks.set(key,check);
      label.append(icon(symbol),el('span',title),check);
      list.append(label);
    }
    function syncPresets(){
      Object.values(presets).forEach((keys,i)=>{
        const active=Object.keys(MODULES).every(key=>draft.modules[key]===keys.includes(key));
        bar.children[i].setAttribute('aria-pressed',String(active));
      });
    }
    panel.append(bar,list);
    syncPresets();
  }

  async function finish(){
    await widget('onboarding-complete',{
      name:draft.name,view:draft.view,slots:draft.slots,modules:draft.modules,
    });
    window.close();
    state.renderLayout();
    notify('TabletDeck hazır.');
    await state.loadLibrary();
    state.renderLayout();
  }

  function draw(focus=false){
    progress.replaceChildren();panel.replaceChildren();footer.replaceChildren();
    steps.forEach((label,index)=>{
      const item=el('span','','setup-step');
      item.append(el('b',String(index+1)),el('span',label));
      if(index===step)item.setAttribute('aria-current','step');
      progress.append(item);
    });
    [welcome,appearance,favorites,modules][step]();
    if(step>0)footer.append(action('Geri',()=>{step--;draw(true);},'previous','quiet'));
    footer.append(action(step===0?'Başla':step===3?'Kurulumu bitir':'Devam',async()=>{
      if(step===3)await finish();
      else{step++;draw(true);}
    },step===3?'check':'next','primary'));
    panel.scrollTop=0;
    if(focus){
      const heading=panel.querySelector('h2');
      heading.tabIndex=-1;
      heading.focus({preventScroll:true});
    }
  }

  draw();
  checkApps();
}
