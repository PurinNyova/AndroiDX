// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.Allnet.Auth (whole type listed in overrides.txt), backed by a real ALL.Net PowerOn.
// Config: "Server=" (and optional "Keychip=") in network.ini in the game root. No file = offline, as before.
using System;
using System.IO;
using System.Threading;

namespace AMDaemon.Allnet
{
    public static partial class Auth
    {
        public static readonly global::System.Int32 LocationNicknamePartCount = 4;
        public static readonly global::System.Int32 MaxLocationNameLength = 48;
        public static readonly global::System.Int32 MaxLocationNicknamePartLength = 16;
        public static readonly global::System.Int32 MaxRegionNamePartLength = 32;
        public static readonly global::System.Int32 RegionNamePartCount = 4;

        private static global::AMDaemonFake.AllnetResult _result; // null until PowerOn succeeds
        private static DateTime _authTime;
        private static int _started;
        private static readonly ManualResetEvent FirstTry = new ManualResetEvent(false);

        // The first read starts PowerOn on a worker thread and waits up to 3 s for the first attempt, because the
        // boot screen checks IsGood once and shows N/A for good if the answer isn't in yet. Later reads never block.
        private static global::AMDaemonFake.AllnetResult Result
        {
            get
            {
                if (Interlocked.Exchange(ref _started, 1) == 0)
                {
                    new Thread(Run) { IsBackground = true, Name = "AllnetAuth" }.Start();
                    FirstTry.WaitOne(3000);
                }
                return Volatile.Read(ref _result);
            }
        }

        private static void Run()
        {
            string server, keychip;
            var ini = Path.Combine(Directory.GetCurrentDirectory(), global::AMDaemonFake.Keychip.ConfigFile);
            global::AMDaemonFake.AllnetClient.ReadConfig(ini, out server, out keychip);
            if (string.IsNullOrEmpty(server))
            {
                global::AMDaemonFake.Trace.Log("ALL.Net: no Server= in " + ini + ", staying offline");
                FirstTry.Set();
                return;
            }
            // shortcut: retries every 30 s forever while the server is down; add a give-up/backoff if battery use matters.
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    var r = global::AMDaemonFake.AllnetClient.PowerOn(server, global::AMDaemonFake.Keychip.Value, 10000);
                    if (r != null)
                    {
                        _authTime = DateTime.Now;
                        Volatile.Write(ref _result, r);
                        FirstTry.Set();
                        global::AMDaemonFake.Trace.Log("ALL.Net auth OK: uri=" + r.Uri + " host=" + r.Host + " place=" + r.PlaceId + " region=" + r.Region0);
                        return;
                    }
                    global::AMDaemonFake.Trace.Log("ALL.Net auth refused by " + server + " (attempt " + attempt + ")");
                }
                catch (Exception e)
                {
                    global::AMDaemonFake.Trace.Log("ALL.Net PowerOn to " + server + " failed (attempt " + attempt + "): " + e.GetType().Name + ": " + e.Message);
                }
                FirstTry.Set();
                Thread.Sleep(30000);
            }
        }

        public static global::System.String AuthData { get { return ""; } }
        public static global::System.DateTime AuthTime { get { return Result != null ? _authTime : default(DateTime); } }
        public static global::System.String CountryCode { get { var r = Result; return r != null ? r.Country : ""; } }
        public static global::System.String GameServerHost { get { var r = Result; return r != null ? r.Host : ""; } }

        // Full URL from the server ("http://host/g/SDEZ/1.65/"); ILPatcher drops the game's own "https://" prefix.
        public static global::System.String GameServerUri { get { var r = Result; return r != null ? r.Uri : ""; } }

        public static global::System.Boolean IsAvailable { get { return Result != null; } }
        public static global::System.Boolean IsDevelop { get { return false; } }
        public static global::System.Boolean IsGood { get { return Result != null; } }
        public static global::AMDaemon.Allnet.LineType LineType { get { return Result != null ? LineType.Broadband : LineType.Unknown; } }
        public static global::System.UInt32 LocationId { get { var r = Result; return r != null ? r.PlaceId : 0u; } }
        public static global::System.String LocationName { get { var r = Result; return r != null ? r.Name : ""; } }

        public static global::AMDaemon.LazyCollection<global::System.String> LocationNicknames
        {
            get { var n = Result != null ? Result.Nickname : ""; return new global::AMDaemon.LazyCollection<string>(() => 1, i => n); }
        }

        public static global::System.Int32 RegionCode { get { var r = Result; return r != null ? r.Region0 : 0; } }

        public static global::AMDaemon.LazyCollection<global::System.String> RegionNames
        {
            get
            {
                var names = Result != null ? Result.RegionNames : new[] { "", "", "", "" };
                return new global::AMDaemon.LazyCollection<string>(() => names.Length, i => names[i]);
            }
        }
    }
}
