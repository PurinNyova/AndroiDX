// SPDX-License-Identifier: GPL-3.0-only
// Hand-written AMDaemon.Version (whole type listed in overrides.txt): major.minor.patch packed as major<<16 | minor<<8 | patch,
// within the daemon's limits (major 65535, minor 255, patch 255; same values maimai-linux reports).
namespace AMDaemon
{
    public partial struct Version : global::System.IComparable<global::AMDaemon.Version>, global::System.IEquatable<global::AMDaemon.Version>
    {
        public static readonly global::System.UInt32 MajorLimit = 65535;
        public static readonly global::System.UInt32 MinorLimit = 255;
        public static readonly global::System.UInt32 PatchLimit = 255;
        public static readonly global::AMDaemon.Version Zero = new Version(0);

        private readonly uint _v;
        internal Version(uint value) { _v = value; }

        public global::System.UInt32 Value { get { return _v; } }
        public global::System.UInt32 Major { get { return _v >> 16; } }
        public global::System.UInt32 Minor { get { return (_v >> 8) & 0xff; } }
        public global::System.UInt32 Patch { get { return _v & 0xff; } }

        public static global::System.Boolean CanMake(global::System.UInt32 major, global::System.UInt32 minor, global::System.UInt32 patch)
        {
            return major <= MajorLimit && minor <= MinorLimit && patch <= PatchLimit;
        }
        public static global::AMDaemon.Version Make(global::System.UInt32 major, global::System.UInt32 minor, global::System.UInt32 patch)
        {
            return CanMake(major, minor, patch) ? new Version(major << 16 | minor << 8 | patch) : Zero;
        }

        // "1.65.00" / "1.65.0"
        public static global::System.Boolean CanMake(global::System.String src) { uint a, b, c; return TryParse(src, out a, out b, out c); }
        public static global::AMDaemon.Version Make(global::System.String src) { uint a, b, c; return TryParse(src, out a, out b, out c) ? Make(a, b, c) : Zero; }

        private static bool TryParse(string s, out uint a, out uint b, out uint c)
        {
            a = b = c = 0;
            var p = (s ?? "").Split('.');
            return p.Length == 3 && uint.TryParse(p[0], out a) && uint.TryParse(p[1], out b) && uint.TryParse(p[2], out c) && CanMake(a, b, c);
        }

        public override global::System.String ToString() { return ToString(false); }
        public global::System.String ToString(global::System.Boolean withPatch)
        {
            return withPatch ? Major + "." + Minor.ToString("00") + "." + Patch.ToString("00") : Major + "." + Minor.ToString("00");
        }

        public global::System.Int32 CompareTo(global::AMDaemon.Version other) { return _v.CompareTo(other._v); }
        public global::System.Boolean Equals(global::AMDaemon.Version other) { return _v == other._v; }
        public override global::System.Boolean Equals(global::System.Object obj) { return obj is Version && Equals((Version)obj); }
        public override global::System.Int32 GetHashCode() { return (int)_v; }
        public static global::System.Boolean operator ==(global::AMDaemon.Version l, global::AMDaemon.Version r) { return l._v == r._v; }
        public static global::System.Boolean operator !=(global::AMDaemon.Version l, global::AMDaemon.Version r) { return l._v != r._v; }
        public static global::System.Boolean operator <(global::AMDaemon.Version l, global::AMDaemon.Version r) { return l._v < r._v; }
        public static global::System.Boolean operator >(global::AMDaemon.Version l, global::AMDaemon.Version r) { return l._v > r._v; }
        public static global::System.Boolean operator <=(global::AMDaemon.Version l, global::AMDaemon.Version r) { return l._v <= r._v; }
        public static global::System.Boolean operator >=(global::AMDaemon.Version l, global::AMDaemon.Version r) { return l._v >= r._v; }
    }
}
