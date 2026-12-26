using System;
using System.Text;

namespace WolfArena.Core
{
    /// <summary>
    /// What else happened in this picture (frame): one int, for a test build's watch over long pictures (App/SpeedTest/
    /// SlowFrames), which names in its line what may have held the picture up. A place that does something slow now and then
    /// says so with one line, FrameMarks.Set(FrameMarks.Heat); the watch takes the int once a picture. In a release build
    /// nobody reads it: setting a mark is one OR. Only the thread that takes them sets them: what another one does meanwhile
    /// (a file written beside the picture: Server/FileJobs) holds no picture up.
    /// </summary>
    public static class FrameMarks
    {
        /// <summary>A question to Android on the game's thread: how hot the phone is, its network, a phone call, the screen's
        /// rate; and one asked on another thread: its memory.</summary>
        public const int Heat = 1 << 0;
        public const int Network = 1 << 1;
        public const int Call = 1 << 2;
        public const int ScreenRate = 1 << 3;
        public const int Memory = 1 << 4;

        /// <summary>The graphics level set up again, the 3D size changed.</summary>
        public const int Level = 1 << 5;
        public const int Size3D = 1 << 6;

        /// <summary>A picture, a sound or another file of the game loaded for the first time.</summary>
        public const int Picture = 1 << 7;
        public const int Sound = 1 << 8;
        public const int Asset = 1 << 9;

        /// <summary>A page or a panel opened, a bot's new way through the hall, a file saved.</summary>
        public const int Page = 1 << 10;
        public const int BotWay = 1 << 11;
        public const int Save = 1 << 12;

        /// <summary>The test plate's own line in the log, a question or a connection to a server, and what is no longer used
        /// thrown out of the memory.</summary>
        public const int Log = 1 << 13;
        public const int Server = 1 << 14;
        public const int Sweep = 1 << 15;

        /// <summary>The heavy moments of a fight: a shield wall put up, a grenade's blast, a fighter eliminated.</summary>
        public const int Wall = 1 << 16;
        public const int Blast = 1 << 17;
        public const int Fall = 1 << 18;

        /// <summary>A message or a request signed; the map's picture taken for the HUD.</summary>
        public const int Signature = 1 << 19;
        public const int MapPicture = 1 << 20;

        static readonly string[] NAMES =
        {
            "heat", "network", "call", "screen rate", "memory", "level", "3D size", "picture", "sound", "asset", "page",
            "bot way", "save", "log", "server", "sweep", "wall", "blast", "fall", "signature", "map picture",
        };

        /// <summary>How many marks there are, and the i-th one's name (its bit is 1 &lt;&lt; i).</summary>
        public static int Count => NAMES.Length;
        public static string Name(int i) => NAMES[i];

        /// <summary>The marks set since they were last taken.</summary>
        public static int Now;

        static int taker;           // the thread that took them last (0: nobody did yet, as in a release build)

        /// <summary>A mark for this picture; nothing on another thread than the one that takes them.</summary>
        public static void Set(int mark)
        {
            if (taker == 0 || taker == Environment.CurrentManagedThreadId)
                Now |= mark;
        }

        /// <summary>The marks set since the last Take, which starts afresh.</summary>
        public static int Take()
        {
            taker = Environment.CurrentManagedThreadId;
            int marks = Now;
            Now = 0;
            return marks;
        }

        /// <summary>The marks' names after `to`'s text, "heat, screen rate"; "-" for none.</summary>
        public static void Write(int marks, StringBuilder to)
        {
            bool any = false;
            for (int i = 0; i < NAMES.Length; i++)
            {
                if ((marks & (1 << i)) == 0)
                    continue;
                if (any)
                    to.Append(", ");
                to.Append(NAMES[i]);
                any = true;
            }
            if (!any)
                to.Append('-');
        }
    }
}
