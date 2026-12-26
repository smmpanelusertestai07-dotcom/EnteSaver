// The HUD's DUO / SQUAD layer (hud lane): HudTeam against a stand-in team arena that has only the team arena's read
// API (FakeTeamArena), as tests/team_hud_unit.gd's _test_rows_and_revive and _test_geometry (the minimap's teammates
// too), and the layer on the HUD: its list, tags, markers, bars, REVIVE and NEXT drawn and tapped, the panels taking
// the taps over it, the prep's match-up.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudTeamTests
    {
        /// Half an em a letter: widths without fonts.
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        /// The bold font's widest letter as wide as it is (0.807 em), every other half an em.
        sealed class WideW : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize)
            {
                float w = 0f;
                foreach (char c in text)
                    w += fontSize * (c == 'W' ? 0.807f : 0.5f);
                return w;
            }

            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);

        ScriptedTouchSource source;
        HUD hud;
        FakeKitControls player;
        FakeTeamArena arena;
        readonly List<FakeTeamFighter> slots = new List<FakeTeamFighter>();

        /// A SQUAD stand-in (team_hud_unit.gd _squad): the player and three teammates (one knocked, one out, one left),
        /// four enemies.
        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            source = new ScriptedTouchSource();
            hud = HUD.Create(null, source, false);
            hud.Size = new Vector2(1280f, 720f);
            hud.Game = new GameState(new NoFiles(), null, null, null);
            hud.ReloadLayout();
            arena = new FakeTeamArena { TeamSizeNow = 4 };
            slots.Clear();
            for (int i = 0; i < 8; i++)
            {
                var f = new FakeTeamFighter { Name = "P" + GV.Str(i), TeamNow = i < 4 ? 0 : 1 };
                slots.Add(f);
                (i < 4 ? arena.Blue : arena.Orange).Add(f);
            }
            slots[1].KnockedNow = true;
            slots[1].KnockHpNow = (float)(HudTeam.KNOCK_HP * 0.5);
            slots[2].AliveNow = false;
            arena.StatusNow[slots[3]] = "left";
            slots[0].HpNow = 100f;
            slots[0].Me = true;
            player = new FakeKitControls { FighterNow = slots[0] };
            hud.Bind(player, arena);
            hud.Team.Metrics = new RecordingCanvas(new HalfEm());
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            HudLayout.Inset = GVec2.ZERO;
        }

        void Frame(float delta = 1f / 60f)
        {
            hud.PollTouches(Space);
            hud.Process(delta);
        }

        void Tap(Vector2 at)
        {
            source.Down(0, Space.ToScreen(at));
            Frame();
            source.Up(0);
            Frame();
        }

        static List<string> Texts(System.Action<ICanvas2D> draw)
        {
            var canvas = new RecordingCanvas(new HalfEm());
            draw(canvas);
            var texts = new List<string>();
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_string")
                    texts.Add((string)c["text"]);
            return texts;
        }

        static string Words(IReadOnlyList<TextPart> parts)
        {
            string s = "";
            foreach (TextPart p in parts)
                s += p.Text;
            return s;
        }

        static int Count(List<string> texts, string t) => texts.FindAll(x => x == t).Count;

        /// A camera rendering 1280 x 720 at `at`, looking along Unity's +z (Godot's -z), as the player's.
        internal static Camera MakeCamera(Vector3 at, out RenderTexture rt)
        {
            var go = new GameObject("HudTeamTestCamera");
            go.transform.position = at;
            Camera cam = go.AddComponent<Camera>();
            rt = new RenderTexture(1280, 720, 16);
            cam.targetTexture = rt;
            return cam;
        }

        internal static void Drop(Camera cam, RenderTexture rt)
        {
            cam.targetTexture = null;
            Object.DestroyImmediate(cam.gameObject);
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        // ------------------------------------------------------------------ the score strip's men

        static Rect BoxOf(Vector2[] pts)
        {
            Vector2 a = pts[0], b = pts[0];
            foreach (Vector2 p in pts)
                (a, b) = (Vector2.Min(a, p), Vector2.Max(b, p));
            return new Rect(a, b - a);
        }

        /// A side's men as the strip shows them, from the clock outwards, and where each piece stands.
        List<(string how, Rect box)> Men(bool ours)
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            Rect strip = HUD.ScoreStrip(hud.Size, 720.0);
            var men = new List<(string, Rect)>();
            foreach (CanvasCall c in canvas.Calls)
            {
                bool full = c.Op == "draw_colored_polygon", line = c.Op == "draw_polyline";
                if (!full && !line || !(c["points"] is Vector2[] p) || p.Length != (full ? 5 : 6))
                    continue;
                Rect box = BoxOf(p);
                if (box.height > 12f || !strip.Contains(box.center) || box.center.x < strip.center.x != ours)
                    continue;
                var col = (Color)c["color"];
                men.Add((line ? "down" : col.a < 0.5f ? "out" : col.g > 0.85f ? "lit" : Apart(col, ours ? HudDraw.BLUE : HudDraw.ORANGE) < 0.01f ? "up" : "?", box));
            }
            men.Sort((a, b) => Mathf.Abs(a.Item2.center.x - strip.center.x).CompareTo(Mathf.Abs(b.Item2.center.x - strip.center.x)));
            return men;
        }

        static string How(List<(string how, Rect box)> men) => string.Join(" ", men.ConvertAll(m => m.how));

        [Test]
        public void EachManIsAPieceOfHisSidesLine()
        {
            Frame();
            Assert.That(How(Men(true)), Is.EqualTo("up down out out"), "one stands, one is down, one is out and one left");
            Assert.That(How(Men(false)), Is.EqualTo("up up up up"));
            slots[4].KnockedNow = true;
            Frame();
            Assert.That(How(Men(false)), Is.EqualTo("up up up lit"), "the picture in which he falls: who stands stays next to the clock");
            for (int i = 0; i < 20; i++)
                Frame();
            Assert.That(How(Men(false)), Is.EqualTo("up up up down"));
            slots[4].KnockedNow = false;
            Frame();
            Assert.That(How(Men(false)), Is.EqualTo("up up up up"), "helped up");
        }

        [TestCase(1280f, 5)]
        [TestCase(1600f, 5)]
        [TestCase(1280f, 7)]
        public void TheMenStandUnderTheDropsOutsideTheTabs(float w, int goal)
        {
            hud.Size = new Vector2(w, 720f);
            arena.RoundsToWinNow = goal;
            Frame();
            Rect strip = HUD.ScoreStrip(hud.Size, 720.0);
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            foreach (bool ours in new[] { true, false })
            {
                List<(string how, Rect box)> men = Men(ours);
                Assert.That(men.Count, Is.EqualTo(4));
                for (int i = 0; i < men.Count; i++)
                {
                    Rect box = men[i].box;
                    Assert.That(box.width, Is.InRange(w < 1400f ? 10f : 15f, 28f), "wide enough to count (at 16:9 the plate is at its narrowest)");
                    Assert.That(box.xMin > strip.xMin + 4f && box.xMax < strip.xMax - 4f && box.yMax < strip.yMax - 3f, "inside the plate");
                    if (i > 0)
                        Assert.That(box.Overlaps(men[i - 1].box), Is.False, "a gap between two");
                    foreach (CanvasCall c in canvas.Calls)
                        if (c.Op == "draw_polyline" && c["points"] is Vector2[] p && p.Length > 12 && strip.Overlaps(BoxOf(p)))
                            Assert.That(box.Overlaps(BoxOf(p)), Is.False, "clear of the drops");
                        else if (c.Op == "draw_colored_polygon" && c["points"] is Vector2[] q && q.Length == 5 && strip.Contains(BoxOf(q).center) &&
                                 BoxOf(q).height > 20f && BoxOf(q).width < 60f)
                            Assert.That(box.Overlaps(BoxOf(q)), Is.False, "clear of the tabs");
                }
            }
        }

        /// Under the small map stands when the water comes, how long it rises and that the hall is full, in one word and a time.
        [TestCase("stationary", 1, 19f, "FLOOD IN  0:19")]
        [TestCase("shrinking", 2, 49f, "FLOOD RISING  0:49")]
        [TestCase("closed", 2, 0f, "FLOOD FULL")]
        [TestCase("stationary", 2, 49f, "NO FLOOD")]         // (a room without it)
        public void TheStripUnderTheMapSaysWhatTheFloodDoes(string zone, int stage, float left, string line)
        {
            arena.ZoneStateNow = zone;
            arena.StageNow = stage;
            arena.ZoneNextNow = left;
            Assert.That(string.Concat(Texts(hud.DrawOn)), Does.Contain(line));
        }

        // ------------------------------------------------------------------ the last man of a side

        [Test]
        public void TheLastManIsToldOnceUnderTheStripAndWaitsForAKillsBadge()
        {
            bool Told(string word) => Texts(hud.DrawOn).Contains(word);

            Frame();                                    // (P1 is down, P2 out, P3 left)
            Frame(0.1f);                                // (the line comes in softly)
            Assert.That(Told("ALONE: ") && Told("1 AGAINST 4"));
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_string" && (string)c["text"] == "1 AGAINST 4")
                    Assert.That(((Vector2)c["pos"]).y, Is.GreaterThan(HUD.ScoreStrip(hud.Size, 720.0).yMax + 4f).And.LessThan(130f), "under the strip");
            for (int i = 0; i < 100; i++)
                Frame();
            Assert.That(Told("ALONE: "), Is.False, "for " + ScorePlate.LAST_MAN_S + " s");
            arena.RoundNow = 2;
            hud.KillBanner("P4", false);
            Frame();
            Assert.That(Told("ALONE: "), Is.False, "the badge stands in its place");
            for (int i = 0; i < 150 && hud.BannerKind() != ""; i++)
                Frame();
            Frame(0.1f);
            Assert.That(Told("ALONE: "), "after it");
            slots[1].KnockedNow = false;
            Frame();
            Assert.That(Told("ALONE: "), Is.False, "helped up: two stand");
            slots[4].AliveNow = slots[5].AliveNow = slots[6].AliveNow = false;
            Frame();
            Frame(0.1f);
            Assert.That(Told("ONE LEFT"), "their last man");
            arena.PhaseNow = 3;
            Frame();
            Assert.That(Told("ONE LEFT"), Is.False, "over");
        }

        // ------------------------------------------------------------------ how I fell

        static GDict Fall(string cause, string name, string gun, string id, long damage) =>
            new GDict { ["cause"] = cause, ["name"] = name, ["gun"] = gun, ["gun_id"] = id, ["damage"] = damage };

        [Test]
        public void OutOfATeamsRoundACardTellsWhoTookMeDownAndWhoFinishedMe()
        {
            GDict fall = Fall("gun", "P4", "MP40", "smg", 25L);
            fall["knock"] = Fall("gun", "P5", "M4A1", "ar", 125L);
            arena.EliminatedByNow = fall;
            Assert.That(Texts(hud.DrawOn), Has.No.Member("FINISHED"), "he is up");
            slots[0].AliveNow = player.AliveNow = false;
            List<string> texts = Texts(hud.DrawOn);
            Assert.That(texts, Is.SupersetOf(new[] { "KNOCKED", "P5", "125", "FINISHED", "P4", "25" }));
            Assert.That(texts.IndexOf("KNOCKED"), Is.LessThan(texts.IndexOf("FINISHED")), "in this order");
            arena.PhaseNow = 3;
            Assert.That(Texts(hud.DrawOn), Has.Member("FINISHED"), "until the next round");
            arena.PhaseNow = 0;
            Assert.That(Texts(hud.DrawOn), Has.No.Member("FINISHED"));
            arena.PhaseNow = 1;
            arena.EliminatedByNow = Fall("zone", "", "", "", 0L);
            texts = Texts(hud.DrawOn);
            Assert.That(texts, Has.Member("THE FLOOD").And.No.Member("KNOCKED"), "one row where he went at once");
            fall = Fall("bleed", "", "", "", 0L);
            fall["knock"] = Fall("frag", "P5", "FRAG", "", 110L);
            arena.EliminatedByNow = fall;
            Assert.That(Texts(hud.DrawOn), Is.SupersetOf(new[] { "KNOCKED", "P5", "BLED OUT", "NO HELP IN TIME" }));
        }

        [TestCase(1280f)]
        [TestCase(1600f)]
        public void TheCardStandsClearOfTheListAndOfNext(float w)
        {
            hud.Size = new Vector2(w, 720f);
            slots[0].AliveNow = player.AliveNow = false;
            slots[2].AliveNow = true;
            arena.SpectatedNow = slots[1];
            Frame();
            Rect card = hud.FallCardRect(new RecordingCanvas(new HalfEm()), hud.Size, 720.0, true);
            Assert.That(card.xMin >= 0f && card.yMax <= 720f && card.height > 60f && card.width > 240f, card.ToString());
            Assert.That(card.Overlaps(hud.Team.PanelRect()), Is.False, "the team's list");
            hud.Team.SpectateRects(out Rect plate, out Rect next);
            Assert.That(card.Overlaps(plate) || card.Overlaps(next), Is.False, "SPECTATING and NEXT");
        }

        /// Out of the round nothing is left at the foot of the screen but the card of how the player fell: there, and not over the man whom
        /// he watches, stand the watched one's name and NEXT.
        [TestCase(1280f, 720f, "Asha")]
        [TestCase(1600f, 720f, "Asha")]
        [TestCase(1600f, 720f, "Abcdefghijklmnop")]
        [TestCase(1280f, 720f, "Abcdefghijklmnop")]
        [TestCase(960f, 720f, "Asha")]
        public void WhomIWatchStandsAtTheFootOfTheScreen(float w, float h, string name)
        {
            hud.Size = new Vector2(w, h);
            slots[1].Name = name;
            slots[0].AliveNow = player.AliveNow = false;
            slots[2].AliveNow = true;
            arena.SpectatedNow = slots[1];
            Frame();
            var canvas = new RecordingCanvas(new HalfEm());
            Rect card = hud.FallCardRect(canvas, hud.Size, 720.0, true);
            foreach (bool two in new[] { true, false })
            {
                slots[2].AliveNow = two;
                Assert.That(hud.Team.NextShown(), Is.EqualTo(two));
                hud.Team.SpectateRects(out Rect plate, out Rect next);
                Rect all = two ? Rect.MinMaxRect(plate.xMin, plate.yMin, next.xMax, plate.yMax) : plate;
                Assert.That(all.yMin, Is.GreaterThan(h * HUD.FEED_Y[0] + 14f), "under the newest kill line");
                Assert.That(all.yMax, Is.InRange(h * 0.93f, h - 8f));
                Assert.That(all.Overlaps(card), Is.False, "beside the card of how he fell");
                Assert.That(all.xMin >= 0f && all.xMax <= w, all.ToString());
                if (w >= h * 1.7f)
                    Assert.That(all.center.x, Is.EqualTo(w * 0.5f).Within(0.5f), "in the middle");
                if (!two)
                    Assert.That(next.width, Is.EqualTo(0f), "no place is kept for a button that is not there");
            }
        }

        // ------------------------------------------------------------------ who beat me (the 1 vs 1 has a card for it: HudInfoTests)

        [TestCase("Rex", "AR", "REX")]
        [TestCase("ZONE", "", "THE FLOOD")]        // (nobody's: the arena names the cause in the killer's place, without a gun)
        [TestCase("FALL", "", "A FALL")]
        [TestCase("SELF", "", "YOUR OWN FRAG")]
        public void WhenIFallInATeamFightTheBadgeNamesWhoBeatMe(string killer, string gun, string named)
        {
            slots[0].Name = "Asha";
            hud.AddTeamFeed("Rex", false, "P1", true, "AR", "", false, false);
            hud.AddTeamFeed("Rex", false, "Asha", true, "AR", "", false, false);       // (a mate of the same name)
            Assert.That(hud.BannerKind(), Is.EqualTo(""), "a mate falls");
            slots[0].AliveNow = player.AliveNow = false;
            hud.AddTeamFeed(killer, false, "Asha", true, gun, "", false, false);
            Assert.That(hud.KillFeed[0].Life, Is.EqualTo(HUD.FEED_LIFE), "its line stays no longer than the others");
            hud.Process(0.25f);
            Assert.That(hud.BannerKind(), Is.EqualTo(""), "the card at the lower left may still come");
            hud.Process(0.1f);
            Assert.That(hud.BannerKind(), Is.EqualTo("beaten"), "it did not");
            hud.Process(0.3f);
            List<string> texts = Texts(hud.DrawOn);
            CollectionAssert.IsSubsetOf(new[] { HUD.BEATEN_BY, named }, texts);
            hud.AddTeamFeed("Kite", false, "Asha", true, "AR", "", false, false);
            CollectionAssert.DoesNotContain(Texts(hud.DrawOn), "KITE", "told once a round");
            hud.Process((float)HUD.KILL_BANNER_TIME);
            Assert.That(hud.BannerKind(), Is.EqualTo(""));
        }

        /// Where the card of my fall comes, it alone tells who did it: it slides in from the left, and the row with the name is lit at
        /// first. The plate at the top does not say it again.
        [Test]
        public void MyFallIsToldOnceByItsCard()
        {
            slots[0].Name = "Asha";
            slots[0].AliveNow = player.AliveNow = false;
            hud.AddTeamFeed("Rex", false, "Asha", true, "AR", "", false, false);
            arena.EliminatedByNow = new GDict { ["cause"] = "gun", ["name"] = "Rex", ["gun"] = "AR", ["gun_id"] = "ar", ["damage"] = 120L };
            var lefts = new List<float>();
            var lit = new List<bool>();
            for (int i = 0; i < 60; i++)
            {
                hud.Process(1f / 60f);
                var canvas = new RecordingCanvas(new HalfEm());
                hud.DrawOn(canvas);
                Assert.That(Texts(hud.DrawOn), Has.No.Member(HUD.BEATEN_BY), "picture " + i);
                Rect card = hud.FallCardRect(canvas, hud.Size, 720.0, false);
                CanvasCall plate = canvas.Calls.Find(c => c.Op == "draw_rect" && Mathf.Abs(((Rect)c["rect"]).width - card.width) < 0.1f
                    && Mathf.Abs(((Rect)c["rect"]).height - card.height) < 0.1f);
                Assert.That(plate, Is.Not.Null, "the card, picture " + i);
                lefts.Add(((Rect)plate["rect"]).x - card.x);
                lit.Add(canvas.Calls.Exists(c => c.Op == "draw_rect" && ((Color)c["color"]).a > 0.3f && ((Color)c["color"]).a < 0.4f
                    && Mathf.Abs(((Color)c["color"]).r - UiKit.DANGER.r) < 0.01f && Mathf.Abs(((Rect)c["rect"]).width - card.width) < 0.1f));
            }
            Assert.That(lefts[0], Is.InRange(-30f, -5f), "it comes from the left");
            Assert.That(lefts[12], Is.EqualTo(0f).Within(0.01f), "in 0.18 s");
            Assert.That(lit[0] && lit[28], "the row of who did it");
            Assert.That(lit[40] || lit[59], Is.False, "no longer than 0.6 s");
        }

        /// The words of the fight do not stay over the picture of my own fall; what is told about the match, with its second line, does.
        [Test]
        public void MyFallTakesTheFightsWordsFromTheMiddle()
        {
            const string LEFT = "RAVI LEFT";
            void Alive(bool now)
            {
                slots[0].AliveNow = player.AliveNow = now;
                Frame(0.1f);
            }
            Alive(true);
            hud.ShowCenter(LEFT, 1.6f, null, 64);
            Frame(0.1f);
            Assert.That(Texts(hud.DrawOn), Has.Member(LEFT));
            Alive(false);
            Assert.That(Texts(hud.DrawOn), Has.No.Member(LEFT));
            hud.ShowCenter(LEFT, 1.6f, null, 64);
            Frame(0.1f);
            Assert.That(Texts(hud.DrawOn), Has.Member(LEFT), "while he watches a mate it is news to him too");
            Alive(true);
            hud.ShowCenter("OPPONENT LEFT", 2.5f, null, 80, "YOU WIN");
            Alive(false);
            Assert.That(Texts(hud.DrawOn), Has.Member("OPPONENT LEFT").And.Member("YOU WIN"));
        }

        /// Where nobody did it the kill line has the words of the rest of the game: the flood, a fall. (The arena names the cause in the
        /// killer's place, without a gun.) A player who calls himself so keeps his name.
        [TestCase("ZONE", "", "", "THE FLOOD  Eliminated  Kite")]
        [TestCase("ZONE", "", "KNOCKED", "THE FLOOD  Knocked  Kite")]
        [TestCase("FALL", "", "", "A FALL  Eliminated  Kite")]
        [TestCase("ZONE", "AR", "", "ZONE  Eliminated  Kite  (AR)")]
        public void TheKillLineSaysTheFloodWhereNobodyDidIt(string killer, string gun, string verb, string line)
        {
            hud.AddTeamFeed(killer, false, "Kite", true, gun, "", false, false, verb);
            Assert.That(Words(hud.KillFeed[0].Parts), Is.EqualTo(line));
        }

        /// The team's lines go after three seconds and a half, my own fall's too (its card says who did it); what I did myself stays for five.
        [Test]
        public void MyOwnLinesOfTheFeedStayLonger()
        {
            slots[0].Name = "Asha";
            hud.AddTeamFeed("Rex", false, "P1", true, "AR", "", false, false);
            Assert.That(hud.KillFeed[0].Life, Is.EqualTo(3.5));
            hud.AddTeamFeed("Asha", true, "Rex", false, "AR", "", false, true);
            Assert.That(hud.KillFeed[0].Life, Is.EqualTo(5.0), "my kill");
            slots[0].AliveNow = player.AliveNow = false;
            hud.AddTeamFeed("Kite", false, "Asha", true, "AR", "", false, false);
            Assert.That(hud.KillFeed[0].Life, Is.EqualTo(3.5), "my fall");
            hud.Process(3.6f);
            Assert.That(hud.KillFeed.Count, Is.EqualTo(1), "the mate's line and my fall's are gone");
            hud.Process(1.5f);
            Assert.That(hud.KillFeed.Count, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------ team_hud_unit.gd _test_rows_and_revive

        [Test]
        public void OnlyATeamArenaWithMoreThanOneATeamGetsTheLayer()
        {
            Assert.That(HudTeam.Wanted(new FakeArena()), Is.False, "a 1 vs 1 arena (no team_size) gets no HudTeam");
            Assert.That(HudTeam.Wanted(null), Is.False);
            Assert.That(HudTeam.Wanted(arena), Is.True, "a team arena with 4 a team gets HudTeam");
            arena.TeamSizeNow = 1;
            Assert.That(HudTeam.Wanted(arena), Is.False, "team_size 1 gets no HudTeam");
            Assert.That(hud.Team, Is.Not.Null, "the HUD bound to the SQUAD arena has the layer");
            Assert.That(hud.FeedLines, Is.EqualTo(3), "the team feed keeps three lines");
            hud.Bind(player, new FakeArena());
            Assert.That(hud.Team, Is.Null, "bound to a 1 vs 1 arena: none");
            Assert.That(hud.FeedLines, Is.EqualTo(2));
        }

        /// His own name is the same light teal in the list and on the scoreboard, everybody else's in both is not.
        [Test]
        public void MyOwnNameHasOneColourInTheListAndOnTheScoreboard()
        {
            Color Of(System.Action<ICanvas2D> draw, string name)
            {
                var canvas = new RecordingCanvas(new HalfEm());
                draw(canvas);
                var c = (Color)canvas.Calls.Find(x => x.Op == "draw_string" && (string)x["text"] == name)["modulate"];
                return new Color(c.r, c.g, c.b);
            }

            slots[1].KnockedNow = false;
            Color mine = Of(hud.Team.DrawOn, "P0"), mates = Of(hud.Team.DrawOn, "P1");
            Assert.That(mine, Is.EqualTo(new Color(UiKit.ACCENT_LINE.r, UiKit.ACCENT_LINE.g, UiKit.ACCENT_LINE.b)), "the list");
            for (int i = 0; i < 2; i++)
                arena.Rows.Add(new GDict { ["name"] = "P" + GV.Str(i), ["me"] = i == 0, ["ally"] = true, ["status"] = "up", ["hp"] = 200L });
            Tap(hud.ScoreRect().center);
            Frame(0.3f);
            Assert.That((Of(hud.Panels.DrawOn, "P0"), Of(hud.Panels.DrawOn, "P1")), Is.EqualTo((mine, mates)), "the scoreboard");
            Assert.That(mates, Is.Not.EqualTo(mine));
        }

        [Test]
        public void TheRowsTheReviveAndTheSpectatingFollowTheArena()
        {
            HudTeam ht = hud.Team;
            IReadOnlyList<HudTeam.Row> rows = ht.TeamRows();
            Assert.That(rows.Count, Is.EqualTo(4), "the panel lists the four of the team");
            Assert.That(rows[0].N == 1 && rows[3].N == 4 && rows[0].Me && !rows[1].Me, Is.True, "badges 1..4 in slot order, the player first");
            Assert.That(rows[0].Status, Is.EqualTo("up"));
            Assert.That(rows[0].Hp, Is.EqualTo(0.5).Within(1e-6), "an UP row has its HP");
            Assert.That(rows[1].Status, Is.EqualTo("knocked"));
            Assert.That(rows[1].Bleed, Is.EqualTo(0.5).Within(1e-6));
            Assert.That(rows[1].Revive, Is.LessThan(0.0), "a KNOCKED row has its bleed-out bar, no revive yet");
            Assert.That(rows[2].Status, Is.EqualTo("out"));
            Assert.That(rows[2].Hp, Is.EqualTo(0.0), "an OUT row is empty");
            Assert.That(rows[3].Status, Is.EqualTo("left"), "a member who left reads LEFT");
            arena.ReviveNow[slots[1]] = 0.4f;
            Assert.That(ht.TeamRows()[1].Revive, Is.EqualTo(0.4).Within(1e-6), "a revive in progress shows on the knocked row");
            Assert.That(ht.Badge(slots[2]), Is.EqualTo(3));
            Assert.That(ht.Badge(slots[5]), Is.EqualTo(0), "an enemy has no badge");
            // REVIVE only with a candidate, never while knocked or after the match.
            Assert.That(ht.ReviveShown(), Is.False, "no REVIVE without a candidate");
            arena.Candidate = slots[1];
            Assert.That(ht.ReviveShown(), Is.True);
            Assert.That(ht.ReviveTarget(), Is.SameAs(slots[1]), "REVIVE shows with a knocked teammate in reach");
            slots[0].KnockedNow = true;
            Assert.That(ht.ReviveShown(), Is.False, "a knocked player gets no REVIVE");
            slots[0].KnockedNow = false;
            hud.MatchOver = true;
            Assert.That(ht.ReviveShown(), Is.False, "no REVIVE once the match is over");
            hud.MatchOver = false;
            arena.Candidate = null;
            slots[0].RevivingNow = slots[1];
            Assert.That(ht.ReviveShown(), Is.True);
            Assert.That(ht.Reviving(), Is.SameAs(slots[1]), "REVIVE stays (as STOP with its ring) while reviving");
            Assert.That(ht.ReviverOf(slots[1]), Is.SameAs(slots[0]), "the knocked teammate knows who revives them");
            slots[0].RevivingNow = null;
            // Spectating: only once out; NEXT only on a teammate.
            Assert.That(ht.Spectated(), Is.Null, "nobody to spectate while the player is in the round");
            slots[0].AliveNow = false;
            arena.SpectatedNow = slots[1];
            Assert.That(ht.Spectated(), Is.SameAs(slots[1]));
            Assert.That(ht.NextShown(), Is.False, "nobody else of the team stands: it would lead nowhere");
            slots[2].AliveNow = true;
            Assert.That(ht.NextShown(), Is.True, "out: SPECTATING the teammate, with NEXT to the other one");
            slots[2].KnockedNow = true;
            Assert.That(ht.NextShown(), Is.False, "one who lies there is not watched");
            slots[2].KnockedNow = false;
            arena.SpectatedNow = slots[6];
            Assert.That(ht.Spectated(), Is.SameAs(slots[6]));
            Assert.That(ht.NextShown(), Is.False, "following an enemy (nobody of the team UP): no NEXT");
        }

        // ------------------------------------------------------------------ team_hud_unit.gd _test_geometry

        [Test]
        public void TheMarkersPinToTheEdgeAndTheFreeSpotKeepsClear()
        {
            var vs = new Vector2(1280f, 720f);
            Vector2 on = HudTeam.EdgePoint(new Vector2(400f, 300f), false, vs, HudTeam.EDGE_MARGIN, out bool edge);
            Assert.That(edge, Is.False);
            Assert.That(on, Is.EqualTo(new Vector2(400f, 300f)), "a knocked teammate in view: the marker on them");
            Vector2 right = HudTeam.EdgePoint(new Vector2(1900f, 360f), false, vs, HudTeam.EDGE_MARGIN, out edge);
            Assert.That(edge, Is.True);
            Assert.That(right.x, Is.EqualTo(1280f - 46f).Within(1e-3));
            Assert.That(right.y, Is.EqualTo(360f).Within(1e-3), "off screen to the right: pinned to the right edge");
            Vector2 back = HudTeam.EdgePoint(new Vector2(700f, 300f), true, vs, HudTeam.EDGE_MARGIN, out edge);
            var inside = new Rect(new Vector2(45f, 45f), vs - new Vector2(90f, 90f));
            Assert.That(edge && inside.Contains(back), Is.True);
            Assert.That(Mathf.Approximately(back.y, 720f - 46f) || Mathf.Approximately(back.x, 46f) || Mathf.Approximately(back.x, 1280f - 46f),
                Is.True, "behind the camera: pinned to an edge, never in the middle");
            Vector2 corner = HudTeam.EdgePoint(new Vector2(-500f, -400f), false, vs, HudTeam.EDGE_MARGIN, out _);
            Assert.That(inside.Contains(corner), Is.True, "far off at a corner: kept on screen");
            var blocked = new List<Rect> { new Rect(0f, 0f, 100f, 100f) };
            var cands = new List<Rect> { new Rect(50f, 50f, 40f, 40f), new Rect(200f, 50f, 40f, 40f) };
            Assert.That(HudTeam.FreeSpot(cands, blocked), Is.EqualTo(cands[1]), "a free spot beats a covered one");
        }

        /// The words of the signs over the mates, each with where it stands.
        List<(string text, Vector2 at)> Signs()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.Team.DrawSignsOn(canvas);
            var words = new List<(string, Vector2)>();
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_string")
                    words.Add(((string)c["text"], (Vector2)c["pos"]));
            return words;
        }

        void WithCamera(System.Action test)
        {
            Camera cam = MakeCamera(new Vector3(0f, 1.6f, 0f), out RenderTexture rt);
            try
            {
                player.CameraNow = cam;
                test();
            }
            finally
            {
                player.CameraNow = null;
                Drop(cam, rt);
            }
        }

        void AllUp()
        {
            arena.StatusNow.Clear();
            for (int i = 1; i < 4; i++)
            {
                slots[i].AliveNow = true;
                slots[i].KnockedNow = false;
                slots[i].At = new Vector3(400f, 0f, 400f);
            }
        }

        [Test]
        public void AMateHasHisNumberAndHisMetresAndFromSixMetresOnHisName() => WithCamera(() =>
        {
            AllUp();
            slots[3].At = new Vector3(0f, 0f, 10f);
            List<(string text, Vector2 at)> far = Signs();
            Assert.That(far.ConvertAll(w => w.text), Is.SupersetOf(new[] { "4", "10 M", "P3" }));
            Assert.That(far.Find(w => w.text == "P3").at.y, Is.LessThan(far.Find(w => w.text == "10 M").at.y), "the name over the plate");
            slots[3].At = new Vector3(0f, 0f, 5f);
            List<string> near = Signs().ConvertAll(w => w.text);
            Assert.That(near, Is.SupersetOf(new[] { "4", "5 M" }));
            Assert.That(near, Has.No.Member("P3"), "so near he is known without his name");
        });

        [Test]
        public void AMateOutOfViewStandsAtTheEdgeClearOfTheMapTheListAndTheScore() => WithCamera(() =>
        {
            foreach (Vector3 at in new[] { new Vector3(0f, 0f, -20f), new Vector3(-20f, 0f, 1f), new Vector3(20f, 0f, 1f), new Vector3(-16f, 9f, 12f) })
            {
                AllUp();
                slots[2].At = at;
                Vector2 there = Signs().Find(w => w.text == "20 M" || w.text == "22 M").at;
                Assert.That(there, Is.Not.EqualTo(Vector2.zero), at + ": he has his metres there");
                Assert.That(there.x < 130f || there.x > 1150f || there.y > 540f || there.y < 130f, at + ": at the edge, " + there);
                Assert.That(hud.Team.PanelRect().Contains(there), Is.False, at.ToString());
                Assert.That(HUD.ScoreStrip(hud.Size, 720.0).Contains(there), Is.False, at.ToString());
                GRect2 m = HudLayout.MinimapRect((GDict)hud.Layout["minimap"], new GVec2(1280f, 720f));
                Assert.That(new Rect(m.position.x, m.position.y, m.size.x, m.size.y).Contains(there), Is.False, at.ToString());
                Assert.That(Signs().ConvertAll(w => w.text), Has.No.Member("P2"), "no name at the edge");
            }
        });

        [Test]
        public void AKnockedMatesMarkerCountsTheSecondsHeHasLeft() => WithCamera(() =>
        {
            AllUp();
            slots[1].KnockedNow = true;
            slots[1].KnockHpNow = 50f;
            slots[1].At = new Vector3(1f, 0f, 12f);
            Assert.That(Signs().ConvertAll(w => w.text), Is.EquivalentTo(new[] { "15", "P1", "2", "12 M", "3", "4", "566 M", "566 M" }));
            slots[3].RevivingNow = slots[1];
            arena.ReviveNow[slots[1]] = 0.5f;
            List<string> helped = Signs().ConvertAll(w => w.text);
            Assert.That(helped, Has.Member("2").And.Member("P1"));
            Assert.That(helped.FindAll(t => t == "4").Count, Is.EqualTo(2), "his helper's number beside the ring");
        });

        /// In the flood his life runs out several times as fast, the faster the longer he lies there: no seconds are said that are not
        /// true, the waves stand in their place.
        [Test]
        public void OneWhoLiesInTheFloodHasTheWavesOverHimAndNoSeconds() => WithCamera(() =>
        {
            AllUp();
            slots[1].KnockedNow = true;
            slots[1].KnockHpNow = 50f;
            slots[1].At = new Vector3(1f, 0f, 12f);
            Assert.That(Waves(), Is.EqualTo(0));
            arena.InZoneNow = false;
            Assert.That(Signs().ConvertAll(w => w.text), Has.No.Member("15").And.Member("P1").And.Member("12 M"));
            Assert.That(Waves(), Is.EqualTo(1));
            slots[3].RevivingNow = slots[1];
            arena.ReviveNow[slots[1]] = 0.5f;
            Assert.That(Waves(), Is.EqualTo(0), "his helper's seconds are true");
        });

        int Waves()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.Team.DrawSignsOn(canvas);
            return canvas.Calls.FindAll(c => c.Op == "draw_texture_rect" && c["texture"] is Texture t && t.name == "v_zone").Count;
        }

        [Test]
        public void SignsOfMatesWhoStandTogetherDoNotLieOnEachOther() => WithCamera(() =>
        {
            AllUp();
            for (int i = 1; i < 4; i++)
                slots[i].At = new Vector3(0.1f * i, 0f, 9f + 2f * i);
            List<(string text, Vector2 at)> words = Signs().FindAll(w => w.text.EndsWith(" M"));
            Assert.That(words.Count, Is.EqualTo(3));
            words.Sort((a, b) => a.at.y.CompareTo(b.at.y));
            for (int i = 1; i < 3; i++)
                Assert.That(words[i].at.y - words[i - 1].at.y, Is.GreaterThan(720f * 0.031f * 0.9f), "one over the other");
            Assert.That(words.ConvertAll(w => w.text), Is.EqualTo(new[] { "15 M", "13 M", "11 M" }), "the nearest keeps his place");
        });

        [Test]
        public void DownOneBoxAtTheFootHasHisLifeAndTheButtonsThatDoNothingAreAway()
        {
            var away = new[] { "fire_r", "jump", "crouch", "prone", "sprint", "medkit", "wall", "grenade", "reload", "swap", "scope" };
            hud.Game.Settings["freelook_button"] = true;
            foreach (string id in away)
                Assert.That(hud.ButtonVisible(id), Is.True, id);
            slots[0].KnockedNow = true;
            slots[0].KnockHpNow = 49.2f;
            foreach (string id in away)
                Assert.That(hud.ButtonVisible(id), Is.False, id);
            Assert.That(hud.ButtonVisible("freelook") && hud.ButtonVisible("settings"), Is.True, "he looks round, and the gear works");
            // Where the health line was, under the kill line: neither on his own body nor before what comes at him.
            foreach (float w in new[] { 1280f, 1600f, 960f })
            {
                hud.Size = new Vector2(w, 720f);
                foreach (string title in new[] { "BLEEDING OUT", "THE FLOOD DRAINS YOU", "BEING REVIVED" })
                {
                    Rect box = hud.Team.BarRect(title);
                    Assert.That(box.yMin, Is.GreaterThan(720f * HUD.FEED_Y[0] + 14f), title);
                    Assert.That(box.yMax, Is.LessThan(714f));
                    Assert.That(box.center.x, Is.EqualTo(w * 0.5f).Within(0.5f));
                }
            }
            hud.Size = new Vector2(1280f, 720f);
            Assert.That(hud.HpSubject(out _), Is.False, "his life is told once");
            Assert.That(Texts(hud.DrawOn).Exists(t => t.StartsWith("HP ")), Is.False);
            slots[0].KnockedNow = false;
            Assert.That(hud.HpSubject(out _), Is.True);
            Assert.That(Texts(hud.DrawOn).Exists(t => t.StartsWith("HP ")), Is.True);
            slots[0].RevivingNow = slots[1];
            Assert.That(hud.Team.BarRect("REVIVING P1").yMax, Is.LessThan(720f * 0.8f), "who helps keeps his health line");
            slots[0].RevivingNow = null;
            foreach (string id in away)
                Assert.That(hud.ButtonVisible(id), Is.True, id + ": back");
        }

        [Test]
        public void TheFeedHasAMatesNumberBeforeHisName()
        {
            hud.AddTeamFeed("Rex", false, "P2", true, "AR", "", false, false);
            hud.FeedFighters(slots[5], slots[2]);
            Frame(0.3f);                                   // (a new line comes in softly)
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            int Name(string of) => canvas.Calls.FindIndex(c => c.Op.StartsWith("draw_string") && ((string)c["text"]).StartsWith(of));   // (its edge comes first)
            int at = Name("P2");
            Assert.That(at, Is.GreaterThan(1));
            Assert.That((string)canvas.Calls[at - 1]["text"], Is.EqualTo("3"), "his number, as over his head and in the list");
            Assert.That(((Vector2)canvas.Calls[at - 1]["pos"]).x, Is.LessThan(((Vector2)canvas.Calls[at]["pos"]).x));
            int foe = Name("Rex");
            Assert.That(canvas.Calls[foe - 1].Op, Is.Not.EqualTo("draw_string"), "none for the other side");
        }

        [Test]
        public void TheMinimapMarksTheTeammatesStillInTheRound()
        {
            slots[1].At = new Vector3(3f, 0f, -4f);          // Godot's (3, 0, 4)
            var marks = new List<HudMinimap.AllyMark>();
            HudMinimap.AllyMarks(hud.Team, new Transform2D(0f, new Vector2(2f, 2f), 0f, Vector2.zero), marks);
            Assert.That(marks.Count, Is.EqualTo(1), "the player, the one out and the one who left get no mark");
            Assert.That(marks[0].N, Is.EqualTo(2));
            Assert.That(marks[0].Knocked, Is.True);
            Assert.That(marks[0].Pos, Is.EqualTo(new Vector2(6f, 8f)), "the knocked teammate (2) marked at its place");
            HudMinimap.AllyMarks(null, Transform2D.Identity, marks);
            Assert.That(marks, Is.Empty, "no teammates on a 1 vs 1 minimap");
        }

        // ------------------------------------------------------------------ the four colours

        static double Linear(float c) => c <= 0.04045f ? c / 12.92 : System.Math.Pow((c + 0.055) / 1.055, 2.4);

        /// WCAG's contrast of two solid colours.
        internal static double Contrast(Color a, Color b)
        {
            double la = 0.2126 * Linear(a.r) + 0.7152 * Linear(a.g) + 0.0722 * Linear(a.b);
            double lb = 0.2126 * Linear(b.r) + 0.7152 * Linear(b.g) + 0.0722 * Linear(b.b);
            return (System.Math.Max(la, lb) + 0.05) / (System.Math.Min(la, lb) + 0.05);
        }

        /// The colour a see-through plate has before a wall of the 3D world: the camera's picture comes through as light
        /// (Resources/UiComposite.shader), so a bright wall greys a plate much more than its alpha says.
        internal static Color BeforeTheWorld(Color plate, Color wall)
        {
            float Mix(float p, float w) => Mathf.LinearToGammaSpace((float)(plate.a * Linear(p) + (1.0 - plate.a) * Linear(w)));
            return new Color(Mix(plate.r, wall.r), Mix(plate.g, wall.g), Mix(plate.b, wall.b));
        }

        /// How far two colours are apart for the eye (OKLab's distance: 1 is black to white).
        internal static double Apart(Color a, Color b)
        {
            double sum = 0.0;
            double[] p = Lab(a), q = Lab(b);
            for (int i = 0; i < 3; i++)
                sum += (p[i] - q[i]) * (p[i] - q[i]);
            return System.Math.Sqrt(sum);
        }

        static double[] Lab(Color c)
        {
            double r = Linear(c.r), g = Linear(c.g), b = Linear(c.b);
            double l = System.Math.Pow(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b, 1.0 / 3.0);
            double m = System.Math.Pow(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b, 1.0 / 3.0);
            double s = System.Math.Pow(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b, 1.0 / 3.0);
            return new[]
            {
                0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s,
            };
        }

        /// The four members (Tools/ported_from/look.txt, THE FOUR MEMBERS): the lobby's colours, no two of them close, dark numbers on
        /// them that read, and names in a tone of them that reads on the match's dark grounds.
        [Test]
        public void TheFourMembersAreToldApartAndRead()
        {
            Assert.That(HudTeam.SLOT_COLORS.Length, Is.EqualTo(4), "a team of four");
            var ground = new Color(0.22f, 0.22f, 0.22f);      // (the hall's middle grey under the black 0.45 behind a line)
            for (int n = 1; n <= 4; n++)
            {
                Color c = HudTeam.SlotColor(n);
                GColor ring = n == 1 ? LineupRules.HERO_RING : LineupRules.MEMBER_COLORS[n - 2];
                Assert.That(new[] { c.r, c.g, c.b }, Is.EqualTo(new[] { ring.r, ring.g, ring.b }), "member " + n + ": the ring he stands on in the lobby");
                Assert.That(Contrast(HudTeam.SLOT_INK, c), Is.GreaterThanOrEqualTo(4.5), "the number on colour " + n);
                Assert.That(Contrast(HudTeam.SlotWord(n), ground), Is.GreaterThanOrEqualTo(4.5), "a name in the tone of colour " + n);
                for (int m = 1; m < n; m++)
                    Assert.That(Apart(c, HudTeam.SlotColor(m)), Is.GreaterThanOrEqualTo(0.2), "colours " + m + " and " + n);
            }
            Assert.That(HudTeam.SlotColor(5), Is.EqualTo(HudTeam.SlotColor(1)), "a fifth one starts again");
        }

        /// A teammate's dot on the minimap: his colour, his number on it in the dark ink (white was lost on white).
        [Test]
        public void ATeammatesNumberReadsOnHisDotOnTheMinimap()
        {
            slots[1].KnockedNow = false;
            var map = new HudMinimap();                    // (this HUD has no canvas, so no map of its own)
            map.Bind(hud, arena);
            map.Place(new Rect(1000f, 20f, 200f, 200f), 0.9);
            var canvas = new RecordingCanvas(new HalfEm());
            map.DrawOn(canvas);
            map.Dispose();
            int at = canvas.Calls.FindIndex(c => c.Op == "draw_string" && (string)c["text"] == "2");
            Assert.That(at, Is.GreaterThan(0), "the teammate (2) is on the minimap");
            var ink = (Color)canvas.Calls[at]["modulate"];
            Assert.That(new[] { ink.r, ink.g, ink.b }, Is.EqualTo(new[] { HudTeam.SLOT_INK.r, HudTeam.SLOT_INK.g, HudTeam.SLOT_INK.b }));
            Assert.That(canvas.Calls[at - 1].Op, Is.EqualTo("draw_circle"));
            var dot = (Color)canvas.Calls[at - 1]["color"];
            Color his = HudTeam.SlotColor(2);
            Assert.That(new[] { dot.r, dot.g, dot.b }, Is.EqualTo(new[] { his.r, his.g, his.b }), "his colour");
        }

        // ------------------------------------------------------------------ on the HUD

        [Test]
        public void TheListAndThePlayersOwnBarsAreDrawn()
        {
            List<string> texts = Texts(hud.Team.DrawOn);
            Assert.That(texts, Does.Contain("TEAM").And.Contain("P0").And.Contain("P1").And.Contain("P2").And.Contain("P3"));
            Assert.That(texts, Does.Contain("KNOCKED").And.Contain("OUT").And.Contain("LEFT"), "each row's state");
            Assert.That(texts, Does.Not.Contain("REVIVE"), "no candidate: no REVIVE");
            Rect list = hud.Team.PanelRect();
            GRect2 m = HudLayout.MinimapRect((GDict)hud.Layout["minimap"], new GVec2(1280f, 720f));
            Assert.That(list.Overlaps(new Rect(m.position.x, m.position.y, m.size.x, m.size.y)), Is.False, "the list sits by the minimap");
            Assert.That(list.Overlaps(hud.ScoreRect()), Is.False, "... and off the score bar");
            arena.Candidate = slots[1];
            texts = Texts(hud.Team.DrawOn);
            Assert.That(texts, Does.Contain("REVIVE"), "REVIVE with a knocked teammate in reach");
            Assert.That(Count(texts, "P1"), Is.EqualTo(2), "its name under it (and in the list)");
            arena.Candidate = null;
            slots[0].RevivingNow = slots[1];
            arena.ReviveNow[slots[1]] = 0.5f;
            texts = Texts(hud.Team.DrawOn);
            Assert.That(texts, Does.Contain("STOP").And.Contain("REVIVING P1").And.Contain("STAY STILL"), "reviving: STOP and the bar");
            slots[0].RevivingNow = null;
            slots[0].KnockedNow = true;
            slots[0].KnockHpNow = 50f;
            texts = Texts(hud.Team.DrawOn);
            Assert.That(texts, Does.Contain("BLEEDING OUT").And.Contain("15 s  ·  CRAWL TO A TEAMMATE"), "knocked: the bleed-out");
            arena.InZoneNow = false;
            texts = Texts(hud.Team.DrawOn);
            Assert.That(texts, Does.Contain("THE FLOOD DRAINS YOU").And.Contain("CRAWL TO DRY GROUND"), "in the flood: why it goes so fast");
            Assert.That(texts.Exists(t => t.Contains(" s  ·")), Is.False, "and no seconds that are not true");
            arena.InZoneNow = true;
            arena.ReviveNow[slots[0]] = 0.3f;
            slots[3].RevivingNow = slots[0];
            texts = Texts(hud.Team.DrawOn);
            Assert.That(texts, Does.Contain("BEING REVIVED").And.Contain("BY P3"), "revived: by whom");
        }

        /// The names of the list are written smaller where a word (KNOCKED, OUT, LEFT) follows them, but not under 8 px;
        /// one that is still too wide then ends in "\u2026" before the word.
        [Test]
        public void ANameEndsBeforeTheWordThatFollowsIt([Values("KNOCKED", "OUT", "LEFT")] string word, [Values(false, true)] bool leader,
            [Values("WWWWWWWWWWWWWW", "WWWWWWWWWWWWW1", "SHADOWHUNTER99", "ACE")] string name)
        {
            var metrics = new WideW();
            hud.Team.Metrics = new RecordingCanvas(metrics);
            FakeTeamFighter who = slots[word == "KNOCKED" ? 1 : word == "OUT" ? 2 : 3];
            who.Name = name;
            arena.Leader = leader ? who : null;
            var canvas = new RecordingCanvas(metrics);
            hud.Team.DrawOn(canvas);
            CanvasCall named = null, tag = null;
            foreach (CanvasCall c in canvas.Calls)
            {
                if (c.Op != "draw_string")
                    continue;
                string t = (string)c["text"];
                if (named == null && t.Length > 1 && name.StartsWith(t.TrimEnd('\u2026'), System.StringComparison.Ordinal))
                    named = c;
                else if (named != null && tag == null && t == word)
                    tag = c;
            }
            Assert.That(named, Is.Not.Null, "the name");
            Assert.That(tag, Is.Not.Null, "and its word after it");
            string shown = (string)named["text"];
            int size = (int)named["font_size"];
            float end = ((Vector2)named["pos"]).x + metrics.StringWidth("bold", shown, size);
            float start = ((Vector2)tag["pos"]).x;
            Assert.That(end, Is.LessThanOrEqualTo(start), shown + " at " + size + " px ends before " + word);
            if (shown != name)
            {
                Assert.That(size, Is.EqualTo(8), "cut only where the smallest size is still too wide");
                Assert.That(shown.Length, Is.GreaterThan(6), "most of it is there");
                string more = name.Substring(0, shown.Length) + "\u2026";
                Assert.That(end + metrics.StringWidth("bold", more, size) - metrics.StringWidth("bold", shown, size),
                    Is.GreaterThan(start - 0.008f * 720f), "no letter less than fits");
            }
            if (name == "ACE" || name == "SHADOWHUNTER99")
                Assert.That(shown, Is.EqualTo(name), "an ordinary name is whole");
            if (name == "WWWWWWWWWWWWWW" && leader && word == "KNOCKED")
                Assert.That(shown, Does.EndWith("\u2026"));
        }

        [Test]
        public void ANameThatIsCutCostsNothingInTheNextFrame()
        {
            var metrics = new WideW();
            hud.Team.Metrics = new RecordingCanvas(metrics);
            slots[1].Name = "WWWWWWWWWWWWWW";
            arena.Leader = slots[1];
            string first = null;
            for (int k = 0; k < 2; k++)
            {
                var canvas = new RecordingCanvas(metrics);
                hud.Team.DrawOn(canvas);
                string shown = null;
                foreach (CanvasCall c in canvas.Calls)
                    if (c.Op == "draw_string" && ((string)c["text"]).StartsWith("WW", System.StringComparison.Ordinal))
                        shown ??= (string)c["text"];
                Assert.That(shown, Does.EndWith("\u2026"));
                if (k == 0)
                    first = shown;
                else
                    Assert.That(shown, Is.SameAs(first), "the same string: nothing is made again");
            }
        }

        [Test]
        public void TagsNameTheStandingTeammatesAndMarkersShowTheKnocked()
        {
            Camera cam = MakeCamera(new Vector3(0f, 1.6f, 0f), out RenderTexture rt);
            try
            {
                player.CameraNow = cam;
                arena.StatusNow.Remove(slots[3]);
                slots[3].At = new Vector3(0f, 0f, 10f);          // ahead, standing
                slots[1].At = new Vector3(0f, 0f, -12f);         // behind the camera, knocked
                List<string> texts = Texts(hud.Team.DrawOn);
                Assert.That(Count(texts, "P3"), Is.EqualTo(2), "a tag over the teammate ahead (and the list's row)");
                Assert.That(texts, Does.Contain("12 M"), "the knocked teammate's marker, with the distance, pinned to the edge");
                Assert.That(texts, Does.Contain("10 M"), "and how far the standing one is");
                var game = new GameState(new NoFiles(), null, null, null);
                hud.Game = game;
                game.Settings["team_names"] = false;
                texts = Texts(hud.Team.DrawOn);
                Assert.That(Count(texts, "P3"), Is.EqualTo(1), "Team-mate names HIDE: only the list's row");
                Assert.That(texts, Does.Contain("12 M"), "the knocked teammate keeps his marker");
                game.Settings["team_names"] = true;
                Assert.That(Count(Texts(hud.Team.DrawOn), "P3"), Is.EqualTo(2), "SHOW");
                hud.MatchOver = true;
                texts = Texts(hud.Team.DrawOn);
                Assert.That(Count(texts, "P3"), Is.EqualTo(1), "no tags once the match is over");
                Assert.That(texts, Does.Not.Contain("12 M"));
            }
            finally
            {
                player.CameraNow = null;
                Drop(cam, rt);
            }
        }

        [Test]
        public void ReviveAndNextAreTappedBeforeTheHudButNotUnderThePanels()
        {
            arena.Candidate = slots[1];
            Tap(hud.Team.ReviveCenter());
            Assert.That(arena.Log, Is.EqualTo(new[] { "StartRevive P1" }), "REVIVE starts the revive");
            var pressed = new RecordingCanvas(new HalfEm());
            hud.Team.DrawOn(pressed);
            Assert.That(pressed.Calls.Exists(c => c.Op == "draw_string" && (string)c["text"] == "REVIVE" && (Color)c["modulate"] == HudDraw.ON_INK), "yellow under the thumb");
            Assert.That(player.Log, Does.Contain("CancelInput"), "standing still: the HUD lets go of its fingers");
            Assert.That(player.Log, Does.Not.Contain("SetFiring True"), "the HUD never saw the finger");
            slots[0].RevivingNow = slots[1];
            arena.Log.Clear();
            Tap(hud.Team.ReviveCenter());
            Assert.That(arena.Log, Is.EqualTo(new[] { "CancelRevive" }), "a second tap stops it");
            slots[0].RevivingNow = null;
            arena.Candidate = null;
            // Out of the round: SPECTATING and NEXT (the HUD's own card is not drawn).
            slots[0].AliveNow = false;
            player.AliveNow = false;
            arena.StatusNow.Remove(slots[3]);
            slots[2].AliveNow = true;
            arena.SpectatedNow = slots[3];
            List<string> texts = Texts(hud.Team.DrawOn);
            Assert.That(texts, Does.Contain("WATCHING").And.Contain("NEXT"));
            Assert.That(Texts(hud.DrawOn), Does.Not.Contain("WATCHING").And.Not.Contain("WATCHING "), "the HUD leaves WATCHING to the team layer");
            hud.Team.SpectateRects(out _, out Rect next);
            arena.Log.Clear();
            Tap(next.center);
            Assert.That(arena.Log, Is.EqualTo(new[] { "SpectateNext" }), "NEXT follows the next teammate");
            Assert.That(hud.Team.Pressed("next"), Is.True, "NEXT lights up");
            // The quick words over it take the taps (the HUD listens to no finger meanwhile).
            hud.SetProcessInput(false);
            arena.Log.Clear();
            Tap(next.center);
            Assert.That(arena.Log, Is.Empty, "one tap does one thing");
            hud.SetProcessInput(true);
            // The scoreboard over it takes the taps.
            Tap(hud.ScoreRect().center);
            Assert.That(hud.BoardOpen, Is.True);
            arena.Log.Clear();
            Tap(next.center);
            Assert.That(arena.Log, Does.Not.Contain("SpectateNext"), "the scoreboard over NEXT takes the tap");
        }

        /// The last one of them who stands falls to a headshot, and who lay there goes out with him: one badge, of the one I shot, and it
        /// counts both. A kill a second later has its own.
        [Test]
        public void TwoOutInOneMomentAreOneBadge()
        {
            hud.KillBanner("P5", true);
            hud.KillBanner("P6", false);
            Assert.That(hud.Badge.Name, Is.EqualTo("P5"));
            Assert.That(hud.Badge.Head, Is.True);
            Assert.That(hud.Badge.Word, Is.EqualTo("DOUBLE + HEADSHOT"));
            Assert.That(hud.Badge.Streak, Is.EqualTo(2));
            Assert.That(hud.Badge.T, Is.EqualTo(1.6), "in a team fight the next man may come at once");
            hud.Process(1f);
            hud.KillBanner("P7", false);
            Assert.That(hud.Badge.Name, Is.EqualTo("P7"));
            Assert.That(hud.Badge.Word, Is.EqualTo("TRIPLE"));
            hud.Process(0.3f);
            Assert.That(Texts(hud.DrawOn), Does.Contain("TRIPLE").And.Contain("P7"));
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            Assert.That(canvas.Calls.FindAll(c => c.Op == "draw_line" && Mathf.Abs(((Color)c["color"]).r - UiKit.GOLD.r) < 0.01f
                && Mathf.Abs(((Color)c["color"]).b - UiKit.GOLD.b) < 0.01f).Count, Is.EqualTo(3), "three strokes under it");
        }

        [Test]
        public void ThePrepNamesBothTeams()
        {
            Assert.That(Words(hud.TeamMatchupLine(0)), Is.EqualTo("BLUE: P0, P1, P2, P3"));
            Assert.That(Words(hud.TeamMatchupLine(1)), Is.EqualTo("ORANGE: P4, P5, P6, P7"));
            slots[4].Name = "Viper";
            Assert.That(Words(hud.TeamMatchupLine(1)), Is.EqualTo("ORANGE: VIPER, P5, P6, P7"), "made again when a name changes");
            arena.PhaseNow = 0;
            arena.PrepLeftNow = 5f;
            List<string> texts = Texts(hud.DrawOn);
            Assert.That(texts, Does.Contain("BLUE: ").And.Contain("P0, P1, P2, P3").And.Contain("   VS   ").And.Contain("ORANGE: "),
                "the prep's match-up on one line");
        }
    }
}
