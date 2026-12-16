// InputTouchSource (hud lane): the fingers from UnityEngine.Input (Active Input Handling is "Both" since core's STEP 2a),
// the TouchRouter's default source until the Input System's EnhancedTouch (WolfArena.UI.Hud's EnhancedTouchSource) is
// proven on the phone. Input.GetTouch, never Input.touches (that one makes a new array each call).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI
{
    public sealed class InputTouchSource : ITouchSource
    {
        public void Poll(List<FingerSample> into)
        {
            int n = Input.touchCount;
            for (int i = 0; i < n; i++)
                into.Add(Sample(Input.GetTouch(i)));
        }

        /// One of UnityEngine.Input's touches as a finger: its fingerId, phase and position (screen pixels, y up).
        public static FingerSample Sample(Touch touch) => new FingerSample(touch.fingerId, PhaseOf(touch.phase), touch.position);

        public static FingerPhase PhaseOf(TouchPhase phase)
        {
            switch (phase)
            {
                case TouchPhase.Began: return FingerPhase.Began;
                case TouchPhase.Moved: return FingerPhase.Moved;
                case TouchPhase.Stationary: return FingerPhase.Stationary;
                case TouchPhase.Ended: return FingerPhase.Ended;
                case TouchPhase.Canceled: return FingerPhase.Canceled;
                default: throw new ArgumentOutOfRangeException(nameof(phase), phase, "not a UnityEngine.TouchPhase");
            }
        }

        public void Dispose()
        {
        }
    }
}
