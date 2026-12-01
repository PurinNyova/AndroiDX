# Touch handoff: event-driven touch with finger radius

Branch `feat/touch-events` (from `master` at `865dc8e`). Goal: make taps and slides reliable by sampling touch from Android events instead of once per Unity frame, and give each finger a size like a real fingertip. The user approved this design. Ship it as a **draft PR** to `master`.

Read `handoff.md` first for the repo rules. The short version:
- `..\maimai DX CiRCLE PLUS (SDEZ 1.65)\Package` is read-only. Never run the game exe, `start.bat`, `inject.exe` or `amdaemon.exe` on the PC.
- Never commit game files, game DLLs, keychips or APKs. The README must not name the game.
- Ask before installing on the tablet (Tab S7). The emulator (MuMu, x86 Mono) is fine to use.
- Use pnpm/uv only. adb is at `work\android-sdk\platform-tools\adb.exe` (not on PATH).

## Dependency: PR #13

The Java hook and the native bridge live in **draft PR #13** (`feat/overlay-menu`): `dxroid.GameActivity`, `dxroid.Bridge` (JNI), `libdxroid.so` (`src/native/shims/dxroid_bridge.c`) and `PortRuntime.PortOverlay` (P/Invoke). `master` doesn't have them yet. Either rebase this branch onto `feat/overlay-menu` (simplest), or wait for #13 to merge. Say which one you chose in the PR body.

## How touch works today (`src/PortRuntime/PortInput.cs`)

