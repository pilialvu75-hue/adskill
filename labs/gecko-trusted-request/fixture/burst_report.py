"""Only timings and counts; no values from web requests."""
from pathlib import Path
import re
import sys, os
data=Path(sys.argv[1]).read_text()
hits=Path(sys.argv[2]).read_text().splitlines()
fail_open=hits.count("COLLECTOR_GET")-12
neutral=hits.count("NEUTRAL_GET")-12
java=[tuple(map(int,x[:5]))+(x[5],) for x in re.findall(r"q=(\d+) jni=(\d+) cpu=(\d+) ui=(\d+) verdict=(-?\d+) valid=(true|false)",data)]
rust=[tuple(map(int,x)) for x in re.findall(r"code=(\d+) wall=(\d+) cpu=(\d+)",data)]
full=data.count("queue_full")
assert "ADSKILL_BURST_JAVA: ready" in data or "ADSKILL_BURST_JAVA : ready" in data
assert java and rust and 0 <= fail_open <= 40 and neutral == 40, (len(java),len(rust),fail_open,neutral)
print(f"Variant={os.environ.get('ADSKILL_BURST_VARIANT')} trial={os.environ.get('ADSKILL_BURST_TRIAL')} joined={data.count('joined')} valid_block={sum(j[4]==1 and j[5]=='true' for j in java)}")
print(f"BURST requests=40 allowlisted collector reached proxy={fail_open}; neutral reached proxy={neutral}; queue-full={full}")
for verdict in (-1,0,1):
    rows=[j for j in java if j[4]==verdict]
    print(f"JNI verdict={verdict} count={len(rows)}; max queue/JNI wall/JNI CPU/UI post (us):",
          [max((j[i] for j in rows), default=0) for i in range(4)])
for code in (1,2,3):
    rows=[r for r in rust if r[0]==code]
    print(f"Rust code={code} count={len(rows)} max wall/cpu (us):",
          [max((r[i] for r in rows), default=0) for i in range(1,3)])
assert sum(j[5]=="true" for j in java) > 0
# Diagnostic intentionally observes fail-open, not a new acceptance threshold.

if os.environ.get("ADSKILL_BURST_VARIANT") == "stages":
    rows=[tuple(map(int,x)) for x in re.findall(
        r"pre=(-?\d+) native=(-?\d+) post=(-?\d+) timer=(-?\d+) winner=(\d+) returned=(\d+) terminal=(\d+) nativeBlock=(\d+)",data)]
    assert len(rows)==40, f"Gecko timing rows={len(rows)}, expected 40"
    for name,col in (("preFrame",0),("nativeMessage",1),("postFrame",2),("timer",3)):
        vals=sorted(row[col] for row in rows if row[col]>=0)
        maxi=vals[-1] if vals else 0
        med=vals[len(vals)//2] if vals else 0
        print(f"GECKO {name}: n={len(vals)} median_us={med} max_us={maxi}")
    print("GECKO winner_decision={} winner_timeout={} returned_cancel={} terminal_completed={} terminal_error={} native_block={}".format(
        sum(row[4]==1000 for row in rows),sum(row[4]==2000 for row in rows),sum(row[5]==1000 for row in rows),
        sum(row[6]==1000 for row in rows),sum(row[6]==2000 for row in rows),sum(row[7]==1000 for row in rows)))
