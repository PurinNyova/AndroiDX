// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.SerialId and System.KeychipId/BoardId (listed in overrides.txt). The game sends the keychip
// to the title server as its client id; ALL.Net servers with keychip checks match it (AquaDX: 11-char serial).
using System.IO;

namespace AMDaemonFake
{
    internal static class Keychip
    {
        public const string ConfigFile = "network.ini";
        private static string _value;

        /// <summary>Keychip= from network.ini, else segatools' default. Read once.</summary>
        public static string Value
        {
            get
            {
                if (_value == null)
                {
                    string server, keychip;
                    AllnetClient.ReadConfig(Path.Combine(Directory.GetCurrentDirectory(), ConfigFile), out server, out keychip);
                    _value = string.IsNullOrEmpty(keychip) ? AllnetClient.DefaultKeychip : keychip;
                }
                return _value;
            }
        }
    }
}

namespace AMDaemon
{
    public partial struct SerialId : global::System.IEquatable<global::AMDaemon.SerialId>
    {
        public static readonly global::System.Int32 ShortLength = 11;
        public static readonly global::System.Int32 StandardLength = 16;

        private readonly string _value; // "A69E-01A88888888" form

        internal SerialId(string value) { _value = value; }

        public global::System.Boolean IsEmpty { get { return string.IsNullOrEmpty(_value); } }
        public global::System.String Value { get { return _value ?? ""; } }
        public global::System.String ShortValue { get { return global::AMDaemonFake.AllnetClient.ShortSerial(_value); } }

        public global::System.Boolean Equals(global::AMDaemon.SerialId other) { return Value == other.Value; }
        public override global::System.Boolean Equals(global::System.Object obj) { return obj is SerialId && Equals((SerialId)obj); }
        public override global::System.Int32 GetHashCode() { return Value.GetHashCode(); }
        public override global::System.String ToString() { return Value; }
        public global::System.String ToString(global::System.Boolean useShort) { return useShort ? ShortValue : Value; }
        public static global::System.Boolean operator ==(global::AMDaemon.SerialId l, global::AMDaemon.SerialId r) { return l.Equals(r); }
        public static global::System.Boolean operator !=(global::AMDaemon.SerialId l, global::AMDaemon.SerialId r) { return !l.Equals(r); }
    }

    public static partial class System
    {
        public static global::AMDaemon.SerialId KeychipId
        {
            get { global::AMDaemonFake.Trace.Call("AMDaemon.System.KeychipId"); return new SerialId(global::AMDaemonFake.Keychip.Value); }
        }

        // segatools' default board id; the title server only echoes it back.
        public static global::AMDaemon.SerialId BoardId
        {
            get { global::AMDaemonFake.Trace.Call("AMDaemon.System.BoardId"); return new SerialId("AAV0-01A99999999"); }
        }
    }
}
