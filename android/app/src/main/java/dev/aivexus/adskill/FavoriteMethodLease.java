package dev.aivexus.adskill;

import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;

/** Single-use in-memory receipt for one explicitly selected favorite navigation.
 * Caller must bind exact native session/profile/selection and verify actual browser document.
 * Does not persist anything and never treats an address or user gesture as proof of HTTP GET. */
public final class FavoriteMethodLease {
    private static final long REQUEST_TIMEOUT_MS = 20_000;
    private static final String DOCUMENT = "[0-9a-fA-F-]{36}";
    private final long favorite, selection, sourceGeneration;
    private final int tab;
    private final String origin, source, sourceDoc, nonce;
    private boolean armed, invalid;
    private String pending, digest, commitDoc;
    private long deadline, commitGeneration=-1;

    public FavoriteMethodLease(long favorite,long selection,long sourceGeneration,int tab,
            String original,String source,String sourceDoc,String nonce) {
        this.favorite=favorite;this.selection=selection;this.sourceGeneration=sourceGeneration;
        this.tab=tab;this.origin=FavoriteAutomaticPoint.origin(original);this.source=source;
        this.sourceDoc=sourceDoc;this.nonce=nonce;
        invalid=favorite<=0||tab<0||origin==null||!origin.equals(FavoriteAutomaticPoint.origin(source))
                ||sourceDoc==null||!sourceDoc.matches(DOCUMENT)||nonce==null||!nonce.matches("[0-9a-f]{32}");
    }
    public boolean arm(String nonce,int tab) {
        if(invalid||armed||!this.nonce.equals(nonce)||this.tab!=tab){invalidate();return false;}
        armed=true;return true;
    }
    public boolean readyForNativeBegin(){return armed&&!invalid&&pending==null;}
    public boolean begin(long favorite,long selection,long generation,int tab,String document,
            String from,String to,boolean deliberate,long now) {
        if(invalid||!armed||pending!=null||!deliberate||now<0||now>Long.MAX_VALUE-REQUEST_TIMEOUT_MS
                ||this.favorite!=favorite||this.selection!=selection||sourceGeneration!=generation
                ||this.tab!=tab||!sourceDoc.equals(document)||!source.equals(from)||source.equals(to)
                ||!origin.equals(FavoriteAutomaticPoint.origin(to))) {invalidate();return false;}
        pending=to;digest=sha(nonce,to);deadline=now+REQUEST_TIMEOUT_MS;
        if(digest==null){invalidate();return false;}
        return true;
    }
    private boolean alive(long favorite,long selection,int tab,long now) {
        if(invalid||!armed||pending==null||now<deadline-REQUEST_TIMEOUT_MS||now>deadline
                ||this.favorite!=favorite||this.selection!=selection||this.tab!=tab) {
            invalidate();return false;
        }
        return true;
    }
    private boolean verified;
    /** Receipt cannot predate the native deliberate request. If platform ordering makes that
     * impossible we fail closed rather than align two different requests by a guessed URL. */
    public boolean receipt(long favorite,long selection,int tab,String nonce,String digest,long now) {
        if(!alive(favorite,selection,tab,now)||verified||!this.nonce.equals(nonce)
                ||!this.digest.equals(digest)) {invalidate();return false;}
        verified=true;return true;
    }
    /** Called only after exact foreground native new-document proof; not a history callback. */
    public boolean commit(long favorite,long selection,long generation,int tab,String actual,String document,long now) {
        if(!alive(favorite,selection,tab,now)||generation<=sourceGeneration
                ||!pending.equals(actual)||document==null||!document.matches(DOCUMENT)||sourceDoc.equals(document)) {
            invalidate();return false;
        }
        // Activity resume can deliver the already verified exact same native document again.
        // Accept only byte-identical identity/generation; another commit invalidates the lease.
        if(commitDoc!=null) {
            if(commitGeneration==generation&&commitDoc.equals(document))return true;
            invalidate();return false;
        }
        commitDoc=document;commitGeneration=generation;return true;
    }
    /** Caller rechecks currently visible session, exact committed document and opt-in revision. */
    public String take(long favorite,long selection,int tab,String actual,String document,long now) {
        if(!alive(favorite,selection,tab,now))return null;
        if(!verified||commitDoc==null)return null;
        if(!pending.equals(actual)||!commitDoc.equals(document)){invalidate();return null;}
        String result=pending;invalidate();return result;
    }
    public void invalidate(){invalid=true;armed=false;pending=null;digest=null;commitDoc=null;commitGeneration=-1;verified=false;deadline=0;}
    private static String sha(String nonce,String value) {
        try {
            byte[] bytes=MessageDigest.getInstance("SHA-256").digest((nonce+"\0"+value).getBytes(StandardCharsets.UTF_8));
            StringBuilder out=new StringBuilder(bytes.length*2);
            final String alphabet="0123456789abcdef";
            for(byte b:bytes){int n=b&255;out.append(alphabet.charAt(n>>>4)).append(alphabet.charAt(n&15));}
            return out.toString();
        } catch (java.security.NoSuchAlgorithmException impossible){return null;}
    }
}
