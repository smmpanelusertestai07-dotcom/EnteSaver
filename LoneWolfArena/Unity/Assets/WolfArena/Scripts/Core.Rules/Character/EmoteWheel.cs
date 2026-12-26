// The wheel an emote is picked from: eight fields round the thumb, the first at the top, the others clockwise after it,
// and which emote lies in which field (the page EMOTES lays them, the profile keeps it). The match's button, the lobby's
// and the page ask it. Engine-free.
using System;
using System.Text;

namespace WolfArena.Core.Rules.Character
{
    public static class EmoteWheel
    {
        public const int FIELDS = 8;

        /// A thumb held on the emote button so long (s), or pulled so far off its start (units), opens the wheel; its way from there
        /// points at the field. A shorter touch is a tap.
        public const double HOLD_S = 0.18, PULL = 16.0;

        /// The field in the direction (x to the right, y DOWN) from the wheel's middle; Emotes.None no farther than `middle`
        /// from it (a thumb let go there picks nothing). A thumb past the rim means the field in its direction.
        public static int FieldAt(double x, double y, double middle)
        {
            double far = x * x + y * y;
            if (!(far > middle * middle) || double.IsInfinity(far))
                return Emotes.None;
            int f = (int)Math.Floor(Math.Atan2(x, -y) / (2.0 * Math.PI) * FIELDS);
            return (f % FIELDS + FIELDS) % FIELDS;
        }

        /// The way from the middle through a field's own middle, 1 long (y down).
        public static void Way(double field, out double x, out double y)
        {
            double a = (field + 0.5) * 2.0 * Math.PI / FIELDS;
            x = Math.Sin(a);
            y = -Math.Cos(a);
        }

        /// The eight emotes in the fields' order from what a profile keeps: their ids, a space between them. An id this game
        /// does not know, and one named twice, leave their field open; the emotes that are not named fill the open fields in
        /// the table's order. So it is always eight, each once ("" or null: the table's first eight).
        public static int[] Read(string saved)
        {
            var wheel = new int[FIELDS];
            for (int i = 0; i < FIELDS; i++)
                wheel[i] = Emotes.None;
            string[] ids = (saved ?? "").Split(' ');
            for (int i = 0; i < ids.Length && i < FIELDS; i++)
            {
                int e = Emotes.Of(ids[i]);
                if (e != Emotes.None && Array.IndexOf(wheel, e) < 0)
                    wheel[i] = e;
            }
            int next = 0;
            for (int i = 0; i < FIELDS; i++)
            {
                if (wheel[i] != Emotes.None)
                    continue;
                while (Array.IndexOf(wheel, Own(next)) >= 0)
                    next++;
                wheel[i] = Own(next);
            }
            return wheel;
        }

        // the game's own order: CHAMPION first (the first field is the winner's), then the table's
        static int Own(int n) => n == 0 ? Emotes.Champion : n <= Emotes.Champion ? n - 1 : n;

        /// What the profile keeps of it.
        public static string Write(int[] wheel)
        {
            var t = new StringBuilder();
            for (int i = 0; i < wheel.Length; i++)
                t.Append(i == 0 ? "" : " ").Append(Emotes.Id(wheel[i]));
            return t.ToString();
        }

        /// Lays `emote` into `field`; the one that lay there goes where `emote` was, or off the wheel when that was nowhere on it.
        /// False when that changes nothing.
        public static bool Lay(int[] wheel, int field, int emote)
        {
            if (field < 0 || field >= wheel.Length || !Emotes.Known(emote) || wheel[field] == emote)
                return false;
            int was = Array.IndexOf(wheel, emote);
            if (was >= 0)
                wheel[was] = wheel[field];
            wheel[field] = emote;
            return true;
        }
    }
}
