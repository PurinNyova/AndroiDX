// SPDX-License-Identifier: GPL-3.0-only
// libuser32.so: uint GetRawInputDeviceList(RAWINPUTDEVICELIST[] list, ref uint numDevices, uint size)
// Reports zero raw-input devices (touch comes in through the IL-patched input path instead).
#include <stdint.h>

#if defined(_WIN32)
#define EXPORT __declspec(dllexport)
#else
#define EXPORT __attribute__((visibility("default")))
#endif

EXPORT uint32_t GetRawInputDeviceList(void* list, uint32_t* numDevices, uint32_t size) {
    (void)list; (void)size;
    if (numDevices) *numDevices = 0;
    return 0;
}
