// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.IO;

namespace PortRuntime
{
    /// <summary>
    /// Optional runtime configuration for PortRuntime, loaded from port.ini in the game root
    /// and overridable via MAIMAI_PORT_* environment variables. Missing files use safe defaults.
    /// </summary>
    public sealed class PortConfig
    {
        public const string FileName = "port.ini";
        public const int DefaultSelectHoldFrames = 4;
        public const float DefaultSelectViewportY = 0.77f;
        public const float DefaultTouchRadius = 0.02f;

        private static volatile PortConfig _current;

        public bool InputTrace { get; private set; }
        public bool MirrorRingButtons { get; private set; }
        public int SelectHoldFrames { get; private set; }
        public float SelectViewportY { get; private set; }
        public bool StopgapLayout { get; private set; }
        public bool LoadMods { get; private set; }
        public bool HarmonyProbe { get; private set; }
        public bool ModLogToUnity { get; private set; }
        /// <summary>Hit-test every Android touch sample in libdxroid instead of Unity's one point per frame.</summary>
        public bool TouchEvents { get; private set; }
        /// <summary>Finger radius as a fraction of the touch panel's width (0 = a point).</summary>
        public float TouchRadius { get; private set; }

        public PortConfig()
        {
            TouchEvents = true;
            TouchRadius = DefaultTouchRadius;
            InputTrace = false;
            MirrorRingButtons = true;
            SelectHoldFrames = DefaultSelectHoldFrames;
            SelectViewportY = DefaultSelectViewportY;
            StopgapLayout = true;
            LoadMods = true;
            HarmonyProbe = true;
            ModLogToUnity = true;
        }

        public static PortConfig Current
        {
            get
            {
                var cfg = _current;
                if (cfg == null)
                {
                    cfg = Load(FileName, Environment.GetEnvironmentVariable);
                    _current = cfg;
                }
                return cfg;
            }
        }

        public static PortConfig ReloadFromCurrentDirectory()
        {
            var cfg = Load(FileName, Environment.GetEnvironmentVariable);
            _current = cfg;
            return cfg;
        }

        public static void SetForTesting(PortConfig config)
        {
            _current = config;
        }

        public static PortConfig Load(string path, Func<string, string> getEnv)
        {
            var cfg = new PortConfig();
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try
                {
                    using (var sr = new StreamReader(path))
                        cfg.ApplyReader(sr);
                }
                catch
                {
                    // Keep defaults if port.ini cannot be read.
                }
            }
            if (getEnv != null)
                cfg.ApplyEnv(getEnv);
            return cfg;
        }

        public static PortConfig Parse(TextReader reader)
        {
            var cfg = new PortConfig();
            if (reader != null)
                cfg.ApplyReader(reader);
            return cfg;
        }

        private void ApplyReader(TextReader reader)
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                int hash = line.IndexOf('#');
                int semi = line.IndexOf(';');
                int comment = hash >= 0 && semi >= 0 ? Math.Min(hash, semi) : Math.Max(hash, semi);
                if (comment >= 0)
                    line = line.Substring(0, comment);
                line = line.Trim();
                if (line.Length == 0 || line[0] == '[')
                    continue;
                int eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                ApplySetting(key, value);
            }
        }

        private void ApplyEnv(Func<string, string> getEnv)
        {
            ApplyEnvKey(getEnv, "MAIMAI_PORT_INPUT_TRACE", "InputTrace");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_MIRROR_BUTTONS", "MirrorRingButtons");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_SELECT_HOLD_FRAMES", "SelectHoldFrames");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_SELECT_VIEWPORT_Y", "SelectViewportY");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_STOPGAP_LAYOUT", "StopgapLayout");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_LOAD_MODS", "LoadMods");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_HARMONY_PROBE", "HarmonyProbe");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_MOD_LOG", "ModLogToUnity");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_TOUCH_EVENTS", "TouchEvents");
            ApplyEnvKey(getEnv, "MAIMAI_PORT_TOUCH_RADIUS", "TouchRadius");
        }

        private void ApplyEnvKey(Func<string, string> getEnv, string envName, string settingKey)
        {
            string val = getEnv(envName);
            if (!string.IsNullOrEmpty(val))
                ApplySetting(settingKey, val.Trim());
        }

        private void ApplySetting(string key, string value)
        {
            if (string.Equals(key, "InputTrace", StringComparison.OrdinalIgnoreCase))
            {
                bool parsed;
                if (TryParseBool(value, out parsed))
                    InputTrace = parsed;
            }
            else if (string.Equals(key, "MirrorRingButtons", StringComparison.OrdinalIgnoreCase))
            {
                bool parsed;
                if (TryParseBool(value, out parsed))
                    MirrorRingButtons = parsed;
            }
            else if (string.Equals(key, "SelectHoldFrames", StringComparison.OrdinalIgnoreCase))
            {
                int parsed;
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                    SelectHoldFrames = Clamp(parsed, 0, 60);
            }
            else if (string.Equals(key, "SelectViewportY", StringComparison.OrdinalIgnoreCase))
            {
                float parsed;
                if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) && !float.IsNaN(parsed) && !float.IsInfinity(parsed))
                    SelectViewportY = Clamp(parsed, 0.0f, 1.0f);
            }
            else if (string.Equals(key, "StopgapLayout", StringComparison.OrdinalIgnoreCase))
            {
                bool parsed;
                if (TryParseBool(value, out parsed))
                    StopgapLayout = parsed;
            }
            else if (string.Equals(key, "LoadMods", StringComparison.OrdinalIgnoreCase))
            {
                bool parsed;
                if (TryParseBool(value, out parsed))
                    LoadMods = parsed;
            }
            else if (string.Equals(key, "HarmonyProbe", StringComparison.OrdinalIgnoreCase))
            {
                bool parsed;
                if (TryParseBool(value, out parsed))
                    HarmonyProbe = parsed;
            }
            else if (string.Equals(key, "ModLogToUnity", StringComparison.OrdinalIgnoreCase))
            {
                bool parsed;
                if (TryParseBool(value, out parsed))
                    ModLogToUnity = parsed;
            }
            else if (string.Equals(key, "TouchEvents", StringComparison.OrdinalIgnoreCase))
            {
                bool parsed;
                if (TryParseBool(value, out parsed))
                    TouchEvents = parsed;
            }
            else if (string.Equals(key, "TouchRadius", StringComparison.OrdinalIgnoreCase))
            {
                float parsed;
                if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) && !float.IsNaN(parsed) && !float.IsInfinity(parsed))
                    TouchRadius = Clamp(parsed, 0.0f, 0.1f);
            }
        }

        private static bool TryParseBool(string value, out bool result)
        {
            if (string.Equals(value, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "on", StringComparison.OrdinalIgnoreCase))
            {
                result = true;
                return true;
            }
            if (string.Equals(value, "0", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "no", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "off", StringComparison.OrdinalIgnoreCase))
            {
                result = false;
                return true;
            }
            result = false;
            return false;
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
