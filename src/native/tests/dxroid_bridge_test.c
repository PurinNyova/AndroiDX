// SPDX-License-Identifier: GPL-3.0-only
// Host self-check for the overlay bridge: tap latch and frame-time ring.
//   (VS dev prompt) cl /std:c11 /experimental:c11atomics src\native\tests\dxroid_bridge_test.c /Fe:work\dxroid_bridge_test.exe /Fo:work\
//   or any host C11 compiler: cc -std=c11 src/native/tests/dxroid_bridge_test.c -o dxroid_bridge_test
#include <stdio.h>
#include "../shims/dxroid_bridge.c"

#define CHECK(x) do { ++checks; if (!(x)) { printf("FAIL line %d: %s\n", __LINE__, #x); return 1; } } while (0)

int main(void) {
    int checks = 0;
    CHECK(dxroid_buttons() == 0);
    dxroid_press(1u << 9, 1);                 // Test down
    CHECK(dxroid_buttons() == (1u << 9));
    CHECK(dxroid_buttons() == (1u << 9));     // still held
    dxroid_press(1u << 9, 0);
    CHECK(dxroid_buttons() == 0);
    dxroid_press(1u << 10, 1);                // a tap that ends before the game reads it
    dxroid_press(1u << 10, 0);
    CHECK(dxroid_buttons() == (1u << 10));    // lands once
    CHECK(dxroid_buttons() == 0);

    dxroid_touch(1ull << 33);
    CHECK(dxroid_touch_mask() == (1ull << 33));

    float out[4];
    CHECK(dxroid_frames(out, 4) == 0);
    for (int i = 1; i <= 300; i++) dxroid_frame((float)i);
    CHECK(dxroid_frames(out, 4) == 300);
    CHECK(out[0] == 297 && out[3] == 300);    // newest four, oldest first
    printf("dxroid_bridge: %d checks passed\n", checks);
    return 0;
}
