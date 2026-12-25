// How a fighter loads his gun, engine-free: five ways (a magazine before the grip or behind it, shells one by one, a bolt, a
// handgun), what each hand does at which share of the reload's seconds, whatever the table gives, and the bolt that is worked
// after each shot. The shares are the beats of the guns' own reload sounds (reload_*.wav: the magazine out at 0.29, in at
// 0.68, ...). CharacterModel.Reload.cs draws it: the gun before the chest, a hand at each spot, the magazine in the hand. Not
// from the Godot game, which had one reload clip for every gun, the gun in the hand of that clip and half in the chest
// (Tools/ported_from/body.txt).
using System;

namespace WolfArena.Core.Rules.Character
{
    /// <summary>The five ways a gun is loaded.</summary>
    public enum LoadWay { Magazine, BehindGrip, Shells, Bolt, Handgun }

    /// <summary>Where a hand is while it loads: on the gun as always; at the magazine (its lower end, or the handgun's well);
    /// at the pouch on his left hip; at the opening a shell or a clip goes in; at the part that is pulled or turned.</summary>
    public enum LoadSpot { Gun, Magazine, Belt, Port, Part }

    /// <summary>
    /// How one gun model is loaded (metres in the gun's own frame, as GunShape: x right, y up, z ahead): its magazine and its
    /// moving part by the boxes that hold them in the model, how the part moves, and where shells or clips go in.
    /// </summary>
    public sealed class GunLoad
    {
        public string Model;
        public LoadWay Way;
        /// <summary>The magazine's box in the model (Min.x >= Max.x: none that shows).</summary>
        public GVec3 MagMin, MagMax;
        /// <summary>Where the left palm has it: on its left side, or (FromBelow) under it.</summary>
        public GVec3 Hand;
        public bool FromBelow;
        /// <summary>What he has in his hand besides (the magazine's hidden part, a clip, a shell), a plain box round this
        /// point of the gun's frame when it is in; size 0: nothing more.</summary>
        public GVec3 HeldAt, HeldSize;
        /// <summary>The moving part's box (the bolt, its handle, the slide, the cylinder, the lever; none as above).</summary>
        public GVec3 PartMin, PartMax;
        /// <summary>The part opens by a turn (degrees about Axis through Pivot), then along Slide (m).</summary>
        public GVec3 Axis, Pivot, Slide;
        public float Turn;
        /// <summary>Where a hand takes the part.</summary>
        public GVec3 Knob;
        /// <summary>Where a shell or a clip goes in.</summary>
        public GVec3 Port;
        /// <summary>Shells: how many the gun holds, and the share of the time at which the last one is in.</summary>
        public int Rounds;
        public float LastIn;
        /// <summary>The bolt is worked by hand after every shot.</summary>
        public bool WorkedByHand;

        public bool HasMagazine => MagMin.x < MagMax.x;
        public bool HasPart => PartMin.x < PartMax.x;
    }

    /// <summary>A hand at a moment: on its way from one spot to the next one (off each: m; for the part: how far open).</summary>
    public struct HandMove
    {
        public LoadSpot From, To;
        public GVec3 FromOff, ToOff;
        public float Share;

        /// <summary>The hand is on the gun as always.</summary>
        public bool Home => From == LoadSpot.Gun && To == LoadSpot.Gun;
    }

    /// <summary>One reload, or the bolt after a shot, as it goes.</summary>
    public sealed class GunLoading
    {
        /// <summary>The gun goes to its loading place and back within this share of the time, but never slower than PLACE_MOST
        /// (s); a reload that is given up lets it go within DROP (s).</summary>
        public const double PLACE_SHARE = 0.13, PLACE_MOST = 0.32, DROP = 0.15;

        /// <summary>A shell takes at least this long (s): more than the time allows are not put in one by one.</summary>
        public const double SHELL_LEAST = 0.30;

        // (with rounds left: the magazine is in at this share, and the hand goes back to the gun over so much of the time from there)
        const float MAG_HOME = 0.735f, HOMEWARD = 0.07f;

        /// <summary>The bolt after a shot is done after this (s).</summary>
        public const double CYCLE = 1.16;

