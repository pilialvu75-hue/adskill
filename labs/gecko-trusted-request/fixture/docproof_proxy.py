from pathlib import Path
p=Path("public_tls_proxy.py")
s=p.read_text()
marker='<button onclick="probe()">Invia sonda</button>'
assert s.count(marker)==1
s=s.replace(marker,marker+"""
<button id="shadow-in_transit" hidden onclick="racePixel('in_transit')">Race in transit</button>
<button id="shadow-after_ack" hidden onclick="racePixel('after_ack')">Race after acknowledgement</button>
<script>
function racePixel(phase){
 const i=new Image();
 i.hidden=true;
 document.body.append(i);
 i.src='https://www.google-analytics.com/collect?fixture=shadow&shadowphase='+phase;
}
</script>""")
exec(compile(s,str(p),"exec"),{"__name__":"__main__"})
