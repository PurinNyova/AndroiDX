# Performance review: IL2CPP ARM64 / Mono on the Tab S7 (code-only pass)

Status: **analysis only, nothing changed, nothing profiled.** Started 2026-11-30 after the IL2CPP
ARM64 build played end to end but was reported as "still pretty slow, though usable".
Written so someone with more context (or a profiler) can pick it up.

Inputs used:

- Source of the port (`src/`, `tools/`, `upstream/maimai-linux/src/stubs/`, `upstream/.../src/mods/`).
- The patched game DLLs in `work/patched-managed/Assembly-CSharp.dll`, read with Mono.Cecil
  (call sites, argument constants, `SearchOption` values). No decompilation beyond IL you would
  read in a disassembler anyway.
- One existing logcat capture: `work/il2cpp-boot3.log` (12 MB, **two app sessions in one file**:
  pid 3877 on internal storage, pid 7819 on the SD card). No new run, no emulator, no tablet.

Not done: `simpleperf`/Perfetto traces, `am start -W` timings, GC logs, memory profiling, GL
capture (RenderDoc/AGI), any A/B build. Every "cost" below is inferred from code plus log volume,
not measured.

## Validation pass (2026-11-30, branch `perf/gl-swizzle-portfs`)

Re-checked every finding against the code, the existing log and Unity's docs. Still no device run.

| # | Verdict | Action |
|---|---|---|
| F1 | **Confirmed.** Log shows `fixed swizzle [0x0,0x0,0x0,0x0]` every frame on all three planes: the query fails, so the set is retried and fails too. Because the swizzle never applied on GLES, video already renders without it; removing the calls changes no pixels. | **Fixed** in `src/native/shims/port_redirect.c`: `dlsym("glGetTexParameteriv")` returns NULL, so upstream skips the block (upstream stays unmodified). |
| F2 | Confirmed, but smaller than written: the copy chain is real, but the only cheap win (skip upload when `decoded_seq` is unchanged) needs edits inside upstream `cri_ware_unity.c`, which is still compiled unmodified. | Not fixed. Do it when upstream gets vendored. |
| F3 | **Partly wrong.** `Directory.GetFiles(dir, "*")` is not an extra walk: a pattern-filtered `GetFiles` enumerates the same entries. The real self-inflicted cost is one regex build per file (~12k at boot). `ResolveDir` only walks parents on a case miss. | **Fixed** in `PortFs.cs`: one compiled `Regex` per `GetFiles` call. |
| F4 | Valid but unmeasured: uncontended `lock` + `HashSet` probe is tens of ns per call. Not worth losing the diagnostics without a counter showing calls/frame. | Not changed. |
| F5 | Valid (the log shows a stack trace under each first-call line). | Not changed; needs a `port.ini` switch design. |
| F6 | **Mostly wrong.** Unity 2018.4 docs: null checks and array bounds checks are **on by default**; only divide-by-zero checks are off by default. Our flags match stock Unity except `--enable-divide-by-zero-check`. Dropping that one changes integer `/0` from an exception to undefined result, and the game shipped on Mono where it throws. | Not changed. |
| F8 (new) | **Confirmed and measured.** Load is CPU-bound (IL2CPP loads several times faster than Mono on the same storage). `DataManager.Deserialize<T>` does `new XmlSerializer(typeof(T))` for each of ~17.8k XML files. The game's Mono `System.Xml` (4.6.57) caches the mapping; the IL2CPP unityaot `System.Xml` (4.0.30319) rebuilds it by reflection every call. | **Fixed:** ILPatcher routes that one `newobj` to `PortRuntime.PortXml.Serializer(Type)`, cached per type and per thread (the loader runs ~19 threads). Tab S7, IL2CPP, SD-card root, 2 runs each: data-load stage (`Aime.IsFirmUpdating` → `System.IsDevelop` log gap) **180-182 s → 133-135 s**, boot to `Accounting.IsAvailable` **267-273 s → 219 s**. |
| F7 | Confirmed but mis-described: the fill buffers are native `malloc`, not managed, so Boehm GC is not involved. It only runs before the first decoded frame. | Not changed (cost is a few frames per movie start). |

## TL;DR

