// The emotes: twelve moves a player can make for the others to see (a wave, a clap, a dance ...). All of them are free and all
// of them are the game's own (tools/character/emotes.py writes their keys, EmoteMoves.cs reads them). An emote is a picture
// and nothing else: the body it is drawn on stands where it stood, no faster, no smaller and no harder to hit. This file is
// what they are called, how long each goes, and how one comes into a man's body and leaves it again. Engine-free.
using System;

namespace WolfArena.Core.Rules.Character
{
    public static class Emotes
    {
        public const int None = -1;
        public const int Wave = 0, ComeOn = 1, Clap = 2, Laugh = 3, Salute = 4, Dhol = 5, RainDance = 6, Champion = 7,
            Sixer = 8, KickStart = 9, TaalThok = 10, Swag = 11;
        public const int Count = 12;

        /// A man begins one at most this often (s), so that everybody sees the same ones: also on the wire.
        public const double GAP = 1.5;

        /// One asked for a moment too early (his last step is not done yet) is waited for this long (s).
        public const double WAIT = 0.6;

        // (the ids are in saves and on the wire: never changed, never used again for another one)
        static readonly string[] ids = { "wave", "come", "clap", "laugh", "salute", "dhol", "rain", "champion", "sixer", "kick", "thok", "swag" };

        static readonly string[] names = { "WAVE", "COME ON", "CLAP", "LAUGH", "SALUTE", "DHOL", "RAIN DANCE", "CHAMPION",
            "SIXER", "KICK START", "TAAL THOK", "SWAG" };

        static readonly double[] seconds = { 2.4, 2.3, 2.5, 3.7, 2.1, 6.0, 6.0, 3.6, 3.4, 3.2, 2.8, 2.6 };

        public static bool Known(int emote) => emote >= 0 && emote < Count;

        /// Its id in saves and on the wire ("" for none).
        public static string Id(int emote) => Known(emote) ? ids[emote] : "";

        /// The words on the wheel and in the vault.
        public static string Name(int emote) => Known(emote) ? names[emote] : "";

        /// How long it goes (one round of a dance).
        public static double Seconds(int emote) => Known(emote) ? seconds[emote] : 0.0;

        /// A dance goes on until something ends it; the others play once.
        public static bool Loops(int emote) => emote == Dhol || emote == RainDance;

        /// The emote of an id (None for one this game does not know, as a newer one's).
        public static int Of(string id)
        {
            for (int i = 0; i < Count; i++)
                if (string.Equals(ids[i], id, StringComparison.Ordinal))
                    return i;
            return None;
        }
    }

    /// One man's emote: which one his body makes, where in it he is, and how much of his body it has. It comes in over IN and
    /// goes out over OUT; one that begins while another is still in the body goes over from that pose.
    public sealed class EmotePlay
    {
        public const double IN = 0.12, OUT = 0.15;

        double weight, mix;

        /// The one his body makes (also while it goes out), None without one.
        public int Emote { get; private set; } = Emotes.None;

        /// It goes on (false once it ends, though the body is still on its way out of it).
        public bool Running { get; private set; }

        /// Where in the move he is (s).
        public double Time { get; private set; }

        /// How many have begun: what draws it sees by this that a new one is there, the same one again too.
        public int Begun { get; private set; }

        /// The body has some of it: there is something to draw.
        public bool Shown => weight > 0.0;

        /// The emote's share of the body, 0 to 1, with a soft start and end.
        public double Weight => GunWork.Smooth(weight);

        /// This one's share against the pose the one before it left.
        public double Mix => GunWork.Smooth(mix);

        /// How many times one that goes on goes round before he stops by himself; 0: until something ends it.
        public int Rounds;

        /// In the menus nothing else would end it, on the friends' phones neither.
        public const int MENU_ROUNDS = 2;

        int round;

        /// Begins one (false: there is no such emote, and nothing changes).
        public bool Play(int emote)
        {
            if (!Emotes.Known(emote))
                return false;
            mix = weight > 0.0 ? 0.0 : 1.0;
            Emote = emote;
            Time = 0.0;
            round = 0;
            Running = true;
            Begun++;
            return true;
        }

        /// Ends it now: the body goes back to what it does, over OUT.
        public void End() => Running = false;

        /// Gone in this moment, with no way out (another body, another round).
        public void Cut()
        {
            Running = false;
            weight = 0.0;
            Emote = Emotes.None;
        }

        public void Step(double delta)
        {
            if (Emote == Emotes.None || delta <= 0.0)
                return;
            double length = Emotes.Seconds(Emote);
            Time += delta;
            if (Emotes.Loops(Emote))
            {
                int more = (int)(Time / length);
                Time -= more * length;
                round += more;
                Running &= Rounds == 0 || round * length + Time < Rounds * length - OUT;
            }
            else
            {
                Running &= Time < length - OUT;             // (its last moments are its way out)
                Time = Math.Min(Time, length);
            }
            weight = Running ? Math.Min(weight + delta / IN, 1.0) : Math.Max(weight - delta / OUT, 0.0);
            mix = Math.Min(mix + delta / IN, 1.0);
            if (!Running && weight <= 0.0)
                Emote = Emotes.None;
        }
    }
}
