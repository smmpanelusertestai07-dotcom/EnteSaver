using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The lobby's screen (scripts/lobby.gd and lobby_dialogs.gd on main, 041233d) as a player uses it: what it builds
    /// (the player card, the wallets, FRIENDS and the gear, WARDROBE and GUNS, the joined bar of the mode and PLAY),
    /// PLAY for each route (TRAINING GROUND's match card and its way on to the arena, an online one with and without the
    /// online lane's hook, a dimmed PLAY's reason), the mode page with its list and its PLAY, the TEAM box's tiles, the pages
    /// other lanes build (their hooks, or a stand-in page each), the name editor (asked once of a new player), and
    /// Android back (the layers, a search, the quit question and QUIT).
    /// </summary>
    public class LobbyTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        FakeSceneFlow flow;
        GameState game;

        /// <summary>The online lane's side of the lobby as a test sets it (LobbyHooks.Online).</summary>
        sealed class FakeOnline : ILobbyOnline
        {
            public readonly List<string> Starts = new List<string>();
            public string Why = "", ThenSearches = "";     // (START's search runs from the tap on)
            public string Searching = "";
            public int Players;
            public bool Member, Room, Waiting, Code;
            public string Leader = "";
            public int Cancels;
            public double Elapsed = -1.0;           // the search's time (below 0: the tab counts its frames)
            public string Status = "";
            public int Found, Needed;
            public GDict GroupNow = new GDict();
            public readonly List<string> Modes = new List<string>();

            public string Start(Lobby lobby, string route, int size)
            {
                Starts.Add(route + " " + size);
                if (ThenSearches.Length != 0)
                    Searching = ThenSearches;
                return Why;
            }

            public string SearchKind() => Searching;

            public void CancelSearch()
            {
                Cancels++;
                Searching = "";
            }

            public double SearchElapsed() => Elapsed;
            public string SearchStatus() => Status;

            public void SearchPlayers(out int found, out int needed)
            {
                found = Found;
                needed = Needed;
            }

            public GDict Group() => GroupNow;
            public void SetGroupMode(string mode, int size, bool duel) => Modes.Add(mode + " " + size + (duel ? " duel" : ""));
            public int GroupPlayers() => Players;
            public bool IsMember() => Member;
            public string LeaderName() => Leader;
            public bool InRoom() => Room;
            public bool DuelWaiting() => Waiting;
            public bool CodeOpen() => Code;
            public void SetCodeJoin(bool on) => Code = on;
            public VisualElement CodeRow(Lobby lobby, bool member) => null;
        }

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;              // every scene in (an app's SceneFlow would say which)
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            flow = new FakeSceneFlow();
            // a new install's settings and a player who has a name (make_ui.gd's lobby profile)
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(flow);
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });     // SETTINGS'
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
        }

        [TearDown]
        public void DropTheServices()
        {
            BanNotice.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            CupsHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Lobby Make()
        {
            var view = new Lobby();
            view.Ready(VIEW);
            return view;
        }

        static string Caption(UiButton b) => ((Label)UiKit.Child(b, "Caption")).text;

        static UiButton Button(VisualElement under, string name)
        {
            var b = under.Q<UiButton>(name);
            Assert.That(b, Is.Not.Null, "a button " + name);
            return b;
        }

        /// <summary>The page or popup open over the lobby, with its title (a page's PageTitle, a popup's Title).</summary>
        static string OpenTitle(Lobby view)
        {
            var m = view.Dialogs.Modal;
            Assert.That(m, Is.Not.Null, "something is open over the lobby");
            var t = m.Q<Label>("PageTitle") ?? m.Q<Label>("Title");
            return t?.text;
        }

        static void AssertStubPage(Lobby view, string title)
        {
            Assert.That(OpenTitle(view), Is.EqualTo(title), "the stand-in page");
            Assert.That(view.Dialogs.Modal.Q<Label>("StubNote").text, Is.EqualTo(LobbyHooks.STUB_TEXT));
            Button(view.Dialogs.Modal, "Close").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "its X closes it");
        }

        List<string> Marks()
        {
            var marks = new List<string>();
            foreach (var line in log.Lines)
                if (line.StartsWith("[LoneWolf] ", StringComparison.Ordinal))
                    marks.Add(line);
            return marks;
        }

        // ------------------------------------------------------------------ the screen

        [Test]
        public void TheLobbyIsBuiltWithItsBarsTheModeCardAndStart()
        {
            game.TeamMatch = new GDict { ["size"] = 2L };
            game.Practice = true;
            var view = Make();
            Assert.That(view.name, Is.EqualTo("Lobby"));
            Assert.That(game.TeamMatch.IsEmpty(), Is.True, "no team match left over");
            Assert.That(game.Practice, Is.False, "the dummy is the TRAINING button's match only");
            Assert.That(Caption(view.StartButton), Is.EqualTo("PLAY"));
            Assert.That(view.Q("Logo"), Is.Null, "no logo in the lobby");
            Assert.That(view.StartButton.Disabled, Is.False);
            Assert.That(UiLayout.IsVisible(view.StartReason), Is.False, "a bright START");
            Assert.That(view.ModeName.text, Is.EqualTo("TRAINING GROUND"));
            Assert.That(view.ModeFormat.text, Is.EqualTo("Cargo Cage  ·  Bot: Easy"), "a new player's");
            Assert.That(view.PlayerName.text, Is.EqualTo("NEO WOLF 7"));
            Assert.That(view.PlayerLevel.text, Is.EqualTo("LV 1"));
            Assert.That(view.WalletBar.Q<UiButton>("CoinPill"), Is.Not.Null);
            Assert.That(view.WalletBar.Q<UiButton>("GemPill"), Is.Not.Null);
            Assert.That(LobbyWallets.WalletText(false), Is.EqualTo("--"), "no server: not said yet");
            Assert.That(UiLayout.IsVisible(view.NoticeLine), Is.False, "nothing to say");
            Assert.That(view.FriendsButton, Is.Not.Null);
            Assert.That(view.SettingsButton, Is.Not.Null);
            Assert.That(view.BottomBar.Q<UiButton>("BundlesButton").text, Is.EqualTo("WARDROBE"));
            Assert.That(view.BottomBar.Q<UiButton>("GunsButton").text, Is.EqualTo("GUNS"));
            Assert.That(view.BottomBar.Q<UiButton>("ProfileButton"), Is.Null, "PROFILE has one door: the player's own card");
            Assert.That(UiLayout.IsVisible(view.WaitLeader), Is.False);
            Assert.That(UiLayout.IsVisible(view.MatchingPlate), Is.False);
            Assert.That(UiLayout.IsVisible(view.SizeBoxButton), Is.True);
            Assert.That(view.Dialogs.Modal, Is.Null, "a player with a name: nothing asked");
            Assert.That(audio.Music, Is.EqualTo(new[] { (Lobby.MUSIC, Lobby.MUSIC_DB) }));
            Assert.That(Lobby.MUSIC, Is.EqualTo("lobby_music"));
            Assert.That(Marks(), Is.EqualTo(new[] { "[LoneWolf] lobby ready" }));
            Assert.That(view.ModalOpen(), Is.False);
            for (int i = 0; i < 30; i++)
                view.Process(1.0 / 60.0);
            Assert.That(view.BeforeFirstFrame, Is.False);
            Assert.That(flow.Calls, Is.Empty);
        }

        [Test]
        public void TheCardsWordsKeepALabelsOwnAlignment()
        {
            // a Godot Label inside a Button is left and top aligned; a UiButton centres its text, which its children
            // would inherit
            var view = Make();
            foreach (var l in new[] { view.PlayerName, view.PlayerLevel, view.ModeName, view.ModeFormat })
                Assert.That(l.style.unityTextAlign.value, Is.EqualTo(TextAnchor.UpperLeft), l.name);
            Assert.That(view.StartReason.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleCenter), "StartReason: centred");
        }

        [Test]
        public void ThePingChipIsTheTopBarsLastItemAndShowsTheRelaysRoundTrip()
        {
            var view = Make();
            var row = view.Q<UiBox>("TopRight");
            Assert.That(row, Is.Not.Null);
            Assert.That(row.IndexOf(view.FriendsButton), Is.EqualTo(0));
            Assert.That(row.IndexOf(view.SettingsButton), Is.EqualTo(1));
            Assert.That(row.IndexOf(view.Ping), Is.EqualTo(2), "rightmost, as net_ping.gd's chip");
            Assert.That(view.Ping.name, Is.EqualTo("PingChip"));
            Assert.That(view.Ping.style.minWidth.value.value, Is.EqualTo(68f), "68 x 56 (custom_minimum_size)");
            Assert.That(view.Ping.style.minHeight.value.value, Is.EqualTo(56f));
            Assert.That(view.Ping.pickingMode, Is.EqualTo(PickingMode.Position), "it takes its touches");
            Assert.That(view.Ping.Shown, Is.EqualTo(-2L), "not looked at before the first frame");
            view.Process(1.0 / 60.0);
            Assert.That(view.Ping.Shown, Is.EqualTo(-1L), "no relay: offline");
            Assert.That(PingChip.Value(null), Is.EqualTo(-1L));
            view.Ping.ShowNumber();
            Assert.That(view.Ping.NumberShown, Is.True, "a tap shows the number");
            for (int i = 0; i < 230; i++)
                view.Process(1.0 / 60.0);
            Assert.That(view.Ping.NumberShown, Is.True, "for SHOW_S (4 s)");
            for (int i = 0; i < 20; i++)
                view.Process(1.0 / 60.0);
            Assert.That(view.Ping.NumberShown, Is.False, "then the mark alone");
            Assert.That(PingChip.SHOW_S, Is.EqualTo(4.0));
        }

        // the picture of TRAINING GROUND in the second hall
        const string SHED = UiKit.MAP_DIR + "coach_shed/practice.jpg";

        [Test]
        public void TheDotOfTheWifiMarkIsBrightOverItsShade()
        {
            var ci = new RecordingCanvas(new FlatMetrics()) { Size = PingChip.SIZE };
            NetPingDraw.Draw(ci, new Vector2(2f, 28f), 20f, 40, 17, 1f, true);
            var dots = ci.Calls.FindAll(c => c.Op == "draw_circle");
            Assert.That(dots.Count, Is.EqualTo(2));
            Assert.That((float)dots[0]["radius"], Is.GreaterThan((float)dots[1]["radius"]), "the shade first");
            Assert.That((Color)dots[1]["color"], Is.EqualTo(NetPingDraw.ToColor(NetPing.Color(40))), "then the dot");
        }

        sealed class FlatMetrics : ITextMetrics
        {
            public float StringWidth(string kind, string text, int size) => 0.55f * size * (text?.Length ?? 0);
            public float Ascent(string kind, int size) => 0.95f * size;
            public float Descent(string kind, int size) => 0.25f * size;
        }

        [Test]
        public void EveryModeHasItsArtAndItsPartFitsTheTexture()
        {
            // our own pictures (Art/Look): two of our people facing off, all four for a team, one of them at the target, and the second hall
            var pictures = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (m, type, hall, file) in new[] { ("lonewolf", "solo", 1, "duel.jpg"), ("lonewolf", "duel", 1, "duel.jpg"),
                ("lonewolf", "duo", 1, "squad.jpg"), ("lonewolf", "squad", 2, "squad.jpg"), ("training", "solo", 1, "practice.jpg"),
                ("training", "squad", 1, "practice.jpg"), ("training", "solo", 2, SHED), ("training", "squad", 2, SHED) })
            {
                var art = Lobby.ArtOf(m, type, hall);
                Assert.That(art.path, Is.EqualTo(file == SHED ? SHED : UiKit.LOOK_DIR + file), m + ", " + type + ", hall " + hall);
                var tex = UiKit.Texture(art.path);
                Assert.That(tex, Is.Not.Null, m + ": " + art.path + " is in the art folders");
                Assert.That(art.part.xMax, Is.LessThanOrEqualTo(tex.width), m + ": the part is inside the texture");
                Assert.That(art.part.yMax, Is.LessThanOrEqualTo(tex.height), m);
                // the mode page shows it over two thirds of the page: as many points as a phone's screen has there
                Assert.That(art.part.width, Is.GreaterThanOrEqualTo(1500f), "large enough for the mode page");
                pictures.Add(art.path);
            }
            Assert.That(pictures.Count, Is.EqualTo(4));
            Assert.That(Lobby.ArtOf(null, null), Is.EqualTo(Lobby.MODE_ART[GameState.DEFAULT_MODE]), "a mode nobody knows");
        }

        /// <summary>A place that is lower than the picture keeps its people's heads: a fifth of what is cut away goes at the upper edge.</summary>
        [Test]
        public void AModesPictureIsCutAtTheFeetMoreThanAtTheHeads()
        {
            foreach (var (m, type) in new[] { ("lonewolf", "solo"), ("lonewolf", "squad"), ("training", "solo") })
            {
                var part = Lobby.ArtOf(m, type).part;
                Rect Cut(float w, float h)
                {
                    var ci = new RecordingCanvas { Size = new Vector2(w, h) };
                    Lobby.DrawModeArt(ci, m, new Rect(0f, 0f, w, h), type);
                    return (Rect)ci.Calls.Find(c => c.Op == "draw_texture_rect_region")["src_rect"];
                }
                Rect cut = Cut(640f, 200f);
                Assert.That(cut.width, Is.EqualTo(part.width).Within(0.01f), m + ": its whole width");
                Assert.That(cut.height, Is.EqualTo(500f).Within(0.01f));
                Assert.That(cut.y - part.y, Is.EqualTo((part.height - 500f) * Lobby.ART_UP).Within(0.01f), m + ": the upper edge");
                Assert.That(cut.yMax, Is.LessThan(part.yMax));
                cut = Cut(200f, 200f);
                Assert.That((cut.width, cut.height, cut.center.x), Is.EqualTo((800f, 800f, part.center.x)), m + ": a narrow place shows the middle");
            }
        }

        [Test]
        public void TheHeroTurnsOnlyInTheZoneRoundHim()
        {
            Assert.That(Lobby.InDragZone(new Vector2(640f, 360f), VIEW), Is.True);
            Assert.That(Lobby.InDragZone(new Vector2(400f, 360f), VIEW), Is.True, "0.31 of the width");
            Assert.That(Lobby.InDragZone(new Vector2(300f, 360f), VIEW), Is.False, "the left: the menus");
            Assert.That(Lobby.InDragZone(new Vector2(900f, 360f), VIEW), Is.False, "the right: the mode card and START");
            Assert.That(Lobby.InDragZone(new Vector2(640f, 40f), VIEW), Is.False, "the top bar");
            Assert.That(Lobby.InDragZone(new Vector2(640f, 650f), VIEW), Is.False, "the bottom");
        }

        // ------------------------------------------------------------------ START

        [Test]
        public void StartInTrainingGroundLoadsTheMatchCardThenTheArena()
        {
            var view = Make();
            view.StartButton.EmitPressed();
            Assert.That(game.TeamMatch.IsEmpty(), Is.True, "the 1 vs 1: team_match {}");
            Assert.That(game.Online, Is.False);
            Assert.That(view.StartButton.Disabled, Is.True, "START greyed");
            Assert.That(Caption(view.StartButton), Is.EqualTo("LOADING"));
            Assert.That(view.Match, Is.Not.Null, "the match card over the lobby");
            Assert.That(view.Match.parent, Is.SameAs(view));
            Assert.That(view.Match.name, Is.EqualTo("MatchLoading"));
            Assert.That(view.Match.Q<Label>("MatchMode").text, Is.EqualTo("TRAINING GROUND"));
            Assert.That(view.ModalOpen(), Is.True, "the hero is not turned under the card");
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "back does nothing while the match loads");
            view.StartButton.EmitPressed();
            Assert.That(view.Q<VisualElement>("MatchLoading"), Is.SameAs(view.Match), "one card");
            for (int f = 1; f < 72; f++)
                view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.Empty, "the card is up MATCH_MIN_S");
            view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }));
        }

        [Test]
        public void StartInTrainingGroundsDuoPlaysWithBotsOnThisPhone()
        {
            game.SetTeamType("duo");
            var view = Make();
            view.StartButton.EmitPressed();
            Assert.That(GV.Int(game.TeamMatch["size"]), Is.EqualTo(2));
            Assert.That(game.TeamMatch["mode_id"], Is.EqualTo("training"));
            var roster = (List<object>)game.TeamMatch["roster"];
            Assert.That(roster.Count, Is.EqualTo(4));
            Assert.That(((GDict)roster[0])["name"], Is.EqualTo("NEO WOLF 7"));
            Assert.That(view.Match.Q<Label>("MatchBadge").text, Is.EqualTo(" DUO "));
            Assert.That(GameScenes.ArenaScene(game.TeamMatch), Is.EqualTo(SceneNames.TeamArena), "game.gd's team arena");
        }

        /// <summary>G1, the paid guard: a server whose paid challenge `tid` started (its START reached the server) and has no
        /// match bound to it (ServerApi.Paid's and PaidBound's setters are the server's own: reached by reflection); `started`
        /// false: its room waits for START.</summary>
        ServerApi PaidStarted(string tid, bool reported = false, bool started = true)
        {
            var api = new ServerApi(null, clock, null, game, log);
            var paid = new GDict { ["tid"] = tid, ["role"] = "host", ["fee"] = 20L, ["size"] = 2L, ["started"] = started };
            if (reported)
                paid["reported"] = true;
            typeof(ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(api, new object[] { paid });
            Services.Register(api);
            return api;
        }

        /// lobby.gd load_match: while a paid challenge holds this phone no match against bots starts: its notice, every time, and
        /// OK leaves the lobby as it was.
        [Test]
        public void NoBotMatchStartsWhileAPaidRoomHoldsThePhone([Values(false, true)] bool started, [Values("solo", "duo")] string size)
        {
            string why = started ? "YOUR PAID MATCH HAS NOT STARTED: TAP START IN THE ROOM AGAIN, OR LEAVE THE ROOM. IF NOBODY PLAYS IT, EVERY ENTRY FEE COMES BACK BY ITSELF."
                : "YOU ARE IN A PAID ROOM: LEAVE IT FIRST.";
            game.SetTeamType(size);
            var api = PaidStarted("t7", false, started);
            var view = Make();
            foreach (string tap in new[] { "START", "START", "PRACTICE", "BOTS" })
            {
                if (tap == "START")
                    view.StartButton.EmitPressed();
                else if (tap == "PRACTICE")
                    view.StartPractice();
                else
                {
                    game.TeamMatch = new GDict { ["size"] = 2L };      // (a team nobody joined, filled with bots: TeamMatchPopup)
                    view.LoadMatch(false);
                }
                Assert.That(OpenTitle(view), Is.EqualTo("PAID MATCH"), tap);
                Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo(why), tap);
                Assert.That(view.Match, Is.Null, tap + ": no match card");
                Assert.That(game.Practice, Is.False, tap + ": the target dummy is not chosen");
                Assert.That(game.TeamMatch.IsEmpty(), Is.True, tap + ": nor a team against bots");
                Button(view.Dialogs.Modal, "NoticeOk").EmitPressed();
                Assert.That(view.Dialogs.Modal, Is.Null, tap + ": OK is back in the lobby");
                Assert.That(view.Match, Is.Null, tap + ": and no match");
                Assert.That(view.StartButton.Disabled, Is.False, tap);
                Assert.That(Caption(view.StartButton), Is.EqualTo("PLAY"), tap);
            }
            Assert.That(flow.Calls, Is.Empty, "the lobby stays");
            Assert.That(api.ResultDue(), Is.False);
            view.LoadMatch(true);                          // (a match its ticket found: the paid one itself)
            Assert.That(view.Dialogs.Modal, Is.Null, "an online match is not held back");
            Assert.That(view.Match, Is.Not.Null);
        }

        [Test]
        public void ATryThatMayNotStartLeavesNoGunBehind()
        {
            PaidStarted("t7", false, false);
            var view = Make();
            view.StartPractice("ak");
            Assert.That(OpenTitle(view), Is.EqualTo("PAID MATCH"));
            Assert.That(game.TryGun, Is.Empty, "no later training starts with it");
            Assert.That(GunsPage.Tried, Is.Empty, "and no later lobby opens its page");
        }

        [Test]
        public void TrainingWaitsForASentChallengesAnswer()
        {
            // lobby.gd start_practice: "duel_waiting() or Game.cloud_service().waiting_for_id() != """: the leader's DUEL, and
            // any challenge this phone sent (its match may start any moment)
            ChallengePhones.Fresh();
            try
            {
                (MemRelay relay, MemRelay.Phone a, MemRelay.Phone b) = ChallengePhones.TwoPhones();
                Services.Register(a.C);
                var view = Make();
                ChallengePhones.Challenge(relay, a, b);
                Assert.That(a.C.WaitingForId(), Is.EqualTo(b.C.MyId));
                view.StartPractice();
                Assert.That(OpenTitle(view), Is.EqualTo("TRAINING"));
                Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("WAIT FOR THE DUEL'S ANSWER FIRST"));
                Assert.That(game.Practice, Is.False);
                Assert.That(view.Match, Is.Null, "no match loads");
                view.Dialogs.CloseModal();
                a.C.CancelInvite(true);
                view.StartPractice();
                Assert.That(game.Practice, Is.True, "called off (or answered): the target dummy");
                Assert.That(view.Match, Is.Not.Null);
            }
            finally
            {
                ChallengePhones.Forget();
            }
        }

        [Test]
        public void ALobbyUnbindsThePaidMatchAndAReportedChallengeAsksNothing()
        {
            var api = PaidStarted("t10");
            typeof(ServerApi).GetProperty("PaidBound").GetSetMethod(true).Invoke(api, new object[] { true });
            Assert.That(api.PaidMatchNow(), Is.True, "(its room's match was bound)");
            var view = Make();
            Assert.That(api.PaidBound, Is.False, "a lobby again: no match is the paid challenge's now");
            PaidStarted("t11", true);                      // (its result reported: a referee's match, or this phone's vote)
            view = Make();
            view.StartButton.EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "nothing to say of a reported challenge");
            Assert.That(view.Match, Is.Not.Null, "TRAINING loads at once");
        }

        [Test]
        public void WithoutTheTeamArenaTrainingGroundsDuoDimsStartAndSaysSo()
        {
            GameScenes.SceneIn = s => s != SceneNames.TeamArena;     // a build whose team arena has no entry yet
            game.SetTeamType("squad");
            var view = Make();
            Assert.That(UiLayout.IsVisible(view.StartReason), Is.True, "START dimmed");
            Assert.That(view.StartReason.text, Is.EqualTo(LobbyHooks.STUB_TEXT));
            view.StartButton.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("TRAINING GROUND SQUAD"), "never the 1 vs 1 in its place");
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("NOT IN THIS BUILD YET"));
            Assert.That(view.Match, Is.Null, "no match card");
            Assert.That(game.TeamMatch.IsEmpty(), Is.True);
            Assert.That(view.StartButton.Disabled, Is.False);
            view.Dialogs.CloseModal();
            game.SetTeamType("solo");
            view.RefreshMode();
            Assert.That(UiLayout.IsVisible(view.StartReason), Is.False, "SOLO plays in the Arena");
            game.Mode = "lonewolf";
            game.SetTeamType("duo");
            view.RefreshMode();
            Assert.That(UiLayout.IsVisible(view.StartReason), Is.False, "LONE WOLF DUO is the online lane's");
            GameScenes.SceneIn = null;
            game.Mode = "training";
            view.RefreshMode();
            Assert.That(UiLayout.IsVisible(view.StartReason), Is.False, "with the team arena in: the bright START");
            view.StartButton.EmitPressed();
            Assert.That(view.Match, Is.Not.Null, "the match card");
            for (int f = 0; f < 80; f++)
                view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }));
        }

        [Test]
        public void AMatchThatCouldNotStartIsSaidWhenTheLobbyIsBack()
        {
            GameScenes.PendingNotice = ("LONE WOLF DUO", ServerApi.CLOSED_TEXT);
            var view = Make();
            Assert.That(OpenTitle(view), Is.EqualTo("LONE WOLF DUO"));
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("NOT AVAILABLE RIGHT NOW"));
            Assert.That(GameScenes.PendingNotice, Is.Null, "said once");
            view.Dialogs.CloseModal();
            var again = Make();
            Assert.That(again.Dialogs.Modal, Is.Null);
        }

        [Test]
        public void AnOnlineStartWithoutTheOnlineLaneSaysItIsNotAvailable()
        {
            game.Mode = "lonewolf";
            var view = Make();
            Assert.That(view.ModeName.text, Is.EqualTo("LONE WOLF"));
            Assert.That(view.ModeFormat.text, Is.EqualTo("Cargo Cage"));
            view.StartButton.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("LONE WOLF SOLO"));
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(view.Match, Is.Null);
            Assert.That(view.StartButton.Disabled, Is.False);
            Button(view.Dialogs.Modal, "NoticeOk").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null);
            // DUO: FILL EMPTY PLACES on (a new install's) asks the online lane; off, a solo's DUO says why first
            game.SetTeamType("duo");
            view.RefreshMode();
            view.StartButton.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("LONE WOLF DUO"));
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo(ServerApi.CLOSED_TEXT));
            game.Settings["team_fill"] = false;
            view.StartButton.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("LONE WOLF DUO"));
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo(LobbyRules.FillOffNotice(2).text));
            Assert.That(flow.Calls, Is.Empty);
        }

        [Test]
        public void AnOnlineStartGoesToTheOnlineLanesHook()
        {
            var online = new FakeOnline();
            LobbyHooks.Online = online;
            game.Mode = "lonewolf";
            var view = Make();
            view.StartButton.EmitPressed();
            Assert.That(online.Starts, Is.EqualTo(new[] { "quick 1" }), "QUICK MATCH: the one hook");
            Assert.That(view.Dialogs.Modal, Is.Null, "the search goes on");
            online.Why = "SERVER IS FULL";
            game.SetTeamType("squad");
            view.RefreshMode();
            view.StartButton.EmitPressed();
            Assert.That(online.Starts, Is.EqualTo(new[] { "quick 1", "team_search 4" }));
            Assert.That(OpenTitle(view), Is.EqualTo("LONE WOLF SQUAD"), "the hook's refusal in a notice");
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("SERVER IS FULL"));
            view.Dialogs.CloseModal();
            // DUEL in a group of two
            online.Why = "";
            online.Players = 2;
            game.SetTeamType("duel");
            view.RefreshMode();
            view.StartButton.EmitPressed();
            Assert.That(online.Starts[online.Starts.Count - 1], Is.EqualTo("duel 1"));
            Assert.That(game.TeamMatch.IsEmpty(), Is.True);
        }

        [Test]
        public void ADuelWithNoFriendTurnsPlayIntoInviteAFriend()
        {
            game.Mode = "lonewolf";
            game.SetTeamType("duel");
            var view = Make();
            Assert.That(Caption(view.StartButton), Is.EqualTo("INVITE A FRIEND"));
            Assert.That(UiLayout.IsVisible(view.StartReason), Is.False, "bright: it does what it says");
            var got = new List<string>();
            LobbyHooks.OpenFriends = (lobby, kind) => got.Add(kind);
            view.StartButton.EmitPressed();
            Assert.That(got, Is.EqualTo(new[] { "social" }), "invite_for_duel: the social panel's friends to invite");
            LobbyHooks.Online = new FakeOnline { Room = true };
            view.InviteForDuel();
            Assert.That(got[1], Is.EqualTo("friends"), "in a room: FRIENDS");
            LobbyHooks.Online = null;
            LobbyHooks.OpenFriends = null;
            view.StartButton.EmitPressed();
            AssertStubPage(view, "FRIENDS");
            game.SetTeamType("solo");
            view.RefreshMode();
            Assert.That(UiLayout.IsVisible(view.StartReason), Is.False, "the bright START back");
            Assert.That(view.StartReason.text, Is.EqualTo(""));
        }

        [Test]
        public void AGroupMemberWaitsForTheLeaderAndASearchShowsMatching()
        {
            var online = new FakeOnline { Member = true, Players = 2, Leader = "ALPHA" };
            LobbyHooks.Online = online;
            game.Mode = "lonewolf";
            var view = Make();
            Assert.That(UiLayout.IsVisible(view.WaitLeader), Is.True);
            Assert.That(view.WaitLabel.text, Is.EqualTo("WAITING FOR ALPHA TO START"));
            Assert.That(UiLayout.IsVisible(view.StartButton), Is.False);
            view.StartButton.EmitPressed();
            Assert.That(online.Starts, Is.Empty, "a member's START is the leader's");
            view.ModeCard.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("SELECT MODE"), "the leader picks");
            StringAssert.StartsWith("ALPHA picks the mode: ", view.Dialogs.Modal.Q<Label>("NoticeText").text);
            view.Dialogs.CloseModal();
            // the leader's search: MATCHING... in START's place; back cancels it
            online.Member = false;
            online.Searching = "group";
            view.Process(0.016);                    // (the search tab follows it: its X is back's)
            view.UpdateStartGate();
            Assert.That(UiLayout.IsVisible(view.MatchingPlate), Is.True);
            Assert.That(UiLayout.IsVisible(view.StartButton), Is.False);
            Assert.That(UiLayout.IsVisible(view.SizeBoxButton), Is.False, "no TEAM box while searching");
            view.ModeCard.EmitPressed();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("CANCEL THE SEARCH FIRST"));
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "back closes the notice first");
            view.GoBack();
            Assert.That(online.Cancels, Is.EqualTo(1), "then cancels the search");
            Assert.That(view.Dialogs.Modal, Is.Null);
        }

        [Test]
        public void InACustomRoomStartAndTheModeCardOpenTheRoom()
        {
            var online = new FakeOnline { Room = true };
            LobbyHooks.Online = online;
            var got = new List<string>();
            LobbyHooks.OpenFriends = (lobby, kind) => got.Add(kind);
            var view = Make();
            Assert.That(Caption(view.StartButton), Is.EqualTo("IN ROOM"));
            Assert.That(view.ModeCard.style.opacity.value, Is.EqualTo(LobbyRules.MODE_CARD_DIM));
            view.StartButton.EmitPressed();
            view.ModeCard.EmitPressed();
            Assert.That(got, Is.EqualTo(new[] { "room", "room" }));
            Assert.That(online.Starts, Is.Empty);
        }

        // ------------------------------------------------------------------ the foot: the mode and PLAY in one bar

        [Test]
        public void TheLobbyEndsInOneJoinedBarTheModeAtItsLeftAndPlayAtItsRight([Values(1280, 1600)] int w)
        {
            using var window = new GodotWindow(fonts, w, 720);
            var view = new Lobby();
            view.Ready(new Vector2(w, 720f));
            window.Show(view);
            window.LayOut();
            Rect bar = view.FootBar.worldBound, mode = view.ModeCard.worldBound, play = view.StartButton.worldBound;
            Assert.That(bar.xMin / w, Is.EqualTo(0.62f).Within(0.002f));
            Assert.That(bar.xMax / w, Is.EqualTo(0.98f).Within(0.002f));
            Assert.That(bar.yMin / 720f, Is.EqualTo(0.84f).Within(0.002f));
            Assert.That(bar.yMax / 720f, Is.EqualTo(0.96f).Within(0.002f));
            foreach (Rect half in new[] { mode, play })
            {
                Assert.That(half.yMin, Is.EqualTo(bar.yMin).Within(0.5f), "one height");
                Assert.That(half.yMax, Is.EqualTo(bar.yMax).Within(0.5f), "one height");
            }
            Assert.That(mode.xMin, Is.EqualTo(bar.xMin).Within(0.5f));
            Assert.That(play.xMax, Is.EqualTo(bar.xMax).Within(0.5f));
            Assert.That(mode.xMax - play.xMin, Is.EqualTo(Lobby.FOOT_UNDER).Within(1f), "the picture shows in PLAY's cut corner");
            Assert.That(play.width, Is.GreaterThanOrEqualTo(200f));
            foreach (VisualElement other in new VisualElement[] { view.WaitLeader, view.MatchingPlate })
            {
                Assert.That(other.style.left.value, Is.EqualTo(view.StartButton.style.left.value), other.name + " in PLAY's place");
                Assert.That(other.parent, Is.SameAs(view.FootBar));
            }
            // the words of each mode, whole beside the team's figure, which is a finger wide
            Rect figure = view.SizeBoxButton.worldBound;
            Assert.That(figure.width, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN));
            Assert.That(figure.xMax, Is.LessThanOrEqualTo(play.xMin + 0.5f));
            foreach (string m in LobbyRules.PAGE_MODES)
                for (int level = 0; level < GameState.DIFFICULTY_NAMES.Count; level++)
                {
                    game.Mode = LobbyRules.IsWay(m) ? "training" : m;
                    game.Way = m;
                    game.PickBotLevel(level);
                    view.RefreshMode();
                    foreach ((Label l, string font, int size) in new[] { (view.ModeName, "heavy", (int)view.ModeName.style.fontSize.value.value), (view.ModeFormat, "semi", 17) })
                    {
                        float end = 20f + UiKit.StringWidth(font, l.text, size);
                        Assert.That(end, Is.LessThanOrEqualTo(Lobby.MODE_WORDS), l.text + " ends where the ground is still the plate's");
                        Assert.That(mode.xMin + end, Is.LessThanOrEqualTo(figure.xMin), l.text + " beside the figure");
                    }
                }
        }

        /// PLAY and the mode's words lie on a dark bed over the bright wet ground: nothing at its upper edge and its left one, dark at the
        /// screen's foot, under the bar and never in a finger's way.
        [Test]
        public void ADarkBedLiesBehindPlay()
        {
            using var window = new GodotWindow(fonts, 1600, 720);
            var view = new Lobby();
            view.Ready(new Vector2(1600f, 720f));
            window.Show(view);
            window.LayOut();
            var bed = view.Q<Canvas2D>("FootBed");
            Assert.That(bed, Is.Not.Null);
            Assert.That(bed.pickingMode, Is.EqualTo(PickingMode.Ignore));
            Assert.That(bed.parent.IndexOf(bed), Is.LessThan(bed.parent.IndexOf(view.FootBar)), "behind the bar");
            Rect at = bed.worldBound, bar = view.FootBar.worldBound;
            Assert.That(at.xMin, Is.EqualTo(bar.xMin - Lobby.FOOT_BED.x).Within(0.6f), "it begins left of it");
            Assert.That(at.yMin, Is.LessThan(bar.yMin - 30f), "and over it");
            Assert.That(at.xMax >= bar.xMax && at.yMax >= bar.yMax, Is.True, "to the screen's corner");
            var ci = new RecordingCanvas { Size = at.size };
            Lobby.DrawFootBed(ci);
            Assert.That(ci.Calls.Count, Is.EqualTo(4));
            foreach (CanvasCall v in ci.Calls)
            {
                var p = (Vector2[])v["points"];
                var c = (Color[])v["colors"];
                for (int i = 0; i < p.Length; i++)
                {
                    float dark = p[i].x <= 0f || p[i].y <= 0f ? 0f : p[i].y >= at.height ? Lobby.FOOT_BED_DARK : Lobby.FOOT_BED_BAR;
                    Assert.That(c[i], Is.EqualTo(UiColor.WithAlpha(UiKit.INK, dark)), "at " + p[i]);
                }
            }
            Assert.That(at.yMin + Lobby.FOOT_BED_RISE, Is.EqualTo(bar.yMin).Within(12f), "dark from the bar's upper edge on");
            Assert.That(Lobby.FOOT_BED_BAR, Is.InRange(0.6f, Lobby.FOOT_BED_DARK), "PLAY stands out from the bright ground beside it too");
        }

        [Test]
        public void TheModesWordsReadOverTheBrightestPicture([Values("training", "lonewolf")] string mode, [Values(278f, 342f)] float w)
        {
            var ci = new RecordingCanvas { Size = new Vector2(w, LobbyRules.FOOT_H) };
            Lobby.DrawModeSign(ci, mode, false, false);
            int art = ci.Calls.FindIndex(c => c.Op == "draw_texture_rect_region");
            Assert.That(art, Is.GreaterThan(0), "the map's picture on the plate");
            var veils = ci.Calls.FindAll(c => c.Op == "draw_polygon");
            Assert.That(veils.Count, Is.EqualTo(2));
            Assert.That(((Vector2[])veils[1]["points"])[1].x, Is.EqualTo(((Vector2[])veils[1]["points"])[0].x + Lobby.SIGN_FALL).Within(1e-3f), "after the words the picture is soon clear");
            Assert.That(((Color[])veils[1]["colors"])[1].a, Is.LessThanOrEqualTo(0.05f));
            for (float x = 20f; x <= Lobby.MODE_WORDS; x += 6f)
            {
                float cover = 1f;           // (left of the picture: the plate itself)
                foreach (CanvasCall v in veils)
                {
                    var p = (Vector2[])v["points"];
                    var c = (Color[])v["colors"];
                    if (x >= p[0].x && x <= p[1].x)
                        cover = Mathf.Lerp(c[0].a, c[1].a, (x - p[0].x) / (p[1].x - p[0].x));
                }
                Color ground = PaletteTests.Over(UiColor.WithAlpha(UiKit.CARD, cover), Color.white);
                Assert.That(PaletteTests.Contrast(UiKit.TEXT, ground), Is.GreaterThanOrEqualTo(4.5), "at " + x + " px of " + w);
            }
        }

        // ------------------------------------------------------------------ the mode page and the TEAM box

        /// TRAINING GROUND is played in the hall tapped on the page: its tiles, the picture and its name, the lobby's card and what the
        /// arena builds all say the same one. A match with others has no such tiles.
        [Test]
        public void TheHallOfTheTrainingGroundIsPickedOnThePage()
        {
            var view = Make();
            view.ModeCard.EmitPressed();
            var page = view.Dialogs.Modal;
            (object, object) On() => (UiLayout.GetMeta(page.Q("HallTile_1"), "on", false), UiLayout.GetMeta(page.Q("HallTile_2"), "on", false));
            Texture Drawn(Canvas2D on)
            {
                var ci = new RecordingCanvas { Size = new Vector2(600f, 300f) };
                on.DrawTo(ci);
                return (Texture)ci.Calls.Find(c => c.Op == "draw_texture_rect_region")["texture"];
            }
            void Shows(string picture, string what)
            {
                Texture art = UiKit.Texture(picture);
                Assert.That(art, Is.Not.Null, picture);
                Assert.That(Drawn(page.Q<Canvas2D>("ModePictureDraw")), Is.SameAs(art), what + ": the page");
                Assert.That(Drawn(view.ModeCard.Q<Canvas2D>()), Is.SameAs(art), what + ": the lobby's plate");
            }
            Assert.That(Names(page.Q("HallTiles")), Is.EqualTo(new[] { "HallTile_1", "HallTile_2" }));
            Assert.That(On(), Is.EqualTo(((object)true, (object)false)));
            Shows(UiKit.LOOK_DIR + "practice.jpg", "the first hall");
            Assert.That(page.Q("HallTiles").style.right.value.value, Is.GreaterThan(UiKit.TOUCH_MIN + 6f), "clear of the picture help's mark");
            page.Q<UiButton>("HallTile_2").EmitPressed();
            Assert.That(On(), Is.EqualTo(((object)false, (object)true)));
            Shows(SHED, "the second");
            Assert.That(page.Q<Label>("ModeArena").text, Is.EqualTo("COACH SHED"));
            Assert.That(view.ModeFormat.text, Is.EqualTo("Coach Shed  ·  Bot: Easy"));
            Assert.That(game.TrainingMap, Is.EqualTo(2));
            Assert.That(WolfArena.Game.World.GameMaps.ToPlay(game, null), Is.EqualTo(2), "what the arena builds");
            page.Q<UiButton>("Mode_lonewolf").EmitPressed();
            Assert.That(page.Q("HallTiles"), Is.Null);
            Shows(UiKit.LOOK_DIR + "duel.jpg", "a match with others");
            Assert.That(page.Q<Label>("ModeArena").text, Is.EqualTo("CARGO CAGE"));
            page.Q<UiButton>("Mode_training").EmitPressed();
            Assert.That(page.Q<Label>("ModeArena").text, Is.EqualTo("COACH SHED"), "the pick stays");
        }

        [Test]
        public void TheModeOpensThePageWhereABigWordPicksTheMode()
        {
            var view = Make();
            view.ModeCard.EmitPressed();
            var page = view.Dialogs.Modal;
            Assert.That(page, Is.Not.Null);
            Assert.That(UiLayout.GetMeta(page, "mode_page", false), Is.EqualTo(true));
            Assert.That(page.Q<Label>("ModeTab").text, Is.EqualTo("MODES"));
            var rows = page.Q("ModeRows");
            Assert.That(Names(rows), Is.EqualTo(new[] { "Mode_lonewolf", "Mode_bay", "Mode_counter", "Mode_training" }), "LONE WOLF first");
            Assert.That(new[] { rows[0], rows[1], rows[2], rows[3] }.Select(r => r.Q<Label>("ModeTitle").text),
                Is.EqualTo(new[] { "LONE WOLF", "MONSOON BAY", "GUN COUNTER", "TRAINING GROUND" }));
            Assert.That(rows[0].Q<Label>("ModeHint").text, Is.EqualTo("Real players online"));
            Assert.That(rows[1].Q<Label>("ModeHint").text, Is.EqualTo("20 players, 9 minutes, bots"));
            Assert.That(rows[3].Q<Label>("ModeHint").text, Is.EqualTo("Bots, works without internet"));
            Assert.That(On(rows), Is.EqualTo(new[] { false, false, false, true }), "the chosen one");
            Assert.That(page.Q<Label>("ModeArena").text, Is.EqualTo("CARGO CAGE"));
            Assert.That(page.Q<Label>("ModeFacts").text, Is.EqualTo("1 VS 1  ·  BOTS  ·  FIRST TO 5"));
            Assert.That(Names(page.Q("TypeTiles")), Is.EqualTo(new[] { "SizeTile_1", "SizeTile_2", "SizeTile_4" }));
            Assert.That(Names(page.Q("LevelTiles")), Is.EqualTo(new[] { "LevelTile_EASY", "LevelTile_NORMAL", "LevelTile_HARD" }));
            Assert.That(page.Q("Help_training"), Is.Not.Null, "the picture help of the mode it shows");
            var ways = page.Q("ModeWays");
            // not as Godot (OWNER CHANGE 15 Dec): no PLAY WITHOUT INTERNET while LobbyRules.LAN_SHOWN is off
            var under = ways.Query<UiButton>().ToList();
            Assert.That(under.ConvertAll(b => b.name), Is.EqualTo(new[] { "ModeWay_rooms", "ModeWay_training", "ModeWay_help" }), "what no PLAY plays");
            Assert.That(under.ConvertAll(b => b.text), Is.EqualTo(new[] { "CUSTOM ROOM", "TRAINING", "HOW TO PLAY" }));
            Assert.That(under[1].parent, Is.SameAs(under[2].parent), "two short words in one row");
            Assert.That(page.Q("ModePicture").Query<UiButton>().ToList().ConvertAll(b => b.name), Is.EqualTo(new[] { "Help_training", "HallTile_1", "HallTile_2" }),
                "the picture help and the two halls to pick, no other tile lies on the picture");
            foreach (VisualElement row in rows.Children())
                Assert.That(row.Q<Label>("ModeTitle").style.color.value, Is.EqualTo(UiKit.TEXT), row.name + ": its word is bright, chosen or not");
            Assert.That(page.Q<UiButton>("ModeWay_local"), Is.Null);
            var rooms = page.Q<UiPanel>("RoomsOpen");
            Assert.That(rooms, Is.Not.Null, "set_rooms_count(page, 0): the tag made");
            Assert.That(UiLayout.IsVisible(rooms), Is.False, "none counted: hidden");
            LobbyDialogs.SetRoomsCount(page, 120);
            Assert.That(UiLayout.IsVisible(rooms), Is.True);
            Assert.That(rooms.Q<Label>("RoomsOpenText").text, Is.EqualTo("99 OPEN"));
            // a tap on LONE WOLF picks it at once and the page shows it: its four team types, no bot levels
            ((UiButton)rows[0]).EmitPressed();
            Assert.That(game.Mode, Is.EqualTo("lonewolf"));
            Assert.That(files.Exists(GameState.SETTINGS_PATH), Is.True, "kept: the setting mode, saved");
            Assert.That(view.Dialogs.Modal, Is.SameAs(page), "the page stays: the team and PLAY are at hand");
            Assert.That(On(rows), Is.EqualTo(new[] { true, false, false, false }));
            Assert.That(page.Q<Label>("ModeFacts").text, Is.EqualTo("1 VS 1  ·  ONLINE  ·  FIRST TO 5"));
            Assert.That(Names(page.Q("TypeTiles")), Is.EqualTo(new[] { "SizeTile_1", "SizeTile_2", "SizeTile_4", "SizeTile_duel" }));
            Assert.That(page.Q("LevelTiles"), Is.Null);
            Assert.That((page.Q("Help_lonewolf") != null, page.Q("Help_training") != null), Is.EqualTo((true, false)));
            Assert.That(page.Q("ModePicture").Query<UiButton>().ToList().ConvertAll(b => b.name), Is.EqualTo(new[] { "Help_lonewolf" }), "no tile lies on this picture");
            Assert.That(view.ModeName.text, Is.EqualTo("LONE WOLF"), "the lobby's foot follows");
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "back closes it");
            Assert.That(view.Dialogs.Modes, Is.Null);
            Assert.That(game.Mode, Is.EqualTo("lonewolf"));
            Assert.That(audio.Played, Does.Contain(("ui_click", -4.0)));
            Assert.That(audio.Played, Does.Contain(("ui_select", -6.0)));
        }

        static bool[] On(VisualElement rows) => rows.Children().Select(r => UiLayout.GetMeta(r, "on", false) is bool on && on).ToArray();

        static string[] Names(VisualElement row)
        {
            Assert.That(row, Is.Not.Null);
            var names = new string[row.childCount];
            for (int i = 0; i < names.Length; i++)
                names[i] = row[i].name;
            return names;
        }

        [Test]
        public void TheModePageKeepsAPlaceForFreeAndPaidBesideTheTeam()
        {
            game.Mode = "lonewolf";
            var view = Make();
            view.Dialogs.SelectMode();
            var page = view.Dialogs.Modal;
            Assert.That(Names(page.Q("EntryTiles")), Is.EqualTo(new[] { "Entry_free", "Entry_paid" }), "built, side by side");
            Assert.That(LobbyRules.ENTRY_SHOWN, Is.False);
            Assert.That(UiLayout.IsVisible(page.Q("EntryTilesGroup")), Is.False, "not shown");
            Button(page, "Mode_training").EmitPressed();
            Assert.That(page.Q("EntryTiles"), Is.Null, "TRAINING GROUND has its bot levels there");
        }

        [Test]
        public void TheModePagesTilesPickTheTeamAndTheLevelAndItsPlayPlays()
        {
            var view = Make();
            view.Dialogs.SelectMode();
            var page = view.Dialogs.Modal;
            Button(page, "SizeTile_2").EmitPressed();
            Assert.That(game.TeamType(), Is.EqualTo("duo"));
            Button(page, "LevelTile_HARD").EmitPressed();
            Assert.That(GV.Int(game.Settings["difficulty"]), Is.EqualTo(2));
            Assert.That(view.Dialogs.Modal, Is.SameAs(page), "the page stays on each pick");
            Assert.That(UiLayout.GetMeta(page.Q("SizeTile_2"), "on", false), Is.EqualTo(true));
            Assert.That(UiLayout.GetMeta(page.Q("LevelTile_HARD"), "on", false), Is.EqualTo(true));
            Assert.That(page.Q<Label>("ModeFacts").text, Is.EqualTo("2 VS 2  ·  BOTS  ·  FIRST TO " + Loading.TeamRoundsToWin()));
            Assert.That(view.ModeFormat.text, Is.EqualTo("Cargo Cage  ·  Bot: Hard"));
            Button(page, "SizeTile_1").EmitPressed();
            Assert.That(Caption(view.Dialogs.Modes.Play), Is.EqualTo("PLAY"));
            view.Dialogs.Modes.Play.EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "the page goes");
            Assert.That(view.Match, Is.Not.Null, "and the match loads");
            Assert.That(Caption(view.StartButton), Is.EqualTo("LOADING"));
        }

        [Test]
        public void TheModePagesPlaySaysWhyItCannotPlayAndShowsTheWayOn()
        {
            var online = new FakeOnline();
            LobbyHooks.Online = online;
            var got = new List<string>();
            LobbyHooks.OpenFriends = (lobby, kind) => got.Add(kind);
            game.Mode = "lonewolf";
            var view = Make();
            view.Dialogs.SelectMode();
            Assert.That(UiLayout.IsVisible(view.Dialogs.Modes.PlayReason), Is.False, "SOLO plays");
            Button(view.Dialogs.Modal, "SizeTile_duel").EmitPressed();
            Assert.That(game.TeamType(), Is.EqualTo("duel"));
            Assert.That(Caption(view.Dialogs.Modes.Play), Is.EqualTo("INVITE A FRIEND"), "a DUEL needs a friend: PLAY says so and is the way to one");
            Assert.That(UiLayout.IsVisible(view.Dialogs.Modes.PlayReason), Is.False, "bright, no reason over it");
            Assert.That(Caption(view.StartButton), Is.EqualTo("INVITE A FRIEND"), "the lobby's PLAY too");
            view.Dialogs.Modes.Play.EmitPressed();
            Assert.That(got, Is.EqualTo(new[] { "social" }), "the way on: the friends to invite");
            // a group of three: too big for a DUEL and for SOLO
            online.Players = 3;
            view.Dialogs.SelectMode();
            Assert.That(view.Dialogs.Modes.PlayReason.text, Is.EqualTo("DUEL IS FOR TWO"));
            Button(view.Dialogs.Modal, "SizeTile_1").EmitPressed();
            Assert.That(view.Dialogs.Modes.PlayReason.text, Is.EqualTo("LEAVE TEAM FOR SOLO"));
            view.Dialogs.Modes.Play.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("SOLO"));
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo(LobbyRules.SOLO_GROUP_TEXT));
            Assert.That(online.Starts, Is.Empty);
            // without the online play: the notice of a START in the lobby
            view.Dialogs.CloseModal();
            LobbyHooks.Online = null;
            view.Dialogs.SelectMode();
            view.Dialogs.Modes.Play.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("LONE WOLF SOLO"));
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo(ServerApi.CLOSED_TEXT));
        }

        /// GUN COUNTER's row picks it: the page shows its facts, its one team, the bots' level and the hall, the lobby's foot too; PLAY
        /// then starts four against four with bots and a counter before every round. The mode stays as it was.
        [Test]
        public void GunCounterIsPickedFirstThenPlayPlaysIt()
        {
            var view = Make();
            view.Dialogs.SelectMode();
            var page = view.Dialogs.Modal;
            Button(page, "Mode_counter").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.SameAs(page), "a tap only picks");
            Assert.That((game.Way, game.Mode, game.TeamMatch.IsEmpty(), view.Match), Is.EqualTo(("counter", "training", true, (Loading)null)));
            Assert.That(On(page.Q("ModeRows")), Is.EqualTo(new[] { false, false, true, false }));
            Assert.That(page.Q<Label>("ModeFacts").text, Is.EqualTo("4 VS 4  ·  BOTS  ·  FIRST TO 4"));
            Assert.That(Names(page.Q("TypeTiles")), Is.EqualTo(new[] { "SizeTile_4" }), "one team, no other to pick");
            Assert.That(Names(page.Q("LevelTiles")), Is.EqualTo(new[] { "LevelTile_EASY", "LevelTile_NORMAL", "LevelTile_HARD" }));
            Assert.That(page.Q("ModePicture").Query<UiButton>().ToList().ConvertAll(b => b.name), Is.EqualTo(new[] { "HallTile_1", "HallTile_2" }), "the hall it is played in");
            Assert.That((view.ModeName.text, view.ModeFormat.text), Is.EqualTo(("GUN COUNTER", "Cargo Cage  ·  Bot: Easy")), "the lobby's foot; a new player's bots");
            game.SetTeamType("duo");
            Button(page, "SizeTile_4").EmitPressed();
            Assert.That((game.TeamType(), game.Way), Is.EqualTo(("duo", "counter")), "its tile changes nothing: the modes keep their team");
            Button(page, "LevelTile_HARD").EmitPressed();
            Assert.That((game.Way, GV.Int(game.Settings["difficulty"])), Is.EqualTo(("counter", 2L)), "a level picked, and it is still GUN COUNTER");
            Assert.That(view.ModeFormat.text, Is.EqualTo("Cargo Cage  ·  Bot: Hard"));
            view.Dialogs.Modes.Play.EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "the page goes");
            Assert.That(GV.Truthy(game.TeamMatch.Get("shop", false)), Is.True);
            Assert.That(GV.Int(game.TeamMatch["size"]), Is.EqualTo(4));
            Assert.That(((List<object>)game.TeamMatch["roster"]).Count, Is.EqualTo(8));
            Assert.That(GameScenes.ArenaScene(game.TeamMatch), Is.EqualTo(SceneNames.TeamArena));
            Assert.That((game.Mode, game.Way), Is.EqualTo(("training", "counter")), "and it stays picked for the next PLAY");
        }

        /// MONSOON BAY's row picks it as well, the phone keeps it, and the lobby's own PLAY plays it, under TRAINING's conditions.
        [Test]
        public void TheBigMapIsPickedFirstThenPlayPlaysIt()
        {
            var online = new FakeOnline();
            LobbyHooks.Online = online;
            WolfArena.Game.Bay.BayStart.Wanted = false;
            try
            {
                var view = Make();
                view.Dialogs.SelectMode();
                var page = view.Dialogs.Modal;
                Button(page, "Mode_bay").EmitPressed();
                Assert.That((WolfArena.Game.Bay.BayStart.Wanted, game.Way, game.Mode), Is.EqualTo((false, "bay", "training")), "a tap only picks");
                Assert.That((page.Q<Label>("ModeArena").text, page.Q<Label>("ModeFacts").text), Is.EqualTo(("MONSOON BAY", "20 PLAYERS  ·  BOTS  ·  9 MINUTES")));
                Assert.That(Names(page.Q("TypeTiles")), Is.EqualTo(new[] { "SizeTile_1" }));
                Assert.That(page.Q("LevelTiles"), Is.Not.Null);
                Assert.That(page.Q("ModePicture").Query<UiButton>().ToList(), Is.Empty, "no hall to pick, and the picture help knows only the modes");
                Assert.That((view.ModeName.text, view.ModeFormat.text), Is.EqualTo(("MONSOON BAY", "20 players  ·  Bot: Easy")));
                view.GoBack();
                view.Dialogs.OpenSizeBox();
                Assert.That(Names(view.Dialogs.SizeBox.Q("TypeTiles")), Is.EqualTo(new[] { "SizeTile_1" }), "the TEAM box too");
                Assert.That(view.Dialogs.SizeBox.Q("LevelTiles"), Is.Not.Null);
                view.Dialogs.CloseSizeBox();
                online.Searching = "quick";
                view.StartBay();
                Assert.That(WolfArena.Game.Bay.BayStart.Wanted, Is.False, "not while a match is looked for");
                Assert.That(OpenTitle(view), Is.EqualTo("MONSOON BAY"));
                Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("CANCEL THE SEARCH FIRST"));
                online.Searching = "";
                view.Dialogs.CloseModal();
                view.UpdateStartGate();
                view.PressStart();
                Assert.That(WolfArena.Game.Bay.BayStart.Wanted, Is.True, "the lobby's PLAY plays what its foot says");
                Assert.That(online.Starts, Is.Empty);
                Assert.That((game.Mode, game.Way), Is.EqualTo(("training", "bay")));
                Assert.That((view.StartButton.Disabled, Caption(view.StartButton)), Is.EqualTo((true, "LOADING")), "the tap is answered at once");
                Assert.That((view.Match.Q<Label>("MatchArena").text, view.Match.Q<Label>("MatchMode").text), Is.EqualTo(("MONSOON BAY", Loading.BAY_LINE)));
                Assert.That(flow.Calls, Is.Empty, "the card first");
                for (int f = 0; f < 80; f++)
                    view.Process(1.0 / 60.0);
                Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }), "and it goes on to the scene, once");
                Assert.That(WolfArena.Game.Bay.BayStart.Wanted, Is.True);
                Make();
                Assert.That(WolfArena.Game.Bay.BayStart.Wanted, Is.False, "a lobby again: no longer asked for");
            }
            finally
            {
                WolfArena.Game.Bay.BayStart.Wanted = false;
            }
        }

        /// A team and a room play a mode, so the big map and the counter are not picked there, and one that was picked goes: a member and
        /// a player in a room never start them.
        [Test]
        public void ATeamAndARoomPlayAModeAndNeverTheBigMapOrTheCounter([Values("bay", "counter")] string way)
        {
            var online = new FakeOnline();
            LobbyHooks.Online = online;
            var opened = new List<string>();
            LobbyHooks.OpenFriends = (lobby, kind) => opened.Add(kind);
            WolfArena.Game.Bay.BayStart.Wanted = false;
            try
            {
                var view = Make();
                view.Dialogs.Choose(way);
                Assert.That(game.Way, Is.EqualTo(way));
                view.Dialogs.Choose("lonewolf");
                Assert.That((game.Way, game.Mode, view.ModeName.text), Is.EqualTo(("", "lonewolf", "LONE WOLF")), "another row picked ends it");
                foreach (string where in new[] { "member", "leader", "room" })
                {
                    (online.Member, online.Room, online.Players) = (false, false, 0);
                    view.UpdateStartGate();
                    view.Dialogs.Choose(way);
                    Assert.That((game.Way, view.ModeName.text), Is.EqualTo((way, LobbyRules.PickName(way))), where);
                    (online.Member, online.Room, online.Players) = (where == "member", where == "room", where == "room" ? 0 : 2);
                    view.UpdateStartGate();
                    Assert.That((game.Way, view.ModeName.text), Is.EqualTo(("", "LONE WOLF")), where + ": the mode's plate again");
                    view.Dialogs.Choose(way);
                    Assert.That((game.Way, view.ModeName.text), Is.EqualTo(("", "LONE WOLF")), where + ": not picked there");
                    if (where == "leader")
                    {
                        Assert.That(OpenTitle(view), Is.EqualTo(LobbyRules.PickName(way)));
                        Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Does.Contain("LEAVE TEAM"), "a notice says the way on");
                        view.Dialogs.Modal.Q<UiButton>("NoticeOk").EmitPressed();
                        Assert.That(view.Dialogs.Modes, Is.Not.Null, "and leads back to the list");
                        view.Dialogs.CloseModal();
                    }
                    if (where == "leader")
                        continue;
                    game.Way = way;                     // (whatever the phone kept)
                    view.PressStart();
                    view.StartBay();
                    view.StartCounter();
                    Assert.That((WolfArena.Game.Bay.BayStart.Wanted, view.Match, game.TeamMatch.IsEmpty()), Is.EqualTo((false, (Loading)null, true)), where + ": nothing starts");
                    view.Dialogs.CloseModal();
                }
                Assert.That(online.Starts, Is.Empty);
            }
            finally
            {
                WolfArena.Game.Bay.BayStart.Wanted = false;
            }
        }

        /// The lobby has one large picture of what PLAY plays in memory: a moment after another one is picked the one before is gone.
        [Test]
        public void TheLobbyHoldsOneLargePictureOfTheModes()
        {
            var view = Make();
            view.Dialogs.SelectMode();
            foreach (string m in LobbyRules.PAGE_MODES)
                foreach (string type in new[] { "solo", "squad" })
                {
                    game.SetTeamType(type);
                    view.Dialogs.Choose(m);
                    string shown = Lobby.ArtOf(m, LobbyRules.PickType(game, m), Core.Rules.Map.Maps.First).path;
                    foreach (string path in Lobby.LARGE_ART)
                        UiKit.Texture(path);                    // (as if every one had been on the screen)
                    for (int i = 0; i < Lobby.ART_GOES; i++)
                        view.Process(0.016);
                    foreach (string path in Lobby.LARGE_ART)
                        Assert.That(UiKit.Holds(path), Is.EqualTo(path == shown && UiKit.Texture(shown) != null), m + " " + type + ": " + path);
                }
            view.Dialogs.CloseModal();
            UiKit.Texture(Lobby.TEAM_ART.path);                 // a page over the lobby showed another one, and is closed
            UiKit.Texture(Lobby.MODE_ART["lonewolf"].path);
            for (int i = 0; i < 40; i++)
                view.Process(0.016);
            Assert.That(Lobby.LARGE_ART.Count(UiKit.Holds), Is.LessThanOrEqualTo(1));
            Texture2D again = UiKit.Texture(Lobby.TEAM_ART.path);
            Assert.That(again != null && again.width == 1600, Is.True, "one asked for again is loaded again");
        }

        /// Each mode's row shows its own picture at its right end: it comes out of the row's colour where the row's words end, strong in the
        /// chosen row, which has a frame, and a little quieter in another. MONSOON BAY and GUN COUNTER have their icon until theirs is in.
        [Test]
        public void AModesRowShowsItsPicture()
        {
            var seen = new HashSet<Texture>();
            foreach (string m in LobbyRules.PAGE_MODES)
            {
                var art = ModePage.RowArtOf(m);
                Texture2D tex = UiKit.Texture(art.path);
                if (tex == null && LobbyRules.IsWay(m))
                {
                    var bare = new RecordingCanvas { Size = new Vector2(420f, ModePage.MODE_H) };
                    ModePage.DrawRow(bare, m, false, false);
                    Assert.That(bare.Calls.Exists(c => c.Op == "draw_texture_rect_region"), Is.False, m + ": never another mode's picture");
                    continue;
                }
                Assert.That(tex, Is.Not.Null, m + ": " + art.path);
                Assert.That(seen.Add(tex), Is.True, m + ": its own");
                Assert.That(Mathf.Max(tex.width, tex.height), Is.InRange(512, 640), m + ": a small copy, clean at a row's height");
                Assert.That(art.part.xMin >= 0f && art.part.yMin >= 0f && art.part.xMax <= tex.width && art.part.yMax <= tex.height, Is.True, m + ": its part lies in it");
                foreach (bool chosen in new[] { true, false })
                {
                    var ci = new RecordingCanvas { Size = new Vector2(420f, ModePage.MODE_H) };
                    ModePage.DrawRow(ci, m, chosen, false);
                    var pic = ci.Calls.Find(c => c.Op == "draw_texture_rect_region");
                    Assert.That(pic, Is.Not.Null, m);
                    Assert.That(pic["texture"], Is.SameAs(tex));
                    Assert.That(pic["rect"], Is.EqualTo(new Rect(189f, 0f, 231f, ModePage.MODE_H)), "the right 55 % of the row");
                    Assert.That(((Color)pic["modulate"]).a, Is.EqualTo(chosen ? 1f : 0.85f), m + ", chosen " + chosen);
                    var veil = ci.Calls.Find(c => c.Op == "draw_polygon");
                    var cols = (Color[])veil["colors"];
                    Assert.That((cols[0].a, cols[1].a, cols[2].a, cols[3].a), Is.EqualTo((1f, 0.04f, 0.04f, 1f)), "out of the row's colour, no hard edge");
                    var frame = ci.Calls.Find(c => c.Op == "draw_polyline");
                    Assert.That(frame != null, Is.EqualTo(chosen), m + ": the chosen row's frame");
                    if (chosen)
                        Assert.That((frame["color"], frame["width"]), Is.EqualTo(((object)UiKit.ACCENT, (object)ModePage.ROW_FRAME)));
                }
                // the picture is clear where no word lies on it, at 16:9 and 20:9
                foreach (float w in new[] { 334f, 420f })
                {
                    float end = 22f + Mathf.Max(UiKit.StringWidth("heavy", LobbyRules.PickName(m), 30), UiKit.StringWidth("semi", LobbyRules.ModeHint(m), 17));
                    float clear = Mathf.Round(w * 0.45f) + ModePage.FallOf(m, w);
                    Assert.That(clear, Is.GreaterThanOrEqualTo(end - 0.5f), m + " at " + w + ": its words");
                    Assert.That(w - clear, Is.GreaterThanOrEqualTo(60f), m + " at " + w + ": enough of the picture");
                }
            }
        }

        /// A longer word than PLAY is written smaller, never over the button's sides.
        [TestCase(1280)]
        [TestCase(1600)]
        public void InviteAFriendFitsOnPlay(int wide)
        {
            game.Mode = "lonewolf";
            game.SetTeamType("duel");
            using var window = new GodotWindow(fonts, wide, 720);
            var view = new Lobby();
            view.Ready(new Vector2(wide, 720f));
            window.Show(view);
            window.LayOut();
            view.Dialogs.SelectMode();
            window.LayOut();
            foreach (UiButton play in new[] { view.StartButton, view.Dialogs.Modes.Play })
            {
                var cap = (Label)UiKit.Child(play, "Caption");
                float size = cap.style.fontSize.value.value;
                Assert.That(UiKit.StringWidth("heavy", cap.text, (int)size), Is.LessThanOrEqualTo(play.Size.x - 32f), play.name);
                Assert.That(size, Is.GreaterThanOrEqualTo(22f), play.name + ": still read at a glance");
            }
            game.SetTeamType("solo");
            view.RefreshMode();
            view.UpdateStartGate();
            Assert.That(((Label)UiKit.Child(view.StartButton, "Caption")).style.fontSize.value.value, Is.EqualTo(54f), "PLAY is as large as before");
        }

        [Test]
        public void TheModePageWaitsWhileADuelIsAskedAndGoesOnceALeaderPicks()
        {
            var online = new FakeOnline { Players = 2, Waiting = true };
            LobbyHooks.Online = online;
            game.Mode = "lonewolf";
            game.SetTeamType("duel");
            var view = Make();
            view.Dialogs.SelectMode();
            Assert.That(view.Dialogs.Modes.Play.Disabled, Is.True, "the friend's answer first");
            Assert.That((Caption(view.Dialogs.Modes.Play), view.Dialogs.Modes.Play.HeroStyle), Is.EqualTo(("MATCHING", "waiting")), "asleep, as the lobby's");
            Assert.That(((Label)UiKit.Child(view.Dialogs.Modes.Play, "Caption")).style.color.value, Is.EqualTo(Palette.WaitText));
            online.Waiting = false;
            view.UpdateStartGate();
            Assert.That(view.Dialogs.Modes.Play.HeroStyle, Is.EqualTo(UiKit.HERO_PLAY), "awake again, in PLAY's own teal");
            Assert.That(((Label)UiKit.Child(view.Dialogs.Modes.Play, "Caption")).style.color.value, Is.EqualTo(UiKit.INK));
            Assert.That(view.Dialogs.Modes.Play.Disabled, Is.False);
            Assert.That(Caption(view.Dialogs.Modes.Play), Is.EqualTo("PLAY"));
            online.Member = true;
            online.Leader = "ALPHA";
            view.UpdateStartGate();
            Assert.That(view.Dialogs.Modal, Is.Null, "in a group the leader picks");
        }

        [Test]
        public void TheModePageIsAListAtItsLeftAndOneLargePictureAtItsRight([Values(1280, 1600)] int w, [Values("training", "lonewolf", "bay", "counter")] string mode)
        {
            game.Mode = LobbyRules.IsWay(mode) ? "training" : mode;
            game.Way = mode;
            CupsHooks.Link = new FakeCupsLink();        // (the longest list: CUPS is in it)
            using var window = new GodotWindow(fonts, w, 720);
            var view = new Lobby();
            view.Ready(new Vector2(w, 720f));
            window.Show(view);
            view.Dialogs.SelectMode();
            window.LayOut();
            VisualElement page = view.Dialogs.Modal;
            Rect list = page.Q("ModeList").worldBound, picture = page.Q("ModePicture").worldBound, team = page.Q("TypeTiles").worldBound,
                play = view.Dialogs.Modes.Play.worldBound, x = page.Q("Close").worldBound;
            Assert.That(list.xMax, Is.LessThan(picture.xMin));
            Assert.That(picture.width, Is.GreaterThan(0.6f * w), "one large picture");
            Assert.That(picture.height, Is.GreaterThan(0.6f * 720f));
            Assert.That(picture.yMin, Is.GreaterThanOrEqualTo(x.yMax), "clear of the X");
            Assert.That(team.yMin, Is.GreaterThan(picture.yMax), "the team under the picture");
            Assert.That(team.xMin, Is.EqualTo(picture.xMin).Within(1f));
            Assert.That(play.yMin, Is.GreaterThan(picture.yMax), "PLAY too");
            Assert.That(play.xMax, Is.EqualTo(picture.xMax).Within(1f), "at its right end");
            Assert.That(play.width, Is.GreaterThanOrEqualTo(240f));
            Assert.That(play.yMax, Is.LessThanOrEqualTo(710f), "clear of the screen's edge");
            VisualElement ways = page.Q("ModeWays");
            Assert.That(ways.Q("ModeWay_cups"), Is.Not.Null);
            Assert.That(ways.worldBound.yMax, Is.LessThanOrEqualTo(688f), "the list ends on the page");
            Assert.That(ways.Q("ModeWay_training").worldBound.yMin, Is.EqualTo(ways.Q("ModeWay_help").worldBound.yMin).Within(0.5f), "side by side");
            foreach (VisualElement row in page.Q("ModeRows").Children())
            {
                Assert.That(row.worldBound.height, Is.EqualTo(ModePage.MODE_H).Within(0.5f), row.name);
                foreach ((Label l, string font, int size) in new[] { (row.Q<Label>("ModeTitle"), "heavy", 30), (row.Q<Label>("ModeHint"), "semi", 17) })
                    Assert.That(UiKit.StringWidth(font, l.text, size), Is.LessThanOrEqualTo(l.worldBound.width), l.text + ": whole");
            }
            VisualElement beside = page.Q("LevelTiles") ?? page.Q("EntryPlace");
            Assert.That(beside.worldBound.xMin, Is.GreaterThan(team.xMax));
            Assert.That(beside.worldBound.xMax, Is.LessThan(play.xMin));
            foreach (UiButton b in page.Query<UiButton>().ToList())
            {
                Rect r = b.worldBound;
                if (!(r.width > 0f))
                    continue;               // (not shown)
                Assert.That(r.width, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), b.name + ": wide enough for a finger");
                Assert.That(r.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), b.name + ": high enough for a finger");
                Assert.That(r.xMin >= 0f && r.xMax <= w && r.yMin >= 0f && r.yMax <= 720f, Is.True, b.name + " on the screen: " + r);
            }
        }

        [Test]
        public void TheModePagesWaysLeadOn()
        {
            var view = Make();
            view.Dialogs.SelectMode();
            Button(view.Dialogs.Modal, "ModeWay_rooms").EmitPressed();
            AssertStubPage(view, "CUSTOM ROOM");
            // PLAY WITHOUT INTERNET: hidden (OWNER CHANGE 15 Dec), and OpenFriends("local") opens nothing, not even the
            // stand-in page (OfflineHiddenTests has the lane hook's case)
            view.OpenFriends("local");
            Assert.That(view.Dialogs.Modal, Is.Null, "nothing opens");
            var got = new List<string>();
            LobbyHooks.OpenFriends = (lobby, kind) => got.Add(kind);
            view.Dialogs.SelectMode();
            Button(view.Dialogs.Modal, "ModeWay_rooms").EmitPressed();
            Assert.That(got, Is.EqualTo(new[] { "rooms" }));
            // HOW TO PLAY: the help page; its X and back come back to SELECT MODE
            view.Dialogs.CloseModal();
            view.Dialogs.SelectMode();
            Button(view.Dialogs.Modal, "ModeWay_help").EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("HOW TO PLAY"));
            Assert.That(view.Dialogs.Modal.Q<Label>("StubNote"), Is.Not.Null, "the help's content is its lane's");
            view.GoBack();
            Assert.That(view.Dialogs.Modal.Q("ModeRows"), Is.Not.Null, "back on SELECT MODE");
            // the "?" of the mode it shows: its help in a popup, back to the page too
            LobbyHooks.HelpContent = m => new Label("help " + m) { name = "HelpProbe" };
            Button(view.Dialogs.Modal, "Mode_lonewolf").EmitPressed();
            Button(view.Dialogs.Modal, "Help_lonewolf").EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("LONE WOLF · HOW IT PLAYS"));
            Assert.That(view.Dialogs.Modal.Q<Label>("HelpProbe").text, Is.EqualTo("help lonewolf"));
            Button(view.Dialogs.Modal, "Close").EmitPressed();
            Assert.That(view.Dialogs.Modal.Q("ModeRows"), Is.Not.Null);
            // TRAINING: the target dummy at once
            Button(view.Dialogs.Modal, "ModeWay_training").EmitPressed();
            Assert.That(game.Practice, Is.True);
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(view.Match, Is.Not.Null);
            Assert.That(view.Match.Q<Label>("MatchBadge").text, Is.EqualTo(" " + GV.Str(Loading.MatchInfo(false, "", true, 1, 5)["badge"]) + " "), "the dummy's card");
        }

        [Test]
        public void TheTeamBoxPicksTheTypeAndTheBotsLevel()
        {
            var view = Make();
            view.SizeBoxButton.EmitPressed();
            var box = view.Dialogs.SizeBox;
            Assert.That(box, Is.Not.Null);
            Assert.That(view.ModalOpen(), Is.True);
            Assert.That(box.Q("GroupCodeSwitch"), Is.Null, "TRAINING GROUND: no group rows");
            var tiles = box.Q("TypeTiles");
            Assert.That(tiles.childCount, Is.EqualTo(3));
            Assert.That(new[] { tiles[0].name, tiles[1].name, tiles[2].name }, Is.EqualTo(new[] { "SizeTile_1", "SizeTile_2", "SizeTile_4" }));
            Assert.That(UiLayout.GetMeta(tiles[0], "on", false), Is.EqualTo(true), "SOLO chosen");
            Assert.That(box.Q("LevelTiles").childCount, Is.EqualTo(3));
            Button(box, "SizeTile_2").EmitPressed();
            Assert.That(game.TeamType(), Is.EqualTo("duo"));
            Assert.That(view.Dialogs.SizeBox, Is.Not.Null, "it stays open on the new choice");
            Assert.That(UiLayout.GetMeta(view.Dialogs.SizeBox.Q("SizeTile_2"), "on", false), Is.EqualTo(true));
            Button(view.Dialogs.SizeBox, "LevelTile_HARD").EmitPressed();
            Assert.That(GV.Int(game.Settings["difficulty"]), Is.EqualTo(2));
            Assert.That(view.ModeFormat.text, Is.EqualTo("Cargo Cage  ·  Bot: Hard"));
            Assert.That(game.OnFirstSteps(), Is.False, "the level he picked counts from now on");
            view.GoBack();
            Assert.That(view.Dialogs.SizeBox, Is.Null, "back closes it");
            // LONE WOLF: its four types and the group's rows
            game.Mode = "lonewolf";
            view.RefreshMode();
            view.SizeBoxButton.EmitPressed();
            box = view.Dialogs.SizeBox;
            Assert.That(box.Q("TypeTiles").childCount, Is.EqualTo(4));
            Assert.That(box.Q("SizeTile_duel"), Is.Not.Null);
            Assert.That(box.Q("LevelTiles"), Is.Null);
            Assert.That(box.Q<UiButton>("GroupCodeSwitch").Disabled, Is.True, "JOIN BY CODE: the online lane's");
            var fill = box.Q<UiButton>("TeamFillTick");
            Assert.That(UiLayout.GetMeta(fill, "on", false), Is.EqualTo(true), "FILL EMPTY PLACES on by default");
            fill.EmitPressed();
            Assert.That(game.Settings["team_fill"], Is.EqualTo(false));
            view.SizeBoxButton.EmitPressed();
            Assert.That(view.Dialogs.SizeBox, Is.Null, "the icon again closes it");
        }

        // ------------------------------------------------------------------ the pages

        [Test]
        public void TheBarsButtonsOpenTheirPagesOrTheirHooks()
        {
            var view = Make();
            view.SettingsButton.EmitPressed();
            var sp = view.FindSettings();
            Assert.That(sp, Is.Not.Null, "SETTINGS over the lobby");
            view.SettingsButton.EmitPressed();
            int panels = 0;
            for (int i = 0; i < view.childCount; i++)
                if (view[i] is SettingsPanel)
                    panels++;
            Assert.That(panels, Is.EqualTo(1), "one at a time");
            Assert.That(view.ModalOpen(), Is.True);
            sp.RemoveFromHierarchy();
            Button(view.WalletBar, "CoinPill").EmitPressed();
            AssertStubPage(view, "COINS");
            view.FriendsButton.EmitPressed();
            AssertStubPage(view, "FRIENDS");
            Button(view.BottomBar, "BundlesButton").EmitPressed();
            AssertStubPage(view, "WARDROBE");
            Button(view.BottomBar, "GunsButton").EmitPressed();
            Assert.That(GunsPage.Of(view), Is.Not.Null, "GUNS (GunsPageTests)");
            view.PlayerCard.EmitPressed();
            AssertStubPage(view, "PROFILE");
            var coins = new List<string>();
            int wardrobe = 0, profile = 0;
            LobbyHooks.OpenCoins = (lobby, focus) => coins.Add(focus);
            LobbyHooks.OpenWardrobe = lobby => wardrobe++;
            LobbyHooks.OpenProfile = lobby => profile++;
            Button(view.WalletBar, "CoinPill").EmitPressed();
            Button(view.WalletBar, "GemPill").EmitPressed();
            Assert.That(coins, Is.EqualTo(new[] { "", "win" }), "the DIAMONDS pill: the page's DIAMONDS side");
            Button(view.BottomBar, "BundlesButton").EmitPressed();
            view.PlayerCard.EmitPressed();
            Assert.That((wardrobe, profile), Is.EqualTo((1, 1)));
            Assert.That(view.Dialogs.Modal, Is.Null, "the hooks' own pages");
        }

        // ------------------------------------------------------------------ the name

        [Test]
        public void ANewPlayerIsAskedForANameOnce()
        {
            game.Profile["name_set"] = false;
            var view = Make();
            Assert.That(OpenTitle(view), Is.EqualTo("CHOOSE YOUR NAME"));
            var m = view.Dialogs.Modal;
            var edit = m.Q<UiLineEdit>("NameEdit");
            Assert.That(edit.Text, Is.EqualTo("NEO WOLF 7"));
            Assert.That(edit.MaxLength, Is.EqualTo(GameState.NAME_MAX));
            Assert.That(Button(m, "NameCancel").text, Is.EqualTo("KEEP"));
            Assert.That(m.Q<Label>("NamePreview").text, Is.EqualTo("SHOWN AS:  " + game.CleanName("NEO WOLF 7")));
            Assert.That(Marks(), Does.Contain("[LoneWolf] name prompt"));
            // nothing that can be shown: the editor stays and says so
            edit.Text = "!!!";
            Button(m, "NameOk").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.SameAs(m));
            Assert.That(m.Q<Label>("NamePreview").text, Is.EqualTo(LobbyDialogs.NAME_NOTHING));
            edit.Text = "Grey Fang";
            Button(m, "NameOk").EmitPressed();
            string kept = game.CleanName("Grey Fang");
            Assert.That(kept, Is.Not.Empty);
            Assert.That(game.Profile["name"], Is.EqualTo(kept));
            Assert.That(game.Profile["name_set"], Is.EqualTo(true));
            Assert.That(view.PlayerName.text, Is.EqualTo(kept), "the player card follows");
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.True, "saved");
            // KEEP keeps the name and asks no more
            game.Profile["name_set"] = false;
            var again = Make();
            Button(again.Dialogs.Modal, "NameCancel").EmitPressed();
            Assert.That(game.Profile["name_set"], Is.EqualTo(true));
            Assert.That(game.Profile["name"], Is.EqualTo(kept));
            Assert.That(Make().Dialogs.Modal, Is.Null);
        }

        [Test]
        public void ThePencilEditsTheName()
        {
            var view = Make();
            view.EditName.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("PLAYER NAME"));
            Assert.That(Button(view.Dialogs.Modal, "NameCancel").text, Is.EqualTo("CANCEL"));
            Button(view.Dialogs.Modal, "NameRandom").EmitPressed();
            Assert.That(view.Dialogs.Modal.Q<UiLineEdit>("NameEdit").Text, Is.Not.EqualTo("NEO WOLF 7").And.Not.Empty);
            Button(view.Dialogs.Modal, "NameCancel").EmitPressed();
            Assert.That(game.Profile["name"], Is.EqualTo("NEO WOLF 7"), "CANCEL keeps it");
        }

        // ------------------------------------------------------------------ the bare lobby (the coins lane's frame)

        [Test]
        public void TheCoinsLanesFrameRunsOnlyOverTheBareLobby()
        {
            var view = Make();
            var busy = new List<bool>();
            int full = 0;
            LobbyHooks.BareLobby = (lobby, b) =>
            {
                Assert.That(lobby, Is.SameAs(view));
                busy.Add(b);
            };
            LobbyHooks.ServerFull = lobby => full++;
            view.Process(1.0 / 60.0);
            Assert.That(busy, Is.EqualTo(new[] { true }), "every frame over the bare lobby; busy without the Cloud");
            Assert.That(full, Is.EqualTo(1), "SERVER IS FULL's moment: the first frame (PillFx._on_full, deferred)");
            view.Process(1.0 / 60.0);
            Assert.That((busy.Count, full), Is.EqualTo((2, 1)), "then only when the server turns full");
            view.Dialogs.Notice("NOTICE", "WORDS");
            Assert.That(view.Bare(), Is.False);
            view.Process(1.0 / 60.0);
            Assert.That(busy.Count, Is.EqualTo(2), "a popup over it: not bare");
            view.Dialogs.CloseModal();
            view.SizeBoxButton.EmitPressed();
            Assert.That(view.Bare(), Is.False, "the TEAM box");
            view.Dialogs.CloseSizeBox();
            view.SettingsButton.EmitPressed();
            Assert.That(view.Bare(), Is.False, "SETTINGS");
            view.FindSettings().RemoveFromHierarchy();
            Assert.That(view.Bare(), Is.True);
            view.Process(1.0 / 60.0);
            Assert.That(busy.Count, Is.EqualTo(3), "bare again");
        }

        [Test]
        public void APhoneInARoomAGroupASearchOrAMatchIsBusyForAnInvite()
        {
            var view = Make();
            Assert.That(view.BusyForInvites(), Is.True, "no Cloud: busy");
            var cloud = new Cloud(null, clock, files, game, null, log);
            Services.Register<Cloud>(cloud);
            Assert.That(view.BusyForInvites(), Is.False, "a free phone");
            cloud.RoomCode = "123456";
            Assert.That(view.BusyForInvites(), Is.True, "hosting a CUSTOM ROOM");
            cloud.RoomCode = "";
            cloud.JoinState = "asking";
            Assert.That(view.BusyForInvites(), Is.True, "joining one");
            cloud.JoinState = "";
            cloud.InSession = true;
            Assert.That(view.BusyForInvites(), Is.True, "in a match");
            cloud.InSession = false;
            cloud.SessionMulti = true;
            Assert.That(view.BusyForInvites(), Is.True, "in an online match");
            cloud.SessionMulti = false;
            var online = new FakeOnline { Searching = "quick" };
            LobbyHooks.Online = online;
            Assert.That(view.BusyForInvites(), Is.True, "searching");
            online.Searching = "";
            Assert.That(view.BusyForInvites(), Is.False);
            view.StartButton.Disabled = true;
            Assert.That(view.BusyForInvites(), Is.True, "START's match loading");
        }

        [Test]
        public void TheRoomsHooksOpenTheCustomRoomPagesAndHearTheLobbyIsBack()
        {
            int back = 0;
            LobbyHooks.BackInLobby = lobby => back++;
            var view = Make();
            Assert.That(back, Is.EqualTo(1), "back in the lobby once it is up");
            var rooms = new List<string>();
            var friends = new List<string>();
            LobbyHooks.OpenFriends = (lobby, kind) => friends.Add(kind);
            view.OpenFriends("rooms");
            view.OpenRoomPage();
            Assert.That(friends, Is.EqualTo(new[] { "rooms", "room" }), "without the rooms hook: the online lane's");
            LobbyHooks.OpenRooms = (lobby, kind) => rooms.Add(kind);
            view.OpenFriends("rooms");
            view.OpenRoomPage();
            view.OpenFriends("friends");
            Assert.That(rooms, Is.EqualTo(new[] { "rooms", "room" }));
            Assert.That(friends.Count, Is.EqualTo(3), "FRIENDS stays the online lane's");
            // a whole page shown as the lobby's: Android back runs its own way back
            var page = new VisualElement { name = "RoomsPage" };
            int backs = 0;
            var m = view.Dialogs.Host(page, () => backs++);
            Assert.That(view.Dialogs.Modal, Is.SameAs(m));
            Assert.That(m.Contains(page), Is.True);
            Assert.That(view.ModalOpen(), Is.True);
            view.GoBack();
            Assert.That(backs, Is.EqualTo(1));
            Assert.That(view.Dialogs.Modal, Is.SameAs(m), "its own way back decides");
            view.Dialogs.Host(new VisualElement());
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "with none of its own: it closes");
        }

        // ------------------------------------------------------------------ the search tab (lobby_search.gd)

        [Test]
        public void WhileTheQuickMatchSearchesTheTabHangsFromTheTopAndItsXCancels()
        {
            var online = new FakeOnline();
            LobbyHooks.Online = online;
            var view = Make();
            var tab = view.Search;
            Assert.That(tab.name, Is.EqualTo("SearchTab"));
            Assert.That(view.SearchLayer.Contains(tab), Is.True, "on its own layer");
            Assert.That(tab.Q<Label>("SearchTimer").text, Is.EqualTo("0:00"));
            Assert.That(tab.Q<UiButton>("SearchCancel"), Is.SameAs(tab.Cancel));
            view.Process(0.016);
            Assert.That(UiLayout.IsVisible(tab), Is.False, "nothing searches");
            online.Searching = "quick";
            online.Elapsed = 3.4;                   // (NetMatch.elapsed)
            view.Process(0.016);
            Assert.That(tab.IsShown, Is.True);
            Assert.That(UiLayout.IsVisible(tab), Is.True);
            Assert.That(tab.Line.text, Is.EqualTo("SEARCHING FOR PLAYERS"), "no time is promised");
            Assert.That(tab.Line.style.fontSize.value.value, Is.EqualTo(17f));
            Assert.That(tab.Timer.text, Is.EqualTo("0:03"));
            Assert.That(UiLayout.IsVisible(tab.Players), Is.False, "no PLAYERS n/N for the 1 vs 1");
            Assert.That(UiLayout.IsVisible(tab.Cancel), Is.True, "the X");
            Assert.That(audio.Ducks, Is.EqualTo(new[] { SearchTab.MUSIC_DUCK_DB }), "the lobby music ducked");
            Assert.That(tab.Dropping, Is.True, "it slides down from the top edge");
            Assert.That(tab.style.marginTop.value.value, Is.EqualTo(SearchTab.DropOffset(0.016)).Within(1e-4f));
            Assert.That(SearchTab.DropOffset(0.0), Is.EqualTo(SearchTab.DROP_FROM));
            Assert.That(SearchTab.DropOffset(SearchTab.DROP_S * 0.5), Is.EqualTo(-15f).Within(1e-3f), "cubic, easing out");
            online.Status = "CONNECTING...";
            online.Elapsed = 12.0;
            view.Process(0.3);
            Assert.That(tab.Dropping, Is.False);
            Assert.That(tab.style.marginTop.value.value, Is.EqualTo(0f), "down in DROP_S");
            Assert.That(tab.Line.text, Is.EqualTo("CONNECTING..."), "the caller's own line");
            Assert.That(tab.Timer.text, Is.EqualTo("0:12"));
            online.Status = "";
            view.Process(0.016);
            Assert.That(tab.Line.text, Is.EqualTo("SEARCHING FOR PLAYERS"), "however long it takes");
            tab.Cancel.EmitPressed();
            Assert.That(online.Cancels, Is.EqualTo(1), "the X cancels the search");
            view.Process(0.016);
            Assert.That(tab.IsShown, Is.False, "the tab goes with the search");
            Assert.That(UiLayout.IsVisible(tab), Is.False);
            Assert.That(audio.Ducks, Is.EqualTo(new[] { SearchTab.MUSIC_DUCK_DB, 0.0 }), "the music back to its level");
        }

        /// <summary>Cloud.session_started's handlers (its event's field).</summary>
        static Action<bool> SessionStartedOf(Cloud cloud) => (Action<bool>)typeof(Cloud).GetField("SessionStarted",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(cloud);

        static int Handlers(Cloud cloud) => SessionStartedOf(cloud)?.GetInvocationList().Length ?? 0;

        [Test]
        public void TheMatchFoundSoundPlaysWhenTheSearchHandsOverToItsMatch()
        {
            var cloud = new Cloud(null, clock, files, game, null, log);
            Services.Register<Cloud>(cloud);
            int before = Handlers(cloud);
            var online = new FakeOnline { Searching = "quick", Elapsed = 1.0 };
            LobbyHooks.Online = online;
            var view = Make();
            view.Process(0.016);
            Assert.That(Handlers(cloud), Is.EqualTo(before + 1), "the tab follows the Cloud's session_started");
            SessionStartedOf(cloud)(true);
            Assert.That(audio.Played, Is.EqualTo(new[] { ("match_found", -2.0) }));
            online.Searching = "";
            view.Process(0.016);
            SessionStartedOf(cloud)(false);
            Assert.That(audio.Played.Count, Is.EqualTo(1), "not once the tab is gone");
            view.Search.Exit();                     // (the lobby leaves the screen: DetachFromPanelEvent)
            Assert.That(Handlers(cloud), Is.EqualTo(before), "no longer followed");
        }

        /// <summary>PLAY's tap starts a search: in the same frame the teal plate sleeps, and the mode card steps back a little.</summary>
        [Test]
        public void PlaySleepsFromTheFrameOfTheTapWhileAMatchIsLookedFor()
        {
            var online = new FakeOnline { ThenSearches = "quick" };
            LobbyHooks.Online = online;
            game.Mode = "lonewolf";
            var view = Make();
            view.UpdateStartGate();
            Assert.That((UiLayout.IsVisible(view.MatchingPlate), view.ModeCard.style.opacity.value), Is.EqualTo((false, 1f)));
            view.StartButton.EmitPressed();
            Assert.That(online.Starts, Has.Count.EqualTo(1));
            Assert.That((UiLayout.IsVisible(view.MatchingPlate), UiLayout.IsVisible(view.StartButton)), Is.EqualTo((true, false)), "no frame later");
            Assert.That((view.MatchingPlate.HeroStyle, Caption(view.MatchingPlate), view.MatchingPlate.Disabled), Is.EqualTo(("waiting", "MATCHING", true)));
            Assert.That(((Label)UiKit.Child(view.MatchingPlate, "Caption")).style.color.value, Is.EqualTo(Palette.WaitText));
            Assert.That(view.ModeCard.style.opacity.value, Is.EqualTo(LobbyRules.MODE_CARD_WAITS));
            online.Searching = "";
            view.UpdateStartGate();
            Assert.That((UiLayout.IsVisible(view.MatchingPlate), UiLayout.IsVisible(view.StartButton)), Is.EqualTo((false, true)), "cancelled: PLAY again");
            Assert.That(view.ModeCard.style.opacity.value, Is.EqualTo(1f));
            online.Searching = "quick";
            online.Room = true;
            view.UpdateStartGate();
            Assert.That(view.ModeCard.style.opacity.value, Is.EqualTo(LobbyRules.MODE_CARD_DIM), "a room's lobby is as it was");
        }

        /// <summary>Whether the match card is in sight (Loading.HoldPicture: it is up, and loads, before it is).</summary>
        static bool InSight(VisualElement card)
        {
            foreach (var part in card.Children())
                if (part.style.visibility.value == Visibility.Hidden)
                    return false;
            return true;
        }

        FakePlatform OnAPhone()
        {
            var phone = new FakePlatform { Mobile = true };
            Services.Register<IPlatform>(phone);
            return phone;
        }

        /// <summary>The search's seat loads its match at once; the lobby says OPPONENT FOUND for a moment before the match's page is there.
        /// From that frame on nothing takes the seat back, and nothing is later than before.</summary>
        [Test]
        public void SomebodyIsFoundTheTabSaysSoAndThenTheMatchsPageComes()
        {
            var phone = OnAPhone();
            var online = new FakeOnline { Searching = "quick", Elapsed = 7.2 };
            LobbyHooks.Online = online;
            var view = Make();
            view.Process(0.3);
            var tab = view.Search;
            online.Searching = "";                  // (the search side: this search is over, its seat's match loads)
            view.LoadMatch(true);
            Assert.That((tab.IsFound, tab.IsShown, tab.Line.text), Is.EqualTo((true, true, "OPPONENT FOUND")));
            Assert.That(tab.Line.style.fontSize.value.value, Is.EqualTo(26f), "bigger than the line before");
            Assert.That(tab.Timer.text, Is.EqualTo("0:07"));
            Assert.That(phone.Buzzes, Is.EqualTo(new[] { 120 }), "the phone in a pocket too");
            Assert.That(view.Match, Is.Not.Null, "it loads already");
            Assert.That((view.Match.Held, InSight(view.Match)), Is.EqualTo((true, false)));
            Assert.That(view.Match.pickingMode, Is.EqualTo(PickingMode.Position), "and the lobby takes no touch any more");
            // the X is gone and dead, back does nothing
            Assert.That((UiLayout.IsVisible(tab.Cancel), tab.OnCancel), Is.EqualTo((false, (Action)null)));
            tab.Cancel.EmitPressed();
            view.GoBack();
            view.CancelSearch();
            Assert.That((online.Cancels, view.Dialogs.Modal), Is.EqualTo((0, (VisualElement)null)), "nothing gives the seat back, nothing asks");
            // the plate turns from cream to teal again; everything else stays as in the search
            var flash = tab.Q("SearchFlash");
            Assert.That((UiLayout.IsVisible(flash), flash.style.opacity.value), Is.EqualTo((true, 1f)));
            Assert.That(tab.IndexOf(flash), Is.Zero, "under the words");
            view.Process(0.125);
            Assert.That(flash.style.opacity.value, Is.EqualTo(0.5f).Within(1e-4f));
            view.Process(0.125);
            Assert.That(UiLayout.IsVisible(flash), Is.False);
            view.UpdateStartGate();
            Assert.That((UiLayout.IsVisible(view.MatchingPlate), view.ModeCard.style.opacity.value), Is.EqualTo((true, LobbyRules.MODE_CARD_WAITS)));
            view.Process(0.19);                     // 0.44 s
            Assert.That((tab.IsShown, tab.Timer.text, view.Match.Held), Is.EqualTo((true, "0:07", true)), "the clock stands");
            view.Process(0.02);
            Assert.That((view.Match.Held, InSight(view.Match)), Is.EqualTo((false, true)), "the page is there, the lobby under it");
            view.Process(0.02);
            Assert.That((tab.IsFound, tab.IsShown), Is.EqualTo((false, false)));
            Assert.That(tab.Line.style.fontSize.value.value, Is.EqualTo(17f), "ready for the next search");
            view.Process(0.7);                      // 1.18 s
            Assert.That(flow.Calls, Is.Empty);
            view.Process(0.04);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }), "the match's scene is asked for at the time it always was");
            Assert.That(phone.Buzzes, Has.Count.EqualTo(1));
        }

        [Test]
        public void ATeamsSearchSaysMatchFoundAndTheSwitchKeepsThePhoneStill()
        {
            var phone = OnAPhone();
            game.Settings["vibration"] = false;
            var online = new FakeOnline { Searching = "group", Found = 3, Needed = 4, Players = 2, Member = true };
            LobbyHooks.Online = online;
            var view = Make();
            view.Process(0.3);
            Assert.That(UiLayout.IsVisible(view.Search.Players), Is.True);
            online.Searching = "";
            view.LoadMatch(true);
            Assert.That((view.Search.IsFound, view.Search.Line.text), Is.EqualTo((true, "MATCH FOUND")));
            Assert.That(UiLayout.IsVisible(view.Search.Players), Is.False, "3/4 was the last count, not the match's");
            Assert.That(phone.Buzzes, Is.Empty, "SETTINGS: no vibration out of a match");
        }

        [Test]
        public void WithTheAnimationsOffThePlateDoesNotFlash()
        {
            CalmMotion.Forced = true;
            try
            {
                var online = new FakeOnline { Searching = "quick" };
                LobbyHooks.Online = online;
                var view = Make();
                view.Process(0.3);
                view.LoadMatch(true);
                Assert.That(view.Search.IsFound, Is.True);
                Assert.That(view.Search.Q("SearchFlash"), Is.Null);
                view.Process(0.1);
            }
            finally
            {
                CalmMotion.Forced = null;
            }
        }

        /// <summary>A match that no search on the screen has found (a room's, a challenge's, a seat under a warm-up's card) loads as
        /// ever: its page at once.</summary>
        [Test]
        public void AMatchWithoutASearchInSightComesAtOnce()
        {
            var phone = OnAPhone();
            LobbyHooks.Online = new FakeOnline();
            var view = Make();
            view.Process(0.3);
            view.LoadMatch(true);
            Assert.That((view.Search.IsFound, view.Match.Held, InSight(view.Match)), Is.EqualTo((false, false, true)));
            var online = new FakeOnline { Searching = "quick" };
            LobbyHooks.Online = online;
            var warmingUp = Make();
            warmingUp.Process(0.3);
            warmingUp.LoadMatch(false);
            warmingUp.LoadMatch(true);
            Assert.That((warmingUp.Search.IsFound, warmingUp.Match.Held, InSight(warmingUp.Match)), Is.EqualTo((false, false, true)), "its tab was covered");
            Assert.That(phone.Buzzes, Is.Empty);
        }

        [Test]
        public void AGroupSearchCountsItsFramesAndPlayersAndAMembersTabHasNoX()
        {
            var online = new FakeOnline { Searching = "group", Found = 1, Needed = 4, Players = 2 };
            LobbyHooks.Online = online;
            var view = Make();
            var tab = view.Search;
            view.Process(0.5);
            Assert.That(tab.Elapsed, Is.EqualTo(0.5).Within(1e-9), "counted from when it showed");
            Assert.That(tab.Timer.text, Is.EqualTo("0:00"));
            Assert.That(tab.Players.text, Is.EqualTo("PLAYERS 1/4"));
            Assert.That(UiLayout.IsVisible(tab.Players), Is.True);
            view.Process(0.6);
            Assert.That(tab.Timer.text, Is.EqualTo("0:01"));
            online.Found = 6;
            view.Process(0.016);
            Assert.That(tab.Players.text, Is.EqualTo("PLAYERS 4/4"), "found clamped to needed");
            // a member's tab: no X, and back asks before quitting (the leader's search goes on)
            online.Member = true;
            view.Process(0.016);
            Assert.That(UiLayout.IsVisible(tab.Cancel), Is.False);
            Assert.That(tab.OnCancel, Is.Null);
            view.CancelSearch();
            view.GoBack();
            Assert.That(online.Cancels, Is.Zero, "only the leader cancels");
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "the quit question");
            view.Dialogs.CloseModal();
            // a new kind of search counts from 0:00
            online.Member = false;
            online.Searching = "quick";
            online.Elapsed = 0.2;
            view.Process(0.016);
            Assert.That(tab.Timer.text, Is.EqualTo("0:00"));
            Assert.That(UiLayout.IsVisible(tab.Players), Is.True, "(the online lane's count: 6/4 asked)");
            online.Needed = 0;
            view.Process(0.016);
            Assert.That(UiLayout.IsVisible(tab.Players), Is.False, "needed 0 hides the count");
            Assert.That(audio.Ducks, Is.EqualTo(new[] { SearchTab.MUSIC_DUCK_DB, 0.0, SearchTab.MUSIC_DUCK_DB }));
        }

        [Test]
        public void TheSearchTabClearsTheWalletBarAndTheNoticeLineRunsUpToIt()
        {
            var online = new FakeOnline { Searching = "quick" };
            LobbyHooks.Online = online;
            var view = Make();
            Assert.That(view.NoticeLine.style.width.value.value, Is.EqualTo(LobbyRules.NoticeW(null)));
            view.Process(0.016);                    // (shown: placed on the canvas the lobby was built for, 16:9)
            float left = VIEW.x + InboxButton.LEFT - 8f - SearchTab.TAB_W;
            Assert.That(left, Is.EqualTo(666f), "16:9: between the man's head and the letters' button");
            Assert.That(view.Search.style.marginLeft.value.value, Is.EqualTo(left - 640f));
            Assert.That(view.NoticeLine.style.width.value.value, Is.EqualTo(LobbyRules.NoticeW(new[] { left })), "the notice line runs up to the tab");
            online.Searching = "";
            view.Process(0.016);
            Assert.That(view.NoticeLine.style.width.value.value, Is.EqualTo(LobbyRules.NoticeW(null)));
            // a 19.5:9 screen: beside his head, where the warm-up's plate under it begins too
            view.PlaceTopTabs(1560f);
            Assert.That(view.Search.style.marginLeft.value.value, Is.EqualTo(108f).Within(0.01f));
            online.Searching = "quick";
            view.Search.Begin(null);
            view.PlaceTopTabs(1560f);
            Assert.That(view.Search.style.marginLeft.value.value, Is.EqualTo(108f).Within(0.01f), "shown too");
        }

        [Test]
        public void TheSearchTabStaysOverWhatOpensAndTheMatchCardOverAll()
        {
            var view = Make();
            view.Dialogs.Notice("DUEL", "x");
            Assert.That(view[view.childCount - 1], Is.SameAs(view.Dialogs.Modal), "(opened last)");
            view.Process(0.016);
            Assert.That(view[view.childCount - 1], Is.SameAs(view.SearchLayer), "the search tab over the popup");
            view.Dialogs.CloseModal();
            Assert.That(view.Bare(), Is.True);
            view.LoadMatch();
            Assert.That(view.Bare(), Is.False, "nothing new over the match card");
            view.Dialogs.Notice("DUEL", "y");
            view.Process(0.016);
            Assert.That(view[view.childCount - 1], Is.SameAs(view.Match), "the match card over all");
            Assert.That(view[view.childCount - 2], Is.SameAs(view.SearchLayer));
        }

        [Test]
        public void FollowingASearchAllocatesNothing()
        {
            var online = new FakeOnline { Searching = "group", Found = 2, Needed = 4 };
            LobbyHooks.Online = online;
            var view = Make();
            for (int i = 0; i < 30; i++)
                view.Process(0.016);                // (the drop done, the texts made)
            view.Process(0.5);
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 20; i++)
                    view.Process(0.01);             // (within one second: no new words)
            }, "20 frames of a search",
                () => view.Process(0.8));           // (START's gate now: 4 times a second, not a frame's; the next second begun)
        }

        // ------------------------------------------------------------------ the group's mode (on_group_changed)

        [Test]
        public void TheLeadersPicksGoToTheGroupAndAMembersCardFollowsUntilItLeaves()
        {
            var online = new FakeOnline { Players = 2 };
            LobbyHooks.Online = online;
            game.Mode = "training";
            game.TeamSize = 1;
            game.Duel = false;
            var view = Make();
            // the leader: a new group gets the leader's choice, once
            online.GroupNow = new GDict { ["gid"] = "g1", ["mode"] = "training", ["size"] = 1L };
            view.OnGroupChanged();
            view.OnGroupChanged();
            Assert.That(online.Modes, Is.EqualTo(new[] { "training 1" }));
            // the leader's picks go to the group (_pick, a tile of the mode page)
            view.Dialogs.SelectMode();
            view.Dialogs.Pick("lonewolf");
            Assert.That(view.Dialogs.Modal, Is.Null);
            view.Dialogs.PickSize("lonewolf", 4);
            Assert.That(online.Modes, Is.EqualTo(new[] { "training 1", "lonewolf 1", "lonewolf 4" }));
            view.Dialogs.SelectMode();
            Button(view.Dialogs.Modal, "SizeTile_duel").EmitPressed();
            Assert.That(online.Modes[3], Is.EqualTo("lonewolf 1 duel"), "the mode page's DUEL");
            view.Dialogs.CloseModal();
            view.Dialogs.PickType("training", "solo");
            Assert.That(online.Modes[4], Is.EqualTo("training 1"), "a TEAM box tile");
            // a member: its card follows the leader's choice (no "duel" in an older leader's roster: LONE WOLF 1 in a
            // group of two is its DUEL)
            online.Member = true;
            online.GroupNow = new GDict { ["gid"] = "g2", ["mode"] = "lonewolf", ["size"] = 1L };
            view.OnGroupChanged();
            Assert.That((game.Mode, game.TeamSize, game.Duel), Is.EqualTo(("lonewolf", 1, true)));
            Assert.That(view.ModeName.text, Is.EqualTo("LONE WOLF"));
            online.GroupNow["duel"] = false;
            online.GroupNow["size"] = 4L;
            view.OnGroupChanged();
            Assert.That((game.Mode, game.TeamSize, game.Duel), Is.EqualTo(("lonewolf", 4, false)));
            online.GroupNow["mode"] = "nowhere";
            view.OnGroupChanged();
            Assert.That(game.Mode, Is.EqualTo("lonewolf"), "an unknown mode is not followed");
            Assert.That(online.Modes.Count, Is.EqualTo(5), "a member sets no group mode");
            // a member's pick: the page closes, the leader's choice stands
            view.Dialogs.SelectMode();
            view.Dialogs.Pick("training");
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(game.Mode, Is.EqualTo("lonewolf"));
            // out of the group: its own pick back, saved
            online.Member = false;
            online.Players = 0;
            online.GroupNow = new GDict();
            view.OnGroupChanged();
            Assert.That((game.Mode, game.TeamSize, game.Duel), Is.EqualTo(("training", 1, false)));
            Assert.That(view.ModeName.text, Is.EqualTo("TRAINING GROUND"));
            Assert.That(online.Modes.Count, Is.EqualTo(5));
        }

        [Test]
        public void AMembersDuelIsTheLeadersFlagOrLoneWolfOneInAGroupOfTwo()
        {
            var g = new GDict { ["mode"] = "lonewolf", ["size"] = 1L };
            Assert.That(LobbyRules.MemberDuel(g, false, 2), Is.True);
            Assert.That(LobbyRules.MemberDuel(g, false, 3), Is.False);
            Assert.That(LobbyRules.MemberDuel(g, true, 2), Is.False, "a room has no DUEL");
            g["duel"] = false;
            Assert.That(LobbyRules.MemberDuel(g, false, 2), Is.False, "the leader's flag");
            g["duel"] = true;
            g["size"] = 1L;
            Assert.That(LobbyRules.MemberDuel(g, false, 4), Is.True);
            Assert.That(LobbyRules.MemberDuel(new GDict { ["mode"] = "training", ["size"] = 1L }, false, 2), Is.False);
        }

        [Test]
        public void TheCoinsPillsDotSaysARecoveryCodeWaitsToBeWrittenDown()
        {
            Assert.That(LobbyWallets.WaitingCode(), Is.False, "no server, no cloud");
            var server = new ServerApi(null, clock, files, game, log);
            Services.Register<ServerApi>(server);
            var cloud = new Cloud(null, clock, files, game, null, log) { MyId = "a1b2c3" };
            Services.Register<Cloud>(cloud);
            Assert.That(LobbyWallets.WaitingCode(), Is.False, "no code kept");
            Assert.That(server.KeepRecovery("WOLF-1234-5678", "a1b2c3"), Is.True);
            Assert.That(LobbyWallets.WaitingCode(), Is.True);
            cloud.MyId = "d4e5f6";
            Assert.That(LobbyWallets.WaitingCode(), Is.False, "another account's code");
        }

        [Test]
        public void TheNoticesWordsWrapInTheirPanel()
        {
            var view = Make();
            LobbyWallets.UpdatePanel(view);
            var t = view.Dialogs.Modal.Q<Label>("UpdateText");
            Assert.That(t.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal));
            Assert.That(t.parent.style.flexBasis.value.value, Is.EqualTo(0f), "its column takes the room left, not its words' one line");
            LobbyWallets.ClosedNotice(view, "");
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").style.flexBasis.value.value, Is.EqualTo(0f));
            var strip = LobbyWallets.ClosedStrip("A LONG REASON THAT WRAPS");
            Assert.That(strip.Q<Label>("ClosedWhy").parent.style.flexBasis.value.value, Is.EqualTo(0f));
        }

        // ------------------------------------------------------------------ one popup stack with the coins pages

        /// <summary>
        /// The integration (unity/integrate): LobbyDialogs is the coins lane's IPopupFrame, so with the app's hook
        /// (IntegrationHooks: CoinsFrame.LobbyFrame) the coins pages and popups open in the lobby's own stack, one at a
        /// time, and the lobby's back goes to the open one's way back (Godot's one lobby.dialogs).
        /// </summary>
        [Test]
        public void TheCoinsPagesAndPopupsOpenInTheLobbysOwnStack()
        {
            var view = Make();
            Services.Register<ServerApi>(new ServerApi(null, clock, files, game, log));
            CoinsFrame.LobbyFrame = h => (h as Lobby)?.Dialogs;          // (IntegrationHooks.InstallPopups)
            try
            {
                IPopupFrame frame = CoinsFrame.For(view);
                Assert.That(frame, Is.SameAs(view.Dialogs), "the lobby's own frame");
                view.Dialogs.OpenModal("SELECT MODE");
                VisualElement lobbyPopup = view.Dialogs.Modal;
                int closed = 0;
                frame.ModalClosed += () => closed++;
                UiBox body = frame.OpenPage("COINS", false);
                Assert.That(lobbyPopup.parent, Is.Null, "the lobby's popup went: one at a time");
                Assert.That(closed, Is.EqualTo(1), "modal_closed");
                Assert.That(body.name, Is.EqualTo("PageBody"), "open_page's body, the content column");
                Assert.That(view.Q("PageBody"), Is.SameAs(body), "in the lobby's page");
                int backs = 0;
                CoinsPopups.NotEnough(view, 50, () => backs++);
                Assert.That(view.Q("NoCoins"), Is.Not.Null, "a coins popup takes the page's place");
                Assert.That(view.Q("PageBody"), Is.Null);
                Assert.That(view.Query("Modal").ToList().Count, Is.EqualTo(1));
                view.Dialogs.Back();
                Assert.That(backs, Is.EqualTo(1), "the lobby's back: the popup's own way back");
                frame.CloseModal();
                Assert.That(view.Dialogs.Modal, Is.Null);

                // the COINS pill with the integration's seam (IntegrationHooks.InstallPopups: LobbyHooks.OpenCoins =
                // CoinsPage.Open): the coins lane's page in the lobby's own stack, over the lobby's popup it replaces
                LobbyHooks.OpenCoins = (lobby, focus) => CoinsPage.Open(lobby, focus);
                view.Dialogs.OpenModal("SELECT MODE");
                lobbyPopup = view.Dialogs.Modal;
                Button(view.WalletBar, "CoinPill").EmitPressed();
                Assert.That(lobbyPopup.parent, Is.Null, "one at a time");
                Assert.That(view.Dialogs.Modal, Is.Not.Null, "lobby_coins.gd open_page: in lobby.dialogs");
                Assert.That(view.Dialogs.Modal.Q("CoinsPage"), Is.Not.Null, "the coins lane's COINS page, not a stand-in");
                Assert.That(view.Q<Label>("PageTitle")?.text, Is.EqualTo("COINS"));
                Assert.That(view.Query("Modal").ToList().Count, Is.EqualTo(1));
                view.GoBack();
                Assert.That(view.Dialogs.Modal, Is.Null, "the phone's back closes it");
            }
            finally
            {
                CoinsFrame.LobbyFrame = null;
            }
        }

        // ------------------------------------------------------------------ back and quit

        [Test]
        public void BackAsksBeforeQuittingAndQuitQuits()
        {
            var view = Make();
            int quits = 0;
            view.QuitGame = () => quits++;
            view.GoBack();
            var q = view.Dialogs.Modal;
            Assert.That(q, Is.Not.Null);
            Assert.That(q.name, Is.EqualTo("QuitDialog"));
            Assert.That(q.Q<Label>("Title").text, Is.EqualTo("QUIT THE GAME?"));
            Button(q, "QuitCancel").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null);
            view.GoBack();
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "back closes the question");
            Assert.That(quits, Is.EqualTo(0));
            view.GoBack();
            Button(view.Dialogs.Modal, "QuitConfirm").EmitPressed();
            Assert.That(quits, Is.EqualTo(1), "no server, no cloud: QUIT quits at once");
        }

        [Test]
        public void BackClosesABanNoticeFirst()
        {
            var view = Make();
            var doc = new VisualElement { name = "Document" };
            doc.Add(view);
            int quits = 0;
            view.QuitGame = () => quits++;
            view.Dialogs.ConfirmQuit();
            BanNotice n = BanNotice.ShowOver(view, 0, 3, "cheat");
            Assert.That(n.parent, Is.SameAs(doc), "over the lobby's document: the lobby's own layers stay under it");
            view.GoBack();
            Assert.That(n.IsClosed, Is.True, "back closes the ban notice");
            Assert.That(BanNotice.Current, Is.Null);
            Assert.That(view.Dialogs.Modal?.name, Is.EqualTo("QuitDialog"), "the popup under it stays");
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "then back closes the popup");
            Assert.That(quits, Is.EqualTo(0));
        }

        [Test]
        public void BackOverProfileClosesItBeforeItAsksToQuit()
        {
            // lobby.gd _notification: "elif profile_ui.layer: profile_ui.close()", after a popup and the size box, before
            // the wardrobe and the quit question (the audit's F19: back over PROFILE asked to quit)
            var view = Make();
            bool open = true;
            int closes = 0;
            LobbyHooks.ProfileOpen = l =>
            {
                Assert.That(l, Is.SameAs(view));
                return open;
            };
            LobbyHooks.CloseProfile = l =>
            {
                Assert.That(l, Is.SameAs(view));
                closes++;
                open = false;
            };
            int quits = 0;
            view.QuitGame = () => quits++;
            view.GoBack();
            Assert.That(closes, Is.EqualTo(1), "back closes PROFILE");
            Assert.That(view.Dialogs.Modal, Is.Null, "and asks nothing");
            view.GoBack();
            Assert.That(view.Dialogs.Modal?.name, Is.EqualTo("QuitDialog"), "then it asks before quitting");
            Assert.That(closes, Is.EqualTo(1));
            Button(view.Dialogs.Modal, "QuitCancel").EmitPressed();

            // a popup over PROFILE takes the back first (dialogs.back()), PROFILE stays
            open = true;
            view.GoBack();
            Assert.That(closes, Is.EqualTo(2));
            open = true;
            view.Dialogs.ConfirmQuit();
            view.GoBack();
            Assert.That(view.Dialogs.Modal, Is.Null, "back closes the popup");
            Assert.That(closes, Is.EqualTo(2), "PROFILE under it stays");
            Assert.That(quits, Is.EqualTo(0));

            // only one of the two hooks set (no social screens): no PROFILE to close, back asks before quitting
            LobbyHooks.CloseProfile = null;
            Assert.That(open, Is.True);
            view.GoBack();
            Assert.That(view.Dialogs.Modal?.name, Is.EqualTo("QuitDialog"), "no PROFILE to close: back asks before quitting");
            Assert.That(closes, Is.EqualTo(2));
            Button(view.Dialogs.Modal, "QuitCancel").EmitPressed();
            Assert.That(quits, Is.EqualTo(0));
        }

        [Test]
        public void BackOverTheLobbysSettingsClosesThePanelNotTheGame()
        {
            // The search layer (Godot's CanvasLayer over the lobby's UI) stays the lobby's last child, over SETTINGS; it is
            // no popup on top of the panel (settings_panel.gd covered(): a later sibling that is a Control), so back
            // closes the panel (the audit's F19: it asked to quit).
            var view = Make();
            int quits = 0;
            view.QuitGame = () => quits++;
            view.SettingsButton.EmitPressed();
            var sp = view.FindSettings();
            Assert.That(sp, Is.Not.Null);
            view.Process(1.0 / 60.0);               // (KeepLayersOnTop: the search layer back on top)
            Assert.That(view.IndexOf(view.SearchLayer), Is.GreaterThan(view.IndexOf(sp)), "the search layer is over the panel");
            Assert.That(sp.Covered(), Is.False, "the search layer covers no panel");
            view.GoBack();
            Assert.That(view.FindSettings(), Is.Null, "back closes SETTINGS");
            Assert.That(view.Dialogs.Modal, Is.Null, "and asks nothing");
            view.GoBack();
            Assert.That(view.Dialogs.Modal?.name, Is.EqualTo("QuitDialog"), "then it asks before quitting");
            Assert.That(quits, Is.EqualTo(0));
        }

        /// <summary>
        /// The menus tour's walk through the lobby's SETTINGS (Tests/Tour/Shots/MenusTour.Settings.cs, after
        /// tests/shots_menus.gd) with its three Android backs, each a Lobby.GoBack with the lobby's search layer kept
        /// over the panel as every frame keeps it: back answers EXTREME's question and keeps the panel and the graphics
        /// as they were; back closes the Privacy Policy, not the panel; back with nothing over the panel saves and
        /// closes it and asks nothing (settings_panel.gd _notification: the question, then the page, then the panel).
        /// The tour reaches these backs only where SETTINGS opens from the gear in a tour run; this walk holds them
        /// wherever the lobby is built.
        /// </summary>
        [Test]
        public void TheMenusToursThreeBacksInTheLobbysSettings()
        {
            var view = Make();
            int quits = 0;
            view.QuitGame = () => quits++;
            view.SettingsButton.EmitPressed();
            Frames(view, 0.6);
            SettingsPanel sp = view.FindSettings();
            Assert.That(sp, Is.Not.Null, "settings opens from the gear");
            Assert.That(view.IndexOf(view.SearchLayer), Is.GreaterThan(view.IndexOf(sp)), "the search layer is over the panel");

            // DISPLAY: HIGH, then EXTREME, which asks first (it can heat the phone)
            Button(sp, "Menu_DISPLAY").EmitPressed();
            Frames(view, 0.4);
            ((UiButton)sp.GraphicsChoice[3]).EmitPressed();
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2), "tapping HIGH sets graphics 2");
            ((UiButton)sp.GraphicsChoice[4]).EmitPressed();
            Frames(view, 0.4);
            Assert.That(sp.Q("Confirm"), Is.Not.Null, "EXTREME asks before it applies");
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2), "EXTREME asks before it applies");
            view.GoBack();
            Frames(view, 0.4);
            Assert.That(view.FindSettings(), Is.SameAs(sp), "back closes the question and keeps the settings open");
            Assert.That(sp.Q("Confirm"), Is.Null, "back closes the question and keeps the settings open");
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2), "back closes the question: EXTREME not applied");
            Assert.That(view.Dialogs.Modal, Is.Null, "no quit question over the panel");

            // ACCOUNT: the Privacy Policy opens over the settings
            Button(sp, "Menu_ACCOUNT").EmitPressed();
            Frames(view, 0.4);
            Assert.That(sp.Q("PlayerIdValue"), Is.Not.Null, "ACCOUNT: the player ID");
            Button(sp, "PrivacyLink").EmitPressed();
            Frames(view, 0.5);
            Assert.That(UiKit.Child(sp, "Sheet")?.Q("DocScroll"), Is.Not.Null, "the Privacy Policy opens over the settings");
            view.GoBack();
            Frames(view, 0.4);
            Assert.That(UiKit.Child(sp, "Sheet"), Is.Null, "back closes the Privacy Policy, not the settings");
            Assert.That(view.FindSettings(), Is.SameAs(sp), "back closes the Privacy Policy, not the settings");
            Assert.That(view.Dialogs.Modal, Is.Null, "no quit question over the panel");

            // DELETE MY DATA's question and its CANCEL, HOW TO PLAY and its X, as the tour goes on
            Button(sp, "DeleteData").EmitPressed();
            Frames(view, 0.4);
            Button(sp, "ConfirmCancel").EmitPressed();
            Assert.That(sp.Q("Confirm"), Is.Null, "CANCEL closes the question");
            ((UiButton)UiKit.Child(sp, "HowToPlay")).EmitPressed();
            Frames(view, 0.6);
            VisualElement page = UiKit.Child(sp, "Sheet");
            Assert.That(page?.Q("HowToModes"), Is.Not.Null, "HOW TO PLAY opens over the settings");
            Button(page, "Close").EmitPressed();
            Frames(view, 0.3);
            Assert.That(UiKit.Child(sp, "Sheet"), Is.Null, "the page's X closes HOW TO PLAY");

            // back with nothing over the panel: saved and closed, and nothing else
            bool closed = false;
            sp.Closed += () => closed = true;
            files.Files.Remove(GameState.SETTINGS_PATH);
            view.GoBack();
            Frames(view, 0.4);
            Assert.That(closed && view.FindSettings() == null && view.Dialogs.Modal == null, Is.True,
                "back saves and closes the settings (and nothing else)");
            Assert.That(files.Exists(GameState.SETTINGS_PATH), Is.True, "back saves the settings as they close");
            Assert.That(quits, Is.EqualTo(0));
            view.GoBack();
            Assert.That(view.Dialogs.Modal?.name, Is.EqualTo("QuitDialog"), "then back asks before quitting");
            Button(view.Dialogs.Modal, "QuitCancel").EmitPressed();
            Assert.That(quits, Is.EqualTo(0));
        }

        /// <summary>The lobby's frames for `seconds` (the tour's Settle): its layers kept on top, the panel run.</summary>
        static void Frames(Lobby view, double seconds)
        {
            for (double t = 0.0; t < seconds; t += 1.0 / 60.0)
                view.Process(1.0 / 60.0);
        }
    }

    /// <summary>
    /// PLAY WITHOUT INTERNET hidden (not as Godot on purpose: OWNER CHANGE 15 Dec): while LobbyRules.LAN_SHOWN is off the
    /// mode page has no way to it and Lobby.OpenFriends("local") opens nothing, not even when a lane's
    /// LobbyHooks.OpenFriends would open it; the other kinds still reach the hooks. The LAN lane's U3 turns it on.
    /// </summary>
    public class OfflineHiddenTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        GameState game;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            var log = new FakeLog();
            var clock = new FakeClock { Ms = 1000 };
            var files = new FakeFiles();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
        }

        [TearDown]
        public void DropTheServices()
        {
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Lobby Make()
        {
            var view = new Lobby();
            view.Ready(VIEW);
            return view;
        }

        [Test]
        public void TheSwitchIsOffAndTheModePageHasNoWayToIt()
        {
            Assert.That(LobbyRules.LAN_SHOWN, Is.False);
            foreach (var w in LobbyRules.MODE_WAYS)
                Assert.That(w.kind, Is.Not.EqualTo("local"), w.text);
            var view = Make();
            view.Dialogs.SelectMode();
            var ways = view.Dialogs.Modal.Q("ModeWays");
            Assert.That(ways, Is.Not.Null);
            var under = ways.Query<UiButton>().ToList();
            Assert.That(under, Is.Not.Empty);
            foreach (UiButton b in under)
            {
                Assert.That(b.name, Is.Not.EqualTo("ModeWay_local"));
                Assert.That(b.text, Does.Not.Contain("WITHOUT INTERNET"));
            }
        }

        [Test]
        public void ALanesHookThatWouldOpenItOpensNothing()
        {
            var view = Make();
            var got = new List<string>();
            LobbyHooks.OpenFriends = (lobby, kind) =>
            {
                got.Add(kind);
                lobby.Dialogs.OpenPage("PLAY WITHOUT INTERNET");      // (what a LAN page would open)
            };
            view.OpenFriends("local");
            Assert.That(got, Is.Empty, "the hook is not asked");
            Assert.That(view.Dialogs.Modal, Is.Null, "nothing opens");
            LobbyHooks.OpenRooms = (lobby, kind) => got.Add("rooms hook " + kind);
            view.OpenFriends("local");
            Assert.That(got, Is.Empty, "with the rooms' hook as well");
            Assert.That(view.Dialogs.Modal, Is.Null);
            // the other kinds still go to their hooks
            view.OpenFriends("rooms");
            view.OpenFriends("friends");
            Assert.That(got, Is.EqualTo(new[] { "rooms hook rooms", "friends" }));
        }

        [Test]
        public void WithoutAnyHookNoStandInPageOpensEither()
        {
            var view = Make();
            view.OpenFriends("local");
            Assert.That(view.Dialogs.Modal, Is.Null, "no PLAY WITHOUT INTERNET stand-in page");
            view.OpenFriends("friends");
            Assert.That(view.Dialogs.Modal, Is.Not.Null, "FRIENDS' stand-in page still opens");
        }

        [Test]
        public void APageThePlayerClosesFades_OneThatIsReplacedDoesNot()
        {
            var view = Make();
            LobbyDialogs d = view.Dialogs;
            d.OpenPage("FRIENDS");
            d.Back();
            Assert.That((d.Modal, d.Going), Is.EqualTo(((VisualElement)null, (VisualElement)null)), "no fade unless the scene asks for it");
            d.PagesFade = true;
            int closed = 0;
            d.ModalClosed += () => closed++;

            d.OpenPage("FRIENDS");
            VisualElement page = d.Modal;
            d.Back();
            Assert.That((d.Modal, closed, d.Going), Is.EqualTo(((VisualElement)null, 1, page)), "closed at once, and it fades");
            Assert.That((view.Q("Modal"), view.Bare()), Is.EqualTo(((VisualElement)null, true)), "nobody takes it for an open one");
            VisualElement over = view.Q("PageGoesOver");
            Assert.That((view.IndexOf(over), over.pickingMode), Is.EqualTo((view.IndexOf(page) + 1, PickingMode.Position)), "it takes the touches");
            d.Step(0.04);
            Assert.That(page.style.opacity.value, Is.EqualTo(0.6f).Within(1e-4f));
            d.Step(3.0);
            Assert.That(page.style.opacity.value, Is.EqualTo(0.1f).Within(1e-4f), "a long frame is not the whole fade");
            d.Step(0.02);
            Assert.That((page.parent, over.parent, d.Going), Is.EqualTo(((VisualElement)null, (VisualElement)null, (VisualElement)null)), "gone");

            d.OpenPage("FRIENDS");
            d.Back();
            page = d.Going;
            d.OpenModal("A POPUP");
            Assert.That((d.Going, page.parent), Is.EqualTo(((VisualElement)null, (VisualElement)null)), "something else opens: it is gone");
            d.Back();
            Assert.That(d.Going, Is.Null, "a popup never fades");

            d.Host(new VisualElement(), () => d.OpenPage("THE LIST IT CAME FROM"));
            d.Back();
            Assert.That((d.Modal != null, d.Going), Is.EqualTo((true, (VisualElement)null)), "its way back opened another page");
            view.CloseLayers();
            Assert.That((d.Modal, d.Going), Is.EqualTo(((VisualElement)null, (VisualElement)null)), "a match was found: nothing fades");
        }

        [Test]
        public void ATapOnTheHeroIsShortAndStill()
        {
            const float F = 1f / 30f;
            var at = new Vector2(600f, 400f);
            // the finger is down for `frames` frames and goes `across` pixels meanwhile, on a screen of `px` pixels a canvas pixel
            bool Tap(int frames, float across, float px = 1f)
            {
                var tap = new LobbyTap();
                Assert.That(tap.Step(HeroDrag.NONE, Vector2.zero, px, F), Is.False, "no finger");
                for (int i = 0; i < frames; i++)
                    Assert.That(tap.Step(3, at + new Vector2(across * i / Math.Max(frames - 1, 1), 0f), px, F), Is.False, "still down");
                bool tapped = tap.Step(HeroDrag.NONE, Vector2.zero, px, F);
                Assert.That(tap.At, Is.EqualTo(at), "where it went down");
                Assert.That(tap.Step(HeroDrag.NONE, Vector2.zero, px, F), Is.False, "once");
                return tapped;
            }
            Assert.That(Tap(1, 0f), Is.True, "down and up in the next frame");
            Assert.That(Tap(7, 0f), Is.True, "0.23 s");
            Assert.That(Tap(9, 0f), Is.False, "0.3 s: held");
            Assert.That(Tap(4, 11f), Is.True, "11 px");
            Assert.That(Tap(4, 13f), Is.False, "13 px: a drag");
            Assert.That(Tap(4, 17f, 1.5f), Is.True, "a finer screen: 11 canvas pixels");
            Assert.That(Tap(4, 19f, 1.5f), Is.False, "13 canvas pixels");
            var two = new LobbyTap();
            two.Step(1, at, 1f, F);
            Assert.That(two.Step(2, at + Vector2.one * 50f, 1f, F), Is.True, "gone, and another finger there in the same frame");
            Assert.That(two.At, Is.EqualTo(at + Vector2.one * 50f), "the new one is followed");
        }
    }
}
