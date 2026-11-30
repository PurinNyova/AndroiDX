#:package Mono.Cecil@0.11.6
// Patches the STAGED net35 MelonLoader.dll for Android Mono (Unity 2018.4):
//   1. Gives managed stub bodies to every [MethodImpl(InternalCall)] method (registered by
//      MelonLoader's Rust Bootstrap on PC; missing on Android).
//   2. Silences MelonConsole (Init/Write*/Flush) — Android stdout blocks/NREs; logs go to Latest.log.
//   3. Removes Process.GetCurrentProcess().MainModule / ProcessName calls in the mod registration
//      path (IsGameIl2Cpp, MelonEnvironment.GameExecutablePath, MelonBase.FindIncompatiblitiesFromContext).
//   4. Disables MelonPreferences' FileSystemWatcher (avoids MonoMod DynamicMethodDefinition inside
//      MelonPreferences..cctor and watching /sdcard).
//   5. Neuters Pastel.ConsoleExtensions (avoids compiling 4 RegexOptions.Compiled regexes and
//      running ANSI formatting for silenced console output).
//   6. Stubs remaining Windows console/OS helpers (SetConsoleTitle, SetupWineCheck, GetOSVersion).
//   7. Optional --breadcrumbs: injects MelonLogger.WriteLogToFile traces into LoadMelons/Register.
//
// Usage: dotnet run tools/patch_melonloader.cs -- [--breadcrumbs] <staged MelonLoader.dll>
using Mono.Cecil;
using Mono.Cecil.Cil;

bool breadcrumbs = false;
string? path = null;
foreach (var arg in args)
{
    if (arg == "--breadcrumbs") breadcrumbs = true;
    else if (path == null) path = arg;
    else throw new ArgumentException("unexpected argument: " + arg);
}
if (path == null || path.Length == 0)
    throw new ArgumentException("usage: patch_melonloader.cs [--breadcrumbs] <staged MelonLoader.dll>");

using var m = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true });
int patchedIcalls = 0, skippedIcalls = 0;

// 1. Stub every [MethodImpl(InternalCall)] method without importing System.Private.CoreLib.
foreach (var t in m.GetTypes())
foreach (var md in t.Methods)
{
    if ((md.ImplAttributes & MethodImplAttributes.InternalCall) == 0) continue;
    var retName = md.ReturnType.FullName;
    if (retName == "System.Void" ||
        retName == "System.Boolean" || retName == "System.Int32" || retName == "System.UInt32" ||
        retName == "System.IntPtr" || retName == "System.UIntPtr" ||
        !md.ReturnType.IsValueType)
    {
        md.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
        var body = new MethodBody(md);
        md.Body = body;
        var il = body.GetILProcessor();
        if (retName == "System.IntPtr")
        {
            il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
            il.Append(Instruction.Create(OpCodes.Conv_I));
        }
        else if (retName == "System.UIntPtr")
        {
            il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
            il.Append(Instruction.Create(OpCodes.Conv_U));
        }
        else if (retName != "System.Void")
        {
            il.Append(md.ReturnType.IsValueType
                ? Instruction.Create(OpCodes.Ldc_I4_0)
                : Instruction.Create(OpCodes.Ldnull));
        }
        il.Append(Instruction.Create(OpCodes.Ret));
        Console.WriteLine("stubbed icall: " + t.FullName + "::" + md.Name + " -> " + md.ReturnType.Name);
        patchedIcalls++;
    }
    else
    {
        Console.WriteLine("SKIP unhandled icall return " + retName + ": " + t.FullName + "::" + md.Name);
        skippedIcalls++;
    }
}

if (patchedIcalls == 0) throw new InvalidOperationException("no internal calls found - wrong file?");

// 2. Silence MelonConsole (Init/WriteLine/Write/Flush).
var consoleType = RequireType(m, "MelonLoader.Utils.MelonConsole");
int silencedConsole = 0;
foreach (var md in consoleType.Methods)
{
    if (md.Name != "Init" && md.Name != "WriteLine" && md.Name != "Write" && md.Name != "Flush") continue;
    ReplaceWithRet(md);
    silencedConsole++;
}
Console.WriteLine($"silenced {silencedConsole} MelonConsole methods");

// 3. Remove Process.GetCurrentProcess().MainModule / ProcessName from the mod registration path:
//    - MelonAssembly.LoadMelons -> RegisterTypeInIl2Cpp.RegisterAssembly -> IsGameIl2Cpp -> GameExecutablePath
//    - MelonBase.Register -> FindIncompatiblitiesFromContext -> Process.GetCurrentProcess().ProcessName
var utilsType = RequireType(m, "MelonLoader.MelonUtils");
ReplaceWithBool(RequireMethod(utilsType, "IsGameIl2Cpp"), false);
Console.WriteLine("patched: MelonUtils::IsGameIl2Cpp -> false (Mono Android)");

