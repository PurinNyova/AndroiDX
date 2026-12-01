# Contributing

Thanks for the interest. This is a small, legality-sensitive project, so read the ground rules before anything else — a PR that breaks them can't be merged no matter how good the code is.

## Ground rules

- **No game content, ever.** Don't commit game files, game DLLs, dumps, keys, keychips, APKs or anything derived from them. `work/`, `upstream/`, `*.apk` are gitignored for a reason; keep it that way. Everyone builds against their own legally obtained copy.
- **GPL-3.0-only.** By contributing you agree your work is licensed under it. If you adapt code from elsewhere, add it to `THIRD_PARTY_NOTICES.md` (source, commit, license, what changed). GPL-compatible licenses only.
- **The game's folder is read-only.** Nothing in the build may write to your game install, and no script or tool should run anything from it.
- **`README.md` stays game-name-free** and keeps its two banners (AI-use notice and disclaimer). Other docs may name the game.

## Getting a build

Follow "Manual setup" (or "Install with an agent") in `README.md` first. You need Windows 10/11, .NET SDK 10, uv, CMake, a JDK 17+, 7-Zip and your own game install. Everything downloads and builds into `work\` (gitignored, ~10 GB).

Heads up on what's buildable without a game dump:
- **Needs your own game DLLs:** the PortRuntime build, `ILPatcher` patch + verify, and the AMDaemon fake checks (they reference the real managed assemblies).
- **Doesn't need them:** the Java launcher, the native shims (`tools\build_native.ps1`), the Python retargeting tools, and the PortRuntime host tests.

If you don't own the game, you can still work in those areas; a maintainer will run the DLL-dependent checks against the real assemblies before merging.

## The checks your PR must pass

Run these from the repo root and make sure they pass before you push:

```powershell
# Managed side (needs your game DLLs)
dotnet build src\PortRuntime\PortRuntime.csproj -c Release "-p:GameManagedDir=<your Package>\<Game>_Data\Managed"
tools\ILPatcher\bin\Release\net10.0\ILPatcher.exe <managed> work\patched-managed src\PortRuntime\bin\Release\net472\PortRuntime.dll
tools\ILPatcher\bin\Release\net10.0\ILPatcher.exe --verify work\patched-managed   # must print "OK: ... patches verified"

# Host tests (no game needed)
dotnet run --project tests\PortRuntime -c Release

# Native bridge self-check
cmd /c "\"C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat\" >nul && cl /nologo /W3 /std:c11 /experimental:c11atomics src\native\tests\dxroid_bridge_test.c /Fe:work\dxroid_bridge_test.exe /Fo:work\ && work\dxroid_bridge_test.exe"
```

Also, if you touched the AMDaemon fake: `ApiSkeletonGen --verify` must report zero differences (see `src/AMDaemonFake/README.md`). If you touched anything the game runs, boot it on an emulator (MuMu, x86) or a device and check `logcat -s Unity CriAudio CriVideo` comes up clean.

If a verify step fails, stop and say so — don't work around it.

## How to send it

- **Draft PRs first**, marked ready once the checks pass. One area per PR (a CRI shim change and a menu change don't belong together).
- Master only changes through PRs, and merges use **merge commits** so authorship is kept.
- Outside PRs get a code review before merge: no network, process-spawn or file-deletion code the user didn't ask for; a maintainer builds against the real DLLs and runs an emulator test.
- Human hardware testing (Tab S7) is manual. Don't be surprised if the maintainer asks you to describe what you tested and where.

## Reporting issues

Open an issue with: what you did, what you expected, what happened, your device or emulator, the ABI/backend (Mono x86/ARMv7, IL2CPP ARM64), and the relevant `logcat` excerpt (tags `Unity`, `CriAudio`, `CriVideo`, `CriWare`). Crash reports also land in `Errorlog/` inside your data folder. Never attach game files to an issue.
