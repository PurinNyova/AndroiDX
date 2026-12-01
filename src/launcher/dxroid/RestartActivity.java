// SPDX-License-Identifier: GPL-3.0-only
package dxroid;

import android.app.Activity;
import android.content.Intent;
import android.os.Bundle;
import android.os.Process;
import java.io.File;

/**
 * Runs in its own process (":restart"). Waits for the game process to exit, then starts the game again, so
 * "Restart" in the overlay menu is a real cold start. It's in the foreground, so Android allows the launch.
 */
public class RestartActivity extends Activity {
    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        int pid = getIntent().getIntExtra("pid", -1);
        new Thread(() -> {
            if (pid > 0) {
                Process.killProcess(pid);
                for (int i = 0; i < 50 && new File("/proc/" + pid).exists(); i++) {
                    try { Thread.sleep(100); } catch (InterruptedException ignored) { }
                }
            }
            runOnUiThread(() -> {
                startActivity(new Intent(this, GameActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK));
                finish();
                Process.killProcess(Process.myPid());
            });
        }, "dxroid-restart").start();
    }
}
