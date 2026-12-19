#!/usr/bin/env python3
"""Black-box local game test. Build the .NET 8 project before running."""
import json
import os
from pathlib import Path
import socket
import subprocess
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parent
DLL = ROOT / "bin" / "Debug" / "net8.0" / "NirvanaOnline.Server.Host.dll"
DOTNET = os.environ.get("DOTNET", "dotnet")


def run():
    with tempfile.TemporaryDirectory() as temp:
        save = Path(temp) / "characters.json"
        config = json.loads((ROOT / "world.json").read_text())
        config["name"] = "Test editable"
        config["rules"].update(moveDelayMs=80, attackDelayMs=100, respawnSeconds=1)
        config["enemyTypes"][0]["drop"] = "Botín de prueba"
        config_path = Path(temp) / "world.json"
        config_path.write_text(json.dumps(config))
        jina = Path(temp) / "invalid-terrain.hpk"
        jina.write_bytes(b"This is not an HPK archive.")
        assets = Path(temp) / "textures"
        assets.mkdir()
        fake_dds = b"DDS " + bytes(124)
        (assets / "grass.dds").write_bytes(fake_dds)
        (assets / "rock.dds").touch()
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        url = f"http://127.0.0.1:{port}"
        env = {**os.environ, "NIRVANA_PORT": str(port), "NIRVANA_SAVE": str(save), "NIRVANA_WORLD": str(config_path), "NIRVANA_TEXTURES": str(assets), "NIRVANA_JINA_TERRAIN": str(jina), "Logging__LogLevel__Default": "Warning"}

        def req(path, data=None, key=None, expected=200, headers=None):
            h = dict(headers or {})
            if key:
                h["Authorization"] = "Bearer " + key
            if data is not None:
                h["Content-Type"] = "application/json"
            r = Request(url + path, headers=h, data=None if data is None else json.dumps(data).encode())
            try:
                with urlopen(r, timeout=3) as response:
                    assert response.status == expected, (path, response.status, expected)
                    raw = response.read()
                    return json.loads(raw) if response.headers.get("Content-Type", "").startswith("application/json") else raw
            except HTTPError as e:
                assert e.code == expected, (path, e.code, expected, e.read())
                return None

        def start():
            process = subprocess.Popen([DOTNET, str(DLL)], cwd=ROOT, env=env)
            try:
                for _ in range(80):
                    if process.poll() is not None:
                        raise RuntimeError("Server exited during startup.")
                    try:
                        req("/api/world")
                        return process
                    except (URLError, TimeoutError):
                        time.sleep(.1)
                raise RuntimeError("Server did not start.")
            except BaseException:
                stop(process)
                raise

        def stop(process):
            process.terminate()
            process.wait(timeout=8)

        server = start()
        try:
            assert b"Valle del Alba" in req("/")
            assert req("/api/world")["name"] == "Test editable"
            assert req("/api/terrain/jina")["available"] is False
            assert req("/api/terrain/jina")["error"]
            req("/api/terrain/jina/0", expected=404)
            assert req("/api/terrain/grass") == fake_dds
            assert req("/api/terrain/water", expected=204) == b""
            req("/api/terrain/unknown", expected=404)
            req("/api/terrain/rock", expected=422)
            req("/api/state", expected=401)
            req("/api/characters", {"name": "Cruce"}, expected=403, headers={"Origin": "https://example.test"})
            a = req("/api/characters", {"name": "Luz"})
            b = req("/api/characters", {"name": "Rio"})
            req("/api/characters", {"name": "LUZ"}, expected=409)
            token = a["token"]
            assert req("/api/state", key=token)["players"][0]["id"] == b["state"]["self"]["id"]
            assert req("/api/state", key=b["token"])["players"][0]["name"] == "Luz"

            def action(kind, expected=200, **extra):
                result = req("/api/actions", {"kind": kind, **extra}, token, expected)
                time.sleep(.11)
                return result["state"] if result else None

            def move(dx, dy):
                return action("move", dx=dx, dy=dy)

            action("attack", expected=409, target="brote-a")
            action("move", expected=400, dx=2, dy=0)
            move(1, 0)
            assert action("quest")["self"]["questState"] == "active"
            action("move", expected=409, dx=1, dy=0)  # NPC blocks movement.
            move(0, 1)
            for _ in range(3):
                move(1, 0)
            move(0, -1)
            hit = action("attack", target="brote-a")
            assert hit["self"]["health"] < hit["self"]["maxHealth"]
            won = action("attack", target="brote-a")
            assert won["self"]["questKills"] == 1
            assert won["self"]["inventory"] == {"Botín de prueba": 1}
            assert "brote-a" not in {e["id"] for e in won["enemies"]}
            action("attack", expected=409, target="brote-a")
            assert req("/api/state", key=b["token"])["self"]["xp"] == 0

            time.sleep(1)
            action("attack", target="brote-a")
            assert action("attack", target="brote-a")["self"]["questKills"] == 2
            assert req("/api/state", key=b["token"])["players"][0]["x"] == 7
            move(-1, 0)
            move(0, 1)
            move(-1, 0)
            final = action("quest")["self"]
            assert final["questState"] == "done" and final["level"] == 2
            assert final["inventory"]["Botín de prueba"] == 2
            assert action("quest")["self"]["xp"] == final["xp"]  # Cannot claim twice.
            assert token not in save.read_text()
            catalog = req("/api/progression")
            assert len(catalog["vocations"]) == 8 and len(catalog["weapons"]) == 4
            known = {"barbaro", "tanque", "asesino", "arquero", "peleador", "curador", "hechicero", "invocador"}
            assert {v["id"] for v in catalog["vocations"]} == known
            for role in sorted(known):
                for arm in catalog["weapons"]:
                    choice = req("/api/characters", {"name": role + "-" + arm["id"], "vocation": role,
                        "weapon": arm["id"], "appearance": {"height": 2, "hair": 4, "skin": 5}, "shield": True})
                    info = choice["state"]["self"]
                    assert (info["vocation"], info["weapon"], info["shield"]) == (role, arm["id"], True)
                    assert info["appearance"] == {"height": 2, "hair": 4, "skin": 5}
                    if (role, arm["id"]) == ("invocador", "guantes"):
                        hybrid = choice["token"]
            req("/api/characters", {"name": "Inválido", "appearance": {"height": 5}}, expected=400)
            req("/api/characters", {"name": "Inválido", "vocation": "otro"}, expected=400)
            req("/api/characters", {"name": "Inválido", "weapon": "otro"}, expected=400)

            def build(kind, target=None, expected=200, **extra):
                result = req("/api/actions", {"kind": kind, "target": target, **extra}, hybrid, expected)
                return result["state"]["self"] if result else None

            original = req("/api/state", key=hybrid)["self"]
            assert build("attribute", "health")["maxHealth"] == original["maxHealth"] + 3
            build("attribute", "agility")
            assert build("attribute", "agility")["evasion"] == 4
            build("attribute", "intellect")
            build("attribute", "strength", expected=409)
            assert build("equip", "espada")["vocation"] == "invocador"
            assert build("equip", "guantes")["weapon"] == "guantes"
            assert build("skill")["familiar"] == 2
            build("skill", expected=429)
            build("vocation", "asesino", expected=409)
            build("move", dx=1, dy=0)
            info = build("vocation", "asesino")
            assert (info["vocation"], info["weapon"], info["shield"], info["familiar"]) == ("asesino","guantes",True,0)
            assert build("reset-attributes")["points"] == 4
            assert build("equip", "baston")["weapon"] == "baston"
            assert build("attribute", "intellect")["attackPower"] == 6
            assert build("equip", "arco")["weapon"] == "arco"
            time.sleep(1.05)  # The shared enemy was defeated by the first character.
            build("attack", "brote-a")  # Four tiles away; melee can never hit from here.
            assert req("/api/state", key=hybrid)["self"]["attributes"]["intellect"] == 1
        finally:
            stop(server)
        # Older save records have none of the newly added fields.
        saved = json.loads(save.read_text())
        legacy = next(record for record in saved if record["name"] == "Rio")
        for field in ("vocation", "appearance", "weapon", "shield", "attributes", "ward", "familiar"):
            legacy.pop(field, None)
        save.write_text(json.dumps(saved))
        server = start()
        try:
            reopened = req("/api/state", key=token)["self"]
            assert reopened == final
            legacy = req("/api/state", key=b["token"])["self"]
            assert legacy["inventory"] == {} and legacy["vocation"] == "peleador"
            info = req("/api/state", key=hybrid)["self"]
            assert info["vocation"] == "asesino" and info["weapon"] == "arco" and info["shield"]
            assert info["appearance"] == {"height": 2, "hair": 4, "skin": 5} and info["points"] == 3
        finally:
            stop(server)
    print("OK: two players, authoritative actions, combat, respawn, quest, edited world, 32 class/weapon combinations, attributes, range, cooldowns, legacy and new saves.")


if __name__ == "__main__":
    run()
