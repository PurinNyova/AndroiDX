// SPDX-License-Identifier: GPL-3.0-only
// libdxroid.so: shared state between the Java overlay menu (dxroid.Bridge, JNI) and PortRuntime (P/Invoke).
// Buttons use PortInputState bits (0-7 ring, 8 Select, 9 Test, 10 Service). Frame times feed the perf HUD.
#include <stdatomic.h>
#include <stdint.h>

#if defined(_WIN32)
#define EXPORT __declspec(dllexport)
#else
#define EXPORT __attribute__((visibility("default")))
#endif

static _Atomic uint32_t g_held, g_tapped;

// Held bits, plus any bit pressed since the last read, so a tap shorter than a game frame still lands once.
EXPORT uint32_t dxroid_buttons(void) { return atomic_load(&g_held) | atomic_exchange(&g_tapped, 0); }

EXPORT void dxroid_press(uint32_t bits, int down) {
    if (down) { atomic_fetch_or(&g_held, bits); atomic_fetch_or(&g_tapped, bits); }
    else atomic_fetch_and(&g_held, ~bits);
}

static _Atomic uint64_t g_touch;
EXPORT void dxroid_touch(uint64_t mask) { atomic_store(&g_touch, mask); }
EXPORT uint64_t dxroid_touch_mask(void) { return atomic_load(&g_touch); }

#define FRAMES 256
static float g_ring[FRAMES];
static _Atomic uint32_t g_count;

// Game main thread only (single writer); the HUD may read a torn slot, which only nudges one bar.
EXPORT void dxroid_frame(float ms) {
    uint32_t n = atomic_load(&g_count);
    g_ring[n % FRAMES] = ms;
    atomic_store(&g_count, n + 1);
}

// Copies the newest min(total, cap) frame times, oldest first, into out. Returns the total ever recorded.
EXPORT uint32_t dxroid_frames(float *out, uint32_t cap) {
    uint32_t n = atomic_load(&g_count);
    if (cap > FRAMES) cap = FRAMES;
    uint32_t k = n < cap ? n : cap;
    for (uint32_t j = 0; j < k; j++) out[j] = g_ring[(n - k + j) % FRAMES];
    return n;
}

#if defined(__ANDROID__)
#include <jni.h>

JNIEXPORT void JNICALL Java_dxroid_Bridge_press(JNIEnv *env, jclass cls, jint bits, jboolean down) {
    (void)env; (void)cls;
    dxroid_press((uint32_t)bits, down);
}

JNIEXPORT jint JNICALL Java_dxroid_Bridge_frames(JNIEnv *env, jclass cls, jfloatArray out) {
    (void)cls;
    float tmp[FRAMES];
    jsize len = (*env)->GetArrayLength(env, out);
    uint32_t n = dxroid_frames(tmp, (uint32_t)len);
    uint32_t k = n < (uint32_t)len ? n : (uint32_t)len;
    if (k > FRAMES) k = FRAMES;
    (*env)->SetFloatArrayRegion(env, out, 0, (jsize)k, tmp);
    return (jint)n;
}

JNIEXPORT jlong JNICALL Java_dxroid_Bridge_touch(JNIEnv *env, jclass cls) {
    (void)env; (void)cls;
    return (jlong)dxroid_touch_mask();
}
#endif
