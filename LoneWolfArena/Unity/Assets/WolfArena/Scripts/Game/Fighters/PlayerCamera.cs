using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game
{
    /// <summary>
    /// The player's over-the-shoulder camera: scripts/player.gd's _build_camera, the camera lines of _process and the
    /// own model's hiding of _update_fade at the pin 19eeff1, for the living player's own view. The rig stands at the
    /// body's drawn position, _cam_y up (the eye height + 0.02: CAM_HEIGHT standing), turns by the view's yaw, then by
    /// its pitch (clamped to PITCH_MIN..PITCH_MAX); the spring arm starts at the pivot, CAM_SHOULDER right of the head
    /// (and Raise up in the view's own axes while he is low), so the crosshair's ray passes clear of the own body, whose head
    /// is left of the crosshair, never on it, and the camera hangs the spring's length behind that: CAM_DIST
    /// (x 0.9 prone), ADS_DIST aiming down a sight (the pivot then ADS_PIVOT), SCOPE_DIST through a sniper scope (first
    /// person: no pivot). Godot's fov is vertical, as Unity's: HipFov, eased to the gun's ads_fov while aiming (SightFov).
    /// The pull-in: "a sphere this big (CAM_RADIUS) is swept from the head to the pivot (a container at the right
    /// side, a low roof) and the spring arm sweeps it behind (a wall at the back), against the map and the deployed
    /// walls (CAM_MASK: Layers.CamMask), so the view never cuts into a wall". Both sweeps are Godot's cast_motion
    /// (GodotPhysics3D): the safe fraction of an 8-step search for the first contact (SafeFraction), so the camera
    /// stops where Godot's stops, a little short of the wall. As Godot's SpringArm3D, the spring arm sweeps at the
    /// physics tick (ProcessSpring, from where the last frame left the rig and with its pivot and length, turned to the
    /// aim of that moment first: SyncAim, player.gd _sync_aim_rig) and the camera keeps that length until the next
    /// sweep, while the step to the pivot is swept every frame. THAT IS THE AIM'S ARM; how far back the picture itself hangs is
    /// the game's own (PlayerCamera.Arm.cs: no jumps, nothing that only passes pulls it in). In the scope
    /// the own model is hidden ("no view from inside it"); with the camera near him, or his body on the crosshair's line, single
    /// pixels of him are left out (Thinning; Godot's was gone altogether within HEAD_CLEAR of the head, 0.45 m). Yaw and pitch are Godot radians; places are Unity space.
    /// Not here: the eliminated player's and the spectator's view (PlayerCamera.Out.cs).
    /// </summary>
    public sealed partial class PlayerCamera
    {
        public const float CAM_HEIGHT = 1.62f;

        /// <summary>
        /// Where the view hangs (m): CAM_DIST behind its pivot, and that CAM_SHOULDER right of his eyes, at his head's height while he
        /// stands (Raise): over a wall that hides him he sees no more than he shows. The match server's rig has the same numbers
        /// (combat.js VIEW). _OLD: the Godot game's (Feel.OldView), 0.2 m over his eyes.
        /// </summary>
        public const float CAM_SHOULDER = 0.48f, CAM_SHOULDER_OLD = 0.55f;
        public const float CAM_DIST = 3f, CAM_DIST_OLD = 3.25f;
        public const float CAM_RAISE_OLD = 0.2f;

        /// <summary>So far over his eyes (+ 0.02 m) the pivot is while he crouches and while he lies: the view is 1.62, 1.36 and 0.51 m
        /// over the ground (Raise).</summary>
        public const float RAISE_CROUCH = 0.22f, RAISE_PRONE = 0.09f;

        public const float CAM_RADIUS = 0.18f;     // the sphere both sweeps move (spring.shape, _cam_query.shape)
        public const float ADS_DIST = 1.5f;
        public const float FOV_HIP = 60f;          // the view from the hip, degrees high: a fighter stands 1.168 times as tall ...
        public const float FOV_HIP_OLD = 68f;      // ... as in the Godot game's (Feel.OldView)
        public const float PITCH_MIN = -70f;       // degrees
        public const float PITCH_MAX = 62f;
        public const float NEAR = 0.06f;           // _build_camera: camera.near, camera.far
        public const float FAR = 600f;
        public const float SCOPE_DIST = 0.05f;     // _process: "the scope view is first person"

        /// <summary>
        /// So much nearer than the arm of his aim the picture hangs behind a man who crouches or lies (m): 2.45 and 1.8 m from his
        /// shoulder. Low on the ground he was a small figure in a wide room. The lens only goes along its line: the arm's sweep, the shot
        /// and the match server's rig know nothing of it, and where a wall has it nearer still, that counts.
        /// </summary>
        public const float CROUCH_NEARER = 0.55f, PRONE_NEARER = 0.9f;

        /// <summary>_process's pivot while aiming down a sight, of a man who stands (Godot space, in the pitch node's axes).</summary>
        public static readonly Vector3 ADS_PIVOT = new Vector3(0.42f, 0f, 0f), ADS_PIVOT_OLD = new Vector3(0.42f, CAM_RAISE_OLD * 0.5f, 0f);

        /// <summary>The pivot from the hip, of a man who stands: CAM_SHOULDER right (Godot space).</summary>
        public static readonly Vector3 HIP_PIVOT = new Vector3(CAM_SHOULDER, 0f, 0f), HIP_PIVOT_OLD = new Vector3(CAM_SHOULDER_OLD, CAM_RAISE_OLD, 0f);

        /// <summary>The view from the hip now, degrees high (Feel.OldView: the Godot game's).</summary>
        public static double HipFov => Feel.OldView ? FOV_HIP_OLD : FOV_HIP;

        /// <summary>
        /// The view through a sight whose gun's table says `table` degrees. The tables (Weapons, OnlineGuns: ads_fov) stand for
        /// a hip's view of FOV_HIP_OLD; every view goes narrower by the same share of the picture (its half's tangent x
        /// tan(HipFov / 2) / tan(FOV_HIP_OLD / 2)), so that a sight zooms as much against the hip as it ever did. The hip's
        /// own 68 gives HipFov.
        /// </summary>
        public static double SightFov(double table) => Feel.OldView ? table
            : 2.0 * Math.Atan(Math.Tan(FOV_HIP * DegToRad * 0.5) / Math.Tan(FOV_HIP_OLD * DegToRad * 0.5) * Math.Tan(table * DegToRad * 0.5)) / DegToRad;

        // How fast the rig's height goes to a new stance's eyes and the view to a sight's, 1/s (exponential). The shot leaves
        // from the stance's own height at once, so the sooner the picture is there the truer the crosshair.
        const double CAM_Y_RATE = 22.0, CAM_Y_RATE_OLD = 10.0;
        const double FOV_RATE = 22.0, FOV_RATE_OLD = 14.0;
        const double NEARER_RATE = 22.0;           // ... and the lens to its place behind him who crouches or lies

        // cast_motion's search (godot_space_3d.cpp): this many steps toward the first contact ("steps should be
        // customizable..", 8 in Godot 4.7.2)
        const int CastSteps = 8;
        const double DegToRad = Math.PI / 180.0;

        double camY = CAM_HEIGHT;                  // _cam_y (a GDScript float: double, as _fov)
        float springLength = Dist;                 // spring.spring_length (a float property, as spring.position)
        float hitLength = Dist;                    // where the spring arm's last sweep hung the camera (get_hit_length())
        Vector3 pivot = PivotFor(false, false);    // spring.position (Godot space), but for Raise
        Vector3 raised;                            // Raise of his eyes' height now, as much of it as there is room for
        double fov = HipFov;                       // _fov
        Vector3 rigPosition;                       // rig.global_position
        Vector3 springOrigin;                      // the spring arm's place and its +Z (Godot's; Unity's back) as the
        Vector3 springBack;                        // last frame or the tick's SyncAim left them: a sweep goes from there
        double armYaw, armPitch;                   // the view the spring arm is turned to now (Follow's or SyncAim's)
        double sweptYaw, sweptPitch;               // the view the spring arm's last sweep went along
        bool swept;                                // the spring arm swept since the last Follow
        bool placed;
        readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>
        /// is_scoped(): aiming through a sniper scope (the gun's scope type). The guns set it (STEP 2c); until then no
        /// gun has a scope.
        /// </summary>
        public bool Scoped;

        /// <summary>
        /// Aiming through a 2x sight (GROZA, SKS): the picture is taken at the gun, SCOPE_DIST behind where the arm begins, and one's
        /// own man is not in it. Only the picture: the pivot, the arm's length and so the line a shot goes along are those of every
        /// other sight (HitLength, CameraRay).
        /// </summary>
        public bool Sighted;

        /// <summary>
        /// The view through the gun in hand's sight (SightFov of its ads_fov), which the view eases to while aiming (the player
        /// sets it with each weapon).
        /// </summary>
        public float AdsFov = (float)HipFov;

        /// <summary>
        /// The recoil's pitch on the view (radians, up), added after the aim's clamp as player.gd's pitch_node takes it:
        /// the climb at the tick (_sync_aim_rig), the climb, the kick and the shake in a frame (_process). The player
        /// sets it before SyncAim and Follow (unity/combat).
        /// </summary>
        public double PitchAdd;

        /// <summary>0: the camera hangs over his shoulder. 1: straight at him, he stands in the middle of the picture (an emote: EmoteLook).</summary>
        public float Middle;
        public static readonly Vector3 MIDDLE_PIVOT = new Vector3(0f, -0.28f, 0f);

        /// <summary>
        /// An online match's view (Game/Online/OnlineCamera.cs): pulled in as the match server's own rig is
        /// (server/match combat.js aimRig, the truth for what a shot hits there): a ray along the step to the pivot and
        /// along the spring arm, CAM_RADIUS (the arm: and ROOM_MARGIN) short of what it meets. The step to the pivot
        /// moves the crosshair's line, so it is the room's exactly; the arm only slides along that line and keeps the
        /// sphere's sweep too (it stops at an edge beside the line). Off: Godot's sweeps, as offline.
        /// </summary>
        public bool RoomRig;
        public const float ROOM_MARGIN = 0.08f;    // combat.js SPRING_MARGIN

        public PlayerCamera(Camera camera)
        {
            Camera = camera;
            camera.fieldOfView = (float)HipFov;
            camera.nearClipPlane = NEAR;
            camera.farClipPlane = FAR;
        }

        public Camera Camera { get; }

        /// <summary>The rig's height over the feet now (_cam_y).</summary>
        public double CamY => camY;

        /// <summary>The spring arm's length now (spring.spring_length).</summary>
        public float SpringLength => springLength;

        /// <summary>How far behind the pivot the spring arm's last sweep hung the camera (spring.get_hit_length()).</summary>
        public float HitLength => hitLength;

        /// <summary>The spring arm's start in the pitch node's axes, Godot space (spring.position): the pivot.</summary>
        public Vector3 Pivot => pivot + raised;

        /// <summary>The view's field of view now (_fov; the camera takes it as a float).</summary>
        public double Fov => fov;

        /// <summary>The rig's place (rig.global_position): the drawn feet, _cam_y up.</summary>
        public Vector3 RigPosition => rigPosition;

        static float Dist => Feel.OldView ? CAM_DIST_OLD : CAM_DIST;

        /// <summary>The spring arm's length the camera eases to from the hip: CAM_DIST, 0.9 of it prone.</summary>
        public static double SpringFor(bool prone) => SpringFor(prone, false, false);

        /// <summary>
        /// _process's spring length: ADS_DIST aiming down a sight, else CAM_DIST; SCOPE_DIST in the scope, else 0.9 of
        /// that prone.
        /// </summary>
        public static double SpringFor(bool prone, bool ads, bool scoped)
        {
            double dist = ads ? ADS_DIST : Dist;
            if (scoped)
                dist = SCOPE_DIST;
            else if (prone)
                dist *= 0.9;
            return dist;
        }

        /// <summary>_process's pivot of a man who stands: none in the scope, ADS_PIVOT aiming down a sight, else HIP_PIVOT (Godot space).</summary>
        public static Vector3 PivotFor(bool ads, bool scoped) => scoped ? Vector3.zero
            : Feel.OldView ? ads ? ADS_PIVOT_OLD : HIP_PIVOT_OLD
            : ads ? ADS_PIVOT : HIP_PIVOT;

        /// <summary>
        /// combat.js viewRaise: how far over his eyes (+ 0.02 m) the view's pivot is while they are `eye` up: nothing while he stands,
        /// RAISE_CROUCH and RAISE_PRONE low, and between them on the way, so the picture goes down with him in one move.
        /// </summary>
        public static double Raise(double eye)
        {
            if (Feel.OldView)
                return 0.0;
            const double stand = FighterMotion.EYE_HEIGHT, low = FighterMotion.CROUCH_EYE, flat = FighterMotion.PRONE_EYE;
            return eye >= low ? RAISE_CROUCH * GMath.Clampf((stand - eye) / (stand - low), 0.0, 1.0)
                : RAISE_PRONE + (RAISE_CROUCH - RAISE_PRONE) * GMath.Clampf((eye - flat) / (low - flat), 0.0, 1.0);
        }

        /// <summary>
        /// The view's turn: the yaw about +Y, then the pitch clamped to PITCH_MIN..PITCH_MAX (_sync_aim_rig: clampf in
        /// GDScript's doubles; the nodes' rotation keeps floats).
        /// </summary>
        public static Quaternion ViewRotation(double yaw, double pitch) => ViewRotation(yaw, pitch, 0.0);

        /// <summary>The same with `pitchAdd` (radians) added after the clamp: the recoil (PitchAdd).</summary>
        public static Quaternion ViewRotation(double yaw, double pitch, double pitchAdd)
        {
            double clamped = Math.Min(Math.Max(pitch, PITCH_MIN * DegToRad), PITCH_MAX * DegToRad) + pitchAdd;
            return Quaternion.Euler(GodotSpace.PitchToUnityDeg((float)clamped), GodotSpace.YawToUnityDeg((float)yaw), 0f);
        }

        /// <summary>
        /// player.gd _shot_ray()'s camera: where the camera hangs on the spring arm as the last SyncAim or Follow turned
        /// it (the arm's last sweep's length) and its forward (Unity space).
        /// </summary>
        public void CameraRay(out Vector3 origin, out Vector3 forward)
        {
            origin = springOrigin + springBack * hitLength;
            forward = -springBack;
        }

        /// <summary>
        /// How much higher than the last picture's the view's pivot is while his eyes are `eye` up (Unity space, along the turn it has
        /// now): for the line of a shot of a moment before, on his way down or up.
        /// </summary>
        public Vector3 RaisedMore(double eye) => Scoped ? Vector3.zero
            : ViewRotation(armYaw, armPitch, PitchAdd) * Vector3.up * (float)(Raise(eye) - Raise(camY - 0.02));

        /// <summary>
        /// Where the camera stands for the rig at `head` (Unity space) turned by `view`, with the hip's pivot and the
        /// spring arm this long (Godot's +Z, behind, is Unity's -Z).
        /// </summary>
        public static Vector3 CameraPosition(Vector3 head, Quaternion view, float spring) =>
            CameraPosition(head, view, HIP_PIVOT, spring);

        /// <summary>The same with the pivot `pivotGodot` (Godot space, in the view's axes).</summary>
        public static Vector3 CameraPosition(Vector3 head, Quaternion view, Vector3 pivotGodot, float spring) =>
            head + view * (Unity(pivotGodot) + Vector3.back * spring);

        /// <summary>
        /// One frame of player.gd _process for the living player's own camera: _cam_y, the spring's length and the
        /// field of view ease toward their targets (1 - exp(-rate delta): CAM_Y_RATE, 12 or 30 in the scope, FOV_RATE), the rig takes
        /// the drawn feet (`camYTarget` up: the eye height + 0.02), the view turns by `yaw` and `pitch` (the aim and the
        /// free look's offset), the pivot is swept from the head (a wall pulls it in at once, it eases back out), and the
        /// camera hangs where the spring arm's last sweep put it, and nearer behind a man who crouches or lies (`stance`).
        /// `delta` 0 places it without easing.
        /// </summary>
        public void Follow(Vector3 drawnFeet, double camYTarget, double yaw, double pitch, Stance stance, bool ads, float delta)
        {
            bool prone = stance == Stance.Prone;
            if (FollowOut(drawnFeet, camYTarget, prone, ads, delta))
                return;                            // eliminated or won: PlayerCamera.Out.cs
            // lerpf in doubles, as GDScript's; the spring's length and the pivot keep Godot's float properties
            // (online the height comes eased, as the room's shots have it)
            camY = RoomRig ? camYTarget
                : camY + (camYTarget - camY) * (1.0 - Math.Exp(-(Feel.OldView ? CAM_Y_RATE_OLD : CAM_Y_RATE) * delta));
            rigPosition = drawnFeet + Vector3.up * (float)camY;
            Vector3 whole = PivotFor(ads, Scoped);
            if (Middle > 0f && !ads)
                whole = Vector3.LerpUnclamped(whole, MIDDLE_PIVOT, Middle);
            var view = ViewRotation(yaw, pitch, PitchAdd);
            bool scoped = Scoped;
            double rate = 1.0 - Math.Exp(-(scoped ? 30.0 : 12.0) * delta);
            springLength = (float)(springLength + (SpringFor(prone, ads, scoped) - springLength) * rate);
            Nearer(ads || Feel.OldView ? Stance.Stand : stance, delta);
            fov += ((ads ? AdsFov : HipFov) - fov) * (1.0 - Math.Exp(-(Feel.OldView ? FOV_RATE_OLD : FOV_RATE) * delta));
            Camera.fieldOfView = (float)fov;
            // Keep the step to the pivot out of walls (the right side against a container, a low roof): the spring
            // arm only guards the line behind the pivot, not the step to it.
            Vector3 want = whole;
            raised = scoped ? Vector3.zero : new Vector3(0f, (float)Raise(camY - 0.02), 0f);
            bool walled = false;
            if (want + raised != Vector3.zero)
            {
                Vector3 step = view * Unity(want + raised);
                float safe = RoomRig ? RoomShare(rigPosition, step, CAM_RADIUS) : CastMotion(rigPosition, step);
                if (safe < 1f)
                {
                    want *= safe;
                    raised *= safe;
                    walled = true;
                }
            }
            if (walled && want.magnitude < pivot.magnitude)
                pivot = want;                      // pull in at once, ease back out
            else
                pivot = Vector3.LerpUnclamped(pivot, want, (float)rate);
            ShoulderIn = pivot.sqrMagnitude < SHOULDER_IN * SHOULDER_IN * whole.sqrMagnitude;
            springOrigin = rigPosition + view * Unity(pivot + raised);
            springBack = view * Vector3.back;
            armYaw = yaw;
            armPitch = pitch;
            swept = false;
            placed = true;
            frameS = delta;
            Camera.transform.SetPositionAndRotation(springOrigin + springBack * DrawnLength, view);
            if (!RoomRig)
                Hang();                            // (online: SweepNow, on the sweep from this place)
        }

        /// <summary>
        /// player.gd _sync_aim_rig for the spring arm: the rig turns to `yaw`, `pitch` (Godot radians: the aim and the
        /// free look's offset of this very moment) where the last frame left it, with the pivot it left, as the physics
        /// tick turns it before the SpringArm3D sweeps (fighter.gd _think: _update_aim_assist). Nothing before the
        /// first Follow.
        /// </summary>
        public void SyncAim(double yaw, double pitch)
        {
            if (!placed)
                return;
            var view = ViewRotation(yaw, pitch, PitchAdd);
            springOrigin = rigPosition + view * Unity(pivot + raised);
            springBack = view * Vector3.back;
            armYaw = yaw;
            armPitch = pitch;
        }

        /// <summary>
        /// Whether the camera drawn along `yaw`, `pitch` now would hang where no sweep looked: the spring arm has not
        /// swept since the last Follow (a frame without a physics tick) or its last sweep went along another view (a
        /// turn handed over after the tick). Godot at up to 60 FPS sweeps in every frame, after the frame's input.
        /// </summary>
        public bool NeedsSweep(double yaw, double pitch) => placed && (!swept || yaw != sweptYaw || pitch != sweptPitch);

        /// <summary>
        /// SpringArm3D's own physics tick (process_spring): the sphere swept from the arm's start back along it, the
        /// spring's length far, as the last frame left them and the tick turned the arm (SyncAim); the camera hangs at
        /// the safe fraction of that until the next sweep (with a shape, Godot's spring arm takes cast_motion's safe
        /// fraction as it is: its margin only counts for a ray).
        /// </summary>
        public void ProcessSpring()
        {
            if (!placed)
                return;
            Vector3 arm = springBack * springLength;
            float share = CastMotion(springOrigin, arm);
            sweptBall = springLength * share;
            if (RoomRig)
            {
                float line = RoomShare(springOrigin, arm, CAM_RADIUS + ROOM_MARGIN);
                sweptLine = springLength * line;
                share = Mathf.Min(share, line);
            }
            sweptFree = share >= 1f;
            hitLength = springLength * share;
            swept = true;
            sweptYaw = armYaw;
            sweptPitch = armPitch;
        }

        /// <summary>
        /// The spring arm swept from where this frame's Follow left it, and the camera hung on it (Hang): for a view with no
        /// physics tick of its own (online), after each Follow. Nothing before the first Follow.
        /// </summary>
        public void SweepNow()
        {
            if (!placed)
                return;
            ProcessSpring();
            Hang();
        }

        /// <summary>
        /// _update_fade for this picture, after its Follow: true when the own model is hidden, in the scope and behind a 2x sight. Else
        /// Own says what is left out of him: the more, the nearer the lens is to him (`head`; with his model `man` to the nearest
        /// of his hit zones: of a man who lies that is a leg), and what lies on the crosshair's line while he `covers` it. After
        /// the scope he comes in from nothing.
        /// </summary>
        public bool UpdateFade(Vector3 head, bool covers = false, ICharacterModel man = null)
        {
            if (Scoped || Sighted)
            {
                own.Step(Thinning.HIDDEN_M, false, frameS, true);
                return true;
            }
            own.Step(FromLens(head, man), covers && !outView, frameS, cutNow);
            return false;
        }

        // how far the nearest of a man is from the lens (m); farther than a man is long, his head is near enough to it
        float FromLens(Vector3 head, ICharacterModel man)
        {
            Vector3 lens = Camera.transform.position;
            float metres = Vector3.Distance(lens, head) - HEAD_R;
            return man == null || metres > Thinning.REST_M + MAN_LONG ? metres : Mathf.Min(metres, HitZone.NearestOnModel(man, lens));
        }

        const float HEAD_R = 0.13f, MAN_LONG = 1.7f;

        /// <summary>
        /// GodotPhysicsDirectSpaceState3D::cast_motion for the camera's sphere (CAM_RADIUS) moved by `motion` from `from`
        /// (Unity space) against Layers.CamMask: how far (0..1) it gets before it would touch something (1: all the
        /// way). A collider the sphere is inside at the start is skipped, as Godot skips it. Unity's sweep gives each
        /// collider's first contact; Godot's search lands at the safe fraction for it (SafeFraction), and the nearest
        /// contact gives the smallest. No allocation (a frame's sweeps reuse one buffer).
        /// </summary>
        public float CastMotion(Vector3 from, Vector3 motion)
        {
            float length = motion.magnitude;
            if (length < 1e-6f)
                return 1f;
            float contact = Contact(from, motion / length, length, CAM_RADIUS);
            return contact > length ? 1f : SafeFraction(contact / length);
        }

        // how far a ball of `radius` gets from `from` along `dir` (Unity space, `length` m at most) before it touches something
        // it was not inside at the start; infinite when it meets nothing
        float Contact(Vector3 from, Vector3 dir, float length, float radius)
        {
            int n = Physics.SphereCastNonAlloc(from, radius, dir, hits, length, Layers.CamMask);
            float contact = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                RaycastHit hit = hits[i];
                // inside it at the start: Unity reports it at distance 0 with no point, and Godot ignores it
                if (hit.distance <= 0f && hit.point == Vector3.zero)
                    continue;
                if (hit.distance < contact)
                    contact = hit.distance;
            }
            return contact;
        }

        /// <summary>
        /// combat.js aimRig's pull-in: how much (0..1) of `motion` (Unity space) from `from` stays `clear` metres short
        /// of the first thing on it, by one ray that reaches `clear` past its end (1: nothing there).
        /// </summary>
        static float RoomShare(Vector3 from, Vector3 motion, float clear)
        {
            float length = motion.magnitude;
            if (length < 1e-6f || !Physics.Raycast(from, motion / length, out RaycastHit hit, length + clear, Layers.CamMask))
                return 1f;
            return Mathf.Clamp01((hit.distance - clear) / length);
        }

        /// <summary>
        /// cast_motion's search for a convex shape whose first contact lies at `contact` of the motion: 8 steps, halving
        /// while the answer alternates, a quarter toward the start while it keeps colliding from the start, three
        /// quarters toward the end while it keeps clearing from the start; the last step that cleared is the safe
        /// fraction (1 without a contact). A step collides when the sphere swept that far reaches the contact.
        /// </summary>
        public static float SafeFraction(double contact)
        {
            if (!(contact < 1.0))
                return 1f;
            float low = 0f, hi = 1f, coeff = 0.5f;
            for (int j = 0; j < CastSteps; j++)
            {
                float fraction = low + (hi - low) * coeff;
                if (fraction > contact)
                {
                    hi = fraction;
                    coeff = j == 0 || low > 0f ? 0.5f : 0.25f;
                }
                else
                {
                    low = fraction;
                    coeff = j == 0 || hi < 1f ? 0.5f : 0.75f;
                }
            }
            return low;
        }

        // GodotSpace's mirror of Z, for a Godot-space offset kept as a Vector3
        static Vector3 Unity(Vector3 godot) => new Vector3(godot.x, godot.y, -godot.z);
    }
}
