// Combat lane STEP 2: scripts/player.gd's aim assist and drag headshot on main (041233d; the file's last commit 0e16f73):
// forget_aim_hold, _assist_active, _assist_strength, _assist_engaged, _climb_top, _rest_lift, _aim_angles_for,
// _closest_on_segment, _body_miss_angle, _zone_on, _magnet_dir, _update_aim_assist (the red crosshair, the target, its
// regions, the tracking, the anchor, the pull), _update_drag_head and _drag_head_dir, and add_look's part on a target
// (the friction, the column, the drag regions: AimAssist.SlowedPitch). The numbers and the pure maths are Core.Rules'
// AimAssist. The camera's transform at a tick is the rig's as _sync_aim_rig turned it (PlayerCamera.CameraRay); the
// target's bones are its hit zones' (FighterBase.BonePosition) until the hero lane's character model.
// Whom FIRE catches, how far the view turns onto him and holds him, and how much the thumb counts meanwhile are AimHelp's
// (Core.Rules), the online match's too (Game/Online/MatchControls.Assist.cs); here each enemy is measured for it once a tick.
// player.gd's own way (the friction, the tracking, the anchor and its pull) plays behind Feel.OldHelp: the functions named
// ...Old. Where a bullet goes (the red crosshair's fighter, the magnet, the drag headshot) is player.gd's in both.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    public sealed partial class Player
    {
        /// <summary>assist_on: tests compare the aim with and without the assist.</summary>
        public bool AssistOn = true;

        /// <summary>room_assist: a custom room's AIM ASSIST rule (RoomRules.aim_assist, set by the arena).</summary>
        public bool RoomAssist = true;

        FighterBase assistTarget;       // assist_target
        string aimZone = "";            // aim_zone: crosshair on the assist target: "head", "body" or ""
        double vDrag;                   // _v_drag: vertical look drag since the last physics tick (screen heights)
        double vTravel;                 // _v_travel: the thumb's net vertical travel since FIRE went down (+ = up)
        bool vMoved;                    // _v_moved: the thumb moved up or down in this tick
        double holdF;                   // _hold_f: the height firing holds on the body: 0 the chest, 1 the head band's bottom
        double sinceVMove = 99.0;       // _since_v_move: s since the last vertical movement at all (the first shot)
        bool onColumn;                  // _on_column: crosshair level with the target (the drag regions apply)
        double chestP, headLo, headHi, lipHi;      // aim pitch of the chest, the head band's bottom and top, the lip's top
        double spreadScale = 1.0;       // _spread_scale: the target's distance from where the shots start over its distance from the camera
        double xDrag;                   // _x_drag: sideways look drag since the last physics tick (screen heights, absolute)
        double upRun;                   // _up_run: upward thumb travel in the movement going on (screen heights)
        double sinceUp = 99.0;          // _since_up: s since the thumb last moved up
        double dragHeadLeft;            // _drag_head_left: s the drag headshot stays armed
        bool flickSpent;                // _flick_spent: the upward movement going on has had its drag headshot
        FighterBase dragTarget;         // _drag_target: whose head it is armed for
        bool pressDrag;                 // _press_drag: this press's first shot is still to come and the drag headshot was armed for it
        int dragShots;                  // drag_shots: shots taken to the head by the drag headshot
        double colYaw, colTol, headYaw; // aim yaw of the target's column, the half width counted on it, its head's
        string anchor = "";             // _anchor: what firing holds since the thumb last moved: "head", "body", "over"
        FighterBase redTarget;          // _red_target: whom the crosshair is red on (a shot then goes to them)
        Vector3 trackDir;               // _track_dir: last camera -> target chest direction (Godot space)
        FighterBase trackTarget;        // _track_target
        readonly AimHelp help = new AimHelp();
        bool tapWaits;                  // FIRE is up again, its one shot still waits for the crosshair to be on him
        double targetFar;               // m from the camera to the assist target's chest, over the ground

        /// <summary>assist_target: the fighter the assist works on now (null: none).</summary>
        public FighterBase AssistTarget => assistTarget;

        /// <summary>aim_zone: the crosshair on the assist target: "head", "body" or "".</summary>
        public string AimZone => aimZone;

        /// <summary>drag_shots: shots taken to the head by the drag headshot.</summary>
        public int DragShots => dragShots;

        /// <summary>_anchor: what firing holds ("head", "body", "over" or "": undecided).</summary>
        public string Anchor => anchor;

        /// <summary>_drag_head_left: s the drag headshot stays armed.</summary>
        public double DragHeadLeft => dragHeadLeft;

        /// <summary>_on_column: the crosshair level with the target's column.</summary>
        public bool OnColumn => onColumn;

        /// <summary>The red crosshair a shot goes by: the crosshair on an enemy, or just beside one, in the gun's reach and in sight.</summary>
        public bool OnTarget => crosshairOnTarget;

        /// <summary>The aim help (tests look at whom it holds).</summary>
        public AimHelp Help => help;

        /// <summary>
        /// player.gd forget_aim_hold(): the aim was set directly (not dragged): firing decides afresh what to hold.
        /// </summary>
        public void ForgetAimHold()
        {
            anchor = "";
            vTravel = 0.0;
            holdF = 0.0;
            help.Press();
        }

        /// <summary>_assist_active(): on, the room's rule on, no free look, and the Aim precision setting allows it.</summary>
        public bool AssistActive() => AssistOn && RoomAssist && !IsFreeLooking()
            && AimAssist.Allowed((long)Setting("aim_precision", 0.0), motion.Ads);

        /// <summary>_assist_strength(): ASSIST.strength x the gun's own assist.</summary>
        public double AssistStrength() => AimAssist.STRENGTH * Weapon().Def.Assist;

        /// <summary>
        /// _assist_engaged(): firing with somebody caught (player.gd: with the assist on a target, not dragged over its head): the
        /// assist takes in most of the climb and RECOIL_KEEP goes into the hold instead of the aim.
        /// </summary>
        public bool AssistEngaged() => Feel.OldHelp
            ? firing && assistTarget != null && anchor != "over" && AssistActive() && AssistStrength() > 0.0
            : firing && help.Caught != null;

        // _climb_top(): AimAssist.ClimbTop with the spread now (current_spread()).
        double ClimbTop() => AimAssist.ClimbTop(chestP, headLo, headHi, GMath.DegToRad(SpreadNow()), spreadScale);

        // the climb the held spot leaves room for (degrees; NaN: no limit): on the body up to the top less the hold, on the head
        // what keeps the crosshair on it (AimHelp.ClimbRoom; player.gd's drag headshot has no limit)
        double ClimbCap()
        {
            if (!Feel.OldHelp)
                return GMath.RadToDeg(help.ClimbRoom(ClimbTop()));
            return anchor != "head"
                ? GMath.RadToDeg(Math.Max(ClimbTop() - Math.Max(holdF, 0.0) * Math.Max(headLo - chestP, 0.0), 0.0))
                : double.NaN;
        }

        // _rest_lift(): how far over the chest the crosshair rests: the climb, and while firing the hold's height.
        double RestLift()
        {
            double lift = GMath.DegToRad(GMath.Maxf(recoil.Pitch, 0.0));
            if (firing)
                lift += GMath.Maxf(holdF, 0.0) * GMath.Maxf(headLo - chestP, 0.0);
            return lift;
        }

        /// <summary>
        /// _aim_angles_for(p): the yaw and pitch (radians, Godot's) the aim needs so the camera at `camera` (Unity space)
        /// points its crosshair, with the recoil on it, at `p`.
        /// </summary>
        void AimAnglesFor(Vector3 p, Vector3 camera, out double yaw, out double pitch)
        {
            Vector3 d = (p - camera).normalized;
            // Godot's d is (d.x, d.y, -d.z): atan2(-d.x, -d.z) there
            yaw = Math.Atan2(-d.x, d.z) - GMath.DegToRad(recoil.Yaw);
            pitch = Math.Asin(GMath.Clampf(d.y, -1.0, 1.0)) - GMath.DegToRad(recoil.Pitch);
        }

        double AimPitchFor(Vector3 p, Vector3 camera)
        {
            AimAnglesFor(p, camera, out _, out double pitch);
            return pitch;
        }

        /// <summary>_closest_on_segment(o, dir, a, b): the point of the segment a..b closest to the line from o along dir.</summary>
        public static Vector3 ClosestOnSegment(Vector3 o, Vector3 dir, Vector3 a, Vector3 b)
        {
            Vector3 seg = b - a;
            Vector3 w = a - o;
            float aa = Vector3.Dot(seg, seg);
            float ab = Vector3.Dot(seg, dir);
            float cc = Vector3.Dot(dir, dir);
            float d = Vector3.Dot(seg, w);
            float e = Vector3.Dot(dir, w);
            float den = aa * cc - ab * ab;
            float t = Math.Abs(den) > 1e-6f ? Mathf.Clamp01((ab * e - cc * d) / den) : 0f;
            return a + seg * t;
        }

        // Vector3.angle_to: atan2(|a x b|, a . b), radians.
        static float AngleTo(Vector3 a, Vector3 b) => Mathf.Atan2(Vector3.Cross(a, b).magnitude, Vector3.Dot(a, b));

        /// <summary>
        /// _body_miss_angle(f): the angle (radians) between the crosshair's ray (from `camera` along `fwd`) and `f`'s body:
        /// a capsule from its feet to the top of its head with the body's half width. 0: the crosshair is on them.
        /// </summary>
        double BodyMissAngle(FighterBase f, Vector3 camera, Vector3 fwd)
        {
            return MissOf(BodyGap(f, camera, fwd, out double dist), dist);
        }

        static double BodyGap(FighterBase f, Vector3 camera, Vector3 fwd, out double dist)
        {
            Vector3 top = f.HeadPosition() + f.HeadUp() * 0.12f;
            Vector3 bottom = (f.BonePosition("foot_l") + f.BonePosition("foot_r")) * 0.5f + Vector3.up * 0.08f;
            return LineGap(camera, fwd, bottom, top, out dist);
        }

        /// <summary>
        /// The angle (radians) between the crosshair's ray (from `camera` along `fwd`) and the point of a body's middle line
        /// (`bottom` to `top`) nearest to it, and how far that point is from the camera (m).
        /// </summary>
        public static double LineGap(Vector3 camera, Vector3 fwd, Vector3 bottom, Vector3 top, out double dist)
        {
            Vector3 p = ClosestOnSegment(camera, fwd, bottom, top);
            float d = Vector3.Distance(camera, p);
            dist = d;
            return AngleTo(fwd, (p - camera) / Mathf.Max(d, 0.01f));
        }

        /// <summary>What is left of that angle beside the body's half width (0: the crosshair is on them).</summary>
        public static double MissOf(double gap, double dist) => Math.Max(gap - Math.Atan(0.32 / Math.Max(dist, 0.5)), 0.0);

        /// <summary>
        /// _zone_on(f): where the crosshair is on `f`: "head" (within the head band), "" over the head or off them, "body"
        /// anywhere else on them (with the on-target margin, BUBBLE_DEG).
        /// </summary>
        string ZoneOn(FighterBase f, Vector3 camera, Vector3 fwd) => ZoneAt(f.HeadPosition(), BodyMissAngle(f, camera, fwd), camera, fwd);

        /// <summary>
        /// _zone_on() for a head's middle at `head` and a body missed by `miss` radians (MissOf). `lies`: over the head of one who lies is
        /// his back, not the air (a hit throws his head down).
        /// </summary>
        public static string ZoneAt(Vector3 head, double miss, Vector3 camera, Vector3 fwd, bool lies = false)
        {
            float band = (float)AimAssist.HEAD_BAND;
            Vector3 toHead = head - camera;
            float hd = toHead.magnitude;
            float toHeadAngle = AngleTo(fwd, toHead / Mathf.Max(hd, 0.01f));
            if (toHeadAngle <= Math.Atan(band / Math.Max(hd, 0.3)))
                return "head";
            Vector3 top = (head + Vector3.up * band - camera).normalized;
            if (!lies && fwd.y > top.y && toHeadAngle < GMath.DegToRad(25.0))
                return "";
            return miss <= GMath.DegToRad(AimAssist.BUBBLE_DEG) ? "body" : "";
        }

        /// <summary>
        /// A sniper's bullet along the crosshair's line (from `camera` along `fwd`) hits `model`: nothing stands before him there, and it
        /// goes through a hit zone of his (AimHelp.ScopeRed). It passes the middle line of his body by the angle `gap`, `dist` m away;
        /// without a model that line is all there is of him.
        /// </summary>
        public static bool ScopeHits(ICharacterModel model, Vector3 camera, Vector3 fwd, double gap, double dist)
        {
            double beside = Math.Tan(Math.Min(gap, 1.0)) * dist;
            if (beside > 1.0)
                return false;                       // (no arm and no leg is as long as that)
            float far = (float)dist;
            return AimHelp.ScopeRed(model != null ? HitZone.Beside(model, camera, camera + fwd * (far + 2f)) : beside - 0.2)
                && !Physics.Linecast(camera, camera + fwd * Mathf.Max(far - 0.3f, 0f), Layers.CamMask);
        }

        /// <summary>His head is further along from his chest than it is over it.</summary>
        public static bool Lies(Vector3 chest, Vector3 head)
        {
            double x = head.x - chest.x, z = head.z - chest.z;
            return head.y - chest.y < Math.Sqrt(x * x + z * z);
        }

        /// <summary>
        /// An enemy as the aim help wants him (AimHelp.Man): `zone`, `gap` and `dist` where the crosshair is on him (ZoneAt, LineGap),
        /// then his chest and his head's middle from the camera at `camera` looking along `fwd`, the player's eyes at `eye`.
        /// The aim's angles are the camera's less the recoil on it (radians). `go`: how far he goes on, as the player sees it, until the
        /// shot leaves (m; the training ground's shot leaves where he is told).
        /// </summary>
        public static AimHelp.Man ManFor(object who, bool knocked, string zone, double gap, double dist, Vector3 chest, Vector3 head,
            Vector3 eye, Vector3 camera, Vector3 fwd, double recoilYaw, double recoilPitch, Vector3 go = default)
        {
            double cx = chest.x - camera.x, cy = chest.y - camera.y, cz = chest.z - camera.z, chestFlat = Math.Sqrt(cx * cx + cz * cz);
            double hx = head.x - camera.x, hy = head.y - camera.y, hz = head.z - camera.z, headFlat = Math.Sqrt(hx * hx + hz * hz);
            double toHead = Math.Max(Math.Sqrt(hx * hx + hy * hy + hz * hz), 0.5);
            double nx = cx + go.x, nz = cz + go.z;
            return new AimHelp.Man
            {
                Who = who,
                Knocked = knocked,
                Lies = Lies(chest, head),
                Zone = zone,
                Gap = gap,
                Dist = dist,
                Near = Vector3.Distance(eye, chest),
                ChestYaw = Math.Atan2(-cx, cz) - recoilYaw,
                ChestPitch = Math.Atan2(cy, chestFlat) - recoilPitch,
                HeadYaw = Math.Atan2(-hx, hz) - recoilYaw,
                HeadPitch = Math.Atan2(hy, headFlat) - recoilPitch,
                HeadLo = Math.Atan2(hy - AimAssist.HEAD_BAND, headFlat) - recoilPitch,
                HeadHi = Math.Atan2(hy + AimAssist.HEAD_BAND, headFlat) - recoilPitch,
                LipHi = Math.Atan2(hy + AimAssist.HEAD_BAND + AimAssist.LIP, headFlat) - recoilPitch,
                ChestFlat = chestFlat,
                HeadFlat = headFlat,
                // (the shots start level with the eyes on the crosshair's ray: nearer the target than the camera)
                Swing = GMath.Clampf(1.0 - Math.Max(Vector3.Dot(eye - camera, fwd), 0f) / toHead, 0.0, 1.0),
                LeadYaw = GMath.Wrapf(Math.Atan2(-nx, nz) - Math.Atan2(-cx, cz), -Math.PI, Math.PI),
                LeadPitch = Math.Atan2(cy + go.y, Math.Sqrt(nx * nx + nz * nz)) - Math.Atan2(cy, chestFlat),
            };
        }

        /// <summary>How far to the side of a target's column (m, and degrees more) the crosshair still counts as level with it.</summary>
        public static double ColumnTol(double headDist) => Math.Atan(0.35 / Math.Max(headDist, 0.5)) + GMath.DegToRad(AimAssist.BUBBLE_DEG + 1.5);

        /// <summary>
        /// _magnet_dir(start, fwd): the reference's bullet magnetism: a shot fired while the crosshair is red goes into the
        /// torso (within MAGNET_KEEP of its line, the pelvis to between the shoulders, on the side the crosshair is); on
        /// the head it goes where the crosshair is; the sniper scope gets none.
        /// </summary>
        Vector3 MagnetDir(Vector3 start, Vector3 fwd)
        {
            FighterBase f = redTarget;
            if (f == null || !f.IsAlive || !AssistActive() || IsScoped())
                return fwd;
            Rig.CameraRay(out Vector3 camera, out Vector3 camFwd);
            if (ZoneOn(f, camera, camFwd) == "head")
                return fwd;
            Vector3 top = (f.BonePosition("upperarm_l") + f.BonePosition("upperarm_r")) * 0.5f;
            Vector3 a = ClosestOnSegment(start, fwd, f.BonePosition("pelvis"), top);
            Vector3 off = start + fwd * Mathf.Max(Vector3.Dot(a - start, fwd), 0f) - a;     // the crosshair's ray beside it
            if (off.magnitude <= AimAssist.MAGNET_KEEP)
                return fwd;
            return (a + off.normalized * (float)AimAssist.MAGNET_KEEP - start).normalized;
        }

        readonly MuzzleCover cover = new MuzzleCover();

        // whether cover stands before the gun (MuzzleCover), while it could fire: not running, no item in hand, not through a scope
        void LookPastTheGun(double delta)
        {
            WeaponState w = Weapon();
            if (Rig == null || !motion.Alive || motion.Knocked || motion.Healing || motion.Sprinting || ReadyItem != "" || Throwing
                || Weapons.IsMelee(w.Def) || w.Reloading || IsScoped())
            {
                cover.Clear();
                return;
            }
            Rig.CameraRay(out Vector3 camera, out _);
            ShotRay(out Vector3 eye, out Vector3 along);
            AimHelp.Man man = help.Target;
            cover.Tick(delta, eye, along, MuzzlePosition(), (float)(w.Def.Range * 1.6),
                man.Who != null ? (float)man.Dist - Vector3.Distance(camera, eye) : float.PositiveInfinity);
        }

        /// <summary>
        /// The aim help's tick (AimHelp), before the trigger: every enemy measured against the crosshair's line of this moment, the
        /// red crosshair a shot goes by (on or just beside a fighter in the gun's reach and in sight), whom FIRE holds, the view
        /// turned onto him.
        /// </summary>
        void UpdateAimAssist(double delta)
        {
            if (Feel.OldHelp)
            {
                UpdateAimAssistOld(delta);
                return;
            }
            // (held: the climb over the held spot's room is taken off at once)
            if (AssistEngaged())
                recoil.Pitch = Math.Min(recoil.Pitch, ClimbCap());
            SyncRig();
            assistTarget = null;
            crosshairOnTarget = scopeRed = false;
            redTarget = null;
            aimZone = "";
            anchor = "";
            onColumn = false;
            if (Rig == null)
                return;
            Rig.CameraRay(out Vector3 camera, out Vector3 fwd);
            WeaponDef gun = Weapon().Def;
            bool fire = firing || tapWaits, scoped = IsScoped();
            // (the prep holds FIRE back: nothing to catch anybody for)
            help.Begin(delta, AssistActive() && !HoldFire && gun.Assist > 0.0, gun,
                motion.Ads ? Math.Tan(Rig.Fov * DegToRad * 0.5) / Math.Tan(PlayerCamera.HipFov * DegToRad * 0.5) : 1.0,
                fire, dragHeadLeft > 0.0 || pressDrag, flickSpent);
            double reach = gun.Range * 1.6, recoilYaw = GMath.DegToRad(recoil.Yaw), recoilPitch = GMath.DegToRad(recoil.Pitch);
            Vector3 eye = EyePosition();
            var fighters = InPlay;
            for (int i = 0; i < fighters.Count; i++)
            {
                FighterBase f = fighters[i];
                if (f == this || f == null || !f.IsAlive || AllyOf(f))
                    continue;                   // (teammates: no help, no red crosshair, no magnet: the team modes)
                Vector3 chest = f.ChestPosition(), head = f.HeadPosition();
                double gap = BodyGap(f, camera, fwd, out double dist);
                string zone = ZoneAt(head, MissOf(gap, dist), camera, fwd, Lies(chest, head));
                int seen = -1;
                if (zone != "" && Vector3.Distance(camera, chest) <= reach && Sees(f, chest, ref seen))
                {
                    crosshairOnTarget = true;
                    redTarget = f;
                }
                scopeRed = scopeRed || scoped && dist <= reach && ScopeHits(f.Model, camera, fwd, gap, dist);
                if (help.Asks(f, zone, dist, gap, Vector3.Distance(eye, chest)))
                    help.Tell(ManFor(f, f.Knocked, zone, gap, dist, chest, head, eye, camera, fwd, recoilYaw, recoilPitch), Sees(f, chest, ref seen));
            }
            double yaw = AimYaw, pitch = AimPitch, climb = Math.Max(recoilPitch, 0.0);
            help.Decide(fire, yaw, ref pitch, climb, recoilYaw);
            AimHelp.Man m = help.Target;
            assistTarget = m.Who as FighterBase;
            if (assistTarget != null)
            {
                aimZone = m.Zone;
                chestP = m.ChestPitch;
                headLo = m.HeadLo;
                headHi = m.HeadHi;
                lipHi = m.LipHi;
                colYaw = m.ChestYaw;
                headYaw = m.HeadYaw;
                spreadScale = m.Swing;
                targetFar = m.ChestFlat;
                colTol = ColumnTol(m.HeadFlat);
                holdF = help.HoldF;
                anchor = help.Caught == null ? "" : help.HoldsHead ? "head" : "body";
            }
            help.Turn(fire, climb, recoilYaw, ref yaw, ref pitch);
            AimYaw = yaw;
            AimPitch = GMath.Clampf(pitch, GMath.DegToRad(PlayerCamera.PITCH_MIN), GMath.DegToRad(PlayerCamera.PITCH_MAX));
            onColumn = assistTarget != null && Math.Abs(GMath.Wrapf(colYaw - yaw, -Math.PI, Math.PI)) <= colTol;
        }

        // a tap's one shot with somebody in reach but not under the crosshair yet goes once the help has it on him
        bool TapWaits() => !Feel.OldHelp && AssistActive() && help.PullReady && !help.Slows;

        void TapGoes()
        {
            tapWaits = false;
            shotWait = -1.0;
            if (motion.Alive && !motion.Knocked)
                FireOnce();
        }

        /// <summary>
        /// _update_aim_assist(delta), each tick before the trigger (Feel.OldHelp): the red crosshair (on or just beside a fighter in the
        /// gun's reach and in sight), the assist's target (the nearest to the crosshair within its cone and range), its
        /// regions on the screen, the tracking of its motion, what firing holds (the anchor) and, firing, the pull onto it.
        /// </summary>
        void UpdateAimAssistOld(double delta)
        {
            SyncRig();
            assistTarget = null;
            crosshairOnTarget = scopeRed = false;
            redTarget = null;
            aimZone = "";
            onColumn = false;
            if (Rig == null)
                return;
            Rig.CameraRay(out Vector3 camera, out Vector3 fwd);
            bool scoped = IsScoped();
            double maxRange = scoped ? AimAssist.RANGE_SCOPE : AimAssist.RANGE_HIP;
            double bestScore = double.PositiveInfinity;
            double bestMiss = Math.PI;
            double reach = Weapon().Def.Range * 1.6;
            var fighters = InPlay;
            for (int i = 0; i < fighters.Count; i++)
            {
                FighterBase f = fighters[i];
                if (f == this || f == null || !f.IsAlive || AllyOf(f))
                    continue;                   // (teammates: no assist, no red crosshair, no magnet: the team modes)
                Vector3 chest = f.ChestPosition();
                float dist = Vector3.Distance(camera, chest);
                double gap = BodyGap(f, camera, fwd, out double lineDist), miss = MissOf(gap, lineDist);
                string zone = ZoneAt(f.HeadPosition(), miss, camera, fwd);
                int seen = -1;                  // (can_see(chest) or can_see(head): asked only where Godot's `or` asks)
                // The red crosshair: on them or just beside them (the on-target margin) in the gun's reach and in sight,
                // at any range; a shot fired then goes to them (MagnetDir). The assist works only inside maxRange.
                if (zone != "" && dist <= reach && Sees(f, chest, ref seen))
                {
                    crosshairOnTarget = true;
                    redTarget = f;
                }
                scopeRed = scopeRed || scoped && dist <= reach && ScopeHits(f.Model, camera, fwd, gap, lineDist);
                if (dist > maxRange)
                    continue;
                double cone = GMath.DegToRad(scoped ? AimAssist.CONE_SCOPE_DEG : AimAssist.CONE_DEG);
                if (!scoped)
                    cone *= GMath.Clampf(10.0 / Math.Max(dist, 1.0), 0.6, 3.0);
                if (miss > cone || !Sees(f, chest, ref seen))
                    continue;
                if (miss < bestScore)
                {
                    bestScore = miss;
                    bestMiss = miss;
                    assistTarget = f;
                    aimZone = zone;
                }
            }
            if (assistTarget == null || !AssistActive())
            {
                trackTarget = null;
                anchor = "";
                return;
            }
            double strength = AssistStrength();
            Vector3 head = assistTarget.HeadPosition();
            float band = (float)AimAssist.HEAD_BAND;
            AimAnglesFor(assistTarget.ChestPosition(), camera, out double chestYaw, out double chestPitch);
            chestP = chestPitch;
            headLo = AimPitchFor(head - Vector3.up * band, camera);
            headHi = AimPitchFor(head + Vector3.up * band, camera);
            lipHi = AimPitchFor(head + Vector3.up * (band + (float)AimAssist.LIP), camera);
            float d = Vector3.Distance(camera, head);
            // (the shots start level with the eyes on the crosshair's ray: nearer the target than the camera)
            spreadScale = GMath.Clampf(1.0 - Math.Max(Vector3.Dot(EyePosition() - camera, fwd), 0f) / Math.Max(d, 0.5), 0.0, 1.0);
            colYaw = chestYaw;
            AimAnglesFor(head, camera, out headYaw, out _);
            colTol = ColumnTol(d);
            onColumn = Math.Abs(GMath.Wrapf(colYaw - AimYaw, -Math.PI, Math.PI)) <= colTol;
            bool onBody = bestMiss <= GMath.DegToRad(AimAssist.TRACK_DEG);
            // Tracking: follow the target's angular motion while on (or right next to) them.
            Vector3 cd = (assistTarget.ChestPosition() - camera).normalized;
            var chestDir = new Vector3(cd.x, cd.y, -cd.z);               // (Godot space)
            if (trackTarget == assistTarget && onBody)
            {
                double prevX = Math.Atan2(-trackDir.x, -trackDir.z), prevY = Math.Asin(GMath.Clampf(trackDir.y, -1.0, 1.0));
                double nowX = Math.Atan2(-chestDir.x, -chestDir.z), nowY = Math.Asin(GMath.Clampf(chestDir.y, -1.0, 1.0));
                double k = GMath.Clampf(AimAssist.TRACK * strength, 0.0, 1.0);
                AimYaw += GMath.Wrapf(nowX - prevX, -Math.PI, Math.PI) * k;
                AimPitch += (nowY - prevY) * k;
            }
            if (trackTarget != assistTarget)
                anchor = "";
            trackTarget = assistTarget;
            trackDir = chestDir;
            // The drag decides what firing holds, where the aim is whenever the thumb is still (player.gd's comment).
            bool dragged = Math.Abs(vTravel) > AimAssist.DRAG_DEAD;
            double neck = Math.Max(headLo - chestP, 1e-4);
            if (vMoved && dragged)
            {
                anchor = "";                                            // the thumb is moving: undecided
            }
            else if (anchor == "")
            {
                if (aimZone == "head" || (onColumn && AimPitch >= headLo && AimPitch <= lipHi))
                {
                    anchor = "head";
                }
                else if (AimPitch > headHi && (dragged || onColumn))
                {
                    anchor = "over";
                }
                else
                {
                    anchor = "body";
                    holdF = dragged
                        ? GMath.Clampf((AimPitch - chestP - GMath.DegToRad(recoil.Pitch)) / neck, AimAssist.HOLD_F_MIN, AimAssist.HEAD_AFTER_F)
                        : 0.0;
                }
            }
            bool dragLive = dragHeadLeft > 0.0 || pressDrag;
            if (anchor == "head" && firing && !dragLive && shotWait < 0.0)
            {
                anchor = "body";
                holdF = AimAssist.HEAD_AFTER_F;
            }
            // A thumb that stopped on the body has the climb over the top taken off at once.
            if (anchor == "body" && AssistEngaged())
            {
                double over = recoil.Pitch - ClimbCap();
                if (over > 0.0)
                {
                    recoil.Pitch -= over;
                    double dr = GMath.DegToRad(over);                    // (the aim's angles for the target: the camera's less the climb)
                    chestP += dr;
                    headLo += dr;
                    headHi += dr;
                    lipHi += dr;
                }
            }
            // Pull while firing: sideways onto the body always; the height only while the thumb is still.
            if (firing && strength > 0.0)
            {
                AimAnglesFor(head, camera, out double wantX, out double wantY);
                if (anchor != "head")
                {
                    wantX = chestYaw + GMath.DegToRad(recoil.Yaw);
                    wantY = chestP + holdF * neck + GMath.DegToRad(recoil.Pitch);
                }
                double errX = GMath.Wrapf(wantX - AimYaw, -Math.PI, Math.PI);
                double errY = wantY - AimPitch;
                if (anchor == "" || anchor == "over" || (anchor == "head" && !dragLive))
                    errY = 0.0;
                double rate = AimAssist.PULL_RATE * strength;
                double cap = GMath.DegToRad(AimAssist.PULL_MAX_DEG) * strength * delta;
                double step = 1.0 - Math.Exp(-rate * delta);
                AimYaw += GMath.Clampf(errX * step, -cap, cap);
                AimPitch += GMath.Clampf(errY * step, -cap, cap);
            }
        }

        bool Sees(FighterBase f, Vector3 chest, ref int seen)
        {
            if (seen < 0)
                seen = CanSee(chest) || CanSee(f.HeadPosition()) ? 1 : 0;
            return seen == 1;
        }

        /// <summary>
        /// _update_drag_head(up, side, delta), each tick after the assist: `up` and `side` are this tick's thumb movement
        /// (screen heights). A quick, mostly upward movement with the crosshair on the target's body, head or lip arms the
        /// drag headshot for DRAG_HEAD_WINDOW s; a movement whose drag headshot was fired arms nothing more until it ends.
        /// </summary>
        void UpdateDragHead(double up, double side, double delta)
        {
            sinceUp = up > 1e-5 ? 0.0 : sinceUp + delta;
            if (up > 1e-5)
            {
                upRun += up;
            }
            else if (up < -AimAssist.DRAG_DEAD * 0.5 || sinceUp > 0.1)
            {
                upRun = 0.0;                    // (the thumb went down, or stopped: the next flick starts afresh)
                flickSpent = false;
            }
            dragHeadLeft = Math.Max(dragHeadLeft - delta, 0.0);
            if (dragTarget != null && (dragTarget != assistTarget || !dragTarget.IsAlive))
                dragHeadLeft = 0.0;
            // (a flick that began on him just before FIRE arms it too: the help takes the view back up his column)
            bool caught = !Feel.OldHelp && help.FlickCaught;
            if (flickSpent || (!caught && (up / Math.Max(delta, 1e-4) < AimAssist.DRAG_HEAD_SPEED || side > up * 2.0))
                || upRun < AimAssist.DRAG_HEAD_MIN * GMath.Clampf(AssistStrength(), 0.0, 1.0))
                return;
            if (assistTarget == null || !AssistActive() || IsScoped() || Weapons.IsMelee(Weapon().Def))
                return;
            if (!caught && (AimPitch > lipHi || !(aimZone != "" || onColumn)))
                return;
            if (!Feel.OldHelp && targetFar > AimAssist.RANGE_HIP)
                return;                         // (the help reaches further than the drag headshot)
            dragHeadLeft = AimAssist.DRAG_HEAD_WINDOW;
            dragTarget = assistTarget;
        }

        /// <summary>
        /// _drag_head_dir(start): a drag headshot's line from `start` to the head of the target it is armed for, if the
        /// shot fired now gets one (armed, or the press's first shot was; the crosshair level with the target's column,
        /// from DRAG_HEAD_REACH under the head band to the lip's top); else zero. Unity space.
        /// </summary>
        Vector3 DragHeadDir(Vector3 start)
        {
            if (!(dragHeadLeft > 0.0 || pressDrag) || dragTarget == null || dragTarget != assistTarget)
                return Vector3.zero;
            if (!dragTarget.IsAlive || !AssistActive() || IsScoped() || Weapons.IsMelee(Weapon().Def))
                return Vector3.zero;
            Rig.CameraRay(out Vector3 camera, out _);
            Vector3 head = dragTarget.HeadPosition();
            double band = AimAssist.HEAD_BAND;
            double lo = Math.Max(AimPitchFor(head - Vector3.up * (float)(band + AimAssist.DRAG_HEAD_REACH), camera), Math.Min(chestP, headLo));
            double sideTol = Math.Atan((band + 0.15) / Math.Max(Vector3.Distance(camera, head), 0.5)) + GMath.DegToRad(1.0);
            bool sideOk = aimZone == "head"
                || Math.Abs(GMath.Wrapf(AimAssist.ColumnYaw(AimPitch, chestP, headLo, colYaw, headYaw) - AimYaw, -Math.PI, Math.PI)) <= sideTol;
            if (AimPitch < lo || AimPitch > lipHi || !sideOk || !CanSee(head))
                return Vector3.zero;
            return (head - start).normalized;
        }

        /// <summary>
        /// add_look's turn (player.gd add_look after the free looks): what counts of the thumb is the help's (AimHelp.Look), and its
        /// vertical and sideways travel for the next tick. `rel` pixels (y down) at `degPerPx` on a view `vh` pixels high; `side`
        /// and `down` the stroke's own turn for them, in screen heights at that rate, `upRate` a whole screen height's up (LookStroke).
        /// </summary>
        void AssistedLook(Vector2 rel, double degPerPx, double side, double down, double upRate, float vh)
        {
            if (Feel.OldHelp)
            {
                AssistedLookOld(rel, degPerPx, side, down, vh);
                return;
            }
            double full = GMath.DegToRad(degPerPx * vh), yaw = AimYaw, pitch = AimPitch;
            help.Look(rel.x / (double)vh, rel.y / (double)vh, side * full, down * full, upRate * full, AssistStrength(), firing || tapWaits,
                dragHeadLeft > 0.0 || pressDrag, flickSpent, GMath.DegToRad(Math.Max(recoil.Pitch, 0.0)), ref yaw, ref pitch);
            AimYaw = yaw;
            AimPitch = GMath.Clampf(pitch, GMath.DegToRad(PlayerCamera.PITCH_MIN), GMath.DegToRad(PlayerCamera.PITCH_MAX));
            vDrag += rel.y / Math.Max(vh, 1f);
            xDrag += Math.Abs(rel.x) / Math.Max(vh, 1f);
        }

        // player.gd's own (Feel.OldHelp): the friction on the target, a mostly upward drag kept to its column (and sliding onto
        // it), the drag regions up its column (the neck, the head band, the lip: AimAssist.SlowedPitch).
        void AssistedLookOld(Vector2 rel, double degPerPx, double side, double down, float vh)
        {
            double turn = side * vh;
            bool active = AssistActive();
            double strength = AssistStrength();
            if (aimZone != "" && active)
                turn = rel.x * GMath.Lerp(1.0, AimAssist.FRICTION, strength);
            bool upward = assistTarget != null && active && rel.y < 0f && Math.Abs(rel.x) < Math.Abs(rel.y) * 2f;
            // A mostly upward drag on the target (a drag shot is never quite straight) keeps to its column.
            if (upward && onColumn)
                turn *= AimAssist.DRAG_SIDE;
            AimYaw -= GMath.DegToRad(turn * degPerPx);
            // ... and one that starts beside it slides onto it.
            double per = AimAssist.NECK_DRAG * GMath.DegToRad(degPerPx * vh);
            double share = GMath.Clampf(GMath.DegToRad(-rel.y * degPerPx) / Math.Max(per, 1e-5), 0.0, 1.0) * GMath.Clampf(strength, 0.0, 1.0);
            if (upward && !onColumn)
            {
                AimYaw += GMath.Wrapf(colYaw - AimYaw, -Math.PI, Math.PI) * share;
                onColumn = Math.Abs(GMath.Wrapf(colYaw - AimYaw, -Math.PI, Math.PI)) <= colTol;
            }
            double pitchPerPx = degPerPx * LOOK_PITCH;
            double dy = -GMath.DegToRad(rel.y * pitchPerPx);
            if (onColumn && assistTarget != null && active)
                AimPitch = AimAssist.SlowedPitch(AimPitch, dy, GMath.DegToRad(pitchPerPx * vh), strength, chestP, RestLift(), headLo, headHi, lipHi);
            else
                AimPitch -= GMath.DegToRad(down * vh * degPerPx);
            AimPitch = GMath.Clampf(AimPitch, GMath.DegToRad(PlayerCamera.PITCH_MIN), GMath.DegToRad(PlayerCamera.PITCH_MAX));
            // On the column the drag follows the body up to the head, which an aiming stance holds off to one side.
            if (upward && onColumn)
                AimYaw += GMath.Wrapf(AimAssist.ColumnYaw(AimPitch, chestP, headLo, colYaw, headYaw) - AimYaw, -Math.PI, Math.PI) * share;
            vDrag += rel.y / Math.Max(vh, 1f);
            xDrag += Math.Abs(rel.x) / Math.Max(vh, 1f);
        }

        // reset_for_round's assist part.
        void ResetAssist()
        {
            vDrag = 0.0;
            vTravel = 0.0;
            vMoved = false;
            holdF = 0.0;
            anchor = "";
            xDrag = 0.0;
            upRun = 0.0;
            dragHeadLeft = 0.0;
            flickSpent = false;
            dragTarget = null;
            pressDrag = false;
            trackTarget = null;
            help.Clear();
            tapWaits = false;
        }
    }
}
