"""Exactly two GETs to the reviewed immutable public text source; no site visits."""
import pathlib, os, sys,time
from source_probe import *
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]/"brave-list-update-qa"))
from update_model import Native, qualify, Rejected as EngineRejected, SOURCE, AD
from test_source_probe import FIX
if __name__=="__main__":
    now=int(time.time())
    c,state=fetch(LIVE_PIN,now)
    assert state=="fresh_200"
    assert c.etag or c.last_modified, "upstream did not supply validator"
    print("SOURCE_FRESH",len(c.body),sha(c.body),"etag_present",bool(c.etag),"last_modified_present",bool(c.last_modified),flush=True)
    d,state=fetch(LIVE_PIN,int(time.time()),c)
    assert state in ("unchanged_304","unchanged_200") and d.body==c.body
    print("SOURCE_CONDITIONAL",state,"bytes_equal",True,flush=True)
    classes=audit_rules(d.body)
    print("SOURCE_RULE_CLASS_COUNTS",classes,flush=True)
    assert classes["cosmetic_or_scriptlet"]>0 and classes["redirect_or_rewrite"]>0
    n=Native(os.environ["BRAVE_TEST_LIBRARY"])
    qualify(n,FIX)
    with n.open(FIX) as old:
        try:unexpected=n.open(d.body)
        except EngineRejected:pass
        else:
            unexpected.close()
            raise AssertionError("real mixed list unexpectedly accepted; review boundary")
        assert old.decide(SOURCE,AD)==1 and old.decide(SOURCE,AD,admitted=False)==2
    print("SOURCE_REJECTED_UNSUPPORTED_LAST_GOOD_UNCHANGED",flush=True)
