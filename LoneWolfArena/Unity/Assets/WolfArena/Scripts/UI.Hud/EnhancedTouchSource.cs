// EnhancedTouchSource (hud lane): the TouchRouter's fingers from the Input System's EnhancedTouch (PLAN 2.4: the HUD's
// touch moves there and it becomes the default source once it is proven on the phone; until then InputTouchSource,
// UnityEngine.Input). The router turns either source into the same events. It lives in WolfArena.UI.Hud, the HUD's
// assembly, which references Unity.InputSystem (WolfArena.UI does not).
// EnhancedTouch.Touch.activeTouches is the frame's view: every touch on the screen (Stationary when it did not move),
// a touch that began this frame Began even if it also moved or lifted (its move or lift comes in the next frame), one
// that lifted Ended or Canceled for one frame, and a lifted touch before a new one on the same finger. The finger's
// index (the touchscreen's touch slot) is the touch index the router hands on.
using System.Collections.Generic;
using UnityEngine.InputSystem.EnhancedTouch;
using ETouch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using InputTouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace WolfArena.UI.Hud
{
    public sealed class EnhancedTouchSource : ITouchSource
    {
        bool enabled;

        /// Turns EnhancedTouch on (EnhancedTouchSupport counts: each source turns it off again once, on Dispose).
        public EnhancedTouchSource()
        {
            EnhancedTouchSupport.Enable();
            enabled = true;
        }

        public void Poll(List<FingerSample> into)
        {
            if (!enabled)
                return;
            var touches = ETouch.activeTouches;
            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                if (PhaseOf(touch.phase, out var phase))
                    into.Add(new FingerSample(touch.finger.index, phase, touch.screenPosition));
            }
        }

        /// The Input System's touch phase as a finger's (None, no touch at all: false).
        public static bool PhaseOf(InputTouchPhase phase, out FingerPhase finger)
        {
            switch (phase)
            {
                case InputTouchPhase.Began: finger = FingerPhase.Began; return true;
                case InputTouchPhase.Moved: finger = FingerPhase.Moved; return true;
                case InputTouchPhase.Stationary: finger = FingerPhase.Stationary; return true;
                case InputTouchPhase.Ended: finger = FingerPhase.Ended; return true;
                case InputTouchPhase.Canceled: finger = FingerPhase.Canceled; return true;
                default: finger = default; return false;
            }
        }

        public void Dispose()
        {
            if (!enabled)
                return;
            enabled = false;
            EnhancedTouchSupport.Disable();
        }
    }
}
