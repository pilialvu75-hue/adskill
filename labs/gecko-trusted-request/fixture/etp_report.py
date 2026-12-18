from pathlib import Path
import sys
log=Path(sys.argv[1]).read_text()
server=Path(sys.argv[2]).read_text().splitlines()
assert "SETTINGS_MATCH" in log and "SESSION_INITIAL_OFF" in log
assert log.count("SESSION_ON")==2 and log.count("SESSION_OFF")==1
assert server.count("ETP_DONE_BEFORE")==server.count("ETP_DONE_AFTER")==1
assert server.count("ETP_SERVER_MATCH_BEFORE")==1
assert server.count("ETP_SERVER_NEUTRAL_BEFORE")==server.count("ETP_SERVER_NEUTRAL_AFTER")==1
hit=server.count("ETP_SERVER_MATCH_AFTER")
blocked=log.count("NATIVE_BLOCK")
assert hit in (0,1)
print(f"GeckoView ETP session opt-in exercised, unchanged cookie policies; stock classified-host received after opt-in={hit}, native block callbacks={blocked}; neutral before/after=1/1.")
if not hit and blocked:
    print("OBSERVED: stock Gecko classified and canceled the controlled TLS request; no real tracker was contacted.")
else:
    print("NOT DEMONSTRATED: build/API/session proof only; no confirmed stock Gecko network cancellation in the isolated profile.")
