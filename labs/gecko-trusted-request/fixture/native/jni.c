#include <jni.h>
extern int adskill_gecko_match(int);
JNIEXPORT jint JNICALL Java_dev_aivexus_geckoprobe_Probe_runMatcher(
    JNIEnv* env, jclass klass, jint fixture_case) {
    (void)env;
    (void)klass;
    return adskill_gecko_match(fixture_case);
}
