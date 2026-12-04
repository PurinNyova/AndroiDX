# Handoff: kawaii UI revamp (branch `feat/kawaii-ui`, paused 2026-12-04)

Delete this file before the PR merges. The project-wide handoff is still `handoff.md`.

## The ask
Restyle the APK's Java UI (launcher + in-game overlay) to be polished and kawaii, mostly pink, to match the maimai CiRCLE look. **UI only, code only.** Don't change any logic. Push to this branch; master only changes through a PR.

## Constraints
- **Blind work:** this PC has no JDK, Android SDK or `work\`, so nothing has been compiled or run. The first real check is `tools\assemble_apk.ps1` (its javac step) on the build PC.
- javac runs with `--release 8` (no `var`, no switch expressions), and d8 runs with `--min-api 26` against `android.jar` API 30. Any API above 26 needs a `Build.VERSION.SDK_INT` guard (already done for `setTextCursorDrawable` (29) and the outline shadow colors (28)).
- No XML resources: everything is built in code. A new `.java` file in `src/launcher` gets picked up automatically by the build script.

## Done
- **`src/launcher/dxroid/Kawaii.java` (new):** the shared theme.
  - Palette: `PINK`, `PINK_DEEP`, `PINK_SOFT`, `PINK_PALE`, `LAVENDER`, `SKY`, `MINT`, `PEACH`, `RED`, `PLUM`, `PLUM_SOFT`, `NIGHT`.
  - Drawables: `round`, `oval`, `glossy`, `states`, `colors`.
  - `squish()`: the press-bounce animator.
  - Widgets: `text`, `heading`, `pill` (filled candy button), `chip` (outlined pill), `field`, `toggle` (Switch), `tint` (SeekBar), `card`.
  - Shapes: `heart()` and `sparkle()` paths.
  - `drawMark()`: the app mark, a pink disc with 8 ring buttons around a heart.
  - Views: `Backdrop` (slowly spinning faint cabinet rings with hearts and twinkles drifting up) and `Mark` (the logo view, which can spin).
- **`LauncherActivity.java`:** fully restyled, and its logic is unchanged (`readNet`/`writeNet`/`start` checks are the same).
  - Layout: the `Backdrop` behind a scrolling column with a header (spinning mark + gradient "DXRoid" title), then three cards (Storage / Online play / Game data) and a big "Let's play!" pill.
  - Folder rows are rounded tiles with a found/empty dot and a PLAY tag; empty folders are disabled and dimmed.
  - Errors now go through `say()`: a red pill under the header that scrolls into view and shakes. Before, they went to `status.setText`.
  - Cards pop in one after another on open.

## In progress: `Overlay.java` (DOES NOT COMPILE yet)
Done in the overlay:
- Constructor: the perf HUD and touch map got margins, and the touch map is now **168×168 dp** (square, meant for a round map; see step 7).
- The log panel is plum with rounded top corners, a "♪ Log" title and `chip` buttons.
- The menu is 352 dp wide.
- A `bubble` TextView replaces `Toast`: `toast()` pops a pink pill near the top and `fadeBubble()` hides it after 3 s.
- New helpers:
  - `margins()`
  - `section(icon, text)` (the signature changed)
  - `note()`
  - `smallButton(text, color, listener)` (the signature changed)
  - `chip()`
  - `cell()`

Still to do, in order:
1. **`buildMenu()`:**
   - Swap the dark `bg` for a light card, e.g. `Kawaii.round(0xF7FFFFFF, px(28), px(2), Kawaii.PINK_SOFT)` plus elevation and `Kawaii.shadow`.
   - Header: a `Kawaii.Mark(act, false)` next to the "DXRoid" title (`BLACK`, `PINK_DEEP`); the backend/data-root line in `PLUM_SOFT`.
   - Every `section("…")` → `section("♡"/"♪"/"★", "…")`. Move the "(hold = held on the cabinet)" hint into `note()`.
   - Every `label(..., Color.WHITE/LTGRAY)` → `PLUM`/`PLUM_SOFT`, because the background is light now. The "libdxroid.so missing" line → `Kawaii.RED`.
   - Cabinet row: TEST `PINK`, SERVICE `LAVENDER`, SELECT `SKY`, CARD `MINT`.
   - App row: Save log → `chip`; Quit `RED`; Restart `PEACH`; Close → `chip`.
   - `touchMode` and the keep-screen-on `Switch` → `Kawaii.toggle(act, text)`. Drop their `setTextColor(WHITE)` calls.
   - `radius` → `Kawaii.tint(radius)`.
2. **`cycle()`:** `smallButton(..., null)` → `chip(..., null)`.
3. **`holdButton(text, bits)`:** add a `color` parameter → `smallButton(text, color, null)`. Keep the touch listener exactly as it is; it drives `Bridge.press`.
4. **`toggle()`:** use `Kawaii.toggle`. Keep the `setTag`/`setEnabled` logic.
5. **`showMenu()`:** add a pop animation. Open: scale 0.85→1 + alpha with `OvershootInterpolator`. Close: animate out, then `GONE` in `withEndAction`. The sync logic at the top stays unchanged.
6. **`Fab.onDraw`:**
   - Draw `Kawaii.drawMark(c, p, r, r, r * 0.92f, 0)` plus a soft pink halo ring.
   - Maybe spin the dots while the menu is open.
   - Keep the drag/snap/dim code unchanged.
7. **`PerfHud`:**
   - Background `Kawaii.round(Kawaii.NIGHT, px(18))`. Text `0xFFFFE6F1`, and the header in `PINK_SOFT`.
   - Bars: `MINT` / `PEACH` / `RED`. Draw them as rounded rects (`drawRoundRect`, radius about bw/2).
   - Guide lines: `0x66FF5FA2` (60 fps) and `0x66A98BFF` (30 fps).
8. **`Fingers`:** ring `PINK` (alpha about 220), a white dot, and maybe a faint pink fill.
9. **`TouchMap`:** pick one option:
   - **Round cabinet map** (the layout is already square):
     - Background: a `NIGHT` circle.
     - A1–A8: outer ring segments. B1–B8: an inner ring.
     - D1–D8 and E1–E8 sit on the 0°/45°… lines (D on the outer edge, E between B and A).
     - C1/C2: the centre, split in two.
     - Order: A1/B1 centred at 22.5° clockwise from 12 o'clock; D1/E1 at 0°.
     - The angles are from memory of the cabinet and **not verified** against the game's `MeshButton` data. Draw labels so the user can check them.
     - Bit order stays A1=0 … E8=33.
     - Colors: lit `PINK`, idle `0x33FFFFFF`.
   - **Keep the grid:** rounded pink cells instead, and set the LayoutParams back to `px(232), px(118)`.

Then grep for leftovers: `Color.rgb`, `Color.argb`, `setBackgroundColor`, `Color.WHITE` labels on light backgrounds.

## Later, optional
- In the launcher, set the status/nav bar colors (`getWindow().setStatusBarColor(0xFFFFF2F8)` plus a light status bar flag), if the Unity theme shows them.
- `RestartActivity` is translucent with no UI. Leave it.
- The app icon is still Unity's `@mipmap/app_icon` (a resource in `assemble_apk.ps1`, not code). It's out of scope unless the user asks.

## Verify once a build env exists
1. Run `pwsh tools\assemble_apk.ps1`. javac must pass.
2. Install on MuMu or the Tab S7.
3. Launcher checks:
   - Cards animate in and the backdrop moves.
   - Fields keep the saved `network.ini` values.
   - Bad access code / keychip → the red pill shakes.
   - Tapping a found folder starts the game.
4. Overlay checks:
   - The FAB drags and snaps.
   - Menu buttons work (TEST/SERVICE/SELECT held, CARD bubble).
   - Toggles show and hide the HUDs; the log panel buttons work.
   - The bubble never blocks game touches.
