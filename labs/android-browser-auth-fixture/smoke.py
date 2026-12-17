"""Host smoke test. Requires the fixture running and CA path as argv[1]."""
import http.cookiejar
import ssl
import sys
import urllib.error
import urllib.parse
import urllib.request
from server import FIXTURE_PASSWORD, FIXTURE_USER, FRONT, IDENTITY


class Stay(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


ca = ssl.create_default_context(cafile=sys.argv[1])
cookies = http.cookiejar.CookieJar()
client = urllib.request.build_opener(
    urllib.request.ProxyHandler({}), urllib.request.HTTPSHandler(context=ca),
    urllib.request.HTTPCookieProcessor(cookies), Stay())
credentials = urllib.parse.urlencode({"username": FIXTURE_USER, "password": FIXTURE_PASSWORD}).encode()
for base in (FRONT, IDENTITY):
    assert client.open(base + "/health", timeout=5).read() == b"fixture ready"


def expect_response(url, status, data=None):
    try:
        response = client.open(url, data=data, timeout=5)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        assert response.code == status, (url.split("?")[0], response.code, status)
        return response.headers, response.read()


headers, _ = expect_response(FRONT + "/start", 302)
assert headers["Location"] == IDENTITY + "/login"
_, body = expect_response(IDENTITY + "/login", 200)
assert b'autocomplete="username"' in body and b'autocomplete="current-password"' in body
expect_response(IDENTITY + "/login", 403, b"username=fake&password=fake")
headers, _ = expect_response(IDENTITY + "/login", 303, credentials)
callback = headers["Location"]
assert callback.startswith(FRONT + "/start?qa_code=")
headers, _ = expect_response(callback, 303)
assert "Secure; HttpOnly; SameSite=Lax" in headers["Set-Cookie"]
assert headers["Location"] == "/start"
expect_response(callback, 403)
_, body = expect_response(FRONT + "/start", 200)
assert b"Fixture login succeeded" in body
expect_response(FRONT + "/logout", 303)
_, body = expect_response(FRONT + "/login", 200)
assert b'autocomplete="current-password"' in body
expect_response(FRONT + "/login", 303, credentials)
_, body = expect_response(FRONT + "/success", 200)
assert b"Fixture login succeeded" in body
headers, _ = expect_response(FRONT + "/reject-http", 302)
assert headers["Location"] == "http://127.0.0.1:19443/login"
print("PASS: verified TLS, HTTPS cross-origin and same-origin sign-in, callback replay blocked, logout, insecure redirect fixture")
