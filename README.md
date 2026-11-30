# AndroiDX

> [!WARNING]
> **This project uses AI in its development.** If you are against AI-assisted development, please leave this page.

> [!CAUTION]
> **Disclaimer.** This is an unofficial, non-commercial interoperability project. It is not affiliated with,
> endorsed by, or sponsored by the game's developer or publisher. All trademarks and game content belong to
> their respective owners. This repository contains **no** game files, binaries, keys or assets, and none will
> be provided. You need your own legally obtained copy, and you are responsible for following the laws and
> licence terms that apply to you. The software is provided "as is", without warranty of any kind (see
> `LICENSE`). Rights holders with concerns can open an issue, and the content will be reviewed and taken down
> if appropriate.

This project runs a Unity arcade game's original managed DLLs and **your own** game data on the stock Unity
2018.4.7f1 Android player. It contains no game files, and it does not recompile or decompile the game.
License: GPL-3.0. See `THIRD_PARTY_NOTICES.md` for the code taken from upstream projects (LGPL-2.1 and GPL-3).

## Playability tracker

✅ works · 🟡 partial / untested · ❌ not working · ⏳ not started. Details in `handoff.md`.

| Area | x86 (MuMu emulator) | armeabi-v7a (Galaxy Tab S7) | Notes |
|---|---|---|---|
| Boot to attract screen | ✅ | 🟡 | ARM APK builds; not run on hardware yet |
| Touch panel + ring buttons | ✅ | 🟡 | rim touches drive buttons 1–8; top of screen = Select |
| Guest login → mode select | ✅ | 🟡 | |
| Music select → play a song | 🟡 | 🟡 | not play-tested end to end |
| Audio (BGM / SE) | ✅ | 🟡 | AAudio sink; sync during play not checked |
| Video (movies / backgrounds) | ❌ | ❌ | CRI Mana stubbed; transcode-to-MP4 plan |
| Mods (MelonLoader + AquaMai) | ✅ | 🟡 | boots and applies; full play test with mods on pending |
| Network (AquaDX / WorldLink) | ⏳ | ⏳ | |
| Saved records (backup) | ⏳ | ⏳ | |
| IL2CPP ARM64 build | ⏳ | ⏳ | optional |

## Pipeline (run from this directory; the game folder is only ever read)

```powershell
$pkg = "<path to your game>\Package"
$managed = "$pkg\<Game>_Data\Managed"
uv run -q --with UnityPy python tools\retarget_data.py $pkg work\apk-data\Data          # main data -> Android target
uv run -q --with UnityPy --with lz4 python tools\inject_gles3_shaders.py work\apk-data\Data  # DXBC -> GLES3 shaders
uv run -q --with UnityPy --with lz4 python tools\retarget_bundles.py ...                # AssetBundles (see --help)
dotnet build src\PortRuntime\PortRuntime.csproj -c Release
dotnet build src\AMDaemonFake\AMDaemonFake.csproj -c Release                            # see its README
dotnet build tools\ILPatcher -c Release
tools\ILPatcher\bin\Release\net10.0\ILPatcher.exe $managed work\patched-managed src\PortRuntime\bin\Release\net472\PortRuntime.dll
tools\ILPatcher\bin\Release\net10.0\ILPatcher.exe --verify work\patched-managed
pwsh -File tools\build_native.ps1                                                       # shim .so files
pwsh -File tools\assemble_apk.ps1 -Abi x86 -Out work\apk\port-x86.apk                   # aapt2/d8/zipalign/apksigner
pwsh -File tools\push_boot_data.ps1                                                     # StreamingAssets subset -> device
```

The game root on the device is the app's external files folder, `Android/data/<package>/files/game`. It holds
the game's ini file, `options/`, `<Game>_Data/StreamingAssets`, and `Errorlog/`.

## Layout

| Path | What |
|---|---|
| `src/AMDaemonFake` | managed replacement for `AMDaemon.NET.dll` (generated stubs + hand-written partials) |
| `src/PortRuntime` | path redirect, config and input hooks called by the IL patches |
| `src/native` | cake / user32 / PreLoad shims and Oniimai's `input_state.h` (with tests) |
| `tools/ILPatcher` | static Mono.Cecil patches (see its README) |
| `tools/ApiSkeletonGen` | AMDaemon stub generator and API verifier |
| `tools/*.py` | data, bundle and shader retargeting |
| `docs/` | P/Invoke diff and shader spike notes |

Never commit `work/` (it holds derived game data), game DLLs, keychips, or APKs.
