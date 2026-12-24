// What the fighter does by himself in WARDROBE > OUTFIT: this game's own, the Godot game's wardrobe has none of it (an outfit
// was put on him and he stood). Times go in, what he is to do comes out; Wardrobe.cs plays it on its stage. No engine in it.
// Tests: Tests/UI/WardrobeActsTests.cs.
namespace WolfArena.UI
{
    /// <summary>
    /// An outfit he has just put on he shows: he stands in it, looks down at himself LOOK_S after the tap and stands again after
    /// STAND_S. A touch cuts it. Allocates nothing.
    /// </summary>
    public sealed class WardrobeActs
    {
        /// <summary>The show of an outfit, from the tap on its card (s): he looks at himself, he stands again.</summary>
        public const double LOOK_S = 1.2, STAND_S = 2.4;

        /// <summary>One clip gives way to the next over this long, and over this long when a touch cuts it (s).</summary>
        public const double BLEND_S = 0.3, CUT_S = 0.15;

        /// <summary>What he is to do now: nothing new, to look at himself, or to stand.</summary>
        public enum Cue { None, Look, Stand }

        enum Phase { Calm, Wears, Looks }

        Phase phase;
        double t;               // since the outfit was put on

        /// <summary>He does not stand now: a touch has something to cut.</summary>
        public bool Busy => phase == Phase.Looks;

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
            phase = Phase.Calm;
            t = 0.0;
            return cut;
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
                    phase = Phase.Calm;
                    t = 0.0;
                    return Cue.Stand;
                default:
                    return Cue.None;
            }
        }
    }
}
