// The qa lane (STEP 3): tests/thumb.gd (pin 0f78631), the thumb model the measuring tools share (tests/aim_lab.gd,
// tests/match_lab.gd): presses of FIRE and drags as players make them, played into the player's input API one physics
// tick at a time (set_firing, add_look, look_begin / look_end: what the HUD calls on a phone; a drag on FIRE goes to
// add_look(rel, true), one on the free screen to add_look(rel, false)).
//
// A press is a plan (Make): when FIRE is down, the strokes (on FIRE or on the look area) and whether the thumb pulls
// down against the climb. The families (FAMILIES):
//   tap        FIRE down for 2-5 ticks (60 a second), no drag
//   burst      FIRE held 0.2-0.6 s, no drag
//   spray      FIRE held 1.2-2.5 s, no drag
//   flick      a quick upward drag on FIRE with the press, sized for the middle of the head (the assist's drag regions,
//              or the plain look with the assist off: HeadDrag) x N(1, 0.3), in 3-9 ticks, then FIRE held a moment (a
//              single-shot gun lets go)
//   drag_fire  an upward drag on the look area (4-45 % of the screen height), then FIRE (mostly 50-250 ms after it,
//              sometimes while it ends: a second finger)
//   fire_drag  FIRE held, then an upward drag on it 0.13-0.8 s later (4-45 %), FIRE held on
//   through    FIRE held through an upward drag that starts with the press (4-45 %)
//   sloppy     FIRE held through a careless drag: 5-40 % of the screen, up to 35 degrees off straight up, 0-0.4 s
//              after the press, sometimes in two or three jerks or with a little way back down at its end
// and for a timed kill (KILL_FAMILIES): hold (FIRE held, no drag) and drag (a sloppy drag, then FIRE held), KILL_S long
// at most. A single-shot gun lets go soon after a drag; a held FIRE fires again as soon as the gun can (as the game
// does). A sniper rifle with the default "hold fire to scope" (Scoped) holds FIRE while the scope comes in, drags then
// and lets go for its one shot; its kills press again and again.
// Every drag eases in and out as thumbs do (minimum jerk) with a slight bow, and lands on a PHONE_PX high screen's
// whole pixels. While FIRE is held the thumb trembles a little, follows the target's chest sideways after a human's
// 0.12-0.2 s (what it saw then: the camera as drawn, its kick included), and in half the presses with no drag pulls
// down against the climb.
//
// The numbers are Godot's to the bit (Pcg32 is RandomNumberGenerator; Vector2 math in float32 as Godot's, the
// GDScript's own in doubles), so a seed makes the plans Godot makes (Goldens/Tour/thumb.json, ThumbGoldenTests). What
// the thumb reads from and tells the player and its target is abstract: Thumb.cs plays it into the Unity Player, the
// tests' FakeThumb into a record. Engine-free: Unity compiles it into WolfArena.Tour.Tests, dotnet into
// Dotnet/WolfArena.Tour.Tests.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public abstract class ThumbCore
    {
        public static readonly ReadOnlyCollection<string> FAMILIES = Array.AsReadOnly(new[]
            { "tap", "burst", "spray", "flick", "drag_fire", "fire_drag", "through", "sloppy" });

        public static readonly ReadOnlyCollection<string> KILL_FAMILIES = Array.AsReadOnly(new[] { "hold", "drag" });

        public const double KILL_S = 8.0;

        /// <summary>
        /// Fixed gestures, the same touches a phone's input tool sends (to set the lab beside a recorded play on a phone):
        /// [up, right (screen heights), seconds]; FIRE held from the touch to the lift, the finger moving at an even speed
        /// all the way (no ease, no tremor, no tracking). g1 a tap, g4 a hold. In GESTURES' order (Godot's keys()).
        /// </summary>
        public static readonly ReadOnlyCollection<string> GESTURES = Array.AsReadOnly(new[]
            { "g1", "g2", "g3", "g4", "g5", "g6a", "g6b", "g6c", "g6d", "g6e" });

        static readonly double[][] GESTURE_VALUES =
        {
            new[] { 0.0, 0.0, 0.017 }, new[] { 0.05, 0.0, 0.15 }, new[] { 0.2, 0.0, 0.15 }, new[] { 0.0, 0.0, 1.5 },
            new[] { 0.1, 0.0, 1.5 }, new[] { 0.1, 0.019, 0.12 }, new[] { 0.3, -0.031, 0.3 }, new[] { 0.05, 0.008, 0.08 },
            new[] { 0.4, 0.04, 0.25 }, new[] { 0.25, -0.012, 0.5 },
        };

        /// <summary>GESTURES[name]: [up, right, seconds]; null when there is no such gesture.</summary>
        public static double[] Gesture(string name)
        {
            int i = GESTURES.IndexOf(name);
            return i < 0 ? null : (double[])GESTURE_VALUES[i].Clone();
        }

        /// <summary>A phone screen's height in pixels: a finger's movement lands on its whole pixels.</summary>
        public const double PHONE_PX = 1080.0;

        /// <summary>player.gd ASSIST's neck_drag and head_drag (screen heights of drag: from the chest up to the head band,
        /// and the head band's own).</summary>
        public const double ASSIST_NECK_DRAG = 0.075;
        public const double ASSIST_HEAD_DRAG = 0.18;

        /// <summary>player.gd LOOK.pitch: the pitch turns at this share of the yaw's rate.</summary>
        public const double LOOK_PITCH = 0.72;

        /// <summary>How many of the chest's last sightings the thumb keeps.</summary>
        public const int SEEN_KEEP = 16;

        public readonly Pcg32 Rng;
        public readonly double Vh;
        public ThumbPress Plan = new ThumbPress();
        public long Tick;
        public bool FireHeld;
        public bool AreaHeld;
        /// <summary>A deliberate stroke has moved this press (no pull-down after it).</summary>
        public bool Dragged;

        // The fingers' exact places (canvas px) and where they last landed on the grid.
        GVec2 firePos = GVec2.ZERO;
        GVec2 fireGrid = GVec2.ZERO;
        GVec2 areaPos = GVec2.ZERO;
        GVec2 areaGrid = GVec2.ZERO;
        readonly List<GVec2> seen = new List<GVec2>(SEEN_KEEP + 1);   // the chest as the player saw it, the last ticks
        readonly double grid;                                         // the phone's pixels a canvas pixel
        long delay = 9;
        double gain = 0.12;
        double tremor = 0.3;                                          // canvas px

        /// <summary>Thumb.new(player, numbers): `vh` is the player's view's height (canvas px).</summary>
        protected ThumbCore(Pcg32 numbers, double vh)
        {
            Rng = numbers;
            Vh = vh;
            grid = PHONE_PX / Math.Max(vh, 1.0);
        }

        // ------------------------------------------------------------------ the player, the gun, the target

        /// <summary>p.set_firing(on).</summary>
        protected abstract void SetFiring(bool on);

        /// <summary>p.add_look(rel, fromFire): `rel` canvas px (y down) on a view Vh high.</summary>
        protected abstract void AddLook(GVec2 rel, bool fromFire);

        /// <summary>p.look_begin().</summary>
        protected abstract void LookBegin();

        /// <summary>p.look_end().</summary>
        protected abstract void LookEnd();

        /// <summary>p.look_deg_per_px(): degrees of yaw one canvas pixel of drag turns at the full rate.</summary>
        protected abstract double LookDegPerPx();

        /// <summary>Game.settings.sens_fire (Fire Button Drag, percent).</summary>
        protected abstract double SensFire();

        /// <summary>Player.look_travel(d): LOOK.curve summed from 0 to d (screen heights).</summary>
        protected abstract double LookTravel(double d);

        /// <summary>
        /// The game's own look (LookTurn): each axis turns by the finger's place on it alone, by AxisTravel(up or down, d)
        /// screen heights at the full rate; the first DragStart of a drag up turns nothing. Godot's: the curve above, by the
        /// finger's distance.
        /// </summary>
        protected virtual bool AxesAlone => false;

        protected virtual double AxisTravel(bool upDown, double d) => 0.0;

        protected virtual double DragStart => 0.0;

        /// <summary>p.scope_type(): the gun's scope ("sniper", "reddot", "none" ...).</summary>
        protected abstract string ScopeType();

        /// <summary>Game.settings.hold_fire_scope.</summary>
        protected abstract bool HoldFireScope();

        /// <summary>p.weapon().def.auto.</summary>
        protected abstract bool GunAuto();

        /// <summary>p.weapon().def.interval (s between shots).</summary>
        protected abstract double GunInterval();

        /// <summary>p._assist_active().</summary>
        protected abstract bool AssistActive();

        /// <summary>p._assist_strength().</summary>
        protected abstract double AssistStrength();

        /// <summary>p._aim_angles_for(point) of the target's chest (head: false) or head: (yaw, pitch), radians.</summary>
        protected abstract GVec2 AimAnglesFor(bool head);

        /// <summary>target == null or not is_instance_valid(target).</summary>
        protected abstract bool TargetGone();

        /// <summary>The camera's global transform (Godot space: its origin and its basis's x, y and z) and the target's
        /// chest position, as the view is drawn (its kick included).</summary>
        protected abstract void View(out GVec3 origin, out GVec3 basisX, out GVec3 basisY, out GVec3 basisZ);

        /// <summary>target.chest_position() (Godot space).</summary>
        protected abstract GVec3 TargetChest();

        // ------------------------------------------------------------------ the plan

        /// <summary>Whether FIRE scopes in and the shot leaves when it is let go (a sniper rifle with the default "hold
        /// fire to scope"): each press is one shot then, through the scope.</summary>
        public bool Scoped() => ScopeType() == "sniper" && HoldFireScope();

        /// <summary>Degrees of yaw one canvas pixel of drag on FIRE turns at the full rate (Fire Button Drag included).</summary>
        public double DegPerPx() => LookDegPerPx() * Math.Max(SensFire(), 1.0) / 100.0;

        /// <summary>
        /// How far up (screen heights) a drag on FIRE goes from the chest to the middle of the head: with the assist, the
        /// drag regions' shares (ASSIST neck_drag + half of head_drag, x the gun's assist); without it, the look's
        /// response (LOOK: its curve, the pitch rate, FIRE's drag).
        /// </summary>
        public double HeadDrag()
        {
            if (AssistActive())
            {
                double k = GMath.Clampf(AssistStrength(), 0.0, 1.0);
                return (ASSIST_NECK_DRAG + 0.5 * ASSIST_HEAD_DRAG) * k + DragStart;
            }
            GVec2 chest = AimAnglesFor(false);
            GVec2 head = AimAnglesFor(true);
            double want = GMath.RadToDeg((double)head.y - chest.y);
            double per = DegPerPx() * (AxesAlone ? 1.0 : LOOK_PITCH) * Vh;      // degrees a screen height at the full rate
            double lo = 0.0;
            double hi = 1.0;
            for (int i = 0; i < 30; i++)
            {
                double mid = (lo + hi) * 0.5;
                if ((AxesAlone ? AxisTravel(true, mid) : LookTravel(mid)) * per < want)
                    lo = mid;
                else
                    hi = mid;
            }
            return (lo + hi) * 0.5;
        }

        /// <summary>Minimum jerk: how far along a smooth movement (0..1) is at u (0..1) of its time.</summary>
        public static double Mj(double u)
        {
            double x = GMath.Clampf(u, 0.0, 1.0);
            return x * x * x * (10.0 + x * (6.0 * x - 15.0));
        }

        /// <summary>A stroke's per-tick movement (screen heights, +y up): `size` long, `slant` radians off straight up (+
        /// to the right), over `ticks` ticks, with a slight bow.</summary>
        public List<GVec2> Stroke(double size, double slant, long ticks)
        {
            var output = new List<GVec2>((int)Math.Max(ticks, 0));
            var dir = new GVec2((float)Math.Sin(slant), (float)Math.Cos(slant));
            GVec2 bow = new GVec2(dir.y, -dir.x) * (float)size * (float)Rng.RandfRange(-0.06, 0.06);
            GVec2 prev = GVec2.ZERO;
            for (long i = 0; i < ticks; i++)
            {
                double u = (double)(i + 1) / ticks;
                GVec2 pos = dir * (float)size * (float)Mj(u) + bow * (float)Math.Sin(Math.PI * u);
                output.Add(pos - prev);
                prev = pos;
            }
            return output;
        }

        /// <summary>A careless drag: one stroke, or two or three jerks with short stops between, sometimes a little way
        /// back down at the end.</summary>
        public List<GVec2> SloppyStroke(double size, double slant, long ticks)
        {
            var output = new List<GVec2>();
            long parts = Rng.Randf() < 0.7 ? 1 : Rng.RandiRange(2, 3);
            double left = size;
            for (long k = 0; k < parts; k++)
            {
                double part = k == parts - 1 ? left : left * Rng.RandfRange(0.3, 0.6);
                left -= part;
                double partSlant = slant + Rng.RandfRange(-0.15, 0.15);
                output.AddRange(Stroke(part, partSlant, Math.Max(3, IntDiv(ticks, parts))));
                if (k < parts - 1)
                {
                    long stops = Rng.RandiRange(3, 9);
                    for (long i = 0; i < stops; i++)
                        output.Add(GVec2.ZERO);
                }
            }
            if (Rng.Randf() < 0.25)
            {
                double back = size * Rng.RandfRange(0.1, 0.3);
                long backTicks = Rng.RandiRange(4, 8);
                output.AddRange(Stroke(back, Math.PI + slant, backTicks));
            }
            return output;
        }

        /// <summary>
        /// One press of `family` (FAMILIES or KILL_FAMILIES) with the gun in hand, as a plan of ticks: "fires" ([down, up)
        /// pairs), "strokes" ([start, on FIRE (else the look area), the per-tick moves]; a flick's moves are made when it
        /// starts, [start, true, [], size factor, ticks]), "comp" (the pull against the climb, 0 none), "size" (screen
        /// heights the drag goes up; a flick's once it starts; 0 no drag), "len".
        /// </summary>
        public ThumbPress Make(string family)
        {
            bool single = !GunAuto();
            var press = new ThumbPress { Family = family };
            bool scope = Scoped();
            long holdAfter = single ? Rng.RandiRange(2, 6) : Rng.RandiRange(12, 48);
            long down = 0;
            long up = 0;
            switch (family)
            {
                case "tap":
                    up = Rng.RandiRange(2, 5);
                    break;
                case "burst":
                    up = Rng.RandiRange(12, 36);
                    press.Comp = Rng.Randf() < 0.5 ? 0.0 : Rng.RandfRange(0.3, 0.9);
                    break;
                case "spray":
                case "hold":
                    up = Rng.RandiRange(72, 150);
                    press.Comp = Rng.Randf() < 0.5 ? 0.0 : Rng.RandfRange(0.3, 0.9);
                    break;
                case "flick":
                {
                    long t0 = Rng.RandiRange(0, 2);
                    long ticks = Rng.RandiRange(3, 9);
                    double factor = GMath.Clampf(1.0 + Rng.Randfn(0.0, 0.3), 0.3, 2.2);
                    press.Strokes.Add(new ThumbStroke { Start = t0, OnFire = true, Flick = true, Factor = factor, Ticks = ticks });
                    up = t0 + ticks + holdAfter;
                    break;
                }
                case "drag_fire":
                {
                    press.Size = Rng.RandfRange(0.04, 0.45);
                    List<GVec2> s = StrokeOf(press.Size, 0.2, 5, 27);
                    press.Strokes.Add(new ThumbStroke { Start = 0, OnFire = false, Moves = s });
                    if (Rng.Randf() < 0.8)
                        down = s.Count + Rng.RandiRange(3, 15);
                    else
                        down = s.Count - Rng.RandiRange(0, IntDiv(s.Count * 3L, 10));
                    up = down + (single ? Rng.RandiRange(2, 6) : Rng.RandiRange(9, 48));
                    break;
                }
                case "fire_drag":
                {
                    press.Size = Rng.RandfRange(0.04, 0.45);
                    List<GVec2> s = StrokeOf(press.Size, 0.2, 5, 27);
                    long t0 = Rng.RandiRange(8, 48);
                    press.Strokes.Add(new ThumbStroke { Start = t0, OnFire = true, Moves = s });
                    up = t0 + s.Count + holdAfter;
                    break;
                }
                case "through":
                {
                    press.Size = Rng.RandfRange(0.04, 0.45);
                    List<GVec2> s = StrokeOf(press.Size, 0.2, 6, 30);
                    long t0 = Rng.RandiRange(0, 3);
                    press.Strokes.Add(new ThumbStroke { Start = t0, OnFire = true, Moves = s });
                    up = t0 + s.Count + holdAfter;
                    break;
                }
                case "sloppy":
                case "drag":
                {
                    press.Size = Rng.RandfRange(0.05, 0.4);
                    double slant = Rng.RandfRange(-0.61, 0.61);
                    long ticks = Rng.RandiRange(4, 27);
                    List<GVec2> s = SloppyStroke(press.Size, slant, ticks);
                    long t0 = family == "sloppy" ? Rng.RandiRange(0, 24) : Rng.RandiRange(0, 12);
                    press.Strokes.Add(new ThumbStroke { Start = t0, OnFire = true, Moves = s });
                    up = t0 + s.Count + holdAfter;
                    break;
                }
            }
            if (scope)
            {
                // The scope comes in first (about 0.3 s), then the thumb drags, then lets go: one shot.
                long settle = Rng.RandiRange(16, 24);
                long last = down + settle;
                foreach (ThumbStroke st in press.Strokes)
                {
                    if (st.OnFire)
                    {
                        st.Start = Math.Max(st.Start, down + settle);
                        last = Math.Max(last, st.Start + st.Length);
                    }
                }
                up = family == "tap" || family == "hold" ? down + settle : Math.Max(up, last + Rng.RandiRange(2, 6));
            }
            if (KILL_FAMILIES.Contains(family))
            {
                long end = GMath.Roundi(KILL_S * 60.0);
                press.Fires.Add(new[] { down, scope ? up : end });
                long t = up;
                while (scope && t < end)
                {
                    long next = t + GMath.Roundi(GunInterval() * 60.0) + Rng.RandiRange(6, 15);
                    long hold = Rng.RandiRange(16, 24);
                    press.Fires.Add(new[] { next, next + hold });
                    t = next + hold;
                }
                press.Len = end + 1;
                return press;
            }
            press.Fires.Add(new[] { down, up });
            press.Len = up + 1;
            return press;
        }

        /// <summary>stroke(size, rng.randfn(0.0, deviation), rng.randi_range(minTicks, maxTicks)): the arguments drawn in
        /// GDScript's order (left to right), then the stroke's own bow.</summary>
        List<GVec2> StrokeOf(double size, double deviation, long minTicks, long maxTicks)
        {
            double slant = Rng.Randfn(0.0, deviation);
            long ticks = Rng.RandiRange(minTicks, maxTicks);
            return Stroke(size, slant, ticks);
        }

        /// <summary>thumb.gesture(name): one of GESTURES as a plan (Make's form; "plain": played exactly).</summary>
        public static ThumbPress GesturePress(string gestureName)
        {
            double[] g = Gesture(gestureName) ?? throw new ArgumentException("no gesture " + gestureName);
            long ticks = Math.Max(GMath.Roundi(g[2] * 60.0), 1);
            var press = new ThumbPress { Family = gestureName, Comp = 0.0, Size = g[0], Len = ticks + 1, Plain = true };
            press.Fires.Add(new[] { 0L, ticks });
            if (g[0] != 0.0 || g[1] != 0.0)
            {
                var moves = new List<GVec2>((int)ticks);
                for (long i = 0; i < ticks; i++)
                    moves.Add(new GVec2((float)g[1], (float)g[0]) / (float)ticks);
                press.Strokes.Add(new ThumbStroke { Start = 0, OnFire = true, Moves = moves });
            }
            return press;
        }

        // ------------------------------------------------------------------ playing a press

        /// <summary>Starts playing `press` (Make) at the target.</summary>
        public void Start(ThumbPress press)
        {
            Plan = press;
            Tick = 0;
            FireHeld = false;
            AreaHeld = false;
            Dragged = false;
            seen.Clear();
            delay = Rng.RandiRange(7, 12);
            gain = Rng.RandfRange(0.08, 0.18);
            tremor = Rng.RandfRange(0.15, 0.45) * Vh / 720.0;      // (0.2-0.7 of a phone's pixels)
        }

        /// <summary>Forgets what the thumb saw (a new look at the target begins).</summary>
        public void Reset() => seen.Clear();

        /// <summary>
        /// Plays this tick of the press (call it before the physics tick: the player reads the input in its tick). False
        /// once the press is over (FIRE let go, the look area's finger up).
        /// </summary>
        public bool Step()
        {
            if (Tick >= Plan.Len || TargetGone())
            {
                Stop();
                return false;
            }
            Remember(ChestSeen());
            bool want = false;
            foreach (long[] f in Plan.Fires)
                want = want || (Tick >= f[0] && Tick < f[1]);
            if (want && !FireHeld)
            {
                SetFiring(true);
                FireHeld = true;
                firePos = GVec2.ZERO;
                fireGrid = GVec2.ZERO;
            }
            else if (FireHeld && !want)
            {
                SetFiring(false);
                FireHeld = false;
            }
            GVec2 onFire = GVec2.ZERO;
            GVec2 onArea = GVec2.ZERO;
            foreach (ThumbStroke st in Plan.Strokes)
            {
                long s0 = st.Start;
                if (Tick == s0 && st.Flick && st.Moves.Count == 0)
                {
                    // a flick: sized now (a scope that came in turns slower), for the middle of the head
                    Plan.Size = HeadDrag() * st.Factor;
                    double slant = Rng.Randfn(0.0, 0.17);
                    st.Moves = Stroke(Plan.Size, slant, st.Ticks);
                }
                List<GVec2> moves = st.Moves;
                if (Tick < s0 || Tick >= s0 + moves.Count)
                {
                    if (!st.OnFire && Tick == s0 + moves.Count && AreaHeld)
                    {
                        LookEnd();
                        AreaHeld = false;
                    }
                    continue;
                }
                GVec2 mv = moves[(int)(Tick - s0)];
                Dragged = true;
                if (st.OnFire)
                    onFire += new GVec2(mv.x, -mv.y) * (float)Vh;
                else
                {
                    if (!AreaHeld)
                    {
                        LookBegin();
                        AreaHeld = true;
                        areaPos = GVec2.ZERO;
                        areaGrid = GVec2.ZERO;
                    }
                    onArea += new GVec2(mv.x, -mv.y) * (float)Vh;
                }
            }
            if (FireHeld && Plan.Plain)
            {
                if (onFire != GVec2.ZERO)
                    AddLook(onFire, true);
            }
            else if (FireHeld)
            {
                GVec2 saw = seen[(int)Math.Max(seen.Count - 1 - delay, 0)];
                double dpp = DegPerPx();
                if (Math.Abs(saw.x) > 0.25)
                    onFire.x = (float)(onFire.x + saw.x * gain / dpp);
                double comp = Plan.Comp;
                if (comp > 0.0 && !Dragged && Math.Abs(saw.y) > 0.3)
                    onFire.y = (float)(onFire.y - saw.y * comp * 0.12 / (dpp * LOOK_PITCH));
                double tx = Rng.Randfn(0.0, tremor);
                double ty = Rng.Randfn(0.0, tremor);
                onFire += new GVec2((float)tx, (float)ty);
                firePos += onFire;
                GVec2 g = (firePos * (float)grid).Round() / (float)grid;
                if (g != fireGrid)
                {
                    AddLook(g - fireGrid, true);
                    fireGrid = g;
                }
            }
            if (AreaHeld && onArea != GVec2.ZERO)
            {
                areaPos += onArea;
                GVec2 ga = (areaPos * (float)grid).Round() / (float)grid;
                if (ga != areaGrid)
                {
                    AddLook(ga - areaGrid, false);
                    areaGrid = ga;
                }
            }
            Tick += 1;
            return true;
        }

        /// <summary>Lets go: FIRE up (as a player's thumb, so a waiting first shot still leaves), the look area's finger
        /// up.</summary>
        public void Stop()
        {
            if (FireHeld)
            {
                SetFiring(false);
                FireHeld = false;
            }
            if (AreaHeld)
            {
                LookEnd();
                AreaHeld = false;
            }
        }

        /// <summary>The target's chest as the player sees it: degrees right of and over the crosshair (the camera as
        /// drawn, its kick included).</summary>
        public GVec2 ChestSeen()
        {
            View(out GVec3 origin, out GVec3 bx, out GVec3 by, out GVec3 bz);
            GVec3 d = TargetChest() - origin;
            double z = Math.Max(d.Dot(-bz), 0.01);
            return new GVec2((float)GMath.RadToDeg(Math.Atan2(d.Dot(bx), z)), (float)GMath.RadToDeg(Math.Atan2(d.Dot(by), z)));
        }

        void Remember(GVec2 sight)
        {
            seen.Add(sight);
            if (seen.Count > SEEN_KEEP)
                seen.RemoveAt(0);
        }

        /// <summary>
        /// The look area's finger turns the view toward `point` (Godot space) as a player's thumb does (a free stroke:
        /// look_begin when it goes down), at most `maxRate` screen heights a tick, after what it saw `lag` ticks ago;
        /// returns how far off the point still is (degrees). Lift it with Stop().
        /// </summary>
        public double TurnTo(GVec3 point, double maxRate = 0.03, long lag = 6)
        {
            View(out GVec3 origin, out GVec3 bx, out GVec3 by, out GVec3 bz);
            GVec3 d = point - origin;
            double z = d.Dot(-bz);
            var now = new GVec2((float)GMath.RadToDeg(Math.Atan2(d.Dot(bx), Math.Max(z, 0.01))),
                (float)GMath.RadToDeg(Math.Atan2(d.Dot(by), Math.Max(z, 0.01))));
            if (z <= 0.01)
                now = new GVec2(d.Dot(bx) >= 0f ? 180f : -180f, 0f);
            Remember(now);
            GVec2 saw = seen[(int)Math.Max(seen.Count - 1 - lag, 0)];
            if (!AreaHeld)
            {
                LookBegin();
                AreaHeld = true;
                areaPos = GVec2.ZERO;
                areaGrid = GVec2.ZERO;
            }
            double dpp = DegPerPx();
            // The view turns 0.1 of what the eye saw a tick (with a 5-8 tick delay that overshoots by a tenth to a third
            // and settles in about 10 ticks): the finger moves that much over the look's rate where the stroke is now
            // (LOOK.curve: slow for its first part; with each axis alone to where that much is turned).
            GVec2 move;
            if (AxesAlone)
                move = new GVec2(AxisMove(false, areaPos.x, saw.x * 0.1 / dpp), AxisMove(true, areaPos.y, -saw.y * 0.1 / dpp));
            else
            {
                GVec2 want = new GVec2((float)(saw.x / dpp), (float)(-saw.y / (dpp * LOOK_PITCH))) * 0.1f;
                double d0 = areaPos.Length() / Math.Max(Vh, 1.0);
                move = want;
                for (int i = 0; i < 2; i++)
                {
                    double d1 = (areaPos + move).Length() / Math.Max(Vh, 1.0);
                    double r = Math.Abs(d1 - d0) > 1e-4
                        ? (LookTravel(d1) - LookTravel(d0)) / (d1 - d0)
                        : (LookTravel(d0 + 0.001) - LookTravel(d0)) / 0.001;
                    move = want / (float)Math.Max(r, 0.1);
                }
            }
            move = move.LimitLength((float)(maxRate * Vh));
            double shake = 0.3 * Vh / 720.0;
            double sx = Rng.Randfn(0.0, shake);
            double sy = Rng.Randfn(0.0, shake);
            areaPos += move + new GVec2((float)sx, (float)sy);
            GVec2 ga = (areaPos * (float)grid).Round() / (float)grid;
            if (ga != areaGrid)
            {
                AddLook(ga - areaGrid, false);
                areaGrid = ga;
            }
            return now.Length();
        }

        // AxesAlone: how far (canvas px) the finger at `from` goes on its axis to turn the view by `turn` (canvas px at the full
        // rate) more: to where the axis' travel is that much more.
        float AxisMove(bool upDown, double from, double turn)
        {
            if (Math.Abs(turn) < 1e-6)
                return 0f;
            double vh = Math.Max(Vh, 1.0), want = AxisTravel(upDown, from / vh) + turn / vh, lo = -2.0, hi = 2.0;
            for (int i = 0; i < 40; i++)
            {
                double mid = (lo + hi) * 0.5;
                if (AxisTravel(upDown, mid) < want)
                    lo = mid;
                else
                    hi = mid;
            }
            return (float)(hi * vh - from);
        }

        /// <summary>GDScript's int / int: truncated toward zero.</summary>
        static long IntDiv(long a, long b) => a / b;
    }
}
