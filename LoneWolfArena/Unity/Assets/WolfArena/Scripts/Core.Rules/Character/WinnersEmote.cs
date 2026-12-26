// A match won: the winner makes an emote of his own choosing (WARDROBE > EMOTES: PLAY AFTER A WIN; not in the Godot game, where
// every winner gives the same cheer) and the camera shows his front. What the profile keeps of it, and when he begins: a moment
// after the deciding round, once he stands free; one who cannot in time (he falls, he lies) cheers as everybody did. The
// player's own body (Player.Emote.cs) and the one online (MatchControls.Emote.cs) ask it alike. Engine-free.
namespace WolfArena.Core.Rules.Character
{
    public struct WinnersEmote
    {
        /// How long after the deciding round he begins (s), and until when he may still stand up for it.
        public const double AFTER = 0.4, LATEST = 2.4;

        /// The one before the player chose another.
        public const int FIRST = Emotes.Champion;

        /// So much room before him (m) the camera needs to go round to his front; with less it stays behind him.
        public const double ROOM = 1.5;

        bool on, begun;
        int emote;
        double since;

        /// He has one for this win; it has begun.
        public readonly bool On => on;
        public readonly bool Begun => begun;
        public readonly int Emote => on ? emote : Emotes.None;

        /// The match is won, and `e` is what he chose (Emotes.None: the cheer).
        public void Won(int e)
        {
            on = Emotes.Known(e);
            emote = e;
            begun = false;
            since = 0.0;
        }

        /// `delta` seconds of the clock on the wall later: he should begin now (asked again until Begin, or TooLate).
        public bool Due(double delta)
        {
            if (!on || begun)
                return false;
            since += delta;
            return since >= AFTER - 1e-9;
        }

        public readonly bool TooLate => on && !begun && since > LATEST;

        public void Begin() => begun = on;

        public void Drop() => this = default;

        /// The profile's entry: an emote's id, "" for the cheer. None there, or one this game does not know: FIRST.
        public static int Read(object saved)
        {
            if (!(saved is string id))
                return FIRST;
            if (id.Length == 0)
                return Emotes.None;
            int e = Emotes.Of(id);
            return e != Emotes.None ? e : FIRST;
        }

        public static string Write(int e) => Emotes.Known(e) ? Emotes.Id(e) : "";
    }
}
