// What a bot of a team does until the doors of its start room open (25 Dec, the game's own: Tools/ported_from/brain.txt; the Godot
// game's bots stand frozen through the whole choice of guns, like dolls). Legs and view alone: it looks to a side, takes a step or two
// aside and comes back, hops once, goes down on a knee for a moment, each after a pause of its own; for the last second and a half it
// stands where it began and faces the way out. Engine-free: the body is Bot.Wait.cs's. The dice are its own, so that the match's
// draws stay the ones they were.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules
{
    /// One bot's.
    public sealed class BotWait
    {
        public enum Act { STAND, LOOK, ASIDE, REST, HOME, JUMP, CROUCH }

        /// The room it waits in, as the bot sees it.
        public interface IRoom
        {
            /// It may walk from `from` straight to `to` and stand there: nothing solid between, a floor, nobody near.
            bool Free(GVec3 from, GVec3 to);
            /// Somebody stands within CLEAR_M of `at`.
            bool Crowded(GVec3 at);
        }

        /// Home, on its feet and facing the way out so long before the doors open (s).
        public const double LAST_S = 1.5;
        /// From its own pick to its first act (s); from the beginning of one act to the next one's, and at least from the end of it.
        public const double FIRST_MIN_S = 0.1, FIRST_MAX_S = 0.8, GAP_MIN_S = 1.2, GAP_MAX_S = 3.0, PAUSE_S = 0.4;
        /// How often it looks to a side, takes a walk and hops; else it goes down on a knee.
        public const double LOOKS = 0.45, WALKS = 0.3, HOPS = 0.15;
        /// How far to a side it looks (degrees off the way out), and how fast it turns there, of its turn in a fight.
        public const double LOOK_MIN_DEG = 40.0, LOOK_MAX_DEG = 90.0, LOOK_TURN = 0.5;
        /// How far it walks (m), up to so many degrees off straight aside, and how long it stays there (s).
        public const double WALK_MIN_M = 0.8, WALK_MAX_M = 1.5, WALK_OFF_DEG = 25.0, REST_MIN_S = 0.3, REST_MAX_S = 0.9;
        /// Never farther from where it began, and never nearer to somebody (m).
        public const double FAR_M = 1.8, CLEAR_M = 1.0;
        /// How long it is down on a knee, and in the air and on its feet again after a hop (s).
        public const double KNEE_S = 0.4, RISE_S = 0.25, HOP_S = 0.8;
        /// It has got there (m); and the longest it tries (s).
        const double THERE_M = 0.05, TRIES_S = 2.0;
        // its pace: a walk, slower for the last bit of the way (m/s), never so slow that the stick counts as let go
        const double PACE = 1.75, PACE_LEAST = 0.75, PACE_BRAKE = 6.0;

        readonly Pcg32 dice = new Pcg32();
        IRoom room;
        double gap;                     // s until its next act
        double left;                    // ... until what it does now is over
        double lookTo;                  // the yaw it looks to
        double stay;                    // s it stays where it walked to
        bool last;                      // it goes home for good: the doors open soon

        /// It waits.
        public bool On { get; private set; }
        /// What it does, and how many acts it has begun.
        public Act Now { get; private set; }
        public int Acts { get; private set; }
        /// Where it began and which way it faced; and where it stands or goes.
        public GVec3 Home { get; private set; }
        public double HomeYaw { get; private set; }
        public GVec3 Goal { get; private set; }

        /// What its legs do this tick: the way it walks (flat; ZERO: it stands) with the stick pushed so far, a hop, a knee down.
        public GVec3 Way { get; private set; }
        public double Stick { get; private set; }
        public bool Hop { get; private set; }
        public bool Knee { get; private set; }

        /// It waits from now on, where it stands (`at`, facing `yaw`), in `where`; its own pick comes in `pick` s. The same `seed`, the
        /// same acts.
        public void Begin(GVec3 at, double yaw, double pick, ulong seed, IRoom where)
        {
            room = where;
            dice.Seed = seed;
            On = true;
            Home = Goal = at;
            HomeYaw = lookTo = yaw;
            last = false;
            Acts = 0;
            Stand();
            gap = pick + dice.RandfRange(FIRST_MIN_S, FIRST_MAX_S);
        }

        /// The doors are open, or somebody else has the say.
        public void End()
        {
            On = false;
            Stand();
        }

        void Stand()
        {
            Now = Act.STAND;
            Goal = Home;
            Way = GVec3.ZERO;
            Stick = 0.0;
            Hop = Knee = false;
            gap = Math.Max(gap, PAUSE_S);
        }

        /// One tick: it stands at `at`; the doors open in `doors` s (they may open sooner than they said: everybody is ready); its turn
        /// in a fight is `turn` degrees a second; `yaw` is its aim.
        public void Tick(double delta, double doors, GVec3 at, double turn, ref double yaw)
        {
            if (!On)
                return;
            Hop = false;
            Way = GVec3.ZERO;
            Stick = 0.0;
            double speed = GMath.DegToRad(turn) * LOOK_TURN;
            if (!last && doors <= LAST_S + Math.Max(WalkS(Flat(at, Home)), Off(yaw, HomeYaw) / speed))
            {
                last = true;            // it is time: home, facing the way out
                Knee = false;
                lookTo = HomeYaw;
                Now = Act.HOME;
                Goal = Home;
                left = double.PositiveInfinity;
            }
            left -= delta;
            gap -= delta;
            switch (Now)
            {
                case Act.STAND:
                case Act.LOOK:
                    if (gap <= 0.0)
                        Next(doors, at, yaw, speed);
                    break;
                case Act.ASIDE:
                    if (Flat(at, Goal) <= THERE_M || left <= 0.0)
                        Rest();
                    else if (Flat(at, Home) > FAR_M - 0.1 || room.Crowded(Goal))
                        GoHome();
                    else
                        Walk(at);
                    break;
                case Act.REST:
                    if (left <= 0.0)
                        GoHome();
                    break;
                case Act.HOME:
                    if (Flat(at, Home) > THERE_M && left > 0.0)
                    {
                        if (!room.Crowded(Home))
                            Walk(at);   // (somebody stands on its place: it stays where it is)
                    }
                    else if (!last)
                    {
                        Stand();
                    }
                    break;
                case Act.JUMP:
                    if (left <= 0.0)
                        Stand();
                    break;
                case Act.CROUCH:
                    Knee = left > RISE_S;
                    if (left <= 0.0)
                        Stand();
                    break;
            }
            yaw += GMath.Clampf(GMath.Wrapf(lookTo - yaw, -Math.PI, Math.PI), -speed * delta, speed * delta);
        }

        // Its next act, if there is time for it before it has to be home again.
        void Next(double doors, GVec3 at, double yaw, double speed)
        {
            double roll = dice.Randf(), time = doors - LAST_S;
            Stand();
            gap = dice.RandfRange(GAP_MIN_S, GAP_MAX_S);
            lookTo = HomeYaw;
            if (roll >= LOOKS && roll < LOOKS + WALKS && WalksAside(at, time))
                return;
            if (roll < LOOKS + WALKS)
            {
                double off = GMath.DegToRad(dice.RandfRange(LOOK_MIN_DEG, LOOK_MAX_DEG)) * (dice.Randf() < 0.5 ? -1.0 : 1.0);
                double to = HomeYaw + off;
                if ((Off(yaw, to) + Math.Abs(off)) / speed + REST_MIN_S > time)
                    return;
                lookTo = to;
                Now = Act.LOOK;
                Acts++;
            }
            else if (roll < LOOKS + WALKS + HOPS)
            {
                if (HOP_S > time)
                    return;
                Now = Act.JUMP;
                Acts++;
                Hop = true;
                left = HOP_S;
            }
            else if (KNEE_S + RISE_S <= time)
            {
                Now = Act.CROUCH;
                Acts++;
                Knee = true;
                left = KNEE_S + RISE_S;
            }
        }

        // To the side it rolled, else to the other one, as far as it rolled, else a short step; false: no room for any of them.
        bool WalksAside(GVec3 at, double time)
        {
            double side = dice.Randf() < 0.5 ? -1.0 : 1.0;
            double off = GMath.DegToRad(dice.RandfRange(-WALK_OFF_DEG, WALK_OFF_DEG));
            double far = dice.RandfRange(WALK_MIN_M, WALK_MAX_M);
            stay = dice.RandfRange(REST_MIN_S, REST_MAX_S);
            for (int i = 0; i < 4; i++)
            {
                double m = i < 2 ? far : WALK_MIN_M, s = i % 2 == 0 ? side : -side;
                if (WalkS(m) * 2.0 + stay > time)
                    continue;
                GVec3 to = Home + BotSteer.RotY(HomeYaw, new GVec3((float)(s * Math.Cos(off) * m), 0f, (float)(Math.Sin(off) * m)));
                if (!room.Free(at, to))
                    continue;
                Now = Act.ASIDE;
                Acts++;
                Goal = to;
                left = TRIES_S;
                return true;
            }
            return false;
        }

        void Rest()
        {
            Now = Act.REST;
            left = stay;
        }

        void GoHome()
        {
            Now = Act.HOME;
            Goal = Home;
            left = TRIES_S;
        }

        void Walk(GVec3 at)
        {
            GVec3 way = Goal - at;
            way.y = 0f;
            Way = way;
            double pace = GMath.Clampf(way.Length() * PACE_BRAKE, PACE_LEAST, PACE);
            Stick = pace / FighterMotion.WALK_SPEED * FighterMotion.WALK_DEFLECT;
        }

        // s a walk of `m` takes, with what its first and last steps lose
        static double WalkS(double m) => m > THERE_M ? m / PACE + 0.4 : 0.0;

        static double Off(double a, double b) => Math.Abs(GMath.Wrapf(b - a, -Math.PI, Math.PI));

        static double Flat(GVec3 a, GVec3 b)
        {
            GVec3 d = a - b;
            d.y = 0f;
            return d.Length();
        }

        /// The map lets a standing body walk from `from` straight to `to`: nothing solid as wide as it is (its feet, its chest), and a
        /// floor as high as the one it leaves.
        public static bool Open(MotionWorld world, GVec3 from, GVec3 to)
        {
            GVec3 way = to - from;
            way.y = 0f;
            double far = way.Length();
            if (far < THERE_M)
                return true;
            way = way.Normalized();
            float wide = (float)(FighterMotion.STAND_RADIUS + 0.04);
            GVec3 beside = new GVec3(-way.z, 0f, way.x) * wide, end = to + way * wide;
            for (int i = -1; i <= 1; i++)
                for (int k = 0; k < 2; k++)
                {
                    GVec3 up = GVec3.UP * (k == 0 ? 0.3f : 1.2f) + beside * (float)i;
                    if (world.RayHits(from + up, end + up, MotionWorld.RoomMask))
                        return false;
                }
            return world.RayHits(to + GVec3.UP * 0.25f, to - GVec3.UP * 0.15f, MotionWorld.RoomMask);
        }
    }
}
