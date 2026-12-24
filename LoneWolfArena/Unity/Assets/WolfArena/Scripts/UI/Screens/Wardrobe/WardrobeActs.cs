// What the fighter does by himself in WARDROBE > OUTFIT: this game's own, the Godot game's wardrobe has none of it (an outfit
// was put on him and he stood). Times go in, what he is to do comes out; Wardrobe.cs plays it on its stage. No engine in it.
// Tests: Tests/UI/WardrobeActsTests.cs.
namespace WolfArena.UI
{
    /// <summary>
    /// An outfit he has just put on he shows: he stands in it, looks down at himself LOOK_S after the tap and stands again after
    /// STAND_S. Left alone he does something small by himself, FIRST_S after the last touch or after the show and then every
    /// EVERY_S. A touch cuts either. Allocates nothing.
    /// </summary>
    public sealed class WardrobeActs
    {
        /// <summary>The show of an outfit, from the tap on its card (s): he looks at himself, he stands again.</summary>
        public const double LOOK_S = 1.2, STAND_S = 2.4;

        /// <summary>His small acts: the first one after this long without a touch, from one's start to the next one's, and how long each
        /// has him (s; the clips are 3 s long and hold their last pose: he goes back into his stand as the lobby lets them end).</summary>
        public const double FIRST_S = 3.0, EVERY_S = 5.0, ACT_S = 2.7;

        /// <summary>Their clips, by turns.</summary>
        static readonly string[] CLIPS = { "lobby_hip", "lobby_shift", "lobby_look" };

        /// <summary>One clip gives way to the next over this long, and over this long when a touch cuts it (s).</summary>
        public const double BLEND_S = 0.3, CUT_S = 0.15;

        /// <summary>What he is to do now: nothing new, to look at himself, to play Clip, or to stand.</summary>
        public enum Cue { None, Look, Act, Stand }

        enum Phase { Calm, Wears, Looks, Acts }

        Phase phase;
        double t;               // since the outfit was put on, the last touch, the end of a show or the start of a small act
        double wait = FIRST_S;  // the next small act begins at this t
        int turn;               // the next small act's clip (it goes on over a touch: he does not begin with the hip each time)

        /// <summary>The clip of the small act he does or did last.</summary>
        public string Clip { get; private set; } = CLIPS[0];

        /// <summary>He does not stand now: a touch has something to cut.</summary>
        public bool Busy => phase == Phase.Looks || phase == Phase.Acts;

        /// <summary>He has just put an outfit on: the show begins, from its start each time.</summary>
        public void Show()
        {
            phase = Phase.Wears;
            t = 0.0;
        }

        /// <summary>A finger, or another thing to look at: the show is over. Returns whether there was something to cut.</summary>
        public bool Touch()
        {
            bool cut = Busy;
            Rest();
            return cut;
        }

        void Rest()
        {
            phase = Phase.Calm;
            t = 0.0;
            wait = FIRST_S;
        }

        /// <summary>`delta` s later: what he is to do from now on.</summary>
        public Cue Step(double delta)
        {
            t += delta;
            switch (phase)
            {
                case Phase.Wears:
                    if (t < LOOK_S)
                        return Cue.None;
                    phase = Phase.Looks;
                    return Cue.Look;
                case Phase.Looks:
                    if (t < STAND_S)
                        return Cue.None;
                    Rest();
                    return Cue.Stand;
                case Phase.Acts:
                    if (t < ACT_S)
                        return Cue.None;
                    phase = Phase.Calm;                         // (t goes on: the next one EVERY_S after this one's start)
                    return Cue.Stand;
                default:
                    if (t < wait)
                        return Cue.None;
                    phase = Phase.Acts;
                    t -= wait;                                  // (a late frame moves none of the next ones)
                    wait = EVERY_S;
                    Clip = CLIPS[turn];
                    turn = (turn + 1) % CLIPS.Length;
                    return Cue.Act;
            }
        }
    }
}