        struct Key
        {
            public float At;
            public LoadSpot Spot;
            public GVec3 Off;
        }

        struct Beat
        {
            public float At;
            public GunPlace Off;
        }

        struct Pull
        {
            public float At, Open;
        }

        static Key K(float at, LoadSpot spot, float x = 0f, float y = 0f, float z = 0f) => new Key { At = at, Spot = spot, Off = new GVec3(x, y, z) };

        static Beat B(float at, float x = 0f, float y = 0f, float z = 0f, float left = 0f, float down = 0f, float roll = 0f) =>
            new Beat { At = at, Off = new GunPlace(x, y, z, left, down, roll) };

        static Pull P(float at, float open) => new Pull { At = at, Open = open };

        const LoadSpot Gun = LoadSpot.Gun, Mag = LoadSpot.Magazine, Belt = LoadSpot.Belt, Port = LoadSpot.Port, Part = LoadSpot.Part;

        // ---- the left hand: the magazine out, to the belt, a new one in with a push, the handle back and let go
        static readonly Key[] MagLeft =
        {
            K(0.03f, Gun), K(0.17f, Mag), K(0.22f, Mag), K(0.30f, Mag, 0f, -0.115f, -0.015f), K(0.43f, Belt), K(0.49f, Belt),
            K(0.61f, Mag, 0f, -0.105f, -0.012f), K(0.68f, Mag, 0f, -0.012f, 0f), K(0.735f, Mag), K(0.80f, Part), K(0.845f, Part, 1f),
            K(0.88f, Part, 1f), K(0.98f, Gun),
        };
        // (a bolt gun with a magazine: the right hand has the bolt, the left one goes home)
        static readonly Key[] MagLeftOnly =
        {
            K(0.03f, Gun), K(0.17f, Mag), K(0.22f, Mag), K(0.30f, Mag, 0f, -0.115f, 0f), K(0.43f, Belt), K(0.49f, Belt),
            K(0.61f, Mag, 0f, -0.105f, 0f), K(0.68f, Mag, 0f, -0.012f, 0f), K(0.735f, Mag), K(0.84f, Gun),
        };
        static readonly Pull[] MagPart = { P(0.80f, 0f), P(0.845f, 1f), P(0.88f, 1f), P(0.895f, 0f) };
        static readonly Beat[] MagBeats =
        {
            B(0.20f), B(0.29f, 0f, -0.016f, 0f, 0f, 3.5f, -3f), B(0.40f, 0f, 0f, 0f, 0f, 0f, -5f), B(0.60f, 0f, 0f, 0f, 0f, 0f, -5f), B(0.67f),
            B(0.725f, 0f, 0.02f, 0f, 0f, -4.5f, 2f), B(0.79f), B(0.85f, 0f, 0f, -0.012f, 0f, -2f, 4f), B(0.90f, 0f, 0f, 0.008f, 0f, 1.5f, 0f), B(0.94f),
        };
        static readonly Key[] BoltAtTheEnd = { K(0.70f, Gun), K(0.78f, Part), K(0.80f, Part, 0.35f), K(0.84f, Part, 1f), K(0.87f, Part, 0.35f), K(0.915f, Part), K(0.99f, Gun) };
        static readonly Pull[] BoltAtTheEndPart = { P(0.78f, 0f), P(0.80f, 0.35f), P(0.84f, 1f), P(0.87f, 0.35f), P(0.915f, 0f) };

