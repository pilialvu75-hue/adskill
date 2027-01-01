package dev.aivexus.filterprototype;
import java.nio.charset.StandardCharsets;

// Test-only. Same bridge source is compiled for host JVM and Android ARM64.
final class NativeFilter implements AutoCloseable {
    static final int ALLOW=0, BLOCK_AD=1, DENY_PROTECTION=2;
    static {
        System.loadLibrary("aivexus_brave_filter_prototype");
        System.loadLibrary("aivexus_filter_jni");
    }
    static native long createNative(byte[] rules, byte[] allow);
    static native int decideNative(long core, byte[] source, byte[] target,
        int resource, int get, int admitted);
    static native void freeNative(long core);
    private long handle;
    private NativeFilter(long value) {
        if(value==0) throw new IllegalArgumentException("Invalid offline filter candidate");
        handle=value;
    }
    static byte[] bytes(String value) {return value.getBytes(StandardCharsets.UTF_8);}
    static NativeFilter open(String rules,String allow) {return new NativeFilter(createNative(bytes(rules),bytes(allow)));}
    synchronized int decide(String source,String target,int resource,boolean get,boolean admitted){
        if(handle==0) throw new IllegalStateException("Closed test handle");
        return decideNative(handle,bytes(source),bytes(target),resource,get?1:0,admitted?1:0);
    }
    @Override public synchronized void close(){
        long old=handle;handle=0;
        if(old!=0)freeNative(old);
    }
}
