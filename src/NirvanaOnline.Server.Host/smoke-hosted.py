#!/usr/bin/env python3
"""Hosted contract test: real ASP.NET, fake Supabase HTTPS, no production traffic."""
import json
import os
import socket
import ssl
import subprocess
import tempfile
import threading
import time
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parent
DLL = ROOT / "bin/Debug/net8.0/NirvanaOnline.Server.Host.dll"
FAKE_HOST = "aaaaaaaaaaaaaaaaaaaa.supabase.co"
ORIGIN = "https://nirvana.test"
USERS = {"first@example.test": ("11111111-1111-4111-8111-111111111111", "first.mock.access_valid_token"),
         "second@example.test": ("22222222-2222-4222-8222-222222222222", "second.mock.access_valid_token")}


def run():
    with tempfile.TemporaryDirectory() as tmp:
        cert, key = Path(tmp) / "cert.pem", Path(tmp) / "key.pem"
        subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1",
                        "-subj", f"/CN={FAKE_HOST}", "-addext", f"subjectAltName=DNS:{FAKE_HOST}",
                        "-keyout", str(key), "-out", str(cert)], check=True, capture_output=True)
        tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        tls.load_cert_chain(cert, key)
        rows = {}
        failures = set()
        catalog = json.loads((ROOT / "weapon-techniques.json").read_text())

        class MockSupabase(BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass

            def do_CONNECT(self):
                assert self.path == f"{FAKE_HOST}:443"
                self.send_response_only(HTTPStatus.OK)
                self.end_headers()
                with tls.wrap_socket(self.connection, server_side=True) as stream:
                    MockSupabase(stream, self.client_address, self.server)

            def send_json(self, code, value):
                data = json.dumps(value).encode()
                self.send_response(code)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(data)))
                self.end_headers()
                self.wfile.write(data)

            def do_GET(self):
                if self.path == "/auth/v1/user":
                    assert self.headers["apikey"] == "sb_publishable_test"
                    token = self.headers.get("Authorization", "").removeprefix("Bearer ")
                    owner = next((id for id, expected in USERS.values() if expected == token), None)
                    self.send_json(200, {"id": owner}) if owner else self.send_json(401, {})
                elif self.path.startswith("/rest/v1/nirvana_weapon_techniques?"):
                    assert self.headers["apikey"] == "sb_secret_test"
                    self.send_json(200, [{"definition": t} for t in catalog])
                elif self.path.startswith("/rest/v1/nirvana_characters?"):
                    assert self.headers["apikey"] == "sb_secret_test"
                    self.send_json(200, list(rows.values()))
                else:
                    self.send_json(404, {})

            def do_POST(self):
                length = int(self.headers.get("Content-Length") or 0)
                if self.headers.get("Transfer-Encoding") == "chunked":
                    parts = []
                    while True:
                        size = int(self.rfile.readline().strip(), 16)
                        if size == 0:
                            self.rfile.readline()
                            break
                        parts.append(self.rfile.read(size))
                        self.rfile.read(2)
                    data = json.loads(b"".join(parts))
                else:
                    data = json.loads(self.rfile.read(length)) if length else {}
                if self.path == "/auth/v1/token?grant_type=password":
                    assert self.headers["apikey"] == "sb_publishable_test"
                    owner, access = USERS[data["email"]]
                    self.send_json(200, {"access_token": access, "expires_in": 3600, "user": {"id": owner}})
                elif self.path.startswith("/auth/v1/signup"):
                    self.send_json(200, {"id": "pending-email"})
                elif self.path.startswith("/auth/v1/logout"):
                    self.send_response(204)
                    self.end_headers()
                elif self.path == "/rest/v1/nirvana_characters?on_conflict=id":
                    assert self.headers["apikey"] == "sb_secret_test"
                    assert self.headers["Prefer"] == "resolution=merge-duplicates,return=minimal"
                    if data["id"] in failures:
                        self.send_json(503, {})
                        return
                    rows[data["id"]] = data
                    self.send_response(201)
                    self.end_headers()
                else:
                    self.send_json(404, {})

        mock = ThreadingHTTPServer(("127.0.0.1", 0), MockSupabase)
        threading.Thread(target=mock.serve_forever, daemon=True).start()
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        addr = f"http://127.0.0.1:{port}"
        env = {**os.environ, "NIRVANA_HOSTED": "true", "NIRVANA_PORT": str(port),
               "NIRVANA_PUBLIC_ORIGIN": ORIGIN, "NIRVANA_BACKEND_ORIGIN": "https://api.nirvana.test",
               "NIRVANA_SUPABASE_URL": f"https://{FAKE_HOST}",
               "NIRVANA_SUPABASE_PUBLISHABLE_KEY": "sb_publishable_test",
               "NIRVANA_SUPABASE_SECRET_KEY": "sb_secret_test", "SSL_CERT_FILE": str(cert),
               "HTTPS_PROXY": f"http://127.0.0.1:{mock.server_port}", "https_proxy": f"http://127.0.0.1:{mock.server_port}",
               "NO_PROXY": "", "no_proxy": "", "Logging__LogLevel__Default": "Warning"}

        def req(path, data=None, *, cookie=None, character=None, code=200, origin=ORIGIN):
            headers = {"Host": "api.nirvana.test"}
            if data is not None:
                headers["Content-Type"] = "application/json"
                if origin is not None:
                    headers["Origin"] = origin
            if cookie:
                headers["Cookie"] = cookie
            if character:
                headers["Authorization"] = "Bearer " + character
            request = Request(addr + path, headers=headers, data=None if data is None else json.dumps(data).encode())
            try:
                with urlopen(request, timeout=5) as response:
                    assert response.status == code
                    content = response.read()
                    return (json.loads(content) if response.headers.get("Content-Type","").startswith("application/json") else content,
                            response.headers.get("Set-Cookie"))
            except HTTPError as e:
                assert e.code == code, (path, e.code, code, e.read())
                return None, None

        def start():
            server = subprocess.Popen([os.environ.get("DOTNET", "dotnet"), str(DLL)], cwd=ROOT, env=env)
            for _ in range(80):
                if server.poll() is not None:
                    raise RuntimeError("Hosted server stopped before startup.")
                try:
                    assert req("/healthz")[0] == b"ok"
                    return server
                except URLError:
                    time.sleep(.1)
            stop(server)
            raise RuntimeError("Hosted server did not start.")

        def stop(server):
            server.terminate()
            server.wait(timeout=8)

        def login(email):
            result, cookie = req("/api/account/login", {"email": email, "password": "a-password"})
            assert result == {"authenticated": True}
            assert all(word in cookie.casefold() for word in ("httponly", "secure", "samesite=strict", "path=/api"))
            return cookie.split(";", 1)[0]

        server = start()
        try:
            assert req("/api/mode")[0]["hosted"] is True
            req("/api/account/characters", code=401)
            req("/api/characters", {"name": "Sin sesión"}, code=401)
            req("/api/account/login", {}, code=403, origin="https://different.test")
            req("/api/account/login", {}, code=403, origin=None)
            assert not req("/api/account/signup", {"email": "nuevo@example.test", "password": "secreto-dos"})[0]["authenticated"]
            first = login("first@example.test")
            second = login("second@example.test")
            basic = {"name": "Xara", "vocation": "invocador", "weapon": "guantes", "shield": True}
            created = req("/api/characters", basic, cookie=first)[0]
            id_1 = created["token"]
            id_2 = req("/api/characters", {**basic, "name": "Boro"}, cookie=second)[0]["token"]
            assert req("/api/account/characters", cookie=first)[0] == [{"key": id_1, "name": "Xara"}]
            req("/api/state", cookie=second, character=id_1, code=404)
            req("/api/actions", {"kind": "attribute", "target": "health"}, cookie=second, character=id_1, code=404)
            assert req("/api/state", cookie=first, character=id_1)[0]["players"][0]["id"] == id_2
            failures.add(id_1)
            req("/api/actions", {"kind": "attribute", "target": "health"}, cookie=first, character=id_1, code=503)
            assert req("/api/state", cookie=first, character=id_1)[0]["self"]["maxHealth"] == 40
            failures.clear()
            assert req("/api/actions", {"kind": "attribute", "target": "health"}, cookie=first, character=id_1)[0]["state"]["self"]["maxHealth"] == 43
            assert rows[id_1]["owner_id"] == USERS["first@example.test"][0]
            assert rows[id_1]["data"]["tokenHash"] == ""
            assert rows[id_1]["data"]["parameters"]["hpMax"] == 43
            assert rows[id_1]["data"]["tradition"] == "libre"
            assert req("/api/account/logout", {}, cookie=second)[1].startswith("__Secure-nirvana=;")
        finally:
            stop(server)
        server = start()
        try:
            assert req("/api/state", cookie=login("first@example.test"), character=id_1)[0]["self"]["maxHealth"] == 43
        finally:
            stop(server)
            mock.shutdown()
    print("OK: hosted auth, secure cookies, two accounts, shared world, ownership, failed save, restart.")


if __name__ == "__main__":
    run()
