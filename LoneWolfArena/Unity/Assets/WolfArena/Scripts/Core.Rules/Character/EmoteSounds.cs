// What the emotes sound like: short sounds of this game's own (tools/character/emotes_sound.py makes the files), each at the
// moment the move makes it: the palms meet, a boot lands in the puddle, a stick falls on the drum. The figure that is drawn
// making the emote plays them (CharacterModel.Emote.cs): what is heard is what is seen, and it is over with it.
namespace WolfArena.Core.Rules.Character
{
    public static class EmoteSounds
    {
        /// <summary>Their folder under Resources/Audio.</summary>
        public const string DIR = "Emotes/";

        public const string CLAP = DIR + "emote_clap", LAUGH = DIR + "emote_laugh", DRUM_LOW = DIR + "emote_drum_low",
            DRUM_HIGH = DIR + "emote_drum_high", SPLASH = DIR + "emote_splash", HEELS = DIR + "emote_heels", STAMP = DIR + "emote_stamp",
            WHISTLE = DIR + "emote_whistle", BAT = DIR + "emote_bat", MOTOR = DIR + "emote_motor", CLOTH = DIR + "emote_cloth";

        /// <summary>How loud in a match, and as far as this (m): under a step of somebody who runs, at any distance.</summary>
        public const double DB = -8.0, REACH = 26.0;

        /// <summary>How loud in the menus.</summary>
        public const double MENU_DB = -9.0;

        /// <summary>A woman laughs higher.</summary>
        public const double WOMANS_LAUGH = 1.24;

        public readonly struct Beat
        {
            /// <summary>When in the move (s), how much louder or softer than DB, at which pitch, which sound.</summary>
            public readonly double At, Db, Pitch;
            public readonly string Sound;

            public Beat(double at, string sound, double db = 0.0, double pitch = 1.0)
            {
                At = at;
                Sound = sound;
                Db = db;
                Pitch = pitch;
            }
        }

        static readonly Beat[][] beats =
        {
            new[] { new Beat(0.35, WHISTLE) },
            new[] { new Beat(0.28, WHISTLE, -1.0, 1.12), new Beat(1.05, WHISTLE, -2.0, 1.20) },
            new[] { new Beat(0.50, CLAP, -2.0), new Beat(0.86, CLAP, -2.0, 1.04), new Beat(1.52, CLAP, 1.0, 0.92) },
            new[] { new Beat(0.28, LAUGH), new Beat(1.90, LAUGH, 1.0, 0.96), new Beat(2.10, STAMP, -2.0) },
            new[] { new Beat(0.40, HEELS) },
            Drums(),
            new[]
            {
                new Beat(0.50, SPLASH, -2.0), new Beat(1.00, SPLASH, -2.0, 1.08), new Beat(1.50, SPLASH, -2.0, 0.96),
                new Beat(2.00, SPLASH, -2.0, 1.04), new Beat(2.75, SPLASH, 1.0, 0.84),
            },
            new[]
            {
                new Beat(0.36, DRUM_HIGH, -4.0), new Beat(0.53, DRUM_HIGH, -3.0, 1.05), new Beat(0.70, DRUM_HIGH, -2.0, 1.10),
                new Beat(0.86, DRUM_LOW, 1.0), new Beat(0.87, STAMP, -1.0), new Beat(1.70, DRUM_LOW, -4.0, 0.92),
            },
            // the ball off the bat, a whistle after it
            new[] { new Beat(0.93, BAT, 2.0), new Beat(1.35, WHISTLE, -2.0) },
            // twice down on the starter: the second time it catches
            new[] { new Beat(0.80, STAMP), new Beat(1.30, STAMP), new Beat(1.30, MOTOR, 1.0) },
            // each thigh, and that foot down
            new[] { new Beat(0.60, CLAP, 1.0, 0.75), new Beat(0.80, STAMP), new Beat(1.10, CLAP, 1.0, 0.78), new Beat(1.30, STAMP, 1.0) },
            // twice over the shoulder, once the collar
            new[] { new Beat(0.45, CLOTH, -2.0), new Beat(0.75, CLOTH, -2.0, 1.08), new Beat(1.30, CLOTH, 1.0, 0.72) },
        };

        // twelve beats of half a second: the deep skin on the beat, the high one between, a little late; a roll before each fourth
        static Beat[] Drums()
        {
            var all = new Beat[12 * 2 + 3 * 2];
            int n = 0;
            for (int b = 0; b < 12; b++)
            {
                double at = b * 0.5;
                all[n++] = new Beat(at, DRUM_LOW, b % 4 == 0 ? 0.0 : -3.0, b % 2 == 0 ? 1.0 : 1.12);
                all[n++] = new Beat(at + 0.27, DRUM_HIGH, -3.0, b % 2 == 0 ? 1.0 : 0.94);
                if (b % 4 != 3)
                    continue;
                all[n++] = new Beat(at + 0.36, DRUM_HIGH, -5.0, 1.06);
                all[n++] = new Beat(at + 0.44, DRUM_HIGH, -4.0, 1.12);
            }
            return all;
        }

        /// <summary>How many sounds emote `e` has (0: there is no such one).</summary>
        public static int Count(int e) => Emotes.Known(e) ? beats[e].Length : 0;

        /// <summary>The `i`-th sound of emote `e`, in the order they come.</summary>
        public static Beat At(int e, int i) => beats[e][i];

        /// <summary>Whether what comes at `at` falls between two pictures of it, `from` (left out) and `to`; `to` before `from`: a
        /// dance has begun again meanwhile.</summary>
        public static bool Falls(double at, double from, double to) => from <= to ? at > from && at <= to : at > from || at <= to;
    }
}