        // ---- a clip from above: the bolt open, the clip on the opening, the rounds down, the bolt shut
        static readonly Key[] ClipRight = { K(0.01f, Gun), K(0.075f, Part), K(0.105f, Part, 0.35f), K(0.145f, Part, 1f), K(0.76f, Part, 1f), K(0.80f, Part, 0.35f), K(0.90f, Part), K(0.98f, Gun) };
        static readonly Pull[] ClipPart = { P(0.075f, 0f), P(0.105f, 0.35f), P(0.145f, 1f), P(0.76f, 1f), P(0.80f, 0.35f), P(0.90f, 0f) };
        static readonly Key[] ClipLeft =
        {
            K(0.16f, Gun), K(0.32f, Belt), K(0.39f, Belt), K(0.52f, Port, 0f, 0.06f, 0f), K(0.56f, Port), K(0.62f, Port), K(0.70f, Port, 0f, -0.028f, 0f),
            K(0.74f, Port, -0.02f, 0.05f, 0f), K(0.87f, Gun),
        };
        static readonly Beat[] ClipBeats =
        {
            B(0.08f), B(0.105f, 0f, 0.004f, 0f, 0f, -1f, 6f), B(0.145f, 0f, 0f, -0.014f, 0f, -3f, 3f), B(0.22f), B(0.54f), B(0.57f, 0f, -0.008f, 0f, 0f, 2f, 0f), B(0.62f),
            B(0.70f, 0f, -0.016f, 0f, 0f, 3.5f, 0f), B(0.75f), B(0.795f, 0f, 0f, 0.012f, 0f, 2f, 0f), B(0.90f, 0f, 0f, 0f, 0f, 0f, -5f), B(0.95f),
        };

        // ---- a handgun: the magazine falls into the hand, a new one up the grip, the slide back
        static readonly Key[] HandLeft =
        {
            K(0.03f, Gun), K(0.17f, Mag, 0f, -0.01f, 0f), K(0.22f, Mag, 0f, -0.01f, 0f), K(0.30f, Mag, 0f, -0.10f, -0.01f), K(0.42f, Belt), K(0.48f, Belt),
            K(0.61f, Mag, 0f, -0.095f, -0.01f), K(0.68f, Mag, 0f, -0.01f, 0f), K(0.73f, Mag), K(0.80f, Part), K(0.84f, Part, 1f), K(0.865f, Part, 1f), K(0.97f, Gun),
        };
        static readonly Pull[] HandPart = { P(0.80f, 0f), P(0.84f, 1f), P(0.865f, 1f), P(0.88f, 0f) };
        static readonly Beat[] HandBeats =
        {
            B(0.20f), B(0.28f, 0f, 0.008f, 0f, 0f, -5f, 0f), B(0.38f), B(0.66f), B(0.72f, 0f, 0.02f, 0f, 0f, -5f, 0f), B(0.78f), B(0.845f, 0f, 0f, -0.01f, 0f, -2f, 0f),
            B(0.88f, 0f, 0f, 0.01f, 0f, 3f, 0f), B(0.93f),
        };
        // (a revolver: the cylinder out to the left, the empty rounds out, new ones in, shut with a flick)
        static readonly Key[] WheelLeft =
        {
            K(0.02f, Gun), K(0.07f, Part), K(0.115f, Part, 1f), K(0.20f, Part, 1f), K(0.25f, Part, 1f, -0.012f, 0f), K(0.29f, Part, 1f), K(0.41f, Belt), K(0.47f, Belt),
            K(0.59f, Port, 0f, 0f, -0.05f), K(0.625f, Port), K(0.73f, Port, 0f, 0f, 0.012f), K(0.82f, Part, 1f), K(0.89f, Part), K(0.98f, Gun),
        };
        static readonly Pull[] WheelPart = { P(0.075f, 0f), P(0.115f, 1f), P(0.835f, 1f), P(0.89f, 0f) };
        static readonly Beat[] WheelBeats =
        {
            B(0.06f), B(0.12f, 0f, 0f, 0f, 0f, 0f, 14f), B(0.23f, 0f, 0.03f, 0f, 0f, -30f, 10f), B(0.32f, 0f, 0.02f, 0f, 0f, -22f, 10f), B(0.52f, 0f, 0f, 0f, 0f, 22f, 6f),
            B(0.74f, 0f, 0f, 0f, 0f, 22f, 6f), B(0.83f, 0f, 0f, 0f, 0f, 0f, 14f), B(0.89f, 0f, 0f, 0f, 0f, 0f, -8f), B(0.95f),
        };

