// SPDX-License-Identifier: GPL-3.0-only
// libPreLoad.so: void datasec_preload(void). On cabinets this is SEGA's data-security preloader.
// maimai-linux uses the hook to bootstrap MelonLoader and an x86 crash handler; neither applies on
// Android (no Harmony on IL2CPP, and patches are static IL edits), so this only logs that it ran.
#if defined(__ANDROID__)
#include <android/log.h>
#define LOGI(...) __android_log_print(ANDROID_LOG_INFO, "maimai-port", __VA_ARGS__)
#else
#include <stdio.h>
#define LOGI(...) (printf(__VA_ARGS__), printf("\n"))
#endif

#if defined(_WIN32)
#define EXPORT __declspec(dllexport)
#else
#define EXPORT __attribute__((visibility("default")))
#endif

EXPORT void datasec_preload(void) { LOGI("datasec_preload() called"); }
