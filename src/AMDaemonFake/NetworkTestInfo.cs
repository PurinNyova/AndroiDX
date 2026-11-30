// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.NetworkTestInfo members (listed in overrides.txt).
namespace AMDaemon
{
    public sealed partial class NetworkTestInfo
    {
        // No daemon runs cabinet network tests; AvailableItems is empty, so the PowerOn check finishes at once.
        public bool IsCompleted
        {
            get { global::AMDaemonFake.Trace.Call("AMDaemon.NetworkTestInfo.IsCompleted"); return true; }
        }
    }
}
