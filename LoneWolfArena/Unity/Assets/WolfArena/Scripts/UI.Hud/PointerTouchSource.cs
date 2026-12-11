// PointerTouchSource (hud lane): the HUD's fingers on a device and in the Editor: the screen's touches (the
// TouchRouter's InputTouchSource) and, as project.godot's input_devices/pointing/emulate_touch_from_mouse, the mouse's
// left button as one more finger (Godot turns it into a touch), on a screen without touches only: where touches come,
// Unity makes a mouse of the first touch too (Input.simulateMouseWithTouches), which would be a second finger, and
// Godot's emulated mouse is never turned back into a touch. UnityEngine.Input (Active Input Handling "Both").
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI.Hud
{
    public sealed class PointerTouchSource : ITouchSource
    {
        /// The mouse's finger id: one no touch screen reports.
        public const int MOUSE_FINGER = 1 << 20;

        readonly InputTouchSource touches = new InputTouchSource();
        bool mouseDown;

        public void Poll(List<FingerSample> into)
        {
            touches.Poll(into);
            if (!Input.mousePresent || Input.touchSupported)
                return;
            Vector2 at = Input.mousePosition;
            if (Input.GetMouseButtonDown(0))
            {
                mouseDown = true;
                into.Add(new FingerSample(MOUSE_FINGER, FingerPhase.Began, at));
            }
            else if (Input.GetMouseButtonUp(0) && mouseDown)
            {
                mouseDown = false;
                into.Add(new FingerSample(MOUSE_FINGER, FingerPhase.Ended, at));
            }
            else if (mouseDown)
            {
                if (Input.GetMouseButton(0))
                {
                    into.Add(new FingerSample(MOUSE_FINGER, FingerPhase.Moved, at));
                }
                else
                {
                    // the button's lift went by unseen (the focus went away): the finger is gone
                    mouseDown = false;
                    into.Add(new FingerSample(MOUSE_FINGER, FingerPhase.Canceled, at));
                }
            }
        }

        public void Dispose()
        {
            touches.Dispose();
        }
    }
}
