// ScriptedTouchSource (hud lane): fingers moved by code, for tests of the TouchRouter and of what the HUD does with
// scripted fingers. It reports them as UnityEngine.Input reports real ones, one poll per frame: a finger that went
// down this frame is Began (where it is at the poll, even if it also moved), one that moved is Moved, one that lifted
// is Ended or Canceled once and then gone, every other finger on the screen is Stationary. Positions are screen
// pixels (Unity's: y up); CanvasSpace.ToScreen puts a finger on a canvas point.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace WolfArena.UI
{
    public sealed class ScriptedTouchSource : ITouchSource
    {
        struct Finger
        {
            public int Id;
            public FingerPhase Phase;
            public Vector2 Position;
            public bool Lost;
        }

        // In report order; a finger that lifted and went down again in one frame has two entries, the lift first.
        readonly List<Finger> fingers = new List<Finger>(10);

        /// Frames polled so far.
        public int Polls { get; private set; }
        public bool Disposed { get; private set; }

        /// The finger touches the screen at `position` this frame. A finger still held gets a new touch without a lift
        /// (a source that lost the lift).
        public void Down(int id, Vector2 position)
        {
            var f = new Finger { Id = id, Phase = FingerPhase.Began, Position = position };
            int i = Find(id);
            if (i >= 0 && !Ending(fingers[i]))
                fingers[i] = f;
            else
                fingers.Add(f);
        }

        /// The finger moves to `position` this frame (a finger that went down this frame stays Began).
        public void Move(int id, Vector2 position)
        {
            int i = Held(id);
            var f = fingers[i];
            if (f.Phase != FingerPhase.Began)
                f.Phase = FingerPhase.Moved;
            f.Position = position;
            fingers[i] = f;
        }

        /// The finger lifts this frame, where it is. One that went down this frame too is reported Ended only (a tap
        /// between two polls).
        public void Up(int id) => End(id, FingerPhase.Ended);

        /// The system takes the finger away this frame (an app switch, the notification shade).
        public void Cancel(int id) => End(id, FingerPhase.Canceled);

        /// From this frame on the finger is no longer reported, without a lift (the source lost it).
        public void Lose(int id)
        {
            int i = Held(id);
            var f = fingers[i];
            f.Lost = true;
            fingers[i] = f;
        }

        /// Whether the finger is on the screen (reported this frame and not lifting).
        public bool IsDown(int id)
        {
            int i = Find(id);
            return i >= 0 && !Ending(fingers[i]);
        }

        public void Poll(List<FingerSample> into)
        {
            for (int i = 0; i < fingers.Count; i++)
                if (!fingers[i].Lost)
                    into.Add(new FingerSample(fingers[i].Id, fingers[i].Phase, fingers[i].Position));
            // The next frame: lifted and lost fingers are gone, the others hold still until they move.
            for (int i = fingers.Count - 1; i >= 0; i--)
            {
                var f = fingers[i];
                if (Ending(f))
                {
                    fingers.RemoveAt(i);
                    continue;
                }
                f.Phase = FingerPhase.Stationary;
                fingers[i] = f;
            }
            Polls++;
        }

        public void Dispose()
        {
            Disposed = true;
        }

        static bool Ending(in Finger f) => f.Lost || f.Phase == FingerPhase.Ended || f.Phase == FingerPhase.Canceled;

        void End(int id, FingerPhase phase)
        {
            int i = Held(id);
            var f = fingers[i];
            f.Phase = phase;
            fingers[i] = f;
        }

        /// The finger's latest entry, which must be on the screen.
        int Held(int id)
        {
            int i = Find(id);
            if (i < 0 || Ending(fingers[i]))
                throw new InvalidOperationException("finger " + id.ToString(CultureInfo.InvariantCulture) + " is not down");
            return i;
        }

        /// The finger's latest entry (-1: none).
        int Find(int id)
        {
            for (int i = fingers.Count - 1; i >= 0; i--)
                if (fingers[i].Id == id)
                    return i;
            return -1;
        }
    }
}
