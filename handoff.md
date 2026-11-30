# Handoff: SDEZ 1.65 Android re-host (2026-11-30, after PR #2)

The master plan is `..\maimai DX CiRCLE PLUS (SDEZ 1.65)\android-port-plan.md`. Sections 6 and 7 hold the decisions and next actions.
The pipeline commands are in `README.md`. The DLL patch list is in `tools/ILPatcher/README.md`, and the hand-written AMDaemon members are listed in `src/AMDaemonFake/README.md`.

## Hard rules (from the user)
- The game folder `D:\Games\maimai165\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package` is **read-only**. Never run the game, `start.bat`, `inject.exe` or `amdaemon.exe`.
- Only delete or move files inside `android-port\`. Check free space on D: before large copies (about 70 GB was free). Never copy the full 66 GB StreamingAssets.
- License is GPL-3. Never commit game files, game DLLs, keychips or APKs. `.gitignore` already excludes `work/`, `upstream/`, `bin/`, `obj/`, `__pycache__/` and `*.apk`.
- **Repo:** public at https://github.com/PurinNyova/AndroiDX (default branch `master`). Keep `README.md` free of the game's name, and keep its two banners (AI use, disclaimer). Outside PRs are welcome: review the diff (no network, process or file-delete code), build against the **real** game DLLs (contributors only have mocks), run `ILPatcher --verify` and an emulator test before merging. Use merge commits so authorship is kept.
- Tooling: uv only (no system Python), pnpm, dotnet 10. No ripgrep; use the built-in grep tool or PowerShell.
- The maintainer has a Linux server with lots of disk (ask for access details). Use it only if a job needs Linux or lots of disk.

## User answers (plan section 6)
- **Target device: Samsung Galaxy Tab S7** (SD 865+, Adreno 650). It runs 32-bit, so **Mono armeabi-v7a is the ship build**. IL2CPP ARM64 is optional.
- No WSL2, so phase P1 (the desktop run via maimai-linux) is skipped.
- **Mods: touch, AquaDX and WorldLink.** That puts a mod loader in scope (Harmony on Mono ARMv7). Fallback: port the needed features as static IL patches.
- **Converter runs on the PC**, which is faster than the tablet; the 3090 can use NVENC.
- **Split screen / monitor layout is handled by an AquaMai setting. Don't spend time on it.** The camera code in `PortInput.EnsureLayout()` (shift to x=-540 plus letterbox) is a stopgap; turn it off with `StopgapLayout=0` (or delete it) once AquaMai, or its port, handles the layout.
- **Touch → buttons is also an AquaMai setting** (`[GameSystem.TouchToButtonInput]` in the PC install's `AquaMai.toml`). AquaMai can't load until the mod loader exists, so `MirrorRingButtons=1` does that job for now; set it to `0` once AquaMai runs. The sensor re-bake after it (re-running `MeshButton.Awake`) is only needed if the camera moves.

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

## Input (works on the emulator; PR #2 by Fathi-Farhan, merged)
- **How the game reads touch:** with `DummyTouchPanel=1`, `InputManager.UpdateTouchPanel` ORs `MouseTouchPanel.GetPushFlag` into `TpNow[p]`. `MouseTouchPanel` holds `MeshButton` sensor polygons in screen space, baked in `MeshButton.Awake` from `Camera.main`. The sensor enum runs A1=0 … E8=33.
- **How the game reads buttons:** `IO.Jvs/JvsSwitch.Execute` ORs `DebugInput.GetKey(substituteKey)`, a release stub that returns false, with the AMDaemon switch. Substitute keys: buttons 1–8 (1P) = W,E,D,C,X,Z,A,Q; Select_1P has its own key (looked up at runtime).
- **The port's hooks** (`src/PortRuntime/PortInput.cs`):
  - ILPatcher inserts `PortInput.Update()` right before `InputManager.UpdateTouchPanel()` in `Main.GameMain.Update`.
  - It replaces the body of `DebugInput.GetKey` with a call to `PortInput.GetKey`.
- **Mapping & latch** (`src/PortRuntime/PortInput.cs`, `PortInputState.cs`, `PortConfig.cs`):
  - Each touch is tested with `MouseTouchPanel[0].IsInside(pos, out area)`, and each hit sets bit `area` in `TpNow[0]`.
  - `TouchFrameTracker` tracks active touches per `fingerId` (zero allocations per frame): sub-frame taps that only appear as `Ended` (or slide onto a new sensor and end) are preserved for 1 frame, while multi-frame holds release immediately on their `Ended` frame so rapid repeated taps do not merge.
  - The A1–A8 sensors double as ring buttons 1–8 when `MirrorRingButtons=1` (default; configurable in `port.ini`).
  - A touch in the top 23% of the viewport (`SelectViewportY=0.77`) acts as **Select**. `SelectPulse` holds quick taps for at least `SelectHoldFrames` (default `4` frames) so single-frame rising edges are less likely to be dropped during state transitions, while longer holds release immediately on lift.
  - Oniimai's `src/native/input_state.h` sub-frame latch is now ported to managed C# (`PortInputState`) and wired into `PortInput.SubmitExternal(...)` (thread-safe) for future native `MotionEvent` / USB controller bridges, with standalone host tests in `tests/PortRuntime/`.
  - `EnsureLayout()` guards `Camera.main == null` and automatically re-bakes `MeshButton.Awake` if `Screen.width`/`Screen.height` or `Camera.main` changes (e.g. immersive mode / system bar toggle); disable via `StopgapLayout=0` once AquaMai handles layout.
- **Verified on the emulator after the merge:** manual taps hit the right sensors (A3, A4, B1, B2, D3) and A-sensors mirror to buttons. A single `adb shell input tap 540 200` gives `GetButtonDown(0, Select)=True` and **reaches the entry screen** (PUSH / guest-play, 37 s timer). No exceptions, empty `Errorlog`. Screens: `work/pr2seq.jpg` (3, 6, 9, 12 s after the tap).
- **Open bug (user-confirmed on the emulator), root cause mostly found — the entry timer fast-drop is input, not AMDaemon:**
  - The earlier `AMDaemon.Aime.IsDBAlive` guess was wrong. The timer is being skipped by button input.
  - Skip paths in the game IL: `WaitPartner.StateUpdate` → `GetButtonDown(monitor, buttonSetting)` → `EntryProcess.DecrementTimerSecond(30)` (30 s off per press); `Process.EntryProcess::IsFastSkip` → `Manager.ProcessManager::IsFastSkip(int, bool)` → `TimerController._isFastSkip` → `_timerAcceleration = 50` (50× speed below 10 s); `_isLongSkip` subtracts 30 s. `GameManager.UpdateGameTimer`'s F4 path (key 285) is Freedom-mode only and `PortInput.GetKey` never returns the F-keys, so debug keys are ruled out.
  - **Entry-screen buttons are driven by physical `ButtonSetting`, not touch areas.** `EntryMonitor.CreateCommonButton(ButtonType)` → `ButtonManager.CreateButton` instantiates the `CMN_DecideButton` prefab and `EntryButton.Initialize(container.ButtonSetting, sprite, led, cue)`; `ButtonType`: AccessCode=0 Freedom=1 **GuestPlay=2** Yes=3 No=4 Agree=5 Disagree=6 Skip=7 TimeSkip=8 Cancel=9 Return=10 Entry=11. `EntryButton.StateUpdate` sets `IsPressed` via `GetButtonLongPush(...)`, so **held touches mirrored to ring buttons count as long-presses** on whatever ButtonSetting the visible buttons use. That explains both the timer dropping 90→0 "as if a button were held" (user's rim touches are mirrored to held buttons 1–8) and why plain taps can't reach the guest-mode button (it listens on a ButtonSetting, and needs a long push).
  - **Not yet decoded:** which `ButtonSetting` value each `ButtonType` container uses (the map is built in `ButtonManager.Initialize` from `_layouts`/`_containers`; script `work/q/btn.cs`/`bm.cs` prints the constants — finish reading it to name the physical button for GuestPlay and for WaitPartner's skip). 
  - **Confirm test:** `MirrorRingButtons=0` in `port.ini` (push via adb to the device game root) should stop the fast timer. Likely fixes: mirror only tap rising-edges (not holds) into `GetKey`, and/or expose the entry buttons' ButtonSetting mapping so the correct rim zone can be held for GuestPlay; the real fix is AquaMai's `TouchToButtonInput` once the mod loader exists.
  - Live human-test log with A3/A4 + D/B/E hits and no Select: `work/human1.log`.
- The emulator's game root still has `port.ini` with `InputTrace=1` (bring-up logs on). Delete it for quiet runs.
- **Bring-up switches (now configurable instead of hardcoded):**
  - `[PortInput] touch=…`, `[PortInput] gate …`, and layout logs are **off by default**; enable via `InputTrace=1` in `<game root>/port.ini` (or `MAIMAI_PORT_INPUT_TRACE=1`).
  - `MirrorRingButtons` (default `1`), `SelectHoldFrames` (default `4`), `SelectViewportY` (default `0.77`), and `StopgapLayout` (default `1`) are configurable in `port.ini` or via `MAIMAI_PORT_*` env vars.
  - Forced Unity logging in `ILPatcher` can be disabled for release builds with `--no-force-log`; `ILPatcher --verify` now also verifies `IniFile.clear()` removal, `AfterConfig`, `MaintenanceTimer`, and `PortInput.Update`/`GetKey`.
- PortRuntime references `Assembly-CSharp`, `UnityEngine.CoreModule`, `UnityEngine.UI` and `UnityEngine` (the facade, needed for the `MonoBehaviour` base) at compile time. The `Assembly-CSharp` reference is circular, which Mono resolves. Inside PortRuntime, write `UnityEngine.Debug`, because the game defines its own global `Debug` class.
- Host tests: `dotnet run --project tests\PortRuntime -c Release` (255 checks: latch parity with `input_state.h`, tracker, Select pulse, config).

## Next steps (in order)
1. Entry screen (see the open bug above): decode the `ButtonType → ButtonSetting` map in `ButtonManager.Initialize` (`work/q/bm.cs`), so the user knows which rim zone (mirrored button) to **hold** for GuestPlay and which stray touch is killing the timer. Confirm with `MirrorRingButtons=0`, then fix `PortInput` mirroring (tap edges only). Then get through guest login and music select, and play a song with touch.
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
