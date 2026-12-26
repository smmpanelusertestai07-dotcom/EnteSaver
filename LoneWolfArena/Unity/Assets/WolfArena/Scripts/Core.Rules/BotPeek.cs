// How a bot fights from behind a cover (25 Dec, the game's own: Tools/ported_from/brain.txt; the Godot game's bots go left and right in
// the open until somebody falls): when it goes there, how long it stays, how often it looks out and for how long. Engine-free: the hall
// and its own legs are Bot.Peek.cs's.
using System;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// One bot's.
    public sealed class BotPeek
    {
        /// It fights in the open; goes to the cover; waits behind it; steps out; shoots; goes back behind it.
        public enum P { NONE, IN, BEHIND, OUT, FIRE, BACK }

        /// Only from somebody farther than this (m) it goes behind a cover, to one so near (m) that is so far from him at least; once he
        /// is nearer than CLOSE_M it fights in the open.
        public const double FAR_M = 8.0, COVER_M = 6.0, HIS_M = 6.0, CLOSE_M = 6.0;
        /// How often it goes when it could: EASY, NORMAL, HARD. (The first bot of a new player never does.)
        public static readonly double[] CHANCE = { 0.25, 0.5, 0.8 };
        /// An empty gun sends it there, and two hits in so many seconds; it asks the hall for a cover so often at most (s), and so long
        /// (s) after it was behind one at the soonest.
        public const double HITS_S = 1.0, ASK_S = 0.7, REST_S = 3.0;
        /// How long it waits behind it (s), longer while it loads.
        public const double WAIT_MIN_S = 0.6, WAIT_MAX_S = 1.4;
        /// How far it steps out (m); farther where that shows it nothing of him.
        public const double OUT_M = 1.2, OUT_FAR_M = 2.0;
        /// It looks out so often at one place, for one or two bursts each time, and is done with the place after ALL_S (s).
        public const int LOOKS = 3, BURSTS = 2;
        public const double ALL_S = 9.0;
        /// The longest its way to the cover takes, each step out or back, and each look out (s).
        public const double IN_S = 2.0, STEP_S = 0.9, FIRE_S = 2.5;
        /// So long it looks for one who is not there any more, and so long it is seen behind the cover until it takes it for none (s).
        public const double GONE_S = 1.0, SEEN_S = 0.4;

        /// What it does now, and whether it has a cover at all.
        public P Phase { get; private set; }
        public bool On => Phase != P.NONE;

        /// It is behind its cover and he does not see it there.
        public bool Hidden => Phase == P.BEHIND && seen <= 0.0;

        /// The place behind the cover, and the one it looks out from (INF: it has to find one: Bot.Peek.cs).
        public GVec3 Cover { get; private set; } = GVec3.INF;
        public GVec3 Out { get; set; } = GVec3.INF;

        /// How often it has looked out here.
        public int Looked { get; private set; }

        double ask;                     // s until it may ask for a cover again
        double all, left;               // s behind this one, and left for what it does now
        double seen, gone;              // s he sees it behind the cover, and s it sees nobody from outside
        double hitAt = double.NegativeInfinity;
        bool empty;
        long bursts;

        /// reset_for_round: it knows of no hit and has no cover.
        public void ResetForRound()
        {
            Phase = P.NONE;
            ask = 0.0;
            hitAt = double.NegativeInfinity;
            empty = false;
        }

        // hit twice within HITS_S: the second hit of the two is new
        bool HitTwice(double lastHit)
        {
            bool twice = lastHit > hitAt && lastHit - hitAt < HITS_S;
            hitAt = Math.Max(hitAt, lastHit);
            return twice;
        }

        /// A tick of a fight in the open, `dist` m from him: whether it looks for a cover now. `lastHit`: when it was hit last (s);
        /// `noRounds`: its gun is empty. One draw each time it could.
        public bool Wants(double delta, bool noRounds, double lastHit, double dist, double chance, Pcg32 rng)
        {
            ask -= delta;
            bool ran = noRounds && !empty;
            empty = noRounds;
            bool now = HitTwice(lastHit) || ran;
            if (!now || ask > 0.0 || dist <= FAR_M || chance <= 0.0)
                return false;
            ask = ASK_S;
            return rng.Randf() < chance;
        }

        /// It goes behind `cover`.
        public void Go(GVec3 cover)
        {
            Cover = cover;
            Out = GVec3.INF;
            Looked = 0;
            all = seen = gone = 0.0;
            Phase = P.IN;
            left = IN_S;
        }

        /// It is done with it: it fights in the open, or goes after him.
        public void Stop()
        {
            if (On)
                ask = REST_S;
            Phase = P.NONE;
        }

        void Wait(Pcg32 rng)
        {
            Phase = P.BEHIND;
            left = rng.RandfRange(WAIT_MIN_S, WAIT_MAX_S);
            seen = 0.0;
        }

        /// A tick of it: what it does from now on. `there`: it has come where it goes to; `sees`: he is in sight; `loads`: its gun is
        /// being loaded; `noRounds`: it is empty; `burstOver`: a burst has ended in this tick; `dist` (m) as far as it knows.
        public P Step(double delta, bool there, bool sees, bool loads, bool noRounds, double lastHit, bool burstOver, double dist, Pcg32 rng)
        {
            if (!On)
                return Phase;
            all += delta;
            left -= delta;
            empty = noRounds;
            bool twice = HitTwice(lastHit);
            if (all > ALL_S || dist < CLOSE_M)
            {
                Stop();
                return Phase;
            }
            switch (Phase)
            {
                case P.IN:
                    if (there)
                        Wait(rng);
                    else if (left <= 0.0)
                        Stop();
                    break;
                case P.BEHIND:
                    seen = sees ? seen + delta : 0.0;
                    if (seen > SEEN_S || left <= 0.0 && !loads && Looked >= LOOKS)
                        Stop();
                    else if (left <= 0.0 && !loads)
                    {
                        Looked++;
                        Out = GVec3.INF;
                        Phase = P.OUT;
                        left = STEP_S;
                    }
                    break;
                case P.OUT:
                    if (there || left <= 0.0)
                    {
                        Phase = P.FIRE;
                        left = FIRE_S;
                        gone = 0.0;
                        bursts = rng.RandiRange(1, BURSTS);
                    }
                    break;
                case P.FIRE:
                    gone = sees ? 0.0 : gone + delta;
                    if (burstOver)
                        bursts--;
                    if (gone > GONE_S)
                        Stop();
                    else if (bursts <= 0 || noRounds || twice || left <= 0.0)
                    {
                        Phase = P.BACK;
                        left = STEP_S;
                    }
                    break;
                case P.BACK:
                    if (there || left <= 0.0)
                        Wait(rng);
                    break;
            }
            return Phase;
        }
    }
}
