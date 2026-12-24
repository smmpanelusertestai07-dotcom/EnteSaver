using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The PAID CUSTOM drawings and the room seats (UI/Screens/Rooms: PrizeBanner, PaidArt, PlayerBanner, SlotPanel) held to
    /// scripts/prize_banner.gd, slot_panel.gd and player_banner.gd: what they draw and which elements they make.</summary>
    public sealed class RoomPrizeUiTests
    {
        static readonly Vector2 SIZE = new Vector2(PrizeBanner.W, PrizeBanner.H);
        UiFonts fonts;
        FakeAudio audio;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            audio = new FakeAudio();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<IClock>(new FakeClock { Ms = 1000 });
        }

        [TearDown]
        public void DropTheServices() => Services.Reset();

        static GDict Paid(long fee, long size) => new GDict { ["fee"] = fee, ["size"] = size };

        static List<string> Strings(RecordingCanvas ci) =>
            ci.Calls.Where(c => c.Op == "draw_string" || c.Op == "draw_string_outline").Select(c => (string)c["text"]).ToList();

        [Test]
        public void CardLevelMax_Is_Clouds()
        {
            Assert.That(BannerLook.CARD_LEVEL_MAX, Is.EqualTo(Cloud.CARD_LEVEL_MAX));
        }

        [Test]
        public void Banner_ShowsThePrizeCountingUpAndTheEntry()
        {
            var ci = new RecordingCanvas { Size = SIZE };
            PrizeBanner.Draw(ci, SIZE, PrizeBannerRules.Numbers(Paid(20, 1)), 0.0);
            List<string> start = Strings(ci);
            Assert.That(start, Does.Contain("PRIZE"));
            Assert.That(start, Does.Contain("0"), "the prize counts up from 0");
            Assert.That(start, Does.Contain("ENTRY 20"));
            ci.Clear();
            PrizeBanner.Draw(ci, SIZE, PrizeBannerRules.Numbers(Paid(20, 1)), 2.0);
            Assert.That(Strings(ci), Does.Contain("40"), "the whole pot of a 1 vs 1 once counted");
            ci.Clear();
            PrizeBanner.Draw(ci, SIZE, PrizeBannerRules.Numbers(Paid(20, 2)), 2.0);
            Assert.That(Strings(ci), Does.Contain("40 EACH"), "a team game: each winner's share");
        }

        /// <summary>A phone in the room 424242: whose seats, and nothing else of the relay.</summary>
        sealed class RoomPhone : ICloudLink
        {
            public string MyId => "a0000000000000000000000000000001";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "c2ln";
            public string RoomTid => "";
            public string JoinState => "in";
            public string JoiningCode() => "424242";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group { get; } = new GDict();
        }

        /// <summary>The game's server: yes to every call.</summary>
        sealed class YesHttp : IHttp
        {
            public void Send(HttpReq req, Action<HttpResp> done) =>
                done(new HttpResp { Result = 0, Code = 200, Body = System.Text.Encoding.UTF8.GetBytes("{\"ok\": true, \"coins\": 90, \"win_coins\": 0}") });
        }

        /// <summary>A DUO room of three starts: the match's banner (HUD: PrizeBanner.Follow) says what this phone's player gets when his
        /// side wins, as the server pays it: all of the pot alone against two, half of it as one of the two. Not as Godot
        /// (gap_money.txt THE PRIZE OF UNEVEN SIDES).</summary>
        [TestCase(0L, "PRIZE 30")]
        [TestCase(1L, "PRIZE 15 EACH")]
        public void Banner_Of_Uneven_Sides_Says_What_This_Players_Win_Pays(long team, string words)
        {
            var phone = new RoomPhone();
            var api = new ServerApi(new YesHttp(), new FakeClock { Ms = 1000 }, new FakeFiles(), null, new FakeLog()) { Cloud = phone };
            Services.Register(api);
            GDict Seat(string id, long side, long slot) => new GDict { ["id"] = id, ["team"] = side, ["slot"] = slot };
            api.JoinChallenge(new GDict { ["tid"] = "t5", ["fee"] = 10L, ["code"] = "424242", ["host"] = "b", ["size"] = 2L, ["name"] = "N" });
            phone.Group["members"] = new List<object> { Seat(phone.MyId, team, 0), Seat("b", 1, 1), Seat("c", 1 - team, 1) };
            api.FollowPaid();
            var banner = new PrizeBanner();
            banner.Follow(0.1, new Vector2(1280f, 720f), 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "before the match: no banner");
            api.MatchStarting(phone);
            banner.Follow(0.1, new Vector2(1280f, 720f), 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(PrizeBannerRules.PrizeText(banner.Info, banner.Info.Prize), Is.EqualTo(words));
        }

        [Test]
        public void Banner_ShineRunsOnlyEarlyInItsCycle()
        {
            PrizeInfo n = PrizeBannerRules.Numbers(Paid(20, 1));
            int Shines(double age)
            {
                var ci = new RecordingCanvas { Size = SIZE };
                PrizeBanner.Draw(ci, SIZE, n, age);
                return ci.Calls.Count(c => c.Op == "draw_colored_polygon" && ((Color)c["color"]).a > 0.15f && ((Color)c["color"]).a < 0.17f);
            }
            Assert.That(Shines(0.5), Is.EqualTo(1));
            Assert.That(Shines(3.0), Is.EqualTo(0));
            Assert.That(Shines(5.5), Is.EqualTo(1), "the next SHINE_S");
        }

        [Test]
        public void Banner_Placement_And_Visibility()
        {
            Assert.That(PrizeBanner.PositionFor(new Vector2(1280f, 720f), 720f), Is.EqualTo(new Vector2(460f, Mathf.Round(0.078f * 720f + 8f))));
            var b = new PrizeBanner();
            var view = new Vector2(1280f, 720f);
            b.Tick(0.1, false, Paid(20, 1), view, 720f);
            Assert.That(b.style.display.value, Is.EqualTo(DisplayStyle.None), "no paid challenge: hidden");
            b.Tick(0.5, true, Paid(20, 1), view, 720f);
            Assert.That(b.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(b.Age, Is.EqualTo(0.5).Within(1e-9));
            Assert.That(b.Info.Pot, Is.EqualTo(40));
            b.Tick(0.1, false, Paid(20, 1), view, 720f);
            Assert.That(b.Age, Is.EqualTo(0.0), "hidden: the count starts again");
            b.Tick(0.1, true, Paid(0, 1), view, 720f);
            Assert.That(b.style.display.value, Is.EqualTo(DisplayStyle.None), "a challenge with no fee: no banner");
        }

        [Test]
        public void Trophy_GlintOnlyInItsFirstSeconds()
        {
            var quiet = new RecordingCanvas();
            PaidArt.DrawTrophy(quiet, new Vector2(30f, 30f), 32f, -1f);
            var glint = new RecordingCanvas();
            PaidArt.DrawTrophy(glint, new Vector2(30f, 30f), 32f, 0.3f);
            Assert.That(glint.Calls.Count(c => c.Op == "draw_circle"), Is.EqualTo(1), "the four-point glint's centre");
            Assert.That(quiet.Calls.Count(c => c.Op == "draw_circle"), Is.EqualTo(0));
            Assert.That(glint.Calls.Count, Is.EqualTo(quiet.Calls.Count + 3), "two glint lines and the dot");
            var late = new RecordingCanvas();
            PaidArt.DrawTrophy(late, new Vector2(30f, 30f), 32f, 0.9f);
            Assert.That(late.Calls.Count, Is.EqualTo(quiet.Calls.Count));
        }

        [Test]
        public void PaidIcon_HasTheCoin()
        {
            var ci = new RecordingCanvas();
            PaidArt.DrawPaidIcon(ci, new Vector2(30f, 30f), 32f);
            Assert.That(ci.Calls.Count(c => c.Op == "draw_colored_polygon" && ((Vector2[])c["points"]).Length == 3), Is.GreaterThan(0), "the coin's fang");
        }

        [Test]
        public void Burst_RunsBURST_S()
        {
            var ci = new RecordingCanvas();
            PaidArt.DrawBurst(ci, Vector2.zero, (float)PrizeBannerRules.BURST_S + 0.01f);
            Assert.That(ci.Calls.Count, Is.EqualTo(0));
            PaidArt.DrawBurst(ci, Vector2.zero, -0.1f);
            Assert.That(ci.Calls.Count, Is.EqualTo(0));
            PaidArt.DrawBurst(ci, Vector2.zero, 0.5f);
            Assert.That(ci.Calls.Count(c => c.Op == "draw_circle"), Is.EqualTo(2 * PrizeBannerRules.BURST_N), "coins: two discs each");
            ci.Clear();
            PaidArt.DrawBurst(ci, Vector2.zero, 0.5f, true);
            Assert.That(ci.Calls.Count(c => c.Op == "draw_colored_polygon"), Is.EqualTo(3 * PrizeBannerRules.BURST_N), "diamonds: three facets each");
        }

        [Test]
        public void ClipConvex_CutsABandToTheBanner()
        {
            var rect = new[] { new Vector2(0, 0), new Vector2(100, 0), new Vector2(100, 40), new Vector2(0, 40) };
            var inside = new[] { new Vector2(10, 0), new Vector2(30, 0), new Vector2(20, 40), new Vector2(0, 40) };
            Assert.That(PaidArt.ClipConvex(inside, rect).Count, Is.EqualTo(4));
            var half = new[] { new Vector2(90, 0), new Vector2(130, 0), new Vector2(130, 40), new Vector2(90, 40) };
            List<Vector2> cut = PaidArt.ClipConvex(half, rect);
            Assert.That(cut.Max(p => p.x), Is.EqualTo(100f).Within(1e-4f));
            Assert.That(cut.Min(p => p.x), Is.EqualTo(90f).Within(1e-4f));
            var outside = new[] { new Vector2(200, 0), new Vector2(230, 0), new Vector2(230, 40), new Vector2(200, 40) };
            Assert.That(PaidArt.ClipConvex(outside, rect), Is.Empty);
        }

        [Test]
        public void PlayerBanner_Names_Levels_And_Host()
        {
            PlayerBanner seat = PlayerBanner.Make(new GDict { ["name"] = "ann", ["style"] = "seat", ["me"] = true, ["host"] = true, ["level"] = 12L }, 0f, 56f);
            Assert.That(seat.name, Is.EqualTo("PlayerBanner"));
            Assert.That(seat.NameLabel.name, Is.EqualTo("PlayerBannerName"));
            Assert.That(seat.NameLabel.text, Is.EqualTo("ann"));
            Assert.That(seat.NameLabel.style.color.value, Is.EqualTo(UiKit.ACCENT), "this phone's player: the name in yellow");
            Assert.That(seat.Look.Level, Is.EqualTo(12));
            Assert.That(seat.Q<VisualElement>("HostTag"), Is.Not.Null, "the host's corner");
            PlayerBanner strip = PlayerBanner.Make(new GDict { ["name"] = "bob", ["xp"] = 700L }, 300f, 56f);
            Assert.That(strip.Seat, Is.False);
            Assert.That(strip.Look.Level, Is.EqualTo(2));
            Assert.That(strip.Q<VisualElement>("HostTag"), Is.Null);
            var ci = new RecordingCanvas { Size = new Vector2(300f, 56f) };
            PlayerBanner.Paint(ci, ci.Size, strip.Look, strip.Info, false, 5f, 46f);
            Assert.That(Strings(ci), Does.Contain("2"), "a strip: the level in a badge");
            ci.Clear();
            PlayerBanner.Paint(ci, ci.Size, seat.Look, seat.Info, true, 4f, 48f);
            Assert.That(Strings(ci), Is.EquivalentTo(new[] { "12", "LV" }), "a seat: the level at the right end");
        }

        static List<GDict> Entries() => new List<GDict>
        {
            new GDict { ["id"] = "h", ["name"] = "HOSTY", ["team"] = 0L, ["slot"] = 0L, ["host"] = true, ["me"] = true },
            new GDict { ["id"] = "p", ["name"] = "PAL", ["team"] = 1L, ["slot"] = 1L },
        };

        [Test]
        public void SlotPanel_Slots_Are_Named_And_Tappable()
        {
            var p = new SlotPanel { HostWord = "HOST", Kick = true };
            p.ShowSlots(2, Entries());
            Assert.That(p.Q<VisualElement>("SlotTeam_0"), Is.Not.Null);
            Assert.That(p.Q<VisualElement>("SlotTeam_1"), Is.Not.Null);
            foreach (string n in new[] { "Slot_0_0", "Slot_0_1", "Slot_1_0", "Slot_1_1" })
                Assert.That(p.Q<UiButton>(n), Is.Not.Null, n);
            Assert.That(p.Q<VisualElement>("HostTag"), Is.Not.Null);
            Assert.That(p.Q<UiButton>("SlotKick_3"), Is.Not.Null, "KICK on another player (n = team x per_team + i)");
            Assert.That(p.Q<UiButton>("SlotKick_0"), Is.Null, "never on yourself or the host");
        }

        [Test]
        public void SlotPanel_Leader_Picks_Then_Moves()
        {
            var p = new SlotPanel { Editable = true };
            var moves = new List<string>();
            p.Moved += (id, t, s) => moves.Add(id + ":" + t + ":" + s);
            p.ShowSlots(2, Entries());
            p.OnSlot(0, 1);                                     // an empty place first: nothing
            Assert.That(p.Picked, Is.EqualTo(""));
            p.OnSlot(1, 1);                                     // PAL picked
            Assert.That(p.Picked, Is.EqualTo("p"));
            p.OnSlot(0, 1);
            Assert.That(moves, Is.EqualTo(new[] { "p:0:1" }));
            Assert.That(p.Picked, Is.EqualTo(""));
            p.OnSlot(1, 1);
            p.OnSlot(1, 1);                                     // the place they are on: let go, no move
            Assert.That(moves.Count, Is.EqualTo(1));
            Assert.That(p.Picked, Is.EqualTo(""));
        }

        [Test]
        public void SlotPanel_Seats_Tap_Decisions()
        {
            var p = new SlotPanel { Seats = true, TakeEmpty = true };
            var taken = new List<string>();
            var tapped = new List<string>();
            p.SlotTapped += (t, s) => taken.Add(t + "_" + s);
            p.PlayerTapped += id => tapped.Add(id);
            p.ShowSlots(1, Entries().Where(e => GV.Str(e.Get("id", "")) == "h").Concat(new[] { new GDict { ["id"] = "q", ["name"] = "QUE", ["team"] = 1L, ["slot"] = 0L } }));
            Assert.That(p.Q<VisualElement>("SeatNo_1"), Is.Not.Null);
            Assert.That(p.Q<VisualElement>("SeatNo_2"), Is.Not.Null);
            Assert.That(p.Q<VisualElement>("PlayerBanner"), Is.Not.Null, "a taken seat shows the player's banner");
            p.OnSlot(1, 0);
            p.OnSlot(0, 0);                                     // your own: nothing
            Assert.That(tapped, Is.EqualTo(new[] { "q" }));
            Assert.That(taken, Is.Empty);
            p.ShowSlots(1, Entries().Take(1));
            p.OnSlot(1, 0);
            Assert.That(taken, Is.EqualTo(new[] { "1_0" }), "an empty place: take it");
            Assert.That(audio.Played.Count, Is.EqualTo(3), "each tap clicks");
        }

        [Test]
        public void SlotPanel_PlacesFor()
        {
            Assert.That(SlotPanel.PlacesFor(4), Is.EqualTo(4));
            Assert.That(SlotPanel.PlacesFor(2), Is.EqualTo(2));
            Assert.That(SlotPanel.PlacesFor(1), Is.EqualTo(1));
        }
    }
}