| # | Finding | Where | Type | Confidence |
|---|---|---|---|---|
| F1 | Invalid `GL_TEXTURE_SWIZZLE_RGBA` call every video frame → `GL_INVALID_ENUM` + logcat storm | `upstream/maimai-linux/src/stubs/cri_ware_unity.c:288-301` | frame-time, while video plays | high (code + 4,855 log lines) |
| F2 | 4 full-frame copies per decoded video frame + 9 GL queries/frame + million-pixel scalar deinterleave | `vpx_mediacodec.c:55-93`, `cri_video.c:301-325,392-407`, `cri_ware_unity.c:258-335` | frame-time, render thread | high |
| F3 | `PortFs.GetFiles` discards the pattern, re-enumerates `"*"`, rebuilds a regex per file, no dir cache; boot walks 7,873 + 4,303 files this way | `src/PortRuntime/PortFs.cs:20-51`, `tools/ILPatcher/Program.cs:188-196` | boot | medium (added cost is ms–100 ms; the walk itself is the game's) |
| F4 | Fake AMDaemon keeps bring-up diagnostics on the hot path: global `lock` + `HashSet` per member access, second `lock` in `Defaults.Of<T>`, 120 reflection stack-trace logs at boot | `src/AMDaemonFake/Trace.cs:15-31`, `Defaults.cs:19-25` | frame-time + boot | medium |
| F5 | Unity logging is forced back on (`Debug.logEnabled`) in every build; each line captures a managed stack trace | `tools/ILPatcher/Program.cs:33,114-122` | boot + gameplay | low–medium in volume (~1.5k lines/session) |
| F6 | IL2CPP built with null/bounds/div-zero check generation enabled | `tools/build_il2cpp.ps1:67-68` | CPU-wide | unknown, needs a measurement |
| F7 | `malloc`+`memset` of up to 3 full 1080×1080 planes **per video frame** when no decoded frame is ready | `cri_ware_unity.c:317-324` | frame-time | high (conditional) |

None of these is a multi-minute sink. See "What this does not explain".

## F1. GL swizzle: one invalid enum per video frame

`cri_render_event_callback` re-binds each CriMana texture and, for `GL_R8` textures, does:

```c
p_glGetTexParameteriv(0x0DE1, 0x8E46 /* GL_TEXTURE_SWIZZLE_RGBA */, swz);   // line 290
if (swz[3] != 0x1903 /* GL_RED */ && p_glTexParameteriv) {
    p_glTexParameteriv(0x0DE1, 0x8E46, alpha_swz);                          // line 293
```

GLES has no texture swizzle (it is desktop GL 3.3 / GL 4.x). Both calls fail with
`GL_INVALID_ENUM` on Adreno:

- the `glGetTexParameteriv` fails, so `swz` stays `{0,0,0,0}` forever;
- the condition is therefore always true and the `glTexParameteriv` is attempted every time;
- the "fixed swizzle" log at line 295 only fires when `swz[3] == GL_RED`, which never happens.

Log evidence (`work/il2cpp-boot3.log`, both sessions):

| Session | Data root | `GL_INVALID_ENUM` lines | Window | Rate |
|---|---|---|---|---|
| pid 3877 | `/storage/emulated/0/DXRoid` | 1,417 | 21:51:30 – 21:52:20 (50 s) | ~28/s |
| pid 7819 | `/storage/4A21-0000/DXRoid` (SD) | 3,438 | 22:00:29 – 22:02:54 (145 s) | ~24/s |

Each message is 3 logcat lines (`OPENGL NATIVE PLUG-IN ERROR`, blank, `(Filename: ...GfxDeviceGLES.cpp
Line: 345)`), and Unity's GLES device runs an error check (`glGetError`, a pipeline sync) around it.
The errors only appear while a movie is playing, i.e. roughly once per video frame, so this code path
also runs once per frame.

Notes for whoever fixes it:

- This block is upstream `maimai-linux` (desktop GL) code that was not gated for GLES. Either skip it
  when the renderer is GLES, or compile it out of the Android build (`port_redirect.c`/CMake already
  separate the shims).
- Deleting it changes what the sample shader sees in `.a` for R8 planes, so it needs one visual check
  of a movie frame (alpha/black level), not just "the error is gone".
- The `glGetTexLevelParameteriv` ×3 at lines 273-275 are also per-frame driver round trips; they only
  need to be done once per texture (width/height/internal format do not change).

## F2. Video frame copy chain

Per decoded frame, 1080×1080 YUV420 (1.56 MB):

1. `vpx_mediacodec.c:73-84` — MediaCodec ByteBuffer → tightly packed I420. Row `memcpy` for Y plus a
   scalar per-pixel pass for the NV12→I420 deinterleave (~583k byte writes).
2. `cri_video.c:314-318` — I420 → `vs->y_buf/u_buf/v_buf` (row `memcpy`).
3. `cri_video.c:399-401` — `y_buf` → the renderer's `s_y/s_u/s_v` (`memcpy` again).
4. `cri_ware_unity.c:311` — `glTexSubImage2D` (driver copy to the GPU).

Plus `pthread_mutex_lock` around steps 2 and 3, on the video decode thread and the render thread
respectively. ~4.7 MB of memcpy per frame, ~190 MB/s at 40 fps, and the last two copies are on the
render thread.

`AMediaCodec` is configured in ByteBuffer mode (`vpx_mediacodec.c:121-135`), which is why the CPU sees
the planes at all. Surface output (`AMediaCodec_getOutputImage` / `AMediaCodec_configure` with a
`ANativeWindow`) plus sampling the external/OES texture in the game's shader would remove steps 1-4,
but that means the game's CriMana texture binding has to accept an external texture — a rewrite, not
a tweak.

Cheap improvements without changing the contract:

- Merge steps 2 and 3 (let the renderer read `vs->y_buf` directly under the lock, or drop `s_*` and
  upload from `vs`).
- Only copy/upload when `cri_video_read_planes` returns a new sequence number (it already returns
  `seq`; the caller ignores it).
- Skip the scalar deinterleave by asking MediaCodec for `COLOR_FormatYUV420Planar` (19) when
  available, or by uploading NV12 as `GL_LUMINANCE_ALPHA` on GLES3.

## F3. PortFs on the boot path

`ILPatcher` routes 9 `Manager.DataManager` sites (`Program.cs:188-196`, count asserted) to `PortFs`.
The two that matter at boot:

- `LoadTitle` → `LoadData("title", "Title.xml")`
- `LoadMusic` → `LoadDataCustom("music", "Music.xml")`

`LoadData` and `LoadDataCustom` both call
`PortFs.GetFiles(dir, pattern, SearchOption.AllDirectories)` (IL verified: `ldc.i4.1`).
The data layout is `A000/<table>/<id>/<Table>.xml`, so:

| Table | Files under the tree | Directories (roughly) |
|---|---|---|
| `music` | 7,873 | ~1,300 |
| `title` | 4,303 | ~1,400 |
| `plate` | 521 | ~170 |

`PortFs.GetFiles` (`PortFs.cs:20-26`) then:

1. `ResolveDir(path)` — if the exact case exists it is cheap; on a miss it recursively re-resolves the
   parent chain and does `Directory.GetDirectories(parent)` at each level, with **no cache**.
2. `Directory.GetFiles(dir, "*", option)` — re-enumerates the whole tree ignoring the pattern.
3. `Where(f => Matches(Path.GetFileName(f), pattern))` — builds a regex *string* per file and calls
   `Regex.IsMatch`. `PortFs.Matches` (line 28) constructs the pattern on every call; .NET's static
   regex cache is 15 entries and the game uses dozens of patterns, so this is a per-file compile risk.

So the port adds a full `"*"` enumeration plus ~12k regex matches at boot on top of the game's own
recursive walk. The recursive walk itself is **not** ours (the PC build does the same), and on
`/sdcard` it goes through FUSE, where each `readdir` is a syscall and each directory open has real
latency.

Not verified: how many of the ~2,700 directories are actually opened, and whether FUSE readdir
dominates. A `Directory.GetFiles` counter or a `simpleperf` run would answer it.

A cache (`Dictionary<string,string>` of resolved paths, keyed case-insensitively, invalidated never —
the data folder is read-only) and a precompiled regex keyed by pattern are both small, contained
changes. Do not "optimise" the recursion away without measuring: it is inherited behaviour.

## F4. Fake daemon diagnostics still on the hot path

`src/AMDaemonFake/Generated/AMDaemon.cs` has 824 `Trace.Call("...")` sites — every fake member, every
property getter. `Trace.Call` (`Trace.cs:15-31`) does:

```csharp
lock (Seen) { if (!Seen.Add(name)) return; ... }   // global monitor, every call
```

DotNet `lock` on an uncontended monitor is cheap but not free, and `Seen.Add` hashes the string each
time (`string.GetHashCode` is cached per string instance after the first call, so mostly a dictionary
probe). `Core.IsReady` is documented in `Core.cs:8` as polled every frame. `JvsSwitch.Execute` reads
JVS state every frame too. `Defaults.Of<T>` (`Defaults.cs:19-25`) takes a **second** global lock on
every reference-type return (value types return before the lock).

First-use logging is the expensive half: 120 `[AMDaemonFake] first call: ...` lines at boot in session
B, each going through `MethodInfo.Invoke` and each followed by a captured managed stack trace
(`System.Reflection.MonoMethod:Invoke`, `AMDaemonFake.Trace:Call`, `Main.GameMainObject:Update`).
~600 logcat lines for what is pure bring-up tracing.

The trace was essential for finding the IL2CPP `SerialPort` and `EmptyLazy<NetworkTestItem>` bugs
(see `handoff.md`), so don't delete it outright. A `static readonly bool Enabled` (compile-time
constant false in release) plus a few hand-written logs on the paths that actually matter keeps the
value and drops the cost.

