// SPDX-License-Identifier: GPL-3.0-only
// Android audio sink for upstream maimai-linux cri_audio.c, which plays through dlopen("libpulse-simple.so.0").
// CMake compiles cri_audio.c with -Ddlopen=port_dlopen (and dlsym/dlclose), so that one dlopen gets a fake
// libpulse-simple whose pa_simple_* run on AAudio. Both writes block, so upstream's mixer pacing is unchanged.
#include <aaudio/AAudio.h>
#include <android/log.h>
#include <dlfcn.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#define LOGI(...) __android_log_print(ANDROID_LOG_INFO, "CriAudio", __VA_ARGS__)
#define LOGE(...) __android_log_print(ANDROID_LOG_ERROR, "CriAudio", __VA_ARGS__)

typedef struct { uint32_t format; uint32_t rate; uint8_t channels; } pa_sample_spec_t; // matches cri_pa_sample_spec
typedef struct { AAudioStream *s; int32_t rate, channels; } pa_simple_t;

static int open_stream(pa_simple_t *p) {
    AAudioStreamBuilder *b;
    aaudio_result_t r = AAudio_createStreamBuilder(&b);
    if (r != AAUDIO_OK) { LOGE("createStreamBuilder: %s", AAudio_convertResultToText(r)); return 0; }
    AAudioStreamBuilder_setDirection(b, AAUDIO_DIRECTION_OUTPUT);
    AAudioStreamBuilder_setSampleRate(b, p->rate);
    AAudioStreamBuilder_setChannelCount(b, p->channels);
    AAudioStreamBuilder_setFormat(b, AAUDIO_FORMAT_PCM_I16);
    AAudioStreamBuilder_setPerformanceMode(b, AAUDIO_PERFORMANCE_MODE_LOW_LATENCY);
    AAudioStreamBuilder_setSharingMode(b, AAUDIO_SHARING_MODE_SHARED);
    r = AAudioStreamBuilder_openStream(b, &p->s);
    AAudioStreamBuilder_delete(b);
    if (r != AAUDIO_OK) { LOGE("openStream: %s", AAudio_convertResultToText(r)); p->s = NULL; return 0; }
    // Same ~43 ms queue upstream asks Pulse for (tlength 2048 frames), at least 2 bursts. Upstream reports
    // frames written as the play position, so queue depth is extra latency: keep it small.
    int32_t burst = AAudioStream_getFramesPerBurst(p->s), want = 2048;
    if (burst > 0) { want = ((want + burst - 1) / burst) * burst; if (want < 2 * burst) want = 2 * burst; }
    AAudioStream_setBufferSizeInFrames(p->s, want);
    r = AAudioStream_requestStart(p->s);
    LOGI("AAudio sink: %d Hz x%d, burst %d, buffer %d/%d, low-latency=%d, start=%s",
         AAudioStream_getSampleRate(p->s), AAudioStream_getChannelCount(p->s), burst,
         AAudioStream_getBufferSizeInFrames(p->s), AAudioStream_getBufferCapacityInFrames(p->s),
         AAudioStream_getPerformanceMode(p->s) == AAUDIO_PERFORMANCE_MODE_LOW_LATENCY, AAudio_convertResultToText(r));
    return r == AAUDIO_OK;
}

static void *fake_new(const char *server, const char *name, int dir, const char *dev, const char *desc,
                      const pa_sample_spec_t *ss, const void *map, const void *attr, int *err) {
    (void)server; (void)name; (void)dir; (void)dev; (void)desc; (void)map; (void)attr;
    pa_simple_t *p = calloc(1, sizeof *p);
    p->rate = (int32_t)ss->rate;
    p->channels = ss->channels;
    if (!open_stream(p)) { if (p->s) AAudioStream_close(p->s); free(p); if (err) *err = -1; return NULL; }
    return p;
}

static int fake_write(void *h, const void *data, size_t bytes, int *err) {
    pa_simple_t *p = h;
    const int16_t *buf = data;
    int32_t left = (int32_t)(bytes / (sizeof(int16_t) * (size_t)p->channels));
    static int heard;
    if (!heard)
        for (size_t i = 0; i < bytes / sizeof(int16_t); i++)
            if (buf[i]) { heard = 1; LOGI("first non-silent buffer (decode+mix working)"); break; }
    while (left > 0) {
        if (!p->s && !open_stream(p)) { if (err) *err = -1; return -1; }
        aaudio_result_t n = AAudioStream_write(p->s, buf, left, 200 * 1000000LL);
        if (n < 0) {
            // Route change (headphones, Bluetooth) disconnects the stream: reopen on the next write.
            LOGE("write: %s, reopening", AAudio_convertResultToText(n));
            AAudioStream_close(p->s);
            p->s = NULL;
            if (err) *err = -1;
            return -1;
        }
        buf += n * p->channels;
        left -= n;
    }
    return 0;
}

static void fake_free(void *h) {
    pa_simple_t *p = h;
    if (p->s) AAudioStream_close(p->s);
    free(p);
}

static char fake_pulse; // handle identity only

void *port_dlopen(const char *file, int flags) {
    if (file && strcmp(file, "libpulse-simple.so.0") == 0) return &fake_pulse;
    return dlopen(file, flags);
}

void *port_dlsym(void *h, const char *sym) {
    if (h != &fake_pulse) return dlsym(h, sym);
    if (strcmp(sym, "pa_simple_new") == 0) return (void *)fake_new;
    if (strcmp(sym, "pa_simple_write") == 0) return (void *)fake_write;
    if (strcmp(sym, "pa_simple_free") == 0) return (void *)fake_free;
    return NULL;
}

int port_dlclose(void *h) { return h == &fake_pulse ? 0 : dlclose(h); }
