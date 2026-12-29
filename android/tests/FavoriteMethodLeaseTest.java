package dev.aivexus.adskill;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
public class FavoriteMethodLeaseTest {
    private static final String ORIGINAL="https://reader.example.org/", SOURCE=ORIGINAL+"catalogo/collezione-estate",
            TARGET=ORIGINAL+"news/public-story", DOC="11111111-1111-1111-1111-111111111111",
            NEXT="22222222-2222-2222-2222-222222222222", NONCE="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private static void check(boolean value,String label){if(!value)throw new AssertionError(label);}
    private static String hash(String target)throws Exception{
        byte[] raw=MessageDigest.getInstance("SHA-256").digest((NONCE+"\0"+target).getBytes(StandardCharsets.UTF_8));
        StringBuilder out=new StringBuilder();for(byte b:raw)out.append(String.format("%02x",b&255));return out.toString();
    }
    private static FavoriteMethodLease ready(){
        var x=new FavoriteMethodLease(1,2,3,4,ORIGINAL,SOURCE,DOC,NONCE);
        check(x.arm(NONCE,4),"arm");return x;
    }
    private static FavoriteMethodLease pending(){
        var x=ready();check(x.begin(1,2,3,4,DOC,SOURCE,TARGET,true,100),"native pending");return x;
    }
    public static void main(String[] args)throws Exception{
        for(boolean methodFirst:new boolean[]{true,false}){
            var x=pending();
            if(methodFirst){
                check(x.receipt(1,2,4,NONCE,hash(TARGET),101),"method proof");
                check(x.take(1,2,4,TARGET,NEXT,101)==null,"no commit yet");
                check(x.commit(1,2,4,4,TARGET,NEXT,102),"exact new doc");
            }else{
                check(x.commit(1,2,4,4,TARGET,NEXT,101),"exact new doc");
                check(x.commit(1,2,4,4,TARGET,NEXT,101),"identical native resume callback idempotent");
                check(x.take(1,2,4,TARGET,NEXT,101)==null,"no method yet");
                check(x.receipt(1,2,4,NONCE,hash(TARGET),102),"method proof");
            }
            check(TARGET.equals(x.take(1,2,4,TARGET,NEXT,103)),"one valid write");
            check(x.take(1,2,4,TARGET,NEXT,104)==null,"one use");
        }
        var x=ready();check(!x.receipt(1,2,4,NONCE,hash(TARGET),101),"unsolicited receipt denied");
        check(!x.begin(1,2,3,4,DOC,SOURCE,TARGET,true,102),"early receipt invalidated");
        x=ready();check(!x.begin(1,2,3,4,DOC,SOURCE,TARGET,false,100),"no gesture denied");
        x=ready();check(!x.begin(1,2,3,4,DOC,SOURCE,TARGET+"?token=synthetic",true,100),"unsafe point");
        x=ready();check(!x.begin(1,2,3,4,DOC,SOURCE,ORIGINAL+"chat/thread",true,100),"AI route");
        x=ready();check(!x.begin(1,2,3,5,DOC,SOURCE,TARGET,true,100),"wrong tab");
        x=pending();check(!x.receipt(2,2,4,NONCE,hash(TARGET),101),"wrong favorite");
        x=pending();check(!x.receipt(1,3,4,NONCE,hash(TARGET),101),"changed selection");
        x=pending();check(!x.receipt(1,2,4,NONCE,hash(SOURCE),101),"mismatch hash");
        x=pending();check(!x.commit(1,2,4,4,TARGET,DOC,101),"same document denied");
        x=pending();check(!x.commit(1,2,3,4,TARGET,NEXT,101),"stale generation denied");
        x=pending();check(x.commit(1,2,4,4,TARGET,NEXT,101),"first doc");
        check(!x.commit(1,2,5,4,TARGET,NEXT,102),"changed generation cannot reuse native doc");
        x=pending();check(x.commit(1,2,4,4,TARGET,NEXT,101),"first doc");
        check(!x.commit(1,2,4,4,TARGET,"33333333-3333-3333-3333-333333333333",102),"changed doc invalidates");
        x=pending();check(!x.receipt(1,2,4,NONCE,hash(TARGET),20101),"deadline");
        x=pending();check(x.receipt(1,2,4,NONCE,hash(TARGET),101),"first receipt");
        check(!x.receipt(1,2,4,NONCE,hash(TARGET),102),"ambiguous duplicate");
        x=pending();x.invalidate();check(!x.receipt(1,2,4,NONCE,hash(TARGET),101),"reset/redirect/background invalidate");
        x=pending();check(x.commit(1,2,4,4,TARGET,NEXT,101),"native commit without method");
        check(x.take(1,2,4,TARGET,NEXT,102)==null,"unknown method cannot replay");
        System.out.println("PASS: pending native gesture + exact salted GET + distinct committed document, either completion order, one-use, stale/opaque/tab/time/reset denied");
    }
}
