// SPDX-License-Identifier: GPL-3.0-only
// Hand-written trace hook. Generated stubs call this once per member; logs each member the first time it is used.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace AMDaemonFake
{
    internal static class Trace
    {
        private static readonly HashSet<string> Seen = new HashSet<string>();
        private static MethodInfo _log;
        private static bool _resolved;

        internal static void Call(string name)
        {
            lock (Seen)
            {
                if (!Seen.Add(name))
                    return;
            }
            Log("first call: " + name);
        }

        internal static void Log(string message)
        {
            lock (Seen)
            {
                if (!_resolved)
                {
                    _resolved = true;
                    // Reflection keeps this assembly free of UnityEngine references (mscorlib only).
                    var debug = Type.GetType("UnityEngine.Debug, UnityEngine.CoreModule");
                    _log = debug == null ? null : debug.GetMethod("Log", new[] { typeof(object) });
                }
            }
            if (_log != null)
                _log.Invoke(null, new object[] { "[AMDaemonFake] " + message });
        }
    }
}
