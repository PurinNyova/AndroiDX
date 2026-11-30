// SPDX-License-Identifier: GPL-3.0-only
// Android VP9 backend for upstream maimai-linux cri_video.c, which decodes through dlopen("libvpx.so.N").
// port_redirect.c routes that dlopen here: the five vpx_codec_* calls upstream uses, backed by NDK MediaCodec
// (hardware VP9 where available) in ByteBuffer mode, handing back I420 planes in upstream's vpx_img_t layout.
#include <android/log.h>
#include <media/NdkMediaCodec.h>
#include <media/NdkMediaFormat.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#define LOGI(...) __android_log_print(ANDROID_LOG_INFO, "CriVideo", __VA_ARGS__)
#define LOGE(...) __android_log_print(ANDROID_LOG_ERROR, "CriVideo", __VA_ARGS__)

typedef struct { // must match vpx_img_t in upstream cri_video.c
    unsigned int fmt, cs, range, w, h, bit_depth, d_w, d_h, r_w, r_h, x_chroma_shift, y_chroma_shift;
    unsigned char *planes[4];
    int stride[4];
} vpx_img_t;

typedef struct {
    AMediaCodec *codec;
    int64_t pts;
    int32_t color, w, h, stride, slice, crop_l, crop_t, crop_r, crop_b;
    uint8_t *i420;
    size_t cap;
    vpx_img_t img;
    int fresh;
} dec_t;

static dec_t **ctx_dec(void *ctx) { return (dec_t **)ctx; } // upstream's opaque 512-byte vpx_ctx holds our pointer

static void read_format(dec_t *d) {
    AMediaFormat *f = AMediaCodec_getOutputFormat(d->codec);
    if (!f) return;
    AMediaFormat_getInt32(f, AMEDIAFORMAT_KEY_COLOR_FORMAT, &d->color);
    AMediaFormat_getInt32(f, AMEDIAFORMAT_KEY_WIDTH, &d->w);
    AMediaFormat_getInt32(f, AMEDIAFORMAT_KEY_HEIGHT, &d->h);
    d->stride = d->w; d->slice = d->h;
    AMediaFormat_getInt32(f, AMEDIAFORMAT_KEY_STRIDE, &d->stride);
    AMediaFormat_getInt32(f, "slice-height", &d->slice);
    d->crop_l = d->crop_t = 0; d->crop_r = d->w - 1; d->crop_b = d->h - 1;
    AMediaFormat_getInt32(f, "crop-left", &d->crop_l);
    AMediaFormat_getInt32(f, "crop-top", &d->crop_t);
    AMediaFormat_getInt32(f, "crop-right", &d->crop_r);
    AMediaFormat_getInt32(f, "crop-bottom", &d->crop_b);
    if (d->stride < d->w) d->stride = d->w;
    if (d->slice < d->h) d->slice = d->h;
    LOGI("output format: %s", AMediaFormat_toString(f));
    AMediaFormat_delete(f);
}

// Decoder buffer -> tightly packed I420. Color 19 is planar I420; every other ByteBuffer format seen in
// practice (21 NV12, Qualcomm 0x7FA30C04 NV12 with aligned stride) is semi-planar UV.
static void store(dec_t *d, const uint8_t *buf, size_t size) {
    int w = (d->crop_r - d->crop_l + 1) & ~1, h = (d->crop_b - d->crop_t + 1) & ~1;
    if (w <= 0 || h <= 0) return;
    size_t need = (size_t)w * h * 3 / 2;
    if (need > d->cap) {
        uint8_t *n = realloc(d->i420, need);
        if (!n) return;
        d->i420 = n; d->cap = need;
    }
    int planar = d->color == 19, cw = w / 2, ch = h / 2;
    size_t ysz = (size_t)d->stride * d->slice;
    size_t cstride = planar ? (size_t)d->stride / 2 : (size_t)d->stride;
    if (ysz + cstride * (d->slice / 2) * (planar ? 2 : 1) > size) {
        static int warned;
        if (!warned++) LOGE("output buffer too small: %zu for %dx%d stride %d slice %d", size, d->w, d->h, d->stride, d->slice);
        return;
    }
    uint8_t *y = d->i420, *u = y + (size_t)w * h, *v = u + (size_t)cw * ch;
    for (int r = 0; r < h; r++) memcpy(y + (size_t)r * w, buf + (size_t)(d->crop_t + r) * d->stride + d->crop_l, w);
    const uint8_t *c0 = buf + ysz + (size_t)(d->crop_t / 2) * cstride;
    for (int r = 0; r < ch; r++) {
        if (planar) {
            const uint8_t *su = c0 + (size_t)r * cstride + d->crop_l / 2;
            memcpy(u + (size_t)r * cw, su, cw);
            memcpy(v + (size_t)r * cw, su + cstride * (d->slice / 2), cw);
        } else {
            const uint8_t *s = c0 + (size_t)r * cstride + (d->crop_l & ~1);
            for (int x = 0; x < cw; x++) { u[(size_t)r * cw + x] = s[2 * x]; v[(size_t)r * cw + x] = s[2 * x + 1]; }
        }
    }
    vpx_img_t *im = &d->img;
    im->w = im->d_w = (unsigned)w; im->h = im->d_h = (unsigned)h;
    im->x_chroma_shift = im->y_chroma_shift = 1; im->bit_depth = 8;
    im->planes[0] = y; im->planes[1] = u; im->planes[2] = v;
    im->stride[0] = w; im->stride[1] = im->stride[2] = cw;
    d->fresh = 1;
    static int first;
    if (!first++) LOGI("first frame %dx%d color=0x%x stride=%d slice=%d luma[center]=%u", w, h, d->color, d->stride, d->slice,
                       y[(size_t)(h / 2) * w + w / 2]);
}

