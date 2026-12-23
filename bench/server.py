"""Try any PC agent on the same five tasks: python bench/server.py, then open http://127.0.0.1:8124
Python only, nothing to install. The page starts the clock when you copy the request; the result is checked here."""
import http.server, json, os, time, urllib.parse

HERE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "pages")
B = "http://127.0.0.1:8124"
TASKS = {
    "form": f"Open {B}/order?run=tea in the browser, enter the name Ada Rossi and the city Torino, choose size Large, tick Gift wrap and press Save order.",
    "table": f"Open {B}/table in the browser and tell me which city has the most visitors, and how many.",
    "calc": "Open the Calculator app and compute 347 times 29.",
    "shop": f"Open {B}/shop in the browser. The teas are on two pages. Find the cheapest tea that is in stock, then use the order form to order 3 of it with Express delivery and the note Ring twice, and press Save order.",
    "shapes": f"Open {B}/shapes in the browser. In the picture, click the green triangle, then the blue star.",
}
PAGES = {"/order": "form", "/table": "table", "/shop": "shop", "/shop/order": "shop-order", "/shapes": "shapes"}
state = dict(task=None, start=0.0, clicks=[], log=[])


def finish(ok, what=""):
    if state["task"]:
        state["log"].append(f"{state['task']}: {'right' if ok else 'WRONG'} after {time.time() - state['start']:.1f} s {what}")
        print(state["log"][-1], flush=True)
        state["task"] = None


def home():
    rows = "".join(f"<p><b>{k}</b><br>{t}<br><button onclick=\"navigator.clipboard.writeText({json.dumps(t).replace(chr(34), '&quot;')});fetch('/start?t={k}')\">Copy and start the clock</button></p>" for k, t in TASKS.items())
    return f"""<!doctype html><meta charset=utf-8><title>Agent benchmark</title><body style="font:16px sans-serif;max-width:760px;margin:30px auto">
<h1>Same five tasks for any PC agent</h1><p>Copy a request, paste it into the agent. Forms and shapes stop the clock by themselves.
For the table and the calculator press the button when the agent has finished: right answers are Matera 9417 and 10063.</p>{rows}
<p><button onclick="fetch('/stop?ok=1').then(()=>location.reload())">Finished, right</button> <button onclick="fetch('/stop').then(()=>location.reload())">Finished, wrong</button> <button onclick="location.reload()">Show results</button></p><pre>{chr(10).join(state['log'])}</pre>"""


class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        u = urllib.parse.urlparse(self.path)
        q = dict(urllib.parse.parse_qsl(u.query, keep_blank_values=True))
        body = None
        if u.path == "/":
            body = home().encode()
        elif u.path in PAGES:
            with open(os.path.join(HERE, PAGES[u.path] + ".html"), "rb") as f:
                body = f.read()
        elif u.path == "/start" and q.get("t") in TASKS:
            state.update(task=q["t"], start=time.time(), clicks=[])
        elif u.path == "/stop":
            finish("ok" in q)
        elif u.path == "/done" and q.get("run") == "shop":
            finish((q.get("n"), q.get("q"), q.get("d"), q.get("m")) == ("Chamomile", "3", "Express", "Ring twice"))
        elif u.path == "/done":
            finish((q.get("n"), q.get("c"), q.get("s"), q.get("g")) == ("Ada Rossi", "Torino", "large", "true"))
        elif u.path == "/click":
            state["clicks"].append(q.get("s"))
            if len(state["clicks"]) == 2:
                finish(state["clicks"] == ["green triangle", "blue star"], str(state["clicks"]))
        self.send_response(200 if body else 204)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(body or b"")))
        self.end_headers()
        self.wfile.write(body or b"")

    def log_message(self, *_):
        pass


if __name__ == "__main__":
    print("Open " + B, flush=True)
    http.server.ThreadingHTTPServer(("127.0.0.1", 8124), Handler).serve_forever()
