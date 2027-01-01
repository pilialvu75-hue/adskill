package dev.aivexus.filterprototype;

public final class NativeFilterTest {
    static void verify(boolean condition,String name) {
        if(!condition)throw new IllegalStateException(name);
        System.out.println("JNI_ABI_PASS "+name);
    }
    public static void main(String[] args) {
        final String rules="||ads.example.net^$third-party,image,script,subdocument\n@@||ads.example.net/essential.png$image,third-party";
        final String source="https://reader.example.com/read/954", target="https://ads.example.net/banner.png";
        try(NativeFilter f=NativeFilter.open(rules,"")) {
            verify(f.decide(source,target,1,true,true)==NativeFilter.BLOCK_AD,"image_block");
            verify(f.decide(source,target,6,true,true)==NativeFilter.BLOCK_AD,"subdocument_block");
            verify(f.decide(source,"https://ads.example.net/essential.png",1,true,true)==NativeFilter.ALLOW,"upstream_exception");
            verify(f.decide(source,"https://ads.example.net/login",1,true,true)==NativeFilter.ALLOW,"protected_route_allow_ad_only");
            verify(f.decide(source,target,1,true,false)==NativeFilter.DENY_PROTECTION,"existing_browser_gate");
            verify(f.decide(source,target,999,true,true)==NativeFilter.ALLOW,"unsupported_type");
            verify(f.decide(source,target,1,false,true)==NativeFilter.ALLOW,"non_get");
            f.close();f.close();
            try {f.decide(source,target,1,true,true);throw new IllegalStateException("used closed handle");}
            catch(IllegalStateException ex){verify(ex.getMessage().equals("Closed test handle"),"closed_handle_rejected");}
        }
        try(NativeFilter f=NativeFilter.open(rules,"https://reader.example.com")){
            verify(f.decide(source,target,1,true,true)==NativeFilter.ALLOW,"exact_origin_allowlist");
            verify(f.decide("https://other.example.com/",target,1,true,true)==NativeFilter.BLOCK_AD,"no_allowlist_inheritance");
            verify(f.decide(source,target,1,true,false)==NativeFilter.DENY_PROTECTION,"allowlist_cannot_override_browser");
        }
        long handle=NativeFilter.createNative(NativeFilter.bytes(rules),null);
        verify(handle!=0,"bounded_empty_allowlist");
        try {
            verify(NativeFilter.decideNative(handle,new byte[4097],NativeFilter.bytes(target),1,1,1)==NativeFilter.ALLOW,"oversize_url_ad_fail_open");
            verify(NativeFilter.decideNative(handle,null,null,1,1,0)==NativeFilter.DENY_PROTECTION,"no_read_on_browser_denial");
            verify(NativeFilter.decideNative(handle,null,null,1,1,1)==NativeFilter.ALLOW,"null_url_ad_fail_open");
        }finally{NativeFilter.freeNative(handle);}
        verify(NativeFilter.createNative(new byte[]{(byte)0xff},null)==0,"invalid_utf8_compile_rejected");
        verify(NativeFilter.createNative(new byte[512*1024+1],null)==0,"oversize_list_rejected");
        verify(NativeFilter.createNative(NativeFilter.bytes("||ads.example.net^$redirect=unsafe"),null)==0,"unsupported_candidate_rejected");
        verify(NativeFilter.decideNative(0,null,null,0,0,0)==NativeFilter.DENY_PROTECTION,"null_engine_browser_denial");
        verify(NativeFilter.decideNative(0,null,null,1,1,1)==NativeFilter.ALLOW,"null_engine_ad_fail_open");
        NativeFilter.freeNative(0);
        System.out.println("PASS: actual host JVM JNI call to Brave-backed Rust ABI; same JNI C source cross-compiled separately for Android, not Android execution.");
    }
}