- An IL patch calls `PortInput.Update()` at the start of `GameMain.Update`, before `InputManager.UpdateTouchPanel()`.
- `Sample()` reads Unity `Input.touches` **once per frame**, one point per finger. It hit-tests that point with `MouseTouchPanel.IsInside` (the game's `MeshButton` polygons, already in screen pixels), and `TouchFrameTracker` turns the results into a 34-bit mask (A1 = bit 0 .. E8 = bit 33). That mask is ORed into `InputManager.TpNow[0]`.
- With `MirrorRingButtons=1`, A1..A8 also press ring buttons 1..8 through the patched `DebugInput.GetKey`. Select is a touch above `SelectViewportY` (top of the screen).
- `SubmitExternal` / `PortInputState` already provide a thread-safe latch for sub-frame external input, but nothing calls them yet.

What the game does with the mask (from IL, `Manager.InputManager.UpdateTouchPanel`, dummy-panel mode):
- `TpNow[0] |= MouseTouchPanel.GetPushFlag` (mouse, unused here), then `GameInputLog.Execute(0, TpNow[0], true)`. That shifts a 3-frame history (`_tpData[p,0..2]` = now/last/old).
- `KillOnOffOn`: if a sensor goes on, off, on across three frames, the game clears the last "on". So a release that lasts exactly one frame gets eaten. This is the game's own behavior; don't fight it.
- `TriggerOn` = not last and now (tap judgement). `StateOn` = now (holds and slides). `TouchPanelSlideAssist.Execute` reads `StateOn` every frame.
- `SetNewTouchPanel` then zeroes `TpNow`, so we must OR the mask in every frame.

## Why it feels unreliable

1. **One point per finger per frame.** A fast slide crosses A/B/C/D/E sensors between frames, and the sensors in between never light up. Android delivers far more samples (batched as `MotionEvent.getHistorical*`) that Unity throws away.
2. **Zero-size fingers.** A real cabinet panel senses a fingertip-sized area, so a touch on a border lights both sensors. Here only the one polygon under the exact point counts, so slides skip sensors and taps near borders miss.
3. Low or uneven frame rate makes 1 worse. Check the in-song FPS with the overlay perf graph if you can.

## Design (approved)

**Java (`GameActivity`):** override `onTouchEvent(MotionEvent)`. Unity's `UnityPlayerActivity.onTouchEvent` injects events into Unity, and only touches the overlay didn't consume reach it, so the menu stays excluded. For every pointer, send all historical samples plus the current one to native, then `return super.onTouchEvent(e)` so Unity still gets the event (the Select zone keeps using it). Send raw view pixel coordinates and the action (down / move / up / cancel, plus pointer index for `ACTION_POINTER_*`). Batch per event so there is one JNI call per event, not one per sample.

**Native (`libdxroid.so`):**
- `dxroid_set_sensors(...)`, called from C#: 34 polygons in Unity screen pixels (y up), plus the screen height for the y flip (Android y is down).
- Per pointer: a held mask (sensors under the finger now). A global latch ORs every sensor any sample touched since the last take.
- Hit test = point in polygon **or** distance to the polygon edge < radius.
- `dxroid_take_touch()` returns `held | latched` and clears the latch. Keep the existing atomics/lock style in `dxroid_bridge.c` (Java thread writes, Unity main thread reads).

**C# (`PortInput` / `PortOverlay`):**
- After `EnsureLayout()` re-bakes the `MeshButton` polygons, and whenever the panel instance or screen size changes, push the polygons to native. The `vertexArray` field holds them, and each button's area comes from `GetTouchPanelArea`. Use the existing reflection pattern (`_buttonListField`).
- In `Sample()`, when the bridge is active and has sensors, use `PortOverlay.TakeTouch()` for the sensor mask instead of the `Input.touches` hit test. Keep the `Input.touches` path for Select, and as the fallback when `libdxroid.so` is missing (`PortOverlay` already turns itself off in that case).
- Ring-button mirroring, `extTouch`, InputTrace and the overlay touch map stay the same; they all read `_touch`.

**Config (`PortConfig`, `port.ini`):** add `TouchRadius` (finger radius). Express it relative to the panel so it doesn't depend on resolution, e.g. a fraction of the panel diameter, default around 0.02 to start; tune on the device. `0` gives the old point behavior. Add parse, clamp and env tests in the same style as `SelectViewportY` (see `tests/PortRuntime/PortInputTests.cs`). Also add `TouchEvents=1` (set 0 to fall back to the per-frame path) so the user can A/B test.

**Docs:** add `TouchRadius` and `TouchEvents` to the README `port.ini` line (game-name free). Add a short note to `handoff.md`.

## Tests

- `src/native/tests/dxroid_bridge_test.c`: point in polygon, radius edge hit (on a border, both neighbors light up), the latch holds a down+up between takes, held clears on up and cancel, multiple pointers. Build it with MSVC from a VS dev prompt: `cl /std:c11 /experimental:c11atomics src\native\tests\dxroid_bridge_test.c /Fe:work\dxroid_bridge_test.exe /Fo:work\`.
- `dotnet run --project tests\PortRuntime -c Release` (275 checks today; add the config checks).
- Rebuild: `dotnet build src\PortRuntime -c Release`; `dotnet build tools\ILPatcher -c Release`; `tools\ILPatcher\bin\Release\net10.0\ILPatcher.exe "<Package>\Sinmai_Data\Managed" work\patched-managed src\PortRuntime\bin\Release\net472\PortRuntime.dll`; `ILPatcher.exe --verify work\patched-managed`; `pwsh -File tools\build_native.ps1`; then `pwsh -File tools\assemble_apk.ps1 -Backend mono -Abi x86 -Out work\apk\dxroid-x86-mono-touch.apk` for MuMu. For the tablet, run `tools\build_il2cpp.ps1 -Abi arm64-v8a` and then `assemble_apk.ps1 -Backend il2cpp -Abi arm64-v8a`; install only when the user asks.
- On MuMu (`127.0.0.1:16384`, launch `am start -n com.maimaiport.sdez/dxroid.LauncherActivity`), turn on `InputTrace=1` and the overlay touch map. Do a fast drag across the ring: the sensors in between should light up. A touch on a border should light both sensors.

## Gotchas

- d8 8.2.2 crashes on JDK 24 classes without `-parameters`. `assemble_apk.ps1` on #13 already passes it, so keep it.
- Coordinates: Unity screen space is y-up, in pixels of the Unity surface. Assume the Unity view fills the window (it does today), but check one point by logging both.
- Don't hit-test on the Unity main thread per sample; doing it in native, at event time, is the point.
- The game's `KillOnOffOn` (above) means a re-tap with a one-frame gap still gets eaten. Expected, not a bug.
