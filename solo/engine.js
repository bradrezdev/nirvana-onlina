"use strict";
// Client-only world. The online adapter in game.js never trusts this storage or state.
globalThis.createNirvanaSolo = function createNirvanaSolo(world, catalog, storage, now = Date.now, rng = Math.random) {
  const saveKey = "nirvana.solo.characters.v1";
  const rules=world.rules, quest=world.quest, traditions=catalog.traditions;
  const weapons=new Map(catalog.weapons.map(w=>[w.id,w]));
  const vocations=new Map(catalog.vocations.map(v=>[v.id,v]));
  const techniques=new Map(catalog.techniques.map(t=>[t.id,t]));
  const types=new Map(world.enemyTypes.map(t=>[t.id,t]));
  const attrKeys=["health","strength","agility","intellect"];
  const zero=()=>({health:0,strength:0,agility:0,intellect:0});
  const clamp=(x,a,b)=>Math.max(a,Math.min(b,x));
  const percent=(x,p)=>Math.floor(x*p/100);
  const distance=(a,b)=>Math.abs(a.x-b.x)+Math.abs(a.y-b.y);
  const bonus=n=>n<=10?n:10+Math.floor((n-10)/2);
  const copy=structuredClone;
  const same=(a,b)=>a.x===b.x&&a.y===b.y;
  const walkable=(x,y)=>[".","s"].includes(world.map[y]?.[x]);
  const fail=(message,status=400)=>{throw Object.assign(new Error(message),{status});};
  const makeEnemy=spawn=>({...spawn,typeData:types.get(spawn.type),hp:types.get(spawn.type).health,
    tp:types.get(spawn.type).tp??24,fx:{},wake:0,aggro:false,nextMove:0,retaliate:0,recover:0,protect:0});
  const mapEnemies=()=>world.enemies.map(makeEnemy);
  let players={};
  try {
    const saved=JSON.parse(storage.getItem(saveKey)??"null");
    if(saved?.version===1&&saved.players&&typeof saved.players==="object")players=saved.players;
  }catch{}
  let key=null, enemies=mapEnemies(), memory={}, warning="";
  function save(){
    try{storage.setItem(saveKey,JSON.stringify({version:1,players}));warning="";}
    catch{warning="No se puede guardar aquí. Tu partida solo durará mientras esta pestaña siga abierta.";}
  }
  const power=(fx,id,t)=>fx?.[id]?.until>t?fx[id].power:0;
  const active=(fx,t)=>Object.entries(fx).filter(([,f])=>f.until>t).map(([id,f])=>({id,remainingMs:f.until-t}));
  const hard=(fx,t)=>power(fx,"stun",t)||power(fx,"sleep",t);
  const level=p=>Math.min(100,1+Math.floor(p.xp/rules.xpPerLevel));
  const hitPoints=p=>rules.startingHealth+(level(p)-1)*rules.levelHealth+p.attributes.health*3;
  const techniquePoints=p=>24+p.attributes.intellect*2+(level(p)-1)*2;
  const available=p=>Math.min(120,4+(level(p)-1)*2)-attrKeys.reduce((total,k)=>total+p.attributes[k],0);
  const allowed=(p,t)=>t.affinity==="any"||(t.affinity==="mage"&&p.vocation==="hechicero")
    ||(t.affinity==="tank"&&p.vocation==="tanque")||(t.affinity==="venom"&&traditions.includes(p.tradition)&&p.tradition!=="libre");
  const enemyHp=(e,t)=>Math.max(1,e.typeData.health-percent(e.typeData.health,power(e.fx,"max-hp",t)));

  function enter(id){
    if(!Object.hasOwn(players,id??""))fail("No encontré ese personaje en este navegador.",404);
    if(id!==key){key=id;enemies=mapEnemies();memory={fx:{},move:0,attack:0,skill:0,weapon:0,recover:now()+3000,protect:0};}
    return players[key];
  }
  function choose(map,id,fallback,label){const selected=map.get(id??fallback);if(!selected)fail("Elige "+label+" válido.");return selected;}
  function create(input){
    const name=input.name?.trim().normalize();
    if(!name||!/^[\p{L}\p{N}][\p{L}\p{N} _-]{1,19}$/u.test(name))fail("Usa un nombre de 2 a 20 caracteres.");
    if(Object.keys(players).length>=12)fail("Ya tienes 12 personajes en este navegador.",409);
    if(Object.values(players).some(p=>p.name.toLocaleLowerCase()===name.toLocaleLowerCase()))fail("Ya existe ese nombre.",409);
    const id=globalThis.crypto?.randomUUID?.()??"solo-"+now()+"-"+Math.floor(rng()*1e8);
    const appearance=input.appearance??{height:1,hair:0,skin:2};
    if(![[appearance.height,2],[appearance.hair,4],[appearance.skin,5]].every(([value,max])=>Number.isInteger(value)&&value>=0&&value<=max))
      fail("Elige una apariencia válida.");
    const p={id,name,...world.start,appearance:copy(appearance),vocation:choose(vocations,input.vocation,"peleador","una clase").id,
      weapon:choose(weapons,input.weapon,"espada","un arma").id,shield:!!input.shield,
      tradition:input.tradition??"libre",technique:choose(techniques,input.technique,"push","una técnica").id,
      health:rules.startingHealth,tp:24,xp:0,attributes:zero(),questKills:0,questState:"new",inventory:{},ward:0,familiar:0};
    if(!traditions.includes(p.tradition)||!allowed(p,techniques.get(p.technique)))fail("Esa técnica no pertenece a tu afinidad.",403);
    players[id]=p;enter(id);save();
    return {token:id,state:snapshot(p,now())};
  }
  function stats(p,t){
    const fx=memory.fx, a={...p.attributes}, weapon=weapons.get(p.weapon);
    const chakra=power(fx,"chakras",t);
    for(const id of attrKeys)a[id]+=chakra;
    const base=rules.attack+level(p)-1;
    return {...a, strength:a.strength, base, weapon, range:weapon.range+power(fx,"range",t),
      attack:Math.max(1,base+weapon.power+bonus(a[weapon.scaling])-(p.shield?1:0))+percent(base,power(fx,"attack",t)),
      criticalChance:Math.min(22,a.agility), accuracy:clamp(82+a.agility*2+power(fx,"hit",t)-power(fx,"blind",t),0,100),
      evasion:Math.min(45,Math.min(30,a.agility*2)+power(fx,"dodge",t)),
      physicalDefense:(p.shield?1+Math.floor(bonus(a.health)/5):0)+power(fx,"defense",t),
      magicResistance:Math.min(60,Math.floor(a.intellect/2)+power(fx,"magic-resist",t)),
      attackDelay:Math.max(100,rules.attackDelayMs+weapon.tempo+(p.shield?70:0)-percent(rules.attackDelayMs,power(fx,"attack-speed",t))),
      moveDelay:Math.max(80,rules.moveDelayMs-percent(rules.moveDelayMs,power(fx,"move-speed",t)))};
  }
  function snapshot(p,t){
    const m=stats(p,t);
    return copy({self:{...p,level:level(p),maxHealth:hitPoints(p),tpMax:techniquePoints(p),points:available(p),
      attackPower:m.attack,range:m.range,evasion:m.evasion,parameters:{accuracy:m.accuracy},canTrain:distance(p,quest.npc)<=1,
      effects:active(memory.fx,t),skillReadyInMs:Math.max(0,memory.skill-t),techniqueReadyInMs:Math.max(0,memory.weapon-t)},
      players:[],enemies:enemies.filter(e=>e.hp>0).map(e=>({id:e.id,type:e.type,x:e.x,y:e.y,health:e.hp,maxHealth:enemyHp(e,t),
        tp:e.tp,tpMax:e.typeData.tp??24,effects:active(e.fx,t)})),storageWarning:warning});
  }
  function gain(p,xp){const before=level(p);p.xp=Math.min(1e6,p.xp+xp);if(level(p)>before){p.health=hitPoints(p);p.tp=techniquePoints(p);}}
  function kill(p,e,t){
    e.hp=0;e.wake=t+rules.respawnSeconds*1000;e.fx={};
    const amount=e.typeData.xp+percent(e.typeData.xp,power(memory.fx,"xp",t));
    p.inventory[e.typeData.drop]=(p.inventory[e.typeData.drop]??0)+1;
    if(p.questState==="active"&&e.type===quest.target)p.questKills=Math.min(quest.required,p.questKills+1);
    gain(p,amount);save();return "+"+amount+" XP · "+e.typeData.drop+" obtenido";
  }
  function clearTile(tile,e,p){
    return walkable(tile.x,tile.y)&&!same(tile,quest.npc)&&!same(tile,p)&&!enemies.some(other=>other!==e&&other.hp>0&&same(tile,other));
  }
  function shift(e,p,toward){
    const dx=p.x-e.x,dy=p.y-e.y,k=toward?1:-1;
    const tile=Math.abs(dx)>=Math.abs(dy)&&dx?{x:e.x+Math.sign(dx)*k,y:e.y}:{x:e.x,y:e.y+Math.sign(dy)*k};
    if(clearTile(tile,e,p)){Object.assign(e,tile);return true;}
    return false;
  }
  function inRange(a,b,r){
    if(distance(a,b)>r)return false;
    let x=a.x,y=a.y,i=0,j=0;
    const dx=Math.abs(b.x-x),dy=Math.abs(b.y-y),sx=Math.sign(b.x-x),sy=Math.sign(b.y-y);
    while(i<dx||j<dy){
      const test=(1+2*i)*dy-(1+2*j)*dx;
      if(test===0){
        if(!walkable(x+sx,y)||!walkable(x,y+sy))return false;
        x+=sx;y+=sy;i++;j++;
      }else if(test<0){x+=sx;i++;}else{y+=sy;j++;}
      if(!walkable(x,y))return false;
    }
    return true;
  }
  function tick(p,t){
    for(let i=0;i<enemies.length;i++){
      let e=enemies[i];
      if(e.hp===0){if(e.wake<=t&&!same(p,world.enemies[i]))enemies[i]=makeEnemy(world.enemies[i]);continue;}
      for(const [id,f] of Object.entries(e.fx)){
        while(f.ticks>0&&t>=f.next&&e.hp>0){
          f.ticks--;f.next+=1000;
          if(id==="tp-drain")e.tp=Math.max(0,e.tp-Math.max(1,percent(e.typeData.tp??24,f.power)));
          else{
            e.hp-=Math.max(1,percent(e.typeData.health,f.power));
            if(e.hp<=0){kill(p,e,t);break;}
          }
        }
        if(e.hp<=0)break;
        if(!f.ticks&&f.until<=t)delete e.fx[id];
      }
      if(e.hp<=0||!e.aggro)continue;
      const origin=world.enemies[i], d=distance(p,e);
      if(t>=e.nextMove&&d>1&&d<=5&&distance(e,origin)<4&&!hard(e.fx,t)&&!power(e.fx,"root",t)){
        shift(e,p,true);e.nextMove=t+850+percent(850,power(e.fx,"slow-move",t));
      }
      if(e.recover<=t){
        let hp=power(e.fx,"no-hp-regen",t)?0:1, tp=power(e.fx,"no-tp-regen",t)?0:2;
        if(e.typeData.magic&&e.hp<=Math.floor(enemyHp(e,t)/3)&&e.tp>=6&&!power(e.fx,"no-hp-heal",t)){hp+=3;e.tp-=6;}
        else if(e.typeData.magic&&e.tp<4&&!power(e.fx,"no-tp-heal",t))tp+=3;
        e.hp=clamp(e.hp+hp,1,enemyHp(e,t));e.tp=clamp(e.tp+tp,0,e.typeData.tp??24);e.recover=t+3000;
      }
    }
    for(const [id,f] of Object.entries(memory.fx))if(f.until<=t)delete memory.fx[id];
    if(memory.recover<=t){
      memory.recover=t+3000;
      const hp=Math.min(hitPoints(p),p.health+(power(memory.fx,"no-hp-regen",t)?0:1+power(memory.fx,"hp-regen",t)));
      const tp=Math.min(techniquePoints(p),p.tp+(power(memory.fx,"no-tp-regen",t)?0:3+power(memory.fx,"tp-regen",t)));
      if(hp!==p.health||tp!==p.tp){Object.assign(p,{health:hp,tp});save();}
    }
  }
  function living(id,p,range){
    const e=enemies.find(e=>e.id===id&&e.hp>0);
    if(!e)fail("Selecciona un enemigo visible.",409);
    if(!inRange(p,e,range))fail("Acércate al enemigo y busca un camino despejado.",409);
    return e;
  }
  function strike(p,a,t,skill=null){
    if(t<memory.attack)fail("Espera el siguiente ataque.",429);
    const m=stats(p,t), e=living(a.target,p,skill?.range??m.range), fx=memory.fx;
    const weakness=power(e.fx,"weak-chakras",t), res=clamp((e.typeData.resistance??0)-weakness-power(e.fx,"weak-magic",t),0,75);
    const hits=skill?.id==="asesino"||skill?.id==="arquero"||
      rng()*100<clamp(100-(e.typeData.evasion??0)+m.agility*2+weakness+power(fx,"hit",t)-power(fx,"blind",t),0,100);
    const skills={barbaro:m.base+4+bonus(m.strength),asesino:m.base+2+bonus(m.agility),arquero:m.base+bonus(m.agility),
      peleador:m.base+2+bonus(m.strength),hechicero:m.base+3+bonus(m.intellect)};
    let damage=skill?skills[skill.id]??m.attack:m.attack;
    const critical=hits&&rng()*100<m.criticalChance;
    if(critical)damage+=percent(damage,50+power(fx,"critical",t));
    if(hits&&p.familiar){p.familiar--;damage+=2+Math.floor(bonus(m.intellect)/2);}
    damage-=skill?.id==="hechicero"?percent(damage,res):Math.max(0,(e.typeData.defense??0)-weakness-power(e.fx,"weak-defense",t));
    if(!skill&&p.vocation==="hechicero")for(const element of ["fire","ice","thunder"]){
      const amp=power(fx,element,t), part=amp?Math.max(1,percent(m.base,amp)):0;damage+=part-percent(part,res);
    }
    const imbue=power(fx,"venom",t);
    if(!skill&&imbue&&p.tradition!=="libre")damage+=Math.max(1,percent(m.base,imbue));
    damage=hits?clamp(damage,1,e.hp):0;
    p.health=Math.min(hitPoints(p),p.health+(power(fx,"no-hp-heal",t)?0:percent(damage,power(fx,"hp-leech",t))));
    p.tp=Math.min(techniquePoints(p),p.tp+(power(fx,"no-tp-heal",t)?0:percent(damage,power(fx,"tp-leech",t))));
    e.hp-=damage;memory.attack=t+m.attackDelay;
    if(e.hp<=0)return kill(p,e,t);
    let received=0;
    if(!hard(e.fx,t)&&t>=e.retaliate){
      const magic=e.typeData.magic&&e.tp>=4, raw=Math.max(0,e.typeData.attack-weakness);
      let base=distance(p,e)>1?Math.ceil(raw/2):raw;
      if(magic)e.tp-=4;
      if(rng()*100>=m.evasion&&rng()*100>=power(e.fx,"blind",t)){
        if(magic){base-=percent(base,m.magicResistance);base-=percent(base,power(fx,"magic-absorb",t));}
        else{base=power(fx,"physical-immune",t)?0:Math.max(0,base-m.physicalDefense);base-=percent(base,power(fx,"absorb",t));}
        received=Math.max(0,base-(skill?.id==="peleador"?2:0)-(p.ward?2+Math.floor(bonus(m.health)/2):0));
        if(received&&p.ward)p.ward--;
      }
      e.retaliate=t+(power(e.fx,"slow-attack",t)?450+percent(450,power(e.fx,"slow-attack",t)):0);
    }
    if(damage)delete e.fx.sleep;
    e.aggro=true;e.recover ||= t+3000;
    p.health=Math.max(0,p.health-received);
    const reflect=percent(received,power(fx,"reflect",t));e.hp-=reflect;
    let message=e.hp<=0?kill(p,e,t):(damage?(skill?.skill??"Golpe")+(critical?" crítico":"")+": "+damage:"El enemigo esquivó")+" · Daño recibido: "+received;
    if(!p.health){Object.assign(p,world.start,{health:hitPoints(p),tp:techniquePoints(p),ward:0,familiar:0});memory.fx={};message="Volviste al refugio.";}
    else if(received&&e.hp>0&&e.typeData.control&&memory.protect<=t&&rng()<.20){
      const id=e.typeData.control, duration=1400-percent(1400,power(fx,"resist-"+id,t));
      fx[id]={power:id==="blind"?25:100,until:t+duration};memory.protect=t+30000;
    }
    return message;
  }
  function technique(p,a,t){
    const k=techniques.get(p.technique);
    if(!allowed(p,k))fail("Esa técnica no pertenece a tu afinidad.",403);
    if(t<memory.weapon)fail("La técnica todavía se está recuperando.",429);
    if(p.tp<k.cost)fail("No tienes suficiente TP.",409);
    const e=k.target==="enemy"?living(a.target,p,k.reach):null, fx=e?.fx??memory.fx;
    if(k.target==="self"&&a.target!=null)fail("Esta técnica solo se aplica a tu personaje.");
    if(e&&["sleep","stun"].includes(k.id)&&e.protect>t)fail("El enemigo está protegido contra aturdir y dormir.",409);
    let effectPower=k.power;
    if(k.id==="poison"&&power(memory.fx,"venom",t))effectPower++;
    const effect={until:t+k.durationMs,power:effectPower,ticks:["bleed","poison","tp-drain"].includes(k.id)?Math.floor(k.durationMs/1000):0,next:t+1000};
    let message=k.name+" · "+k.durationMs/1000+" s";
    if(e){
      e.aggro=true;e.recover ||= t+3000;
      if(k.id==="tp-zero")e.tp=0;
      if(k.id==="max-hp")e.hp=Math.min(e.hp,Math.max(1,e.typeData.health-percent(e.typeData.health,k.power)));
      if(["push","pull"].includes(k.id)){
        if(shift(e,p,k.id==="pull"))e.nextMove=t+550;
        else message=k.name+" · Desplazamiento bloqueado";
      }
      if(["sleep","stun"].includes(k.id))e.protect=t+30000;
    }
    if(!power(fx,k.id,t)||fx[k.id].power<=effectPower)fx[k.id]=effect;
    memory.weapon=t+k.cooldownMs;p.tp-=k.cost;return message;
  }
  function action(p,a,t){
    if(["move","attack","skill","weapon-skill"].includes(a.kind)&&hard(memory.fx,t))fail("Estás bajo un efecto de control breve.",409);
    const refuge=()=>{if(distance(p,quest.npc)>1)fail("Vuelve junto a Iria para ajustar tu personaje.",409);};
    switch(a.kind){
      case "move":{
        if(!Number.isInteger(a.dx)||!Number.isInteger(a.dy)||Math.abs(a.dx)+Math.abs(a.dy)!==1)fail("Solo puedes avanzar una casilla.");
        if(t<memory.move)fail("Espera el siguiente paso.",429);
        if(power(memory.fx,"root",t))fail("Estás inmovilizado momentáneamente.",409);
        const tile={x:p.x+a.dx,y:p.y+a.dy};if(!clearTile(tile,null,p))fail("No puedes pasar por aquí.",409);
        Object.assign(p,tile);memory.move=t+stats(p,t).moveDelay;return "";
      }
      case "attack":return strike(p,a,t);
      case "weapon-skill":return technique(p,a,t);
      case "skill":{
        const s=vocations.get(p.vocation);if(t<memory.skill)fail("La habilidad todavía se está recuperando.",429);
        let result;
        if(s.id==="tanque"){if(p.ward)fail("Bastión sigue activo.",409);p.ward=2;result="Bastión protege los próximos dos contragolpes.";}
        else if(s.id==="invocador"){if(p.familiar)fail("Tu familiar sigue activo.",409);p.familiar=2;result="Tu familiar acompañará tus próximos dos golpes acertados.";}
        else if(s.id==="curador"){
          const heals=Math.min(hitPoints(p)-p.health,7+bonus(stats(p,t).intellect));
          if(!heals||power(memory.fx,"no-hp-heal",t))fail("No puedes curarte en este momento.",409);
          p.health+=heals;result="Luz vital: +"+heals+" HP.";
        }else result=strike(p,a,t,s);
        memory.skill=t+s.cooldown;return result;
      }
      case "quest":
        if(distance(p,quest.npc)>1)fail("Acércate a Iria para hablar.",409);
        if(p.questState==="new"){p.questState="active";return "Misión aceptada: "+quest.name+".";}
        if(p.questState==="active"&&p.questKills>=quest.required){p.questState="done";gain(p,quest.rewardXp);return "Misión completada · +"+quest.rewardXp+" XP";}
        return p.questState==="done"?"Ya completaste esta misión.":"Progreso: "+p.questKills+"/"+quest.required+".";
      case "equip":
        if(a.target==="escudo")p.shield=!p.shield;else p.weapon=choose(weapons,a.target,"espada","un arma").id;return "Equipo actualizado.";
      case "attribute":{
        if(!attrKeys.includes(a.target)||p.attributes[a.target]>=catalog.statCap)fail("Ese atributo ya está en su máximo o no existe.");
        if(available(p)<=0)fail("No tienes puntos disponibles.",409);
        p.attributes[a.target]++;if(a.target==="health")p.health+=3;return "Atributo mejorado.";
      }
      case "reset-attributes":{
        refuge();const missing=hitPoints(p)-p.health;p.attributes=zero();
        p.health=Math.max(1,hitPoints(p)-missing);p.tp=Math.min(p.tp,techniquePoints(p));return "Puedes volver a repartir tus puntos.";
      }
      case "vocation":
        refuge();p.vocation=choose(vocations,a.target,"peleador","una clase").id;p.ward=0;p.familiar=0;
        if(!allowed(p,techniques.get(p.technique)))p.technique="push";
        for(const id of Object.keys(memory.fx))if(!["stun","sleep","root","blind"].includes(id))delete memory.fx[id];
        return "Clase actualizada. Conservaste tu equipo.";
      case "technique":{
        refuge();const k=choose(techniques,a.target,"push","una técnica");
        if(!allowed(p,k))fail("Esa técnica no pertenece a tu afinidad.",403);p.technique=k.id;
        for(const id of Object.keys(memory.fx))if(!["stun","sleep","root","blind"].includes(id))delete memory.fx[id];
        return "Técnica de arma equipada.";
      }
      default:fail("Acción desconocida.");
    }
  }
  return {
    profiles:()=>Object.values(players).map(p=>({key:p.id,name:p.name})),
    request(path,data,id){
      if(path==="mode")return {hosted:false,solo:true};
      if(path==="world")return copy(world);
      if(path==="progression")return copy(catalog);
      if(path==="characters")return create(data);
      if(path!=="state"&&path!=="actions")fail("Esta opción no pertenece a la demo individual.",404);
      const p=enter(id), t=now();tick(p,t);
      if(path==="state")return snapshot(p,t);
      const message=action(p,data,t);save();return {state:snapshot(p,t),message};
    }
  };
};
