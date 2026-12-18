from pathlib import Path
import re, sys
s=Path(sys.argv[1]).read_text()
rows=sorted((int(seq),event,tag,reused=="true",exact=="true")
  for event,tag,seq,reused,exact in re.findall(r"history_stage=(\w+) tag=([AB]) seq=(\d+) reused=(true|false) exact=(true|false)",s))
assert sum("shadow_would=true phase=0" in l for l in s.splitlines())==1
assert sum("shadow_would=false phase=0" in l for l in s.splitlines())==2
a=next(r for r in rows if r[1:3]==("commit","A"))
b0=next(r for r in rows if r[0]>a[0] and r[1:3]==("start","B"))
b1=next(r for r in rows if r[0]>b0[0] and r[1:3]==("commit","B"))
after=[r for r in rows if r[0]>b1[0] and r[2]=="A"]
print("Redacted browser event sequence:",rows)
print("Actual page href emitted start then commit; shadow denied on destination and after Back.")
if not any(r[1]=="persisted" for r in after):
 print("BFCache not observed; no guarantee for returning to a reused document.")
elif any(r[1]=="persisted" and r[3] and r[4] and
       any(a[1]=="start" and a[0]<r[0] for a in after) and
       any(a[1]=="commit" and a[3] and a[0]<r[0] for a in after) for r in after):
 print("Trusted BFCache restore matched original doc and browser start/commit sequence; no automatic re-grant.")
else:
 print("BFCache observed but event ordering or active frame proof was incomplete; no automatic re-grant.")
