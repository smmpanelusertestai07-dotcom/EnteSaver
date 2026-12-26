// Squad lane (unity/squad STEP 1): scripts/player.gd _process's camera lines for the eliminated player and the victory
// on main (46a80e5). Follow calls FollowOut first: while its player (Owner) is eliminated or won the match, this frame
// is drawn here, else Follow draws the living view as before. An online match has no Player behind its view: its
// eliminated frames come by Out (Game/Online/OnlineTeamView.cs), the same camera, kept out of walls the same way.
// WHO WATCHES AIMS AT NOTHING, so here the picture may choose where it hangs from:
//  - it hangs on the soft arm of the living view (PlayerCamera.Arm.cs, Hang): no jump at a wall, and a cut to another man is one
//    cut, all of it at rest in its first picture;
//  - it starts in the open: from his own eyes to the rig that follows him and on to his shoulder (never through a corner he has
//    gone round), and from over his head where his shoulder is in something (bags put up beside him, a container's side);
//  - WATCH_ROOM behind him wherever there is that much room: with a wall at his back the view swings to the nearest of WAYS
//    that has it, down over him or round to his side, and back once there is room behind him again.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game
{
    public sealed partial class PlayerCamera
    {
        /// <summary>The eliminated view's pitch on the own body (degrees, down).</summary>
        public const double OUT_PITCH_DEG = -38.0;

        /// <summary>The spring arm's length on the own body (nobody watched); on a fighter watched: CAM_DIST.</summary>
        public const float OUT_DIST = 4.5f;

        /// <summary>The rig's height over the own body (_cam_y's target while eliminated), metres.</summary>
        public const double OUT_CAM_Y = 0.6;

        /// <summary>The watched fighter's pitch: x 0.6, clamped to these (degrees), then OUT_WATCH_DOWN lower.</summary>
        public const double OUT_WATCH_PITCH_MIN = -25.0;
        public const double OUT_WATCH_PITCH_MAX = 15.0;
        public const double OUT_WATCH_DOWN = 6.0;

        /// <summary>The camera stays this far behind whom one watches where there is room for it (m).</summary>
        public const float WATCH_ROOM = 1.6f;

        /// <summary>His shoulder is in something: the arm starts this high over his eyes (m).</summary>
        public const float WATCH_OVER = 0.4f;

        // the ways the view may swing to (degrees: down, and to the side of his aim), the nearest to his aim first
        static readonly Vector2[] WAYS =
        {
            Vector2.zero, new Vector2(16f, 0f), new Vector2(0f, 28f), new Vector2(0f, -28f), new Vector2(32f, 0f), new Vector2(10f, 50f),
            new Vector2(10f, -50f), new Vector2(48f, 0f), new Vector2(-4f, 60f), new Vector2(-4f, -60f), new Vector2(-4f, 88f),
            new Vector2(-4f, -88f), new Vector2(-4f, 130f), new Vector2(-4f, -130f), new Vector2(-4f, 180f),
        };
        const float WAY_RATE = 5f;                 // 1/s: the swing to another way
        const float WAY_AFTER_S = 0.15f;           // there was no room for this long (s): only then it swings
        const float WAY_BACK_ROOM = 2.2f;          // (m) this much behind him, for so long (s), before it swings back
        const float WAY_BACK_S = 0.4f;
        const float WAY_KEEP_S = 0.5f;             // before that (s) it only swings on, the same way round: never to and fro

        int way;                                   // which of WAYS the view is on or goes to
        Vector2 wayNow;                            // where it is between them (degrees)
        float wayWait;                             // for how long there has been no room (s), or room behind him again (below 0)
        float wayKept = WAY_KEEP_S;

        Player owner;
        FighterBase watched;                       // _watched: whom the camera followed last frame
        bool outView;                              // the last frame was drawn here
        float outYaw, outPitch;                    // yaw_node.rotation.y, pitch_node.rotation.x (the nodes keep floats)
        double livingPitchAdd;                     // the PitchAdd of the last living frame (the nodes' pitch then)

        /// <summary>The player whose eliminated and victory views this camera draws (it sets itself at either).</summary>
        internal Player Owner
        {
            get => owner;
            set => owner = value;
        }

        /// <summary>_watched: whom the camera followed last frame (null: the own character).</summary>
        public FighterBase Watched => watched;

        /// <summary>Whether the last frame was the eliminated or the victory view.</summary>
        public bool OutView => outView;

        /// <summary>The view's yaw and pitch now (Godot radians) while OutView.</summary>
        public float OutYaw => outYaw;
        public float OutPitch => outPitch;

        /// <summary>reset_for_round: _watched = null.</summary>
        internal void ForgetWatched() => watched = null;

        /// <summary>
        /// player.gd _process for the camera, eliminated or won (else false: the living view): the wait on the own fall
        /// counts down (always), and the player watched (spectating_now) comes in one cut (the reference's spectate, no
        /// sweep across the map), then is followed smoothly. _cam_y eases to the watched fighter's eye height + 0.02 (cut:
        /// at once) or 0.6 over the own body; the rig follows the watched fighter (lerp 8 / s) or stands at the own drawn
        /// feet. Won (victory_cam): the view holds where the last kill left it. Eliminated: it turns to look down at the
        /// body at OUT_PITCH_DEG along the own aim (2.5 / s), or to the watched fighter's aim, its pitch x 0.6 clamped
        /// OUT_WATCH_PITCH_MIN..MAX then OUT_WATCH_DOWN lower (6 / s; cut: at once). The spring: CAM_DIST on a fighter
        /// watched, OUT_DIST on the body (won: the living view's). The fov, the pivot and its sweep as Follow's.
        /// </summary>
        bool FollowOut(Vector3 drawnFeet, double camYTarget, bool prone, bool ads, float delta)
        {
            FighterBase watch = owner != null ? owner.SpectateFrame(delta) : null;
            bool cut = watch != null && watch != watched;
            watched = watch;
            bool alive = owner == null || owner.IsAlive;       // (no owner: not out yet, or online, where Out draws that)
            bool victory = owner != null && owner.VictoryCam && !owner.WinsWithEmote;      // (an emote: Player.Emote.cs, WinTick)
            if (alive && !victory)
            {
                outView = false;
                livingPitchAdd = PitchAdd;
                return false;
            }
            double dist = alive ? SpringFor(prone, ads, Scoped) : watch != null ? SpringFor(false) : OUT_DIST;
            if (watch != null)
                OutFrame(watch.transform.position, watch.EyeHeightNow + 0.02, true, cut, !victory, watch.AimYawNow, watch.AimPitch,
                    dist, ads, delta);
            else
                OutFrame(drawnFeet, camYTarget, false, false, !victory, owner.AimYaw, 0.0, dist, ads, delta);
            return true;
        }

        /// <summary>
        /// The eliminated view's frame where no Player stands behind it (an online match, on what the room tells): the own
        /// body at `feet` with its aim's `yaw`, or, `watching`, the fighter watched there, its eyes `eyeHeight` up, its
        /// aim's `yaw` and `pitch` (Godot radians), in one cut when the frame before watched another (`cut`); its turn holds
        /// when not `turns` (victory_cam). It starts from the view the last Follow left, and the next Follow ends it.
        /// </summary>
        public void Out(Vector3 feet, double eyeHeight, double yaw, double pitch, bool watching, bool cut, bool turns, float delta)
        {
            if (!placed)
                armYaw = yaw;                      // (no view before this one, a match come back to while out: along the aim)
            Scoped = Sighted = false;              // (fighter.gd die: the sight is down)
            OutFrame(feet, watching ? eyeHeight + 0.02 : OUT_CAM_Y, watching, cut, turns, yaw, pitch,
                watching ? SpringFor(false) : OUT_DIST, false, delta);
        }

        /// <summary>
        /// Whether the view could hang `metres` behind MIDDLE_PIVOT turned to `yaw` and `pitch` (Godot radians): nothing is in its way.
        /// </summary>
        public bool HasRoom(double yaw, double pitch, float metres)
        {
            Quaternion view = ViewRotation(yaw, pitch);
            return CastMotion(rigPosition + view * Unity(MIDDLE_PIVOT), view * Vector3.back * metres) >= 1f;
        }

        // one frame of it (FollowOut's words): `turns` false holds the view (victory_cam); `dist` the spring's length
        void OutFrame(Vector3 feet, double targetY, bool watching, bool cut, bool turns, double aimYaw, double aimPitch, double dist,
            bool ads, float delta)
        {
            if (!outView)
            {
                // the nodes hold the last living frame's turn: its yaw, its pitch clamped plus the recoil's
                outYaw = (float)armYaw;
                outPitch = (float)(Math.Min(Math.Max(armPitch, PITCH_MIN * DegToRad), PITCH_MAX * DegToRad) + livingPitchAdd);
                outView = true;
                way = 0;
                wayNow = Vector2.zero;
                wayKept = WAY_KEEP_S;
            }
            camY = cut ? targetY : camY + (targetY - camY) * (1.0 - Math.Exp(-10.0 * delta));
            Vector3 to = feet + Vector3.up * (float)camY;
            rigPosition = watching && !cut ? Vector3.LerpUnclamped(rigPosition, to, (float)(1.0 - Math.Exp(-8.0 * delta))) : to;
            if (turns)
            {
                double wantPitch = OUT_PITCH_DEG * DegToRad;
                double k = 1.0 - Math.Exp(-2.5 * delta);
                if (watching)
                {
                    wantPitch = GMath.Clampf(aimPitch * 0.6, OUT_WATCH_PITCH_MIN * DegToRad, OUT_WATCH_PITCH_MAX * DegToRad)
                        - OUT_WATCH_DOWN * DegToRad;
                    k = cut ? 1.0 : 1.0 - Math.Exp(-6.0 * delta);
                }
                outYaw = (float)GMath.LerpAngle(outYaw, aimYaw, k);
                outPitch = (float)(outPitch + (wantPitch - outPitch) * k);
            }
            bool scoped = Scoped;
            double rate = 1.0 - Math.Exp(-(scoped ? 30.0 : 12.0) * delta);
            springLength = cut ? (float)dist : (float)(springLength + (dist - springLength) * rate);
            Nearer(Stance.Stand, cut ? AT_ONCE_S : delta);
            fov += ((ads ? AdsFov : HipFov) - fov) * (1.0 - Math.Exp(-14.0 * delta));
            Camera.fieldOfView = (float)fov;
            // (never through a corner he has just gone round: what follows him stays where his eyes see it)
            if (Physics.Linecast(to, rigPosition, out RaycastHit corner, Layers.CamMask))
                rigPosition = to + (rigPosition - to).normalized * Mathf.Max(corner.distance - CAM_RADIUS, 0f);
            Vector3 shoulder = PivotFor(ads, scoped);
            if (turns || cut)                      // (victory_cam: the view holds)
                Turn(shoulder, (float)dist, cut, delta);
            Quaternion view = WayView(wayNow);
            Vector3 want = shoulder;
            raised = scoped ? Vector3.zero : new Vector3(0f, (float)Raise(camY - 0.02), 0f);
            bool walled = false;
            if (want + raised != Vector3.zero)
            {
                float safe = CastMotion(rigPosition, view * Unity(want + raised));
                if (safe < 1f)
                {
                    want *= safe;
                    raised *= safe;
                    walled = true;
                }
            }
            if (cut || walled && want.magnitude < pivot.magnitude)
                pivot = want;
            else
                pivot = Vector3.LerpUnclamped(pivot, want, (float)rate);
            springOrigin = StartFor(view * Unity(pivot + raised));
            springBack = view * Vector3.back;
            armYaw = outYaw - wayNow.y * DegToRad;
            armPitch = outPitch - wayNow.x * DegToRad;
            placed = true;
            frameS = delta;
            Camera.transform.rotation = view;
            ProcessSpring();
            swept = false;
            hung &= !cut;                          // (another man: the arm is at rest at once)
            Hang();
            ShoulderIn = false;                    // (nobody aims here: nobody stands in the way of it)
        }

        /// <summary>
        /// While one watches, the lens is behind another man, and a third may walk through the picture: what of `man` is near it is left
        /// out as of one's own man in life (Thinning). Once the view is one's own again he is whole.
        /// </summary>
        public void ThinWatched(CharacterModel man)
        {
            if (outView)
                man.ThinFrom(FromLens(HitZone.CentreOnModel(man, HitZone.HeadIndex), man), frameS, cutNow);
            else
                man.ThinFrom(Thinning.REST_M, 0f, true);
        }

        // where the arm starts: at the shoulder; over his head where that is in something, at his eyes where that is too
        Vector3 StartFor(Vector3 toShoulder)
        {
            Vector3 start = rigPosition + toShoulder;
            if (!Physics.CheckSphere(start, LENS_CLEAR, Layers.CamMask))
                return start;
            start = rigPosition + Vector3.up * WATCH_OVER;
            bool shut = Physics.CheckSphere(start, LENS_CLEAR, Layers.CamMask) || Physics.Linecast(rigPosition, start, Layers.CamMask);
            return shut ? rigPosition : start;
        }

        Quaternion WayView(Vector2 w) =>
            Quaternion.Euler(GodotSpace.PitchToUnityDeg(outPitch) + w.x, GodotSpace.YawToUnityDeg(outYaw) + w.y, 0f);

        // how much room there is behind him on the way `w`, `reach` m at most; from where he could not be seen it counts half
        float RoomOn(Vector2 w, Vector3 shoulder, float reach)
        {
            Quaternion view = WayView(w);
            Vector3 step = view * Unity(shoulder + new Vector3(0f, (float)Raise(camY - 0.02), 0f));
            Vector3 start = StartFor(step * CastMotion(rigPosition, step));
            Vector3 back = view * Vector3.back;
            float room = Mathf.Min(Contact(start, back, reach, CAM_RADIUS), LineFrom(start, back, reach));
            return Physics.Linecast(rigPosition, start + back * room, Layers.CamMask) ? room * 0.5f : room;
        }

        // Is there room behind him on the way the view is on? If not, or once there is on his aim's own again, it swings: to the first of
        // WAYS with WATCH_ROOM of it, or where none has that much to the one with the most.
        void Turn(Vector3 shoulder, float reach, bool cut, float delta)
        {
            if (cut)
                way = 0;
            wayKept += delta;
            int was = way;
            bool settled = wayKept >= WAY_KEEP_S;
            bool leaves = RoomOn(WAYS[way], shoulder, reach) < WATCH_ROOM;
            bool returns = !leaves && way != 0 && RoomOn(WAYS[0], shoulder, reach) > WAY_BACK_ROOM;
            wayWait = leaves ? Mathf.Max(wayWait, 0f) + delta : returns ? Mathf.Min(wayWait, 0f) - delta : 0f;
            if (settled && wayWait <= -WAY_BACK_S)
                way = 0;
            else if (leaves && (cut || wayWait >= WAY_AFTER_S))
            {
                float most = 0f;
                for (int i = settled ? 0 : was; i < WAYS.Length; i++)
                {
                    if (!settled && WAYS[i].y * WAYS[was].y < 0f)
                        continue;
                    float room = RoomOn(WAYS[i], shoulder, reach);
                    if (room <= most + 0.1f)
                        continue;
                    most = room;
                    way = i;
                    if (room >= WATCH_ROOM + 0.2f)
                        break;
                }
                wayWait = 0f;
            }
            if (way != was)
                wayKept = cut ? WAY_KEEP_S : 0f;
            wayNow = cut ? WAYS[way] : Vector2.LerpUnclamped(wayNow, WAYS[way], 1f - Mathf.Exp(-WAY_RATE * delta));
        }
    }
}
