using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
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
    /// within PITCH_MIN..PITCH_MAX; the free look (the eye button) and the run's free look (sprinting or in the air) turn only the camera and ease
    /// back. Its input is player.gd's API through IPlayerControls (the HUD's; until the HUD merges, the
    /// TempTouchDriver's): the stick, the look drag, sprint, jump, crouch and prone, the free look. Touches are handed
    /// over in the frame's input phase (InputPhase: before the physics steps, as Godot's _input comes before its tick),
    /// the stick's move_dir after the tick (hud.gd's _process). STEP 2a: the fighter's view (IFighterView, what the HUD,
    /// the minimap and the scoreboard read: its name, side, place and drawn yaw; the HP with the health, STEP 2c) and
    /// where the drawn body faces (fighter.gd body_turn, its yaw off the aim; player.gd facing_mode() each frame: the
    /// crosshair while aiming, where it runs while the stick moves, where it stood while it stands and the look turns
    /// the camera round it), cancel_input() and ready_item. The aim (aim_yaw, aim_pitch) is a GDScript float: a double
    /// here too; the engine takes it as a float only where Godot's does (the body's and the rig's rotation, the
    /// movement's Basis). The arena's phases hold it (Frozen, HoldFire: STEP 1f). Places: the body's (the feet) is the motion state's, Godot space, in
    /// the arena's own space (arena.gd's map stands at the arena's origin); transform.localPosition is the same place
    /// in Unity space. The combat lane (unity/combat STEP 1, player.gd and fighter.gd on main 041233d): the fight is
    /// FighterBase's (the kit, the HP, the hit zones, perform_shot); this adds player.gd's trigger (set_firing, the first
    /// shot's wait, _try_fire along the camera's line, the sniper's held scope), the sight (toggle_ads, the gun's zoom),
    /// the reload and the weapon buttons, the medkit, and the recoil (PlayerRecoil: the climb on the camera and the
    /// aim's line, the kick, the shake). Combat STEP 2: the aim assist and the drag headshot (Player.Assist.cs), the wall
    /// and the grenade in hand (Player.Items.cs). The integration (unity/integrate): what hud.gd reads of the player
    /// beyond IPlayerControls, its kit (IKitView) and player.gd's kit_at_death, can_see, grenade_arc, arc_normal and
    /// last_shot_time (IHudPlayerView); the spectating comes with the eliminated's camera (unity/arena STEP 2b).
    /// </summary>
    public sealed partial class Player : FighterBase, IPlayerControls, IFighterView, IKitView, IHudPlayerView
    {
        // player.gd LOOK: the full look rate in degrees per screen height of drag at sensitivity 0, what each 100 of
        // sensitivity adds, and pitch's share of the yaw's rate (the eye button's and an even stroke's: a drag turns by
        // LookTurn's tables); game.gd's defaults of sens_general and sens_fire.
        public const double LOOK_YAW = 136.0;
        public const double LOOK_PER_100 = 0.5;
        public const double LOOK_PITCH = LookTurn.EVEN_PITCH;
        public const double SENS_GENERAL_DEFAULT = 65.0;
        public const double SENS_FIRE_DEFAULT = 100.0;
        public const float MOVE_FACE_MIN = 0.12f;      // stick deflection from which the body counts as moving (the HUD's dead zone)
        public const float AIR_LOOK_RETURN = 10f;      // 1/s: the camera's way back behind the run after the run's free look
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
        public const float HEAD_LIFT = (float)FighterRules.HEAD_LIFT;     // fighter.gd: the head hit zone's centre this far along head_up() over the head bone

        const double DegToRad = Math.PI / 180.0;

        // The capsule's colour until the character model: map_builder.gd's DEEP_BLUE.
        static readonly Color BodyColor = new Color32(0x2c, 0x5a, 0xa6, 0xff);

        Vector3 tickFrom, tickTo;      // player.gd _tick_from, _tick_to: the body's place before and after the last tick
        bool ticked;                   // a tick ran since the body was last placed (player.gd: _tick_from != INF)
        bool firing;                   // player.gd firing
        double shotWait = -1.0;        // _shot_wait: s since the press while the first shot waits (-1: none waits)
        bool scopeHold;                // _scope_hold: a sniper's FIRE held through the scope (hold_fire_scope)
        ScopeStay stay;                // the scope after a shot through it
        bool scopeByFire, sprintAsked; // FIRE held it open (then it does not come back); SetSprint's last word
        bool crosshairOnTarget;        // crosshair_on_target: the crosshair's line meets a fighter (the red crosshair)
        bool scopeRed;                 // ... and a sniper's bullet, which gets no help, hits him there (the sign in the scope)
        EarlyJump earlyJump;           // JUMP pressed in the air, on its way to the floor
        readonly PlayerRecoil recoil = new PlayerRecoil();
        double shakeX, shakeY;          // the last drawn frame's shake (degrees), sideways and up
        bool lookHeld;                 // player.gd _look_held: a look stroke (the look area, not FIRE) is down
        readonly LookStroke[] strokes = new LookStroke[2];     // _stroke: the finger from where it went down: a look stroke, FIRE's drag
        bool freeLook;                 // free_look: the eye button held: the camera turns round, the aim stays
        Vector2 free;                  // _free: the free look's camera yaw / pitch offset (radians)
        bool airLook;                  // _air_look: the look stroke going on is the run's free look
        bool freeAir;                  // _free_air: _free comes from the run's free look (not the eye button)
        bool lookSprint;               // _look_sprint: the run's free look going on has seen a sprint (it ends with it)
        double turnAim = double.PositiveInfinity;      // _turn_aim: aim_yaw when body_turn was last updated
        double sinceAim = 99.0;        // _since_aim: s since the body last had to face the crosshair (facing_mode)
        MeshRenderer bodyRenderer;     // the capsule's, without the character model
        CharacterModel model;          // model (character_model.gd): the drawn body (chars lane STEP 1)
        MotionStance shownStance = (MotionStance)(-1);

        /// <summary>
        /// aim_yaw: where the body looks, Godot radians about +Y (0 faces Godot's -Z); the stick moves along it. A
        /// GDScript float (a double), as the motion state keeps it.
        /// </summary>
        public double AimYaw
        {
            get => motion.AimYaw;
            set => motion.AimYaw = value;
        }

        /// <summary>
        /// Player.sight_of(the gun in hand's def): "sniper", "2x", "reddot" or "none" (iron sights, fists): whose
        /// sensitivity turns the view while aiming (SensKey). Each weapon taken in hand sets it (SightOf).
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
        public override CharacterModel Model => model;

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
                FighterFootShade.Add(player.model);
            }
            else
            {
                player.Body = FighterCapsule.Add(go.transform, "Greybox player", BodyColor);
                player.bodyRenderer = player.Body.GetComponent<MeshRenderer>();
            }
            player.Rig = new PlayerCamera(camera);
            player.InitCombat();
            player.ShowStance();
            player.JoinBodies();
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
            ResetDrawnTilt();
            ResetCombat();
            AimPitch = 0.0;
            firing = false;
            shotWait = -1.0;
            scopeHold = false;
            crosshairOnTarget = scopeRed = false;
            earlyJump.Forget();
            recoil.Reset();
            freeLook = false;
            free = Vector2.zero;
            airLook = false;
            freeAir = false;
            lookSprint = false;
            emoteNext = Emotes.None;
            emoteLook.Drop();
            lookHeld = false;
            ResetAssist();
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            ticked = false;
            FaceAim();
            sinceAim = FACE_RUN_DELAY;
            PutAwayItem();
            ShowStance();
            Rig.Follow(transform.position, CamYTarget(), AimYaw, AimPitch, motion.Stance, motion.Ads, 0f);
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
                SyncRig();
            Rig.ProcessSpring();
        }

        /// <summary>
        /// One physics tick (fighter.gd _physics_process's movement; player.gd keeps the tick's start and end): the body
        /// steps through the map's boxes, stands where the step leaves it and, alive, faces the aim.
        /// </summary>
        public void Tick()
        {
            BodiesFrame();                          // (the physics tick, before its shots: a death in it is this tick's)
            tickFrom = transform.localPosition;
            // (fighter.gd: a dead body's tick only falls: no take-off, update_locomotion or _set_model_aim)
            bool alive = motion.Alive;
            if (alive)
            {
                // fighter.gd _physics_process: stance_lock counts down first (FighterMotion.Step's own first step),
                // then _think (not frozen), the weapon's timers and the heal, then the movement.
                thinkLock = Math.Max(motion.StanceLock - FighterMotion.Dt, 0.0);
                if (!motion.Frozen)
                    Think(FighterMotion.Dt);
                thinkLock = -1.0;
                CombatTick(FighterMotion.Dt);
                StayTick(FighterMotion.Dt);
            }
            else
                stay.Drop();
            // the take-off (a jump from the floor standing: its sound, and model.on_jump() below), after _think, the weapon
            // and the heal
            bool takeOff = TakeOff();
            motion.ProneGoalYaw = ProneGoalYaw();   // (fighter.gd _turn_prone asks it after _think)
            motion = FighterMotion.Step(motion, world);
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            GVec3 by = motion.Nudged;
            if (by.x != 0f || by.y != 0f || by.z != 0f)
                tickFrom += GodotSpace.ToUnity(by);  // player.gd _nudged: the jump's stand-up moved the body for room
            motion.Nudged = default;
            tickTo = transform.localPosition;
            ticked = true;
            TellStanceRefused();                    // stance_refused.emit(STAND): the HUD says NO ROOM
            Landing();                              // fighter.gd: if _was_air and now_floor: _land()
            if (earlyJump.Goes(motion.OnFloor, FighterMotion.Dt) && motion.Alive)
                FighterMotion.DoJump(ref motion);   // (JUMP came just before the feet were down: the next tick takes off)
            if (motion.Alive)
                TurnToAim();
            PlaceHitZones(motion.BodyTurn);
            if (model != null && alive)
            {
                if (takeOff)
                    model.OnJump();
                // the end of _physics_process: local_v = Basis(UP, drawn_yaw()).inverse() * velocity
                GVec2 v = CharacterGait.LocalVelocity(motion.Velocity, DrawnYaw());
                model.Tick(v, motion.Stance, motion.OnFloor, motion.Sprinting, motion.Ads, FighterMotion.Dt);
                SetModelAim();
            }
            EmoteTick();
        }

        /// <summary>
        /// fighter.gd _set_model_aim(): the model's aim along the aim; a body turned off it (body_turn) points its gun
        /// the way it faces, and the chest's bend after the pitch fades out with the turn. Lying, the chest and the gun
        /// turn toward the aim as far as PRONE_FIRE_CONE (prone_twist): within that, the gun is along the aim.
        /// </summary>
        void SetModelAim()
        {
            double off = motion.BodyTurn + ProneTwist();
            if (Math.Abs(off) <= 0.01)
            {
                model.SetAim((float)AimPitch, CharacterModel.AimForward(AimYaw, AimPitch));
                return;
            }
            double pitch = AimPitch * Math.Max(Math.Cos(off), 0.0);
            model.SetAim((float)pitch, CharacterModel.AimForward(AimYaw + off, pitch));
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
            Rig.PitchAdd = recoil.Pitch * DegToRad;
            if (Rig.NeedsSweep(AimYaw + free.x + recoil.Yaw * DegToRad, AimPitch + free.y))
            {
                SyncRig();
                Rig.ProcessSpring();
            }
            if (motion.Alive)
                TurnToAim();
            // model.position = drawn_position() before super._process eases the nudge's offset on (_draw_offsets); the
            // camera follows the drawn place after it
            Vector3 bodyAt = DrawnPosition(fraction);
            DrawOffsets(delta);
            UpdateBodyTurn(delta);
            UpdateItemPreview();
            if (motion.Alive)
                EaseFreeLook(delta);
            ShowStance();
            Vector3 drawn = DrawnPosition(fraction);
            // model.position: at the drawn feet (the capsule: its centre half the stance's height up)
            Body.position = model != null ? bodyAt : bodyAt + Vector3.up * (float)(FighterMotion.StanceHeight(motion.Stance) * 0.5);
            PlaceHitZones(motion.BodyTurn);
            // player.gd _process: the climb, its sideways part and the kick ease back; the view takes them with the
            // shake (the global randf(), as Godot's), the zoom the gun's sight. A frame in which no time passes (the pause
            // menu: Godot's tree is paused then and runs no _process) keeps the last one's shake: the picture stands still.
            recoil.Ease(Weapon().SinceShot, delta);
            if (delta > 0f)
            {
                shakeX = (Pcg32.Global.Randf() - 0.5) * recoil.Shake * 0.6;
                shakeY = (Pcg32.Global.Randf() - 0.5) * recoil.Shake * 0.6;
            }
            Rig.Scoped = IsScoped();
            Rig.Sighted = motion.Ads && Sight == "2x";
            Rig.Middle = EmoteLook.Share(emoteLook, free);
            Rig.PitchAdd = (recoil.Pitch + shakeY + recoil.Punch) * DegToRad;
            Rig.Follow(drawn, CamYTarget(), AimYaw + free.x + (recoil.Yaw + shakeX) * DegToRad, AimPitch + free.y,
                motion.Stance, motion.Ads, delta);
            // _update_fade: head_position() is the head's hit zone, which Godot's _process puts on the drawn model's
            // bones (fighter.gd _update_hitboxes: the head bone HEAD_LIFT along head_up()); without the character model
            // the stand-in's zone (FighterBase's, at the tick's place) where the body is drawn. Close to the camera, or on
            // the crosshair's line (only a wall at his right shoulder brings him there), pixels of him are left out (Thinning).
            Vector3 head = model != null ? model.BonePosition("head") + model.HeadUp() * HEAD_LIFT
                : bodyAt + (HeadPosition() - transform.position);
            bool covers = motion.Alive && Rig.ShoulderIn && CoversCrosshair(Rig.Own.OnLine > 0f ? 2f * COVER_GAP : COVER_GAP);
            bool gone = Rig.UpdateFade(head, covers, model);
            if (model != null)
            {
                model.SetVisible(!gone);
                if (!gone)
                    model.SetThinned(Rig.Own);
            }
            else if (bodyRenderer.enabled == gone)
                bodyRenderer.enabled = !gone;
            ThinOthers();
        }

        /// <summary>
        /// drawn_position() in world space: between the last tick's start and end at `fraction` of the way, or where the
        /// body is when no tick ran since it was placed or it was moved outside a tick (a new round's spawn); plus the
        /// offset a stance change's nudge for room left, easing out (Fighter._ease_off: FighterMotionState.EaseOff).
        /// </summary>
        public Vector3 DrawnPosition(float fraction)
        {
            Vector3 local = DrawnPosition(ticked, tickFrom, tickTo, transform.localPosition, fraction) + GodotSpace.ToUnity(motion.EaseOff);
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
        public double BodyTurn => motion.BodyTurn;

        /// <summary>fighter.gd drawn_yaw(): the yaw the body is drawn at, aim_yaw + body_turn (Godot radians, a GDScript float).</summary>
        public double DrawnYaw() => AimYaw + motion.BodyTurn;

        /// <summary>
        /// player.gd facing_mode(): how the drawn body faces now: "aim", "run" or "hold"; "" once eliminated (the fall
        /// plays where the body faced). Knocked and the victory pose (victory_cam) face the crosshair.
        /// </summary>
        public string FacingMode()
        {
            if (!motion.Alive)
                return "";
            if (motion.Knocked || VictoryCam || ActsAlongAim() || (StickMoves() && sinceAim < FACE_RUN_DELAY))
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
        /// body_turn 0 and, alive, the body turned to the aim now (an aim turned since the last tick). Lying, it turns over
        /// to the aim at its own pace instead (FighterBodies.TurnProne: only as far as it fits): the drawn body stays the
        /// way it lies, its chest and gun turned toward the aim as far as PRONE_FIRE_CONE (prone_twist).
        /// </summary>
        public void FaceAim()
        {
            motion.BodyTurn = motion.Stance == MotionStance.Prone && motion.Alive
                ? GMath.Wrapf(motion.ProneYaw - AimYaw, -Math.PI, Math.PI) : 0.0;
            turnAim = AimYaw;
            if (motion.Alive)
                TurnToAim();
            Body.localRotation = DrawnBodyRotation(motion.BodyTurn);     // model.rotation.y = body_turn
            if (model != null)
            {
                model.Twist = ProneTwist();
                SetModelAim();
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
            bool lying = motion.Stance == MotionStance.Prone && motion.Alive;
            if (lying)
            {
                // Lying, the body faces the way it lies (FighterBodies.TurnProne turns it in the tick, after the facing).
                motion.BodyTurn = GMath.Wrapf(motion.ProneYaw - AimYaw, -Math.PI, Math.PI);
            }
            else if (mode == "hold")
            {
                motion.BodyTurn = GMath.Wrapf(motion.BodyTurn - d, -Math.PI, Math.PI);
            }
            else if (mode != "")              // (eliminated: the fall plays where the body faced, no turn)
            {
                double goal = mode == "run" ? RunTurn() : 0.0;
                double step = GMath.Wrapf(goal - motion.BodyTurn, -Math.PI, Math.PI) * (1.0 - Math.Exp(-BODY_TURN_RATE * delta));
                double most = BODY_TURN_MAX * delta;
                motion.BodyTurn = GMath.Wrapf(motion.BodyTurn + GMath.Clampf(step, -most, most), -Math.PI, Math.PI);
                if (Math.Abs(GMath.Wrapf(goal - motion.BodyTurn, -Math.PI, Math.PI)) < 0.003)
                    motion.BodyTurn = goal;
            }
            Body.localRotation = DrawnBodyRotation(motion.BodyTurn);     // model.rotation.y = body_turn (with the drawn lean)
            if (model != null)
            {
                // The held body looks where the camera looks (the head and a little of the chest), up to HEAD_FOLLOW;
                // with the camera round at its face it looks ahead again. Running it looks where it runs.
                double want = mode == "hold" && Math.Abs(motion.BodyTurn) < 1.9 ? GMath.Clampf(-motion.BodyTurn, -HEAD_FOLLOW, HEAD_FOLLOW) : 0.0;
                if (lying)
                    want = ProneTwist();      // lying: the chest toward the aim, as far as it turns (the gun with it)
                model.Twist = GMath.Lerp(model.Twist, want, 1.0 - Math.Exp(-6.0 * delta));
            }
        }

        // _process: a sprint's free look lasts while the sprint does (a jump's until the finger is up). Once the eye
        // button is let go (and no run's free look goes on), the free look's offset eases back to nothing (12/s;
        // AIR_LOOK_RETURN after the run's free look, which ends once it is nearly back).
        void EaseFreeLook(float delta)
        {
            if (emoteLook.Frame(ref free, AimPitch, ShownFromTheFront(), StickMoves(), delta))
                return;
            if (airLook)
            {
                if (motion.Sprinting)
                    lookSprint = true;
                else if (lookSprint)
                {
                    airLook = false;
                    lookSprint = false;
                }
            }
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
        /// and through a sight the zoom ("the same speed across the screen") and the sight's own share (LookTurn.SightShare).
        /// </summary>
        public double LookDegPerPx(float viewHeight)
        {
            double rate = LookDegPerPx(viewHeight, Setting(SensKey(Sight, motion.Ads), SENS_GENERAL_DEFAULT));
            if (motion.Ads)
                rate *= Math.Tan(Rig.Fov * DegToRad * 0.5) / Math.Tan(PlayerCamera.HipFov * DegToRad * 0.5) * LookTurn.SightShare(Sight);
            return rate;
        }

        /// <summary>player.gd look_travel(), the old look's (OnlineControls' stroke still turns by it): LookTurn.TravelOld.</summary>
        public static double LookTravel(double d) => LookTurn.TravelOld(d);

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
        /// player.gd air_look_allowed(): whether a look stroke that starts to move now is the run's free look: run mode TAP
        /// or DRAG (not MIXED), alive, running (the stick) and sprinting or in the air, with nothing that faces the crosshair
        /// and not the eye button's free look (nor the victory pose).
        /// </summary>
        public bool AirLookAllowed() => (long)Setting("run_mode", 2.0) != 2 && motion.Alive && !motion.Knocked && StickMoves()
            && (motion.Sprinting || !motion.OnFloor) && !ActsAlongAim() && !freeLook && !VictoryCam;

        /// <summary>
        /// player.gd acts_along_aim(): what makes the body face the crosshair: firing, aiming down a sight (or the held
        /// sniper scope), an item in hand or a throw on its way.
        /// </summary>
        public bool ActsAlongAim() => firing || motion.Ads || scopeHold || ReadyItem != "" || itemHeld || Throwing;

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
        public void SetSprint(bool on)
        {
            if (on && !sprintAsked)
                EndStay();
            sprintAsked = on;
            FighterMotion.SetSprint(ref motion, on, firing);
        }

        // RUN, a jump, the reload, another gun, a medkit and what else the thumb begins while the scope stays up after a shot: it comes
        // down at once, and it does not come back.
        void EndStay()
        {
            if (stay.Up)
                motion.Ads = false;
            stay.Drop();
        }

        // The scope after a shot through it (ScopeStay): up a moment, down, and up again where SCOPE had opened it.
        void StayTick(double delta)
        {
            if (stay.Up && !motion.Ads)
                stay.Drop();                    // (something else took it down)
            int step = stay.Step(delta);
            if (step < 0)
                motion.Ads = false;
            else if (step > 0 && !sprintAsked && !motion.Healing && !motion.Knocked && !motion.Reviving && ReadyItem == "" && !itemHeld
                && !Weapon().Reloading && ScopeType() == "sniper")
                motion.Ads = true;
        }

        /// <summary>player.gd add_look() on the screen (the drag and Screen.height in the same pixels).</summary>
        public void AddLook(Vector2 relPx, bool fromFireButton = false) => AddLook(relPx, fromFireButton, Screen.height);

        /// <summary>
        /// player.gd add_look(): a look drag of `rel` pixels (y down) on a view `viewHeight` pixels high. How far it turns
        /// follows the finger's place from where it went down (LookTurn); a drag on FIRE turns at Fire Button Drag percent of
        /// the view's own (sens_fire); a look-area stroke that starts to move in a sprint, or in a jump while running
        /// (air_look_allowed), turns only the camera, the run's free look, until it ends. On a target the aim assist's friction, column and
        /// drag regions turn it (AssistedLook).
        /// </summary>
        public void AddLook(Vector2 rel, bool fromFireButton, float viewHeight)
        {
            if (!motion.Alive || (WinsWithEmote && !emoteLook.On))
                return;                         // (won: the view holds until it goes round to his front)
            float vh = Mathf.Max(viewHeight, 1f);
            double degPerPx = LookDegPerPx(viewHeight);
            if (!fromFireButton && emoteLook.On)
            {
                // An emote: the camera goes round him where the thumb takes it, his aim stays (EmoteLook).
                emoteLook.Take();
                strokes[0].Move(rel.x / (double)vh, rel.y / (double)vh, out double about, out double over);
                free.x = (float)(free.x - about * vh * degPerPx * DegToRad);
                free.y = ClampFreePitch(free.y - over * vh * degPerPx * DegToRad);
                return;
            }
            if (!fromFireButton && lookHeld && (airLook || AirLookAllowed()))
            {
                // The run's free look: the camera goes round, the aim (the run) stays.
                airLook = true;
                freeAir = true;
                lookSprint = lookSprint || motion.Sprinting;
                strokes[0].Move(rel.x / (double)vh, rel.y / (double)vh, out double round, out double low);
                free.x = (float)(free.x - round * vh * degPerPx * DegToRad);
                free.y = ClampFreePitch(free.y - low * vh * degPerPx * DegToRad);
                return;
            }
            if (fromFireButton)
                degPerPx *= Math.Max(Setting("sens_fire", SENS_FIRE_DEFAULT), 1.0) / 100.0;
            int k = fromFireButton ? 1 : 0;
            strokes[k].Move(rel.x / (double)vh, rel.y / (double)vh, out double side, out double down);
            AssistedLook(rel, degPerPx, side, down, strokes[k].UpRate, vh);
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
            strokes[k].Begin(plain);
            if (k == 0)
            {
                lookHeld = true;
                airLook = false;
                lookSprint = false;
            }
        }

        /// <summary>player.gd look_end(): the look area's finger is up: the run's free look ends (the camera eases back).</summary>
        public void LookEnd()
        {
            lookHeld = false;
            airLook = false;
            lookSprint = false;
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
                lookSprint = false;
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

        /// <summary>
        /// player.gd do_jump(): the next tick on the floor jumps (from a crouch or prone it stands up). Pressed in the air it
        /// waits a moment for the floor (EarlyJump; player.gd's is lost, Feel.OldJump).
        /// </summary>
        public void DoJump()
        {
            EndStay();
            if (!Feel.OldJump && motion.Alive && !motion.Knocked && !motion.OnFloor)
                earlyJump.Press();                  // (the tick in the air drops it: it waits for the floor)
            FighterMotion.DoJump(ref motion);
        }

        /// <summary>
        /// player.gd toggle_crouch(): stand from a crouch, else crouch (from prone too); false when the body has no room
        /// for the new stance (Fighter.set_stance): the HUD says so. A nudge for room moves the body at once.
        /// </summary>
        public bool ToggleCrouch()
        {
            bool done = FighterMotion.ToggleCrouch(ref motion, world);
            FollowNudge();
            return done;
        }

        /// <summary>player.gd toggle_prone(): stand from prone, else go prone; false when the body has no room for it.</summary>
        public bool ToggleProne()
        {
            bool done = FighterMotion.ToggleProne(ref motion, world);
            FollowNudge();
            return done;
        }

        /// <summary>
        /// player.gd _prone_goal_yaw(): lying, the body turns over (at PRONE_TURN_RATE, as far as it fits) to where it
        /// would face on its feet: the crosshair ("aim"), where it crawls ("run"), or it stays ("hold").
        /// </summary>
        public double ProneGoalYaw()
        {
            switch (FacingMode())
            {
                case "aim":
                    return AimYaw;
                case "run":
                    return GMath.Wrapf(AimYaw + RunTurn(), -Math.PI, Math.PI);
            }
            return motion.ProneYaw;
        }

        /// <summary>player.gd _nudged(by): a nudge for room within a tick: the tick's start goes with it (the drawn body is
        /// eased over by the nudge's offset, not drawn there twice).</summary>
        protected override void Nudged(Vector3 by)
        {
            if (ticked)
                tickFrom += by;
        }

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

        /// <summary>The player as a fighter (the HUD's player.fighter: its view).</summary>
        public IFighterView Fighter => this;

        /// <summary>
        /// player.gd cancel_input(): lets go of FIRE without the release shooting (the pause, a round's end): a held
        /// sniper scope closes instead of firing, a held item stays in hand.
        /// </summary>
        public void CancelInput()
        {
            if (scopeHold)
            {
                scopeHold = false;
                motion.Ads = false;
            }
            firing = false;
            itemHeld = false;
        }

        /// <summary>
        /// player.gd ready_item: the item in hand, "wall" or "grenade" (FIRE puts it down or throws it), else "" (use_shield,
        /// use_grenade take one: Player.Items.cs); a new round puts it away.
        /// </summary>
        public string ReadyItem { get; private set; } = "";

        // ------------------------------------------------------------------ the trigger, the sight, the kit (player.gd)

        /// <summary>
        /// player.gd set_firing(on): FIRE down or up. FIRE's drag is a stroke of its own; a new press forgets the aim's
        /// hold and clicks on an empty magazine; the first shot waits for the press's drag to settle (_shot_wait: at once
        /// without the aim assist), a quick tap still fires one; firing stops the heal and the sprint, snaps the free look
        /// back and turns the body to the crosshair. A sniper's FIRE held through the scope (the setting hold_fire_scope)
        /// scopes in, and letting go fires. With a wall or a grenade in hand FIRE only holds it: letting go puts the wall
        /// down or throws the grenade. (Firing cancels a revive: the team modes'.)
        /// </summary>
        public void SetFiring(bool on)
        {
            if (on)
            {
                LookBegin(true, false);
                EndEmote();
                emoteLook.Drop();
            }
            // A wall or grenade in hand: FIRE puts it down / throws it when it is let go (a hold aims it first, the fire
            // button's drag still turns the view).
            if (ReadyItem != "" || itemHeld)
            {
                if (on && motion.Alive)
                {
                    itemHeld = true;
                }
                else if (!on && itemHeld)
                {
                    itemHeld = false;
                    UseReadyItem();
                }
                return;
            }
            FireCancelsRevive(on);              // firing cancels a revive (DUO / SQUAD: Player.Team.cs)
            bool was = firing;
            firing = on && motion.Alive && !motion.Knocked;
            if (firing && !was)
            {
                if (tapWaits)
                    TapGoes();                          // (the tap before still has its shot)
                ForgetAimHold();                        // a new press: whom FIRE catches, and where, is decided afresh
                pressDrag = dragHeadLeft > 0.0;         // (a flick just before the press: its first shot)
                WeaponState w = Weapon();
                if (!Weapons.IsMelee(w.Def) && !w.Infinite() && w.Ammo <= 0)
                    Play("dry_click", -6.0);            // (an empty magazine: the click, then the reload)
            }
            bool holdScope = Setting("hold_fire_scope", 1.0) != 0.0;
            // (a sniper waits too when its press fires from the hip; through the scope it fires at once)
            bool hipSniper = ScopeType() == "sniper" && !motion.Ads && !holdScope;
            if (firing && !was && (ScopeType() != "sniper" || hipSniper) && !Weapons.IsMelee(Weapon().Def))
                shotWait = 0.0;
            else if (!firing && was && shotWait >= 0.0)
            {
                tapWaits = TapWaits();                  // a quick tap still fires (beside an enemy: once the crosshair is on him, Think)
                if (!tapWaits)
                {
                    shotWait = -1.0;
                    FireOnce();
                }
            }
            if (firing && motion.Healing)
                CancelHeal();
            if (firing)
            {
                motion.Sprinting = false;
                if (freeAir)
                {
                    // The run's free look: the aim turns to where the camera's crosshair is (the view stays).
                    motion.AimYaw += free.x;
                    AimPitch = Math.Min(Math.Max(AimPitch + free.y, PlayerCamera.PITCH_MIN * DegToRad), PlayerCamera.PITCH_MAX * DegToRad);
                    airLook = false;
                    freeAir = false;
                    lookSprint = false;
                }
                freeLook = false;                       // shots go where you aim: the camera snaps back first
                free = Vector2.zero;
                FaceAim();
            }
            if (ScopeType() == "sniper" && holdScope)
            {
                if (firing && !was && (!motion.Ads || (stay.Up && scopeByFire)))
                {
                    scopeByFire = !stay.Returns;    // (SCOPE had it open and it was to come back: it still does)
                    stay.Drop();
                    motion.Ads = true;
                    scopeHold = true;
                    firing = false;
                }
                else if (!on && scopeHold)
                {
                    scopeHold = false;
                    FireOnce();
                    if (!stay.Up)
                        motion.Ads = false;         // (no shot: down at once)
                }
            }
        }

        // _fire_once()
        void FireOnce()
        {
            if (Weapon().CanFire())
                TryFire();
        }

        /// <summary>
        /// player.gd toggle_ads(): the sight on or off (not eliminated, healing, knocked, with an item in hand or the
        /// fists): no sprint, the body to the crosshair.
        /// </summary>
        public void ToggleAds()
        {
            if (!motion.Alive || motion.Healing || motion.Knocked || ReadyItem != "" || Weapons.IsMelee(Weapon().Def))
                return;
            EndEmote();
            if (emoteLook.On || EmoteLook.Share(emoteLook, free) > 0f)
            {
                emoteLook.Drop();       // (round him, or on its way back: a sight looks where he aims)
                free = Vector2.zero;
            }
            motion.Ads = !motion.Ads;
            stay.Drop();
            scopeByFire = false;
            if (motion.Ads)
                help.OpenSight();       // (somebody near the crosshair: the view turns onto him once)
            motion.Sprinting = false;
            scopeHold = false;
            FaceAim();
            Play("ui_select", -10.0);
        }

        /// <summary>player.gd do_reload(): the item in hand goes away, the reload starts (start_reload).</summary>
        public void DoReload()
        {
            PutAwayItem();
            StartReload();
        }

        /// <summary>player.gd select_weapon(i): the kit's weapon `i` in hand (switch_weapon), the sight down.</summary>
        public void SelectWeapon(int index)
        {
            PutAwayItem();
            SwitchWeapon(index);
            motion.Ads = false;
            scopeHold = false;
        }

        /// <summary>player.gd use_medkit(): the heal starts, or stops when one goes on.</summary>
        public void UseMedkit()
        {
            PutAwayItem();
            if (motion.Healing)
                CancelHeal();
            else
                StartHeal();
        }

        public int Ammo => Weapon().Ammo;

        /// <summary>The magazine's size (weapons[current].def.mag; -1 for the fists).</summary>
        public int Mag => Weapon().Def.Mag;

        public int Reserve => Weapon().Reserve;
        public bool Infinite => Weapon().Infinite();
        public bool Reloading => Weapon().Reloading;
        public float ReloadProgress() => (float)Weapon().ReloadProgress();

        /// <summary>player.gd is_scoped(): aiming through a sniper scope.</summary>
        public bool IsScoped() => motion.Ads && ScopeType() == "sniper";

        /// <summary>The picture is taken at the gun, through a scope or a 2x sight: the man and his muzzle are not in it.</summary>
        public bool LooksThrough => motion.Ads && (Sight == "2x" || IsScoped());

        /// <summary>player.gd scope_type(): the gun in hand's scope, "reddot", "sniper" or "none".</summary>
        public string ScopeType() => Weapon().Def.Scope;

        /// <summary>
        /// The HUD's red crosshair: crosshair_on_target (the crosshair's line meets a fighter within the gun's reach), or FIRE would
        /// catch somebody now (the aim help: Player.Assist.cs). In a sniper's scope: the bullet hits (AimHelp.ScopeRed).
        /// </summary>
        public bool CrosshairOnTarget => IsScoped() ? scopeRed : crosshairOnTarget || (!Feel.OldHelp && help.PullReady);
        public bool CrosshairBlocked => cover.Blocked && motion.Alive;
        public Vector3 CrosshairBlockedAt => cover.At;

        /// <summary>player.gd current_spread() (degrees), as the HUD's crosshair draws it.</summary>
        public float CurrentSpread() => (float)SpreadNow();

        /// <summary>
        /// player.gd current_spread(): fighter.gd's, then the player's own (PlayerRecoil.PlayerSpread): on the target with the
        /// aim assist, as the match has it (combat.js currentSpread; player.gd, Feel.OldKick: also held on its column), the
        /// spray's growth counts a quarter and the cone shrinks with the assist's strength; the first bullet after a pause with
        /// half the cone.
        /// </summary>
        public override double SpreadNow()
        {
            bool onTarget = (crosshairOnTarget || (Feel.OldKick && onColumn && (anchor == "body" || anchor == "head"))) && AssistActive();
            return PlayerRecoil.PlayerSpread(base.SpreadNow(), Weapon(), onTarget, AssistStrength());
        }

        /// <summary>
        /// player.gd sight_of(def): "sniper" (the full scope), "2x" (a red-dot gun whose kit lists SCOPE 2X), "reddot" or
        /// "none" (iron sights, fists).
        /// </summary>
        public static string SightOf(WeaponDef def)
        {
            string s = def.Scope;
            if (s == "reddot" && Array.IndexOf(def.Attach, "SCOPE 2X") >= 0)
                return "2x";
            return s;
        }

        /// <summary>A weapon in hand: its sight (Sight) and its zoom (the rig's AdsFov), then weapon_switched.</summary>
        protected override void OnWeaponSwitched()
        {
            WeaponDef d = Weapon().Def;
            Sight = SightOf(d);
            if (Rig != null)
                Rig.AdsFov = (float)PlayerCamera.SightFov(d.AdsFov);
            base.OnWeaponSwitched();
        }

        /// <summary>
        /// player.gd die(): the item in hand goes away, what the player still carried is kept for the SPECTATING card
        /// (kit_at_death), then fighter.gd's (the spectating: the arena's).
        /// </summary>
        public override void Die(FighterBase killer, bool headshot = false)
        {
            PutAwayItem();
            earlyJump.Forget();
            if (motion.Alive)
                KitAtDeath = new GDict { ["walls"] = (long)Shields, ["frags"] = (long)Grenades, ["medkits"] = (long)Medkits };
            base.Die(killer, headshot);
        }

        /// <summary>
        /// player.gd _think: the thumb's vertical drag since the last tick (its net travel since the press decides whether
        /// it has dragged; any quick movement delays the first shot), the aim assist (_update_aim_assist: the red
        /// crosshair, the target, the hold and the pull) and the drag headshot (_update_drag_head); then the trigger: the
        /// first shot of a press leaves once the drag that began with the press stops (or never came; at once with
        /// manual aim), a held trigger fires on (_try_fire), an empty magazine reloads by itself.
        /// </summary>
        void Think(double delta)
        {
            double up = -vDrag;
            double side = xDrag;
            vTravel -= vDrag;
            vMoved = vDrag != 0.0;
            sinceVMove = Math.Abs(vDrag) > 0.004 ? 0.0 : sinceVMove + delta;
            vDrag = 0.0;
            xDrag = 0.0;
            UpdateAimAssist(delta);
            LookPastTheGun(delta);
            UpdateDragHead(up, side, delta);
            if (tapWaits)
            {
                shotWait += delta;
                if (help.Caught == null || help.Arrived || shotWait >= AimHelp.SHOT_S - 1e-9)
                    TapGoes();
            }
            else if (firing && shotWait >= 0.0)
            {
                shotWait += delta;
                pressDrag = pressDrag || dragHeadLeft > 0.0;
                // beside a target: the help puts the crosshair on it first (the old one's pull: at most DRAG_SHOT_WINDOW)
                bool settling = Feel.OldHelp
                    ? assistTarget != null && aimZone == "" && !onColumn && shotWait < AimAssist.DRAG_SHOT_WINDOW
                    : help.Caught != null && !help.Arrived && shotWait < AimHelp.SHOT_S - 1e-9;
                if (!AssistActive() || ((shotWait >= AimAssist.DRAG_SHOT_WINDOW
                    || (shotWait >= AimAssist.DRAG_SHOT_START && sinceVMove >= 0.03)) && !settling))
                {
                    shotWait = -1.0;
                    TryFire();
                }
            }
            else if (firing)
            {
                TryFire();
            }
            else
            {
                WeaponState w = Weapon();
                if (!w.Infinite() && w.Ammo <= 0 && !w.Reloading)
                    StartReload();
            }
        }

        /// <summary>
        /// player.gd _try_fire(): not while reloading, cooling down or changing stance; an empty magazine reloads; else
        /// the rig turns to the aim with the climb (_sync_aim_rig), the shot leaves along the crosshair's line
        /// (_shot_ray), into the torso of the fighter the crosshair is red on (_magnet_dir), or to the head when a drag
        /// headshot is armed (_drag_head_dir: a bullet, a shotgun's centre pellets; one per flick), the recoil kicks
        /// (_apply_recoil: held by the assist on a target) and a sniper's scope drops after the shot (bolt action).
        /// </summary>
        void TryFire()
        {
            WeaponState w = Weapon();
            double stanceLock = thinkLock >= 0.0 ? thinkLock : motion.StanceLock;
            if (w.Reloading || w.Cooldown > 0.0 || stanceLock > 0.0)
                return;
            if (!w.Infinite() && w.Ammo <= 0)
            {
                StartReload();
                return;
            }
            if (!ProneFacesAim())
                return;                 // lying turned away: the body turns over to the aim first (a drag waits)
            SyncRig();
            ShotRay(out Vector3 start, out Vector3 line);
            Vector3 fwd = MagnetDir(start, line);
            Vector3 headDir = DragHeadDir(start);
            pressDrag = false;
            if (headDir != Vector3.zero)
            {
                // A drag headshot: a bullet goes to the head, a shotgun's centre pellets do (focus_*).
                int pellets = w.Def.Pellets;
                FocusDir = GodotSpace.ToGodot(headDir);
                FocusPellets = pellets <= 1 ? 1 : Math.Max(1, (int)Math.Round(pellets * AimAssist.DRAG_HEAD_PELLETS, MidpointRounding.AwayFromZero));
                FocusSpread = AimAssist.DRAG_HEAD_SPREAD;
                if (pellets <= 1)
                    fwd = headDir;
            }
            if (PerformShot(start, fwd))
            {
                if (headDir != Vector3.zero)
                {
                    dragShots++;
                    dragHeadLeft = 0.0;                 // one per flick: the next bullets are the body hold's
                    flickSpent = true;
                    help.HeadshotGone();
                }
                // The climb; the assist on a target takes in all but recoil_show of it, and on the body (not while a
                // drag headshot holds the head) never more than up to the top (_climb_top) over the hold.
                bool held = AssistEngaged();
                if (recoil.Apply(w, motion.Ads, motion.Stance, rng, held, held ? ClimbCap() : double.NaN, ref AimPitch))
                    Vibrate(25, "shooting");            // a shotgun's or a sniper rifle's shot
                if (ScopeType() == "sniper" && motion.Ads && !scopeHold)
                    stay.Shot(w.Def.Id, w.Def.Interval, !scopeByFire);
            }
        }

        /// <summary>
        /// game.gd vibrate(ms, kind): a buzz of `ms` when the settings' VIBRATION row of `kind` is on (GameState's
        /// VibrationOn; no GameState: a new install's, whose "shooting" is off), on a phone (OS.has_feature("mobile")).
        /// </summary>
        public static void Vibrate(int ms, string kind)
        {
            if (!Services.TryGet<GameState>(out var game) || !game.VibrationOn(kind))
                return;
            if (Services.TryGet<IPlatform>(out var platform) && platform.HasFeature("mobile"))
                platform.Vibrate(ms);
        }

        /// <summary>
        /// player.gd _shot_ray(): the line a shot leaves along before spread: the camera's crosshair line (as the rig
        /// stands after SyncRig), from level with the eyes. Unity space.
        /// </summary>
        public void ShotRay(out Vector3 start, out Vector3 fwd)
        {
            Rig.CameraRay(out Vector3 origin, out fwd);
            start = origin + fwd * Mathf.Max(Vector3.Dot(EyePosition() - origin, fwd), 0f);
        }

        /// <summary>
        /// player.gd _sync_aim_rig(): the rig turned to the aim, the free look and the climb of this moment (not the kick
        /// or the shake, which only the frame draws).
        /// </summary>
        void SyncRig()
        {
            if (!motion.Alive || (VictoryCam && !WinsWithEmote))
                return;                         // the eliminated and the victory view turn in the frame (Player.Spectate.cs)
            Rig.PitchAdd = recoil.Pitch * DegToRad;
            Rig.SyncAim(AimYaw + free.x + recoil.Yaw * DegToRad, AimPitch + free.y);
        }

        /// <summary>
        /// player.gd _crosshair_meets(f): the crosshair's line (_shot_ray) meets `f` before any cover, within the gun's
        /// reach (the checks compare it with the red crosshair).
        /// </summary>
        public bool CrosshairMeets(FighterBase f)
        {
            if (Rig == null)
                return false;
            ShotRay(out Vector3 start, out Vector3 fwd);
            if (!Trace(start, fwd, (float)(Weapon().Def.Range * 1.6), Layers.HitscanMask, out RaycastHit hit))
                return false;
            return HitZone.OwnerOf(hit.collider) == f;
        }

        /// <summary>The recoil now (player.gd recoil_pitch, recoil_yaw, _punch, shake).</summary>
        public PlayerRecoil Recoil => recoil;

        /// <summary>hit_landed(target, amount, headshot, pos, killed): each shot's report (FighterBase.AfterShot).</summary>
        public event Action<IFighterView, float, bool, Vector3, bool> HitLanded
        {
            add => hitLanded += value;
            remove => hitLanded -= value;
        }

        /// <summary>damaged(amount, from_pos, headshot, attacker): each hit taken (FighterBase.TakeDamage).</summary>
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

        /// <summary>The id a friend request goes to (arena.gd watched_player_id): never the own player's.</summary>
        public string PlayerId => "";

        /// <summary>global_position: the feet, in Unity space (where the last tick left them).</summary>
        public Vector3 Position => transform.position;

        /// <summary>fighter.gd drawn_yaw() (aim_yaw + body_turn) as the view takes it: a float, Godot radians.</summary>
        public float DrawnYawGodot => (float)DrawnYaw();

        // ------------------------------------------------------------------ IKitView and IHudPlayerView: what hud.gd reads

        int IKitView.KitSize => WeaponCount;
        int IKitView.AmmoOf(int index) => index >= 0 && index < WeaponCount ? WeaponAt(index).Ammo : 0;
        int IKitView.ReserveOf(int index) => index >= 0 && index < WeaponCount ? WeaponAt(index).Reserve : 0;

        /// <summary>
        /// player.gd kit_at_death: {"walls", "frags", "medkits"} the player still carried when eliminated (Die), {} before
        /// its first elimination; the HUD shows it only while the player is out of the round.
        /// </summary>
        public GDict KitAtDeath { get; private set; } = new GDict();

        // last_shot_time on the app's clock, as the HUD reads it (UiTime.TicksMs / 1000: the registered IClock's, else the
        // whole milliseconds of realtimeSinceStartupAsDouble, as Godot's get_ticks_msec): FighterBase.LastShotTime is on
        // FighterBase.Clock, so the shot's age carries over; -99 before the first shot
        double IHudPlayerView.LastShotTime => LastShotTime <= -99.0 ? -99.0 : AppSeconds() - (Now() - LastShotTime);

        static double AppSeconds() =>
            (Services.TryGet<IClock>(out var clock) ? clock.TicksMs : (long)(Time.realtimeSinceStartupAsDouble * 1000.0)) / 1000.0;

        bool IHudPlayerView.CanSee(Vector3 point) => CanSee(point);

        // grenade_arc() as the HUD's array: GrenadeArc's points, in an array of that length kept for the next call of the
        // same length (the arc is drawn every frame a grenade is in hand: nothing allocated per frame once seen)
        Vector3[][] arcArrays;

        Vector3[] IHudPlayerView.GrenadeArc()
        {
            var points = GrenadeArc();
            int n = points.Count;
            arcArrays ??= new Vector3[GrenadeRules.ARC_STEPS + 2][];
            Vector3[] a = arcArrays[n] ??= new Vector3[n];
            for (int i = 0; i < n; i++)
                a[i] = points[i];
            return a;
        }

        /// <summary>
        /// global_position = `pos` and velocity = Vector3.ZERO, as the Godot tests place the player (tests/aim_lab.gd
        /// _place) and Bot.Place the bot: the body moved outside a tick (Unity space, the arena's own), drawn where it is
        /// until the next tick (drawn_position); the rest of the player as it was (its look, stance, hands and camera:
        /// ResetForRound would set those too), and its floor state carries on, as a CharacterBody3D's does. The tours
        /// lane's shared edit (append-only): the integration pass signs it off.
        /// </summary>
        public void Place(Vector3 pos)
        {
            motion.Position = GodotSpace.ToGodot(pos);
            motion.Velocity = default;
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            PublishBody();
        }
    }
}
