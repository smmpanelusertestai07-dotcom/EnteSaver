// How a bot looks for somebody it does not see (25 Dec, the game's own: the Godot game's bots took more than half of their
// new places round where the other really was, never stood still to look and loaded only an empty gun). What it knows is what
// it saw and heard; the sums and the times stand here, engine-free, the Unity Bot (Bot.Hunt.cs) moves and turns by them.
// Tests: Tests/Core.Rules/BotHuntTests.cs.
using System;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// What a bot knows of whom it looks for, and its looks round. One a bot; nothing of it is made anew in a fight.
    public sealed class BotHunt
    {
        /// s without seeing or hearing anybody: from then on it goes near where the other really is, so that no round runs dry.
        public const double LOST_S = 25.0;
        /// The share of its new places that lie near somebody (the Godot game's), and how far from him on each axis at most, by its
        /// difficulty (m; the Godot game's: 12, for every level).
        public const double NEAR_SHARE = 0.55;
        static readonly double[] SPREAD_M = { 18.0, 12.0, 8.0 };
        /// At a place it came to it stands this long (s) and looks to one side, then to the other, so far (degrees) ...
        public const double PLACE_MIN_S = 0.5, PLACE_MAX_S = 1.6, LOOK_MIN_DEG = 60.0, LOOK_MAX_DEG = 110.0;
        /// ... and this long where it saw or heard him last and finds nobody.
        public const double LAST_MIN_S = 0.8, LAST_MAX_S = 1.5;
        /// With a mate on his feet so near (m) it does not stand and look: it would be in his way.
        public const double GIVE_WAY_M = 2.0;
        /// The share of that time for the first side, and how fast it turns, times its level's.
        public const double FIRST_SIDE = 0.4, LOOK_TURN = 0.5;
        /// So near (m) to where it saw or heard somebody it does not sprint.
        public const double SOFTLY_M = 12.0;
        /// s without seeing him after which it loads a gun that has less than this share of its rounds.
        public const double LOAD_S = 2.0, LOAD_UNDER = 0.5;
        /// s it turns toward the place its frag shall go to; not there by then: it keeps it.
        public const double THROW_TURN_S = 0.8;

        double lookLeft, lookFor, lookFrom, lookFirst, lookThen;

        /// s of the fight since it saw or heard anybody, and since it saw him.
        public double Quiet { get; private set; }
        public double Unseen { get; private set; }

        /// Where it saw or heard somebody last in this round (Godot space; INF: nobody yet).
        public GVec3 Last { get; private set; } = GVec3.INF;

        /// It stands and looks round.
        public bool Looking => lookLeft > 0.0;

        /// A new round: it knows nothing.
        public void ResetForRound()
        {
            Quiet = Unseen = 0.0;
            Last = GVec3.INF;
            lookLeft = 0.0;
        }

        /// Its every tick in the fight.
        public void Tick(double delta)
        {
            Quiet += delta;
            Unseen += delta;
        }

        public void Saw(GVec3 at)
        {
            Unseen = 0.0;
            Heard(at);
        }

        public void Heard(GVec3 at)
        {
            Quiet = 0.0;
            Last = at;
            lookLeft = 0.0;
        }

        /// Round what its next place lies: where it saw or heard somebody last, else the side he starts from; after LOST_S where he
        /// really is.
        public GVec3 Near(GVec3 hisStart, GVec3 hisPlace) => Quiet > LOST_S ? hisPlace : Last != GVec3.INF ? Last : hisStart;

        /// How far from there at most, on each axis (m).
        public static double Spread(long difficulty) => SPREAD_M[(int)BotRules.Difficulty(difficulty)];

        /// Its next place round `near` (two draws).
        public static GVec3 Round(GVec3 near, long difficulty, Pcg32 rng)
        {
            double m = Spread(difficulty);
            float x = (float)rng.RandfRange(-m, m), z = (float)rng.RandfRange(-m, m);
            return near + new GVec3(x, 0f, z);
        }

        /// Whether a bot at `at` is so near to where it saw or heard somebody that it does not sprint.
        public bool Softly(GVec3 at) => Last != GVec3.INF && Quiet < LOST_S && at.DistanceTo(Last) < SOFTLY_M;

        /// Whether it loads now, with nobody in sight: `ammo` of `mag` rounds in the gun and `reserve` for it.
        public bool Loads(long ammo, long mag, long reserve) => Unseen > LOAD_S && reserve > 0 && ammo < mag * LOAD_UNDER;

        /// It begins to look round from `yaw` (radians) for `min` to `max` seconds: one side, then the other (four draws).
        public void LookRound(double yaw, double min, double max, Pcg32 rng)
        {
            lookLeft = lookFor = rng.RandfRange(min, max);
            double side = rng.Randf() < 0.5 ? -1.0 : 1.0;
            lookFrom = yaw;
            lookFirst = side * GMath.DegToRad(rng.RandfRange(LOOK_MIN_DEG, LOOK_MAX_DEG));
            lookThen = -side * GMath.DegToRad(rng.RandfRange(LOOK_MIN_DEG, LOOK_MAX_DEG));
        }

        /// It does not look round any more.
        public void StopLooking() => lookLeft = 0.0;

        /// A tick of a look round: which way it turns to (radians).
        public double Look(double delta)
        {
            double yaw = lookFrom + (lookFor - lookLeft < lookFor * FIRST_SIDE ? lookFirst : lookThen);
            lookLeft -= delta;
            return yaw;
        }
    }
}
