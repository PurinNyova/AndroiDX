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
import android.view.Gravity;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.io.File;
import java.io.FileOutputStream;
import java.util.ArrayList;
import java.util.List;

/**
 * Pre-start screen: pick the game data folder, then start Unity. The chosen path is written to
 * <app files>/data_root.txt, which PortPaths.ResolveRoot reads first.
 */
public class LauncherActivity extends Activity {
    static final String MARKER = "Sinmai_Data";
    private LinearLayout list;
    private TextView status;
    private EditText custom;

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
        prefs().edit().putString("root", path).apply();
        try (FileOutputStream f = new FileOutputStream(new File(getFilesDir(), "data_root.txt"))) {
            f.write(path.getBytes("UTF-8"));
        } catch (Exception e) {
            status.setText("Cannot save choice: " + e);
            return;
        }
        startActivity(new Intent(this, com.unity3d.player.UnityPlayerActivity.class));
        finish();
    }
}