// Drain every ready output, keeping the newest frame; the first dequeue may wait up to wait_us.
static void drain(dec_t *d, int64_t wait_us) {
    for (;;) {
        AMediaCodecBufferInfo info;
        ssize_t i = AMediaCodec_dequeueOutputBuffer(d->codec, &info, wait_us);
        wait_us = 0;
        if (i == AMEDIACODEC_INFO_OUTPUT_FORMAT_CHANGED) { read_format(d); continue; }
        if (i == AMEDIACODEC_INFO_OUTPUT_BUFFERS_CHANGED) continue;
        if (i < 0) return;
        size_t size;
        uint8_t *buf = AMediaCodec_getOutputBuffer(d->codec, (size_t)i, &size);
        if (buf && info.size > 0) store(d, buf + info.offset, (size_t)info.size);
        AMediaCodec_releaseOutputBuffer(d->codec, (size_t)i, false);
    }
}

static void *vp9_dx(void) { static int iface; return &iface; }

static int dec_init_ver(void *ctx, void *iface, const void *cfg, long flags, int ver) {
    (void)iface; (void)cfg; (void)flags; (void)ver;
    dec_t *d = calloc(1, sizeof *d);
    if (!d) return -1;
    // Some decoders (the emulator's software one) reject the optional keys, so fall back to a bare format.
    media_status_t r = AMEDIA_ERROR_UNKNOWN;
    for (int plain = 0; plain < 2 && r != AMEDIA_OK; plain++) {
        if (d->codec) AMediaCodec_delete(d->codec); // a failed configure leaves the codec unusable
        d->codec = AMediaCodec_createDecoderByType("video/x-vnd.on2.vp9");
        if (!d->codec) { LOGE("no VP9 decoder on this device"); free(d); return -1; }
        // The movies are 1080x1080; the decoder reports the real size through a format change if it differs.
        AMediaFormat *f = AMediaFormat_new();
        AMediaFormat_setString(f, AMEDIAFORMAT_KEY_MIME, "video/x-vnd.on2.vp9");
        AMediaFormat_setInt32(f, AMEDIAFORMAT_KEY_WIDTH, 1080);
        AMediaFormat_setInt32(f, AMEDIAFORMAT_KEY_HEIGHT, 1080);
        if (!plain) {
            AMediaFormat_setInt32(f, AMEDIAFORMAT_KEY_COLOR_FORMAT, 0x7F420888); // COLOR_FormatYUV420Flexible
            AMediaFormat_setInt32(f, "low-latency", 1);
        }
        r = AMediaCodec_configure(d->codec, f, NULL, NULL, 0);
        AMediaFormat_delete(f);
        if (r == AMEDIA_OK) r = AMediaCodec_start(d->codec);
        static int logged;
        if (logged++ < 2) LOGI("VP9 decoder %s config: %d", plain ? "plain" : "flexible", r);
    }
    if (r != AMEDIA_OK) { LOGE("VP9 decoder configure/start failed: %d", r); AMediaCodec_delete(d->codec); free(d); return -1; }
    d->color = 21; d->w = d->stride = 1080; d->h = d->slice = 1080; d->crop_r = d->crop_b = 1079;
    *ctx_dec(ctx) = d;
    return 0;
}

static int dec_decode(void *ctx, const uint8_t *data, unsigned int size, void *priv, long deadline) {
    (void)priv; (void)deadline;
    dec_t *d = *ctx_dec(ctx);
    if (!d || !data || !size) return -1;
    ssize_t i = -1;
    for (int tries = 0; tries < 20 && i < 0; tries++) { // a full input queue frees up once outputs are drained
        i = AMediaCodec_dequeueInputBuffer(d->codec, 2000);
        if (i < 0) drain(d, 0);
    }
    if (i < 0) { LOGE("decoder input queue stuck"); return -1; }
    size_t cap;
    uint8_t *in = AMediaCodec_getInputBuffer(d->codec, (size_t)i, &cap);
    if (!in || size > cap) { AMediaCodec_queueInputBuffer(d->codec, (size_t)i, 0, 0, 0, 0); return -1; }
    memcpy(in, data, size);
    AMediaCodec_queueInputBuffer(d->codec, (size_t)i, 0, size, (uint64_t)(d->pts++ * 33333), 0);
    drain(d, 4000); // short wait keeps video within about a frame of the game clock without stalling it
    return 0;
}

static vpx_img_t *get_frame(void *ctx, const void **iter) {
    dec_t *d = *ctx_dec(ctx);
    if (!d || *iter) return NULL;
    drain(d, 0);
    if (!d->fresh) return NULL;
    d->fresh = 0;
    *iter = d;
    return &d->img;
}

static int dec_destroy(void *ctx) {
    dec_t *d = *ctx_dec(ctx);
    if (!d) return 0;
    AMediaCodec_stop(d->codec);
    AMediaCodec_delete(d->codec);
    free(d->i420);
    free(d);
    *ctx_dec(ctx) = NULL;
    return 0;
}

void *vpx_fake_sym(const char *sym) {
    if (strcmp(sym, "vpx_codec_vp9_dx") == 0) return (void *)vp9_dx;
    if (strcmp(sym, "vpx_codec_dec_init_ver") == 0) return (void *)dec_init_ver;
    if (strcmp(sym, "vpx_codec_decode") == 0) return (void *)dec_decode;
    if (strcmp(sym, "vpx_codec_get_frame") == 0) return (void *)get_frame;
    if (strcmp(sym, "vpx_codec_destroy") == 0) return (void *)dec_destroy;
    return NULL;
}
