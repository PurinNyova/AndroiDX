# AMDaemonFake

A drop-in managed replacement for the game's `AMDaemon.NET.dll` (SDEZ 1.65, assembly version 1.0.0.0).
It exposes the original public API so the game's IL binds unchanged, but every body is a pure managed
default. There is no P/Invoke, no `amdaemon_api`, and no native code.

- Target: `net472` (Unity 2018.4 Mono), `LangVersion` 7.3, unsigned, deterministic.
- Output assembly: `AMDaemon.NET.dll`, version/file version 1.0.0.0.
- Generated sources live only in `Generated/`; hand-written files live beside them and are never touched.

## Layout

```
src/AMDaemonFake/
  AMDaemonFake.csproj        build (AssemblyName = AMDaemon.NET)
  Trace.cs                   hand-written no-op hook: AMDaemonFake.Trace.Call("Type.Member")
  overrides.txt              members to skip so a handwritten partial can define them
  Generated/
    AMDaemon.cs
    AMDaemon.Abaas.cs
    AMDaemon.Allnet.cs
tools/ApiSkeletonGen/        generator + comparer (System.Reflection.MetadataLoadContext)
```

Every generated member calls `AMDaemonFake.Trace.Call("Namespace.Type.Member")` once. `Trace.Call` is
empty by default; fill it in later to log what the game actually calls. Generated classes, structs and
interfaces are `partial`, so hand-written files can add members. Enums and delegates cannot be partial.

## Regenerate

From `D:\Games\maimai165\android-port` (adjust the game path if needed):

```powershell
dotnet run -c Release --project tools\ApiSkeletonGen -- generate `
  "D:\Games\maimai165\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package\Sinmai_Data\Managed\AMDaemon.NET.dll" `
  "src\AMDaemonFake\Generated" `
  "src\AMDaemonFake\overrides.txt"
```

The generator deletes and rewrites only `src\AMDaemonFake\Generated\*.cs`. It reads public metadata
only (type/member names, signatures, enum values, constant values, `Flags`, `StructLayout`); method
bodies and IL are never read.

## Build

```powershell
dotnet build src\AMDaemonFake\AMDaemonFake.csproj -c Release
```

Result: 0 warnings, 0 errors. Assembly has 0 `ImplMap` (P/Invoke) rows and 0 `ModuleRef` rows, and
references only `mscorlib`.

## Verify

```powershell
dotnet run -c Release --project tools\ApiSkeletonGen -- --verify `
  "D:\Games\maimai165\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package\Sinmai_Data\Managed\AMDaemon.NET.dll" `
  "src\AMDaemonFake\bin\Release\net472\AMDaemon.NET.dll" `
  "D:\Games\maimai165\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package\Sinmai_Data\Managed\Assembly-CSharp.dll"
```

Current result:

| Check | Result |
|---|---|
| Original public types / fake public types | 148 / 149 (the original's internal `AMDaemon.Api` container is emitted public because it holds public nested delegates) |
| Missing types | 0 |
| Type differences (kind, arity, base, interfaces, enum values/Flags) | 0 |
| Missing/signature-different public+protected members | 0 |
| `Assembly-CSharp` TypeRefs into AMDaemon.NET | 75 / 75 resolved |
| `Assembly-CSharp` MemberRefs into AMDaemon.NET | 229 / 229 resolved |
| **Total** | **ZERO DIFFERENCES** |

Reference matching decodes the MemberRef signature blobs (`System.Reflection.Metadata`) and compares
them to the fake's signatures; it does not rely on names alone.

## Note on hidden types

The original needs no internal type in any public signature; the only internal container reached by
public nesting is `AMDaemon.Api` (which holds the public `InAction`/`InFunc`/`RefAction`/`RefFunc`
delegates and `BackupRecord`). The generator emits every `public`/`nested public` type and promotes
such internal containers to `public` so nesting compiles. Private compiler-generated types
(`<>c`, closure classes) are skipped.

## Hand-written behaviour

Generated bodies return `AMDaemonFake.Defaults.Of<T>()` (null-object defaults). `Trace.Call` logs
`[AMDaemonFake] first call: X` once per member through `UnityEngine.Debug.Log`, which shows the next member
the boot needs. Members that need real values are hand-written partials beside `Generated/`, each listed in
`overrides.txt`:

| File | Member(s) | Value | Why |
|---|---|---|---|
| `Core.cs` | `Core.IsReady` | `true` | `GameMainObject.Update` waits on it |
| `AppImage.cs` | `AppImage.OptionMountRootPath` | `<cwd>/options` | option (OPT) data root |
| `LazyCollection.cs` | ``LazyCollection`1::*`` | read-only list | the defaults return empty collections |
| `Credit.cs` | `Credit.Players`, `CreditUnit::*` | 2 free-play units | no coin hardware |
| `NetworkProperty.cs` | `NetworkProperty::*` | loopback | shortcut, until a server is configured |
| `NetworkTestInfo.cs` | `NetworkTestInfo.IsCompleted` | `true` | PowerOn network test |
| `LanInstall.cs` | `LanInstall.IsServer` | `true` | skips the Startup delivery-server search |
| `Backup.cs` | `Backup.GetRecordStatus` | `BrokenData` | game resets records to its defaults each boot (shortcut: nothing persists) |

To add one: write the partial, add `Namespace.Type::Member` to `overrides.txt`, regenerate, build, verify.
`--verify` passes as long as the partial keeps the original signature.
