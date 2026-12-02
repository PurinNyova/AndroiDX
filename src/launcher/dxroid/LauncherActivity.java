// SPDX-License-Identifier: GPL-3.0-only
package dxroid;

import android.app.Activity;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Color;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.provider.Settings;
import android.text.InputType;
import android.view.Gravity;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

/**
 * Pre-start screen: pick the game data folder, then start Unity. The chosen path is written to
 * <app files>/data_root.txt, which PortPaths.ResolveRoot reads first.
 */
public class LauncherActivity extends Activity {
    static final String MARKER = "Sinmai_Data";
    static final String NET_INI = "network.ini";
    private LinearLayout list;
    private TextView status;
    private EditText custom, server, accessCode, keychip;

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(48, 96, 48, 48);
        root.setBackgroundColor(Color.rgb(20, 20, 28));

        TextView title = text("DXRoid: choose game data folder", 24);
        root.addView(title);
        status = text("", 14);
        root.addView(status);

        Button access = new Button(this);
        access.setText("Grant \"All files access\" (needed for folders outside the app)");
        access.setOnClickListener(v -> requestAllFiles());
        root.addView(access);

        // Online play: saved into <data folder>/network.ini on start. Empty server = offline.
        // Above the folder list because tapping a folder starts the game immediately.
        String[] net = readNet(new File(prefs().getString("root", ""), NET_INI));
        root.addView(text("Online server (optional, empty = offline). ALL.Net + Aime host, e.g. 192.168.1.90", 14));
        server = field(net[0], InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        root.addView(server);
        root.addView(text("Access code (20 digits, the card the CARD button taps)", 14));
        accessCode = field(net[1], InputType.TYPE_CLASS_NUMBER);
        root.addView(accessCode);
        root.addView(text("Keychip (optional, e.g. A69E-01A88888888; servers like AquaNet link it to your account)", 14));
        keychip = field(net[2], InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS);
        root.addView(keychip);

        list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        root.addView(list);

        root.addView(text("Or type a path:", 14));
        custom = new EditText(this);
        custom.setTextColor(Color.WHITE);
        custom.setSingleLine(true);
        custom.setText(prefs().getString("root", ""));
        root.addView(custom);
        Button go = new Button(this);
        go.setText("Start with this path");
        go.setOnClickListener(v -> start(custom.getText().toString().trim()));
        root.addView(go);

        setContentView(root);
    }

    @Override
    protected void onResume() {
        super.onResume();
        refresh();
    }

    private TextView text(String s, int sp) {
        TextView t = new TextView(this);
        t.setText(s);
        t.setTextSize(sp);
        t.setTextColor(Color.WHITE);
        t.setPadding(0, 16, 0, 16);
        return t;
    }

    private EditText field(String value, int type) {
        EditText e = new EditText(this);
        e.setTextColor(Color.WHITE);
        e.setSingleLine(true);
        e.setInputType(type);
        e.setText(value);
        return e;
    }

    // network.ini keys the start screen edits, in field order.
    static final String[] NET_KEYS = {"Server", "AccessCode", "Keychip"};

    private static String[] readNet(File ini) {
        String[] out = {"", "", ""};
        if (!ini.isFile()) return out;
        try {
            for (String line : Files.readAllLines(ini.toPath(), StandardCharsets.UTF_8)) {
                int k = netKey(line);
                if (k >= 0) out[k] = line.substring(line.indexOf('=') + 1).trim();
            }
        } catch (Exception ignored) { }
        return out;
    }

    private static int netKey(String line) {
        int eq = line.indexOf('=');
        String key = eq > 0 ? line.substring(0, eq).trim() : "";
        for (int i = 0; i < NET_KEYS.length; i++) if (NET_KEYS[i].equalsIgnoreCase(key)) return i;
        return -1;
    }

