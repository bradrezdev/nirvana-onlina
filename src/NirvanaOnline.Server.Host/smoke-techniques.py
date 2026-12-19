#!/usr/bin/env python3
"""Real local host: affinites, targeting, duration, displacement, control and saved measurements."""
import json
import os
import socket
import subprocess
import tempfile
import time
from pathlib import Path
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parent
DLL = ROOT / "bin/Debug/net8.0/NirvanaOnline.Server.Host.dll"


def run():
    with tempfile.TemporaryDirectory() as tmp:
        world = json.loads((ROOT / "world.json").read_text())
        world["start"] = {"x": 7, "y": 7}
        world_path, save_path = (Path(tmp) / key for key in ("world.json", "characters.json"))
        world_path.write_text(json.dumps(world))
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        url = f"http://127.0.0.1:{port}"
        env = {**os.environ, "NIRVANA_PORT": str(port), "NIRVANA_WORLD": str(world_path),
               "NIRVANA_SAVE": str(save_path), "Logging__LogLevel__Default": "Warning"}

        def req(path, data=None, token=None, code=200):
            headers = {"Content-Type": "application/json"}
            if token:
                headers["Authorization"] = "Bearer " + token
            request = Request(url + "/api/" + path, headers=headers,
                              data=None if data is None else json.dumps(data).encode())
            try:
                with urlopen(request, timeout=4) as response:
                    assert response.status == code, (path, response.status, code)
                    return json.load(response)
            except HTTPError as err:
                assert err.code == code, (path, err.code, code, err.read())
                return None

        def char(name, tech="push", role="peleador", tradition="libre", code=200):
            result = req("characters", {"name": name, "vocation": role, "weapon": "guantes",
                          "tradition": tradition, "technique": tech}, code=code)
            return result["token"] if result else None

        def action(token, kind, target=None, code=200):
            result = req("actions", {"kind": kind, "target": target}, token, code)
            return result.get("state") if result else None

        def enemy(state, target="brote-a"):
            return next(e for e in state["enemies"] if e["id"] == target)

        def state(token):
            return req("state", token=token)

        def start():
            process = subprocess.Popen([os.environ.get("DOTNET", "dotnet"), str(DLL)], cwd=ROOT, env=env)
            for _ in range(80):
                if process.poll() is not None:
                    raise RuntimeError("Game server stopped.")
                try:
                    req("world")
                    return process
                except URLError:
                    time.sleep(.10)
            stop(process)
            raise RuntimeError("Game server startup timed out.")

        def stop(process):
            process.terminate()
            process.wait(timeout=8)

        server = start()
        try:
            catalog = req("progression")
            assert len(catalog["techniques"]) == 47
            assert set(catalog["traditions"]) == {"libre", "druka", "karya", "nakayuda", "vidya"}
            assert {t["target"] for t in catalog["techniques"]} == {"self", "enemy"}
            for k in ("fire", "ice", "thunder", "sleep"):
                char("Invocador", k, "invocador", code=403)
            for k in ("poison", "venom"):
                char("Sin tradición", k, "hechicero", code=403)
            char("Asesino", "stun", "asesino", code=403)
            for name in ("druka", "karya", "nakayuda", "vidya"):
                char(name, "poison", "invocador", name)
            for k in ("fire", "ice", "thunder"):
                char("Mago " + k, k, "hechicero")

            brute = char("Raíz", "attack")
            ally = char("Aliado", "pull")
            ally_id = state(ally)["self"]["id"]
            action(brute, "weapon-skill", ally_id, 400)
            before = state(brute)["self"]
            buff = action(brute, "weapon-skill")["self"]
            assert buff["attackPower"] > before["attackPower"] and buff["tp"] == before["tp"] - 4
            assert buff["effects"][0]["id"] == "attack"
            action(brute, "weapon-skill", code=429)
            action(ally, "weapon-skill", before["id"], 409)
            action(ally, "weapon-skill", code=409)

            striker = char("Empujador")
            assert enemy(action(striker, "weapon-skill", "brote-a"))["x"] == 9
            assert enemy(action(ally, "weapon-skill", "brote-a"))["x"] == 8

            tank = char("Guardiana", "stun", "tanque")
            mage = char("Arrullador", "sleep", "hechicero")
            assert any(f["id"] == "stun" for f in enemy(action(tank, "weapon-skill", "brote-a"))["effects"])
            action(mage, "weapon-skill", "brote-a", 409)
            time.sleep(.9)
            assert not any(f["id"] == "stun" for f in enemy(state(tank))["effects"])
            action(mage, "weapon-skill", "brote-a", 409)

            druka = char("Víbora", "poison", "asesino", "druka")
            hp = enemy(action(druka, "weapon-skill", "brote-a"))["health"]
            time.sleep(1.10)
            assert enemy(state(druka))["health"] < hp
            muted = char("Vacío", "tp-zero")
            assert enemy(action(muted, "weapon-skill", "brote-a"))["tp"] == 0
            time.sleep(2.60)
            settled = state(brute)["self"]
            assert settled["attackPower"] == before["attackPower"] and not settled["effects"]
            saved = next(p for p in json.loads(save_path.read_text()) if p["name"] == "Víbora")
            assert saved["tradition"] == "druka" and saved["technique"] == "poison"
            assert saved["parameters"]["hpMax"] == 40 and saved["parameters"]["tpMax"] == 24
            assert not any("until" in key.lower() or key == "effects" for key in saved)
        finally:
            stop(server)
        server = start()
        try:
            restored = state(druka)["self"]
            assert restored["tradition"] == "druka" and restored["technique"] == "poison"
            assert restored["effects"] == []
        finally:
            stop(server)
    print("OK: 47 techniques, affinities, no ally targeting, TP, cooldowns, timed buffs, push/pull, hard-control protection, poison, persistent loadout.")


if __name__ == "__main__":
    run()