## F5. Unity logging forced on

`ILPatcher` (`Program.cs:33`, 114-122) flips `Main.GameMainObject.Awake`'s
`Debug.logEnabled = false` to `true` by default, and **no build script passes `--no-force-log`**.
`assemble_apk.ps1` never invokes ILPatcher itself, so the flag has to come from whoever repatches
`work/patched-managed` (`README.md` step 4 / the rebuild loop in `handoff.md`).

Observed volume: 1,495 `I/Unity` lines from the game process across two sessions, plus the 4,855 GL
errors (F1) which are native Unity logging and unaffected by `logEnabled`. Boot has bursts of
~135 messages/s for a second or two (30/s of fake-daemon first-call logs in one second at 21:46:59).

Why not just turn it off: `Debug.logEnabled = false` also silences PortRuntime's own
`UnityEngine.Debug.Log` diagnostics, which is why forcing it on was the pragmatic bring-up choice.
Suggested shape: `port.ini` key (`UnityLog=0` default), and have `PortPaths`/`PortMods`/`PortInput`
emit through a tiny native `__android_log_write` P/Invoke so their few lines survive with Unity
logging off.

## F6. IL2CPP check generation (measure first)

`build_il2cpp.ps1:67-68` passes `--emit-null-checks --enable-array-bounds-check
--enable-divide-by-zero-check`. The generated C++ confirms the checks are emitted (1,757 `NullCheck(`
calls in `Bulk_Assembly-CSharp_0.cpp` alone; 1,167 MB of generated C++ across 675 files).

