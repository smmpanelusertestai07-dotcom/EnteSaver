using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The CUSTOM ROOM screens' wiring and money drawings: the rooms version, the per-frame allocations of the prize banner
    /// and which result a room match settles by (G1, the paid guard: only the match of the paid challenge's own room).</summary>
    public sealed class RoomsTests
    {
        /// <summary>A canvas that draws nothing (allocations of the drawing code alone).</summary>
        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size => new Vector2(260f, 44f);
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
            public float StringWidth(string fontKind, string text, int fontSize) => text.Length * fontSize * 0.5f;
            public float FontAscent(string fontKind, int fontSize) => fontSize * 0.8f;
            public float FontDescent(string fontKind, int fontSize) => fontSize * 0.2f;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
        }

        /// <summary>A phone in the room of challenge RoomTid (what the paid guard reads of Cloud: G1).</summary>
        sealed class RoomPhone : ICloudLink
        {
            public string RoomTid { get; set; } = "";
            public string MyId => "me";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => new GDict();
        }

        /// <summary>A server whose phone hosts the room of `roomTid` and holds the paid challenge `tid` (ServerApi.Paid's
        /// and PaidBound's setters are the server's own: reached by reflection, as ResultsScreenTests does).</summary>
        static ServerApi PaidHost(string tid, string roomTid, bool started = false)
        {
            var api = new ServerApi(null, new FakeClock(), null, null, null) { Cloud = new RoomPhone { RoomTid = roomTid } };
            var paid = new GDict { ["tid"] = tid, ["role"] = "host", ["fee"] = 20L, ["size"] = 2L };
            if (started)
                paid["started"] = true;
            typeof(ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(api, new object[] { paid });
            return api;
        }

        static void Bind(ServerApi api, bool bound) => typeof(ServerApi).GetProperty("PaidBound").GetSetMethod(true).Invoke(api, new object[] { bound });

        [SetUp]
        public void Services_() => Services.Reset();

        [TearDown]
        public void Drop()
        {
            RoomsHooks.ResetForTests();
            Services.Reset();
        }

        [Test]
        public void RoomsVersion_IsTheRelaysCards()
        {
            Assert.That(RoomTexts.SIGNS, Is.EqualTo(NetRooms.SIGNS), "the room list's old-version test and the cards' sv are one number");
            Assert.That(NetRooms.SIGNS, Is.EqualTo(3L));
        }

        [Test]
        public void PrizeBanner_Draws_100_Frames_Without_Allocating()
        {
            var ci = new NullCanvas();
            var cache = new PrizeBanner.DrawCache();
            var size = new Vector2(PrizeBanner.W, PrizeBanner.H);
            PrizeInfo n = PrizeBannerRules.Numbers(new GDict { ["fee"] = 20L, ["size"] = 2L });
            for (int i = 0; i < 400; i++)                                  // (warm up: the first frames build the caches and JIT)
                PrizeBanner.Draw(ci, size, n, i * 0.016, cache);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                PrizeBanner.Draw(ci, size, n, 6.5 + i * 0.016, cache);     // (the shine passes, the count is done)
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                PrizeBanner.Draw(ci, size, n, 0.2 + i * 0.016, cache);     // (the shine runs, the count counts up)
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(100L * 32L), "only the counted number's text, once a new number");
        }

        /// <summary>The HUD's call (HUD.Process: PrizeBanner.Follow every frame): the registered server's ResultDue and Paid, placed
        /// under the score bar; no server, or a paid challenge with no match bound to it: hidden; nothing allocated per frame.</summary>
        [Test]
        public void PrizeBanner_Follow_Shows_The_Registered_Servers_Own_Paid_Match_Only()
        {
            var banner = new PrizeBanner();
            var view = new Vector2(1280f, 720f);
            banner.Follow(0.016, view, 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "no server: no banner");
            ServerApi api = PaidHost("t1", "t1", true);
            Services.Register(api);
            banner.Follow(0.016, view, 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "no match bound to the challenge: no banner");
            Bind(api, true);
            banner.Follow(0.016, view, 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.Flex), "its own room's match: the banner");
            Assert.That(banner.Info.Fee, Is.EqualTo(20L));
            Assert.That(banner.Info.Team, Is.True, "a DUO challenge: each winner's share");
            Vector2 at = PrizeBanner.PositionFor(view, 720f);
            Assert.That(banner.style.left.value.value, Is.EqualTo(at.x));
            Assert.That(banner.style.top.value.value, Is.EqualTo(at.y));
            for (int i = 0; i < 50; i++)
                banner.Follow(0.016, view, 720f);                     // (warm up)
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                banner.Follow(0.016, view, 720f);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L), "nothing allocated per frame");
            api.UnbindPaid();
            banner.Follow(0.016, view, 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "the match is over: hidden");
            Assert.That(banner.Age, Is.EqualTo(0.0));
        }

        /// <summary>The fonts the HUD draws with (HUD.Create's own, as a scene loaded without the app's start gives them) are the
        /// banner's too: no registered IUiFonts needed for its "PRIZE" and "ENTRY" texts.</summary>
        [Test]
        public void PrizeBanner_Attach_Draws_With_The_Huds_Own_Fonts()
        {
            var fonts = new OwnFonts();
            var hud = new Canvas2D(fonts);
            PrizeBanner banner = PrizeBanner.Attach(hud);
            Assert.That(banner.parent, Is.SameAs(hud));
            Assert.That(banner.Q<Canvas2D>("PrizeBannerArt").Fonts, Is.SameAs(fonts), "the HUD's own fonts (none registered)");
            PrizeBanner plain = PrizeBanner.Attach(new VisualElement());
            Assert.That(plain.Q<Canvas2D>("PrizeBannerArt").Fonts, Is.Null, "a parent that draws nothing: the registered ones (none here)");
        }

        sealed class OwnFonts : IUiFonts
        {
            public Font Font(string kind = "bold") => null;
            public UnityEngine.TextCore.Text.FontAsset FontAsset(string kind = "bold") => null;
            public FontStyle Style(string kind = "bold") => FontStyle.Normal;
        }

        [Test]
        public void PrizeBanner_Position_Rounds_Half_Away_From_Zero()
        {
            // 1281 wide: (1281 - W) / 2 is a .5: Godot's roundf goes up, Mathf.Round (banker's) went down
            float w = PrizeBanner.W;
            Vector2 p = PrizeBanner.PositionFor(new Vector2(w + 101f, 720f), 720f);
            Assert.That(p.x, Is.EqualTo(51f));
        }

        [Test]
        public void ClipConvex_Buffers_Equal_The_List_Version()
        {
            var rect = new[] { new Vector2(0, 0), new Vector2(100, 0), new Vector2(100, 40), new Vector2(0, 40) };
            var half = new[] { new Vector2(90, 0), new Vector2(130, 0), new Vector2(130, 40), new Vector2(90, 40) };
            var o = new List<Vector2>();
            PaidArt.ClipConvex(half, rect, o, new List<Vector2>());
            Assert.That(o, Is.EqualTo(PaidArt.ClipConvex(half, rect)));
            Assert.That(o.Count, Is.EqualTo(4));
        }

        [Test]
        public void TicketStart_Selects_Referee_For_A_Paid_Room_And_Gives_It_Back()
        {
            var api = PaidHost("t1", "t1");
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>());
            Assert.That(RoomsHooks.StartMatch(api, true), Does.Contain("NOT READY"), "no ticket client yet: nothing starts, the votes stay");
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>());
            IPaidResult during = null;
            RoomsHooks.TicketStart = () => { during = api.PaidResult; return ""; };
            Assert.That(RoomsHooks.StartMatch(api, true), Is.EqualTo(""));
            Assert.That(during, Is.InstanceOf<RefereeResult>(), "the ticket match is settled by the match server: no vote of this phone");
            Assert.That(api.PaidResult, Is.InstanceOf<RefereeResult>());
            RoomsHooks.EndMatch(api);
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>());
            RoomsHooks.TicketStart = () => "CANNOT START";
            Assert.That(RoomsHooks.StartMatch(api, true), Is.EqualTo("CANNOT START"));
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>(), "a start that failed leaves the votes");
            RoomsHooks.TicketStart = () => { during = api.PaidResult; return ""; };
            RoomsHooks.StartMatch(api, false);
            Assert.That(during, Is.InstanceOf<PhoneVotes>(), "a free room has no result to settle");
        }

        [Test]
        public void TicketStart_Of_Another_Room_Keeps_The_Votes_And_EndMatch_Unbinds()
        {
            // G1: a paid challenge this phone holds for another room (or none any more): its room match settles nothing of it
            var api = PaidHost("t1", "t2");
            IPaidResult during = null;
            RoomsHooks.TicketStart = () => { during = api.PaidResult; return ""; };
            Assert.That(RoomsHooks.StartMatch(api, true), Is.EqualTo(""));
            Assert.That(during, Is.InstanceOf<PhoneVotes>(), "another room's paid challenge: no referee is asked for it");
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>());
            var none = new ServerApi(null, new FakeClock(), null, null, null);
            RoomsHooks.TicketStart = () => { during = none.PaidResult; return ""; };
            RoomsHooks.StartMatch(none, true);
            Assert.That(during, Is.InstanceOf<PhoneVotes>(), "no paid challenge (no cloud): the votes stay");
            Bind(api, true);
            Assert.That(api.PaidMatchNow(), Is.True);
            RoomsHooks.EndMatch(api);
            Assert.That(api.PaidBound || api.PaidMatchNow(), Is.False, "the room match is over: no match is the paid challenge's now");
            RoomsHooks.EndMatch(null);                                 // (no server: nothing to give back)
        }

        /// <summary>G1 where the paid rooms run: a lobby ready again (App's RoomsIntegration on LobbyHooks.BackInLobby) ends the paid
        /// match (the phones' votes again, nothing bound: no banner, no report) and gives the server the LAN check, which keeps a
        /// PLAY WITHOUT INTERNET match from ever being the paid challenge's (a check set before is kept), and the version this app is
        /// installed with; no server: nothing.</summary>
        [Test]
        public void BackInLobby_Ends_The_Paid_Match_And_Gives_The_Server_The_Lan_Check()
        {
            RoomsHooks.BackInLobby(null, () => true, 33);             // (no server: nothing)
            ServerApi api = PaidHost("t1", "t1", true);
            Bind(api, true);
            api.PaidResult = new RefereeResult();
            Assert.That(api.ResultDue(), Is.True, "its own room's match: its result is due");
            Assert.That(api.LocalMatch, Is.Null, "no LAN check before a lobby");
            bool lan = false;
            Func<bool> lanCheck = () => lan;
            RoomsHooks.BackInLobby(api, lanCheck, 33);
            Assert.That(api.InstalledCode, Is.EqualTo(33), "what the server's min_version_code is compared with");
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>(), "the phones' votes again for the next paid match");
            Assert.That(api.PaidBound, Is.False, "no match bound to the challenge any more");
            Assert.That(api.ResultDue(), Is.False, "no banner, no report");
            Assert.That(api.LocalMatch, Is.SameAs(lanCheck), "game.gd local_match");
            Bind(api, true);
            Assert.That(api.PaidMatchNow(), Is.True, "a match bound again (its room's next START)");
            lan = true;
            Assert.That(api.PaidMatchNow(), Is.False, "a PLAY WITHOUT INTERNET match is never the paid challenge's");
            Assert.That(api.ResultDue(), Is.False);
            Func<bool> other = () => false;
            RoomsHooks.BackInLobby(api, other, BuildInfo.UnityVersionCode);
            Assert.That(api.LocalMatch, Is.SameAs(lanCheck), "a check set before is kept");
            Assert.That(api.InstalledCode, Is.EqualTo(BuildInfo.HighestRelease().Code), "a test build stands for the newest release it knows");
        }

        /// <summary>The match server's paid match that ends with no results screen is still known when the lobby's notice asks for it: the
        /// end is taken before the phones' votes come back.</summary>
        [Test]
        public void The_End_Of_A_Paid_Match_Is_Kept_For_The_Lobbys_Notice([Values(false, true)] bool phones)
        {
            ServerApi api = PaidHost("t1", "t1", true);
            Bind(api, true);
            api.PaidResult = phones ? (IPaidResult)new PhoneVotes() : new RefereeResult();
            RoomsHooks.BackInLobby(api, () => false, 0);
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>());
            var lines = new List<string>();
            Assert.That(api.ReadPaidEnd(x => lines.Add(x)), Is.EqualTo(!phones));
            Assert.That(lines.Count > 0, Is.EqualTo(!phones), "what the server settled is said");
        }

        [Test]
        public void PrizeBanner_Shows_Only_For_The_Paid_Challenges_Own_Match()
        {
            // G1: the HUD passes ServerApi.ResultDue() (the choke point), never PaidResult.ResultDue(Paid) alone
            var api = PaidHost("t1", "t1", true);
            var banner = new PrizeBanner();
            var view = new Vector2(1280f, 720f);
            Assert.That(api.PaidResult.ResultDue(api.Paid), Is.True, "started and not reported: the challenge's result is due");
            banner.Tick(0.016, api.ResultDue(), api.Paid, view, 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "but no match is bound to it (TRAINING after it): no banner");
            Bind(api, true);
            banner.Tick(0.016, api.ResultDue(), api.Paid, view, 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.Flex), "its own room's match: the banner");
            api.UnbindPaid();
            banner.Tick(0.016, api.ResultDue(), api.Paid, view, 720f);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "unbound again: hidden");
        }
    }
}
