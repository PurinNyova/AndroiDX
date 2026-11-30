#:package Mono.Cecil@0.11.6
// Neuters AquaMai.AquaMai::SetConsoleOutputCP (kernel32 P/Invoke) in the STAGED copy
// deployed to the device: on Android the DllImport throws DllNotFoundException and it is
// the first statement of OnInitializeMelon, which would abort the whole mod boot.
// Usage: dotnet run tools/patch_aquamai.cs -- <staged AquaMai.dll>
using Mono.Cecil;
using Mono.Cecil.Cil;

var path = args[0];
using var m = ModuleDefinition.ReadModule(path, new ReaderParameters { InMemory = true });
var type = m.GetType("AquaMai.AquaMai") ?? throw new InvalidOperationException("AquaMai.AquaMai not found");
var md = type.Methods.SingleOrDefault(x => x.Name == "SetConsoleOutputCP")
    ?? throw new InvalidOperationException("AquaMai.AquaMai::SetConsoleOutputCP not found");
// A DllImport has no IL body; strip the P/Invoke flag/attribute and give it one.
md.Attributes = (MethodAttributes)((int)md.Attributes & ~0x2000); // PinvokeImpl
md.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
var import = md.CustomAttributes.FirstOrDefault(c => c.AttributeType.Name == "DllImportAttribute");
if (import != null) md.CustomAttributes.Remove(import);
md.Body = new MethodBody(md);
var il = md.Body.GetILProcessor();
il.Append(Instruction.Create(OpCodes.Ldc_I4_0));
il.Append(Instruction.Create(OpCodes.Ret));
m.Write(path);
Console.WriteLine("patched: SetConsoleOutputCP returns false (Android): " + path);
