# DXRoid

> [!WARNING]
> **Heads up: this project uses AI tools during development.** If that bothers you, this isn't the repo for you.

> [!CAUTION]
> **Disclaimer.** Unofficial, non-commercial interoperability project. Not affiliated with, endorsed by, or sponsored by the game's developer or publisher. All trademarks and game content belong to their respective owners. There are **no** game files, binaries, keys or assets here, and nobody's going to hand them to you either. You need your own legally obtained copy, and it's on you to follow whatever laws and licence terms apply. Software is provided "as is", no warranty (see `LICENSE`). If you're a rights holder with concerns, open an issue and we'll review and take things down if needed.

This gets the original managed DLLs of a Unity arcade game running against **your own** game data on a stock Unity 2018.4.7f1 Android player. Nothing game-related ships with it, and nothing gets decompiled or recompiled. Licence is GPL-3.0; `THIRD_PARTY_NOTICES.md` lists code borrowed from upstream projects (LGPL-2.1 and GPL-3).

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

On the device, the game root is the app's external files folder, `Android/data/<package>/files/game`. That's where the ini file, `options/`, `<Game>_Data/StreamingAssets` and `Errorlog/` live.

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

Don't commit anything from `work/` (it holds derived game data), game DLLs, keychips, or APKs.
