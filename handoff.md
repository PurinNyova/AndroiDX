# Handoff: SDEZ 1.65 Android re-host (2026-11-30)

The master plan is `..\maimai DX CiRCLE PLUS (SDEZ 1.65)\android-port-plan.md`. Sections 6 and 7 hold the decisions and next actions.
The pipeline commands are in `README.md`. The DLL patch list is in `tools/ILPatcher/README.md`, and the hand-written AMDaemon members are listed in `src/AMDaemonFake/README.md`.

## Hard rules (from the user)
- The game folder `D:\Games\maimai165\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package` is **read-only**. Never run the game, `start.bat`, `inject.exe` or `amdaemon.exe`.
- Only delete or move files inside `android-port\`. Check free space on D: before large copies (about 70 GB was free). Never copy the full 66 GB StreamingAssets.
- License is GPL-3. Never commit game files, game DLLs, keychips or APKs. `.gitignore` already excludes `work/`, `upstream/`, `bin/`, `obj/` and `*.apk`. The repo exists but has **no commit yet**; the user should review first.
- Tooling: uv only (no system Python), pnpm, dotnet 10. No ripgrep; use the built-in grep tool or PowerShell.
- The maintainer has a Linux server with lots of disk (ask for access details). Use it only if a job needs Linux or lots of disk.

## User answers (plan section 6)
- **Target device: Samsung Galaxy Tab S7** (SD 865+, Adreno 650). It runs 32-bit, so **Mono armeabi-v7a is the ship build**. IL2CPP ARM64 is optional.
- No WSL2, so phase P1 (the desktop run via maimai-linux) is skipped.
- **Mods: touch, AquaDX and WorldLink.** That puts a mod loader in scope (Harmony on Mono ARMv7). Fallback: port the needed features as static IL patches.
- **Converter runs on the PC**, which is faster than the tablet; the 3090 can use NVENC.
- **Split screen / monitor layout is handled by an AquaMai setting. Don't spend time on it.** The camera code in `PortInput.LayOut()` (shift to x=-540 plus letterbox) is a stopgap; delete it once AquaMai, or its port, handles the layout. The sensor re-bake after it (re-running `MeshButton.Awake`) is only needed if the camera moves.

## What works
On the MuMu emulator (x86 Mono build, `127.0.0.1:16384`) the game boots PowerOn → Startup → attract screen with zero managed exceptions. It shows FREE PLAY and renders (after the camera tweak, the 1P monitor only).
- **Data:** `tools/retarget_data.py` retargets the main data to the Android target. `tools/inject_gles3_shaders.py` converts DXBC→SPIR-V→GLSL ES 300 for 2,206 of 2,215 subprograms. `tools/retarget_bundles.py` retargets all 13,283 bundles. `tools/push_boot_data.ps1` pushes a StreamingAssets boot subset (most movies and music are skipped).
- **AMDaemon.NET.dll** is replaced by a managed fake (`src/AMDaemonFake`): generated null-object stubs plus hand-written partials, listed in `overrides.txt`. Recent overrides:
  - `NetworkTestInfo.IsCompleted=true`
  - `LanInstall.IsServer=true` (skips the delivery-server search)
  - `Backup.GetRecordStatus=BrokenData` (the game resets records to its defaults every boot)
- **ILPatcher** (`tools/ILPatcher/Program.cs`):
  - redirects the streaming-assets and data paths
  - keeps `mai2.ini` from being wiped (the `IniFile.clear()` call is removed)
  - forces logging on
  - removes opening hours: `dontClose=true`, `MaintenanceTimer.Execute` returns at once, its ctor's `int.MaxValue` sentinels become 1e9
  - **new:** input hooks (below)
- An **armeabi-v7a APK also builds** (`assemble_apk.ps1 -Abi armeabi-v7a`). It has not been run on real hardware yet.

## Input (in progress, this session)
- **How the game reads touch:** with `DummyTouchPanel=1`, `InputManager.UpdateTouchPanel` ORs `MouseTouchPanel.GetPushFlag` into `TpNow[p]`. `MouseTouchPanel` holds `MeshButton` sensor polygons in screen space, baked in `MeshButton.Awake` from `Camera.main`. The sensor enum runs A1=0 … E8=33.
- **How the game reads buttons:** `IO.Jvs/JvsSwitch.Execute` ORs `DebugInput.GetKey(substituteKey)`, a release stub that returns false, with the AMDaemon switch. Substitute keys: buttons 1–8 (1P) = W,E,D,C,X,Z,A,Q; Select_1P has its own key (looked up at runtime).
- **The port's hooks** (`src/PortRuntime/PortInput.cs`):
  - ILPatcher inserts `PortInput.Update()` right before `InputManager.UpdateTouchPanel()` in `Main.GameMain.Update`.
  - It replaces the body of `DebugInput.GetKey` with a call to `PortInput.GetKey`.
- **Mapping:**
  - Each touch is tested with `MouseTouchPanel[0].IsInside(pos, out area)`, and each hit sets bit `area` in `TpNow[0]`.
  - The A1–A8 sensors double as ring buttons 1–8.
  - A touch in the top 23% of the viewport (the sub-monitor) acts as **Select**.
- **Verified in the log:** taps produce `touch=0x1` (A1), and a top tap gives `GetButtonDown(0, Select)=True` for one frame. Coin/login gates are all fine: coinOk=True, loginOff=False, closed=False, reboot=False.
- **Open:** after a Select tap the attract screen had not visibly entered entry/login when last checked. `AdvertiseProcess.OnUpdate` calls `CheckButtonOrAime() → IsGotoEntry()` (which needs `GetButtonDown(p, Select)` or a long press), but only outside state `Release` (6).
  - A screenshot sequence was taken right after a tap, `work/seq.jpg` (1, 3, 6 and 10 s), but **not reviewed yet**. Check it first.
  - If entry still doesn't happen: Select may need to be held for several frames (the one-frame `rising` edge may get eaten), or the state was `Release` at that moment. Try `adb shell input swipe 540 200 540 200 1500` while the title is showing.
- **Bring-up logging to remove before release** (marked `shortcut:`):
  - the `[PortInput] touch=…` trace and the `[PortInput] gate …` block in `PortInput.Update`
  - the `GetKey` A1–A8→button mirror (decide whether to keep it)
  - the forced Unity logging
- PortRuntime now references `Assembly-CSharp` at compile time (a circular reference that Mono resolves). Inside PortRuntime, write `UnityEngine.Debug`, because the game defines its own global `Debug` class.
- Not used yet: Oniimai's `src/native/input_state.h` sub-frame latch (tested). The current hook samples `Input.touches` once per frame, and `Ended` still counts in its last frame. Port the latch if fast taps get dropped on the device.

## Next steps (in order)
1. Review `work/seq.jpg`, get past the attract screen into entry/login, then play a song with touch.
2. **Real device: Tab S7, armeabi-v7a APK.** Push the data with `push_boot_data.ps1`, using the device serial. Check the shaders on Adreno (y-flip, TMP SDF text). The 9 unconverted shaders are `Particles/Standard Unlit` instancing blobs and one MSAA blit.
3. **Audio:** `cri_ware_unity` is a no-op stub. Port maimai-linux's HCA path to AAudio (Oboe).
4. **Video:** CRI Mana is stubbed. Plan: log the USM key at runtime, then batch-transcode on the PC with NVENC to MP4, played back via MediaCodec.
5. **Network:** AquaDX (remove encryption, set the server URL); `NetworkProperty` is still loopback.
6. **Mods:** spike Harmony/MonoMod on Mono ARMv7 for AquaMai and WorldLink. Otherwise port the features as IL patches. The monitor layout is AquaMai's job (see above).
7. Make Backup records persistent; the fake currently resets operator settings every boot.

## Rebuild / test loop (run from `D:\Games\maimai165\android-port`)
```powershell
$pkg="..\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package"
dotnet build src\PortRuntime\PortRuntime.csproj -c Release
dotnet build tools\ILPatcher -c Release
Remove-Item work\patched-managed -Recurse -Force
tools\ILPatcher\bin\Release\net10.0\ILPatcher.exe "$pkg\Sinmai_Data\Managed" work\patched-managed src\PortRuntime\bin\Release\net472\PortRuntime.dll
tools\ILPatcher\bin\Release\net10.0\ILPatcher.exe --verify work\patched-managed
pwsh -File tools\assemble_apk.ps1 -Abi x86 -Out work\apk\maimai-port-x86.apk   # or -Abi armeabi-v7a for the Tab S7
```
- **AMDaemon fake:**
  1. Write a partial in `src/AMDaemonFake/` and add `Namespace.Type::Member` to `overrides.txt`.
  2. Run `ApiSkeletonGen generate`, build, then `--verify`. It must report ZERO DIFFERENCES. Exact commands are in `src/AMDaemonFake/README.md`.
- **Deploy** (adb is `work\android-sdk\platform-tools\adb.exe`): `am force-stop com.maimaiport.sdez` → `install -r` → `logcat -c` → `monkey -p com.maimaiport.sdez -c android.intent.category.LAUNCHER 1`. Boot takes about 150 s on the emulator.
- **Logs:** `logcat -d` loses Unity lines after a while (the ring buffer churns). Capture live instead: `Start-Process adb "-s <serial> logcat -v raw -s Unity" -RedirectStandardOutput work\x.log`.
- **Screenshots:** pull with `screencap`, then shrink with Pillow before viewing (`uv run --with pillow`).
- **Code inspection** (Cecil scripts in `work/q/`):
  - `il.cs -- <dll> <Type> <method>`
  - `callers.cs -- <dll> <substr>...`
  - `type.cs -- <dll> <Type>...`
  - `acc.cs -- <dll> Type::member` (visibility)
  - `amd.cs` (AMDaemon refs per type)
- **Device game root:** `/sdcard/Android/data/com.maimaiport.sdez/files/game`. It holds `mai2.ini` (`Target=0`, `DummyTouchPanel=1`), `options/`, `Sinmai_Data/StreamingAssets` and `Errorlog/` (crash dumps).

## Caveats
- Everything so far was tested only on the x86 emulator. ARM Mono, Adreno drivers and real touch latency are untested.
- The Unity 2018.4 `.so` files are 4 KB-page aligned. That's fine on the Tab S7, but it is a long-term risk (plan section 5, 1a).
- If the game throws, it quits via `Application.Quit()`. An NRE inside `OnApplicationQuit` is only a symptom; find the first exception.
- `inject_gles3_shaders.py` edits `work/apk-data/Data` in place and refuses to run twice. Re-run `retarget_data.py` first.
- Opening-hours and maintenance timers are patched out. Revisit this if the game ever needs real server maintenance windows (AquaDX).
- `Unable to read header from archive file:` and `Unable to find kernel32/libc` show up in the log and seem harmless. Not investigated.
