"use strict";
const $ = (id) => document.getElementById(id);
const canvas = $("map");
const ctx = canvas.getContext("2d");
const tile = 32;
const compact = matchMedia("(max-width: 620px)");
const avatar = $("avatar").getContext("2d");
const camera = {x:0,y:0};
const positions = new Map();
const statLabels = {health:"Salud",strength:"Fuerza",agility:"Agilidad",intellect:"Intelecto"};
let catalog, revision = 0, activePoll = false, hosted = false, accountProfiles = [];
const attributeRows = new Map();
let selectedEnemy = null, configuredTechniques = "";
let frame = 0;
let world, state, token, busy = false, held = null;
const byType = new Map();
const terrain = new Map();
let backdrop, jinaAtlas;
const storeKey = "nirvana.local.profiles.v1";
function report(message) {
  $("status").textContent = message;
  $("status").classList.toggle("active", Boolean(message && token));
}
function getProfiles() {
  if(hosted)return accountProfiles;
  try { return JSON.parse(localStorage.getItem(storeKey) ?? "[]"); } catch { return []; }
}
function saveProfile(name, key) {
  if(hosted){accountProfiles=[...accountProfiles.filter(p=>p.key!==key),{name,key}];return;}
  try { localStorage.setItem(storeKey, JSON.stringify([...getProfiles().filter(p => p.key !== key), { name, key }])); }
  catch { report("El navegador no permite guardar este perfil. Esta sesión sigue disponible."); }
}
function profileButtons() {
  $("profiles").replaceChildren();
  $("saved").hidden = true;
  for (const profile of getProfiles()) {
    if (typeof profile?.key !== "string") continue;
    const button = document.createElement("button");
    button.textContent = "Retomar " + profile.name;
    button.onclick = () => enter(profile.key);
    $("profiles").append(button);
    $("saved").hidden = false;
  }
}
async function api(path, data, key = token) {
  const headers = key ? { Authorization: "Bearer " + key } : {};
  if (data !== undefined) headers["Content-Type"] = "application/json";
  const response = await fetch("/api/" + path, {
    method: data === undefined ? "GET" : "POST", headers, cache: "no-store", credentials: "same-origin",
    body: data === undefined ? undefined : JSON.stringify(data), signal: AbortSignal.timeout(5000)
  });
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    throw Object.assign(new Error(body.error ?? "No se pudo completar la acción."), { status: response.status });
  }
  return response.json();
}
function showLogin(message="") {
  token=null;state=null;held=null;selectedEnemy=null;revision++;positions.clear();accountProfiles=[];
  $("welcome").hidden=true;$("game").hidden=true;$("sign-out").hidden=true;
  $("account").hidden=false;$("online").textContent="En línea";
  report(message);
}
async function readAccount() {
  try{
    accountProfiles=await api("account/characters",undefined,null);
    $("account").hidden=true;$("welcome").hidden=false;$("sign-out").hidden=false;
    $("online").textContent="En línea";
    profileButtons();
    const active=sessionStorage.getItem("nirvana.active");
    if(active&&accountProfiles.some(profile=>profile.key===active))await enter(active,undefined,true);
  }catch(err){
    showLogin(err.status===401?"":err.message);
  }
}
$("auth-form").addEventListener("submit",async e=>{
  e.preventDefault();if(busy||!hosted)return;
  busy=true;
  const input=new FormData(e.currentTarget);
  try {
    const result=await api("account/"+(e.submitter?.value==="signup"?"signup":"login"),{
      email:input.get("email"),password:input.get("password")
    },null);
    e.target.elements.password.value="";
    if(result.authenticated){report("");await readAccount();}
    else report(result.message);
  }catch(err){report(err.message);}
  finally{busy=false;}
});
$("sign-out").onclick=async()=>{
  if(!hosted||busy)return;
  busy=true;revision++;
  try{
    await api("account/logout",{},null);
    sessionStorage.removeItem("nirvana.active");showLogin("Cerraste sesión.");
  }catch(err){report(err.message);}
  finally{busy=false;}
};
function showFailure(err){
  if(hosted && err.status===401){showLogin("Tu sesión terminó. Vuelve a iniciar sesión.");return;}
  report(err.message);
}
function apply(next) {
  state = next;
  const {self, players} = state;
  for (const actor of [self,...players]) {
    const was = positions.get(actor.id);
    const changed = was && (was.x !== actor.x || was.y !== actor.y);
    positions.set(actor.id,{x:actor.x,y:actor.y,moved:changed?performance.now():was?.moved??0,
      facing:changed && actor.x!==was.x?Math.sign(actor.x-was.x):was?.facing??1});
  }
  for(const id of positions.keys()) if(id!==self.id&&!players.some(p=>p.id===id)) positions.delete(id);
  const vocation = catalog.vocations.find(item=>item.id===self.vocation);
  const t = catalog.techniques.find(item=>item.id===self.technique);
  const loadout = self.vocation+":"+self.tradition;
  if(configuredTechniques!==loadout){
    techniqueOptions("train-technique",self,self.technique);
    configuredTechniques=loadout;
  }
  $("train-technique").value=self.technique;
  const skillTime=Math.ceil(self.techniqueReadyInMs/1000);
  $("weapon-skill").textContent=t.name + (skillTime?" · "+skillTime+" s":"");
  $("weapon-skill").title=t.description;
  $("weapon-skill").disabled=skillTime>0 || self.tp<t.cost;
  $("technique-description").textContent=t.name+" · "+t.cost+" TP. "+t.description;
  $("tp").max=self.tpMax;$("tp").value=self.tp;
  $("tp").previousElementSibling.textContent="TP "+self.tp+"/"+self.tpMax;
  const statuses=self.effects.map(effect=>{
    const name=catalog.techniques.find(t=>t.id===effect.id)?.name??effect.id;
    return name+" "+Math.ceil(effect.remainingMs/1000)+" s";
  });
  $("active-effects").textContent=statuses.join(" · ");
  $("active-effects").hidden=statuses.length===0;
  if(selectedEnemy&&!state.enemies.some(enemy=>enemy.id===selectedEnemy))selectedEnemy=null;
  $("equipped").value = self.weapon; $("block").checked = self.shield;
  $("train-vocation").value = self.vocation; $("training").hidden = !self.canTrain;
  $("points").textContent = self.points + (self.points===1?" punto disponible":" puntos disponibles");
  const cooldown = Math.ceil(self.skillReadyInMs/1000);
  $("skill").textContent = vocation.skill + (cooldown?" · "+cooldown+" s":"");
  $("skill").title = vocation.description; $("skill").disabled = cooldown>0;
  $("combat-stats").textContent = "Daño "+self.attackPower+" · Evasión "+self.evasion+"% · Alcance "+self.range+" · Acierto "+self.parameters.accuracy+"%";
  for(const [id,{value,button}] of attributeRows){
    value.textContent = self.attributes[id];
    button.disabled = self.points<=0 || self.attributes[id]>=catalog.statCap;
  }
  $("player").textContent = self.name;
  $("stats").textContent = vocation.name+" · Nivel "+self.level+" · "+self.xp+" XP";
  $("health").previousElementSibling.textContent = "Salud "+self.health+"/"+self.maxHealth;
  $("health").max = self.maxHealth; $("health").value = self.health;
  $("online").textContent = 1 + players.length + " en el valle";
  $("questName").textContent = world.quest.name;
  $("objective").textContent = self.questState === "new" ? "Habla con " + world.quest.npcName + "."
    : self.questState === "done" ? "Misión completada."
    : self.questKills >= world.quest.required ? "Vuelve con " + world.quest.npcName + " por tu recompensa."
    : "Derrota a " + byType.get(world.quest.target).name + " (" + self.questKills + "/" + world.quest.required + ").";
  const items = Object.entries(self.inventory);
  $("bag").replaceChildren(...(items.length ? items.map(([name, total]) => name + " × " + total) : ["Vacía"]).map(t => {
    const li = document.createElement("li"); li.textContent = t; return li;
  }));
  draw();
}
function resizeScene() {
  if(!world)return;
  canvas.width=Math.min(world.map[0].length,compact.matches?10:23)*tile;
  canvas.height=Math.min(world.map.length,compact.matches?9:15)*tile;
  draw();
}
function draw() {
  if (!state) return;
  const wide=world.map[0].length*tile, high=world.map.length*tile;
  if (!backdrop) {
    backdrop=document.createElement("canvas");
    backdrop.width=wide;backdrop.height=high;
    const layer=backdrop.getContext("2d");
    layer.imageSmoothingEnabled=false;
    if(jinaAtlas){
      const factor=Math.max(wide/jinaAtlas.width,high/jinaAtlas.height);
      const w=jinaAtlas.width*factor,h=jinaAtlas.height*factor;
      layer.drawImage(jinaAtlas,(wide-w)/2,(high-h)/2,w,h);
    }
    const lookup=(x,y)=>world.map[y]?.[x];
    world.map.forEach((row,y) => Array.from(row).forEach((kind,x) => {
      if(jinaAtlas){
        if(kind==="#"||kind==="~"){
          layer.fillStyle=kind==="#"?"#0c172066":"#10456766";layer.fillRect(x*tile,y*tile,tile,tile);
        }
      }else if(terrain.has(kind)){
        layer.drawImage(terrain.get(kind),x*tile,y*tile,tile,tile);
      }else{
        layer.save();layer.scale(tile/16,tile/16);
        NirvanaPixel.floor(layer,kind,x,y,{n:lookup(x,y-1),s:lookup(x,y+1),e:lookup(x+1,y),w:lookup(x-1,y)});
        layer.restore();
      }
    }));
  }
  camera.x=Math.max(0,Math.min(wide-canvas.width,Math.round((state.self.x+.5)*tile-canvas.width/2)));
  camera.y=Math.max(0,Math.min(high-canvas.height,Math.round((state.self.y+.5)*tile-canvas.height/2)));
  ctx.imageSmoothingEnabled=false;
  ctx.drawImage(backdrop,camera.x,camera.y,canvas.width,canvas.height,0,0,canvas.width,canvas.height);
  const q=world.quest;
  const actors=[
    {actor:{...q.npc,vocation:"curador",appearance:{height:2,hair:3,skin:3},weapon:"baston"},
      name:q.npcName,color:"#ffe191",mark:state.self.questState==="new"?"!":""},
    ...state.enemies.map(actor=>({actor,name:byType.get(actor.type).name,color:"#f79673",enemy:true,health:actor.health/actor.maxHealth})),
    ...state.players.map(actor=>({actor,name:actor.name,color:"#a6cef3"})),
    {actor:state.self,name:state.self.name,color:"#bde9a3",self:true,health:state.self.health/state.self.maxHealth}
  ];
  const occupied=new Map();
  for(const a of actors){
    const key=[a.actor.x,a.actor.y].join(":");
    if(!occupied.has(key))occupied.set(key,[]);
    const stack=occupied.get(key);stack.push(a);a.stack=stack;
  }
  actors.sort((a,b)=>a.actor.y-b.actor.y||Number(!!a.self)-Number(!!b.self));
  for(const {actor,name,color,mark,enemy,health,self,stack} of actors){
    const i=stack.findIndex(a=>a.actor===actor);
    const x=actor.x*tile-camera.x+(stack.length>1?(self?8:(i%3-1)*8):0);
    const y=actor.y*tile-camera.y;
    if(x< -tile||x>canvas.width||y< -tile||y>canvas.height)continue;
    ctx.save();ctx.translate(x,y-2);ctx.scale(tile/16,tile/16);
    if(enemy) NirvanaPixel.creature(ctx,actor.type,frame);
    else{
      const pos=positions.get(actor.id);
      NirvanaPixel.person(ctx,{...actor,facing:pos?.facing},frame,!!pos?.moved&&performance.now()-pos.moved<240);
    }
    ctx.restore();
    const cx=x+tile/2;
    if(enemy&&actor.effects?.length){ctx.fillStyle="#ffdb9a";ctx.fillRect(cx-2,y-14,4,4);}
    if(enemy&&actor.id===selectedEnemy){ctx.strokeStyle="#eacf91";ctx.strokeRect(x+.5,y-1.5,tile-1,tile-1);}
    ctx.textAlign="center";ctx.font="bold 10px system-ui";ctx.lineWidth=3;ctx.strokeStyle="#142126";
    ctx.strokeText(name,cx,y-4);ctx.fillStyle=color;ctx.fillText(name,cx,y-4);
    if(mark){ctx.strokeText(mark,cx,y-15);ctx.fillText(mark,cx,y-15);}
    if(health!==undefined){
      ctx.fillStyle="#16252c";ctx.fillRect(cx-10,y+tile-2,20,3);
      ctx.fillStyle=color;ctx.fillRect(cx-10,y+tile-2,Math.round(20*health),2);
    }
  }
}
function appearance() {
  return Object.fromEntries(["height","hair","skin"].map(key=>[key,Number($(key).value)]));
}
function techniqueOptions(id,actor,initial){
  const groups=new Map(),el=$(id);
  for(const t of catalog.techniques){
    const available=t.affinity==="any" || (t.affinity==="mage"&&actor.vocation==="hechicero")
      || (t.affinity==="tank"&&actor.vocation==="tanque") || (t.affinity==="venom"&&actor.tradition!=="libre");
    if(!available)continue;
    if(!groups.has(t.category)){
      const group=document.createElement("optgroup");group.label=t.category;groups.set(t.category,group);
    }
    groups.get(t.category).append(new Option(t.name,t.id));
  }
  el.replaceChildren(...groups.values());
  el.value=[...el.options].some(option=>option.value===initial)?initial:"push";
}
function starterOptions(){
  techniqueOptions("starter-technique",{vocation:$("vocation").value,tradition:$("tradition").value},
    $("starter-technique").value||"push");
  starterNote();
}
function starterNote(){
  const t=catalog.techniques.find(t=>t.id===$("starter-technique").value);
  if(t)$("starter-technique-note").textContent=t.description+" "+t.cost+" TP.";
}
function avatarPreview(){
  if(!catalog)return;
  const vocation=catalog.vocations.find(item=>item.id===$("vocation").value);
  if(!vocation)return;
  avatar.clearRect(0,0,144,144);
  avatar.save();avatar.translate(16,16);avatar.scale(7,7);
  NirvanaPixel.person(avatar,{vocation:vocation.id,weapon:$("weapon").value,appearance:appearance(),shield:$("shield").checked,
    familiar:vocation.id==="invocador"?1:0},frame,false);
  avatar.restore();
  const preview=vocation.skill+" · "+vocation.description;
  if($("class-preview").textContent!==preview)$("class-preview").textContent=preview;
}
function options(id,items,initial){
  const el=$(id);
  el.replaceChildren(...items.map(item=>new Option(item.name,item.id)));
  el.value=initial;
}
function setup(){
  for(const id of ["vocation","train-vocation"])options(id,catalog.vocations,"peleador");
  for(const id of ["weapon","equipped"])options(id,catalog.weapons,"espada");
  options("tradition",catalog.traditions.map(id=>({id,name:id==="libre"?"Sin tradición":id[0].toUpperCase()+id.slice(1)})),"libre");
  $("vocation").addEventListener("change",starterOptions);
  $("tradition").addEventListener("change",starterOptions);
  $("starter-technique").addEventListener("change",starterNote);
  $("train-technique").onchange=()=>void action("technique",{target:$("train-technique").value});
  starterOptions();
  for(const [id,name] of Object.entries(statLabels)){
    const row=document.createElement("div"), label=document.createElement("span"), value=document.createElement("b"),
      button=document.createElement("button");
    label.append(name+" · ",value);button.textContent="+";button.type="button";
    button.setAttribute("aria-label","Aumentar "+name.toLowerCase());
    button.onclick=()=>void action("attribute",{target:id});
    row.append(label,button);$("attributes").append(row);attributeRows.set(id,{value,button});
  }
  $("equipped").onchange=()=>void action("equip",{target:$("equipped").value});
  $("block").onchange=()=>void action("equip",{target:"escudo"});
  $("train-vocation").onchange=()=>void action("vocation",{target:$("train-vocation").value});
  $("reset-stats").onclick=()=>void action("reset-attributes");
  $("join").addEventListener("change",avatarPreview);
  $("start").disabled=false;avatarPreview();
}
async function enter(key, existing, restoring=false) {
  if (busy && !existing && !restoring) return;
  busy = true;
  try {
    const next = existing ?? await api("state", undefined, key);
    token = key; revision++; sessionStorage.setItem("nirvana.active", key);
    $("welcome").hidden = true; $("game").hidden = false; apply(next); report("");
  } catch (err) { showFailure(err); }
  finally { busy = false; }
}
async function action(kind, details={}) {
  if (!token || busy) return;
  busy = true; revision++;
  try {
    const reply = await api("actions", {kind, ...details});
    apply(reply.state); if (reply.message) report(reply.message);
  } catch (err) { if (state) apply(state); if (err.status !== 429) showFailure(err); }
  finally { busy = false; }
}
const directions = { up:[0,-1],left:[-1,0],down:[0,1],right:[1,0] };
const keys = { arrowup:"up", w:"up", arrowleft:"left",a:"left", arrowdown:"down",s:"down",arrowright:"right",d:"right" };
function move(dir) { const [dx,dy]=directions[dir]; void action("move",{dx,dy}); }
function attack(target, useSkill=false) {
  if(!state)return;
  const self=state.self, kind=useSkill?"skill":"attack";
  const range=useSkill?catalog.vocations.find(v=>v.id===self.vocation).range : self.range;
  if(useSkill && (range===0 || self.vocation==="curador")){void action(kind);return;}
  const distance=e=>Math.abs(e.x-self.x)+Math.abs(e.y-self.y);
  const adjacent=state.enemies.filter(e=>distance(e)<=range).sort((a,b)=>distance(a)-distance(b))[0];
  if(target??adjacent?.id)void action(kind,{target:target??adjacent.id});
  else report("No hay enemigos a tu alcance.");
}
function useTechnique(){
  if(!state||$("weapon-skill").disabled)return;
  const t=catalog.techniques.find(t=>t.id===state.self.technique);
  if(t.target==="self"){void action("weapon-skill");return;}
  const self=state.self, distance=e=>Math.abs(e.x-self.x)+Math.abs(e.y-self.y);
  const enemy=state.enemies.find(e=>e.id===selectedEnemy) ??
    state.enemies.filter(e=>distance(e)<=t.reach).sort((a,b)=>distance(a)-distance(b))[0];
  if(enemy)void action("weapon-skill",{target:enemy.id});
  else report("No hay enemigos dentro del alcance de la técnica.");
}
$("join").addEventListener("submit",async e=>{
  e.preventDefault();if(busy||!world)return;busy=true;
  try { const result=await api("characters",{name:$("name").value,vocation:$("vocation").value,appearance:appearance(),weapon:$("weapon").value,shield:$("shield").checked,tradition:$("tradition").value,technique:$("starter-technique").value},null);saveProfile(result.state.self.name,result.token);await enter(result.token,result.state); }
  catch(err){ report(err.message); }
  finally{busy=false;}
});
$("leave").onclick=()=>{if(busy)return;token=null;state=null;held=null;selectedEnemy=null;positions.clear();revision++;sessionStorage.removeItem("nirvana.active");$("game").hidden=true;$("welcome").hidden=false;$("online").textContent=hosted?"En línea":"Juego local";profileButtons();report("");$("name").focus();};
$("attack").onclick=()=>attack();
$("skill").onclick=()=>attack(undefined,true);
$("weapon-skill").onclick=useTechnique;
$("quest").onclick=()=>void action("quest");
for(const b of document.querySelectorAll("[data-dir]")) b.onclick=()=>move(b.dataset.dir);
canvas.onclick=e=>{
  if(!state)return;const bounds=canvas.getBoundingClientRect();
  const x=Math.floor(((e.clientX-bounds.left-canvas.clientLeft)*canvas.width/canvas.clientWidth+camera.x)/tile);
  const y=Math.floor(((e.clientY-bounds.top-canvas.clientTop)*canvas.height/canvas.clientHeight+camera.y)/tile);
  const target=state.enemies.find(p=>p.x===x&&p.y===y);
  if(target){selectedEnemy=target.id;attack(target.id);}
  else if(world.quest.npc.x===x&&world.quest.npc.y===y)void action("quest");
};
window.addEventListener("keydown",e=>{
  if(!state||e.ctrlKey||e.metaKey||e.altKey||/^(INPUT|TEXTAREA|SELECT)$/.test(e.target?.tagName??""))return;
  const key=e.key.toLowerCase();const dir=keys[key];
  if(dir){e.preventDefault();if(held!==dir){held=dir;move(dir);}}
  else if((key===" "&&e.target?.tagName!=="BUTTON")||key==="e"||key==="q"||key==="r"){e.preventDefault();if(!e.repeat){if(key===" ")attack();else if(key==="q"&&!$("skill").disabled)attack(undefined,true);else if(key==="r")useTechnique();else if(key==="e")void action("quest");}}
});
window.addEventListener("keyup",e=>{if(keys[e.key.toLowerCase()]===held)held=null;});
window.addEventListener("blur",()=>held=null);
setInterval(()=>{if(held&&state)move(held);},140);
setInterval(async()=>{
  if(!token||busy||activePoll)return;
  const key=token, starting=revision;
  activePoll=true;
  try{
    const next=await api("state",undefined,key);
    if(!busy&&starting===revision&&key===token)apply(next);
  }catch(err){if(starting===revision&&key===token)showFailure(err);}
  finally{activePoll=false;}
},450);
setInterval(()=>{frame++;if(state)draw();else avatarPreview();},150);
compact.addEventListener("change",resizeScene);
(async()=>{
  try{
    let mode;
    [world,catalog,mode]=await Promise.all([api("world"),api("progression"),api("mode")]);
    hosted=mode.hosted;
    if(hosted && /(?:access_token|refresh_token|error_code)=/.test(location.hash))
      history.replaceState(null,"",location.pathname+location.search);
    world.enemyTypes.forEach(t=>byType.set(t.id,t));
    $("zone").textContent=world.name;resizeScene();
    setup();
    if(!hosted){$("welcome").hidden=false;$("online").textContent="Juego local";profileButtons();}
    // Keep the previously verified import opt-in: the original visual identity is pixel art.
    if(new URLSearchParams(location.search).get("terreno")==="local")void(async()=>{
      const jina=await NirvanaTerrain.loadJina();
      if(jina.atlas){
        jinaAtlas=jina.atlas;
        $("terrain-note").textContent="Terreno original de Jina1st";
      }else{
        const {images,errors}=await NirvanaTerrain.load();
        for(const [key,value] of images)terrain.set(key,value);
        $("terrain-note").textContent=(images.size?"Texturas locales: "+images.size+"/4.":"Pixel art original")+
          (jina.error?" "+jina.error:"")+(errors.length?" No se pudo abrir: "+errors.join(", ")+".":"");
      }
      backdrop=null;draw();
    })();
    if(hosted)await readAccount();
    else {
      const active=sessionStorage.getItem("nirvana.active");
      if(active)await enter(active);
    }
  }catch(err){report("No se pudo abrir el mundo local: "+err.message);}
})();
