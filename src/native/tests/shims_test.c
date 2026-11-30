// SPDX-License-Identifier: GPL-3.0-only
// Host self-check for the trivial shims: build them into one test binary.
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include "../shims/cake.c"
#include "../shims/user32.c"

#define CHECK(x) do { ++checks; if (!(x)) { printf("FAIL line %d: %s\n", __LINE__, #x); return 1; } } while (0)

int main(void) {
    int checks = 0;
    uint8_t in[4] = {1, 2, 3, 4}, out[4] = {0};
    int32_t outSize = -1;
    CHECK(GetEncryptedSize(4) == 4);
    CHECK(Encrypt(in, out, 4, &outSize) == 1 && outSize == 4 && memcmp(in, out, 4) == 0);
    memset(out, 0, 4); outSize = -1;
    CHECK(Decrypt(in, out, 4, &outSize) == 1 && outSize == 4 && memcmp(in, out, 4) == 0);
    CHECK(Encrypt(NULL, out, 4, &outSize) == 0);
    CHECK(Encrypt(in, out, -1, &outSize) == 0);
    CHECK(strcmp(GetHttpEncryptHeader(), "") == 0 && strcmp(GetHttpEncryptVersion(), "") == 0);
    CHECK(CheckServerParameter(in, out) == 1);
    CHECK(GetObfuscatorLength(in, 9) == 9);
    uint8_t api[8];
    memset(api, 0xAA, sizeof api);
    CHECK(Obfuscator("Ping", api, 8) == 1 && memcmp(api, "Ping\0\0\0\0", 8) == 0);
    CHECK(Obfuscator("LongerThanBuf", api, 4) == 1 && memcmp(api, "Long", 4) == 0);
    CHECK(Obfuscator(NULL, api, 4) == 0);
    uint32_t n = 7;
    CHECK(GetRawInputDeviceList(NULL, &n, 16) == 0 && n == 0);
    printf("shims: %d checks passed\n", checks);
    return 0;
}
