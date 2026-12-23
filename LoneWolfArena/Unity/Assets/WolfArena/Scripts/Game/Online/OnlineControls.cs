// online lane: Assets/WolfArena/Scripts/Game/Online/OnlineControls.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The player's controls in an online match until the HUD drives it (the hud lane's HUD binds IPlayerControls, the
// offline Player's; the online match has no Player: its input is MatchSession.Wish, Godot's units and radians). The
// fingers as the TRAINING GROUND's TempTouchDriver reads them (UnityEngine.Input, Active Input Handling "Both": PLAN
// 2.4; Godot's places: pixels from the top left, a drag's y down), with its hud.gd numbers and player.gd's look:
//   - a finger going down in the stick's zone (hud.gd _in_joy_zone with the dynamic joystick: the left 40 % of the
//     screen below its top 34 %) is the floating move stick (TempTouchDriver.Stick: its base kept in the zone, its ring
//     HudLayout's default joystick size, still under 0.12 of the ring, the base following a finger past FLOAT_REACH,
//     and the sprint of run mode MIXED: pushed forward past the ring for 0.12 s locks SPRINT until the push falls under
//     0.85 or turns off forward: hud.gd _update_movement);
//   - any other finger is a look stroke (player.gd look_begin, add_look, look_end): its rate follows the finger's
//     distance from where it went down (LOOK.curve: Player.LookTravel, as player.gd _stroke_rate), at the General
//     sensitivity setting (sens_general: Player.LookDegPerPx), the pitch at LOOK.pitch of the yaw's rate, kept to
//     PITCH_MIN .. PITCH_MAX (Player.Look);
//   - a finger this frame's poll leaves out is up, as the HUD's TouchRouter has it: the app sent to the background, a call or
//     the screen turned off takes the fingers away without a lift (no Ended, no Canceled), and the stick or the stroke lets
//     go in that same frame; a new touch with a held finger's id is a new finger (its old one's lift never came);
//   - in the Editor the mouse with its left button held is one more finger, W A S D move at a full push over the stick
//     (player.gd _keyboard_fallback) with SHIFT to sprint, and SPACE jumps (a press).
// No button on the screen yet (JUMP, FIRE and the rest are the HUD's). It writes Wish's stick, look and SPRINT each
// frame before MatchSession's Update reads them (DefaultExecutionOrder); a new round's reset (MatchSession.RoundReset)
// turns Wish's look itself, and a stroke goes on from there. Allocates nothing per frame.
using System;
using UnityEngine;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// The player's controls in an online match (see the file's head).
    [DefaultExecutionOrder(-100)]
    public sealed class OnlineControls : MonoBehaviour
    {
        const int MouseFinger = int.MinValue;

        /// The match this drives (TeamArenaNetEntry sets it).
        public MatchSession Session;

        TempTouchDriver.Stick stick;
        int stickFinger;
        bool lookHeld;
        int lookFinger;
        Vector2 stroke;                 // player.gd _stroke: the look finger from where it went down (screen heights)
        bool stickSeen, lookSeen;       // this frame's poll has the finger
        Vector2 lastMouse;

        /// The screen's fingers of a frame (UnityEngine.Input's touches; the tests put their own).
        public Func<int> TouchCount = () => Input.touchCount;
        public Func<int, Touch> TouchAt = Input.GetTouch;

        /// The move stick's state (for the tests).
        public TempTouchDriver.Stick MoveStick => stick;

        /// A look stroke is down (for the tests).
        public bool LookHeld => lookHeld;

        void Update()
        {
            if (Session == null)
                return;
            var vs = new Vector2(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            var inset = new Vector2(safe.xMin, Mathf.Max(vs.x - safe.xMax, 0f));
            stickSeen = lookSeen = false;
            int fingers = TouchCount();
            for (int i = 0; i < fingers; i++)
            {
                Touch t = TouchAt(i);
                Finger(t.fingerId, t.phase, new Vector2(t.position.x, vs.y - t.position.y),
                    new Vector2(t.deltaPosition.x, -t.deltaPosition.y), vs, inset);
            }
            if (Application.isEditor)
                EditorMouse(vs, inset);
            LostFingers();
            Step(Time.deltaTime);
            if (Application.isEditor)
                Keyboard();
        }

        /// <summary>
        /// One finger's event (Godot's places: `pos` pixels from the top left, `rel` the drag since the last event with
        /// y down) on a screen `vs` with the safe area's left and right insets `inset`: hud.gd _on_down's stick zone,
        /// else a look stroke; the stick's drag or the stroke's look; its end.
        /// </summary>
        public void Finger(int id, TouchPhase phase, Vector2 pos, Vector2 rel, Vector2 vs, Vector2 inset)
        {
            if (Session == null)
                return;
            switch (phase)
            {
                case TouchPhase.Began:
                    Lift(id);                       // (a held finger's id again: the lift of the one before never came)
                    if (!stick.Held && TempTouchDriver.InJoyZone(pos, vs))
                    {
                        stickFinger = id;
                        stickSeen = true;
                        stick.Start(pos, vs, TempTouchDriver.StickRadius(vs, inset));
                    }
                    else if (!lookHeld)
                    {
                        lookFinger = id;
                        lookHeld = lookSeen = true;
                        stroke = Vector2.zero;
                    }
                    break;
                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (stick.Held && id == stickFinger)
                    {
                        stickSeen = true;
                        stick.Drag(pos, TempTouchDriver.StickRadius(vs, inset));
                    }
                    else if (lookHeld && id == lookFinger)
                    {
                        lookSeen = true;
                        if (rel != Vector2.zero)
                            Look(rel, vs.y);
                    }
                    break;
                default:
                    Lift(id);
                    break;
            }
        }

        // finger `id` is up: the stick or the stroke it held lets go
        void Lift(int id)
        {
            if (stick.Held && id == stickFinger)
                stick.Release();
            else if (lookHeld && id == lookFinger)
                lookHeld = false;
        }

        // a held finger that is not in this frame's poll is up (TouchRouter: a touch can vanish without Ended or Canceled, as
        // when the app goes to the background)
        void LostFingers()
        {
            if (stick.Held && !stickSeen)
                stick.Release();
            if (lookHeld && !lookSeen)
                lookHeld = false;
        }

        /// <summary>
        /// One frame of `delta` seconds of hud.gd _update_movement: the stick's move into Wish's stick, and SPRINT held
        /// while the sprint lock wants it (set_sprint(true) every such frame, false after).
        /// </summary>
        public void Step(float delta)
        {
            if (Session == null)
                return;
            Vector2 move = stick.Update(delta, true, out bool sprintOn, out _);
            Session.Wish.MoveX = move.x;
            Session.Wish.MoveY = move.y;
            SetSprint(sprintOn);
        }

        // player.gd add_look for a look stroke of `rel` pixels (y down) on a view `viewHeight` pixels high: the General
        // sensitivity's rate, at LOOK.curve's share for the finger's way from where it went down.
        void Look(Vector2 rel, float viewHeight)
        {
            float vh = Mathf.Max(viewHeight, 1f);
            double degPerPx = Player.LookDegPerPx(vh, Player.Setting("sens_general", Player.SENS_GENERAL_DEFAULT));
            double rate = StrokeRate(rel / vh);
            Player.Look(ref Session.Wish.Yaw, ref Session.Wish.Pitch, rel, degPerPx, rate);
        }

        // player.gd _stroke_rate() of the look stroke: the rate (a share of the full one) of a move (screen heights) that
        // takes the finger from one distance from where it went down to another, exact for any size of move.
        double StrokeRate(Vector2 move)
        {
            Vector2 from = stroke;
            Vector2 to = from + move;
            stroke = to;
            double d0 = from.magnitude;
            double d1 = to.magnitude;
            if (Math.Abs(d1 - d0) < 1e-5)
                return (Player.LookTravel(d0 + 0.001) - Player.LookTravel(Math.Max(d0 - 0.001, 0.0))) / (0.001 + Math.Min(d0, 0.001));
            return (Player.LookTravel(d1) - Player.LookTravel(d0)) / (d1 - d0);
        }

        void SetSprint(bool on)
        {
            if (on)
                Session.Wish.Held |= MatchButtons.Sprint;
            else
                Session.Wish.Held = (ushort)(Session.Wish.Held & ~MatchButtons.Sprint);
        }

        // The Editor: the mouse's left button is a finger.
        void EditorMouse(Vector2 vs, Vector2 inset)
        {
            var mouse = new Vector2(Input.mousePosition.x, vs.y - Input.mousePosition.y);
            if (Input.GetMouseButtonDown(0))
                Finger(MouseFinger, TouchPhase.Began, mouse, Vector2.zero, vs, inset);
            else if (Input.GetMouseButton(0))
                Finger(MouseFinger, TouchPhase.Moved, mouse, mouse - lastMouse, vs, inset);
            else if (Input.GetMouseButtonUp(0))
                Finger(MouseFinger, TouchPhase.Ended, mouse, Vector2.zero, vs, inset);
            lastMouse = mouse;
        }

        // player.gd _keyboard_fallback (not on a phone): W A S D move at a full push over the stick, SHIFT sprints; SPACE
        // jumps.
        void Keyboard()
        {
            if (Input.GetKeyDown(KeyCode.Space))
                Session.Press(MatchButtons.Jump);
            var k = Vector2.zero;
            if (Input.GetKey(KeyCode.W))
                k.y += 1f;
            if (Input.GetKey(KeyCode.S))
                k.y -= 1f;
            if (Input.GetKey(KeyCode.A))
                k.x -= 1f;
            if (Input.GetKey(KeyCode.D))
                k.x += 1f;
            if (k == Vector2.zero)
                return;
            k = k.normalized;
            Session.Wish.MoveX = k.x;
            Session.Wish.MoveY = k.y;
            SetSprint(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        }
    }
}