var envType = RequireType(m, "MelonLoader.Utils.MelonEnvironment");
ReplaceWithString(RequireMethod(envType, "get_GameExecutablePath"), "Sinmai.exe");
Console.WriteLine("patched: MelonEnvironment::get_GameExecutablePath -> \"Sinmai.exe\"");

var melonBaseType = RequireType(m, "MelonLoader.MelonBase");
var findIncomp = RequireMethod(melonBaseType, "FindIncompatiblitiesFromContext");
if (findIncomp.ReturnType is not ArrayType incompArray)
    throw new InvalidOperationException("expected array return type on MelonBase::FindIncompatiblitiesFromContext");
{
    var body = new MethodBody(findIncomp);
    findIncomp.Body = body;
    var il = body.GetILProcessor();
    il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
    il.Append(Instruction.Create(OpCodes.Newarr, incompArray.ElementType));
    il.Append(Instruction.Create(OpCodes.Ret));
}
Console.WriteLine("patched: MelonBase::FindIncompatiblitiesFromContext -> empty Incompatibility[]");

// 4. Disable MelonPreferences' FileSystemWatcher (runs inside MelonPreferences..cctor during
//    MelonBase.RegisterCallbacks, calling MonoMod DynamicMethodDefinition + watching /sdcard).
var watcherType = m.GetType("MelonLoader.Preferences.IO.Watcher");
if (watcherType != null)
{
    int watcherPatched = 0;
    foreach (var md in watcherType.Methods)
    {
        if (md.Name == ".ctor" && md.HasBody)
        {
            var baseCtor = md.Body.Instructions
                .Where(i => i.OpCode == OpCodes.Call)
                .Select(i => i.Operand as MethodReference)
                .FirstOrDefault(r => r != null && r.Name == ".ctor");
            if (baseCtor != null)
            {
                var body = new MethodBody(md);
                md.Body = body;
                var il = body.GetILProcessor();
                il.Append(Instruction.Create(OpCodes.Ldarg_0));
                il.Append(Instruction.Create(OpCodes.Call, baseCtor));
                il.Append(Instruction.Create(OpCodes.Ret));
                watcherPatched++;
            }
        }
        else if (md.Name == "Destroy")
        {
            ReplaceWithRet(md);
            watcherPatched++;
        }
    }
    Console.WriteLine($"disabled Preferences.IO.Watcher ({watcherPatched} methods)");
}

// 5. Neuter Pastel.ConsoleExtensions so logging does not compile 4 RegexOptions.Compiled regexes
//    or call kernel32 GetConsoleMode/SetConsoleMode for silenced console output.
var pastelType = m.GetType("MelonLoader.Pastel.ConsoleExtensions");
if (pastelType != null)
{
    int pastelPatched = 0;
    foreach (var md in pastelType.Methods)
    {
        if (md.Name == ".cctor")
        {
            ReplaceWithRet(md);
            pastelPatched++;
        }
        else if ((md.Name == "Pastel" || md.Name == "PastelBg") && md.ReturnType.FullName == "System.String")
        {
            var body = new MethodBody(md);
            md.Body = body;
            var il = body.GetILProcessor();
            il.Append(Instruction.Create(OpCodes.Ldarg_0));
            il.Append(Instruction.Create(OpCodes.Ret));
            pastelPatched++;
        }
    }
    Console.WriteLine($"neutered Pastel.ConsoleExtensions ({pastelPatched} methods)");
}

// 6. Stub remaining Windows-only helpers on MelonUtils.
foreach (var name in new[] { "SetConsoleTitle", "SetupWineCheck" })
{
    var md = utilsType.Methods.FirstOrDefault(x => x.Name == name);
    if (md != null)
    {
        ReplaceWithRet(md);
        Console.WriteLine($"stubbed: MelonUtils::{name} -> ret");
    }
}
var getOs = utilsType.Methods.FirstOrDefault(x => x.Name == "GetOSVersion");
if (getOs != null)
{
    ReplaceWithString(getOs, "Android");
    Console.WriteLine("stubbed: MelonUtils::GetOSVersion -> \"Android\"");
}

