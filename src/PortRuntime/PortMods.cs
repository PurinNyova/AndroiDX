// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace PortRuntime
{
    /// <summary>
    /// Boots MelonLoader mods (AquaMai) without MelonLoader's native bootstrap, which cannot
    /// run on Android. Invokes the same managed members its Bootstrap would, in order:
    /// environment paths, logger (+ live Unity log bridge), the Mods/ scan, then the harmony/
    /// application-start events. Skipped on purpose: the native console, the mono-library
    /// resolver and the support modules. All reflection: MelonLoader.dll ships with the game
    /// data, not with the port.
    /// </summary>
    internal static class PortMods
    {
        private static bool _done;
        private static bool _resolverHooked;
        private static string _gameRoot;
        private static string _mlDir;

        // One-shot from PortInput.Update: by the first game frame Unity is fully booted,
        // which matches when MelonLoader raises OnApplicationStart on PC.
        public static void Init()
        {
            if (_done)
                return;
            _done = true;
            try { Boot(PortPaths.GameRoot); }
            catch (Exception ex) { UnityEngine.Debug.LogError("[PortMods] boot failed: " + ex); }
        }

        internal static void BootForTesting(string root)
        {
            Boot(root);
        }

        internal static void ResetStateForTesting()
        {
            _done = false;
            _gameRoot = null;
            _mlDir = null;
        }

        private static void Boot(string root)
        {
            var cfg = PortConfig.Current;
            if (!cfg.LoadMods)
            {
                UnityEngine.Debug.Log("[PortMods] skipped (LoadMods=0)");
                return;
            }
            if (string.IsNullOrEmpty(root))
                return;

            string modsDir = Path.Combine(root, "Mods");
            string mlDir = Path.Combine(root, "MelonLoader");
            string mlDll = Path.Combine(mlDir, "MelonLoader.dll");
            if (!Directory.Exists(modsDir) || !File.Exists(mlDll))
                return; // no mod stack deployed

            _gameRoot = root;
            _mlDir = mlDir;

            // Ensure standard MelonLoader directories exist before Preferences/Logger touch them.
            Directory.CreateDirectory(Path.Combine(root, "UserData"));
            Directory.CreateDirectory(Path.Combine(root, "UserLibs"));
            Directory.CreateDirectory(Path.Combine(mlDir, "Logs"));

            if (!_resolverHooked)
            {
                AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
                _resolverHooked = true;
            }

            var sw = Stopwatch.StartNew();
            var melonAsm = Assembly.LoadFrom(mlDll);
            UnityEngine.Debug.Log("[PortMods] MelonLoader " + MelonVersion(melonAsm.GetName().Version)
                + ", loading mods from " + modsDir + " (+" + sw.ElapsedMilliseconds + "ms)");

            // The order Core.Initialize/Start uses on PC, minus the native steps.
            CallStatic(melonAsm, "MelonLoader.Utils.MelonEnvironment", "set_MelonLoaderDirectory", _mlDir);
            CallStatic(melonAsm, "MelonLoader.Utils.MelonEnvironment", "set_GameRootDirectory", root);
            TryCallStatic(melonAsm, "MelonLoader.Pastel.ConsoleExtensions", "Disable");
            CallStatic(melonAsm, "MelonLoader.MelonLogger", "Setup");
            if (cfg.ModLogToUnity)
                HookMelonLogger(melonAsm);
            UnityEngine.Debug.Log("[PortMods] step: env + logger ready (+" + sw.ElapsedMilliseconds + "ms)");

            if (cfg.HarmonyProbe)
            {
                HarmonyProbe(sw);
            }

            var handler = melonAsm.GetType("MelonLoader.MelonHandler", true);
            var loadDir = handler.GetMethod("LoadMelonsFromDirectory", BindingFlags.Public | BindingFlags.Static);
            loadDir = loadDir.MakeGenericMethod(melonAsm.GetType("MelonLoader.MelonMod", true));
            loadDir.Invoke(null, new object[] { modsDir });
            UnityEngine.Debug.Log("[PortMods] step: LoadMelonsFromDirectory done (+" + sw.ElapsedMilliseconds + "ms)");

            // Core.Start tail order: harmony init, then application start (runs OnInitializeMelon).
            Raise(melonAsm, "MelonHarmonyInit");
            UnityEngine.Debug.Log("[PortMods] step: MelonHarmonyInit raised (+" + sw.ElapsedMilliseconds + "ms)");
            Raise(melonAsm, "OnApplicationStart");
            UnityEngine.Debug.Log("[PortMods] step: OnApplicationStart raised (+" + sw.ElapsedMilliseconds + "ms)");
            TryCallStatic(melonAsm, "MelonLoader.MelonLogger", "Flush");
            UnityEngine.Debug.Log("[PortMods] mod boot finished (total " + sw.ElapsedMilliseconds + "ms)");
        }

        // Mirrors MelonLogger output into UnityEngine.Debug so mod registration and AquaMai's
        // "> Applying ..." progress stream live to Android logcat instead of Latest.log only.
        private static void HookMelonLogger(Assembly melonAsm)
        {
            var loggerType = melonAsm.GetType("MelonLoader.MelonLogger", false);
            if (loggerType == null)
                return;

            BindStaticEvent(loggerType, "MsgCallbackHandler", "OnMelonMsg");
            BindStaticEvent(loggerType, "WarningCallbackHandler", "OnMelonWarning");
            BindStaticEvent(loggerType, "ErrorCallbackHandler", "OnMelonError");
        }

        private static void BindStaticEvent(Type type, string eventName, string handlerMethod)
        {
            var evt = type.GetEvent(eventName, BindingFlags.Public | BindingFlags.Static);
            if (evt == null)
                return;
            var method = typeof(PortMods).GetMethod(handlerMethod, BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
                return;
            var del = Delegate.CreateDelegate(evt.EventHandlerType, method, false);
            if (del != null)
                evt.AddEventHandler(null, del);
        }

        private static void OnMelonMsg(ConsoleColor nameColor, ConsoleColor textColor, string namesection, string txt)
        {
            string prefix = string.IsNullOrEmpty(namesection) ? "[ML] " : "[ML:" + namesection + "] ";
            UnityEngine.Debug.Log(prefix + (txt ?? ""));
        }

        private static void OnMelonWarning(string namesection, string txt)
        {
            string prefix = string.IsNullOrEmpty(namesection) ? "[ML] " : "[ML:" + namesection + "] ";
            UnityEngine.Debug.LogWarning(prefix + (txt ?? ""));
        }

        private static void OnMelonError(string namesection, string txt)
        {
            string prefix = string.IsNullOrEmpty(namesection) ? "[ML] " : "[ML:" + namesection + "] ";
            UnityEngine.Debug.LogError(prefix + (txt ?? ""));
        }

        // Applies one no-op Harmony postfix to PortInput.GetKey before anything else uses Harmony.
        // If HarmonyX/MonoMod detours cannot run on this runtime, the failure shows up HERE with a
        // precise log line instead of deep inside a mod's PatchAll.
        private static void HarmonyProbe(Stopwatch sw)
        {
            var harmonyAsm = Assembly.LoadFrom(Path.Combine(_mlDir, "0Harmony.dll"));
            var harmonyType = harmonyAsm.GetType("HarmonyLib.Harmony", true);
            var harmony = Activator.CreateInstance(harmonyType, new object[] { "PortModsProbe" });
            var harmonyMethodType = harmonyAsm.GetType("HarmonyLib.HarmonyMethod", true);
            var noop = typeof(PortMods).GetMethod("NoopPostfix", BindingFlags.NonPublic | BindingFlags.Static);
            var harmonyMethod = Activator.CreateInstance(harmonyMethodType, new object[] { noop });
            var original = typeof(PortInput).GetMethod("GetKey", BindingFlags.Public | BindingFlags.Static);
            var bf = BindingFlags.Public | BindingFlags.Instance;
            var patch = harmonyType.GetMethods(bf).Single(x => x.Name == "Patch"
                && x.GetParameters().Length == 6 && x.GetParameters()[0].ParameterType == typeof(MethodBase));
            patch.Invoke(harmony, new object[] { original, null, harmonyMethod, null, null, null });
            UnityEngine.Debug.Log("[PortMods] step: Harmony detour probe ok (+" + sw.ElapsedMilliseconds + "ms)");
        }

        private static void NoopPostfix() { }

        private static string MelonVersion(Version v) { return v == null ? "?" : v.ToString(); }

        private static void CallStatic(Assembly asm, string typeName, string method, params object[] args)
        {
            var type = asm.GetType(typeName, true);
            var m = type.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (m == null)
                throw new MissingMethodException(typeName + "::" + method);
            m.Invoke(null, args);
        }

        private static void TryCallStatic(Assembly asm, string typeName, string method, params object[] args)
        {
            try
            {
                var type = asm.GetType(typeName, false);
                if (type == null) return;
                var m = type.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (m != null) m.Invoke(null, args);
            }
            catch { /* optional helper */ }
        }

        private static void Raise(Assembly asm, string eventName)
        {
            var events = asm.GetType("MelonLoader.MelonEvents", true);
            var field = events.GetField(eventName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null)
                throw new MissingFieldException("MelonLoader.MelonEvents::" + eventName);
            var evt = field.GetValue(null);
            var invoke = evt.GetType().GetMethod("Invoke", BindingFlags.Public | BindingFlags.Instance);
            if (invoke == null)
                throw new MissingMethodException(evt.GetType().FullName + "::Invoke");
            invoke.Invoke(evt, null);
        }

        // MelonLoader.dll references support DLLs that the game does not ship
        // (0Harmony, MonoMod.*, Tomlet, Mono.Cecil, ...); they sit next to MelonLoader.dll.
        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            if (string.IsNullOrEmpty(_mlDir) || string.IsNullOrEmpty(_gameRoot))
                return null;
            var fileName = new AssemblyName(args.Name).Name + ".dll";
            var dirs = new[]
            {
                _mlDir,
                Path.Combine(_gameRoot, "Mods"),
                Path.Combine(_gameRoot, "UserLibs"),
            };
            foreach (var dir in dirs)
            {
                try
                {
                    var path = Path.Combine(dir, fileName);
                    if (File.Exists(path))
                        return Assembly.LoadFrom(path);
                }
                catch { /* probe next dir */ }
            }
            return null;
        }
    }
}
