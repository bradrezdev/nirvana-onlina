#!/usr/bin/env python3
"""Build the 100% browser demo from repository assets. No JS dependencies."""
from pathlib import Path
import argparse
import json
import re

ROOT = Path(__file__).resolve().parent.parent
HOST = ROOT / "src/NirvanaOnline.Server.Host"
parser = argparse.ArgumentParser()
parser.add_argument("output", type=Path)
out = parser.parse_args().output
out.mkdir(parents=True, exist_ok=True)
config = (HOST / "Progression.cs").read_text()
# Read the small, deliberately stable data declarations; do not run .NET.
def table(name, keys):
    block = config.split(f"[] {name} =",1)[1].split("];",1)[0]
    rows = [dict(zip(keys, json.loads("[" + row + "]"), strict=True))
            for row in re.findall(r"^\s*new\((.*)\),?\s*$", block, re.M)]
    if not rows:
        raise ValueError(f"No rows defined for {name}")
    return rows

world = json.loads((HOST / "world.json").read_text())
classes = table("Vocations", ["id","name","skill","description","range","cooldown"])
classes[next(i for i,c in enumerate(classes) if c["id"]=="curador")]["description"]="Recupera tu salud. Escala con intelecto."
catalog = dict(vocations=classes, weapons=table("Weapons",["id","name","scaling","range","power","tempo"]),
               techniques=json.loads((HOST / "weapon-techniques.json").read_text()),
               traditions=["libre","druka","karya","nakayuda","vidya"],
               statCap=int(re.search(r"StatCap = (\d+);",config)[1]))
assert len(catalog["techniques"])==47 and len(classes)==8 and len(catalog["weapons"])==4
assets=HOST/"wwwroot"
html=(assets/"index.html").read_text()
html=html.replace(" · Valle del Alba</title>"," · Valle del Alba | RPG individual</title>")
html=html.replace('href="/game.css"','href="./game.css"')
html=html.replace('<script defer src="/terrain.js"></script>','<script defer src="./solo-data.js"></script>\n<script defer src="./engine.js"></script>')
html=html.replace('src="/pixel.js"','src="./pixel.js"').replace('src="/game.js"','src="./game.js"')
html=html.replace('<span>·</span> Prealfa','<span>·</span> RPG individual')
html=html.replace("Tu clase te da una habilidad. El arma y los atributos los eliges tú.",
    "Elige quién quieres ser. Sal del refugio, habla con Iria y descubre qué acecha en el valle.")
html=html.replace('<section id="saved" hidden>', '<p class="solo-note">Para un jugador. Tu partida se guarda en este navegador y no se sincroniza entre dispositivos.</p><section id="saved" hidden>')
html=html.replace('01 / El refugio','El refugio').replace('02 / Exploración','Exploración')
html=html.replace('Toca un enemigo para atacarlo.', 'Toca un enemigo para atacarlo.')
(out/"index.html").write_text(html)
js=(assets/"game.js").read_text()
def once(old,new):
    global js
    if js.count(old)!=1: raise ValueError(f"Shared interface changed: {old!r}")
    js=js.replace(old,new)
once('const $ = (id) => document.getElementById(id);',
     '''const $ = (id) => document.getElementById(id);
const localGame = createNirvanaSolo(NIRVANA_SOLO_DATA.world, NIRVANA_SOLO_DATA.catalog,
  {getItem:k=>localStorage.getItem(k),setItem:(k,v)=>localStorage.setItem(k,v)});
const activeSlot = { value: null,
  get(){try{return sessionStorage.getItem("nirvana.solo.active")??this.value;}catch{return this.value;}},
  set(v){this.value=v;try{if(v===null)sessionStorage.removeItem("nirvana.solo.active");else sessionStorage.setItem("nirvana.solo.active",v);}catch{}}
};''')
a=js.index('const storeKey')
b=js.index('function profileButtons()',a)
js=js[:a]+'''function report(message) {
  $("status").textContent = message;
  $("status").classList.toggle("active", Boolean(message && token));
}
function getProfiles(){return localGame.profiles();}
function saveProfile(){/* The world adapter saves profiles and progress together. */}
'''+js[b:]
a=js.index('async function api('); b=js.index('function showLogin(',a)
js=js[:a]+'''async function api(path,data,key=token){return localGame.request(path,data,key);}
'''+js[b:]
js=js.replace('sessionStorage.getItem("nirvana.active")','activeSlot.get()').replace('sessionStorage.setItem("nirvana.active", key)','activeSlot.set(key)').replace('sessionStorage.removeItem("nirvana.active")','activeSlot.set(null)')
js=js.replace('1 + players.length + " en el valle"','"Un jugador"').replace('"Juego local"','"Un jugador"')
js=js.replace('    if(new URLSearchParams(location.search).get("terreno")==="local")void(async()=>{','    if(false)void(async()=>{')
a=js.index('    if(false)void(async()=>{'); b=js.index('    if(hosted)await readAccount();',a)
js=js[:a]+js[b:]
once('report("No se pudo abrir el mundo local: "+err.message);','report("No se pudo abrir la demo: "+err.message);')
once('  state = next;', '''  state = next;
  const warning=$("storage-warning");
  warning.hidden=!state.storageWarning;
  warning.textContent=state.storageWarning??"";''')
html=html.replace('<p id="status"', '<p id="storage-warning" class="solo-note" role="alert" hidden></p><p id="status"')
(out/"index.html").write_text(html)
(out/"game.js").write_text(js)
(out/"solo-data.js").write_text("const NIRVANA_SOLO_DATA = "+json.dumps(dict(world=world,catalog=catalog),ensure_ascii=False,separators=(",",":"))+";\n")
(out/"engine.js").write_text((ROOT/"solo/engine.js").read_text())
(out/"pixel.js").write_text((assets/"pixel.js").read_text())
(out/"game.css").write_text((assets/"game.css").read_text()+"""
.solo-note{font-size:14px;color:#bdcbc5;margin:12px 0}
#storage-warning{position:fixed;z-index:3;top:12px;left:12px;right:12px;max-width:520px;padding:10px 14px;background:#34292d;color:#f5dfb4;border-radius:8px}
@media(max-width:620px){.mast{margin-bottom:12px}.map-card{padding:7px}.controls{gap:8px}.controls .move button{min-width:46px}.controls .actions button{min-height:48px}.map-heading{margin-bottom:6px}}
""")
