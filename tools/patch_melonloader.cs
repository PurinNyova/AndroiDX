#:package Mono.Cecil@0.11.6
// Gives managed stub bodies to every [MethodImpl(InternalCall)] method in the STAGED
// MelonLoader.dll. On PC these internal calls are registered by MelonLoader's Rust native
// host (Bootstrap); on Android nothing registers them, and the mod registration path
// blocks the main thread silently when it reaches one. Stub bodies return type defaults.
// Usage: dotnet run tools/patch_melonloader.cs -- <staged MelonLoader.dll>
using Mono.Cecil;
using Mono.Cecil.Cil;

var path = args[0];
using var m = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true });
var zero = m.ImportReference(typeof(IntPtr).GetField("Zero"));
int patched = 0, skipped = 0;

foreach (var t in m.GetTypes())
foreach (var md in t.Methods)
{
    if ((md.ImplAttributes & MethodImplAttributes.InternalCall) == 0) continue;
    if (md.ReturnType.FullName == "System.Void")
    {
        // no value to push
    }
    else if (md.ReturnType.FullName == "System.Boolean" || md.ReturnType.FullName == "System.Int32" ||
             md.ReturnType.FullName == "System.UInt32")
    {
        // zero is fine: IsGame32Bit only affects log text, InstallHooks is unused (PortMods has its own AssemblyResolve)
    }
    else if (md.ReturnType.FullName == "System.IntPtr" || md.ReturnType.FullName == "System.UIntPtr")
    {
        // IntPtr.Zero: a null handle, callers treat it as "not found"
    }
    else if (!md.ReturnType.IsValueType)
    {
        // reference types: null
    }
    else
    {
        Console.WriteLine("SKIP unhandled icall return " + md.ReturnType.FullName + ": " + t.FullName + "::" + md.Name);
        skipped++;
        continue;
    }

    md.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
    var body = new MethodBody(md);
    md.Body = body;
    var il = body.GetILProcessor();
    if (md.ReturnType.FullName == "System.Void")
    {
        // nothing
    }
    else if (md.ReturnType.FullName == "System.IntPtr" || md.ReturnType.FullName == "System.UIntPtr")
    {
        il.Append(Instruction.Create(OpCodes.Ldsfld, zero));
    }
    else if (!md.ReturnType.IsValueType)
    {
        il.Append(Instruction.Create(OpCodes.Ldnull));
    }
    else
    {
        il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
    }
    il.Append(Instruction.Create(OpCodes.Ret));
    Console.WriteLine("stubbed icall: " + t.FullName + "::" + md.Name + " -> " + md.ReturnType.Name);
    patched++;
}

if (patched == 0) throw new InvalidOperationException("no internal calls found - wrong file?");

// MelonConsole writes to a native console (System.Console fallback outside Windows). On
// Android that stdout pipe never gets drained and a write blocks the main thread; the
// Windows repro shows the same path NREs when the writers are null. The port logs through
// MelonLoader/Latest.log (MelonLogger.WriteLogToFile), so no-op the console writers.
var consoleType = m.GetType("MelonLoader.Utils.MelonConsole")
    ?? throw new InvalidOperationException("MelonLoader.Utils.MelonConsole not found");
int silenced = 0;
foreach (var md in consoleType.Methods)
{
    if (md.Name != "WriteLine" && md.Name != "Write" && md.Name != "Flush") continue;
    md.Body = new MethodBody(md);
    md.Body.GetILProcessor().Append(Instruction.Create(OpCodes.Ret));
    silenced++;
}
Console.WriteLine($"silenced {silenced} MelonConsole write methods");

m.Write(path);
Console.WriteLine($"patched {patched} icalls ({skipped} skipped): " + path);
