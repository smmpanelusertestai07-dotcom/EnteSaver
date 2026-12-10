// TouchRouter (hud lane): the fingers on the screen, routed as hud.gd routes them (scripts/hud.gd at pin 19eeff1:
// _input, _on_down / _on_drag / _on_up and its touch table _touches; HudNet's and HudTeam's _input, which run before
// the HUD's and keep their own fingers). Per finger, Godot's events in Godot's canvas:
//   - a finger that goes down is offered to the handlers in order (Godot calls the _input of a node later in the tree
//     first: HudNet and HudTeam before the HUD); the first that takes it OWNS it: its drags and its lift go to that
//     handler only, wherever the finger travels, until it lifts or its owner lets go (hud.gd: "a finger that starts
//     on a control owns it"). The owner says what the finger does (TouchClaim: hud.gd's {"kind", "id"}), so the
//     stick, the look area and FIRE each follow their own finger at the same time;
//   - a drag is sent only when the finger moved, with how far it moved since its last event (InputEventScreenDrag's
//     position and relative, in canvas units: AddLook gets Godot's numbers);
//   - a lift is canceled when the system took the finger away (InputEventScreenTouch.canceled: a held FIRE lets go
//     without shooting), and a finger the source stops reporting without a lift has been taken away;
//   - a finger that was already down when the router started (a finger held through a scene change) is left alone
//     until it lifts, as Godot's HUD ignores the drags and the lift of a touch index it never saw go down.
// Update runs once a frame, before the owner's per-frame work (Godot delivers the frame's input before _process).
// Per frame nothing is allocated (the tables grow once). A handler may Release, SetSource or Dispose from inside its
// calls; after a SetSource or a Dispose the rest of that poll is dropped (its fingers were the old source's).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI
{
    /// A finger a handler took: hud.gd's _touches[index] ({"kind", "id"}, and for FIRE "start" and "pos").
    public struct TouchClaim
    {
        /// The finger (Godot's touch index).
        public int Index { get; internal set; }
        /// The handler that took it when it went down.
        public ITouchHandler Owner { get; internal set; }
        /// The owner's word for what the finger does (hud.gd: "joy", "look", "fire", "ui", "free").
        public string Kind;
        /// The control it went down on (hud.gd: "fire_r", "joystick", "weapons:0", ...; "" for none).
        public string Id;
        /// Where it went down (canvas).
        public Vector2 Start;
        /// Where it is now (canvas): the router moves it before each TouchDrag.
        public Vector2 Position;
    }

    /// Something with hud.gd's touch _input: the HUD, and the layers over it that are asked first (HudNet, HudTeam).
    public interface ITouchHandler
    {
        /// hud.gd _on_down: a finger went down at `position` (canvas). To take it, fill claim.Kind and claim.Id (Start
        /// and Position are `position`) and return true: its drags and its lift come to this handler only, until it
        /// lifts or the handler lets go of it (TouchRouter.Release). false leaves it to the next handler (Godot: the
        /// event goes on to the next _input, as HudNet's does where it has no button).
        bool TouchDown(int index, Vector2 position, ref TouchClaim claim);

        /// hud.gd _on_drag: the finger moved by `relative` to `position` (claim.Position is `position` already; what
        /// the handler changes in the claim stays).
        void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim);

        /// hud.gd _on_up: the finger lifted; `canceled` when the system took it away. It is out of the table already,
        /// as hud.gd erases it before it looks at what the finger did.
        void TouchUp(int index, bool canceled, TouchClaim claim);
    }

    public sealed class TouchRouter : IDisposable
    {
        const byte DOWN = 1;      // its down went to the handlers: it moves and lifts
        const byte IGNORED = 2;   // it was on the screen before this source's first poll: left alone until it lifts

        struct Finger
        {
            public int Id;
            public byte State;
            public bool Seen;      // reported by this poll
            public Vector2 Last;   // canvas, where its last event put it
        }

        readonly List<FingerSample> samples = new List<FingerSample>(16);
        Finger[] fingers = new Finger[10];
        int fingerCount;
        TouchClaim[] claims = new TouchClaim[10];
        int claimCount;
        ITouchHandler[] handlers = Array.Empty<ITouchHandler>();
        ITouchSource source;
        int generation;           // counts SetSource and Dispose: a poll a handler did one in stops there
        bool primed;              // this source has been polled once
        ITouchHandler downOwner;  // the handler asked about a finger's down right now
        bool downReleased;        // ... and it let go of its fingers meanwhile (hud.gd: SETTINGS releases all)

        /// The router owns `source` (Dispose and SetSource dispose it); null: no fingers until SetSource.
        public TouchRouter(ITouchSource source)
        {
            this.source = source;
        }

        public ITouchSource Source => source;

        /// Fingers held now (each from its down to its lift, owned or not).
        public int FingerCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < fingerCount; i++)
                    if (fingers[i].State == DOWN)
                        n++;
                return n;
            }
        }

        /// The fingers the handlers own, in the order they went down (GDScript's dictionaries keep that order).
        public int ClaimCount => claimCount;

        public TouchClaim ClaimAt(int i)
        {
            if ((uint)i >= (uint)claimCount)
                throw new ArgumentOutOfRangeException(nameof(i));
            return claims[i];
        }

        /// hud.gd _touches.has(index) / _touches[index].
        public bool TryGetClaim(int index, out TouchClaim claim)
        {
            int c = FindClaim(index);
            claim = c >= 0 ? claims[c] : default;
            return c >= 0;
        }

        /// Asked about a finger's down after the handlers there now.
        public void Add(ITouchHandler handler) => Insert(handler, false);

        /// Asked about a finger's down before the handlers there now (Godot: a node later in the tree, whose _input
        /// runs first).
        public void AddFirst(ITouchHandler handler) => Insert(handler, true);

        /// The handler is asked no more; its fingers are forgotten (no TouchUp).
        public void Remove(ITouchHandler handler)
        {
            int at = Array.IndexOf(handlers, handler);
            if (at < 0)
                return;
            var next = new ITouchHandler[handlers.Length - 1];
            Array.Copy(handlers, 0, next, 0, at);
            Array.Copy(handlers, at + 1, next, at, handlers.Length - at - 1);
            handlers = next;
            Release(handler);
        }

        /// hud.gd release_all's _touches.clear(): `owner` lets go of every finger it holds, without a TouchUp. Those
        /// fingers stay on the screen and nobody gets their drags or their lift; one that goes down again starts over.
        /// Called while `owner` decides about a finger's down, it lets go of that finger too.
        public void Release(ITouchHandler owner)
        {
            if (owner == null)
                return;
            if (ReferenceEquals(owner, downOwner))
                downReleased = true;
            int keep = 0;
            for (int i = 0; i < claimCount; i++)
                if (!ReferenceEquals(claims[i].Owner, owner))
                    claims[keep++] = claims[i];
            for (int i = keep; i < claimCount; i++)
                claims[i] = default;
            claimCount = keep;
        }

        /// Takes the fingers from `next` from now on (the Input System's once it is proven on the phone). The fingers
        /// held now lift as canceled; those already on the screen in the new source's first poll are left alone until
        /// they lift. The old source is disposed.
        public void SetSource(ITouchSource next)
        {
            if (ReferenceEquals(next, source))
                return;
            var old = source;
            // The new source first: a handler that sets a source again in one of the lifts below sets it after this.
            source = next;
            generation++;
            primed = false;
            CancelFingers();
            if (old != null && !ReferenceEquals(old, source))
                old.Dispose();
        }

        /// One frame: polls the source and sends each finger's events to its owner, in the source's order.
        public void Update(in CanvasSpace space)
        {
            int polled = generation;
            samples.Clear();
            source?.Poll(samples);
            for (int i = 0; i < fingerCount; i++)
                fingers[i].Seen = false;
            for (int s = 0; s < samples.Count; s++)
            {
                Apply(samples[s], space);
                // A handler changed the source or disposed the router: the rest of this poll is not the table's now.
                if (generation != polled)
                    return;
            }
            // A finger the poll left out has gone without a lift (the app lost the focus): the system took it away.
            for (int i = 0; i < fingerCount;)
            {
                if (fingers[i].Seen)
                {
                    i++;
                    continue;
                }
                byte state = fingers[i].State;
                int id = fingers[i].Id;
                RemoveFingerAt(i);
                if (state == DOWN)
                {
                    Up(id, true);
                    // ... as above: a new source's first poll is still a first poll (its held fingers are not ours).
                    if (generation != polled)
                        return;
                }
            }
            primed = true;
        }

        /// The source is disposed and every finger forgotten (no TouchUp: the handlers are going too).
        public void Dispose()
        {
            var old = source;
            source = null;
            generation++;
            fingerCount = 0;
            Array.Clear(fingers, 0, fingers.Length);
            claimCount = 0;
            Array.Clear(claims, 0, claims.Length);
            handlers = Array.Empty<ITouchHandler>();
            old?.Dispose();
        }

        void Apply(in FingerSample sample, in CanvasSpace space)
        {
            int id = sample.Id;
            int i = FindFinger(id);
            Vector2 pos = space.ToCanvas(sample.Position);
            switch (sample.Phase)
            {
                case FingerPhase.Began:
                    if (i >= 0)
                    {
                        // A new touch on a finger still held: its lift never came (the source lost it).
                        byte state = fingers[i].State;
                        RemoveFingerAt(i);
                        if (state == DOWN)
                            Up(id, true);
                    }
                    AddFinger(id, DOWN, pos);
                    Down(id, pos);
                    break;
                case FingerPhase.Moved:
                case FingerPhase.Stationary:
                    if (i < 0)
                    {
                        // Down before this source's first poll, or a down the source never reported: not ours.
                        AddFinger(id, IGNORED, pos);
                        break;
                    }
                    fingers[i].Seen = true;
                    // Godot sends a drag only for a touch that moved (its Android input skips a pointer whose position
                    // did not change), with the move since that touch's last event.
                    if (fingers[i].State == DOWN && pos != fingers[i].Last)
                    {
                        Vector2 rel = pos - fingers[i].Last;
                        fingers[i].Last = pos;
                        Drag(id, pos, rel);
                    }
                    break;
                case FingerPhase.Ended:
                case FingerPhase.Canceled:
                    bool canceled = sample.Phase == FingerPhase.Canceled;
                    if (i >= 0)
                    {
                        byte state = fingers[i].State;
                        RemoveFingerAt(i);
                        if (state == DOWN)
                            Up(id, canceled);
                    }
                    else if (primed)
                    {
                        // It went down and lifted between two polls: Godot still gets the touch's down and its lift.
                        // (Before the first poll it may have gone down before this source: not ours.)
                        Down(id, pos);
                        Up(id, canceled);
                    }
                    break;
            }
        }

        void Down(int index, Vector2 pos)
        {
            var asked = handlers;   // a handler added or removed meanwhile counts from the next finger
            int polled = generation;
            for (int h = 0; h < asked.Length; h++)
            {
                var handler = asked[h];
                var claim = new TouchClaim { Index = index, Owner = handler, Kind = "", Id = "", Start = pos, Position = pos };
                bool took;
                downOwner = handler;
                downReleased = false;
                try
                {
                    took = handler.TouchDown(index, pos, ref claim);
                }
                catch (Exception e)
                {
                    // A handler's error loses that call only, as a script error in a Godot _input does: the next
                    // handler is asked.
                    Debug.LogException(e);
                    took = false;
                }
                finally
                {
                    downOwner = null;
                }
                // The handler set another source or disposed the router: the finger was the old source's, and it was
                // lifted with the rest of them.
                if (generation != polled)
                    return;
                if (!took)
                    continue;
                if (!downReleased)
                {
                    claim.Index = index;
                    claim.Owner = handler;
                    if (claimCount == claims.Length)
                        Array.Resize(ref claims, claims.Length * 2);
                    claims[claimCount++] = claim;
                }
                return;
            }
        }

        void Drag(int index, Vector2 pos, Vector2 rel)
        {
            int c = FindClaim(index);
            if (c < 0)
                return;     // nobody took it, or its owner let go of it
            claims[c].Position = pos;
            var claim = claims[c];
            var owner = claim.Owner;
            try
            {
                owner.TouchDrag(index, pos, rel, ref claim);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return;
            }
            // What the owner changed stays, unless it let go of the finger meanwhile.
            c = FindClaim(index);
            if (c >= 0 && ReferenceEquals(claims[c].Owner, owner))
            {
                claim.Index = index;
                claim.Owner = owner;
                claims[c] = claim;
            }
        }

        void Up(int index, bool canceled)
        {
            int c = FindClaim(index);
            if (c < 0)
                return;
            var claim = claims[c];
            RemoveClaimAt(c);
            try
            {
                claim.Owner.TouchUp(index, canceled, claim);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        /// Every held finger lifts as canceled; the table starts empty.
        void CancelFingers()
        {
            while (fingerCount > 0)
            {
                byte state = fingers[0].State;
                int id = fingers[0].Id;
                RemoveFingerAt(0);
                if (state == DOWN)
                    Up(id, true);
            }
        }

        void Insert(ITouchHandler handler, bool first)
        {
            if (handler == null)
                throw new ArgumentNullException(nameof(handler));
            if (Array.IndexOf(handlers, handler) >= 0)
                return;
            var next = new ITouchHandler[handlers.Length + 1];
            Array.Copy(handlers, 0, next, first ? 1 : 0, handlers.Length);
            next[first ? 0 : handlers.Length] = handler;
            handlers = next;
        }

        int FindFinger(int id)
        {
            for (int i = 0; i < fingerCount; i++)
                if (fingers[i].Id == id)
                    return i;
            return -1;
        }

        void AddFinger(int id, byte state, Vector2 pos)
        {
            if (fingerCount == fingers.Length)
                Array.Resize(ref fingers, fingers.Length * 2);
            fingers[fingerCount++] = new Finger { Id = id, State = state, Seen = true, Last = pos };
        }

        void RemoveFingerAt(int i)
        {
            fingerCount--;
            if (i < fingerCount)
                Array.Copy(fingers, i + 1, fingers, i, fingerCount - i);
            fingers[fingerCount] = default;
        }

        int FindClaim(int index)
        {
            for (int c = 0; c < claimCount; c++)
                if (claims[c].Index == index)
                    return c;
            return -1;
        }

        void RemoveClaimAt(int c)
        {
            claimCount--;
            if (c < claimCount)
                Array.Copy(claims, c + 1, claims, c, claimCount - c);
            claims[claimCount] = default;
        }
    }
}
