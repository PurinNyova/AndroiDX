// SPDX-License-Identifier: GPL-3.0-only
package dxroid;

import android.os.Bundle;
import android.view.ViewGroup;
import android.view.WindowManager;
import com.unity3d.player.UnityPlayerActivity;

/** The Unity player with the DXRoid overlay menu (floating button) on top. */
public class GameActivity extends UnityPlayerActivity {
    private Overlay overlay;

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        overlay = new Overlay(this);
        addContentView(overlay, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        keepScreenOn(overlay.prefs().getBoolean("keepScreenOn", true));
    }

    void keepScreenOn(boolean on) {
        if (on) getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
    }

    @Override
    protected void onDestroy() {
        if (overlay != null) overlay.stop();
        super.onDestroy();
    }
}
