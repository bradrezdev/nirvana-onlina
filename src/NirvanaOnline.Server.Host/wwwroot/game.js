"use strict";
const $ = (id) => document.getElementById(id);
const canvas = $("map");
const ctx = canvas.getContext("2d");
const tile = 34;
let world, state, token, busy = false, held = null;
const byType = new Map();
const terrain = new Map();
let backdrop, jinaAtlas;
const storeKey = "nirvana.local.profiles.v1";
function report(message) { $("status").textContent = message; }
function getProfiles() {
  try { return JSON.parse(localStorage.getItem(storeKey) ?? "[]"); } catch { return []; }
}
function saveProfile(name, key) {
  try { localStorage.setItem(storeKey, JSON.stringify([...getProfiles().filter(p => p.key !== key), { name, key }])); }
  catch { report("El navegador no permite guardar este perfil. Esta sesión sigue disponible."); }
}
function profileButtons() {
  $("profiles").replaceChildren();
  for (const profile of getProfiles()) {
    if (typeof profile?.key !== "string") continue;
    const button = document.createElement("button");
    button.textContent = "Retomar " + profile.name;
    button.onclick = () => enter(profile.key);
    $("profiles").append(button);
  }
}
async function api(path, data, key = token) {
  const headers = key ? { Authorization: "Bearer " + key } : {};
  if (data !== undefined) headers["Content-Type"] = "application/json";
  const response = await fetch("/api/" + path, {
    method: data === undefined ? "GET" : "POST", headers, cache: "no-store",
    body: data === undefined ? undefined : JSON.stringify(data), signal: AbortSignal.timeout(5000)
  });
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    throw Object.assign(new Error(body.error ?? "No se pudo completar la acción."), { status: response.status });
  }
  return response.json();
}
function apply(next) {
  state = next;
  const {self, players} = state;
  $("player").textContent = self.name;
  $("stats").textContent = "Nivel " + self.level + " · " + self.xp + " XP · " + self.health + "/" + self.maxHealth;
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
function draw() {
  if (!state) return;
  const colors = { ".": "#275044", s: "#685e43", "#": "#374747", "~": "#215468" };
  if (!backdrop) {
    backdrop=document.createElement("canvas");
    backdrop.width=canvas.width;backdrop.height=canvas.height;
    const layer=backdrop.getContext("2d");
    if (jinaAtlas) {
      const scale=Math.max(backdrop.width/jinaAtlas.width,backdrop.height/jinaAtlas.height);
      const w=jinaAtlas.width*scale,h=jinaAtlas.height*scale;
      layer.drawImage(jinaAtlas,(backdrop.width-w)/2,(backdrop.height-h)/2,w,h);
    }
    world.map.forEach((row,y) => Array.from(row).forEach((c,x) => {
      const a=x*tile, b=y*tile;
      if(jinaAtlas){
        if(c==="#"||c==="~"){
          layer.fillStyle=c==="#"?"#0c172066":"#10456766";
          layer.fillRect(a,b,tile,tile);
          layer.strokeStyle="#dde8d522";layer.strokeRect(a+.5,b+.5,tile,tile);
        }
        return;
      }
      layer.fillStyle=colors[c];layer.fillRect(a,b,tile,tile);
      if (terrain.has(c)) {layer.drawImage(terrain.get(c),a,b,tile,tile);return;}
      if ((x*7+y*3)%5===0) {layer.fillStyle="#ffffff10";layer.fillRect(a+4,b+10,2,6);layer.fillRect(a+8,b+14,2,5);}
      layer.strokeStyle="#08192331";layer.strokeRect(a+.5,b+.5,tile,tile);
      if(c==="#"){layer.fillStyle="#87948e60";layer.fillRect(a+6,b+8,tile-12,tile-15);}
      if(c==="~"){layer.fillStyle="#7bbed945";layer.fillRect(a+7,b+16,tile-14,2);}
    }));
  }
  ctx.drawImage(backdrop,0,0);
  const drawActor=(actor,name,color,mark,health,offset=0)=>{
    const x=(actor.x+.5)*tile+offset, y=(actor.y+.5)*tile;
    ctx.fillStyle="#121f25";ctx.beginPath();ctx.arc(x,y,13,0,Math.PI*2);ctx.fill();
    ctx.strokeStyle=color;ctx.lineWidth=3;ctx.stroke();
    ctx.textAlign="center";ctx.font="bold 14px system-ui";ctx.fillStyle=color;ctx.fillText(mark,x,y+5);
    ctx.font="bold 11px system-ui";ctx.lineWidth=3;ctx.strokeStyle="#182a2b";ctx.strokeText(name,x,y-16);
    ctx.fillStyle="#fff9de";ctx.fillText(name,x,y-16);ctx.lineWidth=1;
    if (health !== undefined) {ctx.fillStyle="#2b1622";ctx.fillRect(x-11,y+16,22,3);ctx.fillStyle=color;ctx.fillRect(x-11,y+16,22*health,3);}
  };
  const q=world.quest;
  drawActor(q.npc,q.npcName,"#ffe191",state.self.questState==="new"?"!":"?");
  for(const e of state.enemies)drawActor(e,byType.get(e.type).name,"#f79673","✦",e.health/e.maxHealth);
  const sharedTile = p => p.x === state.self.x && p.y === state.self.y;
  for(const p of state.players)drawActor(p,p.name,"#97b7fc","◆",undefined,sharedTile(p)?-9:0);
  drawActor(state.self,state.self.name,"#a6e8b8","●",state.self.health/state.self.maxHealth,state.players.some(sharedTile)?9:0);
}
async function enter(key, existing) {
  if (busy && !existing) return;
  busy = true;
  try {
    const next = existing ?? await api("state", undefined, key);
    token = key; sessionStorage.setItem("nirvana.active", key);
    $("welcome").hidden = true; $("game").hidden = false; apply(next); report("");
  } catch (err) { report(err.message); }
  finally { busy = false; }
}
async function action(kind, details={}) {
  if (!token || busy) return;
  busy = true;
  try {
    const reply = await api("actions", {kind, ...details});
    apply(reply.state); if (reply.message) report(reply.message);
    else if(kind==="move")report("");
  } catch (err) { if (err.status !== 429) report(err.message); }
  finally { busy = false; }
}
const directions = { up:[0,-1],left:[-1,0],down:[0,1],right:[1,0] };
const keys = { arrowup:"up", w:"up", arrowleft:"left",a:"left", arrowdown:"down",s:"down",arrowright:"right",d:"right" };
function move(dir) { const [dx,dy]=directions[dir]; void action("move",{dx,dy}); }
function attack(target) {
  if(!state)return;
  const adjacent=state.enemies.find(e=>Math.abs(e.x-state.self.x)+Math.abs(e.y-state.self.y)<=1);
  if(target??adjacent?.id)void action("attack",{target:target??adjacent.id});
  else report("Acércate a un enemigo para atacar.");
}
$("join").addEventListener("submit",async e=>{
  e.preventDefault();if(busy||!world)return;busy=true;
  try { const result=await api("characters",{name:$("name").value},null);saveProfile(result.state.self.name,result.token);await enter(result.token,result.state); }
  catch(err){ report(err.message); }
  finally{busy=false;}
});
$("leave").onclick=()=>{if(busy)return;token=null;state=null;held=null;sessionStorage.removeItem("nirvana.active");$("game").hidden=true;$("welcome").hidden=false;$("online").textContent="Juego local";profileButtons();report("");$("name").focus();};
$("attack").onclick=()=>attack();
$("quest").onclick=()=>void action("quest");
for(const b of document.querySelectorAll("[data-dir]")) b.onclick=()=>move(b.dataset.dir);
canvas.onclick=e=>{
  if(!state)return;const bounds=canvas.getBoundingClientRect();
  const x=Math.floor((e.clientX-bounds.left)*canvas.width/bounds.width/tile);
  const y=Math.floor((e.clientY-bounds.top)*canvas.height/bounds.height/tile);
  const target=state.enemies.find(p=>p.x===x&&p.y===y);
  if(target)attack(target.id);
  else if(world.quest.npc.x===x&&world.quest.npc.y===y)void action("quest");
};
window.addEventListener("keydown",e=>{
  if(!state||/^(INPUT|TEXTAREA|SELECT)$/.test(e.target?.tagName??""))return;
  const key=e.key.toLowerCase();const dir=keys[key];
  if(dir){e.preventDefault();if(held!==dir){held=dir;move(dir);}}
  else if((key===" "&&e.target?.tagName!=="BUTTON")||key==="e"){e.preventDefault();if(!e.repeat){if(key===" ")attack();else void action("quest");}}
});
window.addEventListener("keyup",e=>{if(keys[e.key.toLowerCase()]===held)held=null;});
window.addEventListener("blur",()=>held=null);
setInterval(()=>{if(held&&state)move(held);},140);
setInterval(async()=>{
  if(!token||busy)return;busy=true;
  try{apply(await api("state"));}
  catch(err){report(err.message);}
  finally{busy=false;}
},600);
(async()=>{
  try{
    world=await api("world");
    world.enemyTypes.forEach(t=>byType.set(t.id,t));
    $("zone").textContent=world.name;canvas.width=world.map[0].length*tile;canvas.height=world.map.length*tile;
    profileButtons();
    void (async()=>{
      const jina=await NirvanaTerrain.loadJina();
      if(jina.atlas){
        jinaAtlas=jina.atlas;
        $("terrain-note").textContent="Terreno original de Jina1st · Las casillas sombreadas siguen las colisiones de Nirvana.";
      }else{
        const {images,errors}=await NirvanaTerrain.load();
        for(const [key,value] of images)terrain.set(key,value);
        const status=images.size?"Texturas locales: "+images.size+"/4.":"Terreno provisional: sin texturas locales.";
        $("terrain-note").textContent=status+(jina.error?" "+jina.error:"")+
          (errors.length?" No se pudo abrir: "+errors.join(", ")+".":"");
      }
      backdrop=null;draw();
    })();
    const active=sessionStorage.getItem("nirvana.active");
    if(active)await enter(active);
  }catch(err){report("No se pudo abrir el mundo local: "+err.message);}
})();