        // ---- shells: the hand's ways between the belt and the opening are made for the seconds and the gun (ShellKeys)
        static readonly Key[] RackRight = { K(0.78f, Gun), K(0.86f, Part), K(0.90f, Part, 1f), K(0.92f, Part, 1f), K(0.99f, Gun) };
        static readonly Pull[] RackPart = { P(0.86f, 0f), P(0.90f, 1f), P(0.915f, 1f), P(0.93f, 0f) };
        static readonly Key[] LeverRight = { K(0.015f, Gun), K(0.03f, Part), K(0.08f, Part, 1f), K(0.80f, Part, 1f), K(0.865f, Part), K(0.95f, Gun) };
        static readonly Pull[] LeverPart = { P(0.03f, 0f), P(0.08f, 1f), P(0.80f, 1f), P(0.865f, 0f) };

        // ---- the bolt after a shot (s, over CYCLE: the shot's own sound has it open at 0.65 and shut at 0.93)
        static readonly Key[] CycleRight =
        {
            K(0.24f, Gun), K(0.50f, Part), K(0.57f, Part, 0.35f), K(0.65f, Part, 1f), K(0.68f, Part, 1f), K(0.75f, Part, 0.35f), K(0.82f, Part), K(1f, Gun),
        };
        static readonly Pull[] CyclePart = { P(0.50f, 0f), P(0.57f, 0.35f), P(0.65f, 1f), P(0.68f, 1f), P(0.75f, 0.35f), P(0.82f, 0f) };

        // ---------------------------------------------------------------- the state

        GunLoad load;
        double start, seconds = 1.0, shotAt = -100.0;
        readonly Key[] shells = new Key[32];
        int shellKeys, shellsIn;

        /// <summary>A reload is on (false once its seconds are over or it was given up).</summary>
        public bool On { get; private set; }

        /// <summary>How the gun is loaded that is (or was last) loaded here; null before the first.</summary>
        public GunLoad Load => load;

        /// <summary>How far the gun is in its loading place (0 where it is held, 1 there), eased.</summary>
        public double Placed => GunWork.Smooth(placed);

        /// <summary>The shells this reload puts in, one by one (0: no shells).</summary>
        public int ShellsIn => shellsIn;

        double placed, ended;               // (ended: the share at which the last one was over or given up)
        double until = 1.0;                 // (the share at which this one is over: rounds left, and nobody pulls the bolt)
        bool homeward;                      // (it is over, and the hand is still on its way from the magazine)

        /// <summary>play_reload: `gun` loaded in `takes` s. `over`: the share of them at which it is done, under 1 with rounds left
        /// in the magazine: the new one is in, both hands go back to the gun and the bolt stays as it is.</summary>
        public void Begin(GunLoad gun, double takes, double now, double over = 1.0)
        {
            load = gun;
            seconds = Math.Max(takes, 0.2);
            until = Math.Min(Math.Max(over, 0.0), 1.0);
            start = now;
            On = gun != null;
            homeward = false;
            shotAt = -100.0;
            shellsIn = 0;
            if (On && gun.Way == LoadWay.Shells)
                ShellKeys();
        }

        /// <summary>The reload is given up (a gun change, a heal, a shot): the hands go back to the gun.</summary>
        public void Stop() => On = homeward = false;

        /// <summary>Nothing to load (a round's start, a death, another gun).</summary>
        public void Reset()
        {
            On = homeward = false;
            placed = 0.0;
            shotAt = -100.0;
        }

        /// <summary>A shot: a gun whose bolt is worked by hand gets it worked.</summary>
        public void Shot(GunLoad gun, double now)
        {
            On = false;
            if (gun == null || !gun.WorkedByHand)
                return;
            load = gun;
            shotAt = now;
        }

        /// <summary>One tick; `free`: the hands are not needed for something else (a throw keeps the gun where it has it).</summary>
        public void Step(double delta, double now, bool free)
        {
            if (On)
                ended = ShareAt(now);
            if (On && now >= start + seconds * until)
            {
                On = false;
                homeward = until < 1.0 && load.HasMagazine;
            }
            double over = Math.Min(seconds * PLACE_SHARE, PLACE_MOST);
            if (On && free && now < start + seconds * until - over)
                placed = Math.Min(placed + delta / over, 1.0);
            else
                placed = Math.Max(placed - delta / (On ? over : Math.Min(over, DROP)), 0.0);
        }

        /// <summary>How much of the reload's time is over (0..1).</summary>
        public double ShareAt(double now) => Math.Min(Math.Max((now - start) / seconds, 0.0), 1.0);

