// The wallet pills' moving parts (scripts/lobby_coins.gd class PillFx, draw_coin_burst, draw_gem_burst): each pill
// carries its PillFx over its drawing; what arrives bursts out of its own pill (the wallet going up from a known count,
// a payment found paid) with "+N" under the pill or under the notice strip (tests/ui3_unit.gd's top bar checks); a paid
// payment also says "+N COINS ADDED" under the wallets (the social lane's toast through PillFx.Toast); the icons shine
// in turns; the bursts are Godot's. The server's answers come from AnswerHttp, a stand-in in the test (LW_SERVER_URL: a
// local test server's address; nothing leaves the test). The panel tests put the lobby on a real panel (UiRoot.Create)
// and lay it out, as the game does.
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class PillFxTests
    {
        /// <summary>The server's answers, in order (none left: no answer, as without a network).</summary>
        sealed class AnswerHttp : IHttp
        {
            public readonly List<HttpReq> Sent = new List<HttpReq>();
            readonly List<KeyValuePair<int, object>> answers = new List<KeyValuePair<int, object>>();

            public void Answer(int code, object body) => answers.Add(new KeyValuePair<int, object>(code, body));

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Sent.Add(req);
                if (answers.Count == 0)
                {
                    done(new HttpResp { Result = 2, Code = 0 });
                    return;
                }
                KeyValuePair<int, object> a = answers[0];
                answers.RemoveAt(0);
                done(new HttpResp { Result = 0, Code = a.Key, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a.Value)) });
            }
        }

        /// <summary>A phone with its key made (its calls are signed and sent).</summary>
        sealed class KeyedPhone : ICloudLink
        {
            public string MyId => "a0000000000000000000000000000001";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "c2ln";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => new GDict();
        }

        /// <summary>A canvas that draws nothing and keeps nothing (the allocation check).</summary>
        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size => new Vector2(LobbyRules.PILL_W, UiKit.TOUCH_MIN);
            public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color) { }
            public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors) { }
            public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color) { }
            public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color) { }
            public float StringWidth(string fontKind, string text, int fontSize) => 0f;
            public float FontAscent(string fontKind, int fontSize) => 0f;
            public float FontDescent(string fontKind, int fontSize) => 0f;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
        }

        const string TEST_SERVER = "http://127.0.0.1:47841";
        const string OID = "WA0123456789ABCDEF01234567";

        UiFonts fonts;
        FakeAudio audio;
        FakeClock clock;
        AnswerHttp http;
        ServerApi api;
        GameObject host;
        VisualElement root;
        Lobby lobby;
        VisualElement bar, line;
        UiButton coinPill, gemPill;
        PillFx coinFx, gemFx;
        string urlWas;
        readonly List<(string text, string caption, Action tap, string icon, float top)> toasts =
            new List<(string, string, Action, string, float)>();

        [SetUp]
        public void SetUp()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            Services.Reset();
            LobbyHooks.ResetForTests();
            PillFx.Toast = null;
            toasts.Clear();
            fonts = new UiFonts();
            audio = new FakeAudio();
            clock = new FakeClock { Ms = 1000 };
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<IClock>(clock);
            http = new AnswerHttp();
            api = new ServerApi(http, clock, new FakeFiles(), null, new FakeLog()) { Cloud = new KeyedPhone() };
            Services.Register(api);
            host = new GameObject("PillFxHost");
            root = UiRoot.Create(host.transform, fonts).rootVisualElement;
            // ui3_unit.gd's top bar: a 1280 x 720 screen with the wallet bar at (BAR_X, 3) and the notice line under it
            // at (BAR_X, 60), as the lobby places them
            lobby = new Lobby();
            Lobby.Place(lobby, 0f, 0f, 1280f, 720f);
            bar = LobbyWallets.Pill(lobby);
            Lobby.Place(bar, LobbyRules.BAR_X, 3f, LobbyRules.BAR_W, UiKit.TOUCH_MIN);
            lobby.Add(bar);
            line = new VisualElement { name = "LobbyNotice" };
            Lobby.Place(line, LobbyRules.BAR_X, 60f, LobbyRules.NOTICE_W, UiKit.TOUCH_MIN);
            lobby.Add(line);
            coinPill = bar.Q<UiButton>("CoinPill");
            gemPill = bar.Q<UiButton>("GemPill");
            coinFx = UiKit.Child(coinPill, "CoinPillFx") as PillFx;
            gemFx = UiKit.Child(gemPill, "GemPillFx") as PillFx;
        }

        [TearDown]
        public void TearDown()
        {
            PillFx.Toast = null;
            LobbyHooks.ResetForTests();
            UnityEngine.Object.DestroyImmediate(host);
            Services.Reset();
            fonts.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        /// <summary>The lobby shown: on the panel, laid out.</summary>
        void Show()
        {
            root.Add(lobby);
            ScreenTree.LayOut(lobby);
        }

        /// <summary>Both wallets as GET /v1/me says them: `coins` the whole balance, `win` its WINNING part.</summary>
        void Wallets(long coins, long win)
        {
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = coins, ["win_coins"] = win, ["ledger"] = new List<object>(), ["active"] = "" });
            api.FetchMe();
        }

        void Toasts() => PillFx.Toast = (l, text, caption, tap, icon, top) =>
        {
            Assert.That(l, Is.SameAs(lobby), "the pill's own lobby");
            toasts.Add((text, caption, tap, icon, top));
        };

        // ------------------------------------------------------------------ the pills' fx

        [Test]
        public void EachPillCarriesItsFxOverItsDrawing()
        {
            Assert.That(coinFx, Is.Not.Null, "CoinPill/CoinPillFx");
            Assert.That(gemFx, Is.Not.Null, "GemPill/GemPillFx");
            Assert.That(coinFx.Gem, Is.False);
            Assert.That(gemFx.Gem, Is.True);
            foreach (var (pill, fx) in new[] { (coinPill, coinFx), (gemPill, gemFx) })
            {
                Assert.That(pill[pill.childCount - 1], Is.SameAs(fx), "added last: drawn over the pill");
                Assert.That(pill.IndexOf(UiKit.Child(pill, pill.name + "Draw")), Is.LessThan(pill.IndexOf(fx)), "after the pill's own drawing");
                Assert.That(fx.pickingMode, Is.EqualTo(PickingMode.Ignore), "MOUSE_FILTER_IGNORE: the pill takes the touch");
                Assert.That(fx.style.position.value, Is.EqualTo(Position.Absolute), "PRESET_FULL_RECT");
                Assert.That(fx.style.left.value.value, Is.EqualTo(0f));
                Assert.That(fx.style.top.value.value, Is.EqualTo(0f));
                Assert.That(fx.style.right.value.value, Is.EqualTo(0f));
                Assert.That(fx.style.bottom.value.value, Is.EqualTo(0f));
                Assert.That(fx.Canvas.name, Is.EqualTo(fx.name + "Draw"));
                Assert.That(fx.Canvas.parent, Is.SameAs(fx));
                Assert.That(fx.BurstT, Is.EqualTo(-1f), "no burst");
            }
        }

        // ------------------------------------------------------------------ what arrives (_on_coins, _on_added)

        [Test]
        public void AWalletGoingUpFromAKnownCountBurstsOutOfItsOwnPill()
        {
            Assert.That(coinFx.Count(), Is.EqualTo(-1), "-1 until the server said both wallets");
            Show();
            Wallets(100, 0);
            Assert.That(coinFx.Count(), Is.EqualTo(100));
            Assert.That(gemFx.Count(), Is.EqualTo(0));
            Assert.That(coinFx.BurstT, Is.EqualTo(-1f), "the first count is not an arrival");
            Assert.That(gemFx.BurstT, Is.EqualTo(-1f));
            Wallets(150, 0);
            Assert.That(coinFx.BurstT, Is.EqualTo(0f), "50 coins came");
            Assert.That(coinFx.BurstN, Is.EqualTo(50));
            Assert.That(gemFx.BurstT, Is.EqualTo(-1f), "the diamonds did not move");
            coinFx.Process(0.5f);
            // a paid match's prize: diamonds (the WINNING wallet); the coins (the DEPOSIT wallet) stay 150
            Wallets(180, 30);
            Assert.That(gemFx.BurstT, Is.EqualTo(0f));
            Assert.That(gemFx.BurstN, Is.EqualTo(30));
            Assert.That(coinFx.BurstT, Is.EqualTo(0.5f).Within(1e-6f), "no new burst on the coins");
            Assert.That(coinFx.BurstN, Is.EqualTo(50));
            // an entry fee: the coins go down, no burst; up again from there: a burst of what came
            Wallets(110, 30);
            Assert.That(coinFx.BurstN, Is.EqualTo(50));
            Assert.That(coinFx.BurstT, Is.EqualTo(0.5f).Within(1e-6f));
            Wallets(210, 30);
            Assert.That(coinFx.BurstT, Is.EqualTo(0f));
            Assert.That(coinFx.BurstN, Is.EqualTo(100), "from 80 to 180");
            // the lobby gone: nothing stays connected to the server
            lobby.RemoveFromHierarchy();
            coinFx.Process(0.2f);
            Wallets(400, 30);
            Assert.That(coinFx.BurstN, Is.EqualTo(100), "off the panel: the server is not followed");
            Assert.That(coinFx.BurstT, Is.EqualTo(0.2f).Within(1e-6f));
        }

        [Test]
        public void TheWalletsComingBackAreNoArrival()
        {
            Show();
            Wallets(100, 0);
            api.PollLobby();                        // no answer: the wallets read "--" until the server answers again
            Assert.That(coinFx.Count(), Is.EqualTo(-1));
            Wallets(130, 0);
            Assert.That(coinFx.BurstT, Is.EqualTo(-1f), "_last was -1: the count back is not coins that came");
            Assert.That(gemFx.BurstT, Is.EqualTo(-1f));
            Wallets(160, 0);
            Assert.That(coinFx.BurstN, Is.EqualTo(30), "from the count back on");
        }

        [Test]
        public void APaymentFoundPaidBurstsTheCoinsAndSaysCoinsAddedUnderTheWallets()
        {
            Toasts();
            var opened = new List<string>();
            LobbyHooks.OpenCoins = (l, focus) => opened.Add(focus);
            Show();
            Wallets(40, 0);
            api.KeepOrder(new GDict { ["oid"] = OID, ["coins"] = 100L, ["inr"] = "100.00", ["pack"] = "p100" });
            http.Answer(200, new GDict { ["ok"] = true, ["state"] = "paid", ["balance"] = 140L });
            http.Answer(200, new GDict { ["ok"] = true, ["coins"] = 140L, ["win_coins"] = 0L, ["ledger"] = new List<object>(), ["active"] = "" });
            api.CheckOrders();
            Assert.That(coinFx.BurstT, Is.EqualTo(0f), "the burst");
            Assert.That(coinFx.BurstN, Is.EqualTo(100), "+100");
            Assert.That(gemFx.BurstT, Is.EqualTo(-1f), "coins_added is the COINS pill's");
            Assert.That(audio.Played, Has.Member(("ui_select", -2.0)), "Audio.play(\"ui_select\", -2.0)");
            Assert.That(toasts.Count, Is.EqualTo(1));
            Assert.That(toasts[0].text, Is.EqualTo("+100 COINS ADDED"));
            Assert.That(toasts[0].caption, Is.EqualTo("YOUR PAYMENT CAME THROUGH"));
            Assert.That(toasts[0].icon, Is.EqualTo("v_player"));
            Assert.That(toasts[0].top, Is.EqualTo(coinFx.PlusBottom() + 8f), "over the bare lobby: under the wallets, the notice line and the +N");
            float stripEnd = line.worldBound.y + LobbyRules.NOTICE_STRIP_Y + LobbyRules.NOTICE_STRIP_H;
            Assert.That(toasts[0].top, Is.GreaterThan(stripEnd));
            toasts[0].tap();
            Assert.That(opened, Is.EqualTo(new[] { "" }), "a tap: the COINS page (open_page(lobby))");
            // a page open over the lobby: where every toast goes
            lobby.Dialogs.OpenModal("COINS");
            Assert.That(lobby.Bare(), Is.False);
            coinFx.OnAdded(50);
            Assert.That(toasts.Count, Is.EqualTo(2));
            Assert.That(toasts[1].text, Is.EqualTo("+50 COINS ADDED"));
            Assert.That(toasts[1].top, Is.EqualTo(PillFx.TOAST_TOP));
            Assert.That(PillFx.TOAST_TOP, Is.EqualTo(10f), "LobbyNet.TOAST_TOP");
            // the lobby gone: the burst only
            lobby.RemoveFromHierarchy();
            int played = audio.Played.Count;
            coinFx.OnAdded(20);
            Assert.That(coinFx.BurstN, Is.EqualTo(20));
            Assert.That(toasts.Count, Is.EqualTo(2), "no toast off the screen");
            Assert.That(audio.Played.Count, Is.EqualTo(played), "no sound");
        }

        [Test]
        public void WithoutTheToastThePaymentStillBurstsAndSounds()
        {
            Show();
            coinFx.OnAdded(25);
            Assert.That(coinFx.BurstN, Is.EqualTo(25));
            Assert.That(audio.Played, Has.Member(("ui_select", -2.0)));
        }

        // ------------------------------------------------------------------ the "+N" (tests/ui3_unit.gd's top bar)

        [Test]
        public void ABurstsPlusGoesUnderTheNoticeStripWhileTheLineShows()
        {
            Show();
            float stripEnd = line.worldBound.y + LobbyRules.NOTICE_STRIP_Y + LobbyRules.NOTICE_STRIP_H;
            coinFx.Burst(100);
            float underStrip = coinFx.worldBound.y + coinFx.PlusY(0f) - PillFx.PLUS_HALF;
            float low = coinFx.PlusBottom();
            UiLayout.SetVisible(line, false);
            coinFx.Burst(100);
            float underPill = coinFx.worldBound.y + coinFx.PlusY(0f) - PillFx.PLUS_HALF;
            float pillEnd = coinPill.worldBound.yMax;
            Assert.That(underStrip, Is.GreaterThanOrEqualTo(stripEnd), "under the notice strip while the line shows");
            Assert.That(underStrip - stripEnd, Is.LessThanOrEqualTo(8f), "right under it");
            Assert.That(low, Is.GreaterThanOrEqualTo(underStrip + 2f * PillFx.PLUS_HALF), "plus_bottom: under the +N");
            Assert.That(underPill, Is.GreaterThanOrEqualTo(pillEnd - 2f), "without the line: right under the pill");
            Assert.That(underPill, Is.LessThan(stripEnd));
            Assert.That(coinFx.PlusDrop, Is.EqualTo(0f));
            // a hidden bar hides the line's words too: is_visible_in_tree
            UiLayout.SetVisible(line, true);
            UiLayout.SetVisible(lobby, false);
            Assert.That(coinFx.NoticeDrop(), Is.EqualTo(0f));
        }

        [Test]
        public void ThePlusSumsAreGodots()
        {
            // the lobby's places: the pill 3 .. 59, the notice line from 60 (its strip 62 .. 92)
            Assert.That(PillFx.NoticeDrop(60f, 59f), Is.EqualTo(92f - 59f + 12f - 14f + 4f));
            Assert.That(PillFx.NoticeDrop(60f, 59f), Is.EqualTo(35f));
            Assert.That(PillFx.NoticeDrop(-200f, 59f), Is.EqualTo(0f), "a line above the pill: no drop");
            Assert.That(PillFx.PlusY(0f, 56f, 35f), Is.EqualTo(56f + 35f + 14f));
            Assert.That(PillFx.PlusY(1f, 56f, 0f), Is.EqualTo(56f + 14f + 10f), "PLUS_FALL over the burst");
            Assert.That(PillFx.BURST_S, Is.EqualTo(1.1f));
            Assert.That(PillFx.PLUS_FROM, Is.EqualTo(14f));
            Assert.That(PillFx.PLUS_FALL, Is.EqualTo(10f));
            Assert.That(PillFx.PLUS_HALF, Is.EqualTo(12f));
            // the fx not laid out yet: a pill's height, the line at the top (no drop)
            Assert.That(coinFx.PlusY(0f), Is.EqualTo(UiKit.TOUCH_MIN + PillFx.PLUS_FROM));
        }

        // ------------------------------------------------------------------ the shine and the burst drawn

        [Test]
        public void TheIconsShineInTurns()
        {
            var rec = new RecordingCanvas { Size = new Vector2(LobbyRules.PILL_W, UiKit.TOUCH_MIN) };
            var c = new Vector2(21f, UiKit.TOUCH_MIN * 0.5f - 1f);
            clock.Ms = 1000;                        // the coin 1.0 s into its cycle, the gem 3.25 s
            Assert.That(coinFx.ShineT(), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(gemFx.ShineT(), Is.EqualTo(3.25f).Within(1e-5f), "half a cycle later");
            coinFx.Draw(rec);
            gemFx.Draw(rec);
            Assert.That(rec.Calls, Is.Empty, "no shine, no burst: nothing");
            clock.Ms = 4800;                        // the coin's shine half way
            coinFx.Draw(rec);
            Assert.That(rec.Calls.Count, Is.EqualTo(1), "draw_shine: the band on the coin's face");
            Assert.That(rec.Calls[0].Op, Is.EqualTo("draw_colored_polygon"));
            Assert.That(((Color)rec.Calls[0]["color"]).a, Is.EqualTo(0.75f).Within(1e-4f));
            rec.Clear();
            gemFx.Draw(rec);
            Assert.That(rec.Calls, Is.Empty, "the gem's turn is later");
            clock.Ms = 2550;                        // the gem's glint half way
            gemFx.Draw(rec);
            Assert.That(rec.Calls.Count, Is.EqualTo(6), "draw_glint: two arms and the dot");
            Vector2 glint = CoinsDraw.GemGlintAt(c, 11.5f);
            Assert.That(rec.Calls[0].Op, Is.EqualTo("draw_set_transform"));
            Assert.That(Vector2.Distance((Vector2)rec.Calls[0]["position"], glint), Is.LessThan(1e-4f));
            Assert.That(((Vector2)rec.Calls[0]["scale"]).x, Is.EqualTo(9f).Within(1e-3f), "arms 9 px long at its brightest");
            Assert.That(rec.Calls[5].Op, Is.EqualTo("draw_circle"));
            rec.Clear();
            coinFx.Draw(rec);
            Assert.That(rec.Calls, Is.Empty);
        }

        [Test]
        public void ABurstRunsItsTimeAndItsPlusFadesAndSinks()
        {
            var rec = new RecordingCanvas { Size = new Vector2(LobbyRules.PILL_W, UiKit.TOUCH_MIN) };
            clock.Ms = 1000;                        // (no shine)
            coinFx.Burst(7);
            Assert.That(coinFx.BurstT, Is.EqualTo(0f));
            Assert.That(coinFx.BurstN, Is.EqualTo(7));
            Assert.That(coinFx.PlusDrop, Is.EqualTo(0f), "not laid out: no notice strip to go under");
            coinFx.Draw(rec);
            Assert.That(rec.Calls.Count, Is.EqualTo(9 * 3 + 1 + 2), "9 coins (a transform, 2 circles), the transform back, the +N");
            CanvasCall plus = Last(rec, "draw_string");
            Assert.That((string)plus["text"], Is.EqualTo("+7"));
            Assert.That((int)plus["font_size"], Is.EqualTo(22));
            Assert.That((Vector2)plus["pos"], Is.EqualTo(new Vector2(LobbyRules.PILL_W * 0.5f, UiKit.TOUCH_MIN + PillFx.PLUS_FROM)));
            Assert.That((Color)plus["modulate"], Is.EqualTo(CoinsDraw.GREEN));
            Assert.That((int)Last(rec, "draw_string_outline")["size"], Is.EqualTo(3));
            coinFx.Process(0.55f);
            rec.Clear();
            coinFx.Draw(rec);
            plus = Last(rec, "draw_string");
            Assert.That(((Color)plus["modulate"]).a, Is.EqualTo(0.75f).Within(1e-5f), "1 - k * k");
            Assert.That(((Vector2)plus["pos"]).y, Is.EqualTo(UiKit.TOUCH_MIN + PillFx.PLUS_FROM + PillFx.PLUS_FALL * 0.5f).Within(1e-4f));
            coinFx.Process(0.56f);
            Assert.That(coinFx.BurstT, Is.EqualTo(-1f), "over after BURST_S");
            rec.Clear();
            coinFx.Draw(rec);
            Assert.That(rec.Calls, Is.Empty);
            // the diamonds' burst: small gems, a blue +N
            gemFx.Burst(3);
            rec.Clear();
            gemFx.Draw(rec);
            Assert.That(rec.Calls.Count, Is.EqualTo(9 * 5 + 2), "9 gems (a transform, 3 polygons, the transform back), the +N");
            plus = Last(rec, "draw_string");
            Assert.That((string)plus["text"], Is.EqualTo("+3"));
            Assert.That((Color)plus["modulate"], Is.EqualTo(CoinsDraw.GEM_BLUE));
        }

        [Test]
        public void TheBurstsAreGodots()
        {
            var rec = new RecordingCanvas();
            var c = new Vector2(21f, 27f);
            foreach (float k in new[] { 0f, 0.25f, 0.5f, 0.9f, 1f })
            {
                double t = k * 1.1;
                rec.Clear();
                PillFx.DrawCoinBurst(rec, c, k);
                Assert.That(rec.Calls.Count, Is.EqualTo(28), "k " + k);
                for (int i = 0; i < 9; i++)
                {
                    string at = "coin " + i + " at k " + k;
                    CanvasCall tr = rec.Calls[i * 3];
                    Assert.That(tr.Op, Is.EqualTo("draw_set_transform"), at);
                    Assert.That(Vector2.Distance((Vector2)tr["position"], GodotBit(c, i, t)), Is.LessThan(1e-3f), at);
                    Assert.That(((Vector2)tr["scale"]).x, Is.EqualTo((float)(Math.Abs(Math.Cos(t * 10.0 + i)) * 0.8 + 0.2)).Within(1e-4f), at + ": its spin");
                    Assert.That(((Vector2)tr["scale"]).y, Is.EqualTo(1f));
                    CanvasCall edge = rec.Calls[i * 3 + 1], face = rec.Calls[i * 3 + 2];
                    Assert.That((Vector2)edge["position"], Is.EqualTo(Vector2.zero));
                    Assert.That((float)edge["radius"], Is.EqualTo(6f));
                    Assert.That((Color)edge["color"], Is.EqualTo(UiColor.WithAlpha(UiKit.GOLD_EDGE, 1f - k * k)));
                    Assert.That((Vector2)face["position"], Is.EqualTo(new Vector2(-0.6f, -0.6f)));
                    Assert.That((float)face["radius"], Is.EqualTo(4.4f));
                    Assert.That((Color)face["color"], Is.EqualTo(UiColor.WithAlpha(UiKit.GOLD, 1f - k * k)));
                }
                Assert.That((Vector2)rec.Calls[27]["position"], Is.EqualTo(Vector2.zero), "the transform back");
                rec.Clear();
                PillFx.DrawGemBurst(rec, c, k);
                Assert.That(rec.Calls.Count, Is.EqualTo(45), "k " + k);
                for (int i = 0; i < 9; i++)
                {
                    string at = "gem " + i + " at k " + k;
                    CanvasCall tr = rec.Calls[i * 5];
                    float spin = (float)(Math.Abs(Math.Cos(t * 9.0 + i)) * 0.7 + 0.3);
                    Assert.That(Vector2.Distance((Vector2)tr["position"], GodotBit(c, i, t)), Is.LessThan(1e-3f), at);
                    Assert.That(((Vector2)tr["scale"]).x, Is.EqualTo(6.5f * spin).Within(1e-3f), at + ": draw_mini_gem(p, 6.5, spin)");
                    Assert.That(((Vector2)tr["scale"]).y, Is.EqualTo(6.5f).Within(1e-5f));
                    Assert.That(((Color)rec.Calls[i * 5 + 1]["color"]).a, Is.EqualTo(1f - k * k).Within(1e-6f), at);
                }
            }
            // the middle coin goes straight up, then falls (its speed 110 + 50 * fmod(4 * 0.618, 1))
            Vector2 mid = PillFx.BurstBit(c, 4, 0.55f);
            Assert.That(mid.x, Is.EqualTo(c.x).Within(1e-4f));
            Assert.That(mid.y, Is.EqualTo(c.y - 133.6f * 0.55f + 300f * 0.55f * 0.55f).Within(1e-3f));
            rec.Clear();
            PillFx.DrawCoinBurst(rec, c, -0.01f);
            PillFx.DrawCoinBurst(rec, c, 1.01f);
            PillFx.DrawGemBurst(rec, c, -0.01f);
            PillFx.DrawGemBurst(rec, c, 1.01f);
            Assert.That(rec.Calls, Is.Empty, "k outside 0..1: nothing");
        }

        /// <summary>A coin is a reward: gold with its darker rim, never the teal of what can be pressed.</summary>
        [Test]
        public void ACoinIsGold()
        {
            var rec = new RecordingCanvas();
            LobbyWallets.DrawCoin(rec, new Vector2(21f, 27f), 12f);
            var colors = new List<Color>();
            foreach (CanvasCall c in rec.Calls)
                colors.Add((Color)c["color"]);
            Assert.That(colors, Is.EqualTo(new[] { LobbyWallets.COIN_DARK, UiKit.GOLD_EDGE, UiKit.GOLD, UiKit.GOLD_EDGE, UiKit.GOLD_EDGE }));
        }

        [Test]
        public void ARunningBurstAndShineAllocateNothing()
        {
            var canvas = new NullCanvas();
            // (every window from the same start: QuietFrame measures the frames again while another thread's allocation
            // shows)
            void Begin()
            {
                clock.Ms = 4500 + 200;              // the coin's shine on
                coinFx.Burst(12);
                gemFx.Burst(3);
                coinFx.Draw(canvas);
                gemFx.Draw(canvas);
            }
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    coinFx.Process(0.02f);
                    gemFx.Process(0.02f);
                    coinFx.Draw(canvas);
                    gemFx.Draw(canvas);
                }
            }, "a running burst and shine", Begin);
        }

        /// <summary>draw_coin_burst's p, as the GDScript writes it (in doubles).</summary>
        static Vector2 GodotBit(Vector2 c, int i, double t)
        {
            double ang = -Math.PI * 0.5 + ((double)i / 8.0 - 0.5) * Math.PI * 1.1;
            double speed = 110.0 + 50.0 * (i * 0.618 - Math.Floor(i * 0.618));     // (fmod(i * 0.618, 1.0))
            return new Vector2((float)(c.x + Math.Cos(ang) * speed * t), (float)(c.y + Math.Sin(ang) * speed * t + 300.0 * t * t));
        }

        static CanvasCall Last(RecordingCanvas rec, string op)
        {
            for (int i = rec.Calls.Count - 1; i >= 0; i--)
                if (rec.Calls[i].Op == op)
                    return rec.Calls[i];
            Assert.Fail("no " + op);
            return null;
        }
    }
}
