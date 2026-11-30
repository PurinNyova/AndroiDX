#:package Mono.Cecil@0.11.6
// IL2CPP-only BCL patch: Unity's AOT-profile System.dll implements System.IO.Ports.SerialPort
// with NotSupportedException stubs (Mono implements it, which is why the Mono build boots).
// The game talks to the touch panel and the I/O board over serial; on Android there is no such
// hardware, and the port supplies touch input itself. Give every SerialPort member a harmless
// "no hardware" body instead: GetPortNames() = empty, IsOpen = false, Read = 0, the rest no-ops.
// With an empty port list NewTouchPanel.Start() takes its own "panel not connected" path and
// never opens a port, exactly as on the working Mono build.
// Usage: dotnet run tools/patch_serialport.cs -- <staged System.dll>
using Mono.Cecil;
using Mono.Cecil.Cil;

var path = args.Single(a => !a.StartsWith("--"));
// resolve references (Mono.Security etc.) from the staged folder, needed when writing constants back
var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
var rp = new ReaderParameters { AssemblyResolver = resolver };
var module = ModuleDefinition.ReadModule(path, new ReaderParameters { ReadWrite = true, InMemory = true, AssemblyResolver = resolver });
var type = module.GetType("System.IO.Ports.SerialPort") ?? throw new Exception("SerialPort not found");
int patched = 0;
foreach (var m in type.Methods)
{
    if (m.IsAbstract || m.IsPInvokeImpl) continue;
    var body = new MethodBody(m);
    var il = body.GetILProcessor();
    if (m.IsConstructor)
    {
        // keep the Component base call, drop the serial setup
        var baseCtor = m.DeclaringType.BaseType.Resolve().Methods.First(x => x.IsConstructor && !x.IsStatic && x.Parameters.Count == 0);
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Call, module.ImportReference(baseCtor)));
    }
    else if (m.ReturnType.FullName == "System.String[]")
    {
        il.Append(il.Create(OpCodes.Ldc_I4_0));
        il.Append(il.Create(OpCodes.Newarr, module.TypeSystem.String));
    }
    else if (m.ReturnType.FullName == "System.Boolean" || m.ReturnType.FullName == "System.Int32")
    {
        il.Append(il.Create(OpCodes.Ldc_I4_0));
    }
    else if (m.ReturnType.FullName != "System.Void")
    {
        if (m.ReturnType.IsValueType)
        {
            // enums and structs: return default(T)
            var tmp = new VariableDefinition(m.ReturnType);
            body.Variables.Add(tmp);
            il.Append(il.Create(OpCodes.Ldloca_S, tmp));
            il.Append(il.Create(OpCodes.Initobj, m.ReturnType));
            il.Append(il.Create(OpCodes.Ldloc_S, tmp));
        }
        else
        {
            il.Append(il.Create(OpCodes.Ldnull));
        }
    }
    il.Append(il.Create(OpCodes.Ret));
    m.Body = body;
    patched++;
}
module.Write(path);
Console.WriteLine($"SerialPort: {patched} methods given no-hardware bodies in {path}");

// self-check: no NotSupportedException left, GetPortNames returns an empty array
var check = ModuleDefinition.ReadModule(path, rp).GetType("System.IO.Ports.SerialPort");
foreach (var m in check.Methods.Where(x => x.HasBody))
    if (m.Body.Instructions.Any(i => i.Operand is MethodReference mr && mr.DeclaringType.FullName == "System.NotSupportedException"))
        throw new Exception("still throws NotSupportedException: " + m.FullName);
var getPorts = check.Methods.Single(m => m.Name == "GetPortNames");
if (!getPorts.Body.Instructions.Any(i => i.OpCode == OpCodes.Newarr)) throw new Exception("GetPortNames not patched");
Console.WriteLine("SerialPort patch verified");