// 7. Optional --breadcrumbs: inject Latest.log traces (same-assembly WriteLogToFile, AutoFlush=true)
//    into MelonAssembly.LoadMelons and MelonBase.Register for on-device hang isolation.
if (breadcrumbs)
{
    var loggerType = RequireType(m, "MelonLoader.MelonLogger");
    var writeLog = loggerType.Methods.Single(x => x.Name == "WriteLogToFile" && x.Parameters.Count == 1
        && x.Parameters[0].ParameterType.FullName == "System.String");

    var maType = RequireType(m, "MelonLoader.MelonAssembly");
    var loadMelons = RequireMethod(maType, "LoadMelons");
    WidenShortBranches(loadMelons.Body);
    InsertBreadcrumbBefore(loadMelons.Body, loadMelons.Body.Instructions[0], writeLog, "[ML-trace] MelonAssembly.LoadMelons enter");
    var il2cppCall = loadMelons.Body.Instructions.FirstOrDefault(i => i.Operand is MethodReference r && r.Name == "RegisterAssembly");
    if (il2cppCall != null)
        InsertBreadcrumbBefore(loadMelons.Body, il2cppCall, writeLog, "[ML-trace] MelonAssembly.LoadMelons before RegisterAssembly");
    foreach (var ret in loadMelons.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
        InsertBreadcrumbBefore(loadMelons.Body, ret, writeLog, "[ML-trace] MelonAssembly.LoadMelons exit");

    var register = RequireMethod(melonBaseType, "Register");
    WidenShortBranches(register.Body);
    InsertBreadcrumbBefore(register.Body, register.Body.Instructions[0], writeLog, "[ML-trace] MelonBase.Register enter");
    foreach (var callName in new[] { "RegisterCallbacks", "PrintLoadInfo" })
    {
        var callIns = register.Body.Instructions.FirstOrDefault(i => i.Operand is MethodReference r && r.Name == callName);
        if (callIns != null)
            InsertBreadcrumbBefore(register.Body, callIns, writeLog, "[ML-trace] MelonBase.Register before " + callName);
    }
    foreach (var ret in register.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
        InsertBreadcrumbBefore(register.Body, ret, writeLog, "[ML-trace] MelonBase.Register exit");

    Console.WriteLine("injected --breadcrumbs into MelonAssembly::LoadMelons and MelonBase::Register");
}

m.Write(path);
Console.WriteLine($"patched {patchedIcalls} icalls ({skippedIcalls} skipped) + Android fixes: " + path);

static TypeDefinition RequireType(ModuleDefinition m, string fullName)
    => m.GetType(fullName) ?? throw new InvalidOperationException(fullName + " not found");

static MethodDefinition RequireMethod(TypeDefinition t, string name)
    => t.Methods.SingleOrDefault(x => x.Name == name)
       ?? throw new InvalidOperationException(t.FullName + "::" + name + " not found");

static void ReplaceWithRet(MethodDefinition md)
{
    md.Body = new MethodBody(md);
    md.Body.GetILProcessor().Append(Instruction.Create(OpCodes.Ret));
}

static void ReplaceWithBool(MethodDefinition md, bool value)
{
    var body = new MethodBody(md);
    md.Body = body;
    var il = body.GetILProcessor();
    il.Append(Instruction.Create(value ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0));
    il.Append(Instruction.Create(OpCodes.Ret));
}

static void ReplaceWithString(MethodDefinition md, string value)
{
    var body = new MethodBody(md);
    md.Body = body;
    var il = body.GetILProcessor();
    il.Append(Instruction.Create(OpCodes.Ldstr, value));
    il.Append(Instruction.Create(OpCodes.Ret));
}

static void WidenShortBranches(MethodBody body)
{
    foreach (var ins in body.Instructions)
    {
        ins.OpCode = ins.OpCode.Code switch
        {
            Code.Br_S => OpCodes.Br,
            Code.Brfalse_S => OpCodes.Brfalse,
            Code.Brtrue_S => OpCodes.Brtrue,
            Code.Beq_S => OpCodes.Beq,
            Code.Bge_S => OpCodes.Bge,
            Code.Bgt_S => OpCodes.Bgt,
            Code.Ble_S => OpCodes.Ble,
            Code.Blt_S => OpCodes.Blt,
            Code.Bne_Un_S => OpCodes.Bne_Un,
            Code.Bge_Un_S => OpCodes.Bge_Un,
            Code.Bgt_Un_S => OpCodes.Bgt_Un,
            Code.Ble_Un_S => OpCodes.Ble_Un,
            Code.Blt_Un_S => OpCodes.Blt_Un,
            Code.Leave_S => OpCodes.Leave,
            _ => ins.OpCode,
        };
    }
}

static void InsertBreadcrumbBefore(MethodBody body, Instruction target, MethodDefinition writeLog, string message)
{
    var il = body.GetILProcessor();
    var ldstr = Instruction.Create(OpCodes.Ldstr, message);
    var call = Instruction.Create(OpCodes.Call, writeLog);
    il.InsertBefore(target, ldstr);
    il.InsertAfter(ldstr, call);
    body.MaxStackSize += 2;

    foreach (var ins in body.Instructions)
    {
        if (ReferenceEquals(ins.Operand, target))
            ins.Operand = ldstr;
        else if (ins.Operand is Instruction[] switchTargets)
        {
            for (int i = 0; i < switchTargets.Length; i++)
                if (ReferenceEquals(switchTargets[i], target))
                    switchTargets[i] = ldstr;
        }
    }
    foreach (var eh in body.ExceptionHandlers)
    {
        if (ReferenceEquals(eh.TryStart, target)) eh.TryStart = ldstr;
        if (ReferenceEquals(eh.TryEnd, target)) eh.TryEnd = ldstr;
        if (ReferenceEquals(eh.HandlerStart, target)) eh.HandlerStart = ldstr;
        if (ReferenceEquals(eh.HandlerEnd, target)) eh.HandlerEnd = ldstr;
        if (ReferenceEquals(eh.FilterStart, target)) eh.FilterStart = ldstr;
    }
}
