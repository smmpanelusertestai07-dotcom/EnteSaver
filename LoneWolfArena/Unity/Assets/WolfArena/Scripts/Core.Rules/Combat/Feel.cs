// How the game feels in the hand: one switch with the way it is now and the way it was before (lane aim). Engine-free.
namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// The ways the thumb, the view and the aim help worked before, each kept behind its own flag for a while; all of them
    /// off is the game. Nothing that decides a hit is in here: the match server's own rules and the phone's copy of them know
    /// no such switch. On they go in a test that holds the old numbers ([SetUp] Feel.All(true), [TearDown] Feel.All(false)),
    /// and in a test build started with the launch extra LaunchExtra (App/DebugOverlay.cs, which no release build has), so that
    /// the two ways can be played one after the other on the same phone.
    /// </summary>
    public static class Feel
    {
        /// <summary>am start ... --ez wa_feel_old true: a test build plays the old ways until it is stopped.</summary>
        public const string LaunchExtra = "wa_feel_old";

        /// <summary>How far a drag turns the view (LOOK.curve by the finger's way, up and down x LOOK_PITCH).</summary>
        public static bool OldLook;

        /// <summary>The view 68 degrees high, and the camera's slower way to a stance and to a sight.</summary>
        public static bool OldView;

        /// <summary>The aim help that follows and slows without FIRE and holds the chest (player.gd's).</summary>
        public static bool OldHelp;

        /// <summary>The training ground's own recoil (player.gd's), not the match's.</summary>
        public static bool OldKick;

        /// <summary>The thin ring as the crosshair.</summary>
        public static bool OldCross;

        /// <summary>A jump pressed in the air is lost.</summary>
        public static bool OldJump;

        /// <summary>Every flag at once: the old ways (true), or the game as it is (false).</summary>
        public static void All(bool old)
        {
            OldLook = old;
            OldView = old;
            OldHelp = old;
            OldKick = old;
            OldCross = old;
            OldJump = old;
        }
    }

    /// <summary>
    /// A jump pressed in the air, a moment before the feet are down: it waits KEPT_S for the floor and goes once, with the step
    /// after the landing (in a match: MatchControls; in the training ground: Player). A press on the floor needs none of it.
    /// </summary>
    public struct EarlyJump
    {
        /// <summary>Seconds a jump pressed in the air waits for the floor.</summary>
        public const double KEPT_S = 0.12;

        double left;

        /// <summary>JUMP was pressed in the air.</summary>
        public void Press() => left = KEPT_S;

        /// <summary>Knocked, out, a new round: it does not go any more.</summary>
        public void Forget() => left = 0.0;

        /// <summary>`delta` seconds after the press or the last ask: true once, when a press still waits and the feet are down.</summary>
        public bool Goes(bool onFloor, double delta)
        {
            if (left <= 0.0)
                return false;
            left -= delta;
            if (left <= 0.0 || !onFloor)
                return false;
            left = 0.0;
            return true;
        }
    }
}
