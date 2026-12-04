// SPDX-License-Identifier: GPL-3.0-only
package dxroid;

import android.content.Context;
import android.content.SharedPreferences;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Handler;
import android.os.Looper;
import android.os.Process;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import android.view.animation.AccelerateInterpolator;
import android.view.animation.OvershootInterpolator;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.Switch;
import android.widget.TextView;
import java.io.BufferedReader;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.List;
import java.util.Locale;

/**
 * Overlay on top of the Unity view: a draggable floating button (like iOS AssistiveTouch) that opens a menu with
 * cabinet buttons (Test/Service/Select), a performance graph, a touch-sensor map, a log viewer and app actions.
 * Empty areas are not clickable, so touches there fall through to the game.
 */
final class Overlay extends FrameLayout {
    private static final int TICK_MS = 100;

    private final GameActivity act;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final float dp;
    private final Fab fab;
    private final ScrollView menu;
    private final PerfHud perf;
    private final TouchMap touchMap;
    private final Fingers fingers;
    private final LinearLayout logPanel;
    private final TextView logText;
    private final ScrollView logScroll;
    private final TextView bubble;
    private final Runnable hideBubble = this::fadeBubble;
    private boolean logErrorsOnly, logBusy, ticking, stopped;
    private long lastLogMs;

    Overlay(GameActivity act) {
        super(act);
        this.act = act;
        dp = getResources().getDisplayMetrics().density;

        fingers = new Fingers(act);
        addView(fingers, new LayoutParams(-1, -1));
        perf = new PerfHud(act);
        addView(perf, margins(new LayoutParams(px(260), px(136), Gravity.TOP | Gravity.LEFT), 8));
        touchMap = new TouchMap(act);
        addView(touchMap, margins(new LayoutParams(px(168), px(168), Gravity.TOP | Gravity.RIGHT), 8));

        logText = new TextView(act);
        logText.setTypeface(Typeface.MONOSPACE);
        logText.setTextSize(9);
        logText.setTextColor(0xFFFFE6F1);
        logText.setTextIsSelectable(false);
        logText.setPadding(px(12), px(4), px(12), px(12));
        logScroll = new ScrollView(act);
        logScroll.addView(logText);
        logPanel = new LinearLayout(act);
        logPanel.setOrientation(LinearLayout.VERTICAL);
        GradientDrawable logBg = new GradientDrawable();
        logBg.setColor(0xEB3A1530);
        float r = px(22);
        logBg.setCornerRadii(new float[] {r, r, r, r, 0, 0, 0, 0});
        logBg.setStroke(Math.max(1, px(1.5f)), 0x99FF5FA2);
        logPanel.setBackground(logBg);
        logPanel.setClickable(true);
        TextView logTitle = Kawaii.text(act, "\u266A  Log", 15, Kawaii.PINK_SOFT, false);
        logTitle.setTypeface(Kawaii.BLACK);
        logTitle.setPadding(px(14), px(10), 0, 0);
        logPanel.addView(logTitle);
        LinearLayout logBar = row();
        logBar.setPadding(px(8), px(6), px(8), px(6));
        logBar.addView(chip("Refresh", v -> refreshLog(true)));
        logBar.addView(chip("Errors only", v -> { logErrorsOnly = !logErrorsOnly; ((Button) v).setText(logErrorsOnly ? "All lines" : "Errors only"); refreshLog(true); }));
        logBar.addView(chip("Save", v -> saveLog()));
        logBar.addView(chip("Close", v -> setShown("logs", false)));
        logPanel.addView(logBar);
        logPanel.addView(logScroll, new LinearLayout.LayoutParams(-1, 0, 1));
        addView(logPanel, new LayoutParams(-1, -2, Gravity.BOTTOM));
        logPanel.getLayoutParams().height = (int) (act.getResources().getDisplayMetrics().heightPixels * 0.38f);

        menu = buildMenu();
        menu.setVisibility(GONE);
        addView(menu, margins(new LayoutParams(px(352), -2, Gravity.CENTER), 12));

        // Not clickable, so touches pass through it to the game.
        bubble = Kawaii.text(act, "", 13, Color.WHITE, true);
        bubble.setGravity(Gravity.CENTER);
        bubble.setMaxWidth(px(320));
        bubble.setPadding(px(18), px(10), px(18), px(10));
        bubble.setBackground(Kawaii.glossy(Kawaii.PINK, px(50)));
        bubble.setElevation(px(6));
        Kawaii.shadow(bubble, Kawaii.PINK_DEEP);
        bubble.setVisibility(GONE);
        LayoutParams blp = new LayoutParams(-2, -2, Gravity.TOP | Gravity.CENTER_HORIZONTAL);
        blp.topMargin = px(28);
        addView(bubble, blp);

        fab = new Fab(act);
        addView(fab, new LayoutParams(px(60), px(60)));

        applyShown();
        pushGfx();
    }