        /// <summary>The bolt is worked after a shot now.</summary>
        public bool Cycling(double now) => !On && now >= shotAt && now < shotAt + CYCLE;

        float CycleAt(double now) => (float)((now - shotAt) / CYCLE);

        // ---------------------------------------------------------------- what is where

        /// <summary>The support hand at `now`.</summary>
        public HandMove Left(double now)
        {
            float s = (float)ShareAt(now);
            if (homeward && s >= MAG_HOME + HOMEWARD)
                homeward = false;
            if (!On && !homeward)
                return default;
            if (until < 1.0 && load.HasMagazine && s >= MAG_HOME)
                return new HandMove { From = Mag, To = Gun, Share = (float)GunWork.Smooth((s - MAG_HOME) / HOMEWARD) };
            switch (load.Way)
            {
                case LoadWay.Shells: return At(shells, shellKeys, s);
                case LoadWay.Handgun: return load.HasMagazine ? At(HandLeft, HandLeft.Length, s) : At(WheelLeft, WheelLeft.Length, s);
                case LoadWay.Bolt: return load.HasMagazine ? At(MagLeftOnly, MagLeftOnly.Length, s) : At(ClipLeft, ClipLeft.Length, s);
                default: return At(MagLeft, MagLeft.Length, s);
            }
        }

        /// <summary>The firing hand at `now`.</summary>
        public HandMove Right(double now)
        {
            if (Cycling(now))
                return At(CycleRight, CycleRight.Length, CycleAt(now));
            if (!On || (until < 1.0 && load.HasMagazine))
                return default;
            float s = (float)ShareAt(now);
            switch (load.Way)
            {
                case LoadWay.Shells: return load.Turn != 0f ? At(LeverRight, LeverRight.Length, s) : At(RackRight, RackRight.Length, s);
                case LoadWay.Bolt: return load.HasMagazine ? At(BoltAtTheEnd, BoltAtTheEnd.Length, s) : At(ClipRight, ClipRight.Length, s);
                default: return default;
            }
        }

        /// <summary>How far the moving part is open at `now` (0 shut, 1 open).</summary>
        public float Open(double now)
        {
            if (Cycling(now))
                return At(CyclePart, CycleAt(now));
            if (!On || (until < 1.0 && load.HasMagazine))
                return 0f;
            float s = (float)ShareAt(now);
            switch (load.Way)
            {
                case LoadWay.Shells: return At(load.Turn != 0f ? LeverPart : RackPart, s);
                case LoadWay.Handgun: return At(load.HasMagazine ? HandPart : WheelPart, s);
                case LoadWay.Bolt: return At(load.HasMagazine ? BoltAtTheEndPart : ClipPart, s);
                default: return At(MagPart, s);
            }
        }

        /// <summary>The magazine (a clip, a shell, the rounds) is in the left hand and not in the gun.</summary>
        public bool InHand(double now)
        {
            if (!On)
                return false;
            float s = (float)ShareAt(now);
            switch (load.Way)
            {
                case LoadWay.Shells:
                    for (int i = 1; i < shellKeys; i++)
                        if (s < shells[i].At)
                            return shells[i].Spot == Port;           // (from the pouch till it is in)
                    return false;
                case LoadWay.Handgun: return load.HasMagazine ? s >= 0.22f && s < 0.73f : s >= 0.44f && s < 0.72f;
                case LoadWay.Bolt: return load.HasMagazine ? s >= 0.22f && s < 0.735f : s >= 0.355f && s < 0.78f;
                default: return s >= 0.22f && s < 0.735f;
            }
        }

