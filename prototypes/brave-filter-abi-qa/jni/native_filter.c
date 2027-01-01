/* Original test-only JNI adapter. Not integrated into Android app. */
#include <jni.h>
#include <stdint.h>
#include <stdlib.h>
#include "aivexus_filter_prototype.h"

typedef struct { uint8_t *bytes; size_t length; } CopiedBytes;
_Static_assert(sizeof(uintptr_t)<=sizeof(jlong),"JNI handle too small");
enum { MAX_LIST=512*1024, MAX_ALLOW=16*1024, MAX_URL=4096 };

static int copy_bytes(JNIEnv *env,jbyteArray input,size_t max,CopiedBytes *out) {
    out->bytes=NULL;out->length=0;
    if(input==NULL)return 1;
    jsize n=(*env)->GetArrayLength(env,input);
    if((*env)->ExceptionCheck(env)||n<0||(size_t)n>max)return 0;
    if(n==0)return 1;
    uint8_t *p=malloc((size_t)n);
    if(p==NULL)return 0;
    (*env)->GetByteArrayRegion(env,input,0,n,(jbyte*)p);
    if((*env)->ExceptionCheck(env)){free(p);return 0;}
    out->bytes=p;out->length=(size_t)n;
    return 1;
}
JNIEXPORT jlong JNICALL Java_dev_aivexus_filterprototype_NativeFilter_createNative(
    JNIEnv *env,jclass type,jbyteArray rules,jbyteArray allow) {
    (void)type;
    CopiedBytes r={0},a={0};
    if(!copy_bytes(env,rules,MAX_LIST,&r)||!copy_bytes(env,allow,MAX_ALLOW,&a)){
        free(r.bytes);free(a.bytes);return 0;
    }
    AivexusFilterCore *core=adskill_filter_new(r.bytes,r.length,a.bytes,a.length);
    free(r.bytes);free(a.bytes);
    return (jlong)(uintptr_t)core;
}
JNIEXPORT jint JNICALL Java_dev_aivexus_filterprototype_NativeFilter_decideNative(
    JNIEnv *env,jclass type,jlong handle,jbyteArray source,jbyteArray target,
    jint resource,jint get,jint admitted) {
    (void)type;
    /* Authoritative browser admission must not depend on JNI buffers or engine. */
    if(admitted!=1)return AIVEXUS_DENY_PROTECTION;
    if(handle==0||resource<0||resource>255)return AIVEXUS_ALLOW;
    CopiedBytes s={0},t={0};
    if(!copy_bytes(env,source,MAX_URL,&s)||!copy_bytes(env,target,MAX_URL,&t)){
        free(s.bytes);free(t.bytes);return AIVEXUS_ALLOW;
    }
    uint8_t result=adskill_filter_decide((const AivexusFilterCore*)(uintptr_t)handle,
        s.bytes,s.length,t.bytes,t.length,(uint8_t)resource,get==1?1:0,1);
    free(s.bytes);free(t.bytes);
    return (jint)result;
}
JNIEXPORT void JNICALL Java_dev_aivexus_filterprototype_NativeFilter_freeNative(
    JNIEnv *env,jclass type,jlong handle) {
    (void)env;(void)type;
    if(handle!=0)adskill_filter_free((AivexusFilterCore*)(uintptr_t)handle);
}
