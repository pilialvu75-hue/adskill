package dev.aivexus.geckoprobe;

import org.mozilla.geckoview.GeckoRuntime;
import org.mozilla.geckoview.WebExtension;
import org.json.JSONObject;

/** One transient exact-origin optional permission; no content scripts or universal host grant. */
final class FavoriteMethodAccess {
    private static final String ID="adskill-favorite-method@aivexus.test";
    private GeckoRuntime runtime;
    private WebExtension extension;
    private WebExtension.Port port;
    private String scope, nonce;
    private int tab=-1;
    private boolean ready, granting, clearing, disposed, clearAfterGrant;
    private long revokeEpoch;
    private final android.os.Handler revokeWatchdog=new android.os.Handler(android.os.Looper.getMainLooper());
    private Runnable available;
    private Listener listener;
    interface Listener {
        void armed(String nonce,int tab);
        void verified(String nonce,int tab,String digest);
        void unavailable();
        void rejected();
    }

    private static void stage(String value){android.util.Log.d("FavoriteMethod",value);}

    void connect(GeckoRuntime owner,Runnable available,Listener listener) {
        runtime=owner;this.available=available;this.listener=listener;
        stage("EXTENSION_INSTALL_REQUESTED");
        owner.getWebExtensionController().ensureBuiltIn("resource://android/assets/favorite-method/",ID)
                .accept(installed->{
                    if(disposed||runtime!=owner||installed==null)return;
                    extension=installed;stage("EXTENSION_INSTALLED");
                    installed.setMessageDelegate(new WebExtension.MessageDelegate() {
                        @Override public void onConnect(WebExtension.Port connected){
                            if(disposed||runtime!=owner)return;
                            portal(connected);
                        }
                    },"favorite_method_proof");
                },error->stage("EXTENSION_INSTALL_FAILED"));
    }

    private void portal(WebExtension.Port next) {
        port=next;ready=false;stage("NATIVE_PORT_CONNECTED");
        next.setDelegate(new WebExtension.PortDelegate() {
            @Override public void onPortMessage(Object msg,WebExtension.Port sender) {
                if(disposed||sender!=port||!(msg instanceof JSONObject row))return;
                switch(row.optString("kind")){
                    case "ready" -> {
                        if(scope!=null||granting||clearing){clear();return;}
                        ready=true;stage("EXTENSION_READY");available.run();
                    }
                    case "unavailable" -> {
                        ready=false;stage("EXTENSION_STARTUP_CLEANUP_FAILED");
                        if(scope!=null)clear();
                    }
                    case "cleared" -> {
                        if(!clearing)return;
                        if(row.optBoolean("ok")) {
                            scope=null;clearing=false;ready=true;
                            android.util.Log.d("FavoriteMethod", "OPTIONAL_SCOPE_CLEARED");
                            available.run();
                        } else {stage("OPTIONAL_CLEAR_FAILED");removeKnownScope();}
                    }
                    case "armed" -> {
                        if(nonce!=null&&nonce.equals(row.optString("nonce"))&&tab==row.optInt("tab",-1)) {
                            android.util.Log.d("FavoriteMethod", "EXACT_SCOPE_ARMED");
                            listener.armed(nonce,tab);
                        }
                    }
                    case "verified-get" -> {
                        if(nonce!=null&&nonce.equals(row.optString("nonce"))&&tab==row.optInt("tab",-1)) {
                            String proof=nonce;nonce=null;stage("EXTENSION_GET_RECEIPT");
                            listener.verified(proof,tab,row.optString("digest"));
                        }
                    }
                    case "arm-unavailable" -> {
                        if(nonce!=null&&nonce.equals(row.optString("nonce"))){nonce=null;stage("EXTENSION_ARM_UNAVAILABLE");listener.unavailable();clear();}
                    }
                    case "rejected" -> {
                        if(nonce!=null&&nonce.equals(row.optString("nonce"))){nonce=null;stage("EXTENSION_REQUEST_REJECTED");listener.rejected();clear();}
                    }
                    default -> {}
                }
            }
            @Override public void onDisconnect(WebExtension.Port sender) {
                if(sender!=port)return;
                port=null;ready=false;nonce=null;stage("NATIVE_PORT_DISCONNECTED");
                if(granting)clearAfterGrant=true;
                listener.unavailable();
                if(!granting)removeKnownScope();
                // New port's startup cleanup is independently required before ready.
            }
        });
    }

