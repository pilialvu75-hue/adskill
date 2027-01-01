import json,os,pathlib,tempfile,unittest
from update_model import (Native,Authority,Store,Rejected,InjectedCrash,canonical,digest,
    BASE_SOURCE,BASE_LICENSE,ALLOW,BLOCK,DENY,SOURCE,AD,generation_name)

NOW=1_000_000
BASE=b"||ads.example.net^$third-party,image,script,subdocument\n@@||ads.example.net/essential.png$image,third-party\n"
SECOND=BASE+b"||trackers.example.net^$third-party,script\n"
THIRD=SECOND+b"||newads.example.net^$third-party,image\n"
TRACK="https://trackers.example.net/track.js"
NEWAD="https://newads.example.net/ad.png"
def manifest(v,rules,expires=NOW+500,**changes):
    obj={"schema":1,"source":BASE_SOURCE,"license":BASE_LICENSE,"format":"abp-network-lab",
         "version":v,"issued":NOW-100,"expires":expires,"bytes":len(rules),"sha256":digest(rules)}
    obj.update(changes)
    return canonical(obj)

class UpdateTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.native=Native(os.environ["BRAVE_TEST_LIBRARY"])
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory()
        self.root=pathlib.Path(self.temp.name)
        self.m1=manifest(1,BASE,expires=NOW+1000)
        self.m2=manifest(2,SECOND,expires=NOW+800)
        self.m3=manifest(3,THIRD,expires=NOW+300)
        self.pins={1:digest(self.m1),2:digest(self.m2),3:digest(self.m3)}
        self.s=self.reopen()
    def tearDown(self):self.temp.cleanup()
    def reopen(self,now=NOW):
        return Store(self.root,Authority(self.pins),self.native,self.m1,BASE,now)
    def decision(self,store,target,resource=1,now=NOW):
        engine,version,source=store.current(now)
        self.assertIsNotNone(engine)
        with engine:return (engine.decide(SOURCE,target,resource),version,source)
    def test_valid_authenticated_update_uses_actual_engine_and_restart(self):
        self.assertEqual(self.decision(self.s,TRACK,2),(ALLOW,1,"bundled"))
        self.assertEqual(self.s.apply(self.m2,SECOND,NOW),2)
        self.assertEqual(self.decision(self.s,TRACK,2),(BLOCK,2,"active"))
        self.assertEqual(self.decision(self.reopen(),TRACK,2),(BLOCK,2,"active"))
        print("UPDATE_PASS authenticated_manifest_actual_engine_and_restart")
    def test_untrusted_or_changed_manifest_cannot_replace(self):
        self.s.apply(self.m2,SECOND,NOW);old=self.s.pointer.read_bytes()
        malicious=manifest(3,THIRD+b"||content.example.org^$third-party,image\n")
        with self.assertRaisesRegex(Rejected,"manifest_auth"):self.s.apply(malicious,THIRD+b"||content.example.org^$third-party,image\n",NOW)
        with self.assertRaisesRegex(Rejected,"manifest_auth"):self.s.apply(manifest(9,THIRD),THIRD,NOW)
        self.assertEqual(self.s.pointer.read_bytes(),old)
        self.assertEqual(self.decision(self.s,TRACK,2),(BLOCK,2,"active"))
        print("UPDATE_PASS independent_manifest_auth_rejects_recomputed_untrusted_hash")
    def test_hash_size_and_policy_gate_keep_last_good(self):
        self.s.apply(self.m2,SECOND,NOW);old=self.s.pointer.read_bytes()
        corrupt=THIRD[:-2]+b"xx"
        self.assertEqual(len(corrupt),len(THIRD))
        with self.assertRaisesRegex(Rejected,"list_hash"):self.s.apply(self.m3,corrupt,NOW)
        with self.assertRaisesRegex(Rejected,"list_size"):self.s.apply(self.m3,THIRD[:-1],NOW)
        self.assertEqual(self.s.pointer.read_bytes(),old)
        for version,fields in [(4,{"source":"unknown"}),(5,{"license":"UNREVIEWED"}),(6,{"format":"scriptlet"}),(7,{"expires":NOW-1})]:
            m=manifest(version,THIRD,**fields)
            self.pins[version]=digest(m)
            candidate=self.reopen()
            with self.assertRaises(Rejected):candidate.apply(m,THIRD,NOW)
            self.assertEqual(candidate.pointer.read_bytes(),old)
        print("UPDATE_PASS hash_size_source_license_format_expiry_fail_closed")
    def test_parse_and_false_positive_corpus_reject_real_engine_candidate(self):
        self.s.apply(self.m2,SECOND,NOW);old=self.s.pointer.read_bytes()
        bad_parse=BASE+b"||unsafe.example.net^$third-party,redirect=unsafe\n"
        bad_corpus=BASE+b"||content.example.org^$third-party,image\n"
        for version,rules,reason in [(4,bad_parse,"engine_parse"),(5,bad_corpus,"qualification")]:
            m=manifest(version,rules);self.pins[version]=digest(m)
            candidate=self.reopen()
            with self.assertRaisesRegex(Rejected,reason):candidate.apply(m,rules,NOW)
            self.assertEqual(candidate.pointer.read_bytes(),old)
        print("UPDATE_PASS parse_and_actual_matcher_false_positive_rejected")
    def test_interruption_before_atomic_pointer_keeps_last_good(self):
        self.s.apply(self.m2,SECOND,NOW);old=self.s.pointer.read_bytes()
        with self.assertRaises(InjectedCrash):self.s.apply(self.m3,THIRD,NOW,inject_crash_before_pointer=True)
        self.assertEqual(self.s.pointer.read_bytes(),old)
        self.assertEqual(self.decision(self.reopen(),NEWAD),(ALLOW,2,"active"))
        self.assertEqual(self.decision(self.reopen(),TRACK,2),(BLOCK,2,"active"))
        resumed=self.reopen()
        self.assertEqual(resumed.apply(self.m3,THIRD,NOW),3)
        self.assertEqual(self.decision(resumed,NEWAD),(BLOCK,3,"active"))
        print("UPDATE_PASS interrupted_stage_keeps_previous_pointer_then_exact_retry")
    def test_corrupt_active_generation_rolls_back_without_replay(self):
        self.s.apply(self.m2,SECOND,NOW);self.s.apply(self.m3,THIRD,NOW)
        ref=self.s.state["active"]
        path=self.s.generations/generation_name(ref)/"filters.txt"
        path.write_bytes(b"corrupt")
        recovered=self.reopen()
        self.assertEqual(self.decision(recovered,TRACK,2),(BLOCK,2,"rollback"))
        self.assertEqual(recovered.state["high_version"],3)
        self.assertEqual(self.decision(recovered,NEWAD),(ALLOW,2,"active"))
        with self.assertRaisesRegex(Rejected,"nonmonotonic_version"):recovered.apply(self.m2,SECOND,NOW)
        with self.assertRaisesRegex(Rejected,"nonmonotonic_version"):recovered.apply(self.m3,THIRD,NOW)
        print("UPDATE_PASS corrupt_active_rollback_high_water_prevents_replay")
    def test_offline_expiry_or_not_modified_does_not_extend_validity(self):
        self.s.apply(self.m2,SECOND,NOW);self.s.apply(self.m3,THIRD,NOW)
        self.assertEqual(self.decision(self.s,TRACK,2,now=NOW+301),(BLOCK,2,"rollback"))
        self.assertEqual(self.decision(self.s,TRACK,2,now=NOW+801),(ALLOW,1,"bundled"))
        engine,version,status=self.s.current(NOW+1001)
        self.assertEqual((engine,version,status),(None,None,"ad_fail_open"))
        self.assertEqual(self.native.decide(None,SOURCE,AD,1,False),DENY)
        self.assertEqual(self.native.decide(None,SOURCE,AD),ALLOW)
        print("UPDATE_PASS expiry_fallback_bundle_then_ad_fail_open_no_browser_bypass")
    def test_corrupt_pointer_fallback_blocks_new_updates_until_recovery(self):
        self.s.apply(self.m2,SECOND,NOW)
        self.s.pointer.write_bytes(b'{"schema":1,"high_version":1,"high_version":1}')
        recovered=self.reopen()
        self.assertFalse(recovered.state_valid)
        self.assertEqual(self.decision(recovered,TRACK,2),(ALLOW,1,"bundled"))
        with self.assertRaisesRegex(Rejected,"pointer_recovery_required"):recovered.apply(self.m3,THIRD,NOW)
        print("UPDATE_PASS corrupt_pointer_fallback_no_reset_high_water")
    def test_duplicate_manifest_key_rejected_even_with_pin(self):
        duplicate=self.m2.replace(b'"schema":1',b'"schema":1,"schema":1')
        self.pins[2]=digest(duplicate)
        with self.assertRaises(Rejected):self.reopen().apply(duplicate,SECOND,NOW)
        print("UPDATE_PASS duplicate_manifest_field_rejected")

if __name__=="__main__":unittest.main(verbosity=2)
