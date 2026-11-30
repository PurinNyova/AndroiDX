// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.LanInstall members (listed in overrides.txt).
namespace AMDaemon
{
    public static partial class LanInstall
    {
        // A phone is a standalone cabinet: being the LAN-install server (with no LAN) skips the delivery-server search.
        public static bool IsServer
        {
            get { global::AMDaemonFake.Trace.Call("AMDaemon.LanInstall.IsServer"); return true; }
        }
    }
}
