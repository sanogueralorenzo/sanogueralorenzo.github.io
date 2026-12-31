#include <jni.h>
#include <string.h>
#include "voice.h"

JNIEXPORT jlong JNICALL Java_com_sanogueralorenzo_voice_dictation_NativeVoice_request(JNIEnv *env, jobject self) {
    return (jlong)voice_request();
}

JNIEXPORT void JNICALL Java_com_sanogueralorenzo_voice_dictation_NativeVoice_cancel(JNIEnv *env, jobject self, jlong request) {
    voice_cancel((VoiceRequest *)request);
}

JNIEXPORT void JNICALL Java_com_sanogueralorenzo_voice_dictation_NativeVoice_release(JNIEnv *env, jobject self, jlong request) {
    voice_release((VoiceRequest *)request);
}

JNIEXPORT jbyteArray JNICALL Java_com_sanogueralorenzo_voice_dictation_NativeVoice_transcribe(
        JNIEnv *env, jobject self, jlong request, jbyteArray audio, jstring token, jstring workspace, jstring originator, jboolean shorten) {
    jsize size = (*env)->GetArrayLength(env, audio);
    jbyte *bytes = (*env)->GetByteArrayElements(env, audio, NULL);
    if (!bytes) return NULL;
    const char *auth = (*env)->GetStringUTFChars(env, token, NULL);
    const char *account = (*env)->GetStringUTFChars(env, workspace, NULL);
    const char *client = (*env)->GetStringUTFChars(env, originator, NULL);
    char *json = auth && account && client ? voice_transcribe((VoiceRequest *)request, (const uint8_t *)bytes, size, auth, account, client, shorten) : NULL;
    if (client) (*env)->ReleaseStringUTFChars(env, originator, client);
    if (account) (*env)->ReleaseStringUTFChars(env, workspace, account);
    if (auth) (*env)->ReleaseStringUTFChars(env, token, auth);
    (*env)->ReleaseByteArrayElements(env, audio, bytes, JNI_ABORT);
    if (!json) return NULL;
    jsize length = (jsize)strlen(json);
    jbyteArray result = (*env)->NewByteArray(env, length);
    if (result) (*env)->SetByteArrayRegion(env, result, 0, length, (const jbyte *)json);
    voice_free(json);
    return result;
}
