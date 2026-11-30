// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Reflection;
using DB;
using Manager;
using UnityEngine;

namespace PortRuntime
{
    /// <summary>
    /// Android touch → the game's own dummy touch panel (MouseTouchPanel sensor polygons, mai2.ini DummyTouchPanel=1)
    /// and the 8 ring buttons. Also lays the camera out to show only the 1P monitor.
    /// </summary>
    public static class PortInput
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static int _frame = -1;
        private static ulong _touch;
        private static bool _select;
        private static KeyCode[] _buttonKeys;
        private static KeyCode _selectKey;
        private static ulong _lastTouch;
        private static bool _lastSelect;
        private static int _traced;

        // Patched in before InputManager.UpdateTouchPanel() in GameMain.Update; dummy-panel mode logs TpNow and clears it.
        public static void Update()
        {
            Sample();
            InputManager.TpNow[0] |= _touch;
            if (_select && _traced < 40)
            {
                _traced++;
                var op = MAI2.Util.Singleton<OperationManager>.Instance;
                UnityEngine.Debug.Log("[PortInput] gate selDown=" + InputManager.GetButtonDown(0, InputManager.ButtonSetting.Select)
                    + " anyDown=" + InputManager.IsButtonDown() + " coinOk=" + op.IsCoinAcceptable() + " loginOff=" + op.IsLoginDisable()
                    + " closed=" + op.IsClosed() + " reboot=" + op.IsRebootNeeded());
            }
        }

        // Replaces the body of DebugInput.GetKey (a release stub returning false); JvsSwitch.Execute polls each
        // button's substitute key there. A1..A8 double as buttons 1..8, as on touch-only setups.
        public static bool GetKey(KeyCode key)
        {
            Sample();
            if (_buttonKeys != null && key == _selectKey) return _select;
            if (_buttonKeys != null)
                for (int i = 0; i < 8; i++)
                    if (_buttonKeys[i] == key) return ((_touch >> i) & 1) != 0;
            return false;
        }

        private static void Sample()
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            _touch = 0;
            _select = false;
            var panel = InputManager.MouseTouchPanel[0];
            if (panel == null) return; // registered in MouseTouchPanel.Start
            if (_buttonKeys == null) LayOut();
            // shortcut: one sensor per finger (its centre point); add a contact radius if slides feel sticky.
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                InputManager.TouchPanelArea area;
                // Ended still counts for this frame, so taps shorter than a frame are not lost.
                if (t.phase == TouchPhase.Canceled) continue;
                if (panel.IsInside(t.position, out area) && area < InputManager.TouchPanelArea.Blank)
                    _touch |= 1UL << (int)area;
                // The cabinet's Select button sits above the screen; on a phone, the sub-monitor (top ~23%) is it.
                else if (Camera.main.ScreenToViewportPoint(t.position).y > 0.77f)
                    _select = true;
            }
            // shortcut: bring-up trace of input changes (first 40); remove with the logging patch before release.
            if ((_touch != _lastTouch || _select != _lastSelect) && _traced++ < 40)
                UnityEngine.Debug.Log("[PortInput] touch=0x" + _touch.ToString("x9") + " select=" + _select
                    + " mecha=" + IO.MechaManager.IsInitialized
                    + " jvsSelect=" + (IO.MechaManager.IsInitialized && IO.MechaManager.Jvs.GetRawState(JvsButtonID.Select_1P)));
            _lastTouch = _touch; _lastSelect = _select;
        }

        private static void LayOut()
        {
            _buttonKeys = new KeyCode[8];
            for (int i = 0; i < 8; i++)
                _buttonKeys[i] = (KeyCode)KeyCodeIDEnum.GetValue(JvsButtonIDEnum.GetSubstituteKey(JvsButtonID.Button1_1P + i));
            _selectKey = (KeyCode)KeyCodeIDEnum.GetValue(JvsButtonIDEnum.GetSubstituteKey(JvsButtonID.Select_1P));

            // The scene centres the camera between both 1080x1920 monitors; show only 1P (x=-540), letterboxed.
            var cam = Camera.main;
            var p = cam.transform.position; p.x = -540f; cam.transform.position = p;
            float target = 1080f / 1920f, a = (float)Screen.width / Screen.height;
            cam.rect = a > target ? new Rect((1 - target / a) / 2, 0, target / a, 1) : new Rect(0, 0, 1, a / target);

            // MeshButton.Awake baked the sensor polygons to screen space with the old camera; bake them again.
            var list = typeof(MouseTouchPanel).GetField("buttonList", Any);
            var awake = typeof(MeshButton).GetMethod("Awake", Any);
            foreach (var mp in InputManager.MouseTouchPanel)
                if (mp != null)
                    foreach (var b in (List<MeshButton>)list.GetValue(mp)) awake.Invoke(b, null);
            UnityEngine.Debug.Log("[PortInput] 1P layout " + Screen.width + "x" + Screen.height + " rect=" + cam.rect + " keys=" + string.Join(",", _buttonKeys));
        }
    }
}
