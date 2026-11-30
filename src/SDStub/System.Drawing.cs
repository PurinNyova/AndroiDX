// SPDX-License-Identifier: GPL-3.0-only
// Pure-managed drop-in replacement for the APK's System.Drawing.dll.
//
// Unity's Android Mono player ships System.Drawing.dll but no libgdiplus.so, so the
// stock assembly explodes (DllNotFoundException: gdiplus) as soon as System.Drawing.Color
// statics run — which MelonLoader's logger does at mod boot. The game itself never
// touches System.Drawing, and the only type the MelonLoader net35 stack references is
// Color (verified by scanning every operand/field/attribute of MelonLoader.dll and the
// mod stack; see tools/deploy_mod_stack.ps1). So the APK gets this stub instead:
// same assembly identity (System.Drawing 4.0.0.0), Color implemented without GDI+.
namespace System.Drawing
{
    public struct Color
    {
        private readonly byte _r;
        private readonly byte _g;
        private readonly byte _b;
        private readonly byte _a;

        private Color(byte r, byte g, byte b, byte a)
        {
            _r = r; _g = g; _b = b; _a = a;
        }

        public static readonly Color Empty = default(Color);

        public byte A { get { return _a; } }
        public byte R { get { return _r; } }
        public byte G { get { return _g; } }
        public byte B { get { return _b; } }
        public bool IsEmpty { get { return _a == 0 && _r == 0 && _g == 0 && _b == 0; } }

        public int ToArgb()
        {
            return (_a << 24) | (_r << 16) | (_g << 8) | _b;
        }

        public static Color FromArgb(int argb)
        {
            return new Color((byte)(argb >> 16 & 0xff), (byte)(argb >> 8 & 0xff), (byte)(argb & 0xff), (byte)(argb >> 24 & 0xff));
        }

        public static Color FromArgb(int alpha, Color baseColor)
        {
            return new Color(baseColor._r, baseColor._g, baseColor._b, (byte)(alpha & 0xff));
        }

        public static Color FromArgb(int red, int green, int blue)
        {
            return new Color((byte)(red & 0xff), (byte)(green & 0xff), (byte)(blue & 0xff), 255);
        }

        public static Color FromArgb(int alpha, int red, int green, int blue)
        {
            return new Color((byte)(red & 0xff), (byte)(green & 0xff), (byte)(blue & 0xff), (byte)(alpha & 0xff));
        }

        public static bool operator ==(Color left, Color right)
        {
            return left._r == right._r && left._g == right._g && left._b == right._b && left._a == right._a;
        }

        public static bool operator !=(Color left, Color right)
        {
            return !(left == right);
        }

        public override bool Equals(object obj)
        {
            return obj is Color other && this == other;
        }

        public override int GetHashCode()
        {
            return _r << 24 | _g << 16 | _b << 8 | _a;
        }

        public override string ToString()
        {
            return "Color [A=" + _a + ", R=" + _r + ", G=" + _g + ", B=" + _b + "]";
        }

        // The named colors referenced by MelonLoader (work/q/colmem.cs scan).
        public static Color Black { get { return new Color(0, 0, 0, 255); } }
        public static Color CornflowerBlue { get { return new Color(100, 149, 237, 255); } }
        public static Color Cyan { get { return new Color(0, 255, 255, 255); } }
        public static Color DarkBlue { get { return new Color(0, 0, 139, 255); } }
        public static Color DarkCyan { get { return new Color(0, 139, 139, 255); } }
        public static Color DarkGray { get { return new Color(169, 169, 169, 255); } }
        public static Color DarkGreen { get { return new Color(0, 100, 0, 255); } }
        public static Color DarkMagenta { get { return new Color(139, 0, 139, 255); } }
        public static Color DarkRed { get { return new Color(139, 0, 0, 255); } }
        public static Color IndianRed { get { return new Color(205, 92, 92, 255); } }
        public static Color LightGray { get { return new Color(211, 211, 211, 255); } }
        public static Color LimeGreen { get { return new Color(50, 205, 50, 255); } }
        public static Color Magenta { get { return new Color(255, 0, 255, 255); } }
        public static Color Red { get { return new Color(255, 0, 0, 255); } }
        public static Color White { get { return new Color(255, 255, 255, 255); } }
        public static Color Yellow { get { return new Color(255, 255, 0, 255); } }

        // Common additional named colors for third-party MelonLoader mods.
        public static Color Transparent { get { return new Color(255, 255, 255, 0); } }
        public static Color Blue { get { return new Color(0, 0, 255, 255); } }
        public static Color Gold { get { return new Color(255, 215, 0, 255); } }
        public static Color Gray { get { return new Color(128, 128, 128, 255); } }
        public static Color Green { get { return new Color(0, 128, 0, 255); } }
        public static Color Orange { get { return new Color(255, 165, 0, 255); } }
        public static Color Pink { get { return new Color(255, 192, 203, 255); } }
        public static Color Purple { get { return new Color(128, 0, 128, 255); } }
        public static Color Silver { get { return new Color(192, 192, 192, 255); } }
    }
}