    SharedPreferences prefs() { return act.getSharedPreferences("dxroid", Context.MODE_PRIVATE); }

    void stop() { stopped = true; ui.removeCallbacksAndMessages(null); }

    private int px(float v) { return Math.round(v * dp); }

    private <T extends MarginLayoutParams> T margins(T lp, int dpAll) {
        lp.setMargins(px(dpAll), px(dpAll), px(dpAll), px(dpAll));
        return lp;
    }

    // ---- menu ----

    private ScrollView buildMenu() {
        LinearLayout col = new LinearLayout(act);
        col.setOrientation(LinearLayout.VERTICAL);
        col.setPadding(px(16), px(12), px(16), px(12));
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(Color.argb(235, 24, 24, 32));
        bg.setCornerRadius(px(18));
        col.setBackground(bg);

        col.addView(label("DXRoid", 20, Color.WHITE));
        col.addView(label(backend() + "  |  " + dataRoot(), 11, Color.LTGRAY));

        col.addView(section("Cabinet buttons (hold = held on the cabinet)"));
        LinearLayout cab = row();
        cab.addView(holdButton("TEST", Bridge.TEST));
        cab.addView(holdButton("SERVICE", Bridge.SERVICE));
        cab.addView(holdButton("SELECT", Bridge.SELECT));
        cab.addView(smallButton("CARD", v -> { if (Bridge.OK) { Bridge.tapCard(); toast("Card tapped"); } }));
        col.addView(cab);
        if (!Bridge.OK) col.addView(label("libdxroid.so missing: buttons and graphs are disabled", 11, Color.rgb(255, 120, 120)));

        col.addView(section("Overlays"));
        col.addView(toggle("Performance graph", "perf"));
        col.addView(toggle("Touch sensors", "touch"));
        col.addView(toggle("Log viewer", "logs"));

        col.addView(section("Touch"));
        touchMode = new Switch(act);
        touchMode.setText("Touch mode: Event");
        touchMode.setTextColor(Color.WHITE);
        touchMode.setOnCheckedChangeListener((b, on) -> {
            touchMode.setText(on ? "Touch mode: Event" : "Touch mode: Per-frame");
            if (!syncing) Bridge.setTouchMode(on);
        });
        col.addView(touchMode);
        radiusLabel = label("", 13, Color.WHITE);
        col.addView(radiusLabel);
        radius = new SeekBar(act);
        radius.setMax(100); // thousandths of the panel width, same clamp as port.ini's TouchRadius (0..0.1)
        radius.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override public void onProgressChanged(SeekBar s, int v, boolean user) {
                radiusLabel.setText(String.format(Locale.US, "Finger size: %.3f%s", v / 1000f, v == 0 ? " (point)" : ""));
                if (user) Bridge.setTouchRadius(v);
            }
            @Override public void onStartTrackingTouch(SeekBar s) {}
            @Override public void onStopTrackingTouch(SeekBar s) {}
        });
        col.addView(radius);

        col.addView(section("Graphics"));
        LinearLayout gfx = row();
        gfx.addView(cycle("gfxFps", 60, new int[] {60, 120, 30, 0}, v -> v == 0 ? "FPS: vsync" : "FPS: " + v, this::pushGfx));
        gfx.addView(cycle("gfxMsaa", 4, new int[] {4, 2, 0}, v -> v == 0 ? "MSAA: off" : "MSAA: " + v + "x", this::pushGfx));
        gfx.addView(cycle("gfxRes", 100, new int[] {100, 75, 50}, v -> "Res: " + v + "%", this::pushGfx));
        col.addView(gfx);
        LinearLayout thr = row();
        thr.addView(cycle("gfxThread", 0, new int[] {0, 1, 2}, v -> "Render thread: " + THREAD_NAMES[v] + " (restart)", () -> toast("Applies after Restart")));
        col.addView(thr);

        col.addView(section("App"));
        Switch screen = new Switch(act);
        screen.setText("Keep screen on");
        screen.setTextColor(Color.WHITE);
        screen.setChecked(prefs().getBoolean("keepScreenOn", true));
        screen.setOnCheckedChangeListener((b, on) -> { prefs().edit().putBoolean("keepScreenOn", on).apply(); act.keepScreenOn(on); });
        col.addView(screen);
        LinearLayout app = row();
        app.addView(smallButton("Save log", v -> saveLog()));
        Button quit = smallButton("Quit (hold)", v -> toast("Hold to quit"));
        quit.setOnLongClickListener(v -> { act.finishAffinity(); Process.killProcess(Process.myPid()); return true; });
        app.addView(quit);
        Button restart = smallButton("Restart (hold)", v -> toast("Hold to restart the game"));
        restart.setOnLongClickListener(v -> { act.restart(); return true; });
        app.addView(restart);
        app.addView(smallButton("Close", v -> showMenu(false)));
        col.addView(app);

        ScrollView sv = new ScrollView(act);
        sv.addView(col);
        sv.setClickable(true); // taps on the menu never reach the game
        return sv;
    }

    private Switch touchMode;
    private boolean syncing;
    private SeekBar radius;
    private TextView radiusLabel;

    private void showMenu(boolean on) {
        if (on) {
            // Both are -1 until the game starts reading touch (port.ini seeds them); locked until then.
            int m = Bridge.OK ? Bridge.touchMode() : -1;
            syncing = true;
            touchMode.setChecked(m != 0);
            syncing = false;
            touchMode.setEnabled(m >= 0);
            int r = Bridge.OK ? Bridge.touchRadius() : -1;
            radius.setProgress(Math.max(0, r));
            radius.setEnabled(r >= 0);
            if (r < 0) radiusLabel.setText("Finger size: (starts with the game)");
        }
        menu.setVisibility(on ? VISIBLE : GONE);
        fab.wake();
    }

    static final String[] THREAD_NAMES = {"default", "multi", "single"};

    interface Label { String of(int v); }

    /** A button that steps through values on each tap, saved in prefs under key. */
    private Button cycle(String key, int def, int[] values, Label label, Runnable changed) {
        Button b = smallButton(label.of(prefs().getInt(key, def)), null);
        b.setOnClickListener(v -> {
            int cur = prefs().getInt(key, def), i = 0;
            while (i < values.length && values[i] != cur) i++;
            int next = values[(i + 1) % values.length];
            prefs().edit().putInt(key, next).apply();
            b.setText(label.of(next));
            changed.run();
        });
        return b;
    }

    /** Sends the saved fps cap / MSAA / resolution to the game (applied on its next frame). */
    void pushGfx() {
        if (!Bridge.OK) return;
        SharedPreferences p = prefs();
        Bridge.setGfx(p.getInt("gfxFps", 60) | p.getInt("gfxMsaa", 4) << 8 | p.getInt("gfxRes", 100) << 16);
    }

    private Button holdButton(String text, int bits) {
        Button b = smallButton(text, null);
        b.setEnabled(Bridge.OK);
        b.setOnTouchListener((v, e) -> {
            int a = e.getActionMasked();
            if (a == MotionEvent.ACTION_DOWN) { Bridge.press(bits, true); v.setPressed(true); }
            else if (a == MotionEvent.ACTION_UP || a == MotionEvent.ACTION_CANCEL) { Bridge.press(bits, false); v.setPressed(false); }
            return true;
        });
        return b;
    }

    private Switch toggle(String text, String key) {
        Switch s = new Switch(act);
        s.setText(text);
        s.setTextColor(Color.WHITE);
        s.setEnabled(Bridge.OK || key.equals("logs"));
        s.setChecked(prefs().getBoolean(key, false));
        s.setOnCheckedChangeListener((b, on) -> setShown(key, on));
        s.setTag(key);
        return s;
    }

    private void setShown(String key, boolean on) {
        prefs().edit().putBoolean(key, on).apply();
        View sw = menu.findViewWithTag(key);
        if (sw instanceof Switch && ((Switch) sw).isChecked() != on) ((Switch) sw).setChecked(on);
        applyShown();
    }

    private void applyShown() {
        boolean p = Bridge.OK && prefs().getBoolean("perf", false);
        boolean t = Bridge.OK && prefs().getBoolean("touch", false);
        boolean l = prefs().getBoolean("logs", false);
        perf.setVisibility(p ? VISIBLE : GONE);
        touchMap.setVisibility(t ? VISIBLE : GONE);
        fingers.setVisibility(t ? VISIBLE : GONE);
        logPanel.setVisibility(l ? VISIBLE : GONE);
        if (l) refreshLog(true);
        if ((p || t || l) && !ticking) { ticking = true; ui.postDelayed(this::tick, TICK_MS); }
    }

    private void tick() {
        boolean p = perf.getVisibility() == VISIBLE, t = touchMap.getVisibility() == VISIBLE, l = logPanel.getVisibility() == VISIBLE;
        if (stopped || !(p || t || l)) { ticking = false; return; }
        if (p) perf.update();
        if (t) { touchMap.update(); fingers.invalidate(); } // picks up finger-size changes
        if (l) refreshLog(false);
        ui.postDelayed(this::tick, TICK_MS);
    }

    // ---- logs ----

    private List<String> logcatArgs(boolean tail) {
        List<String> a = new ArrayList<>();
        a.add("logcat"); a.add("-d"); a.add("-v"); a.add("time");
        if (tail) { a.add("-t"); a.add("400"); }
        a.add("--pid=" + Process.myPid());
        if (logErrorsOnly) a.add("*:W");
        return a;
    }

    private void refreshLog(boolean now) {
        long t = System.currentTimeMillis();
        if (logBusy || (!now && t - lastLogMs < 2000)) return;
        logBusy = true;
        lastLogMs = t;
        List<String> args = logcatArgs(true);
        new Thread(() -> {
            String text;
            try { text = run(args); } catch (Exception e) { text = "logcat failed: " + e; }
            String shown = text;
            ui.post(() -> {
                logBusy = false;
                boolean atBottom = !logScroll.canScrollVertically(1);
                logText.setText(shown);
                if (atBottom) logScroll.post(() -> logScroll.fullScroll(View.FOCUS_DOWN));
            });
        }, "dxroid-logcat").start();
    }

    private void saveLog() {
        List<String> args = logcatArgs(false);
        new Thread(() -> {
            String msg;
            try {
                File dir = new File(dataRoot(), "logs");
                if (!dir.isDirectory() && !dir.mkdirs()) dir = act.getExternalFilesDir("logs");
                File f = new File(dir, "dxroid-" + new SimpleDateFormat("yyyyMMdd-HHmmss", Locale.US).format(new Date()) + ".txt");
                try (OutputStream o = new FileOutputStream(f)) { o.write(run(args).getBytes("UTF-8")); }
                msg = "Log saved: " + f;
            } catch (Exception e) {
                msg = "Saving the log failed: " + e;
            }
            String m = msg;
            ui.post(() -> toast(m));
        }, "dxroid-savelog").start();
    }

    private static String run(List<String> args) throws Exception {
        java.lang.Process p = new ProcessBuilder(args).redirectErrorStream(true).start();
        StringBuilder sb = new StringBuilder();
        try (BufferedReader r = new BufferedReader(new InputStreamReader(p.getInputStream(), "UTF-8"))) {
            String line;
            while ((line = r.readLine()) != null) sb.append(line).append('\n');
        }
        p.waitFor();
        return sb.toString();
    }

    // ---- info ----

    private String backend() {
        return new File(act.getApplicationInfo().nativeLibraryDir, "libil2cpp.so").exists() ? "IL2CPP" : "Mono";
    }

    private String dataRoot() {
        File f = new File(act.getFilesDir(), "data_root.txt");
        try (InputStream in = new FileInputStream(f)) {
            byte[] b = new byte[(int) f.length()];
            int n = in.read(b);
            String s = new String(b, 0, Math.max(n, 0), "UTF-8").trim();
            if (!s.isEmpty()) return s;
        } catch (Exception ignored) {
        }
        File ext = act.getExternalFilesDir(null);
        return ext == null ? "?" : ext + "/game";
    }

    // ---- small widgets ----

    /** A pink bubble near the top that pops in and fades out after a few seconds; replaces plain toasts. */
    private void toast(String s) {
        if (stopped) return;
        bubble.setText(s);
        bubble.animate().cancel();
        if (bubble.getVisibility() != VISIBLE) {
            bubble.setVisibility(VISIBLE);
            bubble.setAlpha(0f);
            bubble.setScaleX(0.6f);
            bubble.setScaleY(0.6f);
            bubble.setTranslationY(-px(12));
        }
        bubble.animate().alpha(1f).scaleX(1f).scaleY(1f).translationY(0).setDuration(320)
            .setInterpolator(new OvershootInterpolator(2.2f));
        ui.removeCallbacks(hideBubble);
        ui.postDelayed(hideBubble, 3000);
    }

    private void fadeBubble() {
        bubble.animate().alpha(0f).scaleX(0.85f).scaleY(0.85f).setDuration(250).setInterpolator(new AccelerateInterpolator())
            .withEndAction(() -> bubble.setVisibility(GONE));
    }

    private LinearLayout row() {
        LinearLayout r = new LinearLayout(act);
        r.setOrientation(LinearLayout.HORIZONTAL);
        return r;
    }

    private TextView label(String s, int sp, int color) {
        return Kawaii.text(act, s, sp, color, false);
    }

    private TextView section(String icon, String s) {
        TextView t = Kawaii.text(act, icon + "  " + s, 13, Kawaii.PINK_DEEP, false);
        t.setTypeface(Kawaii.BLACK);
        t.setPadding(px(4), px(16), 0, px(6));
        return t;
    }

    private TextView note(String s) {
        TextView t = Kawaii.text(act, s, 11, Kawaii.PLUM_SOFT, false);
        t.setPadding(px(4), 0, 0, px(4));
        return t;
    }

    /** Filled candy button, a weighted cell of its row. */
    private Button smallButton(String text, int color, View.OnClickListener l) {
        return cell(Kawaii.pill(act, text, color), l);
    }

    /** Outlined white pill, a weighted cell of its row. */
    private Button chip(String text, View.OnClickListener l) {
        return cell(Kawaii.chip(act, text), l);
    }

    private Button cell(Button b, View.OnClickListener l) {
        if (l != null) b.setOnClickListener(l);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, -2, 1);
        lp.setMargins(px(3), px(3), px(3), px(3));
        b.setLayoutParams(lp);
        return b;
    }

    // ---- floating button ----

    private final class Fab extends View {
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final int slop = ViewConfiguration.get(getContext()).getScaledTouchSlop();
        private float downX, downY, startX, startY;
        private boolean dragging;
        private final Runnable dim = () -> animate().alpha(0.4f).setDuration(300);

        Fab(Context c) {
            super(c);
            setClickable(true);
            setContentDescription("DXRoid menu");
        }

        void wake() {
            animate().cancel();
            setAlpha(1f);
            removeCallbacks(dim);
            postDelayed(dim, 3000);
        }

        @Override
        protected void onAttachedToWindow() {
            super.onAttachedToWindow();
            Overlay.this.post(this::restore);
            wake();
        }

        private void restore() {
            float w = Overlay.this.getWidth() - getWidth(), h = Overlay.this.getHeight() - getHeight();
            setX(prefs().getBoolean("fabLeft", false) ? 0 : w);
            setY(Math.max(0, Math.min(h, prefs().getFloat("fabY", 0.45f) * h)));
        }

        @Override
        protected void onDraw(Canvas c) {
            float r = getWidth() / 2f;
            p.setStyle(Paint.Style.FILL);
            p.setColor(Color.argb(170, 20, 20, 20));
            c.drawCircle(r, r, r, p);
            p.setColor(Color.argb(90, 255, 255, 255));
            c.drawCircle(r, r, r * 0.62f, p);
            p.setColor(Color.argb(200, 255, 255, 255));
            c.drawCircle(r, r, r * 0.42f, p);
        }

        @Override
        public boolean onTouchEvent(MotionEvent e) {
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN:
                    downX = e.getRawX(); downY = e.getRawY(); startX = getX(); startY = getY();
                    dragging = false;
                    wake();
                    return true;
                case MotionEvent.ACTION_MOVE:
                    float dx = e.getRawX() - downX, dy = e.getRawY() - downY;
                    if (!dragging && Math.hypot(dx, dy) > slop) dragging = true;
                    if (dragging) {
                        setX(clamp(startX + dx, 0, Overlay.this.getWidth() - getWidth()));
                        setY(clamp(startY + dy, 0, Overlay.this.getHeight() - getHeight()));
                    }
                    return true;
                case MotionEvent.ACTION_UP:
                    if (dragging) {
                        // Snap to the nearer side edge, like AssistiveTouch, and remember the spot.
                        float maxX = Overlay.this.getWidth() - getWidth(), maxY = Math.max(1, Overlay.this.getHeight() - getHeight());
                        boolean left = getX() + getWidth() / 2f < Overlay.this.getWidth() / 2f;
                        animate().x(left ? 0 : maxX).setDuration(150);
                        prefs().edit().putBoolean("fabLeft", left).putFloat("fabY", getY() / maxY).apply();
                    } else {
                        performClick();
                        showMenu(menu.getVisibility() != VISIBLE);
                    }
                    wake();
                    return true;
                case MotionEvent.ACTION_CANCEL:
                    wake();
                    return true;
            }
            return false;
        }

        @Override
        public boolean performClick() { return super.performClick(); }

        private float clamp(float v, float lo, float hi) { return Math.max(lo, Math.min(hi, v)); }
    }

    // ---- performance graph ----

    private final class PerfHud extends View {
        private static final int N = 120;
        private final float[] frames = new float[240];
        private final Paint bar = new Paint(), line = new Paint(), text = new Paint(Paint.ANTI_ALIAS_FLAG);
        private int count, lastTotal, lastSamples, lastSampleFrames;
        private long lastTotalChange, lastProcMs, lastCpuTicks;
        private String header = "waiting for game frames...", mem = "", cpu = "", heat = "", touch = "";

        PerfHud(Context c) {
            super(c);
            setBackgroundColor(Color.argb(160, 0, 0, 0));
            text.setColor(Color.WHITE);
            text.setTextSize(px(11));
            text.setTypeface(Typeface.MONOSPACE);
            line.setStrokeWidth(Math.max(1, px(1)));
        }

        void update() {
            int total = Bridge.frames(frames);
            count = Math.min(total, frames.length);
            long now = System.currentTimeMillis();
            if (total != lastTotal) { lastTotal = total; lastTotalChange = now; }
            if (count > 0) {
                int k = Math.min(60, count);
                float sum = 0, max = 0;
                for (int i = count - k; i < count; i++) { sum += frames[i]; max = Math.max(max, frames[i]); }
                float avg = sum / k;
                boolean stalled = now - lastTotalChange > 1000;
                header = stalled ? "game paused / loading" : String.format(Locale.US, "%5.1f fps  avg %4.1f  max %5.1f ms", avg > 0 ? 1000f / avg : 0, avg, max);
            }
            if (now - lastProcMs >= 1000) readProc(now);
            invalidate();
        }

        // Process RSS and CPU (100% = one core) from /proc/self; refreshed once a second.
        private void readProc(long now) {
            try (BufferedReader r = new BufferedReader(new InputStreamReader(new FileInputStream("/proc/self/status")))) {
                String l;
                while ((l = r.readLine()) != null)
                    if (l.startsWith("VmRSS:")) { mem = "RAM " + Long.parseLong(l.replaceAll("[^0-9]", "")) / 1024 + " MB"; break; }
            } catch (Exception ignored) {
            }
            try (BufferedReader r = new BufferedReader(new InputStreamReader(new FileInputStream("/proc/self/stat")))) {
                String s = r.readLine();
                String[] f = s.substring(s.lastIndexOf(')') + 2).split(" ");
                long ticks = Long.parseLong(f[11]) + Long.parseLong(f[12]); // utime + stime (fields 14, 15)
                // ticks are 1/100 s (CLK_TCK); 100% = one core busy
                if (lastProcMs > 0) cpu = String.format(Locale.US, "CPU %.0f%%", (ticks - lastCpuTicks) * 1000f / (now - lastProcMs));
                lastCpuTicks = ticks;
            } catch (Exception ignored) {
            }
            lastProcMs = now;
            heat = act.thermal();
            // Touch samples Android delivered per game frame over the last second (>1 means event touch catches more).
            int s = Bridge.touchSamples(), fr = lastTotal - lastSampleFrames;
            touch = fr > 0 ? String.format(Locale.US, "touch %.1f samples/frame", (s - lastSamples) / (float) fr) : "";
            lastSamples = s;
            lastSampleFrames = lastTotal;
        }

        @Override
        protected void onDraw(Canvas c) {
            float pad = px(6), top = px(50), w = getWidth() - 2 * pad, h = getHeight() - top - pad;
            c.drawText(header, pad, px(14), text);
            c.drawText(mem + "   " + cpu + "   " + heat, pad, px(29), text);
            c.drawText(touch, pad, px(43), text);
            // 50 ms = full height; guide lines at 60 fps and 30 fps.
            line.setColor(Color.argb(120, 120, 255, 120));
            float y60 = top + h - h * 16.7f / 50f, y30 = top + h - h * 33.3f / 50f;
            c.drawLine(pad, y60, pad + w, y60, line);
            line.setColor(Color.argb(120, 255, 200, 80));
            c.drawLine(pad, y30, pad + w, y30, line);
            int n = Math.min(N, count);
            float bw = w / N;
            for (int i = 0; i < n; i++) {
                float ms = frames[count - n + i];
                bar.setColor(ms <= 17.5f ? Color.rgb(90, 220, 110) : ms <= 34f ? Color.rgb(250, 200, 70) : Color.rgb(250, 80, 80));
                float bh = Math.min(h, h * ms / 50f);
                float x = pad + (N - n + i) * bw;
                c.drawRect(x, top + h - bh, x + Math.max(1, bw - 1), top + h, bar);
            }
        }
    }

    // ---- finger circles: where each finger is and how big the game treats it (shown with the touch map) ----

    private final class Fingers extends View {
        private final Paint ring = new Paint(Paint.ANTI_ALIAS_FLAG), dot = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final float[] xs = new float[10], ys = new float[10];
        private int n;

        Fingers(Context c) {
            super(c);
            ring.setStyle(Paint.Style.STROKE);
            ring.setStrokeWidth(Math.max(2, px(2)));
            ring.setColor(Color.argb(220, 80, 220, 255));
            dot.setColor(Color.argb(220, 255, 255, 255));
        }

        void set(MotionEvent e) {
            int a = e.getActionMasked(), idx = e.getActionIndex(), k = 0;
            if (a != MotionEvent.ACTION_UP && a != MotionEvent.ACTION_CANCEL)
                for (int p = 0; p < e.getPointerCount() && k < xs.length; p++) {
                    if (a == MotionEvent.ACTION_POINTER_UP && p == idx) continue;
                    xs[k] = e.getX(p); ys[k] = e.getY(p); k++;
                }
            n = k;
            invalidate();
        }

        @Override
        protected void onDraw(Canvas c) {
            float r = Math.max(px(2), Bridge.radiusView() * getWidth()); // same circle the native hit test uses
            for (int i = 0; i < n; i++) {
                c.drawCircle(xs[i], ys[i], r, ring);
                c.drawCircle(xs[i], ys[i], px(2), dot);
            }
        }
    }

    void onGameTouch(MotionEvent e) {
        if (fingers.getVisibility() == VISIBLE) fingers.set(e);
    }

    // ---- touch sensor map ----

    private final class TouchMap extends View {
        private final Paint on = new Paint(), off = new Paint(), text = new Paint(Paint.ANTI_ALIAS_FLAG);
        private long mask, shown = -1;

        TouchMap(Context c) {
            super(c);
            setBackgroundColor(Color.argb(160, 0, 0, 0));
            on.setColor(Color.rgb(255, 170, 40));
            off.setColor(Color.argb(90, 255, 255, 255));
            text.setColor(Color.WHITE);
            text.setTextSize(px(9));
            text.setTextAlign(Paint.Align.CENTER);
        }

        void update() {
            mask = Bridge.touch();
            if (mask != shown) { shown = mask; invalidate(); }
        }

        @Override
        protected void onDraw(Canvas c) {
            // Rows A, B, C, D, E as the game numbers them: A1 = bit 0 .. E8 = bit 33 (C has two sensors).
            String[] rows = {"A", "B", "C", "D", "E"};
            int[] counts = {8, 8, 2, 8, 8};
            float pad = px(6), cell = (getWidth() - 2 * pad) / 8f, rh = (getHeight() - 2 * pad) / 5f;
            int bit = 0;
            for (int r = 0; r < 5; r++) {
                for (int i = 0; i < counts[r]; i++, bit++) {
                    float x = pad + i * cell, y = pad + r * rh;
                    c.drawRect(x + 1, y + 1, x + cell - 1, y + rh - 1, ((mask >> bit) & 1) != 0 ? on : off);
                    c.drawText(rows[r] + (i + 1), x + cell / 2, y + rh / 2 + px(3), text);
                }
            }
        }
    }
}
