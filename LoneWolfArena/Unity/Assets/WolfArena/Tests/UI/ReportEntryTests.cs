using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// REPORT A PLAYER's places on main (new in Unity, OWNER CHANGE 15 Dec): the results of an online match (REPORT next to
    /// ADD FRIEND for the other real player, friends and blocked players too, never yourself or a bot; the sheet for the
    /// match; Android back closes the sheet first) and a room's seats (a player's menu: REPORT for everyone, KICK for the
    /// host as before; your own seat nothing; the sheet for the room with its paid challenge's id). The sheet itself:
    /// ReportSheetTests.
    /// </summary>
    public sealed class ReportEntryTests
    {
        const string THEM = ReportSheetTests.THEM;
        const string ME = ReportSheetTests.ME;
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        FakePlatform platform;
        GameState game;
        FakeSceneFlow flow;
        FakeReportLink link;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            platform = new FakePlatform { RefreshRate = 60f };
            flow = new FakeSceneFlow();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(platform);
            Services.Register<ISceneFlow>(flow);
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => null;
            ReportHooks.ResetForTests();
            link = new FakeReportLink();
            ReportHooks.Link = link;
        }

        [TearDown]
        public void DropTheServices()
        {
            ReportHooks.ResetForTests();
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        // ------------------------------------------------------------------ the results of an online match

        static GDict OnlineResult(string enemyId = THEM) => new GDict
        {
            { "won", true }, { "draw", false }, { "invalid", false }, { "kills", 3L }, { "damage", 412L }, { "headshots", 1L },
            { "accuracy", 41.6 }, { "time", 187.0 }, { "xp", 250L }, { "enemy", "Rival" }, { "mode", "LONE WOLF" },
            { "mode_id", "lonewolf" }, { "map", "CARGO CAGE" }, { "weapon", "M4" }, { "score_player", 3L }, { "score_bot", 1L },
            { "hp_left", 120L }, { "difficulty", "ONLINE" }, { "taken", 140L }, { "deaths", 1L }, { "assists", 0L },
            { "enemy_id", enemyId }, { "local", false }, { "opponent_left", false },
        };

        static ResultsScreen Results(GDict r, Func<IReadOnlyList<GDict>> rows = null, Func<bool> roomProbe = null)
        {
            var s = new ResultsScreen { Scoreboard = rows };
            if (roomProbe != null)
                s.RoomProbe = roomProbe;
            new VisualElement().Add(s);
            s.Setup(r, null, VIEW);
            return s;
        }

        static IReadOnlyList<GDict> TwoRows() => new List<GDict>
        {
            new GDict { ["me"] = true, ["name"] = "NEO WOLF 7", ["kills"] = 3L },
            new GDict { ["me"] = false, ["name"] = "Rival", ["kills"] = 1L },
        };

        [Test]
        public void AnOnlineMatchHasReportLeftOfAddFriend()
        {
            var s = Results(OnlineResult());
            Assert.That(s.ReportButton, Is.Not.Null);
            Assert.That(s.ReportButton.name, Is.EqualTo("Report"));
            Assert.That(s.ReportButton.text, Is.EqualTo("REPORT"));
            Assert.That(s.FriendButton, Is.Not.Null);
            Assert.That(s.ReportButton.parent, Is.SameAs(s.FriendButton.parent), "in the button band with ADD FRIEND");
            Assert.That(s.Q<VisualElement>("Page2").Contains(s.ReportButton), Is.True, "on page 2, as ADD FRIEND");

            var withTable = Results(OnlineResult(), TwoRows);
            VisualElement head = withTable.Q<VisualElement>("SideHead_1");
            Assert.That(head.Contains(withTable.ReportButton), Is.True, "on the head of the opponent's table");
            Assert.That(withTable.ReportButton.parent, Is.SameAs(withTable.FriendButton.parent));
            Assert.That(withTable.ReportButton.parent.IndexOf(withTable.ReportButton),
                Is.LessThan(withTable.FriendButton.parent.IndexOf(withTable.FriendButton)), "left of ADD FRIEND");
        }

        [Test]
        public void AFriendOrABlockedPlayerCanBeReportedToo()
        {
            game.AddFriend(THEM, "Rival");
            var s = Results(OnlineResult());
            Assert.That(s.FriendButton, Is.Null);
            Assert.That(s.ReportButton, Is.Not.Null);

            game.Block(THEM, "Rival");
            var blocked = Results(OnlineResult());
            Assert.That(blocked.ReportButton, Is.Not.Null);
        }

        [Test]
        public void NoReportAgainstABotOrYourself()
        {
            var training = OnlineResult("");
            training["mode_id"] = "training";
            Assert.That(Results(training).ReportButton, Is.Null, "a bot");
            Assert.That(Results(OnlineResult(ME)).ReportButton, Is.Null, "yourself");
            var local = OnlineResult();
            local["local"] = true;
            Assert.That(Results(local).ReportButton, Is.Null, "a match on this phone");
        }

        [Test]
        public void ReportOpensTheSheetForTheMatch()
        {
            clock.Ms = 5000;
            var r = OnlineResult();
            r[ResultsScreen.MATCH_ROOM_KEY] = "room-7f3a";
            var s = Results(r);
            clock.Ms = 99000;
            s.ShowPage(2);
            s.ReportButton.EmitPressed();
            ReportSheet sheet = ReportHooks.Current;
            Assert.That(sheet, Is.Not.Null);
            Assert.That(sheet.parent, Is.SameAs(s), "over the results");
            ReportTarget t = sheet.Target;
            Assert.That((t.Id, t.Name, t.Ctx, t.CtxId, t.CtxT), Is.EqualTo((THEM, "Rival", "match", "room-7f3a", 1700000005000L)),
                "the match's room and the time the results came up");
            Assert.That(sheet.Q<Label>("Title").text, Is.EqualTo("REPORT RIVAL"));
            sheet.Pick("cheat");
            sheet.SendButton.EmitPressed();
            Assert.That(link.Sent.Count, Is.EqualTo(1));
            Assert.That(link.Sent[0].t.Ctx, Is.EqualTo("match"));

            var odd = OnlineResult();
            odd[ResultsScreen.MATCH_ROOM_KEY] = "room 7f3a!";
            var s2 = Results(odd);
            s2.ReportButton.EmitPressed();
            Assert.That(ReportHooks.Current.Target.CtxId, Is.EqualTo(""), "an id the server would refuse is left out");
        }

        [Test]
        public void AndroidBackClosesTheSheetFirst()
        {
            var s = Results(OnlineResult());
            s.ShowPage(2);
            s.ReportButton.EmitPressed();
            ReportSheet sheet = ReportHooks.Current;
            s.GoBack();
            Assert.That(sheet.IsClosed, Is.True);
            Assert.That(s.Page, Is.EqualTo(2), "only the sheet closed");
            s.GoBack();
            Assert.That(s.Page, Is.EqualTo(1));
            s.GoBack();
            Assert.That(flow.Count("goto_lobby"), Is.EqualTo(1));
        }

        [Test]
        public void ACustomRoomsMatchReportsItsOtherPlayer()
        {
            var s = Results(OnlineResult(), null, () => true);
            Assert.That(s.IsRoomMatch, Is.True);
            Assert.That(s.ReportButton, Is.Not.Null);
            s.ReportButton.EmitPressed();
            Assert.That(ReportHooks.Current.Target.Id, Is.EqualTo(THEM));
            Assert.That(ReportHooks.Current.Target.Ctx, Is.EqualTo("match"));
        }

        // ------------------------------------------------------------------ a room's seats

        RoomsScreen Room(bool host, FakeRoomsLink rooms, FakeRoomsServer server, RoomsEnv env = null)
        {
            rooms.RoomCode = host ? "123456" : "";
            var screen = new RoomsScreen(rooms, server, env ?? new RoomsEnv());
            new VisualElement().Add(screen);
            return screen;
        }

        [Test]
        public void TheHostStillGetsKickFromASeatsMenu()
        {
            var rooms = new FakeRoomsLink();
            var screen = Room(true, rooms, new FakeRoomsServer());
            screen.SeatTapped(THEM);
            Assert.That(screen.PopupOpen, Is.True);
            VisualElement menu = screen.Q<VisualElement>("PlayerMenu");
            Assert.That(menu, Is.Not.Null);
            Assert.That(menu.Q<Label>("Title").text, Is.EqualTo("A PLAYER"), "a member the group does not name");
            Assert.That(menu.Q<UiButton>("SeatReport").text, Is.EqualTo("REPORT"));
            UiButton kick = menu.Q<UiButton>("SeatKick");
            Assert.That(kick.text, Is.EqualTo("KICK"));
            kick.EmitPressed();
            Assert.That(screen.Q<VisualElement>("PlayerMenu"), Is.Null);
            Assert.That(screen.Q<Label>("Title").text, Is.EqualTo("KICK PLAYER?"), "KICK asks first, as before");
            screen.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(rooms.Calls, Does.Contain("kick:" + THEM));
            Assert.That(link.Sent, Is.Empty);
        }

        [Test]
        public void APlayerOfTheRoomGetsReportOnly()
        {
            var rooms = new FakeRoomsLink();
            var screen = Room(false, rooms, new FakeRoomsServer());
            screen.SeatTapped(THEM);
            VisualElement menu = screen.Q<VisualElement>("PlayerMenu");
            Assert.That(menu, Is.Not.Null);
            Assert.That(menu.Q<UiButton>("SeatKick"), Is.Null, "only the host kicks");
            Assert.That(menu.Q<UiButton>("SeatReport"), Is.Not.Null);
            menu.Q<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(screen.PopupOpen, Is.False);
            Assert.That(ReportHooks.Current, Is.Null);
        }

        [Test]
        public void YourOwnSeatOrASeatWithNoAccountHasNoReport()
        {
            var rooms = new FakeRoomsLink();
            var player = Room(false, rooms, new FakeRoomsServer());
            player.SeatTapped(rooms.MyId);
            Assert.That(player.PopupOpen, Is.False);
            player.SeatTapped("you");
            Assert.That(player.PopupOpen, Is.False, "no account id: nothing to report, and only the host kicks");

            var hostLink = new FakeRoomsLink();
            var host = Room(true, hostLink, new FakeRoomsServer());
            host.SeatTapped(hostLink.MyId);
            Assert.That(host.PopupOpen, Is.False);
            host.SeatTapped("you");
            Assert.That(host.Q<VisualElement>("PlayerMenu"), Is.Null);
            Assert.That(host.Q<Label>("Title").text, Is.EqualTo("KICK PLAYER?"), "the host's KICK question at once, as before");

            link.MyId = THEM;
            var self = Room(false, new FakeRoomsLink(), new FakeRoomsServer());
            self.SeatTapped(THEM);
            Assert.That(self.PopupOpen, Is.False, "the account of this phone is never reported");
        }

        [Test]
        public void ReportFromASeatOpensTheSheetOverTheRoom()
        {
            var rooms = new FakeRoomsLink();
            var server = new FakeRoomsServer { RoomPaidNow = new GDict { ["tid"] = "t-5a1c", ["fee"] = 10L, ["role"] = "guest" } };
            int closed = 0;
            var env = new RoomsEnv { Close = () => closed++ };
            var screen = Room(false, rooms, server, env);
            screen.SeatTapped(THEM);
            screen.Q<UiButton>("SeatReport").EmitPressed();
            Assert.That(screen.PopupOpen, Is.False, "the menu gave way to the sheet");
            ReportSheet sheet = ReportHooks.Current;
            Assert.That(sheet, Is.Not.Null);
            Assert.That(sheet.parent, Is.SameAs(screen));
            ReportTarget t = sheet.Target;
            Assert.That((t.Id, t.Name, t.Ctx, t.CtxId, t.CtxT), Is.EqualTo((THEM, "", "room", "t-5a1c", 0L)), "the paid challenge's id");
            Assert.That(sheet.Q<Label>("Title").text, Is.EqualTo("REPORT A PLAYER"));

            screen.Back();
            Assert.That(sheet.IsClosed, Is.True, "Android back closes the sheet...");
            Assert.That(closed, Is.EqualTo(0), "... not the room");

            server.RoomPaidNow = new GDict();
            screen.SeatTapped(THEM);
            screen.Q<UiButton>("SeatReport").EmitPressed();
            Assert.That(ReportHooks.Current.Target.CtxId, Is.EqualTo(""), "a free room names no room");
        }

        // ------------------------------------------------------------------ a room's invite (the share sheet: sp-fixnow)

        [Test]
        public void ShareSendsTheInviteWithTheDownloadPageToThePhonesShareSheet()
        {
            const string page = "https://downloads.example.invalid/get";
            var shared = new List<string>();
            var copied = new List<string>();
            bool opens = true;
            var env = new RoomsEnv
            {
                ShareText = text => { shared.Add(text); return opens; },
                DownloadLink = () => page,
                ClipboardSet = copied.Add,
            };
            var screen = Room(true, new FakeRoomsLink(), new FakeRoomsServer(), env);
            screen.Show("room");
            UiButton share = screen.Q<UiButton>("RoomShare");
            Assert.That(share, Is.Not.Null, "a phone with a share sheet");
            Assert.That(share.text, Is.EqualTo(RoomTexts.SHARE));
            Assert.That(share.parent, Is.SameAs(screen.Q<UiButton>("RoomCopyId").parent), "beside COPY");
            share.EmitPressed();
            Assert.That(shared, Is.EqualTo(new[] { "JOIN MY CUSTOM ROOM! ROOM ID: 123456 GET THE GAME: " + page }));
            Assert.That(copied, Is.Empty, "the sheet opened: nothing copied");
            opens = false;
            share.EmitPressed();
            Assert.That(shared.Count, Is.EqualTo(2));
            Assert.That(copied, Is.EqualTo(new[] { shared[1] }), "the sheet did not open: the invite is copied, as COPY copies");
            Assert.That(screen.Q<Label>("RoomsNote").text, Is.EqualTo(RoomTexts.COPIED));
        }

        [Test]
        public void NoShareSheetNoShare()
        {
            var screen = Room(true, new FakeRoomsLink(), new FakeRoomsServer());
            screen.Show("room");
            Assert.That(screen.Q<UiButton>("RoomCopyId"), Is.Not.Null);
            Assert.That(screen.Q<UiButton>("RoomShare"), Is.Null, "no share sheet (the Editor, tests): the page as Godot's");
        }

        /// <summary>App's Platform as a room's invite sees it: a phone's platform with a share sheet (IShareSheet beside
        /// IPlatform), the texts it was given with their titles.</summary>
        sealed class SharingPlatform : IPlatform, IShareSheet
        {
            public readonly List<string> Shared = new List<string>();
            public bool Opens = true;

            public bool ShareText(string text, string title)
            {
                Shared.Add(text + " | " + title);
                return Opens;
            }

            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
            public bool HasFeature(string tag) => string.Equals(tag, "mobile", StringComparison.Ordinal);
            public void Vibrate(int ms) { }
            public int VirtualKeyboardHeight => 0;
            public string ClipboardGet() => "";
            public void ClipboardSet(string text) { }
            public void OpenUrl(string url) { }
            public float ScreenRefreshRate => 60f;
            public float[] SafeAreaInsets => new float[4];
            public bool MicGranted => false;
            public void RequestMic(Action<bool> done) => done?.Invoke(false);
            public string SigningCheck(IList<byte[]> acceptedCertSha256) => "ok";
            public string ArchitectureName => "arm64";
            public bool PerAppIds() => true;
        }

        [Test]
        public void EveryRoomsEnvMadeOnAPhoneSharesThroughItsShareSheet()
        {
            // The lobby's host of the room screens makes its RoomsEnv with the clipboard alone (no share wiring of its own):
            // on a phone each RoomsEnv starts with the platform's share sheet under SHARE_TITLE and the server's download
            // page, so SHARE shows there; the Editor, tests and a platform with no sheet keep Godot's page.
            Func<bool> saved = RoomsEnv.OnPhone;
            try
            {
                var phone = new SharingPlatform();
                Services.Register<IPlatform>(phone);
                RoomsEnv.OnPhone = () => false;
                Assert.That(new RoomsEnv().ShareText, Is.Null, "not a phone (the Editor): no SHARE");
                RoomsEnv.OnPhone = () => true;
                var copied = new List<string>();
                var env = new RoomsEnv { ClipboardSet = copied.Add };    // (as the lobby's host makes it)
                Assert.That(env.ShareText, Is.Not.Null, "a phone with a share sheet");
                Assert.That(env.DownloadLink(), Is.EqualTo(""), "no server: no download page");
                var screen = Room(true, new FakeRoomsLink(), new FakeRoomsServer(), env);
                screen.Show("room");
                UiButton share = screen.Q<UiButton>("RoomShare");
                Assert.That(share, Is.Not.Null, "SHARE beside COPY");
                share.EmitPressed();
                Assert.That(phone.Shared, Is.EqualTo(new[] { "JOIN MY CUSTOM ROOM! ROOM ID: 123456 | " + RoomTexts.SHARE_TITLE }),
                    "the invite through the phone's share sheet, under the invite's title");
                Assert.That(copied, Is.Empty);
                phone.Opens = false;
                share.EmitPressed();
                Assert.That(copied, Is.EqualTo(new[] { "JOIN MY CUSTOM ROOM! ROOM ID: 123456" }), "no sheet opened: copied as COPY does");

                // the server's download page goes with the invite (ServerApi.UpdateUrl: cfg update_url, kept on the game's site)
                var api = new ServerApi(null, clock, files, game, log);
                string page = "https://" + ServerApi.UPDATE_HOSTS[0] + "/get";
                api.SetCfg(ServerApi.CleanCfg(new GDict { { "update_url", page } }));
                Services.Register(api);
                Assert.That(new RoomsEnv().DownloadLink(), Is.EqualTo(page));

                Services.Register<IPlatform>(platform);         // a platform with no share sheet
                Assert.That(new RoomsEnv().ShareText, Is.Null, "no share sheet: no SHARE");
                RoomsEnv.OnPhone = null;
                Assert.That(RoomsEnv.PhoneShare(), Is.Null);
            }
            finally
            {
                RoomsEnv.OnPhone = saved;
            }
        }
    }
}
