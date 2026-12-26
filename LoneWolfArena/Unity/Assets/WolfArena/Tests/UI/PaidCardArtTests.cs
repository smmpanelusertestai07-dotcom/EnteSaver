// Tests only: Assets/WolfArena/Tests/UI/PaidCardArtTests.cs (EditMode, WolfArena.UI.Tests).
// PAID CUSTOM's drawings (RoomsScreen.PaidCards.cs DrawPaidRow and FitWords, RoomsScreen.List.cs DrawKindTab, RoomsScreen.Room.cs
// DrawPaidChip, PaidArt.DrawPaidIcon) against Goldens/Money/paid_rooms.json (make_paid_rooms.gd: Godot ran the game's own room_list.gd,
// room_page.gd and prize_banner.gd at the pin): the very same calls, one by one. Godot draws the mark in the middle of them; here it is
// an element of its own (PaidMark), so its call is taken out and compared with where that element stands and what it draws.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    [Category("Golden")]
    public sealed class PaidCardArtTests
    {
        const string PIN = "c3244975", REGENERATE = " (make Goldens/Money/paid_rooms.json again with make_paid_rooms.gd)";
        static Dictionary<string, object> golden;
        SmalluiServices services;
        readonly List<Object> made = new List<Object>();

        static Dictionary<string, object> G()
        {
            if (golden == null)
            {
                golden = OurLook.Coins(OurLook.Of(Golden.Obj(CanvasGolden.Load("Money", "paid_rooms.json"))));      // (in the game's own colours)
                Assert.That((string)golden["pin"], Is.EqualTo(PIN), "paid_rooms.json is main " + PIN + "'s" + REGENERATE);
            }
            return golden;
        }

        /// Godot's own measures of the texts it drew.
        sealed class Metrics : ITextMetrics
        {
            static Dictionary<string, object> At(string kind, int size)
            {
                if (Golden.Obj(G()["text_metrics"]).TryGetValue(kind, out object sizes)
                    && Golden.Obj(sizes).TryGetValue(size.ToString(CultureInfo.InvariantCulture), out object m))
                    return Golden.Obj(m);
                throw new AssertionException("Godot drew no text in \"" + kind + "\" at " + size + REGENERATE);
            }

            public float StringWidth(string fontKind, string text, int fontSize)
            {
                if (!Golden.Obj(At(fontKind, fontSize)["widths"]).TryGetValue(text, out object w))
                    throw new AssertionException("Godot measured no \"" + text + "\" in \"" + fontKind + "\" at " + fontSize + REGENERATE);
                return Golden.F(w);
            }

            public float Ascent(string fontKind, int fontSize) => Golden.F(At(fontKind, fontSize)["ascent"]);
            public float Descent(string fontKind, int fontSize) => Golden.F(At(fontKind, fontSize)["descent"]);
        }

        /// <summary>His measures, and the game's own of the words he drew in smaller letters (SmalluiGolden.InOurLetters).</summary>
        sealed class WithOurLetters : ITextMetrics
        {
            readonly ITextMetrics his = new Metrics(), own;
            readonly HashSet<string> ours;

            public WithOurLetters(UiFonts fonts, params string[] words)
            {
                own = new FontMetrics(fonts);
                ours = new HashSet<string>(words, System.StringComparer.Ordinal);
            }

            ITextMetrics Of(int fontSize) => fontSize == SmalluiGolden.LEAST ? own : his;

            public float StringWidth(string fontKind, string text, int fontSize) => (ours.Contains(text) ? Of(fontSize) : his).StringWidth(fontKind, text, fontSize);
            public float Ascent(string fontKind, int fontSize) => Of(fontSize).Ascent(fontKind, fontSize);
            public float Descent(string fontKind, int fontSize) => Of(fontSize).Descent(fontKind, fontSize);
        }

        static RecordingCanvas Canvas(Vector2 size) => new RecordingCanvas(new Metrics()) { Size = size };

        [SetUp]
        public void RegisterTheServices() => services = new SmalluiServices();

        [TearDown]
        public void DropTheServices()
        {
            foreach (Object o in made)
                Object.DestroyImmediate(o);
            made.Clear();
            services.Dispose();
        }

        /// The calls are Godot's but for the mark's, which is returned (where, how high, its glint's time).
        static (Vector2 Center, float Height, float Glint) AssertCalls(RecordingCanvas mine, object godot, string what)
        {
            var rest = new List<object>();
            Dictionary<string, object> mark = null;
            foreach (object o in Golden.List(godot))
            {
                Dictionary<string, object> call = Golden.Obj(o);
                if ((string)call["op"] != "paid_icon")
                {
                    rest.Add(o);
                    continue;
                }
                Assert.That(mark, Is.Null, what + ": one mark");
                mark = call;
            }
            SmalluiGolden.AssertCalls(mine.Calls, rest, what);
            return mark == null ? (Vector2.zero, 0f, 0f) : (CanvasGolden.V(mark["center"]), Golden.F(mark["height"]), Golden.F(mark["glint"]));
        }

        static float Glint(double phase) => (float)PrizeBannerRules.GlintAt((long)Golden.Num(G()["ticks"]), PrizeBannerRules.GLINT_S, phase);

        static void AssertColor(Color mine, object godot, string what)
        {
            Color g = CanvasGolden.C(godot);
            Assert.That(new[] { mine.r, mine.g, mine.b, mine.a }, Is.EqualTo(new[] { g.r, g.g, g.b, g.a }).Within(SmalluiGolden.TOLERANCE), what);
        }

        [Test]
        public void TheCardsMeasuresAreGodots()
        {
            Dictionary<string, object> c = Golden.Obj(G()["constants"]);
            Assert.That(RoomsScreen.PAID_ROW_H, Is.EqualTo(Golden.F(c["PAID_ROW_H"])), "PAID_ROW_H");
            Assert.That(RoomsScreen.PAID_JOIN_W, Is.EqualTo(Golden.F(c["PAID_JOIN_W"])), "PAID_JOIN_W");
            Assert.That(RoomsScreen.PAID_BTN_TOP, Is.EqualTo(Golden.F(c["PAID_BTN_TOP"])), "PAID_BTN_TOP");
            Assert.That(RoomsScreen.PAID_BTN_GAP, Is.EqualTo(Golden.F(c["PAID_BTN_GAP"])), "PAID_BTN_GAP");
            AssertColor(RoomsScreen.GOLD_DARK, c["GOLD_DARK"], "GOLD_DARK");
            AssertColor(RoomsScreen.GOLD_MID, c["GOLD_MID"], "GOLD_MID");
        }

        /// fit_words(): a text that fits is kept; else it is cut after the last whole word that fits with "…"; inside the first word, as
        /// fit() cuts, when even that is too long.
        [Test]
        public void FitWordsIsGodots()
        {
            RecordingCanvas ci = Canvas(new Vector2(100f, 100f));
            List<object> cases = Golden.List(G()["fit_words"]);
            Assert.That(cases.Count, Is.EqualTo(9));
            foreach (object o in cases)
            {
                List<object> f = Golden.List(o);
                Assert.That(RoomsScreen.FitWords(ci, (string)f[0], Golden.Num(f[1]), 15, "bold"), Is.EqualTo((string)f[2]), "\"" + (string)f[0] + "\" in " + Golden.F(f[1]));
            }
        }

        [Test]
        public void EachCardDrawsWhatGodotDrew()
        {
            List<object> draws = Golden.List(G()["card_draw"]);
            Assert.That(draws.Count, Is.EqualTo(12));
            long now = (long)Golden.Num(G()["unix_ms"]);
            foreach (object o in draws)
            {
                Dictionary<string, object> c = Golden.Obj(o);
                Vector2 size = CanvasGolden.V(c["size"]), icon = CanvasGolden.V(c["people_size"]);
                var people = new Texture2D((int)icon.x, (int)icon.y) { name = "v_player" };       // (the drawing reads its name and size)
                made.Add(people);
                var card = new GDict();
                foreach (KeyValuePair<string, object> kv in Golden.Obj(c["card"]))
                    card[kv.Key] = kv.Value;                                                     // (JSON numbers as doubles: GV reads them as Godot's int() does)
                string what = "draw_paid_row, " + (string)c["case"];
                RecordingCanvas rec = Canvas(size);
                RoomsScreen.DrawPaidRow(rec, size, card, people, ServerApi.LeftText(ServerApi.TimeLeft(card, now)), (bool)c["pressed"]);
                (Vector2 center, float height, float glint) = AssertCalls(rec, c["calls"], what);
                Assert.That((center, height), Is.EqualTo((new Vector2(70f, 72f), 88.8f)), what + ": the mark (where PaidListTests finds it)");
                Assert.That(glint, Is.EqualTo(Glint(Golden.I(c["at"]) * 0.9)).Within(1e-4f), what + ": its glint");
            }
        }

        [Test]
        public void TheTabsDrawWhatGodotDrew()
        {
            List<object> draws = Golden.List(G()["tab_draw"]);
            Assert.That(draws.Count, Is.EqualTo(4));
            foreach (object o in draws)
            {
                Dictionary<string, object> c = Golden.Obj(o);
                bool paid = (bool)c["paid"], on = (bool)c["on"];
                string what = (paid ? "PAID CUSTOM" : "CUSTOM ROOM") + (on ? ", its list shown" : "");
                RecordingCanvas rec = Canvas(CanvasGolden.V(c["size"]));
                RoomsScreen.DrawKindTab(rec, paid, on);
                (Vector2 center, float height, float glint) = AssertCalls(rec, OurLook.Plates(Golden.List(c["calls"])), what);
                Assert.That((center, height), Is.EqualTo(paid ? (new Vector2(32f, 28f), 34f) : (Vector2.zero, 0f)), what + ": the mark");
                Assert.That(glint, Is.EqualTo(paid ? Glint(0.4) : 0f).Within(1e-4f), what + ": its glint");
            }
        }

        [Test]
        public void TheEntryChipDrawsWhatGodotDrew()
        {
            List<object> draws = Golden.List(G()["chip_draw"]);
            Assert.That(draws.Count, Is.EqualTo(3));
            foreach (object o in draws)
            {
                Dictionary<string, object> c = Golden.Obj(o);
                long fee = Golden.I(c["fee"]), size = Golden.I(c["size"]);
                string what = "the ENTRY chip, " + fee + " coins, " + size + " a team, " + ((bool)c["paid"] ? "paid" : "not paid");
                // ENTRY and what is to do are in letters one can read (his: 16 and 15): from the same left end, to the same right end
                string entry = "ENTRY " + fee, says = (bool)c["paid"] ? "PAID" : "TAP TO PAY";
                var letters = new WithOurLetters(services.Fonts, entry, says);
                List<object> his = Golden.List(c["calls"]);
                foreach (object call in his)
                    if (Golden.Obj(call).TryGetValue("text", out object text))
                        SmalluiGolden.InOurLetters(Golden.Obj(call), new Metrics(), letters, (string)text == says ? 2 : 0);
                var rec = new RecordingCanvas(letters) { Size = new Vector2(300f, 60f) };
                RoomsScreen.DrawPaidChip(rec, rec.Size, fee, size, (bool)c["paid"]);
                (Vector2 center, float height, float glint) = AssertCalls(rec, OurLook.Plates(his), what);
                Assert.That((center, height), Is.EqualTo((new Vector2(28f, 31f), 38f)), what + ": the mark");
                Assert.That(glint, Is.EqualTo(Glint(0.0)).Within(1e-4f), what + ": its glint");
            }
        }

        /// On its host's page the ENTRY chip says AT START where a player's says PAID (not in Godot): nothing was taken from him yet.
        [Test]
        public void TheHostsEntryChipSaysWhenHisFeeIsTaken()
        {
            string Drawn(bool atStart)
            {
                var rec = new RecordingCanvas { Size = new Vector2(300f, 60f) };     // (words Godot never measured)
                RoomsScreen.DrawPaidChip(rec, rec.Size, 20, 1, true, atStart);
                return string.Join("|", rec.Calls.FindAll(c => c.Has("text")).ConvertAll(c => (string)c["text"]));
            }
            Assert.That(Drawn(false), Does.Contain("PAID").And.Not.Contain("AT START"));
            Assert.That(Drawn(true), Does.Contain("AT START").And.Not.Contain("PAID"));
        }

        /// The mark itself, at rest and through its glint.
        [Test]
        public void TheMarkDrawsWhatGodotDrew()
        {
            List<object> draws = Golden.List(G()["icon_draw"]);
            Assert.That(draws.Count, Is.EqualTo(8));
            foreach (object o in draws)
            {
                Dictionary<string, object> c = Golden.Obj(o);
                RecordingCanvas rec = Canvas(new Vector2(140f, 146f));
                PaidArt.DrawPaidIcon(rec, CanvasGolden.V(c["center"]), Golden.F(c["height"]), Golden.F(c["glint"]));
                AssertCalls(rec, c["calls"], "draw_paid_icon, " + Golden.F(c["glint"]) + " s into its glint");
            }
        }
    }
}