`il2cpp.exe --help` lists all three as opt-in options, which suggests a stock Unity release build may
not pass them — but that could not be confirmed from this repo (no Unity-generated build log was
kept). Removing them changes behaviour on null deref / out-of-range index, so this is an experiment
with a rollback, not a fix. Measure first; if the delta is <5%, leave it alone.

## F7. Per-frame plane fill

`cri_ware_unity.c:317-324`: when `has_yuv` is false (no new frame, paused, first frame after seek),
the code `malloc`s and `memset`s **every** plane, up to 3 × 1.56 MB **per render event**, then uploads
it. During normal playback `has_yuv` is true, so this is a stall/seek cost rather than a steady-state
one — but it is also an obvious per-frame allocation, which is exactly what Boehm GC hates. Cache one
filled plane per size instead.

## Checked and ruled out

- `src/PortRuntime/PortInput.cs` — per-frame path allocates nothing: `TouchFrameTracker` and
  `SelectPulse` use preallocated arrays, `PortConfig.Current` is a volatile field read,
  `EnsureKeyMap`/`EnsureLayout` run once / on resolution change, `GetKey` is 9 array compares.
  `Camera.main` is resolved twice per frame (line 126 and 203) — negligible, but cache it if touching
  the file anyway.
- `src/PortRuntime/PortConfig.cs` — parsed once and cached; `ReloadFromCurrentDirectory` only at boot.
- `src/PortRuntime/PortPaths.cs` — all static, resolved once; `ResolveRoot` does one `File.ReadAllText`
  and two `Directory.Exists` at startup.
- `src/PortRuntime/PortMods.cs` — `Init()` is one-shot (`_done`), no mod stack on the tablet.
- `src/launcher/dxroid/LauncherActivity.java` — one `isDirectory()` check and one file write.
- `src/native/shims/pulse_aaudio.c` — blocking AAudio writes on the mixer thread, `MIX_BLOCK` 512 @
  48 kHz (10.7 ms) in `cri_audio.c:554-555`; one core at most, not on the game thread.
