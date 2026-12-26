// sp-net lane: Assets/WolfArena/Scripts/Game/Online/MatchControls.Assist.cs, assembly WolfArena.Game (namespace
// WolfArena.Game.Online). The online aim assist (design/MATCH_SERVER.txt AIM ASSIST): scripts/player.gd's, as
// Game/Fighters/Player.Assist.cs ports it offline (_update_aim_assist, _zone_on, _body_miss_angle, _update_drag_head,
// _drag_head_dir, add_look's part on a target, forget_aim_hold, _think's first-shot wait), on the fighters the phone
// shows (OnlineArenaView's: where the room's snapshots put them at the view's time) and the look the phone sends
// (MatchSession.Wish's yaw and pitch).
//   - What only turns the view is the phone's own, as the design says ("the look it sends is the look it has"): whom FIRE
//     catches, how far the view turns onto him and holds him, and how much the thumb counts meanwhile are AimHelp's, the
//     training ground's too (Game/Fighters/Player.Assist.cs); here each enemy is measured for it once a frame. player.gd's
//     own (the friction, the tracking, the anchor and its pull) plays behind Feel.OldHelp: the functions named ...Old.
//   - Two reds. The room's (onTarget) is player.gd's: on an enemy's head band or within its body's bubble, within the gun's
//     range x 1.6, in sight from the eyes; the spread shown asks it, as the room does. Where a bullet goes is the room's (its
//     own red crosshair, magnet and spread): nothing of that here. The crosshair on the screen (CrosshairOnTarget) is also red
//     when FIRE would catch somebody now (AimHelp.PullReady).
//   - The first shot of a press waits, as _think makes it wait, for the drag that began with the press to stop (at most
//     DRAG_SHOT_WINDOW; at once with the assist off), and until the crosshair is on the one FIRE caught (at most
//     AimHelp.SHOT_S; a tap's one shot too): the FIRE bit and the press go to the room when it leaves.
//   - The drag headshot is armed here as player.gd arms it, and asked for with ASSIST in Wish's held buttons while the
//     trigger is down, it is armed and the shot fired now would get one (MatchInputPacker samples ASSIST on each tick;
//     the room reads it only on a tick it fires), and only while the flick is fresh: the room's own flick rule (combat.js
//     flickStep: spent by a drag headshot, over once the look has not risen on FLICK_PAUSE ticks, fresh at the next
//     rise; a rise is FLICK_RISE pitch16 over the last, less the kept part of the room's kicks) copied on the pitch the
//     phone sends, and YOUR STATE's FlickSpent. The copy spends the flick when the room tells the shot asked for (or
//     the gun's interval after the first asked tick with the trigger down: the shot went or the room said no).
//   - The recoil: online the room keeps the climb (all of a kick but RECOIL_KEEP, which OwnShot puts in the aim while the
//     assist holds no target, player.gd _apply_recoil), adds it to the aim it shoots along, and the view shows it
//     (OnlineCamera). So the angles the aim needs for a point are the camera's less the recoil (_aim_angles_for), and
//     firing on a target the hold takes in all of the climb but RECOIL_SHOW of it, and never more than up to the top
//     (_climb_top), as _apply_recoil does: here out of the aim (climbTaken), given back as the recoil settles. Counted
//     with the recoil the room will have at the gun's NEXT shot (MatchOwnFighter.NextShotRecoil): between two shots the
//     aim then stands still, where following the settling recoil it would rise on every tick, which the room's flick rule
//     takes for the thumb.
// Allocates nothing per frame.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    public sealed partial class MatchControls
    {
        /// combat.js FLICK_PAUSE: ticks without a rise that end a spent flick.
        public const int FLICK_PAUSE = 6;
        /// combat.js FLICK_RISE: pitch16 units a tick's look must rise by (its kept kick taken out) to count as rising.
        public const int FLICK_RISE = 2;
        const double TickS = 1.0 / MatchProtocol.TickHz;

        /// assist_on: tests compare the look with and without the assist.
        public bool AssistOn = true;
        /// The fighters the assist works on (null: the match view's, Arena.Fighters); each needs IHudFighterView's head and
        /// chest. A test gives its own.
        public IReadOnlyList<IFighterView> AssistFighters;

        IFighterView assistTarget;      // assist_target
        IFighterView dragTarget;        // _drag_target
        IFighterView trackTarget;       // _track_target
        string aimZone = "";            // aim_zone: "head", "body" or ""
        string anchor = "";             // _anchor: "head", "body", "over" or "" (undecided)
        double vDrag, xDrag, vTravel, holdF, upRun, dragHeadLeft;
        double sinceVMove = 99.0, sinceUp = 99.0;
        bool vMoved, onColumn, flickSpent, pressDrag;
        double chestP, headLo, headHi, lipHi, colYaw, colTol, headYaw;
        double spreadScale = 1.0;       // _spread_scale: the target's distance from where the shots start over its distance from the camera
        double recoilP, recoilY;        // the room's recoil on the aim at the next shot, radians (recoil_pitch, recoil_yaw)
        double climbTaken;              // what the hold has taken of recoilP out of the aim, radians
        Vector3 trackDir;               // Godot space
        double shotWait = -1.0;         // _shot_wait: s since the press while the first shot waits (-1: none)
        // the room's flick rule (combat.js flickStep), as the phone can keep it
        int flickP16 = int.MinValue;
        double flickKick16, flickIdle, askedS;
        bool roomSpent, roomPaused;
        readonly AimHelp help = new AimHelp();
        bool tapWaits;                  // FIRE is up again, its one shot still waits for the crosshair to be on him
        double targetFar;               // m from the camera to the assist target's chest, over the ground

        /// assist_target: the fighter the assist works on now (null: none).
        public IFighterView AssistTarget => assistTarget;
        /// aim_zone: the crosshair on the assist target: "head", "body" or "".
        public string AimZone => aimZone;
        /// _anchor: what firing holds ("head", "body", "over" or "": undecided).
        public string Anchor => anchor;
        /// _drag_head_left: s the drag headshot stays armed.
        public double DragHeadLeft => dragHeadLeft;
        /// _on_column: the crosshair level with the target's column.
        public bool OnColumn => onColumn;
        /// The room's red crosshair (what the spread asks): the crosshair on an enemy, or just beside one, in sight.
        public bool OnTarget => onTarget;
        /// The aim help (tests look at whom it holds).
        public AimHelp Help => help;
        /// _shot_wait: s the press's first shot has waited (-1: none waits).
        public double ShotWait => shotWait;
        /// ASSIST goes with the ticks now.
        public bool AssistAsked => Session != null && (Session.Wish.Held & MatchButtons.Assist) != 0;
        /// The phone's copy of the room's flick rule: the flick is spent.
        public bool FlickSpentHere => roomSpent;

        /// The room's AIM ASSIST rule (WELCOME's RuleFlags.Aim; none before a WELCOME).
        public bool RoomAssist => View != null && View.HasWelcome && View.Rule(RuleFlags.Aim);

        /// _assist_active(): on, the room's rule on, no free look, and the Aim precision setting allows it.
        public bool AssistActive() => AssistOn && RoomAssist && !IsFreeLooking()
            && AimAssist.Allowed((long)Player.Setting("aim_precision", 0.0), ads);

        WeaponDef GunDef => Weapons.DefOrDefault(Gun.Id);

        /// _assist_strength(): ASSIST.strength x the gun's own assist.
        public double AssistStrength() => AimAssist.STRENGTH * GunDef.Assist;

        /// _assist_engaged(): firing with somebody caught (player.gd: with the assist on a target, not dragged over its head).
        public bool AssistEngaged() => Feel.OldHelp
            ? firing && assistTarget != null && anchor != "over" && AssistActive() && AssistStrength() > 0.0
            : firing && help.Caught != null;

        /// The recoil that shows over the hold, radians: the room's at the next shot less what the hold took in.
        public double ClimbShown => recoilP - climbTaken;

        /// forget_aim_hold(): the aim was set directly (not dragged): firing decides afresh what to hold.
        public void ForgetAimHold()
        {
            anchor = "";
            vTravel = 0.0;
            holdF = 0.0;
            help.Press();
        }

        // set_firing's press: the hold afresh, a flick just before it arms its first shot, and the first shot waits
        // (not a scoped sniper's, nor the fists'; at once with the assist off). True when it waits.
        bool PressWaits()
        {
            if (tapWaits)
                TapGoes();
            ForgetAimHold();
            pressDrag = dragHeadLeft > 0.0;
            bool sniper = Gun.Scope == "sniper";
            bool hipSniper = sniper && !ads && Player.Setting("hold_fire_scope", 1.0) == 0.0;
            shotWait = (!sniper || hipSniper) && !Gun.Melee && AssistActive() ? 0.0 : -1.0;
            return shotWait >= 0.0;
        }

        // set_firing's release while the first shot waits: a quick tap still fires (true: it goes now), and one with somebody
        // in reach but not under the crosshair yet once the help has it on him (ThinkAssist)
        bool ReleaseWaiting()
        {
            if (shotWait < 0.0)
                return false;
            tapWaits = !Feel.OldHelp && AssistActive() && help.PullReady && !help.Slows;
            if (tapWaits)
                return false;
            shotWait = -1.0;
            return true;
        }

        void TapGoes()
        {
            tapWaits = false;
            shotWait = -1.0;
            FireOnce();
        }

        // _think's assist part, once a frame before the held buttons go into Wish: the thumb's drag since the last frame,
        // the assist (the red crosshair, the target, the hold, the pull), the drag headshot, the room's flick rule, the
        // first shot's wait, ASSIST.
        void ThinkAssist(double delta)
        {
            double up = -vDrag, side = xDrag;
            vTravel -= vDrag;
            vMoved = vDrag != 0.0;
            sinceVMove = Math.Abs(vDrag) > 0.004 ? 0.0 : sinceVMove + delta;
            vDrag = 0.0;
            xDrag = 0.0;
            UpdateAimAssist(delta);
            LookPastTheGun(delta);
            UpdateDragHead(up, side, delta);
            FlickStep(delta);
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
                    Press(MatchButtons.Fire);           // the first shot leaves: FIRE held from now
                }
            }
            bool ask = firing && shotWait < 0.0 && !roomSpent && !(HasMe && Me.FlickSpent) && DragHeadOk();
            askedS = ask ? askedS + delta : 0.0;
            if (ask && askedS > GunDef.Interval + TickS)
            {
                SpendFlick();                           // the shot went (or the room said no): one ask per flick
                ask = false;
            }
            SetHeld(ref Session.Wish, MatchButtons.Assist, ask);
        }

        // The room told the player's own shot: one asked for spends the flick (player.gd: that shot spends it).
        void ShotSpends()
        {
            if (AssistAsked)
                SpendFlick();
        }

        void SpendFlick()
        {
            dragHeadLeft = 0.0;
            flickSpent = true;
            pressDrag = false;
            roomSpent = true;
            roomPaused = false;
            flickIdle = 0.0;
            askedS = 0.0;
            help.HeadshotGone();
            SetHeld(ref Session.Wish, MatchButtons.Assist, false);
        }

        // combat.js flickStep on the pitch the phone sends, a frame at a time (the frame's ticks): the look rose when its
        // pitch16 is FLICK_RISE over the last, less the kept part of the kicks told since.
        void FlickStep(double delta)
        {
            int p16 = MatchQuant.Pitch16(Session.Wish.Pitch);
            bool rose = flickP16 != int.MinValue && p16 - flickP16 - Math.Round(flickKick16, MidpointRounding.AwayFromZero) >= FLICK_RISE;
            flickP16 = p16;
            flickKick16 = 0.0;
            if (rose)
            {
                if (roomSpent && roomPaused)
                {
                    roomSpent = false;
                    roomPaused = false;
                }
                flickIdle = 0.0;
                return;
            }
            flickIdle = Math.Min(flickIdle + Math.Max(delta / TickS, 1.0), FLICK_PAUSE);
            if (flickIdle >= FLICK_PAUSE && roomSpent)
                roomPaused = true;
        }

        // OwnShot's kick as the room's flick rule counts it (pitch16 units of the kept part).
        void FlickKick(double keptDeg) => flickKick16 += keptDeg * 32767.0 / 90.0;

        // reset_for_round's assist part (a new round's flick is fresh), and a knock's or the end's.
        void ResetAssist()
        {
            vDrag = xDrag = vTravel = holdF = upRun = dragHeadLeft = 0.0;
            recoilP = recoilY = climbTaken = 0.0;
            vMoved = false;
            anchor = "";
            flickSpent = false;
            pressDrag = false;
            dragTarget = trackTarget = assistTarget = null;
            aimZone = "";
            onColumn = false;
            shotWait = -1.0;
            roomSpent = roomPaused = false;
            flickIdle = askedS = flickKick16 = 0.0;
            flickP16 = int.MinValue;
            help.Clear();
            tapWaits = false;
            if (Session != null)
                SetHeld(ref Session.Wish, MatchButtons.Assist, false);
        }

        // ------------------------------------------------------------------ player.gd's maths on the shown fighters

        double AimYaw
        {
            get => Session.Wish.Yaw;
            set => Session.Wish.Yaw = value;
        }

        double AimPitch
        {
            get => Session.Wish.Pitch;
            set => Session.Wish.Pitch = value;
        }

        // _aim_angles_for(p): the yaw and pitch (Godot's radians) the aim needs to put the camera's crosshair, with the
        // recoil on it, on `p`.
        void AimAnglesFor(Vector3 p, Vector3 camera, out double yaw, out double pitch)
        {
            Vector3 d = (p - camera).normalized;
            yaw = Math.Atan2(-d.x, d.z) - recoilY;
            pitch = Math.Asin(GMath.Clampf(d.y, -1.0, 1.0)) - recoilP;
        }

        double AimPitchFor(Vector3 p, Vector3 camera)
        {
            AimAnglesFor(p, camera, out _, out double pitch);
            return pitch;
        }

        // the room's recoil at the gun's next shot (the prediction's; a test's YOUR STATE as it is)
        void ReadRecoil()
        {
            MatchClient client = Session.Client;
            double yaw, pitch;
            if (client != null && client.Own.Has && !StateOverride.HasValue)
                pitch = client.Own.NextShotRecoil(out yaw);
            else
            {
                pitch = HasMe ? Me.RecoilPitchDeg : 0.0;
                yaw = HasMe ? Me.RecoilYawDeg : 0.0;
            }
            recoilP = pitch * Deg;
            recoilY = yaw * Deg;
        }

        // _climb_top(): AimAssist.ClimbTop with the spread now.
        double ClimbTop() => AimAssist.ClimbTop(chestP, headLo, headHi, GMath.DegToRad(CurrentSpread()), spreadScale);

        // _apply_recoil's part of a climb `r` the hold takes in: all but RECOIL_SHOW, and on the body all over the top less the
        // hold (AimHelp.ClimbRoom: held on the head, all that would lift the crosshair off it; the old help's drag headshot none)
        double ClimbTakenOf(double r)
        {
            double shown = Math.Max(r, 0.0) * AimAssist.RECOIL_SHOW;
            if (!Feel.OldHelp)
                shown = Math.Min(shown, help.ClimbRoom(ClimbTop()));
            else if (anchor != "head")
                shown = Math.Min(shown, Math.Max(ClimbTop() - Math.Max(holdF, 0.0) * Math.Max(headLo - chestP, 0.0), 0.0));
            return Math.Max(r, 0.0) - shown;
        }

        // The climb the hold takes in, out of the aim: a kick's part with the kick (`was`: the recoil a frame before), what it
        // took too much or too little as the pull eases (`step`); given back with the recoil as it settles once nothing holds.
        void HoldClimb(double was, bool held, double step)
        {
            double r = Math.Max(recoilP, 0.0), before = Math.Max(was, 0.0), taken = climbTaken;
            if (held)
            {
                double now = ClimbTakenOf(r);
                taken += now - ClimbTakenOf(before);
                taken += (now - taken) * step;
            }
            else if (r < before)
                taken *= r / before;
            taken = GMath.Clampf(taken, 0.0, r);
            if (taken == climbTaken)
                return;
            AimPitch = GMath.Clampf(AimPitch - (taken - climbTaken), GMath.DegToRad(PlayerCamera.PITCH_MIN), GMath.DegToRad(PlayerCamera.PITCH_MAX));
            climbTaken = taken;
        }

        // _body_miss_angle(f)'s line: the crosshair's ray to the body, a line from the feet to over the head: the top 0.12 m
        // along the head's up over its hit zone, the bottom between the feet bones (behind the body when prone), on the
        // fighter's model (OnlineFighterView: HeadUp, FeetMiddle; straight up and its feet without one)
        static double BodyGap(IFighterView f, IHudFighterView h, Vector3 camera, Vector3 fwd, out double dist)
        {
            var o = f as OnlineFighterView;
            Vector3 top = h.HeadPosition + (o != null ? o.HeadUp : Vector3.up) * 0.12f;
            Vector3 bottom = (o != null ? o.FeetMiddle : f.Position) + Vector3.up * 0.08f;
            return Player.LineGap(camera, fwd, bottom, top, out dist);
        }

        bool AllyOf(IFighterView f)
        {
            MatchView v = View;
            return v != null && v.TeamMode && f.Team == v.Team;
        }

        bool Sees(IHudFighterView h, ref int seen)
        {
            if (seen < 0)
                seen = CanSee(h.ChestPosition) || CanSee(h.HeadPosition) ? 1 : 0;
            return seen == 1;
        }

        readonly MuzzleCover cover = new MuzzleCover();

        // whether cover stands before the gun (MuzzleCover), while it could fire: not running, no item in hand, not through a scope
        void LookPastTheGun(double delta)
        {
            var me = Arena != null ? Arena.Player as OnlineFighterView : null;
            if (me == null || ViewCamera == null || !Alive || Knocked || Healing || Reloading || Sprinting || readyItem.Length > 0
                || Me.ThrowS > 0.0 || Gun.Melee || IsScoped())
            {
                cover.Clear();
                return;
            }
            if (Eye == null || !Eye.AimLine(out Vector3 camera, out Vector3 along))
            {
                camera = ViewCamera.transform.position;
                along = ViewCamera.transform.forward;
            }
            float level = Mathf.Max(Vector3.Dot(EyeUnity() - camera, along), 0f);
            AimHelp.Man man = help.Target;
            cover.Tick(delta, camera + along * level, along, me.MuzzleNow, (float)(GunDef.Range * 1.6),
                man.Who != null ? (float)man.Dist - level : float.PositiveInfinity);
        }

        // The aim help's frame (AimHelp): every enemy measured against the crosshair's line of this moment, the room's red
        // crosshair, whom FIRE holds, the climb in the hold, the view turned onto him.
        void UpdateAimAssist(double delta)
        {
            if (Feel.OldHelp)
            {
                UpdateAimAssistOld(delta);
                return;
            }
            assistTarget = null;
            onTarget = scopeRed = false;
            aimZone = "";
            anchor = "";
            onColumn = false;
            double climbWas = recoilP;
            ReadRecoil();
            Camera cam = ViewCamera;
            IReadOnlyList<IFighterView> list = AssistFighters ?? (Arena != null ? Arena.Fighters : null);
            if (cam == null || list == null || !Alive || Knocked)
            {
                help.Clear();
                HoldClimb(climbWas, false, 0.0);
                return;
            }
            // (_sync_aim_rig: the crosshair's line from the aim of this moment; without the online view the camera as it is)
            if (Eye == null || !Eye.AimLine(out Vector3 camera, out Vector3 fwd))
            {
                camera = cam.transform.position;
                fwd = cam.transform.forward;
            }
            WeaponDef gun = GunDef;
            bool fire = firing || tapWaits, scoped = IsScoped();
            // (the PREP holds FIRE back: nothing to catch anybody for)
            help.Begin(delta, AssistActive() && !HoldFire && gun.Assist > 0.0, gun,
                ads ? Math.Tan(cam.fieldOfView * Deg * 0.5) / Math.Tan(PlayerCamera.HipFov * Deg * 0.5) : 1.0,
                fire, dragHeadLeft > 0.0 || pressDrag, flickSpent);
            double reach = gun.Range * 1.6;
            Vector3 eye = EyeUnity(), run = OwnVelocity();
            for (int i = 0; i < list.Count; i++)
            {
                IFighterView f = list[i];
                if (f == null || f.IsPlayer || !f.Alive || AllyOf(f) || !(f is IHudFighterView h))
                    continue;                   // (teammates: no help, no red crosshair)
                var o = f as OnlineFighterView;
                if (o != null && !o.Shown)
                    continue;                   // (an enemy the room does not send is not there to aim at)
                Vector3 chest = h.ChestPosition, head = h.HeadPosition;
                double gap = BodyGap(f, h, camera, fwd, out double dist);
                string zone = Player.ZoneAt(head, Player.MissOf(gap, dist), camera, fwd);
                int seen = -1;
                if (zone != "" && Vector3.Distance(camera, chest) <= reach && Sees(h, ref seen))
                    onTarget = true;
                scopeRed = scopeRed || scoped && dist <= reach && Player.ScopeHits(o != null ? o.Model : null, camera, fwd, gap, dist);
                if (help.Asks(f, zone, dist, gap, Vector3.Distance(eye, chest)))
                    help.Tell(Player.ManFor(f, o != null && o.Knocked, zone, gap, dist, chest, head, eye, camera, fwd, recoilY, recoilP,
                        GoesOn(h.Velocity, run, delta)), Sees(h, ref seen));
            }
            double yaw = AimYaw, pitch = AimPitch, kick = recoilY * AimAssist.RECOIL_SHOW;
            help.Decide(fire, yaw, ref pitch, ClimbShown, kick);
            AimPitch = pitch;
            AimHelp.Man m = help.Target;
            assistTarget = m.Who as IFighterView;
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
                colTol = Player.ColumnTol(m.HeadFlat);
                holdF = help.HoldF;
                anchor = help.Caught == null ? "" : help.HoldsHead ? "head" : "body";
            }
            HoldClimb(climbWas, AssistEngaged(), 1.0 - Math.Exp(-AimAssist.PULL_RATE * AssistStrength() * delta));
            pitch = AimPitch;
            help.Turn(fire, ClimbShown, kick, ref yaw, ref pitch);
            AimYaw = yaw;
            AimPitch = GMath.Clampf(pitch, GMath.DegToRad(PlayerCamera.PITCH_MIN), GMath.DegToRad(PlayerCamera.PITCH_MAX));
            onColumn = assistTarget != null && Math.Abs(GMath.Wrapf(colYaw - yaw, -Math.PI, Math.PI)) <= colTol;
        }

        // Faster than anybody runs or falls: his place came late, or he is shown again
        const float GO_MAX = 15f;

        // How far somebody goes on, as the player running at `run` sees it, until the room takes this picture's look: it is made from the
        // places the picture before was drawn with, and leaves with this one's (MatchSession's Update comes after this one).
        static Vector3 GoesOn(Vector3 velocity, Vector3 run, double delta) =>
            velocity.sqrMagnitude > GO_MAX * GO_MAX ? Vector3.zero : (velocity - run) * (float)delta;

        // player.gd's _update_aim_assist(delta) (Feel.OldHelp): the red crosshair, the assist's target, its regions, the tracking,
        // the anchor, the pull.
        void UpdateAimAssistOld(double delta)
        {
            assistTarget = null;
            onTarget = scopeRed = false;
            aimZone = "";
            onColumn = false;
            double climbWas = recoilP;
            ReadRecoil();
            Camera cam = ViewCamera;
            IReadOnlyList<IFighterView> list = AssistFighters ?? (Arena != null ? Arena.Fighters : null);
            if (cam == null || list == null || !Alive || Knocked)
            {
                trackTarget = null;
                anchor = "";
                HoldClimb(climbWas, false, 0.0);
                return;
            }
            // (_sync_aim_rig: the crosshair's line from the aim of this moment; without the online view the camera as it is)
            if (Eye == null || !Eye.AimLine(out Vector3 camera, out Vector3 fwd))
            {
                camera = cam.transform.position;
                fwd = cam.transform.forward;
            }
            bool scoped = IsScoped();
            double maxRange = scoped ? AimAssist.RANGE_SCOPE : AimAssist.RANGE_HIP;
            double bestScore = double.PositiveInfinity, bestMiss = Math.PI;
            double reach = GunDef.Range * 1.6;
            IHudFighterView best = null;
            for (int i = 0; i < list.Count; i++)
            {
                IFighterView f = list[i];
                if (f == null || f.IsPlayer || !f.Alive || AllyOf(f) || !(f is IHudFighterView h))
                    continue;                   // (teammates: no assist, no red crosshair)
                if (f is OnlineFighterView ov && !ov.Shown)
                    continue;                   // (an enemy the room does not send is not there to aim at)
                Vector3 chest = h.ChestPosition;
                float dist = Vector3.Distance(camera, chest);
                double gap = BodyGap(f, h, camera, fwd, out double lineDist), miss = Player.MissOf(gap, lineDist);
                string zone = Player.ZoneAt(h.HeadPosition, miss, camera, fwd);
                int seen = -1;
                if (zone != "" && dist <= reach && Sees(h, ref seen))
                    onTarget = true;
                scopeRed = scopeRed || scoped && dist <= reach
                    && Player.ScopeHits((f as OnlineFighterView)?.Model, camera, fwd, gap, lineDist);
                if (dist > maxRange)
                    continue;
                double cone = GMath.DegToRad(scoped ? AimAssist.CONE_SCOPE_DEG : AimAssist.CONE_DEG);
                if (!scoped)
                    cone *= GMath.Clampf(10.0 / Math.Max(dist, 1.0), 0.6, 3.0);
                if (miss > cone || !Sees(h, ref seen))
                    continue;
                if (miss < bestScore)
                {
                    bestScore = miss;
                    bestMiss = miss;
                    assistTarget = f;
                    best = h;
                    aimZone = zone;
                }
            }
            if (assistTarget == null || !AssistActive())
            {
                trackTarget = null;
                anchor = "";
                HoldClimb(climbWas, false, 0.0);
                return;
            }
            double strength = AssistStrength();
            Vector3 head = best.HeadPosition;
            float band = (float)AimAssist.HEAD_BAND;
            AimAnglesFor(best.ChestPosition, camera, out double chestYaw, out double chestPitch);
            chestP = chestPitch;
            headLo = AimPitchFor(head - Vector3.up * band, camera);
            headHi = AimPitchFor(head + Vector3.up * band, camera);
            lipHi = AimPitchFor(head + Vector3.up * (band + (float)AimAssist.LIP), camera);
            float d = Vector3.Distance(camera, head);
            // (the shots start level with the eyes on the crosshair's ray: nearer the target than the camera)
            spreadScale = GMath.Clampf(1.0 - Math.Max(Vector3.Dot(EyeUnity() - camera, fwd), 0f) / Math.Max(d, 0.5), 0.0, 1.0);
            colYaw = chestYaw;
            AimAnglesFor(head, camera, out headYaw, out _);
            colTol = Math.Atan(0.35 / Math.Max(d, 0.5)) + GMath.DegToRad(AimAssist.BUBBLE_DEG + 1.5);
            onColumn = Math.Abs(GMath.Wrapf(colYaw - AimYaw, -Math.PI, Math.PI)) <= colTol;
            bool onBody = bestMiss <= GMath.DegToRad(AimAssist.TRACK_DEG);
            // Tracking: follow the target's angular motion while on (or right next to) it.
            Vector3 cd = (best.ChestPosition - camera).normalized;
            var chestDir = new Vector3(cd.x, cd.y, -cd.z);               // (Godot space)
            if (ReferenceEquals(trackTarget, assistTarget) && onBody)
            {
                double prevX = Math.Atan2(-trackDir.x, -trackDir.z), prevY = Math.Asin(GMath.Clampf(trackDir.y, -1.0, 1.0));
                double nowX = Math.Atan2(-chestDir.x, -chestDir.z), nowY = Math.Asin(GMath.Clampf(chestDir.y, -1.0, 1.0));
                double k = GMath.Clampf(AimAssist.TRACK * strength, 0.0, 1.0);
                AimYaw += GMath.Wrapf(nowX - prevX, -Math.PI, Math.PI) * k;
                AimPitch += (nowY - prevY) * k;
            }
            if (!ReferenceEquals(trackTarget, assistTarget))
                anchor = "";
            trackTarget = assistTarget;
            trackDir = chestDir;
            // The drag decides what firing holds, where the aim is whenever the thumb is still.
            bool dragged = Math.Abs(vTravel) > AimAssist.DRAG_DEAD;
            double neck = Math.Max(headLo - chestP, 1e-4);
            if (vMoved && dragged)
                anchor = "";
            else if (anchor == "")
            {
                if (aimZone == "head" || (onColumn && AimPitch >= headLo && AimPitch <= lipHi))
                    anchor = "head";
                else if (AimPitch > headHi && (dragged || onColumn))
                    anchor = "over";
                else
                {
                    anchor = "body";
                    holdF = dragged ? GMath.Clampf((AimPitch - chestP - ClimbShown) / neck, AimAssist.HOLD_F_MIN, AimAssist.HEAD_AFTER_F) : 0.0;
                }
            }
            bool dragLive = dragHeadLeft > 0.0 || pressDrag;
            if (anchor == "head" && firing && !dragLive && shotWait < 0.0)
            {
                anchor = "body";
                holdF = AimAssist.HEAD_AFTER_F;
            }
            HoldClimb(climbWas, AssistEngaged(), 1.0 - Math.Exp(-AimAssist.PULL_RATE * strength * delta));
            // Pull while firing: sideways onto the body always; the height only while the thumb is still.
            if (firing && strength > 0.0)
            {
                AimAnglesFor(head, camera, out double wantX, out double wantY);
                if (anchor != "head")
                {
                    // (over the hold the climb that shows, and its share to the side)
                    wantX = chestYaw + recoilY * AimAssist.RECOIL_SHOW;
                    wantY = chestP + holdF * neck + ClimbShown;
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

        // _update_drag_head(up, side, delta): a quick, mostly upward movement with the crosshair on the target's body, head
        // or lip arms the drag headshot for DRAG_HEAD_WINDOW s; a movement whose drag headshot went arms nothing more.
        void UpdateDragHead(double up, double side, double delta)
        {
            sinceUp = up > 1e-5 ? 0.0 : sinceUp + delta;
            if (up > 1e-5)
                upRun += up;
            else if (up < -AimAssist.DRAG_DEAD * 0.5 || sinceUp > 0.1)
            {
                upRun = 0.0;                    // (the thumb went down, or stopped: the next flick starts afresh)
                flickSpent = false;
            }
            dragHeadLeft = Math.Max(dragHeadLeft - delta, 0.0);
            if (dragTarget != null && (!ReferenceEquals(dragTarget, assistTarget) || !dragTarget.Alive))
                dragHeadLeft = 0.0;
            // (a flick that began on him just before FIRE arms it too: the help takes the view back up his column)
            bool caught = !Feel.OldHelp && help.FlickCaught;
            if (flickSpent || (!caught && (up / Math.Max(delta, 1e-4) < AimAssist.DRAG_HEAD_SPEED || side > up * 2.0))
                || upRun < AimAssist.DRAG_HEAD_MIN * GMath.Clampf(AssistStrength(), 0.0, 1.0))
                return;
            if (assistTarget == null || !AssistActive() || IsScoped() || Gun.Melee)
                return;
            if (!caught && (AimPitch > lipHi || !(aimZone != "" || onColumn)))
                return;
            if (!Feel.OldHelp && targetFar > AimAssist.RANGE_HIP)
                return;                         // (the help reaches further than the room's drag headshot)
            dragHeadLeft = AimAssist.DRAG_HEAD_WINDOW;
            dragTarget = assistTarget;
        }

        // _drag_head_dir's test: the shot fired now would be a drag headshot (armed, or the press's first shot was; the
        // crosshair level with the target's column from DRAG_HEAD_REACH under the head band to the lip's top; the head in
        // sight)
        bool DragHeadOk()
        {
            if (!(dragHeadLeft > 0.0 || pressDrag) || dragTarget == null || !ReferenceEquals(dragTarget, assistTarget))
                return false;
            if (!dragTarget.Alive || !AssistActive() || IsScoped() || Gun.Melee || !(dragTarget is IHudFighterView h))
                return false;
            Vector3 camera = ViewCamera.transform.position;
            Vector3 head = h.HeadPosition;
            double band = AimAssist.HEAD_BAND;
            double lo = Math.Max(AimPitchFor(head - Vector3.up * (float)(band + AimAssist.DRAG_HEAD_REACH), camera), Math.Min(chestP, headLo));
            double sideTol = Math.Atan((band + 0.15) / Math.Max(Vector3.Distance(camera, head), 0.5)) + GMath.DegToRad(1.0);
            bool sideOk = aimZone == "head"
                || Math.Abs(GMath.Wrapf(AimAssist.ColumnYaw(AimPitch, chestP, headLo, colYaw, headYaw) - AimYaw, -Math.PI, Math.PI)) <= sideTol;
            return AimPitch >= lo && AimPitch <= lipHi && sideOk && CanSee(head);
        }

        // add_look's turn (after the free looks): what counts of the thumb is the help's (AimHelp.Look), and its travel for the
        // next frame's. `side` and `down` the stroke's own turn, screen heights at `degPerPx`, `upRate` a whole screen height's
        // up (LookStroke).
        void AssistedLook(Vector2 rel, double degPerPx, double side, double down, double upRate, float vh)
        {
            if (Feel.OldHelp)
            {
                AssistedLookOld(rel, degPerPx, side, down, vh);
                return;
            }
            double full = GMath.DegToRad(degPerPx * vh), yaw = AimYaw, pitch = AimPitch;
            help.Look(rel.x / (double)vh, rel.y / (double)vh, side * full, down * full, upRate * full, AssistStrength(), firing || tapWaits,
                dragHeadLeft > 0.0 || pressDrag, flickSpent, ClimbShown, ref yaw, ref pitch);
            AimYaw = yaw;
            AimPitch = GMath.Clampf(pitch, GMath.DegToRad(PlayerCamera.PITCH_MIN), GMath.DegToRad(PlayerCamera.PITCH_MAX));
            vDrag += rel.y / Math.Max(vh, 1f);
            xDrag += Math.Abs(rel.x) / Math.Max(vh, 1f);
        }

        // player.gd's own (Feel.OldHelp): the friction on the target, a mostly upward drag kept to its column (and sliding onto
        // it), the drag regions up its column.
        void AssistedLookOld(Vector2 rel, double degPerPx, double side, double down, float vh)
        {
            double turn = side * vh;
            bool active = AssistActive();
            double strength = AssistStrength();
            if (aimZone != "" && active)
                turn = rel.x * GMath.Lerp(1.0, AimAssist.FRICTION, strength);
            bool upward = assistTarget != null && active && rel.y < 0f && Math.Abs(rel.x) < Math.Abs(rel.y) * 2f;
            if (upward && onColumn)
                turn *= AimAssist.DRAG_SIDE;
            AimYaw -= GMath.DegToRad(turn * degPerPx);
            double per = AimAssist.NECK_DRAG * GMath.DegToRad(degPerPx * vh);
            double share = GMath.Clampf(GMath.DegToRad(-rel.y * degPerPx) / Math.Max(per, 1e-5), 0.0, 1.0) * GMath.Clampf(strength, 0.0, 1.0);
            if (upward && !onColumn)
            {
                AimYaw += GMath.Wrapf(colYaw - AimYaw, -Math.PI, Math.PI) * share;
                onColumn = Math.Abs(GMath.Wrapf(colYaw - AimYaw, -Math.PI, Math.PI)) <= colTol;
            }
            double pitchPerPx = degPerPx * Player.LOOK_PITCH;
            double dy = -GMath.DegToRad(rel.y * pitchPerPx);
            if (onColumn && assistTarget != null && active)
            {
                double restLift = Math.Max(ClimbShown, 0.0)     // _rest_lift(): the climb, and while firing the hold's height
                    + (firing ? Math.Max(holdF, 0.0) * Math.Max(headLo - chestP, 0.0) : 0.0);
                AimPitch = AimAssist.SlowedPitch(AimPitch, dy, GMath.DegToRad(pitchPerPx * vh), strength, chestP, restLift, headLo, headHi, lipHi);
            }
            else
                AimPitch -= GMath.DegToRad(down * vh * degPerPx);
            AimPitch = GMath.Clampf(AimPitch, GMath.DegToRad(PlayerCamera.PITCH_MIN), GMath.DegToRad(PlayerCamera.PITCH_MAX));
            if (upward && onColumn)
                AimYaw += GMath.Wrapf(AimAssist.ColumnYaw(AimPitch, chestP, headLo, colYaw, headYaw) - AimYaw, -Math.PI, Math.PI) * share;
            vDrag += rel.y / Math.Max(vh, 1f);
            xDrag += Math.Abs(rel.x) / Math.Max(vh, 1f);
        }
    }
}
