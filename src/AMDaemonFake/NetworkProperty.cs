// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.NetworkProperty (whole type listed in overrides.txt).
namespace AMDaemon
{
    public sealed partial class NetworkProperty
    {
        // shortcut: fixed loopback values (game only derives a LAN broadcast address); report the real Wi-Fi address if cabinet-link play is ever needed.
        public string Address { get { return "127.0.0.1"; } }
        public string Gateway { get { return "127.0.0.1"; } }
        public bool IsDhcpEnabled { get { return true; } }
        public bool IsValid { get { return true; } }
        public string PrimaryDns { get { return "8.8.8.8"; } }
        public string SecondaryDns { get { return "1.1.1.1"; } }
        public string SubnetMask { get { return "255.0.0.0"; } }
    }
}
