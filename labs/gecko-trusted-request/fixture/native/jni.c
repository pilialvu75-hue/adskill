#include <jni.h>
extern int adskill_gecko_start_everyday(void);
extern int adskill_gecko_match_everyday(const char*, const char*, int);
extern int adskill_gecko_start(void);
extern int adskill_gecko_match(const char*, const char*, int);
JNIEXPORT jint JNICALL Java_dev_aivexus_geckoprobe_Probe_startMatcher(
    JNIEnv* env, jclass cls) {
    (void)env; (void)cls;
    return adskill_gecko_start();
}
static jint run(JNIEnv* env, jstring target, jstring source, jint resource, int everyday) {
    if (!target || !source || (*env)->GetStringUTFLength(env, target) > 4096
            || (*env)->GetStringUTFLength(env, source) > 4096) return -1;
    const char* t = (*env)->GetStringUTFChars(env, target, 0);
    if (!t) return -1;
    const char* s = (*env)->GetStringUTFChars(env, source, 0);
    if (!s) { (*env)->ReleaseStringUTFChars(env, target, t); return -1; }
    int result = everyday ? adskill_gecko_match_everyday(t, s, resource) : adskill_gecko_match(t, s, resource);
    (*env)->ReleaseStringUTFChars(env, source, s);
    (*env)->ReleaseStringUTFChars(env, target, t);
    return result;
}

JNIEXPORT jint JNICALL Java_dev_aivexus_geckoprobe_Probe_runMatcher(
    JNIEnv* env, jclass cls, jstring target, jstring source, jint resource) {
    (void)cls;
    return run(env, target, source, resource, 0);
}
JNIEXPORT jint JNICALL Java_dev_aivexus_geckoprobe_EverydayBrowser_startEverydayMatcher(JNIEnv* env, jclass cls) {
    (void)env; (void)cls;
    return adskill_gecko_start_everyday();
}
JNIEXPORT jint JNICALL Java_dev_aivexus_geckoprobe_EverydayBrowser_matchEveryday(
    JNIEnv* env, jclass cls, jstring target, jstring source) {
    (void)cls;
    return run(env, target, source, 1, 1);
}
