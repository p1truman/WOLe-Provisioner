"""Integration tests: set WOLE_ACTIONS_SERVER_DLL to the built server DLL."""

import hashlib
import hmac
import http.client
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import tempfile
import time
import unittest


class AuthenticationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        dll = os.environ.get("WOLE_ACTIONS_SERVER_DLL")
        if not dll:
            raise RuntimeError("Set WOLE_ACTIONS_SERVER_DLL to the built ActionsServer.dll")

        cls.temp = tempfile.TemporaryDirectory()
        cls.key = secrets.token_bytes(32)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            cls.port = sock.getsockname()[1]
        config_dir = Path(cls.temp.name) / "WOL-e" / "actions-service"
        config_dir.mkdir(parents=True)
        (config_dir / "config.json").write_text(
            json.dumps({"port": cls.port, "secret": cls.key.hex()}), encoding="utf-8"
        )
        env = os.environ.copy()
        env["APPDATA"] = cls.temp.name
        cls.server = subprocess.Popen(
            ["dotnet", dll], env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
        )
        for _ in range(100):
            if cls.server.poll() is not None:
                cls.tearDownClass()
                raise RuntimeError("ActionsServer exited during startup")
            try:
                status, _ = cls.request("GET", "/challenge")
                if status == 200:
                    return
            except OSError:
                pass
            time.sleep(0.05)
        cls.tearDownClass()
        raise RuntimeError("ActionsServer did not start")

    @classmethod
    def tearDownClass(cls):
        cls.server.terminate()
        cls.server.wait(timeout=5)
        cls.temp.cleanup()

    @classmethod
    def request(cls, method, path, headers=None, body=None):
        conn = http.client.HTTPConnection("127.0.0.1", cls.port, timeout=3)
        try:
            conn.request(method, path, body=body, headers=headers or {})
            response = conn.getresponse()
            return response.status, response.read().decode("utf-8")
        finally:
            conn.close()

    def challenge(self):
        status, nonce = self.request("GET", "/challenge")
        self.assertEqual(status, 200)
        self.assertEqual(len(bytes.fromhex(nonce)), 32)
        return nonce

    def signed_headers(self, nonce, path="/actions/ping", key=None):
        message = f"WOL-e-action-v1\nPOST\n{path}\n{nonce}".encode()
        signature = hmac.new(key or self.key, message, hashlib.sha256).hexdigest()
        return {"X-WOLe-Nonce": nonce, "X-WOLe-Signature": signature}

    def test_legacy_requests_are_rejected(self):
        for path in ("/launchapp8", "/?action=launchapp8", "/launchapp8?key=wrong"):
            with self.subTest(path=path):
                self.assertEqual(self.request("GET", path)[0], 403)
        self.assertEqual(self.request("POST", "/actions/ping")[0], 403)

    def test_signed_request_succeeds_once(self):
        nonce = self.challenge()
        headers = self.signed_headers(nonce)
        self.assertEqual(self.request("POST", "/actions/ping", headers, body=" "), (200, "PONG"))
        self.assertEqual(self.request("POST", "/actions/ping", headers)[0], 403)

    def test_wrong_key_and_changed_action_are_rejected(self):
        nonce = self.challenge()
        self.assertEqual(
            self.request("POST", "/actions/ping", self.signed_headers(nonce, key=bytes(32)))[0],
            403,
        )
        nonce = self.challenge()
        headers = self.signed_headers(nonce)
        self.assertEqual(self.request("POST", "/actions/status", headers)[0], 403)
        self.assertEqual(self.request("POST", "/actions/ping", headers)[0], 403)

    def test_method_and_query_cannot_be_changed(self):
        nonce = self.challenge()
        headers = self.signed_headers(nonce)
        self.assertEqual(self.request("GET", "/actions/ping", headers)[0], 403)
        self.assertEqual(self.request("POST", "/actions/ping?x=1", headers)[0], 403)


if __name__ == "__main__":
    unittest.main()
