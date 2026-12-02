// SPDX-License-Identifier: GPL-3.0-only
// libCake.so: SDEZ network crypto, replaced by identity transforms. Private servers (AquaDX)
// expect plaintext; pair this with the RemoveEncryption IL patch so the client never relies on Cake output.
// Signatures come from Assembly-CSharp P/Invoke metadata (C# bool marshals as a 4-byte BOOL).
#include <stdint.h>
#include <string.h>

#if defined(_WIN32)
#define EXPORT __declspec(dllexport)
#else
#define EXPORT __attribute__((visibility("default")))
#endif

static int32_t copy_through(const uint8_t* in, uint8_t* out, int32_t size, int32_t* outSize) {
    if (!in || !out || size < 0) return 0;
    if (out != in) memmove(out, in, (size_t)size);
    if (outSize) *outSize = size;
    return 1;
}

// int GetEncryptedSize(int inSize)
EXPORT int32_t GetEncryptedSize(int32_t inSize) { return inSize; }
// bool Encrypt(byte[] inData, byte[] outData, int inSize, ref int outSize)
EXPORT int32_t Encrypt(const uint8_t* in, uint8_t* out, int32_t size, int32_t* outSize) { return copy_through(in, out, size, outSize); }
// bool Decrypt(byte[] inData, byte[] outData, int inSize, ref int outSize)
EXPORT int32_t Decrypt(const uint8_t* in, uint8_t* out, int32_t size, int32_t* outSize) { return copy_through(in, out, size, outSize); }
// IntPtr GetHttpEncryptHeader() / GetHttpEncryptVersion(): the game adds this as a request header on every call,
// so the name must be non-empty (WebHeaderCollection.Add("", ..) throws). Same strings as the original Cake.dll;
// AquaDX only reads it to look up encryption keys and falls back to the URL version when there are none.
EXPORT const char* GetHttpEncryptHeader(void) { return "Mai-Encoding"; }
EXPORT const char* GetHttpEncryptVersion(void) { return "1.55"; }
// bool CheckServerParameter(byte[] inData, byte[] compare)
EXPORT int32_t CheckServerParameter(const uint8_t* in, const uint8_t* compare) { (void)in; (void)compare; return 1; }
// int GetObfuscatorLength(byte[] inData, int length)
EXPORT int32_t GetObfuscatorLength(const uint8_t* in, int32_t length) { (void)in; return length; }
// bool Obfuscator(string api, byte[] outData, int length): identity, so the API name passes through unchanged.
EXPORT int32_t Obfuscator(const char* api, uint8_t* out, int32_t length) {
    if (!api || !out || length <= 0) return 0;
    size_t n = strlen(api);
    if (n > (size_t)length) n = (size_t)length;
    memcpy(out, api, n);
    if (n < (size_t)length) memset(out + n, 0, (size_t)length - n);
    return 1;
}
