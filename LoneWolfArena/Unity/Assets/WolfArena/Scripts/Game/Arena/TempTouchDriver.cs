using System;
using UnityEngine;

namespace WolfArena.Game
{
    /// <summary>
    /// TODAY'S TEMPORARY TOUCH DRIVER (unity/arena STEP 1c; PLAN 8): the player's controls on the TRAINING GROUND until
    /// the hud lane's HUD binds the player (IHud.Bind replaces this driver). It drives the player only through
    /// IPlayerControls, as the HUD does, with the HUD's own numbers at the pin 19eeff1 (hud.gd, hud_layout.gd):
    /// - a finger going down in the left 40 % of the screen below its top 34 % (hud.gd _in_joy_zone with the dynamic
    ///   joystick, a new install's dynamic_joystick) is a floating move stick: its base where the finger went down, kept
    ///   in that zone (_start_joystick: r + 6 px from the left and bottom edges, at most 0.4 of the width across, 0.4 r
    ///   below the top 34 %; a finger outside that starts pushed), its ring HudLayout's default joystick size: MoveDir
    ///   from the finger's place in ring radii, still under 0.12 of the ring, and the sprint of run mode MIXED (the
    ///   default): pushed forward past the ring for 0.12 s locks the sprint until the push falls under 0.85 or turns
    ///   off forward (hud.gd _update_movement). (The lane's plan said the left half; hud.gd's own zone is taken.)
    /// - any other finger is a look drag (LookBegin, AddLook in pixels with Godot's y down, LookEnd);
    /// - JUMP and CROUCH are round buttons at HudLayout's default places (DoJump, ToggleCrouch on the press).
    /// In the Editor the mouse is one more finger, W A S D move (player.gd _keyboard_fallback, with SHIFT to sprint),
    /// SPACE jumps and C crouches. UnityEngine.Input (Active Input Handling "Both": PLAN 2.4). Screen places are Godot's:
    /// pixels from the top left.
    /// When each part runs, as in Godot's frame (the input events, then the physics tick, then _process): the fingers,
    /// the buttons, the look drags, the Editor's mouse, SPACE and C in the frame's input phase (InputPhase: before the
    /// frame's physics steps, as hud.gd's _input), then W A S D (player.gd's _keyboard_fallback runs in the tick's
    /// _think, before the movement), so a drag turns the aim this frame's tick moves along and the spring arm sweeps
    /// along, and a JUMP jumps at this frame's tick; the stick's move_dir and sprint in Update (hud.gd _process's
    /// _update_movement, after the tick: the next tick moves by it, in Godot as here).
    /// </summary>
    public sealed class TempTouchDriver : MonoBehaviour
    {
        // hud.gd
        public const float STICK_DEAD = 0.12f;        // _update_movement: a push under this (ring radii) stands still
        public const float SPRINT_PUSH = 1.0f;        // joystick deflection (in ring radii) that counts as past the ring
        public const float SPRINT_HOLD = 0.12f;       // seconds past the ring before the sprint locks
        public const float SPRINT_KEEP = 0.85f;       // _update_movement: the lock lets go under this push
        public const float SPRINT_FORWARD = 0.6f;     // forward: -_joy_vec.y > push * 0.6
        public const float SPRINT_MOVE_Y = 0.3f;      // _apply_sprint((...) and m.y > 0.3)
        public const float FLOAT_REACH = 1.6f;        // _on_drag: the floating base follows a finger past 1.6 radii
        public const float JOY_ZONE_X = 0.4f;         // floating joystick: the left 40 % of the screen
        public const float JOY_ZONE_TOP = 0.34f;      // _in_joy_zone / _start_joystick: below the top 34 % of the screen
        public const float JOY_EDGE = 6f;             // _start_joystick: the base's ring stays 6 px inside the screen
        public const float JOY_TOP_GAP = 0.4f;        // ... and its centre 0.4 ring radii below the zone's top

