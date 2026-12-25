// The words a fight goes on under: what the flood does stands on a plate under the score, the big map's places and flood calls on one
// like it under that map's clock, and why a button did nothing on a small one over that button. The middle of the screen stays free for
// the man who is aimed at.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        /// s: a plate comes down PLATE_SLIDE (of u) to its place, and fades when its words are over.
        public const double PLATE_IN_S = 0.12, PLATE_OUT_S = 0.2, PLATE_SLIDE = 12.0 / 960.0;
        /// Where the plates under the score begin (of the height); the big map's top edge holds a second line of its own: lower there.
        public double PlatesTop = 0.105;
        /// The big map's two lines, their rows and the room round them (of u).
        const double PLACE_FS = 30.0 / 960.0, PLACE_FS2 = 26.0 / 960.0, PLACE_LH = 38.0 / 960.0, PLACE_LH2 = 32.0 / 960.0, PLACE_PAD = 6.0 / 960.0;
        /// The words over a button: their size, the room round them, their distance from the button (of u), and how long they stand (s).
        const double BUTTON_FS = 24.0 / 960.0, BUTTON_PAD = 8.0 / 960.0, BUTTON_GAP = 12.0 / 960.0;
        public const double BUTTON_WORD_S = 0.9;

        // the zone's words said last, how long they have stood, and how long ago they ended ("" = no plate)
        string floodSaid = "";
        bool floodDanger;
        double floodAge, floodGone;

        /// The big map's words: a place's name, or what the flood does (Own: at the place he stands in).
        public struct PlaceWords
        {
            public string Text, Sub;
            public double T, Dur;
            public bool Flood, Own;
        }

        PlaceWords place;
        public PlaceWords Place => place;

        /// Why the button `Id` did nothing.
        public struct ButtonWord
        {
            public string Text, Id;
            public double T;
            public Rect Plate;
            internal Vector2 For;            // the canvas the plate was placed on
        }

        ButtonWord word;
        public ButtonWord Word => word;

        /// Where the plates under the score end now (px; 0 = there is none).
        public double PlatesFoot { get; private set; }

        void TickPlates(double real)
        {
            string now = ZoneWords(out bool danger);
            if (now != "")
            {
                floodAge = floodSaid == "" ? 0.0 : floodAge + real;
                floodSaid = now;
                floodDanger = danger;
                floodGone = 0.0;
            }
            else if (floodSaid != "" && (floodGone += real) >= PLATE_OUT_S)
            {
                floodSaid = "";
            }
            place.T = Math.Max(place.T - real, 0.0);
            word.T = Math.Max(word.T - real, 0.0);
        }

        public void ShowPlace(string name, float seconds) => Tell(new PlaceWords { Text = name, T = seconds });

        public void ShowFlood(string text, string sub, bool own, float seconds) =>
            Tell(new PlaceWords { Text = text, Sub = sub, T = seconds, Flood = true, Own = own });

        void Tell(PlaceWords said)
        {
            if (arena != null && arena.Phase == 0)
                return;
            said.Text = GStr.ToUpper(said.Text ?? "");
            said.Sub = GStr.ToUpper(said.Sub ?? "");
            said.Dur = said.T;
            place = said;
        }

        // How far a plate has come down (0 to 1) `age` s after it came, and how much of it is there.
        static double PlateIn(double age) => GMath.Clampf(age / PLATE_IN_S, 0.0, 1.0);

        static double PlateThere(double k) => 0.4 + 0.6 * k;

        /// The zone's warnings under the score bar: FLOOD IN 7s and WATER RISING beside the flood's own sign; the red triangle, which
        /// blinks, is for who stands in the water.
        void DrawZoneBanner(ICanvas2D ci, Vector2 vs, double u)
        {
            PlatesFoot = 0.0;
            string msg = ZoneWords(out bool danger);
            double k = 1.0, a = 1.0;
            if (msg != "")
            {
                if (floodSaid != "")
                    k = PlateIn(floodAge);
                a = PlateThere(k);
            }
            else if (floodSaid != "")
            {
                msg = floodSaid;
                danger = floodDanger;
                a = 1.0 - floodGone / PLATE_OUT_S;
            }
            if (msg == "")
                return;
            int fs = (int)(0.028 * u);
            double tw = HudDraw.TextWidth(ci, msg, fs, "bold"), h = 0.05 * u, top = PlatesTop * vs.y;
            Rect r = Rc(vs.x * 0.5 - tw * 0.5 - h * 1.1, top - (1.0 - k) * PLATE_SLIDE * u, tw + h * 1.6, h);
            WordPlate(ci, r.center.x, r.width * 0.5, r.y, h, 0.04 * u, PLATE * a);
            PlatesFoot = top + h;
            Vector2 ic = P(r.x + h * 0.75, r.center.y);
            if (danger)
            {
                tri[0] = ic + P(0.0, -h * 0.32);
                tri[1] = ic + P(h * 0.32, h * 0.26);
                tri[2] = ic + P(-h * 0.32, h * 0.26);
                // (the sign blinks, on and off: its canvas rests in between)
                ci.DrawColoredPolygon(tri, A(HudDraw.RED, (Math.Sin(time * 9.0) >= 0.0 ? 1.0 : 0.55) * a));
                HudDraw.Text(ci, "!", ic + P(0.0, h * 0.04), (int)(h * 0.42), A(new Color(0.1f, 0.07f, 0.02f), a), 1, 0, "bold");
            }
            else
            {
                HudDraw.Icon(ci, HudDraw.Tex("v_zone"), ic, P(h * 0.8, h * 0.8), A(UiKit.ACCENT_LINE, a));
            }
            HudDraw.Text(ci, msg, P(ic.x + h * 0.6, r.center.y), fs, A(danger ? UiKit.BAD : UiKit.TEXT, a), 0, 2, "bold");
        }

        /// The big map's words: a place's name alone; what the flood does beside its sign, the second line in its teal, in marigold when
        /// it is his own place.
        void DrawPlace(ICanvas2D ci, Vector2 vs, double u)
        {
            if (place.T <= 0.0 || string.IsNullOrEmpty(place.Text))
                return;
            double k = PlateIn(place.Dur - place.T), a = Math.Min(PlateThere(k), GMath.Clampf(place.T / PLATE_OUT_S, 0.0, 1.0));
            int fs = (int)(PLACE_FS * u), fs2 = (int)(PLACE_FS2 * u);
            double sign = place.Flood ? fs * 1.45 : 0.0, wide = HudDraw.TextWidth(ci, place.Text, fs, "bold") + sign;
            double under = place.Sub != "" ? HudDraw.TextWidth(ci, place.Sub, fs2, "bold") : 0.0;
            double top = PlatesFoot > 0.0 ? PlatesFoot + 0.006 * u : PlatesTop * vs.y;
            double h = (PLACE_PAD * 2.0 + PLACE_LH + (place.Sub != "" ? PLACE_LH2 : 0.0)) * u, y = top - (1.0 - k) * PLATE_SLIDE * u;
            WordPlate(ci, vs.x * 0.5, Math.Max(wide, under) * 0.5 + 0.012 * u, y, h, 0.04 * u, PLATE * a);
            PlatesFoot = top + h;
            double x = vs.x * 0.5 - wide * 0.5, line = y + (PLACE_PAD + PLACE_LH * 0.5) * u;
            if (place.Flood)
                HudDraw.Icon(ci, HudDraw.Tex("v_zone"), P(x + fs * 0.6, line), P(fs * 1.2, fs * 1.2), A(UiKit.ACCENT_LINE, a));
            HudDraw.Text(ci, place.Text, P(x + sign, line), fs, A(UiKit.TEXT, a), 0, 2, "bold");
            if (place.Sub != "")
                HudDraw.Text(ci, place.Sub, P(vs.x * 0.5, y + (PLACE_PAD + PLACE_LH + PLACE_LH2 * 0.5) * u), fs2,
                    A(place.Own ? UiKit.GOLD : UiKit.ACCENT_LINE, a), 1, 2, "bold");
        }

        // ------------------------------------------------------------------ why a button did nothing

        /// The word stands over its button, or where the first free place round it is; the next one takes its place. The button shows
        /// that the press did nothing, also where the word comes a moment after it.
        void ShortWord(string text, string id)
        {
            word = new ButtonWord { Text = text, Id = id, T = BUTTON_WORD_S };
            ShowPress(id, true);
        }

        void DrawButtonWord(ICanvas2D ci, double u)
        {
            if (word.T <= 0.0 || !ButtonVisible(word.Id))
                return;
            int fs = (int)(BUTTON_FS * u);
            if (word.For != size)
            {
                word.For = size;
                word.Plate = WordBeside(word.Id, HudDraw.TextWidth(ci, word.Text, fs, "bold") + BUTTON_PAD * 2.5 * u, fs + BUTTON_PAD * 1.5 * u, u);
            }
            double a = GMath.Clampf(word.T / PLATE_OUT_S, 0.0, 1.0);
            Said(word.Plate);
            ci.DrawRect(word.Plate, A(UiKit.INK, 0.92 * a));
            HudDraw.Text(ci, word.Text, word.Plate.center, fs, A(UiKit.TEXT, a), 1, 0, "bold");
        }

        // Over the button; moved half a plate towards the middle or the edge, beside it or under it where something is in the way.
        Rect WordBeside(string id, double wide, double high, double u)
        {
            GDict w = W(id);
            GVec2 c = HudLayout.Center(w, Vs);
            double r = HudLayout.Radius(w, Vs) + BUTTON_GAP * u;
            for (int k = 0; k < WORD_PLACES.Length; k++)
            {
                Rect at = TipBeside(WORD_PLACES[k], c, r, wide, high);
                if (TipFree(at, 0, u))
                    return at;
            }
            Rect over = TipBeside(1, c, r, wide, high);
            over.x = Mathf.Clamp(over.x, 0f, Mathf.Max(0f, size.x - over.width));
            over.y = Mathf.Max(over.y, 0f);
            return over;
        }

        static readonly int[] WORD_PLACES = { 1, 5, 7, 2, 3, 4, 0, 6, 8 };
    }
}
