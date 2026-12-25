// What the other phones are to be told of a player's emotes, and when: each he begins, and the end of one that goes on until
// he does something else (they would see it for ever). For the match server's match (MatchControls.Emote.cs) and the one between
// two phones (Arena.Emotes.cs) alike.
namespace WolfArena.Core.Rules.Character
{
    public struct EmoteTeller
    {
        const int NOTHING = -2;

        bool ready;
        int say, told;

        /// <summary>He has begun emote `emote`.</summary>
        public void Began(int emote)
        {
            Ready();
            say = emote;
        }

        /// <summary>Whether something is to be told now, while he makes `now` (Emotes.None: none): `emote`, or Emotes.None for
        /// the end of one.</summary>
        public bool Due(int now, out int emote)
        {
            Ready();
            if (say == NOTHING && now == Emotes.None && Emotes.Loops(told))
                say = Emotes.None;
            emote = say;
            return say != NOTHING;
        }

        /// <summary>It is told, or cannot be: nothing more of it.</summary>
        public void Told()
        {
            Ready();
            told = say;
            say = NOTHING;
        }

        void Ready()
        {
            if (ready)
                return;
            ready = true;
            say = NOTHING;
            told = Emotes.None;
        }
    }
}