- `vpx_mediacodec.c:150-153` input-queue retry loop can spin up to 20 × 2 ms if the decoder is stuck,
  but the log shows no `decoder input queue stuck`.

## What this does not explain

The port's own code cannot account for a multi-minute load. Code-only reasoning says the time is:

1. **The game parsing its own data.** ~40 XML tables plus 1,300+ music directories from
   `StreamingAssets`, through `/sdcard` (FUSE). This is the same code path as on PC, on a much slower
   device and a much slower storage stack. F3 shaves a slice of it; nothing in this repo removes it.
2. **Boehm GC.** Unity 2018.4 IL2CPP has no incremental GC (that arrived in 2019.1). Boot allocates a
   lot while parsing and the mark phase scans the whole heap, so collections get more expensive as the
   heap grows. Nothing in the port allocates per frame (except F7), so this is the game's allocation
   profile, not ours.
3. **Engine startup itself.** Session A's log shows 18 s between the first GL line (21:46:24) and
   Unity's build banner (21:46:42); session B shows 2 s for the same span. That spread is likely
   cold-vs-warm page cache / install-time extraction, not code.

## Confounders worth knowing before comparing anything

- **The log contains two sessions with different data roots.** pid 3877 used internal
  `/storage/emulated/0/DXRoid`; pid 7819 used the SD card `/storage/4A21-0000/DXRoid`. Read speed
  differs (removable vs emulated), so any timing comparison must state the root. The SD-card session
  also resolves its root at 21:53:06 but does not load its first ACB until 21:53:26, and starts
  rendering video at 22:00:29 — that 7-minute gap may be idle time at the entry screen, not load.
- Session A started immediately after an install; session B was the same APK warm. Do not compare
  them.
- `Debug.logEnabled` forced on (F5) inflates any logcat-based timing measurement, and so does a
  streaming `adb logcat` capture itself.
- Mono and IL2CPP differ in more than JIT-vs-AOT (different BCL profile, different GC configuration),
  so performance numbers do not transfer between backends.

## Open questions for the next investigator

1. Which exact GL call produces `GL_INVALID_ENUM`? Insert a `glGetError()` check after each call in
   `cri_render_event_callback` (or capture with AGI/RenderDoc) to confirm the swizzle pair and rule
   out `glGetIntegerv(GL_UNPACK_ROW_LENGTH)` on a GLES2 context.
2. Is the video really failing to composite alpha, or is the swizzle block dead weight? Compare one
   movie frame with and without lines 288-301.
3. How long does the boot `GetFiles(..., AllDirectories)` walk of `A000/music` and `A000/title`
   actually take on `/sdcard` vs internal storage? (`simpleperf` on `opendir`/`readdir`, or a
   temporary counter around `PortFs.GetFiles`.)
4. How many fake-daemon member accesses happen per frame in steady state? A counter in `Trace.Call`
   over one song would settle whether F4 is noise or a few percent.
5. Does `Debug.Log` stack-trace capture come from the player default or from the game calling
   `Application.SetStackTraceLogType`? If it is the default, F5's per-line cost is bigger than the
   line count suggests.
6. Does stock Unity 2018.4 Android IL2CPP pass `--emit-null-checks`/`--enable-array-bounds-check` for
   release builds? One real Unity build log answers F6.
7. Is the game's `DataManager` load (`LoadData`/`LoadMusic`/`LoadTitle`) single-threaded and called
   once, or does anything re-enter it (e.g. song select calling `LoadMusicSingle`)? The current
   callers are `NoteCreateLoad`, `LoadMovieCheckData`, `LoadMusicBase` — none looked per-song, but
   that was from one IL pass.

## Suggested order of work

1. F1 (skip the swizzle on GLES, hoist the three `glGetTexLevelParameteriv`): smallest diff, removes
   a per-frame error storm about which nothing else is known. Needs one visual check.
2. F4 (compile-out `Trace.Call`, keep hand-written logs): mechanical, no behaviour change, makes every
   later measurement cleaner.
3. F3 (dir + regex cache in `PortFs`): small, contained, helps boot and any future case-insensitive
   path work.
4. F2 (skip the third copy, honour `seq`): moderate, only matters while video plays.
5. Then measure: `simpleperf` record of a boot-to-song on the Tab S7, IL2CPP, internal vs SD root.
   Everything above is guesswork until that exists.
6. F5/F6 last, and only behind a `port.ini` switch.
