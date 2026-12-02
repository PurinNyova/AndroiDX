// SPDX-License-Identifier: GPL-3.0-only
// ALL.Net PowerOn client: the login a cabinet's amdaemon does at boot to learn the title server URL.
// Protocol as served by AquaDX (sega/allnet/AllNet.kt) and sent by maimai-linux (src/stubs/amdaemon_api.c):
// POST /sys/servlet/PowerOn, body = base64(zlib("k=v&k=v")) with "Pragma: DFI"; the reply is "k=v&..." either
// plain or in the same base64/zlib wrapping. Self-contained (no AMDaemon types) so the host tests can link it.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace AMDaemonFake
{
    internal sealed class AllnetResult
    {
        public string Uri = "";
        public string Host = "";
        public string Name = "";
        public string Nickname = "";
        public string Country = "JPN";
        public uint PlaceId = 1;
        public int Region0 = 1;
        public string[] RegionNames = { "", "", "", "" };
    }

    internal static class AllnetClient
    {
        public const string GameId = "SDEZ";
        // ILPatcher's site counts pin this port to the 1.65 build; AquaDX rejects "1.65.00" (not a double).
        public const string GameVersion = "1.65";
        public const string DefaultKeychip = "A69E-01A88888888"; // segatools' default keychip

        public static void ReadConfig(string path, out string server, out string keychip)
        {
            string accessCode;
            ReadConfig(path, out server, out keychip, out accessCode);
        }

        /// <summary>Reads Server=, Keychip= and AccessCode= from network.ini. Missing file or keys give nulls.</summary>
        public static void ReadConfig(string path, out string server, out string keychip, out string accessCode)
        {
            server = null;
            keychip = null;
            accessCode = null;
            if (!File.Exists(path)) return;
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw;
                int c = line.IndexOfAny(new[] { '#', ';' });
                if (c >= 0) line = line.Substring(0, c);
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var value = line.Substring(eq + 1).Trim();
                if (value.Length == 0) continue;
                if (string.Equals(key, "Server", StringComparison.OrdinalIgnoreCase)) server = value;
                else if (string.Equals(key, "Keychip", StringComparison.OrdinalIgnoreCase)) keychip = value;
                else if (string.Equals(key, "AccessCode", StringComparison.OrdinalIgnoreCase)) accessCode = value;
            }
        }

        /// <summary>"host", "host:port" or a URL (path optional) to the PowerOn endpoint.</summary>
        public static string PowerOnUrl(string server)
        {
            server = server.Trim().TrimEnd('/');
            bool hasScheme = server.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || server.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var url = hasScheme ? server : "http://" + server;
            int pathStart = url.IndexOf('/', url.IndexOf("://", StringComparison.Ordinal) + 3);
            return pathStart >= 0 ? url : url + "/sys/servlet/PowerOn";
        }

        /// <summary>The 11-character serial segatools sends: "A69E-01A88888888" -> "A69E01A8888".</summary>
        public static string ShortSerial(string keychip)
        {
            var s = (keychip ?? "").Replace("-", "").Trim();
            return s.Length > 11 ? s.Substring(0, 11) : s;
        }

        public static string RequestBody(string serial, uint token)
        {
            var kv = "game_id=" + GameId + "&ver=" + GameVersion + "&serial=" + serial
                + "&ip=127.0.0.1&firm_ver=50000&boot_ver=0000&encode=UTF-8&format_ver=3&hops=1&token=" + token;
            return Convert.ToBase64String(Zlib(Encoding.UTF8.GetBytes(kv)));
        }

        /// <summary>Parses a PowerOn reply. Returns null unless stat=1 and a uri is present.</summary>
        public static AllnetResult ParseResponse(byte[] body)
        {
            var text = Encoding.UTF8.GetString(body);
            if (text.IndexOf("stat=", StringComparison.Ordinal) < 0)
            {
                try { text = Encoding.UTF8.GetString(Unzlib(Convert.FromBase64String(text.Trim()))); }
                catch (FormatException) { return null; }
                catch (InvalidDataException) { return null; }
            }
            var r = new AllnetResult();
            bool ok = false;
            foreach (var pair in text.Trim().Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                var k = pair.Substring(0, eq);
                var v = pair.Substring(eq + 1);
                if (k != "uri") v = Uri.UnescapeDataString(v.Replace('+', ' '));
                switch (k)
                {
                    case "stat": ok = v.Trim() == "1"; break;
                    case "uri": r.Uri = v; break;
                    case "host": r.Host = v; break;
                    case "name": r.Name = v; break;
                    case "nickname": r.Nickname = v; break;
                    case "country": if (v.Length > 0) r.Country = v; break;
                    // ALL.Net sends place_id as hex (maimai-linux parses it the same way).
                    case "place_id": uint p; if (uint.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out p) && p > 0) r.PlaceId = p; break;
                    case "region0": int g; if (int.TryParse(v, out g)) r.Region0 = g; break;
                    case "region_name0": r.RegionNames[0] = v; break;
                    case "region_name1": r.RegionNames[1] = v; break;
                    case "region_name2": r.RegionNames[2] = v; break;
                    case "region_name3": r.RegionNames[3] = v; break;
                }
            }
            if (!ok || r.Uri.Length == 0) return null;
            if (r.Host.Length == 0)
            {
                Uri u;
                if (System.Uri.TryCreate(r.Uri, UriKind.Absolute, out u)) r.Host = u.Host;
            }
            return r;
        }

        /// <summary>One PowerOn round trip. Throws on network errors; returns null if the server refused.</summary>
        public static AllnetResult PowerOn(string server, string keychip, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(PowerOnUrl(server));
            req.Method = "POST";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "ALL.Net";
            req.Headers.Add("Pragma", "DFI");
            req.ContentType = "application/x-www-form-urlencoded";
            var body = Encoding.ASCII.GetBytes(RequestBody(ShortSerial(keychip), (uint)Environment.TickCount | 1u));
            req.ContentLength = body.Length;
            using (var s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var rs = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                rs.CopyTo(ms);
                return ParseResponse(ms.ToArray());
            }
        }

        // ---- AimeDB (card -> aime id). Packets per AquaDX sega/aimedb (AimeDbClient.kt / AimeDB.kt): 32-byte header
        // (magic a13e, ver 3087, type, length, status, game id, store id, keychip) + payload, AES-128-ECB with the
        // well-known fixed key, zero-padded to 16 bytes. Lookup v2 = 0x0f -> 0x10, register = 0x05 -> 0x06.
        private static readonly byte[] AimeKey = Encoding.ASCII.GetBytes("Copyright(C)SEGA");

        /// <summary>20-digit access code -> 10 BCD bytes ("0123..." -> 0x01 0x23 ...). Null if not 20 digits.</summary>
        public static byte[] AccessCodeBytes(string code)
        {
            code = (code ?? "").Replace("-", "").Replace(" ", "");
            if (code.Length != 20) return null;
            var b = new byte[10];
            for (int i = 0; i < 20; i++)
            {
                int d = code[i] - '0';
                if (d < 0 || d > 9) return null;
                b[i / 2] |= (byte)(i % 2 == 0 ? d << 4 : d);
            }
            return b;
        }

        internal static byte[] AimePacket(int type, string keychipShort, uint storeId, byte[] accessCode)
        {
            var p = new byte[48]; // 32 header + 16 payload (10 access code, company, fw, serial)
            p[0] = 0x3e; p[1] = 0xa1; p[2] = 0x87; p[3] = 0x30;
            p[4] = (byte)type; p[5] = (byte)(type >> 8);
            p[6] = (byte)p.Length;
            Encoding.ASCII.GetBytes(GameId, 0, GameId.Length, p, 0x0a);
            p[0x10] = (byte)storeId; p[0x11] = (byte)(storeId >> 8); p[0x12] = (byte)(storeId >> 16); p[0x13] = (byte)(storeId >> 24);
            var k = Encoding.ASCII.GetBytes(keychipShort ?? "");
            Array.Copy(k, 0, p, 0x14, Math.Min(k.Length, 12));
            Array.Copy(accessCode, 0, p, 0x20, 10);
            return p;
        }

        internal static byte[] Aes(byte[] data, bool encrypt)
        {
            using (var aes = System.Security.Cryptography.Aes.Create())
            {
                aes.Key = AimeKey;
                aes.Mode = System.Security.Cryptography.CipherMode.ECB;
                aes.Padding = System.Security.Cryptography.PaddingMode.None;
                using (var t = encrypt ? aes.CreateEncryptor() : aes.CreateDecryptor())
                    return t.TransformFinalBlock(data, 0, data.Length);
            }
        }

        /// <summary>Aime id from a lookup (0x10) or register (0x06) reply; -1 if none / not registered.</summary>
        internal static long AimeIdFromReply(byte[] plain)
        {
            if (plain.Length < 0x24 || plain[0] != 0x3e || plain[1] != 0xa1) return -1;
            int status = plain[8] | plain[9] << 8;
            int id = plain[0x20] | plain[0x21] << 8 | plain[0x22] << 16 | plain[0x23] << 24;
            return status == 1 && id > 0 ? id : -1;
        }

        private static byte[] AimeExchange(string host, byte[] packet, int timeoutMs)
        {
            using (var c = new System.Net.Sockets.TcpClient())
            {
                var ar = c.BeginConnect(host, 22345, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) throw new TimeoutException("AimeDB connect timed out");
                c.EndConnect(ar);
                c.ReceiveTimeout = timeoutMs; c.SendTimeout = timeoutMs;
                var s = c.GetStream();
                var enc = Aes(packet, true);
                s.Write(enc, 0, enc.Length);
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[1024];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n); // server closes after one reply
                    var raw = ms.ToArray();
                    if (raw.Length < 16) throw new InvalidDataException("AimeDB reply too short: " + raw.Length);
                    Array.Resize(ref raw, raw.Length - raw.Length % 16);
                    return Aes(raw, false);
                }
            }
        }

        /// <summary>Card access code -> aime id at the ALL.Net host's AimeDB, registering the card on first use.</summary>
        public static long AimeLookup(string host, string keychip, uint storeId, string accessCode, int timeoutMs)
        {
            var code = AccessCodeBytes(accessCode);
            if (code == null) throw new ArgumentException("access code must be 20 digits");
            var serial = ShortSerial(keychip);
            long id = AimeIdFromReply(AimeExchange(host, AimePacket(0x0f, serial, storeId, code), timeoutMs));
            if (id < 0) id = AimeIdFromReply(AimeExchange(host, AimePacket(0x05, serial, storeId, code), timeoutMs));
            return id;
        }

        // zlib = 2-byte header + raw deflate + big-endian Adler-32 (DeflateStream only does raw deflate).
        internal static byte[] Zlib(byte[] data)
        {
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(0x78); ms.WriteByte(0x9c);
                using (var ds = new DeflateStream(ms, CompressionMode.Compress, true)) ds.Write(data, 0, data.Length);
                uint a = 1, b = 0;
                foreach (var x in data) { a = (a + x) % 65521; b = (b + a) % 65521; }
                uint adler = (b << 16) | a;
                ms.WriteByte((byte)(adler >> 24)); ms.WriteByte((byte)(adler >> 16)); ms.WriteByte((byte)(adler >> 8)); ms.WriteByte((byte)adler);
                return ms.ToArray();
            }
        }

        internal static byte[] Unzlib(byte[] data)
        {
            if (data.Length < 6) throw new InvalidDataException("short zlib stream");
            using (var src = new MemoryStream(data, 2, data.Length - 2))
            using (var ds = new DeflateStream(src, CompressionMode.Decompress))
            using (var dst = new MemoryStream())
            {
                ds.CopyTo(dst);
                return dst.ToArray();
            }
        }
    }
}