    // Replaces the NET_KEYS lines and keeps every other line (comments etc.). No lines left = file removed.
    static void writeNet(File ini, String... values) throws IOException {
        List<String> lines = new ArrayList<>();
        if (ini.isFile())
            for (String line : Files.readAllLines(ini.toPath(), StandardCharsets.UTF_8))
                if (netKey(line) < 0) lines.add(line);
        for (int i = 0; i < NET_KEYS.length; i++)
            if (!values[i].isEmpty()) lines.add(NET_KEYS[i] + "=" + values[i]);
        if (lines.isEmpty()) { ini.delete(); return; }
        Files.write(ini.toPath(), lines, StandardCharsets.UTF_8);
    }

    private SharedPreferences prefs() { return getSharedPreferences("dxroid", MODE_PRIVATE); }

    private boolean allFiles() {
        return Build.VERSION.SDK_INT < 30 || Environment.isExternalStorageManager();
    }

    private void requestAllFiles() {
        if (Build.VERSION.SDK_INT < 30) {
            requestPermissions(new String[]{"android.permission.READ_EXTERNAL_STORAGE", "android.permission.WRITE_EXTERNAL_STORAGE"}, 1);
            return;
        }
        try {
            startActivity(new Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:" + getPackageName())));
        } catch (Exception e) {
            startActivity(new Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION));
        }
    }

    // Candidate roots: <volume>/DXRoid on every mounted volume, plus the app's own folder on each.
    private List<String> candidates() {
        List<String> out = new ArrayList<>();
        for (File d : getExternalFilesDirs(null)) {
            if (d == null) continue;
            String p = d.getAbsolutePath();
            int i = p.indexOf("/Android/data/");
            if (i > 0) out.add(p.substring(0, i) + "/DXRoid");
            out.add(p + "/game");
        }
        return out;
    }

    private void refresh() {
        status.setText(allFiles() ? "All files access: granted" : "All files access: NOT granted (only app folders are readable)");
        list.removeAllViews();
        list.addView(text("Detected folders (tap to start):", 14));
        for (String c : candidates()) {
            boolean ok = new File(c, MARKER).isDirectory();
            Button btn = new Button(this);
            btn.setGravity(Gravity.START);
            btn.setAllCaps(false);
            btn.setText((ok ? "[found] " : "[empty] ") + c);
            btn.setEnabled(ok);
            btn.setOnClickListener(v -> start(c));
            list.addView(btn);
        }
    }

    private void start(String path) {
        if (path.isEmpty() || !new File(path, MARKER).isDirectory()) {
            status.setText("No " + MARKER + " folder in: " + path + (allFiles() ? "" : " (grant All files access?)"));
            return;
        }
        String host = server.getText().toString().trim();
        String code = accessCode.getText().toString().trim();
        if (!code.isEmpty() && !code.matches("[0-9]{20}")) {
            status.setText("Access code must be exactly 20 digits (or empty)");
            return;
        }
        String chip = keychip.getText().toString().trim().toUpperCase(Locale.ROOT);
        // Servers match the first 11 characters (segatools' short serial); AquaNet shows 15 as XXXX-XXXXXXXXXXX.
        if (!chip.isEmpty() && !chip.replace("-", "").matches("[A-Z0-9]{11,15}")) {
            status.setText("Keychip must be 11-15 letters/digits, e.g. A69E-01A88888888 (or empty)");
            return;
        }
        prefs().edit().putString("root", path).apply();
        try (FileOutputStream f = new FileOutputStream(new File(getFilesDir(), "data_root.txt"))) {
            f.write(path.getBytes("UTF-8"));
        } catch (Exception e) {
            status.setText("Cannot save choice: " + e);
            return;
        }
        try {
            writeNet(new File(path, NET_INI), host, code, chip);
        } catch (Exception e) {
            status.setText("Cannot save " + NET_INI + ": " + e);
            return;
        }
        startActivity(new Intent(this, GameActivity.class));
        finish();
    }
}
