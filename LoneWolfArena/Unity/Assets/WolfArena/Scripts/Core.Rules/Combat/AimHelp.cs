// The aim help (lane aim): whom it holds, how far it turns the view, how much the thumb counts, when the crosshair is red and
// when the first bullet may go. One rule for the online match's controls (Game/Online/MatchControls.Assist.cs, once a picture)
// and the training ground's player (Game/Fighters/Player.Assist.cs, once a tick): they only tell it where each enemy stands
// against the crosshair's line. Engine-free, allocates nothing. The help as player.gd has it stays in those two files behind
// Feel.OldHelp; the drag regions up a body (AimAssist.SlowedPitch) and the drag headshot are the same in both.
using System;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// BEFORE FIRE the view is the thumb's alone: nothing turns it. Only a slow thumb turns less while the crosshair is on a body,
    /// so that it is easy to stop there. FIRE CATCHES the enemy nearest to the crosshair within REACH and turns the view onto
    /// him at once (the snap), then holds the crosshair on the spot it caught: where it was on him, on the head too (at his arm: the
    /// torso beside it), or his chest when it was beside him. While he is held the thumb counts for little and the crosshair comes
    /// back to that spot, so it follows him by itself; only a quick upward drag is free, for the drag headshot (one that began just
    /// before FIRE counts as if FIRE had come first, unless it went off to the side). FIRE up, his end, cover between or a hard
    /// swipe let him go; after a swipe he is caught again once the thumb has rested, or with a new press. With FIRE down already,
    /// somebody who comes into sight beside the crosshair is caught a moment later: the view does not turn onto one nobody has seen
    /// yet. RED means that FIRE would catch somebody now.
    /// Everything is a rate a second worked out for a whole picture at once (what moved in it moved evenly), so that 20, 30, 60
    /// and 120 pictures a second play the same, also where the places told are a picture old (Man.LeadYaw). Nothing here decides a
    /// hit: it only turns the view.
    /// Angles in radians unless named _DEG or Deg; yaw grows to the left and pitch up, as the aim's do.
    /// </summary>
    public sealed class AimHelp
    {
        public const double SNAP = 57.0;            // 1/s: how fast the snap closes the way onto him ...
        public const double SNAP_S = 0.12;          // ... for this long at most (s)
        public const double HOLD = 27.0;            // 1/s: how fast the crosshair comes back to the held spot
        public const double THUMB = 0.35;           // the thumb's share of the look while somebody is held
        public const double REACH_DEG = 7.0;        // how far from the crosshair FIRE catches, on the screen, up to NEAR_M from the camera ...
        public const double REACH_FAR_DEG = 4.0;    // ... falling evenly to this at FAR_M ...
        public const double NEAR_M = 20.0, FAR_M = 45.0;
        public const double MOST_M = 50.0;          // ... and nobody beyond this
        public const double FIST_M = 3.0;           // the fists: only somebody this near to the player
        public const double KEEP_DEG = 1.0;         // the thumb tears him loose this far past the reach
        public const double UNSEEN_S = 0.1;         // s behind cover until he is let go
        public const double FRESH_S = 0.15;         // s in sight until a FIRE that is down already catches somebody beside the crosshair ...
        public const double GONE_S = 0.8;           // ... when he comes into sight after this long out of it
        public const double SLOW = 0.4;             // what a slow thumb loses on a body
        public const double SLOW_FULL = 0.07;       // screen heights a second up to which it loses all of that ...
        public const double SLOW_NONE = 0.20;       // ... and from which it loses nothing
        public const double SLOW_EASE = 0.05;       // s over which the thumb's speed is taken
        public const double STEP_DEG = 10.0;        // the most one picture turns: a camera close behind the shoulder must not jump
        public const double SHOT_S = 0.10;          // s the first bullet waits at most for the snap
        public const double HALF_WIDTH = 0.32;      // m from his middle line that count as on him ...
        public const double HOLD_SIDE = 0.15;       // ... and that a spot on his body is held at most: an arm's edge is lost as he runs
        public const double HEAD_CLIMB = 0.25;      // share of the head band over its middle the recoil may lift a crosshair held on a head to
        const double SWING_LEAST = 0.25;            // (Man.Swing near the camera)
        const double SETTLED_DEG = 0.2;             // a snap this near to its end is over
        const double PAUSE_S = 0.1;                 // a thumb still for this long starts afresh
        const int MANY = 16;                        // enemies in sight at once whose time it keeps
        const double Deg = Math.PI / 180.0;

        /// <summary>An enemy as the caller sees him this picture.</summary>
        public struct Man
        {
            /// <summary>The fighter (the caller's own object).</summary>
            public object Who;
            /// <summary>Down, waiting for a revive: those on their feet come first.</summary>
            public bool Knocked;
            /// <summary>His head is further along from his chest than it is over it.</summary>
            public bool Lies;
            /// <summary>Where the crosshair is on him: "head", "body" (just beside him too) or "" (over the head, or off him).</summary>
            public string Zone;
            /// <summary>The camera to the point of his middle line (his feet to over his head) nearest to the crosshair's line, m.</summary>
            public double Dist;
            /// <summary>The angle between that point and the crosshair, as the camera sees it.</summary>
            public double Gap;
            /// <summary>The player's own eyes to his chest, m.</summary>
            public double Near;
            /// <summary>The aim that puts the crosshair, with the recoil on it, on his chest and on his head's middle.</summary>
            public double ChestYaw, ChestPitch, HeadYaw, HeadPitch;
            /// <summary>The aim's pitch for the head band's bottom and top, and for the top of the lip over it (AimAssist).</summary>
            public double HeadLo, HeadHi, LipHi;
            /// <summary>The camera to his chest and to his head over the ground, m.</summary>
            public double ChestFlat, HeadFlat;
            /// <summary>
            /// 1 less the camera's arm over his distance: the camera hangs behind the player and swings as the view turns, so a turn
            /// moves the crosshair over him by this share of it.
            /// </summary>
            public double Swing;
            /// <summary>
            /// How far his chest goes on across the camera's view until the shot leaves (radians, as the aim's): the online match's places are
            /// a picture old by then. 0 where he is told as the shot finds him.
            /// </summary>
            public double LeadYaw, LeadPitch;
        }

        // a spot on him: on the head, `Side` m to the right of its middle and `Up` m over it; on the body the height `F` (0 the chest, 1 the
        // head band's bottom, the feet under 0) and `Side` m to the right of his column, and on one who lies `Up` m over his chest
        struct Spot
        {
            public bool Head;
            public double F, Side, Up;
        }

        // this picture (Begin)
        double dt;
        bool works, catches, melee, slows;
        bool live, spent;                           // a drag headshot is armed; the upward movement going on has had its own
        double assist, farthest, zoom = 1.0;
        Man best, under;                            // the one FIRE would catch; the one the crosshair is on or just beside

        // whom it holds, and where
        Man man;
        bool there, sees, isOn;                     // he was told this picture, in sight, with the crosshair on his own width
        double unseen;
        Spot hold;
        bool snapped, opening, freed;
        object swiped;                              // the one a hard swipe has just freed the view from: not again before the thumb has rested
        double snapLeft;
        double leftYaw, leftPitch;                  // what is left of the way to the held spot after the last picture (turn of the view)
        double pullYaw, pullPitch;                  // the thumb's own part of it
        double pushYaw, pushPitch;                  // the thumb's turn since then

        // with FIRE down (and somebody to catch by it): since when, and who is in sight since when, and when last (s on this clock)
        bool fireDown;
        double clock, fireSince = double.PositiveInfinity;
        readonly object[] met = new object[MANY];
        readonly double[] metSince = new double[MANY], metLast = new double[MANY];

        // the thumb (screen heights)
        double sum, sumUp, sumSide, since = 99.0, before, speed, lastS = 1.0 / 60.0;
        bool quickUp, quickUpBefore;
        double loose, looseRaw, perScreen, strength;       // the turn up of this picture with nobody held, and the drag's own; Look's last two for it

        // an upward drag going on with nobody held: the one FIRE would have caught when it began, the spot the crosshair had on him, the
        // drag's own turn so far, whether it was a flick, he this picture
        bool rising, riseQuick;
        object riseWho;
        Spot riseSpot;
        double rise;
        Man risen;

        /// <summary>Whom it holds now (null: nobody).</summary>
        public object Caught => man.Who;

        /// <summary>FIRE would catch somebody now, or holds somebody: the crosshair is red.</summary>
        public bool PullReady => man.Who != null || best.Who != null;

        /// <summary>Whom it works on: the one it holds, else the one FIRE would catch, else the one under the crosshair (Who null: none).</summary>
        public Man Target => man.Who != null ? man : best.Who != null ? best : under;

        /// <summary>The held spot is on the head.</summary>
        public bool HoldsHead => man.Who != null && hold.Head;

        /// <summary>The held spot's height on the body: 0 the chest, 1 the head band's bottom, the feet under 0.</summary>
        public double HoldF => man.Who != null && !hold.Head ? hold.F : 0.0;

        /// <summary>The crosshair has come onto the one it holds (or nobody is held): the first bullet need not wait.</summary>
        public bool Arrived { get; private set; } = true;

        /// <summary>FIRE has just caught the one a flick began on, before FIRE: the drag headshot is armed.</summary>
        public bool FlickCaught { get; private set; }

        /// <summary>The crosshair is on somebody's own width: a slow thumb turns less.</summary>
        public bool Slows => slows;

        /// <summary>The thumb's speed (screen heights a second), as SLOW_EASE takes it.</summary>
        public double ThumbSpeed => speed;

        /// <summary>How far from the crosshair FIRE catches somebody `dist` m from the camera (degrees on the screen; 0: not at all).</summary>
        public static double ReachDeg(double dist) => dist > MOST_M ? 0.0
            : GMath.Lerp(REACH_DEG, REACH_FAR_DEG, GMath.Clampf((dist - NEAR_M) / (FAR_M - NEAR_M), 0.0, 1.0));

        /// <summary>Half his own width as the camera sees it `dist` m away.</summary>
        public static double Width(double dist) => Math.Atan(HALF_WIDTH / Math.Max(dist, 0.5));

        /// <summary>A sniper's scope is red where the bullet passes a man's hit zones by this at most (m): so much he may stand otherwise
        /// in the match room than on the screen.</summary>
        public const double SCOPE_M = 0.03;

        /// <summary>
        /// The sign in a sniper's scope: a scoped shot gets no help, so it is red where the bullet hits and nowhere else. `beside`: how
        /// far the crosshair's line passes the nearest of his hit zones (m; 0: through one).
        /// </summary>
        public static bool ScopeRed(double beside) => beside <= SCOPE_M;

        // ------------------------------------------------------------------ the picture, in this order

        /// <summary>
        /// A picture `delta` s after the last begins: `active` the help is on (the setting, the room's rule, no free look), the gun in hand,
        /// `viewZoom` tan(half the view) over the same of the hip's (1 from the hip), `fire` FIRE is down. A sniper rifle gets no pull,
        /// only the slow thumb. `armed`: a drag headshot is armed; `had`: the upward movement going on has had its headshot.
        /// </summary>
        public void Begin(double delta, bool active, WeaponDef gun, double viewZoom, bool fire, bool armed, bool had)
        {
            dt = Math.Max(delta, 0.0);
            clock += dt;
            live = armed;
            spent = had;
            works = active;
            melee = gun.Melee;
            catches = active && gun.Class != "SNIPER";
            fireDown = catches && fire;
            fireSince = fireDown ? Math.Min(fireSince, clock) : double.PositiveInfinity;
            assist = Math.Min(gun.Assist, 1.0);
            farthest = gun.Range * 1.6;
            zoom = viewZoom;
            best = default;
            under = default;
            risen = default;
            slows = there = FlickCaught = false;
        }

        /// <summary>
        /// Whether this enemy matters now, so that the caller measures him and asks whether he is in sight (Tell): one under the
        /// crosshair always, and with the help on whom it holds and who is in reach, with FIRE down everybody.
        /// </summary>
        public bool Asks(object who, string zone, double dist, double gap, double near) => zone.Length > 0 || fireDown
            || (works && (ReferenceEquals(who, man.Who) || ReferenceEquals(who, riseWho) || InReach(dist, gap, near)));

        /// <summary>One of those, `seen` with nothing between him and the player's eyes.</summary>
        public void Tell(in Man m, bool seen)
        {
            bool on = On(m.Zone, m.Dist, m.Gap);
            if (ReferenceEquals(m.Who, man.Who))
            {
                man = m;
                there = true;
                sees = seen;
                isOn = on;
            }
            if (!seen)
                return;
            bool fresh = fireDown && Fresh(m.Who);
            if (ReferenceEquals(m.Who, riseWho))
                risen = m;
            slows |= on && works;
            if (m.Zone.Length > 0 && (under.Who == null || m.Gap < under.Gap))
                under = m;
            if (InReach(m.Dist, m.Gap, m.Near) && !ReferenceEquals(m.Who, swiped) && (!fresh || m.Zone.Length > 0)
                && (best.Who == null || (m.Knocked == best.Knocked ? m.Gap < best.Gap : best.Knocked)))
                best = m;
        }

        // He is in sight with FIRE down: whether he came into it only a moment ago. A press knows everybody it finds.
        bool Fresh(object who)
        {
            int k = 0;
            for (int i = 0; i < MANY && !ReferenceEquals(met[k], who); i++)
                if (ReferenceEquals(met[i], who) || metLast[i] < metLast[k])
                    k = i;                          // (his place, else that of the one out of sight for the longest)
            bool known = ReferenceEquals(met[k], who);
            if (!known && met[k] != null && metLast[k] >= clock)
                return false;                       // (more of them than places)
            if (!known || clock - metLast[k] >= GONE_S - 1e-9)
                metSince[k] = clock;
            met[k] = who;
            metLast[k] = clock;
            return metSince[k] > fireSince && clock - metSince[k] < FRESH_S - 1e-9;
        }

        static bool On(string zone, double dist, double gap) => zone.Length > 0 && gap <= Width(dist);

        bool InReach(double dist, double gap, double near) => catches && (melee ? near <= FIST_M : dist <= farthest)
            && gap <= ReachDeg(dist) * zoom * Deg && dist <= MOST_M;

        /// <summary>
        /// All enemies are told: he is kept or let go, or, with FIRE down (or a sight just opened) and nobody held, the nearest is
        /// caught. `yaw` and `pitch` the aim, `climb` the recoil that shows over the held spot, `kick` its share to the side.
        /// </summary>
        public void Decide(bool fire, double yaw, ref double pitch, double climb, double kick)
        {
            bool wanted = catches && (fire || opening);
            if (man.Who != null)
            {
                unseen = there && sees ? 0.0 : unseen + dt;
                if (!wanted || !there || unseen >= UNSEEN_S - 1e-9 || (melee && man.Near > FIST_M + 0.5))
                    LetGo();
            }
            else if (wanted && ((fire && Flew(yaw, climb)) || best.Who != null))
                Catch(yaw, ref pitch, climb, kick);
            if (man.Who == null)
                opening = false;
        }

        // FIRE comes with a flick that began on somebody a moment ago: he is the one, unless it brought the crosshair near another, or
        // it was so long that it goes over his head, or it left his reach to the side (then it was a look like any other)
        bool Flew(double yaw, double climb)
        {
            if (!rising || !riseQuick || spent || risen.Who == null || (best.Who != null && !ReferenceEquals(best.Who, risen.Who)))
                return false;
            man = risen;
            hold = riseSpot;
            double spot = SpotPitch(climb), beside = GMath.Wrapf(Column(man, spot) - yaw, -Math.PI, Math.PI);
            FlickCaught = UpHisColumn(spot, rise, climb) < man.LipHi && Math.Abs(beside) <= ReachDeg(man.Dist) * zoom * Deg;
            if (!FlickCaught)
                man = default;
            return FlickCaught;
        }

        void Catch(double yaw, ref double pitch, double climb, double kick)
        {
            bool flew = FlickCaught;
            if (!flew)
                man = best;
            isOn = On(man.Zone, man.Dist, man.Gap);
            sees = there = true;
            unseen = 0.0;
            snapLeft = snapped ? 0.0 : SNAP_S;
            snapped = true;
            // a flick that begins with FIRE, or just before: he is held from where the crosshair was when it began, and it goes up his
            // column from the held spot. What it did in this picture is taken back and done so; what it did before, the snap brings back.
            live |= flew;
            freed = Flicks;
            double up = freed ? loose : 0.0;
            pitch -= up;
            if (!flew)
                hold = SpotAt(man, yaw, pitch, climb, kick, up == 0.0);
            Off(yaw, pitch, climb, kick, out leftYaw, out leftPitch);
            pushYaw = pushPitch = pullYaw = pullPitch = 0.0;
            if (freed)
            {
                double spot = SpotPitch(climb), was = flew ? UpHisColumn(spot, rise - looseRaw, climb) : spot;
                leftPitch = (was - pitch) / Math.Max(man.Swing, SWING_LEAST);
                pitch += UpHisColumn(was, looseRaw, climb) - was;
            }
            NoRise();
        }

        // where the crosshair is on `m` with the aim at (yaw, pitch); beside him, or in the air: his chest. `told`: his zone and gap are
        // for this very aim.
        static Spot SpotAt(in Man m, double yaw, double pitch, double climb, double kick, bool told)
        {
            double at = pitch - climb, over = at - m.HeadPitch, beside = GMath.Wrapf(m.HeadYaw - yaw, -Math.PI, Math.PI), neck = Neck(m);
            bool on = told ? On(m.Zone, m.Dist, m.Gap) : Math.Abs(GMath.Wrapf(Column(m, at) - yaw, -Math.PI, Math.PI)) <= Width(m.Dist);
            var s = new Spot
            {
                Head = told ? on && m.Zone == "head"
                    : Math.Sqrt(over * over + beside * beside) <= Math.Atan(AimAssist.HEAD_BAND / Math.Max(m.HeadFlat, 0.3)),
            };
            if (s.Head)
            {
                s.Up = Math.Tan(over) * m.HeadFlat;
                s.Side = Math.Tan(beside) * m.HeadFlat;
            }
            else if (on && (m.Lies || at <= m.HeadLo))      // (level with the head but beside it: in the air)
            {
                if (m.Lies)
                    s.Up = Math.Tan(at - m.ChestPitch) * m.ChestFlat;
                else
                    s.F = Math.Max((at - m.ChestPitch) / neck, AimAssist.HOLD_F_MIN);
                s.Side = Math.Tan(GMath.Wrapf(Column(m, m.ChestPitch + s.F * neck) + kick - yaw, -Math.PI, Math.PI)) * m.ChestFlat;
                if (!m.Lies)
                    s.Side = GMath.Clampf(s.Side, -HOLD_SIDE, HOLD_SIDE);
            }
            return s;
        }

        // the aim's pitch for the held spot
        double SpotPitch(double climb) => climb + (hold.Head
            ? man.HeadPitch + Math.Atan(hold.Up / Math.Max(man.HeadFlat, 0.1))
            : man.ChestPitch + hold.F * Neck(man) + Math.Atan(hold.Up / Math.Max(man.ChestFlat, 0.1)));

        // how far the view must turn until the crosshair is on the held spot. While the thumb flicks up it is his column at the
        // height the crosshair has (an aiming stance holds the head off to one side: the drag goes up to it).
        void Off(double yaw, double pitch, double climb, double kick, out double offYaw, out double offPitch)
        {
            double wantYaw = Flicks ? Column(man, pitch)
                : hold.Head ? man.HeadYaw - Math.Atan(hold.Side / Math.Max(man.HeadFlat, 0.1))
                : Column(man, man.ChestPitch + hold.F * Neck(man)) - Math.Atan(hold.Side / Math.Max(man.ChestFlat, 0.1)) + kick;
            double swing = Math.Max(man.Swing, SWING_LEAST);
            offYaw = GMath.Wrapf(wantYaw - yaw, -Math.PI, Math.PI) / swing;
            offPitch = (SpotPitch(climb) - pitch) / swing;
        }

        // the thumb flicks up: nothing pulls the height back
        bool Flicks => live || (quickUp && !spent);

        // a drag up or down through the regions of his column (AimAssist.SlowedPitch): the neck, the head, the lip
        double UpHisColumn(double pitch, double by, double climb) => AimAssist.SlowedPitch(pitch, by, perScreen, strength, man.ChestPitch,
            Math.Max(climb, 0.0) + Math.Max(HoldF, 0.0) * Neck(man), man.HeadLo, man.HeadHi, man.LipHi);

        void LetGo()
        {
            man = default;
            Arrived = true;
            freed = false;
            snapLeft = pullYaw = pullPitch = 0.0;
        }

        static double Neck(in Man m) => Math.Max(m.HeadLo - m.ChestPitch, 1e-4);

        static double Column(in Man m, double pitch) => AimAssist.ColumnYaw(pitch, m.ChestPitch, m.HeadLo, m.ChestYaw, m.HeadYaw);

        /// <summary>The end of the picture: turns the aim toward the held spot (`climb` and `kick` as Decide has them).</summary>
        public void Turn(bool fire, double climb, double kick, ref double yaw, ref double pitch)
        {
            if (man.Who != null)
            {
                bool flick = Flicks;
                double swing = Math.Max(man.Swing, SWING_LEAST), wasYaw = yaw, wasPitch = pitch;
                Off(yaw, pitch, climb, kick, out double errYaw, out double errPitch);
                errYaw += man.LeadYaw / swing;
                errPitch += man.LeadPitch / swing;
                if (freed && !flick)
                    leftPitch = errPitch;           // the flick is over: back from where it took the crosshair
                // the way left at the picture's end, when its start had `left` of it and what came since came evenly: a = the rate x the time
                double snap = Math.Min(snapLeft, dt);
                double a = SNAP * snap + HOLD * (dt - snap);
                double keep = Math.Exp(-a), drift = a > 1e-9 ? (1.0 - keep) / a : 1.0;
                double most = STEP_DEG * Deg;
                double step = GMath.Clampf(errYaw - leftYaw * keep - (errYaw - leftYaw) * drift, -most, most);
                yaw += step;
                leftYaw = errYaw - step;
                pullYaw = pullYaw * keep + pushYaw * drift;
                // (a flick: only what the snap still has to do; the flick's own way stays)
                step = GMath.Clampf(flick ? leftPitch * (1.0 - keep) : errPitch - leftPitch * keep - (errPitch - leftPitch) * drift, -most, most);
                pitch += step;
                leftPitch = flick ? leftPitch - step : errPitch - step;
                pullPitch = flick ? 0.0 : pullPitch * keep + pushPitch * drift;
                freed = flick;
                snapLeft = Math.Max(snapLeft - dt, 0.0);
                double off = Math.Sqrt(leftYaw * leftYaw + leftPitch * leftPitch);
                Arrived = isOn || off * swing <= Width(man.Dist);
                if (Arrived && off < SETTLED_DEG * Deg)
                    snapLeft = 0.0;
                double tear = (ReachDeg(man.Dist) + KEEP_DEG) * zoom * Deg;
                bool swipe = !flick && Math.Sqrt(pullYaw * pullYaw + pullPitch * pullPitch) > tear;
                if (swipe)
                {
                    // (this whole picture is the thumb's already)
                    swiped = man.Who;
                    yaw = wasYaw + pushYaw * (1.0 / THUMB - 1.0);
                    pitch = wasPitch + pushPitch * (1.0 / THUMB - 1.0);
                }
                // (far from HIM: close to the camera it is further from his feet to his chest than the reach)
                if (swipe || (!flick && man.Gap > tear && off * swing > tear))
                    LetGo();
                else if (snapLeft <= 0.0)
                {
                    opening = false;                // (an opened sight has had its one snap)
                    if (!fire)
                        LetGo();
                }
            }
            pushYaw = pushPitch = 0.0;
            EndThumb();
        }

        // ------------------------------------------------------------------ the trigger, the sight, the headshot

        /// <summary>FIRE goes down: whom it holds and where is decided afresh, with a snap.</summary>
        public void Press()
        {
            LetGo();
            snapped = false;
            swiped = null;
            fireSince = double.PositiveInfinity;
        }

        /// <summary>
        /// A sight opens (not a sniper's): one snap onto somebody in reach, without FIRE; then the view is free again. Whom FIRE holds
        /// already stays held where he is.
        /// </summary>
        public void OpenSight()
        {
            if (man.Who != null)
                snapLeft = SNAP_S;
            else
                Press();
            opening = true;
        }

        /// <summary>The drag headshot is shot: firing holds the body again, just under the head.</summary>
        public void HeadshotGone()
        {
            if (!hold.Head)
                hold = new Spot { F = AimAssist.HEAD_AFTER_F };
        }

        /// <summary>
        /// How much of the recoil's climb may show over the held spot (radians): `top` is AimAssist.ClimbTop's over the chest. None on one
        /// who lies: over his chest there is nothing of him, his raised head is beside it.
        /// </summary>
        public double ClimbRoom(double top)
        {
            if (man.Lies)
                return 0.0;
            if (!HoldsHead)
                return Math.Max(top - Math.Max(HoldF, 0.0) * Neck(man), 0.0);
            double spot = Math.Atan(hold.Up / Math.Max(man.HeadFlat, 0.1));
            return Math.Max((man.HeadHi - man.HeadPitch) * HEAD_CLIMB - spot, 0.0);
        }

        /// <summary>Nobody, nothing (out, knocked, a new round).</summary>
        public void Clear()
        {
            Press();
            Array.Clear(met, 0, MANY);
            Array.Clear(metLast, 0, MANY);
            opening = slows = false;
            best = default;
            under = default;
            sum = sumUp = sumSide = before = speed = loose = looseRaw = pushYaw = pushPitch = 0.0;
            since = 99.0;
            quickUp = quickUpBefore = FlickCaught = false;
            NoRise();
        }

        // ------------------------------------------------------------------ the thumb

        /// <summary>
        /// A drag of (moveX, moveY) screen heights (y down) that would turn the view by `side` to the side it goes and `down` (radians): the
        /// aim turns by what counts of it. `screen` the turn up of a whole screen height, `share` the help's strength, for the
        /// drag regions a flick goes through; `armed` and `had` as Begin has them, `climb` as Decide.
        /// </summary>
        public void Look(double moveX, double moveY, double side, double down, double screen, double share,
            bool fire, bool armed, bool had, double climb, ref double yaw, ref double pitch)
        {
            live = armed;
            spent = had;
            perScreen = screen;
            strength = share;
            if (man.Who == null)
                Rises(yaw, pitch, climb, moveY, -down);
            // its speed: over the time since it last moved, and at first the last picture's
            double t = Math.Max(Rested ? lastS : since, 1e-4);
            sum += Math.Sqrt(moveX * moveX + moveY * moveY);
            sumUp -= moveY;
            sumSide += Math.Abs(moveX);
            double keep = Math.Exp(-t / SLOW_EASE);
            speed = (Rested ? 0.0 : before) * keep + sum / t * (1.0 - keep);
            quickUp = (sumUp / t >= AimAssist.DRAG_HEAD_SPEED && sumSide <= sumUp * 2.0) || (quickUpBefore && moveY < 0.0);
            if (man.Who == null)
            {
                double k = !fire && slows ? SlowShare(speed, assist) : 1.0;
                yaw -= side * k;
                pitch -= down * k;
                loose -= down * k;
                looseRaw -= down;
                riseQuick |= quickUp;
                return;
            }
            yaw -= side * THUMB;
            pushYaw -= side * THUMB;
            if (Flicks)
            {
                double spot = pitch + leftPitch * Math.Max(man.Swing, SWING_LEAST);       // (from where the snap takes the crosshair)
                pitch += UpHisColumn(spot, -down, climb) - spot;
                return;
            }
            pitch -= down * THUMB;
            pushPitch -= down * THUMB;
        }

        // the thumb moves by `moveY` screen heights (down: more than 0) and `up` radians with nobody held: where its way up began on somebody
        void Rises(double yaw, double pitch, double climb, double moveY, double up)
        {
            if (moveY > AimAssist.DRAG_DEAD * 0.5)
                NoRise();
            if (moveY >= 0.0)
                return;
            if (!rising)
            {
                rising = true;
                riseWho = best.Who;
                if (riseWho != null)
                    riseSpot = SpotAt(best, yaw, pitch, climb, 0.0, sum <= 0.0);
            }
            rise += up;
        }

        void NoRise()
        {
            rising = riseQuick = false;
            riseWho = null;
            rise = 0.0;
        }

        /// <summary>What a thumb of `speed` screen heights a second turns on a body, as a share of its turn beside it.</summary>
        public static double SlowShare(double speed, double assist) =>
            1.0 - SLOW * GMath.Clampf((SLOW_NONE - speed) / (SLOW_NONE - SLOW_FULL), 0.0, 1.0) * Math.Min(assist, 1.0);

        // (whole pictures make up this time: the small margin lets no rounding add one)
        bool Rested => since >= PAUSE_S - 1e-9;

        void EndThumb()
        {
            if (sum > 0.0)
            {
                before = speed;
                quickUpBefore = quickUp;
                since = 0.0;
            }
            else
            {
                quickUpBefore = false;
                if (Rested)
                {
                    before = speed = 0.0;
                    swiped = null;
                    NoRise();
                }
            }
            quickUp = false;
            sum = sumUp = sumSide = loose = looseRaw = 0.0;
            since += dt;
            if (dt > 0.0)
                lastS = dt;
        }
    }
}
