// SPDX-License-Identifier: GPL-3.0-only
// Upstream maimai-linux CRI sources are compiled with -Ddlopen=port_dlopen (plus dlsym, dlclose, fopen).
// The Linux-only libraries they load are answered here by Android shims; everything else passes through.
#define _GNU_SOURCE // funopen
#include <android/log.h>
#include <dlfcn.h>
#include <stdio.h>
#include <string.h>

void *pulse_fake_sym(const char *sym); // pulse_aaudio.c
void *vpx_fake_sym(const char *sym);   // vpx_mediacodec.c

static char fake_pulse, fake_vpx; // handle identity only

void *port_dlopen(const char *file, int flags) {
    if (file && strcmp(file, "libpulse-simple.so.0") == 0) return &fake_pulse;
    if (file && strstr(file, "libvpx.so")) return &fake_vpx;
    if (file && strcmp(file, "libGL.so.1") == 0) return dlopen("libGLESv2.so", flags); // GL upload fallback
    return dlopen(file, flags);
}

void *port_dlsym(void *h, const char *sym) {
    if (h == &fake_pulse) return pulse_fake_sym(sym);
    if (h == &fake_vpx) return vpx_fake_sym(sym);
    // Upstream uses it only for desktop GL_TEXTURE_SWIZZLE_RGBA, which GLES rejects (GL_INVALID_ENUM every
    // video frame); NULL makes cri_render_event_callback skip that block.
    if (sym && strcmp(sym, "glGetTexParameteriv") == 0) return NULL;
    return dlsym(h, sym);
}

int port_dlclose(void *h) { return h == &fake_pulse || h == &fake_vpx ? 0 : dlclose(h); }

// Upstream cri_log appends to /tmp/cri_stub.log, which Android lacks: send those lines to logcat instead.
static int log_write(void *cookie, const char *buf, int n) {
    (void)cookie;
    __android_log_print(ANDROID_LOG_INFO, "CriWare", "%.*s", n, buf);
    return n;
}

FILE *port_fopen(const char *path, const char *mode) {
    if (path && strcmp(path, "/tmp/cri_stub.log") == 0) return funopen(NULL, NULL, log_write, NULL, NULL);
    return fopen(path, mode);
}
