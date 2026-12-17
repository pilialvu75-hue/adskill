package dev.aivexus.geckoprobe;

final class PublicTrackerGrantCheck {
    private static final String DOC = "https://www.mozilla.org/inside/";
    private static final String NEXT = "https://support.mozilla.org/article";
    private static final String ID = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
    private static final String BAD = "aaaaaaaa-bbbb-cccc-dddd-000000000000";
    private static final String TARGET = "https://www.google-analytics.com/collect";
    static PublicTrackerGrant.Event event(String doc, String id, int tab, String target,
            int frame, int parent, boolean priv, boolean redirected) {
        return new PublicTrackerGrant.Event(tab,id,doc,doc,target,"GET","image",frame,parent,priv,redirected);
    }
    public static void main(String[] args) {
        Object session = new Object(), other = new Object();
        var policy = new PublicTrackerGrant(session);
        var commit = new PublicTrackerGrant.Commit(session,1,3,ID,DOC,true);
        policy.committed(commit);
        var e = event(DOC,ID,3,TARGET+"?synthetic=redacted",0,-1,false,false);
        check(policy.admit(session,e)==null);
        check(!policy.enable(other,commit));
        check(policy.enable(session,commit));
        check(policy.admit(other,e)==null);
        var admitted = policy.admit(session,e);
        check(admitted!=null && TARGET.equals(admitted.target()));
        check(policy.admit(session,event(DOC,BAD,3,TARGET,0,-1,false,false))==null);
        check(policy.admit(session,event(DOC,ID,4,TARGET,0,-1,false,false))==null);
        check(policy.admit(session,event(DOC,ID,3,TARGET,1,0,false,false))==null);
        check(policy.admit(session,event(DOC,ID,3,TARGET,0,-1,true,false))==null);
        check(policy.admit(session,event(DOC,ID,3,TARGET,0,-1,false,true))==null);
        check(policy.admit(session,event(DOC,ID,3,TARGET+"/extra",0,-1,false,false))==null);
        check(policy.admit(session,event(DOC,ID,3,"https://www.google-analytics.com.attacker.invalid/collect",0,-1,false,false))==null);
        check(policy.admit(session,new PublicTrackerGrant.Event(3,ID,DOC,DOC,TARGET,"POST","image",0,-1,false,false))==null);
        check(policy.admit(session,new PublicTrackerGrant.Event(3,ID,DOC,DOC,TARGET,"GET","script",0,-1,false,false))==null);
        check(policy.admit(session,new PublicTrackerGrant.Event(3,ID,DOC,NEXT,TARGET,"GET","image",0,-1,false,false))==null);
        policy.navigationChanged();
        check(!policy.current(session,admitted));
        var next = new PublicTrackerGrant.Commit(session,2,3,BAD,NEXT,true);
        policy.committed(next);
        check(policy.admit(session,event(NEXT,BAD,3,TARGET,0,-1,false,false))==null);
        var auth = new PublicTrackerGrant.Commit(session,3,3,BAD,"https://support.mozilla.org/oauth2/callback",true);
        policy.committed(auth);
        check(!policy.enable(session,auth));
        policy.revoke();
        check(!policy.current(session,admitted));
        System.out.println("Public tracker grant: exact opt-in, current top document, origin isolation and query minimization");
    }
    static void check(boolean expected) { if (!expected) throw new AssertionError("unsafe grant decision"); }
}
