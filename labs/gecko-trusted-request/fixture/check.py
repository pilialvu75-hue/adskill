"""Assert trusted Gecko renderer fields; accept standard JSON escaping."""
import json
import sys
from pathlib import Path

events = {}
for line in Path(sys.argv[1]).read_text().splitlines():
    marker = "ADSKILL_GECKO: "
    if marker not in line:
        continue
    info = line.split(marker, 1)[1]
    if info.startswith("{"):
        entry = json.loads(info)
        events[entry["case"]] = entry
    else:
        print(info)
for case in ["/page", "/script.js", "/image", "/frame", "/frame.js", "/hop", "/final.js", "/denied.js", "/denied-exception.js"]:
    assert case in events, (case, "missing")
    print(json.dumps(events[case], sort_keys=True))
    assert events[case]["tab"] == "stable", (case, "tab")
    assert events[case]["privateFlag"] == "false", (case, "privateFlag")
assert events["/page"]["type"] == "main_frame"
assert events["/page"]["origin"] == events["/page"]["document"] == "missing"
for case, kind in [("/script.js", "script"), ("/image","image")]:
    row = events[case]
    assert row["origin"] == row["document"] == row["frame"] == "top"
    assert row["parent"] == "none" and row["type"] == kind
assert events["/frame"]["type"] == "sub_frame"
assert events["/frame.js"]["origin"] == events["/frame.js"]["document"] == events["/frame.js"]["frame"] == "child"
assert events["/frame.js"]["parent"] == "parent"
assert not events["/hop"]["redirected"] and events["/final.js"]["redirected"]