        // hud_layout.gd
        public const float REF_ASPECT = 20f / 9f;
        public const float MIN_ASPECT = 16f / 9f;
        public const float MIN_TOUCH = 0.036f;        // smallest touch radius (screen units) of a round button
        public const float TAP_REACH = 1.15f;         // hud.gd _nearest_button: taps count to 1.15 x the touch radius
        public const float JOYSTICK_SIZE = 0.23f;     // DEFAULTS["joystick"].s
        public static readonly Vector3 JumpWidget = new Vector3(0.964f, 0.7f, 0.115f);      // DEFAULTS["jump"] x, y, s (anchor r)
        public static readonly Vector3 CrouchWidget = new Vector3(0.964f, 0.9f, 0.115f);    // DEFAULTS["crouch"]

        const int MaxFingers = 10;
        const int MouseFinger = int.MinValue;
        const byte KindNone = 0, KindStick = 1, KindLook = 2, KindButton = 3;

        IPlayerControls player;
        readonly int[] fingerIds = new int[MaxFingers];
        readonly byte[] fingerKinds = new byte[MaxFingers];
        Touch[] touches = new Touch[MaxFingers];   // the frame's (kept: HandInput allocates nothing)
        Vector2 lastMouse;
        Stick stick;
        GUIStyle buttonStyle;
        Action onInput;

        /// <summary>The player this driver drives.</summary>
        public IPlayerControls Player => player;

        /// <summary>The move stick's state (for the tests).</summary>
        public Stick MoveStick => stick;

        /// <summary>A driver on `host` for `player`.</summary>
        public static TempTouchDriver Attach(GameObject host, IPlayerControls player)
        {
            if (host == null)
                throw new ArgumentNullException(nameof(host));
            if (player == null)
                throw new ArgumentNullException(nameof(player));
            var driver = host.AddComponent<TempTouchDriver>();
            driver.player = player;
            driver.useGUILayout = false;
            return driver;
        }

        // One delegate for the driver's life (made once: adding and removing it is all that allocates).
        void OnEnable()
        {
            onInput ??= HandInput;
            InputPhase.Add(onInput);
        }

        void OnDisable()
        {
            InputPhase.Remove(onInput);
        }

