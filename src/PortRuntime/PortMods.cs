// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace PortRuntime
{
    /// <summary>
    /// Boots MelonLoader mods (AquaMai) without MelonLoader's native bootstrap, which cannot
    /// run on Android. Invokes the same managed members its Bootstrap would, in order:
    /// environment paths, logger, the Mods/ scan, then the harmony/application-start events.
    /// Skipped on purpose: the native console, the mono-library resolver and the support
    /// modules (none of them can run on Android, none are needed to load mods).
    /// All reflection: MelonLoader.dll ships with the game data, not with the port.
    /// </summary>
    internal static class PortMods
    {
        private static bool _done;
        private static string _mlDir;

        // One-shot from PortInput.Update: by the first game frame Unity is fully booted,
        // which matches when MelonLoader raises OnApplicationStart on PC.
        public static void Init()
        {
            if (_done)
                return;
            _done = true;
            try { Boot(); }
            catch (Exception ex) { UnityEngine.Debug.LogError("[PortMods] boot failed: " + ex); }
        }

        private static void Boot()
        {
            string root = PortPaths.GameRoot;
            if (root == null)
                return;
            string modsDir = Path.Combine(root, "Mods");
            _mlDir = Path.Combine(root, "MelonLoader");
            if (!Directory.Exists(modsDir) || !File.Exists(Path.Combine(_mlDir, "MelonLoader.dll")))
                return; // no mod stack deployed

            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

            var melonAsm = Assembly.LoadFrom(Path.Combine(_mlDir, "MelonLoader.dll"));
            UnityEngine.Debug.Log("[PortMods] MelonLoader " + melionVersion(melonAsm.GetName().Version) + ", loading mods from " + modsDir);

            // The order Core.Initialize/Start uses on PC, minus the native steps.
            CallStatic(melonAsm, "MelonLoader.Utils.MelonEnvironment", "set_MelonLoaderDirectory", _mlDir);
            UnityEngine.Debug.Log("[PortMods] step: MelonLoaderDirectory set");
            CallStatic(melonAsm, "MelonLoader.Utils.MelonEnvironment", "set_GameRootDirectory", root);
            UnityEngine.Debug.Log("[PortMods] step: GameRootDirectory set");
            CallStatic(melonAsm, "MelonLoader.MelonLogger", "Setup");
            UnityEngine.Debug.Log("[PortMods] step: MelonLogger.Setup done");

            HarmonyProbe();

            var handler = melonAsm.GetType("MelonLoader.MelonHandler", true);
            var loadDir = handler.GetMethod("LoadMelonsFromDirectory", BindingFlags.Public | BindingFlags.Static);
            loadDir = loadDir.MakeGenericMethod(melonAsm.GetType("MelonLoader.MelonMod", true));
            loadDir.Invoke(null, new object[] { modsDir });
            UnityEngine.Debug.Log("[PortMods] step: LoadMelonsFromDirectory done");

            // Core.Start tail order: harmony init, then application start (runs OnInitializeMelon).
            Raise(melonAsm, "MelonHarmonyInit");
            UnityEngine.Debug.Log("[PortMods] step: MelonHarmonyInit raised");
            Raise(melonAsm, "OnApplicationStart");
            UnityEngine.Debug.Log("[PortMods] step: OnApplicationStart raised");
            UnityEngine.Debug.Log("[PortMods] mod boot finished");
        }

        // Applies one no-op Harmony postfix to PortInput.GetKey before anything else uses Harmony.
        // If HarmonyX/MonoMod detours cannot run on this runtime (Android Mono has no exported
        // mono_* symbols), the hang/failure shows up HERE with a precise log line, instead of
        // freezing the game inside the MelonLoader boot with no clue.
        private static void HarmonyProbe()
        {
            var harmonyAsm = Assembly.LoadFrom(Path.Combine(_mlDir, "0Harmony.dll"));
            var harmonyType = harmonyAsm.GetType("HarmonyLib.Harmony", true);
            var harmony = System.Activator.CreateInstance(harmonyType, new object[] { "PortModsProbe" });
            UnityEngine.Debug.Log("[PortMods] step: Harmony ctor ok");
            var harmonyMethodType = harmonyAsm.GetType("HarmonyLib.HarmonyMethod", true);
            var noop = typeof(PortMods).GetMethod("NoopPostfix", BindingFlags.NonPublic | BindingFlags.Static);
            var harmonyMethod = System.Activator.CreateInstance(harmonyMethodType, new object[] { noop });
            var original = typeof(PortInput).GetMethod("GetKey", BindingFlags.Public | BindingFlags.Static);
            var bf = BindingFlags.Public | BindingFlags.Instance;
            var patch = harmonyType.GetMethods(bf).Single(x => x.Name == "Patch"
                && x.GetParameters().Length == 6 && x.GetParameters()[0].ParameterType == typeof(System.Reflection.MethodBase));
            patch.Invoke(harmony, new object[] { original, null, harmonyMethod, null, null, null });
            UnityEngine.Debug.Log("[PortMods] step: Harmony detour probe ok (patch applied)");
            var unpatch = harmonyType.GetMethods(bf).Single(x => x.Name == "Unpatch"
                && x.GetParameters().Length == 3 && x.GetParameters()[0].ParameterType == typeof(System.Reflection.MethodBase));
            unpatch.Invoke(harmony, new object[] { original, "PortModsProbe", -1 });
            UnityEngine.Debug.Log("[PortMods] step: Harmony detour probe ok (unpatched)");
        }

        private static void NoopPostfix() { }

        private static string melionVersion(Version v) { return v == null ? "?" : v.ToString(); }

        private static void CallStatic(Assembly asm, string typeName, string method, params object[] args)
        {
            var type = asm.GetType(typeName, true);
            var m = type.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (m == null)
                throw new MissingMethodException(typeName + "::" + method);
            m.Invoke(null, args);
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

        // MelonLoader.dll references a dozen support DLLs that the game does not ship
        // (0Harmony, MonoMod.*, Tomlet, Mono.Cecil, ...); they sit next to MelonLoader.dll.
        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            var fileName = new AssemblyName(args.Name).Name + ".dll";
            string root = PortPaths.GameRoot;
            var dirs = new[]
            {
                _mlDir,
                Path.Combine(root, "Mods"),
                Path.Combine(root, "UserLibs"),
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
