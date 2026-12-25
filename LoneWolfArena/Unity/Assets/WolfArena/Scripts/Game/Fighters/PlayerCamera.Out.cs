// Squad lane (unity/squad STEP 1): scripts/player.gd _process's camera lines for the eliminated player and the victory
// on main (46a80e5). Follow calls FollowOut first: while its player (Owner) is eliminated or won the match, this frame
// is drawn here, else Follow draws the living view as before. An online match has no Player behind its view: its
// eliminated frames come by Out (Game/Online/OnlineTeamView.cs), the same camera, kept out of walls the same way.
using System;
using UnityEngine;
using WolfArena.Core;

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
            double dist = alive ? SpringFor(prone, ads, Scoped) : watch != null ? CAM_DIST : OUT_DIST;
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
                watching ? CAM_DIST : OUT_DIST, false, delta);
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
            fov += ((ads ? AdsFov : HipFov) - fov) * (1.0 - Math.Exp(-14.0 * delta));
            Camera.fieldOfView = (float)fov;
            var view = Quaternion.Euler(GodotSpace.PitchToUnityDeg(outPitch), GodotSpace.YawToUnityDeg(outYaw), 0f);
            Vector3 want = PivotFor(ads, scoped);
            bool walled = false;
            if (want != Vector3.zero)
            {
                float safe = CastMotion(rigPosition, view * Unity(want));
                if (safe < 1f)
                {
                    want *= safe;
                    walled = true;
                }
            }
            if (walled && want.magnitude < pivot.magnitude)
                pivot = want;
            else
                pivot = Vector3.LerpUnclamped(pivot, want, (float)rate);
            springOrigin = rigPosition + view * Unity(pivot);
            springBack = view * Vector3.back;
            armYaw = outYaw;
            armPitch = outPitch;
            placed = true;
            // the spring arm sweeps along the view drawn now when no sweep went along it (a turn, a cut to the watched)
            if (!swept || sweptYaw != armYaw || sweptPitch != armPitch)
                ProcessSpring();
            swept = false;
            HangAsSwept();
            Camera.transform.SetPositionAndRotation(springOrigin + springBack * hitLength, view);
        }
    }
}
