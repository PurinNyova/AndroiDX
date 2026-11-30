// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.Core members (listed in overrides.txt so the generator skips them).
namespace AMDaemon
{
    public static partial class Core
    {
        // The game polls this every frame before running any boot sequence; there is no daemon to wait for.
        public static global::System.Boolean IsReady
        {
            get { global::AMDaemonFake.Trace.Call("AMDaemon.Core.IsReady"); return true; }
        }
    }
}