    /** Caller verifies foreground exact native ordinary document and per-favorite consent. */
    boolean arm(String origin,int browserTab,String token) {
        if(disposed||runtime==null||extension==null||port==null||!ready||granting||clearing
                ||nonce!=null||origin==null||!origin.matches("https://[a-z][a-z0-9.-]*\\.[a-z]{2,}/")
                ||token==null||!token.matches("[0-9a-f]{32}")||browserTab<0)return false;
        if(scope!=null&&!scope.equals(origin)){clear();return false;}
        nonce=token;tab=browserTab;
        if(scope!=null){sendArm();return true;}
        scope=origin;granting=true;ready=false;stage("OPTIONAL_GRANT_REQUESTED");
        final GeckoRuntime owner=runtime;final String grant=scope;
        // The pinned GeckoView contract permits any Handler thread. This is the native UI handler.
        owner.getWebExtensionController().addOptionalPermissions(ID,new String[]{"webRequest"},
                new String[]{grant+"*"},new String[0]).accept(updated->{
                    granting=false;stage("OPTIONAL_GRANT_ACCEPTED");
                    if(disposed||runtime!=owner){
                        revokeExact(owner,grant);return;
                    }
                    if(clearAfterGrant||!grant.equals(scope)||nonce==null||port==null||clearing){
                        clearAfterGrant=false;
                        if(port!=null){clearing=true;stage("OPTIONAL_CLEAR_REQUESTED");sendClear();}
                        else removeKnownScope();
                        return;
                    }
                    ready=true;sendArm();
                },error->{
                    granting=false;ready=false;nonce=null;clearAfterGrant=false;stage("OPTIONAL_GRANT_FAILED");
                    if(disposed||runtime!=owner){revokeExact(owner,grant);return;}
                    listener.unavailable();removeKnownScope();
                });
        return true;
    }

    private void sendArm() {
        if(port==null||scope==null||nonce==null)return;
        try{
            JSONObject row=new JSONObject();
            row.put("kind","arm");row.put("origin",scope);row.put("tab",tab);row.put("nonce",nonce);
            port.postMessage(row);stage("NATIVE_ARM_SENT");
        }catch(org.json.JSONException|RuntimeException error){listener.unavailable();clear();}
    }

    /** Disarm immediately; the extension removes its optional permissions and confirms. */
    void clear() {
        nonce=null;tab=-1;
        if(granting){clearAfterGrant=true;ready=false;return;}
        if(clearing||scope==null)return;
        ready=false;
        if(port!=null){clearing=true;sendClear();}
        else removeKnownScope();
    }
    private void sendClear() {
        final String expected=scope;
        final WebExtension.Port expectedPort=port;
        final long epoch=++revokeEpoch;
        try{JSONObject row=new JSONObject();row.put("kind","clear");port.postMessage(row);
            // Do not leave an optional host permission active if the extension stops acknowledging.
            revokeWatchdog.postDelayed(()->{
                if(clearing&&epoch==revokeEpoch&&expected!=null&&expected.equals(scope)&&port==expectedPort){stage("OPTIONAL_CLEAR_TIMEOUT");removeKnownScope();}
            },2000);
        }catch(org.json.JSONException|RuntimeException unavailable){removeKnownScope();}
    }
    private void removeKnownScope() {
        String previous=scope;scope=null;nonce=null;ready=false;clearing=false;
        if(runtime==null||previous==null)return;
        revokeExact(runtime,previous);
    }
    private static void revokeExact(GeckoRuntime owner,String origin) {
        owner.getWebExtensionController().removeOptionalPermissions(ID,new String[]{"webRequest"},
                new String[]{origin+"*"},new String[0]).accept(ok->{},error->{});
    }
    void dispose() {
        disposed=true;
        clear();
        if(!granting)removeKnownScope();
        revokeWatchdog.removeCallbacksAndMessages(null);
        if(extension!=null)extension.setMessageDelegate(null,"favorite_method_proof");
        extension=null;port=null;runtime=null;listener=null;available=null;
    }
}
