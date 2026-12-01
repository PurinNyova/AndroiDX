// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Runtime.InteropServices;

namespace PortRuntime
{
    /// <summary>
    /// Link to the Java overlay menu through libdxroid.so: menu button presses in (PortInputState bits),
    /// frame times and the live sensor mask out. Without the library (desktop, host tests) it is a no-op.
    /// </summary>
    public static class PortOverlay
    {
        [DllImport("dxroid")] private static extern uint dxroid_buttons();
        [DllImport("dxroid")] private static extern void dxroid_frame(float ms);
        [DllImport("dxroid")] private static extern void dxroid_touch(ulong mask);

        private static bool _off;

        public static uint Buttons()
        {
            if (_off) return 0;
            try { return dxroid_buttons(); }
            catch (Exception) { _off = true; return 0; } // DllNotFound / EntryPointNotFound: no menu in this build
        }

        public static void Frame(float ms, ulong touch)
        {
            if (_off) return;
            try { dxroid_frame(ms); dxroid_touch(touch); }
            catch (Exception) { _off = true; }
        }
    }
}
