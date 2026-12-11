// online lane: Assets/WolfArena/Scripts/Game/Online/OnlineControls.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The player's controls in an online match until the HUD drives it (the hud lane's HUD binds IPlayerControls, the
// offline Player's; the online match has no Player: its input is MatchSession.Wish, Godot's units and radians). Made as
// arena's TempTouchDriver reads the screen (UnityEngine.Input, Active Input Handling "Both": PLAN 2.4), with
// player.gd's look numbers:
//   - a finger going down in the left 40 % of the screen is a floating move stick (its base where it went down, its
//     ring STICK_RING of the screen's height; still under STICK_DEAD of the ring, as hud.gd's dead zone), y forward;
//   - any other finger, and in the Editor the mouse with its left button held, is a look drag: player.gd's LOOK, the
//     full look rate LOOK_YAW degrees per screen height of drag at the default general sensitivity (65: x 1.325), the
//     pitch at LOOK_PITCH of it, kept to the room's PITCH_MIN .. PITCH_MAX;
//   - in the Editor W A S D move (player.gd _keyboard_fallback), SHIFT sprints (held), SPACE jumps (a press).
// It writes Wish's stick, look and SPRINT each frame before MatchSession's Update reads them (DefaultExecutionOrder);
// a new round's reset (MatchSession.RoundReset) turns Wish's look itself, and the drag goes on from there. Allocates
// nothing per frame.
using UnityEngine;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// The player's controls in an online match (see the file's head).
    [DefaultExecutionOrder(-100)]
    public sealed class OnlineControls : MonoBehaviour
    {
        /// The stick's zone: the left part of the screen (hud.gd's joystick zone, 40 % of the width).
        public const float STICK_ZONE = 0.4f;
        /// The stick's ring, as a part of the screen's height, and its dead zone in rings (hud.gd STICK_DEAD 0.12).
        public const float STICK_RING = 0.12f;
        public const float STICK_DEAD = 0.12f;
        /// player.gd LOOK: degrees per screen height of drag at sensitivity 0, the gain of the default general
        /// sensitivity (1 + 65 / 100 x 0.5), and the pitch's share of the yaw's rate.
        public const double LOOK_YAW = 136.0;
        public const double LOOK_GAIN = 1.325;
        public const double LOOK_PITCH = 0.72;

        /// The match this drives (TeamArenaNetEntry sets it).
        public MatchSession Session;

        int stickFinger = -1, lookFinger = -1;
        Vector2 stickBase, stickAt, lookAt;
        bool mouseLook;
        Vector2 lastMouse;

        void Update()
        {
            if (Session == null)
                return;
            float height = Mathf.Max(Screen.height, 1);
            float ring = STICK_RING * height;
            Vector2 look = Vector2.zero;
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began)
                {
                    if (stickFinger < 0 && t.position.x < STICK_ZONE * Screen.width)
                    {
                        stickFinger = t.fingerId;
                        stickBase = stickAt = t.position;
                    }
                    else if (lookFinger < 0)
                    {
                        lookFinger = t.fingerId;
                        lookAt = t.position;
                    }
                }
                else if (t.fingerId == stickFinger)
                {
                    stickAt = t.position;
                    if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                        stickFinger = -1;
                }
                else if (t.fingerId == lookFinger)
                {
                    look += t.position - lookAt;
                    lookAt = t.position;
                    if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                        lookFinger = -1;
                }
            }
            Vector2 move = stickFinger >= 0 ? (stickAt - stickBase) / ring : Vector2.zero;
            if (move.magnitude < STICK_DEAD)
                move = Vector2.zero;
            bool sprint = false;
            if (Application.isEditor)
            {
                if (Input.GetKey(KeyCode.W)) move.y += 1f;
                if (Input.GetKey(KeyCode.S)) move.y -= 1f;
                if (Input.GetKey(KeyCode.D)) move.x += 1f;
                if (Input.GetKey(KeyCode.A)) move.x -= 1f;
                sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (Input.GetKeyDown(KeyCode.Space))
                    Session.Press(MatchButtons.Jump);
                var mouse = (Vector2)Input.mousePosition;
                if (Input.GetMouseButtonDown(0))
                    mouseLook = true;
                else if (!Input.GetMouseButton(0))
                    mouseLook = false;
                else if (mouseLook)
                    look += mouse - lastMouse;
                lastMouse = mouse;
            }
            move = Vector2.ClampMagnitude(move, 1f);
            Session.Wish.MoveX = move.x;
            Session.Wish.MoveY = move.y;
            if (sprint)
                Session.Wish.Held |= MatchButtons.Sprint;
            else
                Session.Wish.Held = (ushort)(Session.Wish.Held & ~MatchButtons.Sprint);
            // a drag right turns the look right (Godot's yaw about +Y: smaller); a drag up looks up
            double radPerPx = LOOK_YAW * LOOK_GAIN * MatchProtocol.Deg / height;
            Session.Wish.Yaw -= look.x * radPerPx;
            double pitch = Session.Wish.Pitch + look.y * radPerPx * LOOK_PITCH;
            Session.Wish.Pitch = pitch < MatchProtocol.PitchMin ? MatchProtocol.PitchMin : pitch > MatchProtocol.PitchMax ? MatchProtocol.PitchMax : pitch;
        }
    }
}
