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
        [DllImport("dxroid")] private static extern int dxroid_set_sensors(float[] xy, int[] counts, int[] bits, int n, float radius, float w, float h);
        [DllImport("dxroid")] private static extern ulong dxroid_take_touch();
        [DllImport("dxroid")] private static extern int dxroid_touch_mode(int ini);
        [DllImport("dxroid")] private static extern int dxroid_touch_radius(int iniMilli);

        /// <summary>Finger radius (fraction of the panel width). Starts from port.ini; the menu slider changes it live.</summary>
        public static float TouchRadius(float ini)
        {
            if (_off) return ini;
            try { return dxroid_touch_radius((int)Math.Round(ini * 1000f)) / 1000f; }
            catch (Exception) { _off = true; TouchReady = false; return ini; }
        }

        /// <summary>Event touch on? Starts from port.ini's TouchEvents; the overlay menu can flip it live.</summary>
        public static bool TouchEvents(bool ini)
        {
            if (_off) return ini;
            try { return dxroid_touch_mode(ini ? 1 : 0) != 0; }
            catch (Exception) { _off = true; TouchReady = false; return ini; }
        }

        private static bool _off;

        /// <summary>True once sensor polygons are in libdxroid, so TakeTouch has event-driven data.</summary>
        public static bool TouchReady { get; private set; }

        /// <summary>Hands the sensor polygons (Unity screen pixels) to the native hit test; n = 0 turns it off.</summary>
        public static void SetSensors(float[] xy, int[] counts, int[] bits, int n, float radius, float w, float h)
        {
            if (_off) return;
            try { TouchReady = dxroid_set_sensors(xy, counts, bits, n, radius, w, h) != 0 && n > 0; }
            catch (Exception) { _off = true; TouchReady = false; }
        }

        /// <summary>Sensors under a finger now, plus every sensor any touch sample crossed since the last call.</summary>
        public static ulong TakeTouch()
        {
            if (_off) return 0;
            try { return dxroid_take_touch(); }
            catch (Exception) { _off = true; TouchReady = false; return 0; }
        }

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
