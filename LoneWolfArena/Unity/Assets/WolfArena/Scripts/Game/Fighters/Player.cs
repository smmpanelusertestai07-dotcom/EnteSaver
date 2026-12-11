using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using WolfArena.Save;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    /// <summary>
    /// The local player: scripts/player.gd (a Fighter, fighter.gd) at the pin 19eeff1. unity/arena STEP 1c: the body
    /// moves by fighter.gd's movement (FighterMotion, engine-free: the match server steps the same function) through
    /// the map's boxes, one step per physics tick in FixedUpdate (Godot's _physics_process), and player.gd keeps each
    /// tick's start and end so a frame between ticks draws the body and the camera where it is at that moment
    /// (drawn_position()). The body faces the aim (rotation.y = aim_yaw), is drawn as the capsule of its stance until
    /// the hero lane's character model, and the over-the-shoulder camera follows the drawn body at the stance's eye
    /// height (PlayerCamera: its pull-in against walls sweeps every frame, its spring arm at the physics tick, as
    /// Godot's SpringArm3D, after the tick turns it to the aim of that moment as _sync_aim_rig does; a frame without a
    /// tick, or with a turn handed over after it, sweeps it once more before the camera is drawn, so a fast turn never
    /// hangs the camera inside a wall; the capsule is hidden with the camera at the head). STEP 1e: the look in full: a
    /// look drag turns at LOOK's rate along LOOK.curve (the finger's distance from where it went down), at the
    /// settings' sensitivities (General, the sight's own while aiming with the zoom, Fire Button Drag, Free Look),
    /// within PITCH_MIN..PITCH_MAX; the free look (the eye button) and a jump's free look turn only the camera and ease
    /// back. Its input is player.gd's API through IPlayerControls (the HUD's; until the HUD merges, the
    /// TempTouchDriver's): the stick, the look drag, sprint, jump, crouch and prone, the free look. Touches are handed
    /// over in the frame's input phase (InputPhase: before the physics steps, as Godot's _input comes before its tick),
    /// the stick's move_dir after the tick (hud.gd's _process). STEP 2a: the fighter's view (IFighterView, what the HUD,
    /// the minimap and the scoreboard read: its name, side, place and drawn yaw; the HP with the health, STEP 2c) and
    /// where the drawn body faces (fighter.gd body_turn, its yaw off the aim; player.gd facing_mode() each frame: the
    /// crosshair while aiming, where it runs while the stick moves, where it stood while it stands and the look turns
    /// the camera round it), cancel_input() and ready_item. The aim (aim_yaw, aim_pitch) is a GDScript float: a double
    /// here too; the engine takes it as a float only where Godot's does (the body's and the rig's rotation, the
    /// movement's Basis). The members whose Godot code comes later throw NotSupportedException naming the step that
    /// ports them (the gun, the items, the aim assist and health: STEP 2c, after the guns lane's merge); the arena's
    /// phases hold it (Frozen, HoldFire: STEP 1f). Places: the body's (the feet) is the motion state's, Godot space, in
    /// the arena's own space (arena.gd's map stands at the arena's origin); transform.localPosition is the same place
    /// in Unity space.
    /// </summary>
    public sealed class Player : MonoBehaviour, IPlayerControls, IFighterView
    {
        // player.gd LOOK: the full look rate in degrees per screen height of drag at sensitivity 0, what each 100 of
        // sensitivity adds, and pitch's share of the yaw's rate; game.gd's defaults of sens_general and sens_fire.
        public const double LOOK_YAW = 136.0;
        public const double LOOK_PER_100 = 0.5;
        public const double LOOK_PITCH = 0.72;
        public const double SENS_GENERAL_DEFAULT = 65.0;
        public const double SENS_FIRE_DEFAULT = 100.0;
        public const float MOVE_FACE_MIN = 0.12f;      // stick deflection from which the body counts as moving (the HUD's dead zone)
        public const float AIR_LOOK_RETURN = 10f;      // 1/s: the camera's way back behind the run after a jump's free look
        public const double FREE_PITCH_MIN = -55.0;    // degrees: how far the free look turns the camera down and up
        public const double FREE_PITCH_MAX = 35.0;

        // Where the drawn body faces (body_turn, its yaw off the aim), each frame (facing_mode): "aim" (firing, aiming down
        // a sight, an item in hand or thrown, knocked, the victory pose, and moving within FACE_RUN_DELAY s after any of
        // those: the body faces the crosshair and strafes), "run" (moving otherwise: the body turns to where it moves,
        // camera-relative, at BODY_TURN_RATE and at most BODY_TURN_MAX) or "hold" (standing still: a look drag turns the
        // camera and the aim round the character while its body keeps facing where it stood).
        public const double BODY_TURN_RATE = 14.0;     // 1/s: the turn toward where the body should face (exponential) ...
        public const double BODY_TURN_MAX = 14.0;      // ... at most this fast (rad/s: half a turn in about a quarter second)
        public const double FACE_RUN_DELAY = 0.45;     // s the moving body keeps facing the crosshair after a shot, the sight or an item
        public const double HEAD_FOLLOW = 0.9;         // rad the held body's head turns at most toward the camera's look
        public const float HEAD_LIFT = 0.025f;         // fighter.gd: the head hit zone's centre this far along head_up() over the head bone

        // LOOK.curve: "the rate as a share of the full one at each distance (screen heights) of the finger from where it
        // went down, straight lines between: a slow first stretch (fine aim, and a thumb settling on FIRE does not shake
        // the view), the full rate from there, and faster and faster past a third of the screen (a long swipe turns right
        // round)". [distance, rate]
        static readonly double[,] LookCurve =
        {
            { 0.0, 0.26 }, { 0.0833, 0.26 }, { 0.0833, 1.0 }, { 0.347, 1.0 }, { 0.521, 1.8 }, { 0.729, 2.32 },
        };

        const double DegToRad = Math.PI / 180.0;

        // The capsule's colour until the character model: map_builder.gd's DEEP_BLUE.
        static readonly Color BodyColor = new Color32(0x2c, 0x5a, 0xa6, 0xff);

        FighterMotionState motion;
        MotionWorld world;
        Vector3 tickFrom, tickTo;      // player.gd _tick_from, _tick_to: the body's place before and after the last tick
        bool ticked;                   // a tick ran since the body was last placed (player.gd: _tick_from != INF)
        bool firing;                   // player.gd firing (FIRE: STEP 2c)
        bool lookHeld;                 // player.gd _look_held: a look stroke (the look area, not FIRE) is down
        readonly Vector2[] stroke = new Vector2[2];    // _stroke: the finger from where it went down (screen heights): a
        readonly bool[] strokePlain = new bool[2];     // look stroke, FIRE's drag; _stroke_plain: that one at the full rate
        bool freeLook;                 // free_look: the eye button held: the camera turns round, the aim stays
        Vector2 free;                  // _free: the free look's camera yaw / pitch offset (radians)
        bool airLook;                  // _air_look: the look stroke going on is a jump's free look
        bool freeAir;                  // _free_air: _free comes from a jump's free look (not the eye button)
        double bodyTurn;               // fighter.gd body_turn: the drawn body's yaw off the aim (radians)
        double turnAim = double.PositiveInfinity;      // _turn_aim: aim_yaw when body_turn was last updated
        double sinceAim = 99.0;        // _since_aim: s since the body last had to face the crosshair (facing_mode)
        MeshRenderer bodyRenderer;     // the capsule's, without the character model
        CharacterModel model;          // model (character_model.gd): the drawn body (chars lane STEP 1)
        MotionStance shownStance = (MotionStance)(-1);

        Action<IFighterView, float, bool, Vector3, bool> hitLanded;
        Action<float, Vector3, bool, IFighterView> damaged;

        /// <summary>
        /// aim_yaw: where the body looks, Godot radians about +Y (0 faces Godot's -Z); the stick moves along it. A
        /// GDScript float (a double), as the motion state keeps it.
        /// </summary>
        public double AimYaw
        {
            get => motion.AimYaw;
            set => motion.AimYaw = value;
        }

        /// <summary>aim_pitch: Godot radians, up positive, within PITCH_MIN..PITCH_MAX (a GDScript float: a double).</summary>
        public double AimPitch;

        /// <summary>
        /// Player.sight_of(the gun in hand's def): "sniper", "2x", "reddot" or "none" (iron sights, fists): whose
        /// sensitivity turns the view while aiming (SensKey). The guns set it (STEP 2c); until then there is no gun.
        /// </summary>
        public string Sight { get; set; } = "none";

        /// <summary>The camera rig (player.gd's rig, spring arm and camera).</summary>
        public PlayerCamera Rig { get; private set; }

        /// <summary>
        /// The drawn body: the character model (fighter.gd's model, "Model": its origin at the drawn feet, turned by
        /// body_turn), or without the character's GLB the capsule of the stance (its centre half the height up).
        /// </summary>
        public Transform Body { get; private set; }

        /// <summary>The character model (character_model.gd), or null when the capsule stands in for it.</summary>
        public CharacterModel Model => model;

        /// <summary>Whether the own model shows (model.visible: hidden in the scope and with the camera at the head).</summary>
        public bool ModelVisible => model != null ? model.Visible : bodyRenderer.enabled;

        /// <summary>The boxes the body moves through.</summary>
        public MotionWorld World => world;

        /// <summary>The movement state after the last tick (or the last placing).</summary>
        public FighterMotionState Motion => motion;

        /// <summary>Whether a look stroke is down (LookBegin .. LookEnd).</summary>
        public bool LookHeld => lookHeld;

        /// <summary>The free look's camera offset now (player.gd _free: yaw and pitch, radians).</summary>
        public Vector2 FreeOffset => free;

        /// <summary>
        /// A player under `parent` (arena.gd _spawn_fighters: Player.new(), named "Player") moving through `world`, with
        /// `camera` as its view.
        /// </summary>
        public static Player Create(Transform parent, Camera camera, MotionWorld world)
        {
            if (camera == null)
                throw new ArgumentNullException(nameof(camera));
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            var go = new GameObject("Player") { layer = Layers.Body };
            go.transform.SetParent(parent, false);
            var player = go.AddComponent<Player>();
            player.world = world;
            player.motion = FighterMotion.Spawn(GodotSpace.ToGodot(go.transform.localPosition), 0.0, world);
            // setup_fighter(String(Game.profile.bundle), pick): the model wearing the profile's outfit, the picked gun in
            // its hands (set_loadout)
            player.model = CharacterModel.Create(go.transform, ProfileBundle());
            if (player.model != null)
            {
                player.Body = player.model.transform;
                player.model.SetLoadout(CharacterModel.GunModel(GunPick()));
            }
            else
            {
                player.Body = FighterCapsule.Add(go.transform, "Greybox player", BodyColor);
                player.bodyRenderer = player.Body.GetComponent<MeshRenderer>();
            }
            player.Rig = new PlayerCamera(camera);
            player.ShowStance();
            return player;
        }

        /// <summary>
        /// fighter.gd / player.gd reset_for_round, as far as the movement and the look go: alive and standing at `pos`
        /// (Unity space, the arena's own) facing `yaw` (Godot radians), still, the aim level, no free look, the drawn body
        /// on the aim (face_aim) and turning to a run at once, nothing in hand, and the camera at once behind it. The body
        /// was placed outside a tick, so it is drawn where it is until the next tick.
        /// </summary>
        public void ResetForRound(Vector3 pos, double yaw)
        {
            FighterMotion.ResetForRound(ref motion, GodotSpace.ToGodot(pos), yaw, world);
            AimPitch = 0.0;
            firing = false;
            freeLook = false;
            free = Vector2.zero;
            airLook = false;
            freeAir = false;
            lookHeld = false;
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            ticked = false;
            FaceAim();
            sinceAim = FACE_RUN_DELAY;
            PutAwayItem();
            ShowStance();
            Rig.Follow(transform.position, CamYTarget(), AimYaw, AimPitch, motion.Stance == MotionStance.Prone, motion.Ads, 0f);
        }

        void FixedUpdate()
        {
            Tick();
            SpringTick();
        }

        /// <summary>
        /// The camera's part of a physics tick: fighter.gd's _think (alive, not frozen) turns the rig to the aim of this
        /// very moment (player.gd _update_aim_assist: _sync_aim_rig, the aim and the free look's offset; the recoil comes
        /// with the shots, STEP 2c), then the SpringArm3D's own physics tick (a child: after the player's) sweeps along
        /// it from where the last frame left the rig.
        /// </summary>
        public void SpringTick()
        {
            if (motion.Alive && !motion.Frozen)
                Rig.SyncAim(AimYaw + free.x, AimPitch + free.y);
            Rig.ProcessSpring();
        }

        /// <summary>
        /// One physics tick (fighter.gd _physics_process's movement; player.gd keeps the tick's start and end): the body
        /// steps through the map's boxes, stands where the step leaves it and, alive, faces the aim.
        /// </summary>
        public void Tick()
        {
            tickFrom = transform.localPosition;
            // (fighter.gd: a dead body's tick only falls: no take-off, update_locomotion or _set_model_aim)
            bool alive = motion.Alive;
            // the take-off (a jump from the floor standing calls model.on_jump())
            bool takeOff = CharacterLocomotion.TakesOff(motion);
            motion = FighterMotion.Step(motion, world);
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            tickTo = transform.localPosition;
            ticked = true;
            if (alive)
                TurnToAim();
            if (model != null && alive)
            {
                if (takeOff)
                    model.OnJump();
                // the end of _physics_process: local_v = Basis(UP, drawn_yaw()).inverse() * velocity
                GVec2 v = CharacterGait.LocalVelocity(motion.Velocity, DrawnYaw());
                model.Tick(v, motion.Stance, motion.OnFloor, motion.Sprinting, motion.Ads, FighterMotion.Dt);
                SetModelAim();
            }
        }

        /// <summary>
        /// fighter.gd _set_model_aim(): the model's aim along the aim; a body turned off it (body_turn) points its gun
        /// the way it faces, and the chest's bend after the pitch fades out with the turn.
        /// </summary>
        void SetModelAim()
        {
            if (Math.Abs(bodyTurn) <= 0.01)
            {
                model.SetAim((float)AimPitch, CharacterModel.AimForward(AimYaw, AimPitch));
                return;
            }
            double pitch = AimPitch * Math.Max(Math.Cos(bodyTurn), 0.0);
            model.SetAim((float)pitch, CharacterModel.AimForward(DrawnYaw(), pitch));
        }

        // After the frame's ticks and Updates, as Godot's _process comes after its input events and its physics tick.
        void LateUpdate()
        {
            Draw(InterpolationFraction(), Time.deltaTime);
        }

        /// <summary>
        /// player.gd _process for the body and the camera: the body faces the aim and the drawn body turns by body_turn
        /// (_update_body_turn), the free look's offset eases back once let go, the capsule is the stance's and is drawn at
        /// drawn_position(), the camera follows the drawn feet at the stance's eye height turned by the aim and the free
        /// look, and the capsule hides with the camera at the head (`fraction` is how far the frame is from the last tick
        /// to the next, `delta` the frame's seconds). First, the
        /// spring arm sweeps along the view of this moment if no sweep went along it since the last frame: Godot at up
        /// to 60 FPS has a tick in every frame, after the frame's input, while Unity's fixed steps come from the time
        /// gone by (0, 1 or 2 in a 60 FPS frame), and a turn handed over after the tick (outside the input phase)
        /// would hang the camera inside a wall the old sweep did not see.
        /// </summary>
        public void Draw(float fraction, float delta)
        {
            if (Rig.NeedsSweep(AimYaw + free.x, AimPitch + free.y))
            {
                Rig.SyncAim(AimYaw + free.x, AimPitch + free.y);
                Rig.ProcessSpring();
            }
            if (motion.Alive)
                TurnToAim();
            UpdateBodyTurn(delta);
            if (motion.Alive)
                EaseFreeLook(delta);
            ShowStance();
            Vector3 drawn = DrawnPosition(fraction);
            // model.position: at the drawn feet (the capsule: its centre half the stance's height up)
            Body.position = model != null ? drawn : drawn + Vector3.up * (float)(FighterMotion.StanceHeight(motion.Stance) * 0.5);
            Rig.Follow(drawn, CamYTarget(), AimYaw + free.x, AimPitch + free.y, motion.Stance == MotionStance.Prone,
                motion.Ads, delta);
            // _update_fade: head_position() is the head's hit zone (fighter.gd _update_hitboxes: the head bone HEAD_LIFT
            // along head_up(); without the character model the rig's origin, the eyes + 0.02, stands in for it). The
            // see-through of the own body near the camera (GeometryInstance3D.transparency 0.75) is not ported: the
            // game's Compatibility renderer ignores it (a Forward+ feature), so the Godot game draws the body opaque.
            Vector3 head = model != null ? model.BonePosition("head") + model.HeadUp() * HEAD_LIFT : Rig.RigPosition;
            bool gone = Rig.UpdateFade(head, motion.Alive);
            if (model != null)
                model.SetVisible(!gone);
            else if (bodyRenderer.enabled == gone)
                bodyRenderer.enabled = !gone;
        }

        /// <summary>
        /// drawn_position() in world space: between the last tick's start and end at `fraction` of the way, or where the
        /// body is when no tick ran since it was placed or it was moved outside a tick (a new round's spawn).
        /// </summary>
        public Vector3 DrawnPosition(float fraction)
        {
            Vector3 local = DrawnPosition(ticked, tickFrom, tickTo, transform.localPosition, fraction);
            Transform parent = transform.parent;
            return parent == null ? local : parent.TransformPoint(local);
        }

        /// <summary>
        /// player.gd drawn_position(): `now` when no tick ran since the body was placed or `to` is not where the body is
        /// (moved outside a tick), else from `from` to `to` at `fraction` (clamped to 0..1). Godot also draws the tick's
        /// place when its frame rate cap is at most the ticks a second: Godot's physics jitter fix gives exactly one tick
        /// a frame there, while Unity runs its fixed steps from accumulated time (0, 1 or 2 in a 60 FPS frame), so the
        /// port always draws between the ticks (one tick behind, as Godot does above 60 FPS).
        /// </summary>
        public static Vector3 DrawnPosition(bool ticked, Vector3 from, Vector3 to, Vector3 now, float fraction)
        {
            if (!ticked || to.x != now.x || to.y != now.y || to.z != now.z)
                return now;
            return Vector3.Lerp(from, to, Mathf.Clamp01(fraction));
        }

        /// <summary>
        /// Engine.get_physics_interpolation_fraction(): how far this frame is from the last physics tick to the next.
        /// </summary>
        public static float InterpolationFraction()
        {
            return Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
        }

        /// <summary>The rig's height the camera eases to: the eyes + 0.02 (CAM_HEIGHT standing), 0.6 when down.</summary>
        double CamYTarget() => motion.Alive ? FighterMotion.EyeHeight(motion.Stance) + 0.02 : 0.6;

        // rotation.y = aim_yaw: the body faces the aim (at the tick, as fighter.gd's _physics_process, and each frame, as
        // player.gd's _process: body_turn is taken against this frame's aim).
        void TurnToAim()
        {
            transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg((float)AimYaw), 0f);
        }

        // ------------------------------------------------------------------ the drawn body's facing (player.gd)

        /// <summary>
        /// fighter.gd body_turn: the drawn body's yaw off the aim (radians, within -PI..PI; the capsule turns by it): it
        /// faces where it runs, or keeps its facing while it stands and the camera goes round (UpdateBodyTurn).
        /// </summary>
        public double BodyTurn => bodyTurn;

        /// <summary>fighter.gd drawn_yaw(): the yaw the body is drawn at, aim_yaw + body_turn (Godot radians, a GDScript float).</summary>
        public double DrawnYaw() => AimYaw + bodyTurn;

        /// <summary>
        /// player.gd facing_mode(): how the drawn body faces now: "aim", "run" or "hold"; "" once eliminated (the fall
        /// plays where the body faced). Knocked and the victory pose face the crosshair (the knock and the rounds' end:
        /// STEPS 2c and 2b; until then never).
        /// </summary>
        public string FacingMode()
        {
            if (!motion.Alive)
                return "";
            if (motion.Knocked || ActsAlongAim() || (StickMoves() && sinceAim < FACE_RUN_DELAY))
                return "aim";
            return StickMoves() ? "run" : "hold";
        }

        /// <summary>
        /// player.gd body_holds(): whether the body keeps its facing while the camera and the aim turn (standing still:
        /// the free look), on its feet or crouched / prone.
        /// </summary>
        public bool BodyHolds() => FacingMode() == "hold";

        /// <summary>
        /// player.gd run_turn(): the yaw off the aim the running body turns to: where the stick points, camera-relative (0
        /// stick up, +PI/2 left, -PI/2 right, PI down; -PI for a stick straight down, whose x is 0: atan2 of -0).
        /// </summary>
        public double RunTurn() => Math.Atan2(-motion.MoveDir.x, motion.MoveDir.y);

        /// <summary>
        /// player.gd face_aim(): the body faces the aim again at once (firing, aiming, an item in hand, a new round):
        /// body_turn 0 and, alive, the body turned to the aim now (an aim turned since the last tick). The model's aim and
        /// gun (set_aim, place_gun) come with the character model and the guns.
        /// </summary>
        public void FaceAim()
        {
            bodyTurn = 0.0;
            turnAim = AimYaw;
            if (motion.Alive)
                TurnToAim();
            Body.localRotation = Quaternion.identity;        // model.rotation.y = 0.0
            if (model != null)
            {
                model.Twist = 0.0;
                model.SetAim((float)AimPitch, CharacterModel.AimForward(AimYaw, AimPitch));
                model.PlaceGun();    // (a shot this frame leaves from the muzzle on the crosshair)
            }
        }

        /// <summary>
        /// player.gd _update_body_turn(delta), each frame (Draw): holding, the aim's turn since the last frame goes into
        /// body_turn (the body stays, the camera goes round); otherwise body_turn goes to its goal, 0 (the crosshair) or
        /// RunTurn() (where it runs), quickly but not at once (BODY_TURN_RATE, at most BODY_TURN_MAX rad/s). Relative to
        /// the aim, so a look drag turns a running body with the camera. The capsule turns by it (model.rotation.y); the
        /// held model's head turn toward the camera (aim_mod.twist) comes with the character model. In doubles, as
        /// GDScript's floats.
        /// </summary>
        public void UpdateBodyTurn(double delta)
        {
            if (double.IsPositiveInfinity(turnAim))
                turnAim = AimYaw;
            double d = GMath.Wrapf(AimYaw - turnAim, -Math.PI, Math.PI);
            turnAim = AimYaw;
            string mode = FacingMode();
            sinceAim = mode != "" && ActsAlongAim() ? 0.0 : sinceAim + delta;
            if (mode == "hold")
            {
                bodyTurn = GMath.Wrapf(bodyTurn - d, -Math.PI, Math.PI);
            }
            else if (mode != "")              // (eliminated: the fall plays where the body faced, no turn)
            {
                double goal = mode == "run" ? RunTurn() : 0.0;
                double step = GMath.Wrapf(goal - bodyTurn, -Math.PI, Math.PI) * (1.0 - Math.Exp(-BODY_TURN_RATE * delta));
                double most = BODY_TURN_MAX * delta;
                bodyTurn = GMath.Wrapf(bodyTurn + GMath.Clampf(step, -most, most), -Math.PI, Math.PI);
                if (Math.Abs(GMath.Wrapf(goal - bodyTurn, -Math.PI, Math.PI)) < 0.003)
                    bodyTurn = goal;
            }
            Body.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg((float)bodyTurn), 0f);     // model.rotation.y = body_turn
            if (model != null)
            {
                // The held body looks where the camera looks (the head and a little of the chest), up to HEAD_FOLLOW;
                // with the camera round at its face it looks ahead again. Running it looks where it runs.
                double want = mode == "hold" && Math.Abs(bodyTurn) < 1.9 ? GMath.Clampf(-bodyTurn, -HEAD_FOLLOW, HEAD_FOLLOW) : 0.0;
                model.Twist = GMath.Lerp(model.Twist, want, 1.0 - Math.Exp(-6.0 * delta));
            }
        }

        // player.gd put_away_item(): the item in hand goes away (the wall's preview and a held FIRE: the items, STEP 2c).
        void PutAwayItem()
        {
            ReadyItem = "";
        }

        // _process: once the eye button is let go (and no jump's free look goes on), the free look's offset eases back to
        // nothing (12/s; AIR_LOOK_RETURN after a jump's free look, which ends once it is nearly back).
        void EaseFreeLook(float delta)
        {
            if (freeLook || airLook)
                return;
            var wrapped = new Vector2((float)GMath.Wrapf(free.x, -Math.PI, Math.PI), free.y);
            free = Vector2.LerpUnclamped(wrapped, Vector2.zero, (float)(1.0 - Math.Exp(-(freeAir ? AIR_LOOK_RETURN : 12.0) * delta)));
            if (freeAir && free.magnitude < 0.005f)
            {
                free = Vector2.zero;
                freeAir = false;
            }
        }

        // set_stance's capsule (FighterCapsule); Draw puts its centre at half the height above the drawn feet. (The
        // character model shows the stance by its animation.)
        void ShowStance()
        {
            if (model != null || shownStance == motion.Stance)
                return;
            shownStance = motion.Stance;
            FighterCapsule.Shape(Body, shownStance);
        }

        // ------------------------------------------------------------------ the look (player.gd)

        /// <summary>
        /// arena.gd _spawn_fighters' pick: the setting last_pick when it is a gun (Weapons.DEFS), else DEFAULT_PICK, from
        /// the data lane's GameState once AppRoot registers it (Services); a new install's until then.
        /// </summary>
        public static string GunPick()
        {
            string pick = Services.TryGet<GameState>(out var game)
                ? GV.Str(game.Settings.Get("last_pick", SaveTables.DEFAULT_PICK)) : SaveTables.DEFAULT_PICK;
            return SaveTables.PICKABLE.Contains(pick) ? pick : SaveTables.DEFAULT_PICK;
        }

        /// <summary>
        /// String(Game.profile.bundle): the outfit the profile wears, from the data lane's GameState once AppRoot registers
        /// it (Services); a new install's ("default") until then.
        /// </summary>
        public static string ProfileBundle() =>
            Services.TryGet<GameState>(out var game) ? GV.Str(game.Profile.Get("bundle", "default")) : "default";

        /// <summary>
        /// game.gd's setting `key` as a number: from the data lane's GameState once AppRoot registers it (Services), until
        /// then a new install's (FIXED_SETTINGS over DEFAULT_SETTINGS, as game.gd's settings start); `fallback` without it.
        /// </summary>
        public static double Setting(string key, double fallback)
        {
            object v;
            if (Services.TryGet<GameState>(out var game))
                return game.Settings.TryGetValue(key, out v) ? GV.Float(v) : fallback;
            if (GameState.FIXED_SETTINGS.TryGetValue(key, out v) || GameState.DEFAULT_SETTINGS.TryGetValue(key, out v))
                return GV.Float(v);
            return fallback;
        }

        /// <summary>player.gd sens_gain(): how much a sensitivity (0..200) speeds the look up: 1 at 0, 2 at 200.</summary>
        public static double SensGain(double value) => 1.0 + Math.Min(Math.Max(value, 0.0), 200.0) / 100.0 * LOOK_PER_100;

        /// <summary>
        /// player.gd sens_key(def, aiming) for the gun's sight (sight_of(def)): the sensitivity setting that turns the view,
        /// General from the hip, the sight's own while aiming (Red Dot also for iron sights).
        /// </summary>
        public static string SensKey(string sight, bool aiming)
        {
            if (!aiming)
                return "sens_general";
            switch (sight)
            {
                case "sniper":
                    return "sens_sniper";
                case "2x":
                    return "sens_2x";
            }
            return "sens_reddot";
        }

        /// <summary>
        /// LOOK's degrees of yaw one pixel of drag gives at the full rate on a view `viewHeight` pixels high at
        /// sensitivity `sens` (look_deg_per_px() without the sight's zoom).
        /// </summary>
        public static double LookDegPerPx(double viewHeight, double sens) => LOOK_YAW / Math.Max(viewHeight, 1.0) * SensGain(sens);

        /// <summary>
        /// player.gd look_deg_per_px() on a view `viewHeight` pixels high: the hip's or the sight's sensitivity (sens_key),
        /// and through a sight the zoom ("the same speed across the screen").
        /// </summary>
        public double LookDegPerPx(float viewHeight)
        {
            double rate = LookDegPerPx(viewHeight, Setting(SensKey(Sight, motion.Ads), SENS_GENERAL_DEFAULT));
            if (motion.Ads)
                rate *= Math.Tan(Rig.Fov * DegToRad * 0.5) / Math.Tan(PlayerCamera.FOV_HIP * DegToRad * 0.5);
            return rate;
        }

        /// <summary>The number of LOOK.curve's points, and each point's distance (screen heights) and rate.</summary>
        public static int LookCurvePoints => LookCurve.GetLength(0);

        public static double LookCurveDistance(int i) => LookCurve[i, 0];

        public static double LookCurveRate(int i) => LookCurve[i, 1];

        /// <summary>
        /// player.gd look_travel(): LOOK.curve summed up from 0 to `d` (screen heights from where the finger went down):
        /// the drag at the full rate that turns the view as far.
        /// </summary>
        public static double LookTravel(double d)
        {
            int n = LookCurve.GetLength(0);
            double sum = 0.0;
            for (int i = 0; i < n - 1; i++)
            {
                double a0 = LookCurve[i, 0], a1 = LookCurve[i, 1];
                double b0 = LookCurve[i + 1, 0], b1 = LookCurve[i + 1, 1];
                if (d <= a0)
                    return sum;
                if (b0 > a0)
                {
                    double x = Math.Min(d, b0);
                    double atX = a1 + (b1 - a1) * ((x - a0) / (b0 - a0));
                    sum += (x - a0) * (a1 + atX) * 0.5;
                }
            }
            return sum + Math.Max(d - LookCurve[n - 1, 0], 0.0) * LookCurve[n - 1, 1];
        }

        /// <summary>
        /// player.gd _stroke_rate(): the rate (a share of the full one) of a move (screen heights) of stroke `k` (0 the
        /// look area's, 1 FIRE's drag), which takes the finger from one distance from where it went down to another:
        /// exact for any size of move; the stroke goes on from there.
        /// </summary>
        double StrokeRate(int k, Vector2 move)
        {
            if (strokePlain[k])
                return 1.0;
            Vector2 from = stroke[k];
            Vector2 to = from + move;
            stroke[k] = to;
            double d0 = from.magnitude;
            double d1 = to.magnitude;
            if (Math.Abs(d1 - d0) < 1e-5)
                return (LookTravel(d0 + 0.001) - LookTravel(Math.Max(d0 - 0.001, 0.0))) / (0.001 + Math.Min(d0, 0.001));
            return (LookTravel(d1) - LookTravel(d0)) / (d1 - d0);
        }

        /// <summary>
        /// add_look's turn without the aim assist (the TRAINING GROUND has no target): `rel` pixels of drag (y down) at
        /// `degPerPx` and the stroke's `rate` turn the yaw by -rel.x and the pitch by -rel.y at LOOK.pitch of it, clamped
        /// to PITCH_MIN..PITCH_MAX (radians), in doubles as GDScript's.
        /// </summary>
        public static void Look(ref double aimYaw, ref double aimPitch, Vector2 rel, double degPerPx, double rate)
        {
            aimYaw -= rel.x * degPerPx * rate * DegToRad;
            double pitchPerPx = degPerPx * LOOK_PITCH;
            double dy = -(rel.y * pitchPerPx * DegToRad);
            aimPitch += dy * rate;
            aimPitch = Math.Min(Math.Max(aimPitch, PlayerCamera.PITCH_MIN * DegToRad), PlayerCamera.PITCH_MAX * DegToRad);
        }

        /// <summary>
        /// player.gd air_look_allowed(): whether a look stroke that starts to move now is a jump's free look: run mode TAP
        /// or DRAG (not MIXED), alive, running (the stick) and in the air, with nothing that faces the crosshair and not the
        /// eye button's free look (nor the victory pose: with the rounds, STEP 2b).
        /// </summary>
        public bool AirLookAllowed() => (long)Setting("run_mode", 2.0) != 2 && motion.Alive && !motion.Knocked && StickMoves()
            && !motion.OnFloor && !ActsAlongAim() && !freeLook;

        /// <summary>
        /// player.gd acts_along_aim(): what makes the body face the crosshair: firing, aiming down a sight or an item in
        /// hand (the sniper's held scope, a held FIRE with an item and a throw on its way come with the guns and the items,
        /// STEP 2c).
        /// </summary>
        public bool ActsAlongAim() => firing || motion.Ads || ReadyItem != "";

        /// <summary>player.gd stick_moves(): the stick moves the body (past MOVE_FACE_MIN, the HUD's dead zone).</summary>
        public bool StickMoves() => new Vector2(motion.MoveDir.x, motion.MoveDir.y).magnitude > MOVE_FACE_MIN;

        static float ClampFreePitch(double pitch) =>
            (float)Math.Min(Math.Max(pitch, FREE_PITCH_MIN * DegToRad), FREE_PITCH_MAX * DegToRad);

        // ------------------------------------------------------------------ IPlayerControls (player.gd's API)

        public Vector2 MoveDir
        {
            get => new Vector2(motion.MoveDir.x, motion.MoveDir.y);
            set => motion.MoveDir = new GVec2(value.x, value.y);
        }

        /// <summary>player.gd set_sprint(): never crouched or prone, aiming, healing or firing.</summary>
        public void SetSprint(bool on) => FighterMotion.SetSprint(ref motion, on, firing);

        /// <summary>player.gd add_look() on the screen (the drag and Screen.height in the same pixels).</summary>
        public void AddLook(Vector2 relPx, bool fromFireButton = false) => AddLook(relPx, fromFireButton, Screen.height);

        /// <summary>
        /// player.gd add_look(): a look drag of `rel` pixels (y down) on a view `viewHeight` pixels high. Its rate follows
        /// the finger's distance from where it went down (LOOK.curve); a drag on FIRE turns at Fire Button Drag percent of
        /// the view's own (sens_fire); a look-area stroke that starts to move in a jump while running (air_look_allowed)
        /// turns only the camera, the jump's free look, until it ends. The aim assist's friction and its drag regions on a
        /// target come with the fighters to aim at (STEP 2c / 3): the TRAINING GROUND's greybox has no target.
        /// </summary>
        public void AddLook(Vector2 rel, bool fromFireButton, float viewHeight)
        {
            if (!motion.Alive)
                return;
            float vh = Mathf.Max(viewHeight, 1f);
            double degPerPx = LookDegPerPx(viewHeight);
            if (!fromFireButton && lookHeld && (airLook || AirLookAllowed()))
            {
                // A jump's free look: the camera goes round, the aim (the run) stays.
                airLook = true;
                freeAir = true;
                double r = StrokeRate(0, rel / vh);
                free.x = (float)(free.x - rel.x * degPerPx * r * DegToRad);
                free.y = ClampFreePitch(free.y - rel.y * degPerPx * LOOK_PITCH * r * DegToRad);
                return;
            }
            if (fromFireButton)
                degPerPx *= Math.Max(Setting("sens_fire", SENS_FIRE_DEFAULT), 1.0) / 100.0;
            double rate = StrokeRate(fromFireButton ? 1 : 0, rel / vh);
            Look(ref motion.AimYaw, ref AimPitch, rel, degPerPx, rate);
        }

        /// <summary>player.gd look_begin(): a look stroke starts (the look area's finger went down).</summary>
        public void LookBegin() => LookBegin(false, false);

        /// <summary>
        /// player.gd look_begin(from_fire_button, plain): a stroke starts where the finger is (FIRE's own drag is stroke
        /// 1, set_firing's); `plain`: it turns at the full rate all along (a test's plain turn).
        /// </summary>
        public void LookBegin(bool fromFireButton, bool plain)
        {
            int k = fromFireButton ? 1 : 0;
            stroke[k] = Vector2.zero;
            strokePlain[k] = plain;
            if (k == 0)
            {
                lookHeld = true;
                airLook = false;
            }
        }

        /// <summary>player.gd look_end(): the look area's finger is up: a jump's free look ends (the camera eases back).</summary>
        public void LookEnd()
        {
            lookHeld = false;
            airLook = false;
        }

        /// <summary>
        /// player.gd start_free_look(): the eye button down: while it is held a drag turns the camera all the way round the
        /// character (its face too) without turning the character or the aim.
        /// </summary>
        public void StartFreeLook()
        {
            freeLook = motion.Alive && !firing;
            if (freeLook)
            {
                airLook = false;
                freeAir = false;
            }
        }

        /// <summary>player.gd add_free_look() on the screen.</summary>
        public void AddFreeLook(Vector2 relPx) => AddFreeLook(relPx, Screen.height);

        /// <summary>
        /// player.gd add_free_look(): the eye button's drag of `rel` pixels on a view `viewHeight` high turns the camera at
        /// the Free Look sensitivity (sens_freelook), its pitch within FREE_PITCH_MIN..FREE_PITCH_MAX.
        /// </summary>
        public void AddFreeLook(Vector2 rel, float viewHeight)
        {
            if (!freeLook)
                return;
            double degPerPx = LookDegPerPx(viewHeight, Setting("sens_freelook", SENS_GENERAL_DEFAULT));
            free.x = (float)(free.x - rel.x * degPerPx * DegToRad);
            free.y = ClampFreePitch(free.y - rel.y * degPerPx * LOOK_PITCH * DegToRad);
        }

        /// <summary>player.gd end_free_look(): letting go eases the camera back behind the shoulder.</summary>
        public void EndFreeLook() => freeLook = false;

        /// <summary>player.gd is_free_looking(): the eye button held, or the camera not yet back behind the shoulder.</summary>
        public bool IsFreeLooking() => freeLook || free.magnitude > 0.02f;

        /// <summary>player.gd do_jump(): the next tick on the floor jumps (from a crouch or prone it stands up).</summary>
        public void DoJump() => FighterMotion.DoJump(ref motion);

        /// <summary>player.gd toggle_crouch(): stand from a crouch, else crouch (from prone too).</summary>
        public void ToggleCrouch() => FighterMotion.ToggleCrouch(ref motion, world);

        /// <summary>player.gd toggle_prone(): stand from prone, else go prone.</summary>
        public void ToggleProne() => FighterMotion.ToggleProne(ref motion, world);

        public bool Alive => motion.Alive;
        public int Stance => (int)motion.Stance;
        public bool Sprinting => motion.Sprinting;

        /// <summary>
        /// fighter.gd ads: aiming down the sight (the movement at ADS_MULT, the camera in to ADS_DIST, the view zoomed to
        /// the gun's ads_fov). toggle_ads() turns it with the gun's checks (STEP 2c); this sets it as Godot's var.
        /// </summary>
        public bool Ads
        {
            get => motion.Ads;
            set => motion.Ads = value;
        }

        public bool Healing => motion.Healing;
        public bool Firing => firing;
        public Camera Camera => Rig.Camera;

        /// <summary>
        /// fighter.gd frozen: the stick is held at rest (arena.gd's phases set it: free in the prep and the fight; a
        /// round's end, the eliminated and the spectating come with STEP 2b).
        /// </summary>
        public bool Frozen
        {
            get => motion.Frozen;
            set => motion.Frozen = value;
        }

        /// <summary>
        /// fighter.gd hold_fire: the prep: the player may move, not shoot or use items (arena.gd's phases set it; the
        /// shots and the items read it, STEP 2c).
        /// </summary>
        public bool HoldFire { get; set; }

        /// <summary>The player as a fighter (the HUD's player.fighter: its view).</summary>
        public IFighterView Fighter => this;

        /// <summary>
        /// player.gd cancel_input(): lets go of FIRE without the release shooting (the pause, a round's end). The held
        /// sniper scope it also closes and the held item it lets go come with the guns and the items (STEP 2c).
        /// </summary>
        public void CancelInput()
        {
            firing = false;
        }

        /// <summary>
        /// player.gd ready_item: the item in hand, "wall" or "grenade" (FIRE puts it down or throws it), else "". Taking
        /// one (use_shield, use_grenade) comes with the items (STEP 2c); a new round puts it away.
        /// </summary>
        public string ReadyItem { get; private set; } = "";

        public void SetFiring(bool on) => throw NotYet(nameof(SetFiring), "2c");
        public void ToggleAds() => throw NotYet(nameof(ToggleAds), "2c");
        public void DoReload() => throw NotYet(nameof(DoReload), "2c");
        public void SelectWeapon(int index) => throw NotYet(nameof(SelectWeapon), "2c");
        public void UseMedkit() => throw NotYet(nameof(UseMedkit), "2c");
        public void UseShield() => throw NotYet(nameof(UseShield), "2c");
        public void UseGrenade() => throw NotYet(nameof(UseGrenade), "2c");
        public void ForgetAimHold() => throw NotYet(nameof(ForgetAimHold), "2c");
        public float Hp => throw NotYet(nameof(Hp), "2c");
        public int Ammo => throw NotYet(nameof(Ammo), "2c");
        public int Mag => throw NotYet(nameof(Mag), "2c");
        public int Reserve => throw NotYet(nameof(Reserve), "2c");
        public bool Infinite => throw NotYet(nameof(Infinite), "2c");
        public bool Reloading => throw NotYet(nameof(Reloading), "2c");
        public float ReloadProgress() => throw NotYet(nameof(ReloadProgress), "2c");
        public int Current => throw NotYet(nameof(Current), "2c");
        public string WeaponId(int index) => throw NotYet(nameof(WeaponId), "2c");
        public bool IsScoped() => throw NotYet(nameof(IsScoped), "2c");
        public string ScopeType() => throw NotYet(nameof(ScopeType), "2c");
        public float HealProgress() => throw NotYet(nameof(HealProgress), "2c");
        public int Medkits => throw NotYet(nameof(Medkits), "2c");
        public int Shields => throw NotYet(nameof(Shields), "2c");
        public int Grenades => throw NotYet(nameof(Grenades), "2c");
        public bool CrosshairOnTarget => throw NotYet(nameof(CrosshairOnTarget), "2c");
        public float CurrentSpread() => throw NotYet(nameof(CurrentSpread), "2c");

        /// <summary>hit_landed: raised by the shots (STEP 2c).</summary>
        public event Action<IFighterView, float, bool, Vector3, bool> HitLanded
        {
            add => hitLanded += value;
            remove => hitLanded -= value;
        }

        /// <summary>damaged: raised by the damage taken (STEP 2c).</summary>
        public event Action<float, Vector3, bool, IFighterView> Damaged
        {
            add => damaged += value;
            remove => damaged -= value;
        }

        // ------------------------------------------------------------------ IFighterView (fighter.gd's public state)

        /// <summary>
        /// fighter.gd display_name: "PLAYER" until the arena names it (arena.gd _spawn_fighters: the profile's name).
        /// </summary>
        public string DisplayName { get; set; } = "PLAYER";

        /// <summary>is_player: player.gd's _ready sets it.</summary>
        public bool IsPlayer => true;

        /// <summary>fighter.gd team: -1, the 1 vs 1 (DUO / SQUAD: team_arena.gd, STEP 3).</summary>
        public int Team => -1;

        /// <summary>The id a friend request goes to (arena.gd watched_player_id): never the own player's.</summary>
        public string PlayerId => "";

        /// <summary>global_position: the feet, in Unity space (where the last tick left them).</summary>
        public Vector3 Position => transform.position;

        /// <summary>fighter.gd drawn_yaw() (aim_yaw + body_turn) as the view takes it: a float, Godot radians.</summary>
        public float DrawnYawGodot => (float)DrawnYaw();

        static NotSupportedException NotYet(string member, string step) =>
            new NotSupportedException("WolfArena: Player." + member + " comes with unity/arena STEP " + step);
    }
}
