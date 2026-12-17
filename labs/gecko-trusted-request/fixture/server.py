import http.server, ssl, threading
import pathlib, sys, json, re

video = pathlib.Path(sys.argv[3]).read_bytes()
assert 0 < len(video) <= 1024 * 1024
player = """<button type="button" id="start-video" hidden>Riproduci video di prova</button>
<video width="160" height="90" playsinline preload="none"></video>
<script>
const v = document.querySelector("video");
let analyser = null, samples = null, audioReported = false;
document.querySelector("#start-video").addEventListener("click", async () => {
    try {
        const ctx = new AudioContext();
        analyser = ctx.createAnalyser();
        samples = new Float32Array(analyser.fftSize);
        const quiet = ctx.createGain();
        quiet.gain.value = 0;
        ctx.createMediaElementSource(v).connect(analyser).connect(quiet).connect(ctx.destination);
        ctx.resume().catch(() => { fetch("/audio-unavailable"); });
    } catch (_) { fetch("/audio-unavailable"); }
    v.src = "/playback.mp4";
    try { await v.play(); } catch (_) { fetch("/media-error"); }
}, {once:true});
v.addEventListener("error", () => { fetch("/media-error"); });
let playing = false, reported = false;
v.addEventListener("playing", () => { playing = true; });
v.addEventListener("timeupdate", () => {
    if (!audioReported && analyser && samples && playing && !v.paused) {
        analyser.getFloatTimeDomainData(samples);
        if (samples.some(value => Math.abs(value) > 0.015)) {
            audioReported = true;
            fetch("/decoded-audio-samples");
        }
    }
    if (!reported && playing && !v.paused && v.currentTime >= 0.75) {
        reported = true;
        fetch("/media-proof", {method:"POST", headers:{"Content-Type":"application/json"},
            body:JSON.stringify({time:v.currentTime, width:v.videoWidth, height:v.videoHeight})});
    }
});
</script>"""

class Handler(http.server.BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        case = self.path if self.path in {"/page","/script.js","/image","/frame","/frame.js","/hop","/final.js","/denied.js","/denied-exception.js"} else "other"
        print(case, flush=True)

    def do_POST(self):
        if self.path != "/media-proof":
            self.send_error(404)
            return
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length < 256:
                self.send_error(400)
                return
            proof = json.loads(self.rfile.read(length))
            assert proof["width"] == 160 and proof["height"] == 90
            assert 0.75 <= proof["time"] <= 4
        except (ValueError, KeyError, TypeError, AssertionError):
            self.send_error(400)
            return
        print("MEDIA_PLAYING_160x90_TIME_ADVANCING", flush=True)
        self.send_response(204)
        self.end_headers()

    def send_video(self):
        start, end = 0, len(video) - 1
        byte_range = self.headers.get("Range")
        if byte_range is not None:
            match = re.fullmatch(r"bytes=(\d+)-(\d*)", byte_range)
            if not match:
                self.send_error(416)
                return
            start = int(match[1])
            end = min(int(match[2]) if match[2] else end, end)
            if not start <= end:
                self.send_error(416)
                return
        self.send_response(206 if byte_range else 200)
        if byte_range:
            self.send_header("Content-Range", f"bytes {start}-{end}/{len(video)}")
        self.send_header("Content-Type", "video/mp4")
        self.send_header("Accept-Ranges", "bytes")
        self.send_header("Content-Length", str(end-start+1))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(video[start:end+1])
        print("MEDIA_BYTES_SERVED", flush=True)

    def do_GET(self):
        if self.path == "/playback.mp4":
            self.send_video()
            return
        if self.path in {"/media-ready", "/media-error", "/audio-unavailable", "/decoded-audio-samples"}:
            print(self.path, flush=True)
            self.send_response(204)
            self.end_headers()
            return
        collector = "https://localhost:18444"
        snippets = {
            "/page": ("text/html", '<body>ADS Kill controlled HTTPS fixture<script>setTimeout(async () => {'
                'for (const path of ["/denied.js","/denied-exception.js","/script.js","/hop"]) {'
                'await new Promise(resolve => {'
                'const node = document.createElement("script"); node.onload = node.onerror = resolve;'
                'node.src = "https://localhost:18444" + path; document.body.append(node);'
                '});}'
                'document.querySelector("#start-video").hidden=false; fetch("/media-ready");'
                'const image = new Image(); image.src="https://localhost:18444/image"; document.body.append(image);'
                'const frame = document.createElement("iframe"); frame.src="https://localhost:18444/frame"; document.body.append(frame);'
                '}, 2300);</script>' + player + '</body>'),
            "/frame": ("text/html", '<script src="/frame.js"></script>'),
            "/image": ("image/svg+xml", '<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1"/>'),
        }
        if self.path == "/hop":
            self.send_response(302)
            self.send_header("Location", "/final.js")
            self.send_header("Content-Length", "0")
            self.end_headers()
            return
        media, body = snippets.get(self.path, ("text/javascript", "void 0;"))
        self.send_response(200)
        self.send_header("Content-Type", media)
        self.send_header("Content-Length", str(len(body.encode())))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body.encode())

ctx = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
ctx.load_cert_chain(sys.argv[1], sys.argv[2])
for port in [18443, 18444]:
    server = http.server.ThreadingHTTPServer(("127.0.0.1", port), Handler)
    server.socket = ctx.wrap_socket(server.socket, server_side=True)
    threading.Thread(target=server.serve_forever, daemon=True).start()
threading.Event().wait()