        // The frame's input phase, before its physics steps: hud.gd's _input for every finger (and the Editor's mouse
        // and keys), then player.gd _keyboard_fallback as the tick's _think runs it, before the movement.
        void HandInput()
        {
            if (player == null)
                return;
            var vs = new Vector2(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            var inset = new Vector2(safe.xMin, Mathf.Max(vs.x - safe.xMax, 0f));
            int count = Input.touchCount;
            if (count > touches.Length)
                touches = new Touch[count];
            for (int i = 0; i < count; i++)
                touches[i] = Input.GetTouch(i);
            Touches(touches, count, vs, inset);
            if (Application.isEditor)
            {
                EditorInput(vs, inset);
                Keyboard();
            }
        }

        // hud.gd _process: _update_movement, after the frame's tick (the next tick moves by it).
        void Update()
        {
            if (player == null)
                return;
            Vector2 move = stick.Update(Time.deltaTime, player.Alive, out bool sprintOn, out bool sprintOff);
            player.MoveDir = move;
            if (sprintOn)
                player.SetSprint(true);
            else if (sprintOff)
                player.SetSprint(false);
        }

        /// <summary>One frame of the screen's touches (Unity's, y up from the bottom), the first `count` of `now`: each one's
        /// event (Finger). A finger that is not among them has gone without a lift (the app in the background, the screen off,
        /// a call): it is up, as in the match's controls (TouchRouter).</summary>
        public void Touches(Touch[] now, int count, Vector2 vs, Vector2 inset)
        {
            for (int slot = 0; slot < MaxFingers; slot++)
            {
                bool gone = fingerKinds[slot] != KindNone && fingerIds[slot] != MouseFinger;
                for (int i = 0; gone && i < count; i++)
                    gone = now[i].fingerId != fingerIds[slot];
                if (gone)
                    Up(slot);
            }
            for (int i = 0; i < count; i++)
            {
                Touch t = now[i];
                var pos = new Vector2(t.position.x, vs.y - t.position.y);
                var rel = new Vector2(t.deltaPosition.x, -t.deltaPosition.y);
                Finger(t.fingerId, t.phase, pos, rel, vs, inset);
            }
        }

        /// <summary>
        /// One finger's event as the input phase hands it over (Godot's places: pixels from the top left, `rel` the drag
        /// since the last event with y down) on a screen `vs` with the safe area's left and right insets `inset`.
        /// </summary>
        public void Finger(int id, TouchPhase phase, Vector2 pos, Vector2 rel, Vector2 vs, Vector2 inset)
        {
            int slot = Slot(id);
            switch (phase)
            {
                case TouchPhase.Began:
                    if (slot >= 0)
                        Up(slot);
                    Down(id, pos, vs, inset);
                    break;
                case TouchPhase.Moved:
                case TouchPhase.Stationary:
                    if (slot < 0)
                        break;
                    if (fingerKinds[slot] == KindStick)
                        stick.Drag(pos, StickRadius(vs, inset));
                    else if (fingerKinds[slot] == KindLook && rel != Vector2.zero)
                        player.AddLook(rel);
                    break;
                default:
                    if (slot >= 0)
                        Up(slot);
                    break;
            }
        }

        // hud.gd _on_down's order: a button under the finger, else the stick's zone, else a look stroke.
        void Down(int id, Vector2 pos, Vector2 vs, Vector2 inset)
        {
            int slot = FreeSlot();
            if (slot < 0)
                return;
            byte kind;
            if (Pressed(JumpWidget, pos, vs, inset))
            {
                kind = KindButton;
                player.DoJump();
            }
            else if (Pressed(CrouchWidget, pos, vs, inset))
            {
                kind = KindButton;
                player.ToggleCrouch();
            }
            else if (!stick.Held && InJoyZone(pos, vs))
            {
                kind = KindStick;
                stick.Start(pos, vs, StickRadius(vs, inset));
            }
            else
            {
                kind = KindLook;
                player.LookBegin();
            }
            fingerIds[slot] = id;
            fingerKinds[slot] = kind;
        }

        void Up(int slot)
        {
            if (fingerKinds[slot] == KindStick)
                stick.Release();
            else if (fingerKinds[slot] == KindLook)
                player.LookEnd();
            fingerKinds[slot] = KindNone;
        }

        int Slot(int id)
        {
            for (int i = 0; i < MaxFingers; i++)
            {
                if (fingerKinds[i] != KindNone && fingerIds[i] == id)
                    return i;
            }
            return -1;
        }

        int FreeSlot()
        {
            for (int i = 0; i < MaxFingers; i++)
            {
                if (fingerKinds[i] == KindNone)
                    return i;
            }
            return -1;
        }

        // The Editor: the mouse's left button is a finger.
        void EditorInput(Vector2 vs, Vector2 inset)
        {
            var mouse = new Vector2(Input.mousePosition.x, vs.y - Input.mousePosition.y);
            if (Input.GetMouseButtonDown(0))
                Finger(MouseFinger, TouchPhase.Began, mouse, Vector2.zero, vs, inset);
            else if (Input.GetMouseButton(0))
                Finger(MouseFinger, TouchPhase.Moved, mouse, mouse - lastMouse, vs, inset);
            else if (Input.GetMouseButtonUp(0))
                Finger(MouseFinger, TouchPhase.Ended, mouse, Vector2.zero, vs, inset);
            lastMouse = mouse;
            if (Input.GetKeyDown(KeyCode.Space))
                player.DoJump();
            if (Input.GetKeyDown(KeyCode.C))
                player.ToggleCrouch();
        }

        // player.gd _keyboard_fallback (not on a phone), in the tick's _think: W A S D move at full push over the
        // stick's move_dir of the last frame, SHIFT sprints. Godot sets sprinting to SHIFT itself; through
        // IPlayerControls it is set_sprint, the same while no gun fires (the next tick drops a sprint off a stand
        // either way).
        void Keyboard()
        {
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
            player.MoveDir = k.normalized;
            player.SetSprint(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;
            var vs = new Vector2(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            var inset = new Vector2(safe.xMin, Mathf.Max(vs.x - safe.xMax, 0f));
            float unit = Unit(vs, inset);
            if (buttonStyle == null)
            {
                buttonStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
                buttonStyle.normal.textColor = Color.white;
            }
            buttonStyle.fontSize = Mathf.Max(Mathf.RoundToInt(unit * 0.03f), 10);
            DrawButton(JumpWidget, "JUMP", vs, inset);
            DrawButton(CrouchWidget, "CROUCH", vs, inset);
        }

        void DrawButton(Vector3 widget, string label, Vector2 vs, Vector2 inset)
        {
            Vector2 c = ButtonCenter(widget, vs, inset);
            float r = Unit(vs, inset) * widget.z * 0.5f;
            GUI.Box(new Rect(c.x - r, c.y - r, r * 2f, r * 2f), label, buttonStyle);
        }

        // ------------------------------------------------------------------ hud_layout.gd's geometry

        /// <summary>HudLayout.unit(): the screen unit the widgets are sized in (the height, or the width / 16:9).</summary>
        public static float Unit(Vector2 vs, Vector2 inset) => Mathf.Min(vs.y, Mathf.Max(vs.x - inset.x - inset.y, 1f) / MIN_ASPECT);

        /// <summary>The move stick's ring radius in pixels (HudLayout.radius of the default joystick).</summary>
        public static float StickRadius(Vector2 vs, Vector2 inset) => JOYSTICK_SIZE * Unit(vs, inset) * 0.5f;

        /// <summary>
        /// hud.gd _in_joy_zone with the dynamic joystick: whether a finger going down at `pos` starts the move stick (the
        /// left 40 % of the screen, below its top 34 %).
        /// </summary>
        public static bool InJoyZone(Vector2 pos, Vector2 vs) => pos.x < vs.x * JOY_ZONE_X && pos.y > vs.y * JOY_ZONE_TOP;

        /// <summary>
        /// hud.gd _start_joystick with the dynamic joystick: the stick's base for a finger going down at `pos`, its ring
        /// (`radius` px) kept in the zone: x within r + 6 .. 0.4 of the width, y within 0.34 of the height + 0.4 r ..
        /// the height - r - 6 (clampf's order: the lower bound first).
        /// </summary>
        public static Vector2 StickBase(Vector2 pos, Vector2 vs, float radius)
        {
            float lowX = radius + JOY_EDGE;
            float x = Clampf(pos.x, lowX, Mathf.Max(vs.x * JOY_ZONE_X, lowX));
            float y = Clampf(pos.y, vs.y * JOY_ZONE_TOP + radius * JOY_TOP_GAP, vs.y - radius - JOY_EDGE);
            return new Vector2(x, y);
        }

        // Godot's clampf (CLAMP): under the low bound gives it, else over the high one gives that.
        static float Clampf(float v, float low, float high) => v < low ? low : v > high ? high : v;

        /// <summary>HudLayout.center() of a right-anchored round button (x, y, s): kept 2 px inside the screen.</summary>
        public static Vector2 ButtonCenter(Vector3 widget, Vector2 vs, Vector2 inset)
        {
            float unit = Unit(vs, inset);
            float refW = REF_ASPECT * unit;
            float x = vs.x - inset.y - (1f - widget.x) * refW;
            float y = widget.y * vs.y;
            float he = widget.z * unit * 0.5f;
            const float m = 2f;
            float lo = inset.x + he + m;
            return new Vector2(Mathf.Clamp(x, lo, Mathf.Max(vs.x - inset.y - he - m, lo)), Mathf.Clamp(y, he + m, Mathf.Max(vs.y - he - m, he + m)));
        }

        /// <summary>Whether a press at `pos` takes the button (within 1.15 x its touch radius, at least MIN_TOUCH).</summary>
        public static bool Pressed(Vector3 widget, Vector2 pos, Vector2 vs, Vector2 inset)
        {
            float unit = Unit(vs, inset);
            float touch = Mathf.Max(widget.z * unit * 0.5f, MIN_TOUCH * unit);
            return Vector2.Distance(pos, ButtonCenter(widget, vs, inset)) <= touch * TAP_REACH;
        }

        /// <summary>
        /// hud.gd's floating stick and its part of _update_movement / _apply_sprint (run mode MIXED): Vec is _joy_vec, the
        /// finger from the base in ring radii with Godot's y down.
        /// </summary>
        public struct Stick
        {
            public bool Held;
            public Vector2 Center;
            public Vector2 Vec;
            public bool SprintLock;
            float outT;
            bool sprintWanted;

            /// <summary>
            /// _start_joystick (dynamic) for a finger going down at `pos` on a screen `vs` with a ring `radius` px: the base
            /// where the finger went down, kept in the stick's zone (StickBase), and the push from it at once.
            /// </summary>
            public void Start(Vector2 pos, Vector2 vs, float radius)
            {
                Held = true;
                Center = StickBase(pos, vs, radius);
                Vec = (pos - Center) / radius;
                outT = 0f;
            }

            /// <summary>_on_drag "joy": the finger in ring radii; the base follows a finger past FLOAT_REACH.</summary>
            public void Drag(Vector2 pos, float radius)
            {
                Vec = (pos - Center) / radius;
                if (Vec.magnitude > FLOAT_REACH)
                {
                    Center = pos - Vec.normalized * radius * FLOAT_REACH;
                    Vec = (pos - Center) / radius;
                }
            }

            /// <summary>_on_up "joy".</summary>
            public void Release()
            {
                Held = false;
                Vec = Vector2.zero;
                outT = 0f;
                SprintLock = false;
            }

            /// <summary>
            /// One frame of _update_movement: the move_dir (x right, y forward) and _apply_sprint's call: set_sprint(true)
            /// every frame the sprint is wanted (sprintOn), set_sprint(false) once when it stops (sprintOff).
            /// </summary>
            public Vector2 Update(float delta, bool alive, out bool sprintOn, out bool sprintOff)
            {
                var m = Vector2.zero;
                if (!alive)
                {
                    SprintLock = false;
                    ApplySprint(false, out sprintOn, out sprintOff);
                    return m;
                }
                if (Held)
                {
                    Vector2 v = Vector2.ClampMagnitude(Vec, 1f);
                    if (v.magnitude > STICK_DEAD)
                        m = new Vector2(v.x, -v.y);
                    float push = Vec.magnitude;
                    bool forward = -Vec.y > push * SPRINT_FORWARD;
                    outT = push > SPRINT_PUSH && forward ? outT + delta : 0f;
                    if (outT >= SPRINT_HOLD)
                        SprintLock = true;
                    if (SprintLock && (push < SPRINT_KEEP || !forward))
                        SprintLock = false;
                }
                else
                {
                    SprintLock = false;
                    outT = 0f;
                }
                ApplySprint(SprintLock && m.y > SPRINT_MOVE_Y, out sprintOn, out sprintOff);
                return m;
            }

            void ApplySprint(bool want, out bool sprintOn, out bool sprintOff)
            {
                sprintOn = want;
                sprintOff = !want && sprintWanted;
                sprintWanted = want;
            }
        }
    }
}