        /// <summary>The gun's small moves in its loading place as the hands work at it (added to the place); given up, it goes
        /// back out of the one it was in.</summary>
        public GunPlace Moves(double now)
        {
            if (load == null || (!On && placed <= 0.0))
                return default;
            float s = (float)(On ? ShareAt(now) : ended);
            switch (load.Way)
            {
                case LoadWay.Shells:
                {
                    // (a small push forward with every shell)
                    float push = 0f;
                    for (int i = 1; i < shellKeys; i++)
                        if (shells[i].Spot == Port && shells[i].Off.z >= 0f)
                            push = Math.Max(push, 1f - Math.Abs(s - shells[i].At) / 0.035f);
                    return new GunPlace(0f, 0.008f * push, 0.010f * push, 0f, -2f * push, 0f);
                }
                case LoadWay.Handgun: return At(load.HasMagazine ? HandBeats : WheelBeats, s);
                case LoadWay.Bolt: return At(load.HasMagazine ? MagBeats : ClipBeats, s);
                default: return At(MagBeats, s);
            }
        }

        /// <summary>How far he looks down at the gun (0..1): only a little (the model's), while the hands look for their way.</summary>
        public double Looks(double now)
        {
            if (!On)
                return 0.0;
            double s = ShareAt(now);
            return GunWork.Smooth(s / 0.15) * GunWork.Smooth((until - 0.08 - s) / 0.16);
        }

        // the shells' ways: in time for the last one at LastIn, as many as the gun holds and the seconds allow
        void ShellKeys()
        {
            const float first = 0.106f;
            int n = Math.Max(1, Math.Min(load.Rounds, (int)((load.LastIn - first) * seconds / SHELL_LEAST) + 1));
            n = Math.Min(n, (shells.Length - 3) / 3);
            float gap = n > 1 ? Math.Min((load.LastIn - first) / (n - 1), Math.Max(0.215f, (float)(SHELL_LEAST / seconds))) : 0f;
            shellsIn = n;
            shellKeys = 0;
            float at = load.LastIn - gap * (n - 1);
            shells[shellKeys++] = K(Math.Max(at - 0.32f, 0.005f), Gun);
            for (int i = 0; i < n; i++, at += gap)
            {
                float fetch = i > 0 ? at - gap * 0.565f : at - Math.Min(0.14f, at * 0.57f);      // (as fast there as back)
                shells[shellKeys++] = K(fetch, Belt);
                shells[shellKeys++] = K(at - Math.Min(i > 0 ? gap * 0.16f : at * 0.1f, 0.03f), Port, 0f, -0.012f, -0.045f);
                shells[shellKeys++] = K(at, Port);
            }
            shells[shellKeys++] = K(Math.Min(load.LastIn + 0.11f, 0.97f), Gun);
        }

        static HandMove At(Key[] keys, int count, float s)
        {
            var m = new HandMove();
            if (count == 0 || s <= keys[0].At)
            {
                if (count > 0)
                    m = new HandMove { From = keys[0].Spot, To = keys[0].Spot, FromOff = keys[0].Off, ToOff = keys[0].Off };
                return m;
            }
            for (int i = 1; i < count; i++)
            {
                if (s >= keys[i].At)
                    continue;
                float u = (s - keys[i - 1].At) / (keys[i].At - keys[i - 1].At);
                m.From = keys[i - 1].Spot;
                m.To = keys[i].Spot;
                m.FromOff = keys[i - 1].Off;
                m.ToOff = keys[i].Off;
                m.Share = (float)GunWork.Smooth(u);
                return m;
            }
            Key last = keys[count - 1];
            return new HandMove { From = last.Spot, To = last.Spot, FromOff = last.Off, ToOff = last.Off };
        }

        static float At(Pull[] keys, float s)
        {
            if (s <= keys[0].At)
                return keys[0].Open;
            for (int i = 1; i < keys.Length; i++)
                if (s < keys[i].At)
                    return keys[i - 1].Open + (keys[i].Open - keys[i - 1].Open) * (float)GunWork.Smooth((s - keys[i - 1].At) / (keys[i].At - keys[i - 1].At));
            return keys[keys.Length - 1].Open;
        }

        static GunPlace At(Beat[] keys, float s)
        {
            if (s <= keys[0].At)
                return keys[0].Off;
            for (int i = 1; i < keys.Length; i++)
                if (s < keys[i].At)
                    return GunPlace.Lerp(keys[i - 1].Off, keys[i].Off, (float)GunWork.Smooth((s - keys[i - 1].At) / (keys[i].At - keys[i - 1].At)));
            return keys[keys.Length - 1].Off;
        }
    }
}
