"""Synthetic article/media fixtures; passed to the existing closed TLS proxy."""
import re
from pathlib import Path

PAGE = b"""<!doctype html><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Article media QA</title><article>
<h1>Notizia sintetica QA</h1>
<p>Il video e il riquadro di installazione sono elementi separati.</p>
<button id="direct">Riproduci contenuto QA</button>
<button id="staged">Riproduci con introduzione QA</button>
<p id="status" role="status">Pronto QA</p>
<video id="video" controls playsinline preload="none" style="width:95%;max-height:210px"></video>
</article>
<aside aria-label="Riquadro installazione QA" style="position:fixed;bottom:0;background:#eee;padding:8px">
Riquadro installazione QA</aside>
<script>
const video = document.querySelector('#video'), status = document.querySelector('#status');
const buttons = [...document.querySelectorAll('button')], banner = document.querySelector('aside');
let phase = '', mode = '', playing = false;
function report(marker) { return fetch('/qa-article-status/' + marker, {cache:'no-store'}); }
function fail() { status.textContent = 'Errore video QA'; report('ERROR'); }
function play(which) {
  phase = which; playing = false;
  status.textContent = which === 'INTRO' ? 'Introduzione QA' : 'Programma QA';
  video.src = 'https://www.iana.org/qa-clip-' + which.toLowerCase() + '.webm';
  video.play().catch(fail);
}
function start(which) {
  mode = which;
  buttons.forEach(b => b.disabled = true);
  play(which === 'DIRECT' ? 'DIRECT' : 'INTRO');
}
document.querySelector('#direct').onclick = () => start('DIRECT');
document.querySelector('#staged').onclick = () => start('SEQUENCE');
video.addEventListener('playing', () => { playing = true; });
video.addEventListener('error', fail);
video.addEventListener('ended', async () => {
  const box = banner.getBoundingClientRect();
  const ok = playing && video.controls && !video.muted && video.volume > 0 &&
    video.videoWidth > 0 && video.currentTime >= 0.9 && box.width > 0 &&
    box.height > 0 && getComputedStyle(banner).position === 'fixed' &&
    getComputedStyle(banner).visibility !== 'hidden';
  if (!ok) { fail(); return; }
  await report(phase + '_ENDED');
  if (phase === 'INTRO' && mode === 'SEQUENCE') {
    // The fixture plays both files normally; do not skip, seek or modify either.
    play('CONTENT');
  } else {
    status.textContent = 'Fine programma QA';
    buttons.forEach(b => b.disabled = false);
  }
});
</script>"""

CLIPS = {"/qa-clip-direct.webm": "DIRECT", "/qa-clip-intro.webm": "INTRO",
         "/qa-clip-content.webm": "CONTENT"}
STATUS = {"DIRECT_ENDED", "INTRO_ENDED", "CONTENT_ENDED", "ERROR"}


def response(conn, host, path, headers, directory):
    if host == "www.mozilla.org" and path == "/qa-article":
        print("QA_ARTICLE_GET", flush=True)
        send(conn, "200 OK", "text/html", PAGE)
    elif host == "www.mozilla.org" and path.startswith("/qa-article-status/"):
        state = path.rsplit("/", 1)[1]
        if state not in STATUS:
            return False
        print("QA_ARTICLE_" + state, flush=True)
        send(conn, "200 OK", "text/plain", b"")
    elif host == "www.iana.org" and path in CLIPS:
        stage = CLIPS[path]
        body = (Path(directory) / (stage.lower() + ".webm")).read_bytes()
        interval = headers.get(b"range")
        if interval:
            match = re.fullmatch(rb"bytes=(\d+)-(\d*)", interval)
            if not match:
                send(conn, "416 Range Not Satisfiable", "video/webm", b"",
                     "Content-Range: bytes */" + str(len(body)) + "\r\n")
                return True
            start = int(match[1])
            end = min(len(body) - 1, int(match[2]) if match[2] else len(body) - 1)
            if start > end:
                send(conn, "416 Range Not Satisfiable", "video/webm", b"",
                     "Content-Range: bytes */" + str(len(body)) + "\r\n")
                return True
            send(conn, "206 Partial Content", "video/webm", body[start:end+1],
                 f"Accept-Ranges: bytes\r\nContent-Range: bytes {start}-{end}/{len(body)}\r\n")
        else:
            send(conn, "200 OK", "video/webm", body, "Accept-Ranges: bytes\r\n")
        print("QA_ARTICLE_" + stage + "_GET", flush=True)
    else:
        return False
    return True


def send(conn, status, typ, body, extra=""):
    conn.sendall((f"HTTP/1.1 {status}\r\nContent-Type: {typ}\r\n"
                  f"Content-Length: {len(body)}\r\n{extra}"
                  "Cache-Control: no-store\r\nConnection: close\r\n\r\n").encode() + body)
