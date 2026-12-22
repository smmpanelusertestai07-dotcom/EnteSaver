// The lan lane, STEP 2: App's LanHooks (Scripts/App/LanHooks.cs), Godot's Game.lan_service() and Game.local_match():
// the Lan made once, on first use, with the registered services (Ready() run: offline), its Process in App's Pump, the
// object that gives it the app's pause (a phone's only), and `online and session is Lan`. No socket is opened here (HOST
// and JOIN are LanLoopbackTests' and LanPlayTests'): the Lan is only made and asked. Android's multicast lock is none in
// the Editor. STEP 3: Game.session = lan (SetSession: the Lan's session), local_match() on GameState.Online, and the
// page PLAY WITHOUT INTERNET over a lobby (OpenPage: made once a lobby, its Process in the Pump, the match start going
// to the arena, the lobby leaving). STEP 4: Game.lan and Game.session as the voice hub reads them (NetVoice's seams).
// The review's fixes: the Lobby scene's unload is the lobby's exit (a lobby that comes back after a match pairs and loads
// the arena again), the lobby's START greyed refuses a pairing (StartBusy), a phone without the multicast lock says why.
// A paid match that holds this phone (server_api.gd local_match_why) refuses HOST and JOIN. The match card before the
// arena (Loading.start_match) over the lobby, with the other player's name.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class LanHooksTests
    {
        string folder;
        TestLines log;
        StillClock clock;
        FileStore files;
        GameState game;
        ArenaFlow flow;
        UiFonts fonts;

        [SetUp]
        public void Fresh()
        {
            ResetAll();
            folder = PlatformTestKit.NewFolder();
            log = new TestLines();
            clock = new StillClock { TicksUs = 50_000_000 };
            files = new FileStore(folder, log);
            game = new GameState(files, clock, null, log);
            // What AppRoot's earlier steps register (RegisterPlatform, RegisterData, RegisterServer).
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(files);
            Services.Register(game);
            Services.Register<IServerLink>(new NoServer());
            flow = new ArenaFlow();
            Services.Register<ISceneFlow>(flow);
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
        }

        [TearDown]
        public void Forget()
        {
            ResetAll();
            fonts?.Dispose();
            fonts = null;
            PlatformTestKit.RemoveFolder(folder);
        }

        static void ResetAll()
        {
            LanHooks.ResetForTests();
            MulticastLock.ResetForTests();
            AndroidNetworks.ResetForTests();
            NetHost.ResetForTests();
            Services.Reset();
            Pump.ResetForTests();
            CoinsFrame.LobbyFrame = null;
        }

        /// <summary>App's Pump has a step of `lan` (its Process).</summary>
        static bool Pumped(Lan lan)
        {
            FieldInfo steps = typeof(Pump).GetField("Steps", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(steps, Is.Not.Null, "Pump keeps its steps in Steps");
            foreach (object s in (IEnumerable)steps.GetValue(null))
            {
                if (s is Action<double> step && ReferenceEquals(step.Target, lan))
                    return true;
            }
            return false;
        }

        [Test]
        public void TheLanIsMadeOnceOnFirstUseAndRuns()
        {
            Assert.That(LanHooks.Lan, Is.Null, "Game.lan: none before something asks");
            Assert.That(LanHooks.Events, Is.Null);
            Lan lan = LanHooks.LanService();
            Assert.That(lan, Is.Not.Null);
            Assert.That(LanHooks.LanService(), Is.SameAs(lan), "made once");
            Assert.That(LanHooks.Lan, Is.SameAs(lan));
            Assert.That(lan.Cloud.Status, Is.EqualTo("offline"), "its _ready ran");
            Assert.That(lan.Role, Is.EqualTo(""), "nothing open: HOST and JOIN are the tab's");
            Assert.That(Pumped(lan), Is.True, "its _process: a step of App's Pump");
            Pump.StepForTests(0.016);
            Assert.That(lan.Cloud.Status, Is.EqualTo("offline"));
            Assert.That(LanHooks.Events, Is.Not.Null);
            Assert.That(LanHooks.Events.gameObject.name, Is.EqualTo(LanHooks.HostName));
            Assert.That(LanHooks.Events.Lan, Is.SameAs(lan));
            Assert.That(NetHost.Cloud, Is.Null, "the online Cloud is asked only for a key (HOST or JOIN)");
        }

        [Test]
        public void TheOtherPhoneIsToldTheInstalledAppsVersion()
        {
            // lan.gd app_version(): the version the other phone shows beside UPDATE NEEDED, so the one a player reads in the
            // phone's own list of apps (Application.version: a build's version name), not what the game reports to the server.
            Assert.That(Lan.VersionText(BuildInfo.UnityVersionName), Is.EqualTo(BuildInfo.UnityVersionName), "a test build's name has the form a beacon takes");
            Assert.That(LanHooks.VersionFor(BuildInfo.UnityVersionName), Is.EqualTo(BuildInfo.UnityVersionName));
            Assert.That(LanHooks.VersionFor("1.16.0"), Is.EqualTo("1.16.0"));
            Assert.That(LanHooks.VersionFor("one point two"), Is.EqualTo(BuildInfo.Version), "a name no beacon takes: the game's own version");
            Assert.That(LanHooks.VersionFor(null), Is.EqualTo(BuildInfo.Version));
            Lan lan = LanHooks.LanService();
            Assert.That(lan.Version, Is.EqualTo(LanHooks.VersionFor(Application.version)));
            Assert.That(lan.AppVersion(), Is.Not.EqualTo(""), "never without a version");
        }

        [Test]
        public void TheAppsPauseReachesTheLanOnAPhoneOnly()
        {
            Lan lan = LanHooks.LanService();
            LanHooks.Events.OnApplicationPause(true);
            Assert.That(lan.Cloud.AppPaused(), Is.EqualTo(Application.isMobilePlatform),
                "cloud.gd _notification: Godot sends the pause on Android and iOS only");
            LanHooks.Events.OnApplicationPause(false);
            Assert.That(lan.Cloud.AppPaused(), Is.False);
            // (Lan.PauseChanged tells the Lan's Cloud too; what it does to HOST and JOIN: LanPlayTests)
            lan.PauseChanged(true);
            Assert.That(lan.Cloud.AppPaused(), Is.True);
            lan.PauseChanged(false);
            Assert.That(lan.Cloud.AppPaused(), Is.False);
        }

        [Test]
        public void ALocalMatchIsAnOnlineMatchWhoseSessionIsTheLan()
        {
            Lan lan = LanHooks.LanService();
            Assert.That(LanHooks.LocalMatch(), Is.False, "offline, no Game.session");
            Assert.That(LanHooks.GameSession, Is.Null);
            LanHooks.SetSession(lan);
            Assert.That(LanHooks.GameSession, Is.Not.Null, "Game.session = lan");
            Assert.That(LanHooks.GameSession.Lan, Is.SameAs(lan));
            Assert.That(LanHooks.GameSession.Local, Is.True);
            Assert.That(LanHooks.LocalMatch(), Is.False, "GameState.Online false");
            game.Online = true;
            Assert.That(LanHooks.LocalMatch(), Is.True, "online and session is Lan");
            Assert.That(LanHooks.LocalMatch(true, LanHooks.GameSession), Is.True);
            LanHooks.SetSession(null);
            Assert.That(LanHooks.GameSession, Is.Null);
            Assert.That(LanHooks.LocalMatch(), Is.False);
            game.Online = false;
            LanHooks.Online = () => true;
            LanHooks.Session = () => lan;
            Assert.That(LanHooks.LocalMatch(), Is.True, "online and session is Lan");
            LanHooks.Session = () => lan.Cloud;
            Assert.That(LanHooks.LocalMatch(), Is.True, "the Lan's Cloud is the Lan");
            LanHooks.Session = () => new Cloud(null, clock, files, game, null, log);
            Assert.That(LanHooks.LocalMatch(), Is.False, "an online match");
            LanHooks.Session = () => null;
            Assert.That(LanHooks.LocalMatch(), Is.False);
            LanHooks.Session = () => lan;
            LanHooks.Online = () => false;
            Assert.That(LanHooks.LocalMatch(), Is.False, "not online: no match against another phone");
            Assert.That(LanHooks.LocalMatch(true, lan.Cloud), Is.True);
            Assert.That(LanHooks.LocalMatch(false, lan.Cloud), Is.False);
        }

        [Test]
        public void TheLanTabsSessionIsTheArenasAndTheMatchHudsLink()
        {
            // game.gd's Game.session = lan as the arena reads it (Arena.GameSession, the duelnet lane's ISession) and as
            // the match HUD does (hud_net.gd's Game.session: the registered IHudNetLink, a SessionHudLink over it).
            Lan lan = LanHooks.LanService();
            Assert.That(Arena.GameSession, Is.Null, "no Game.session yet");
            LanHooks.SetSession(lan);
            Assert.That(Arena.GameSession, Is.InstanceOf<LanArenaSession>());
            Assert.That(Arena.GameSession, Is.SameAs(LanHooks.GameSession), "Game.session = lan: the arena's session");
            Assert.That(LanHooks.GameSession.Lan, Is.SameAs(lan));
            Assert.That(Arena.GameSession.Local, Is.True, "the arena says LOCAL");
            Assert.That(Arena.GameSession.ResumeAllowed(), Is.False, "no resume after a restart on the LAN");
            Assert.That(Arena.GameSession.InSession, Is.False, "not paired yet");
            Assert.That(Services.TryGet(out IHudNetLink link), Is.True, "the match HUD's session");
            Assert.That(link, Is.InstanceOf<SessionHudLink>());
            Assert.That(((SessionHudLink)link).Session, Is.SameAs(Arena.GameSession));
            game.Online = true;
            Assert.That(LanHooks.LocalMatch(), Is.True, "Game.local_match() reads the arena's session");
            Arena.GameSession = null;
            Assert.That(LanHooks.LocalMatch(), Is.False, "another Game.session (none): not a local match");
            LanHooks.SetSession(lan);
            LanHooks.SetSession(null);
            Assert.That(Arena.GameSession, Is.Null, "Game.session = null");
            LanHooks.SetSession(lan);
            LanHooks.ResetForTests();
            Assert.That(Arena.GameSession, Is.Null, "forgotten with the Lan");
        }

        [Test]
        public void TheLobbysWayToPlayWithoutInternetIsThePage()
        {
            // lobby_friends.gd open("local"): the social screens' SocialEnv.OpenOther("local") goes to LobbyHooks.OpenLocal,
            // which Install sets before the first scene (the other lobby hooks of this run stay as they are).
            // Not as Godot (OWNER CHANGE 15 Dec): while LobbyRules.LAN_SHOWN is off the hook opens nothing (it returns
            // before it looks at the lobby), as every other way to the page.
            Action<Lobby> was = LobbyHooks.OpenLocal;
            try
            {
                LobbyHooks.OpenLocal = null;
                LanHooks.Install();
                Assert.That(LobbyHooks.OpenLocal, Is.Not.Null, "SocialEnv.OpenOther(\"local\") opens the LAN page");
                Assert.That(LanHooks.Lan, Is.Null, "a hook only: nothing is made before something asks for the Lan");
                Assert.That(LobbyRules.LAN_SHOWN, Is.False, "hidden until the LAN lane's U3 turns it on");
                LobbyHooks.OpenLocal(null);
                Assert.That(LanHooks.Page, Is.Null, "hidden: the hook opens no page");
                Assert.That(LanHooks.Lan, Is.Null, "nor makes the Lan");
            }
            finally
            {
                LobbyHooks.OpenLocal = was;
            }
        }

        [Test]
        public void TheVoiceHearsTheLanAndTheLanTabsSession()
        {
            // net_voice.gd's Game.lan and Game.session: its "match" channel and the voice_from it connects.
            Assert.That(NetVoice.GameLan == null || NetVoice.GameLan() == null, Is.True, "no Lan yet");
            Lan lan = LanHooks.LanService();
            Assert.That(NetVoice.GameLan(), Is.SameAs(lan.Cloud), "Game.lan: the Lan's Cloud");
            Assert.That(NetVoice.GameSession(), Is.Null, "no Game.session yet");
            LanHooks.SetSession(lan);
            Assert.That(NetVoice.GameSession(), Is.SameAs(lan.Cloud), "Game.session = lan");
            LanHooks.SetSession(null);
            Assert.That(NetVoice.GameSession(), Is.Null);
            LanHooks.ResetForTests();
            Assert.That(NetVoice.GameLan == null && NetVoice.GameSession == null, Is.True, "forgotten with the Lan");
        }

        [Test]
        public void ResetForTestsForgetsTheLanAndItsStep()
        {
            Lan lan = LanHooks.LanService();
            GameObject host = LanHooks.Events.gameObject;
            LanHooks.Online = () => true;
            LanHooks.SetSession(lan);
            LanPage page = LanHooks.OpenPage(new VisualElement());
            LanHooks.ResetForTests();
            Assert.That(LanHooks.Lan, Is.Null);
            Assert.That(LanHooks.GameSession, Is.Null, "Game.session forgotten");
            Assert.That(LanHooks.Page, Is.Null);
            Assert.That(Stepped(page), Is.False, "the page's step left the Pump");
            Assert.That(LanHooks.Events, Is.Null);
            Assert.That(host == null, Is.True, "its object is gone");
            Assert.That(Pumped(lan), Is.False, "its step left the Pump");
            Assert.That(LanHooks.Online, Is.Null);
            Assert.That(LanHooks.LanService(), Is.Not.SameAs(lan), "a new Lan next time");
        }

        /// <summary>App's Pump has the page's Process as a step.</summary>
        static bool Stepped(LanPage page)
        {
            FieldInfo steps = typeof(Pump).GetField("Steps", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (object s in (IEnumerable)steps.GetValue(null))
            {
                if (s is Action<double> step && ReferenceEquals(step.Target, page))
                    return true;
            }
            return false;
        }

        [Test]
        public void ThePageOpensOverTheLobbyAndItsMatchStartLoadsTheArena()
        {
            var lobby = new VisualElement();
            LanPage page = LanHooks.OpenPage(lobby);
            Assert.That(LanHooks.Page, Is.SameAs(page));
            Assert.That(page.Alive, Is.True, "open(\"local\") in the lobby's popup stack");
            Assert.That(page.Frame, Is.SameAs(CoinsFrame.For(lobby)), "one popup stack for the lobby");
            Assert.That(lobby.Q<UiButton>("LanHost"), Is.Not.Null, "HOST");
            Assert.That(lobby.Q<UiButton>("LanJoin"), Is.Not.Null, "JOIN");
            Assert.That(page.Status.text, Is.EqualTo("PLAY WITHOUT INTERNET"));
            Assert.That(Stepped(page), Is.True, "its process: a step of App's Pump");
            Assert.That(LanHooks.Lan, Is.Not.Null, "the tab asked for the Lan (lan_service)");
            Assert.That(LanHooks.OpenPage(lobby), Is.SameAs(page), "made once a lobby");

            // Both phones paired (session_started): the match loads as an online one, over this Lan.
            Lan lan = LanHooks.Lan;
            game.TeamMatch = new GDict { ["size"] = 2L };
            page.Lan.Tab.OnSession(true);
            Assert.That(game.Online, Is.True, "Game.online");
            Assert.That(game.TeamMatch.IsEmpty(), Is.True, "the 1 vs 1");
            Assert.That(LanHooks.GameSession, Is.Not.Null);
            Assert.That(LanHooks.GameSession.Lan, Is.SameAs(lan), "Game.session = lan");
            Assert.That(LanHooks.LocalMatch(), Is.True, "Game.local_match()");
            Assert.That(page.Frame.Modal, Is.Null, "the window closed");
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena" }), "SceneFlow.GotoArena");
            page.Lan.Tab.OnSession(true);
            Assert.That(flow.Calls.Count, Is.EqualTo(1), "START is greyed: a second session is left, not loaded");
        }

        [Test]
        public void AMatchWithoutInternetShowsTheMatchCardBeforeTheArena()
        {
            Action setBack = KeepLobbyHooks();
            LobbyHooks.ResetForTests();              // (no other integration's hook runs in the lobby made here)
            try
            {
                MatchCardOverTheLobby();
            }
            finally
            {
                setBack();
                Loading.TopicForTest = "";
                GameScenes.PendingNotice = null;
                GameMarks.ResetForTests();
            }
        }

        /// <summary>The lobby's hooks as this run has them (the app's own, set before the first scene); the answer sets them
        /// back.</summary>
        static Action KeepLobbyHooks()
        {
            FieldInfo[] all = Array.FindAll(typeof(LobbyHooks).GetFields(BindingFlags.Public | BindingFlags.Static), f => !f.IsLiteral && !f.IsInitOnly);
            Assert.That(all, Is.Not.Empty, "the lobby's hooks are its public static fields");
            object[] were = Array.ConvertAll(all, f => f.GetValue(null));
            return () =>
            {
                for (int i = 0; i < all.Length; i++)
                    all[i].SetValue(null, were[i]);
            };
        }

        void MatchCardOverTheLobby()
        {
            // lobby_lan.gd _on_session: Loading.start_match(lobby), as every other match: the card with FIRST TO 5, 1 VS 1
            // LOCAL and the other player's name for 1.2 s, then the arena. Before, the arena's load began on the bare lobby.
            game.Profile["name"] = "NORTH WOLF";
            game.Profile["name_set"] = true;
            Loading.TopicForTest = "rounds";
            var lobby = new Lobby();
            lobby.Ready(new Vector2(1280f, 720f));
            LanPage page = LanHooks.OpenPage(lobby);
            LanHooks.Lan.Cloud.Opponent = new GDict { ["name"] = "SOUTH WOLF" };
            Assert.That(Loading.Session, Is.Null, "no session, no name on another match's card");
            page.Lan.Tab.OnSession(true);
            Assert.That(page.Alive, Is.False, "the window closed");
            Assert.That(lobby.Match, Is.Not.Null, "the lobby's match card");
            Assert.That(lobby.Match.parent, Is.SameAs(lobby));
            Assert.That(lobby.StartButton.Disabled, Is.True, "START greyed");
            Assert.That((UiKit.Child(lobby.StartButton, "Caption") as Label)?.text, Is.EqualTo("LOADING"));
            Assert.That(lobby.Match.Q<Label>("MatchMode").text, Is.EqualTo("LONE WOLF"));
            var chips = new List<string>();
            lobby.Match.Q("MatchChips").Query<Label>().ForEach(l => chips.Add(l.text));
            Assert.That(chips, Is.EqualTo(new[] { "FIRST TO 5", "1 VS 1 LOCAL", "VS SOUTH WOLF" }));
            Assert.That(lobby.Match.Status.text, Is.EqualTo("LOADING LONE WOLF (CARGO CAGE)..."));
            Assert.That(game.Online, Is.True, "Game.online kept: the card's and the arena's");
            Assert.That(flow.Calls, Is.Empty, "not before the card has been seen");
            page.Lan.Tab.OnSession(true);
            Assert.That(lobby.Query("MatchLoading").ToList().Count, Is.EqualTo(1), "START is greyed: a second session is left");
            for (int i = 0; i < 90; i++)
                lobby.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena" }), "then the arena, once");
            // The other player goes while the card is up: still an online match that loads (the arena says who left).
            page.Lan.Tab.OnEnded("left");
            Assert.That(game.Online, Is.True);
            // The next match against the bot is no match of this session.
            LanHooks.SetSession(null);
            Assert.That(Loading.Session == null || Loading.Session() == null, Is.True, "Game.session = null: nobody on the card");
        }

        [Test]
        public void TheLobbyLeavingLetsThePageGo()
        {
            var lobby = new VisualElement();
            LanPage page = LanHooks.OpenPage(lobby);
            Lan lan = LanHooks.Lan;
            Assert.That(page.Lan.Tab.Connected, Is.True, "the tab listens from its first build");
            lan.Role = "join";             // (as JOIN leaves it: no socket is opened here)
            LanHooks.LobbyExit();
            Assert.That(lan.Role, Is.EqualTo(""), "discovery stopped");
            Assert.That(page.Lan.Tab.Connected, Is.False, "the tab no longer listens");
            Assert.That(LanHooks.Page, Is.Null);
            Assert.That(Stepped(page), Is.False);
            LanPage next = LanHooks.OpenPage(new VisualElement());
            Assert.That(next, Is.Not.SameAs(page), "a new lobby, a new page");
            LanHooks.OpenPage(new VisualElement());
            Assert.That(Stepped(next), Is.False, "another lobby: the last one's page let go");
        }

        [Test]
        public void BackInTheLobbyAfterAMatchTheNextPairingLoadsTheArenaAgain()
        {
            var lobby = new VisualElement();
            LanPage page = LanHooks.OpenPage(lobby);
            page.Lan.Tab.OnSession(true);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena" }), "the first match");
            LanHooks.SceneLeft(SceneNames.Arena);
            Assert.That(LanHooks.Page, Is.SameAs(page), "another scene leaving is not the lobby's exit");
            LanHooks.SceneLeft(SceneNames.Lobby);              // (the arena loads: the lobby scene leaves)
            Assert.That(LanHooks.Page, Is.Null, "the lobby left: its page let go");
            Assert.That(Stepped(page), Is.False, "its step left the Pump");
            Assert.That(page.Lan.Tab.Connected, Is.False, "its tab no longer listens");
            LanHooks.SceneLeft(SceneNames.Arena);              // (the match over: back to the lobby)
            LanPage next = LanHooks.OpenPage(lobby);           // (the same element, as a lobby kept across scenes would give)
            Assert.That(next, Is.Not.SameAs(page), "the lobby that came back has its own page");
            Assert.That(Stepped(next), Is.True);
            next.Lan.Tab.OnSession(true);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena", "arena" }), "START enabled again: the next pairing loads the arena");
        }

        [Test]
        public void APairingWhileTheLobbysStartIsGreyedIsLeft()
        {
            var lobby = new VisualElement();
            bool loading = true;                               // (START tapped: a match against the bot is loading)
            LanHooks.StartBusy = host => ReferenceEquals(host, lobby) && loading;
            LanPage page = LanHooks.OpenPage(lobby);
            page.Lan.Tab.OnSession(true);
            Assert.That(flow.Calls, Is.Empty, "no LAN match over the bot's");
            Assert.That(LanHooks.GameSession, Is.Null, "Game.session untouched");
            Assert.That(game.Online, Is.False);
            loading = false;
            page.Lan.Tab.OnSession(true);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena" }), "START enabled: the pairing loads the arena");
            Assert.That(LanHooks.GameSession, Is.Not.Null);
        }

        /// <summary>The relay's rooms as the server's part reads them, set by the test.</summary>
        sealed class RoomCloud : ICloudLink
        {
            public string Tid = "", State = "", Code = "", StartedCode = "";
            public bool Session;
            public string MyId => "";
            public bool HasIdentity() => false;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "";
            public string RoomTid => Tid;
            public string JoinState => State;
            public string JoiningCode() => Code;
            public string RoomStartedCode() => StartedCode;
            public bool InSession() => Session;
            public bool SessionMulti => false;
            public GDict Group { get; } = new GDict();
        }

        [Test]
        public void APaidMatchHoldsThisPhoneUntilItIsOverOrItsRoomIsLeft()
        {
            // server_api.gd local_match_why() (G1), with _forget_unplayed() in it: a match without internet played meanwhile
            // would leave this player away from the match it paid for.
            var cloud = new RoomCloud();
            Assert.That(LanHooks.LocalMatchWhy(null, false, cloud), Is.EqualTo(""));
            Assert.That(LanHooks.LocalMatchWhy(new GDict(), false, cloud), Is.EqualTo(""), "no paid challenge: any match may start");
            var hosted = new GDict { ["tid"] = "TID1", ["role"] = "host", ["code"] = "123456", ["started"] = false };
            cloud.Tid = "TID1";
            Assert.That(LanHooks.LocalMatchWhy(hosted, false, cloud), Is.EqualTo(LanTexts.PAID_ROOM), "in its room, before its START");
            hosted["started"] = true;
            Assert.That(LanHooks.LocalMatchWhy(hosted, false, cloud), Is.EqualTo(LanTexts.PAID_WAIT), "its START went, its match did not begin");
            Assert.That(LanHooks.LocalMatchWhy(hosted, true, cloud), Is.EqualTo(LanTexts.PAID_WAIT), "its match is this phone's, its result due");
            cloud.Tid = "";
            Assert.That(LanHooks.LocalMatchWhy(hosted, true, cloud), Is.EqualTo(LanTexts.PAID_WAIT), "(its room closed for its match)");
            Assert.That(LanHooks.LocalMatchWhy(hosted, false, cloud), Is.EqualTo(""),
                "the room left, as the line says: nobody can start it here any more, and every fee comes back by itself");
            cloud.Session = true;
            Assert.That(LanHooks.LocalMatchWhy(hosted, false, cloud), Is.EqualTo(LanTexts.PAID_WAIT), "a match on now: not forgotten under it");
            hosted["reported"] = true;
            Assert.That(LanHooks.LocalMatchWhy(hosted, true, cloud), Is.EqualTo(""), "its result sent");
            // A player of the room: its join of the room's code
            cloud.Session = false;
            var joined = new GDict { ["tid"] = "TID1", ["role"] = "player", ["code"] = "123456", ["started"] = true };
            cloud.Code = "123456";
            cloud.State = "in";
            Assert.That(LanHooks.LocalMatchWhy(joined, false, cloud), Is.EqualTo(LanTexts.PAID_WAIT));
            cloud.Code = cloud.State = "";
            Assert.That(LanHooks.LocalMatchWhy(joined, false, cloud), Is.EqualTo(""), "left");
            cloud.StartedCode = "123456";
            Assert.That(LanHooks.LocalMatchWhy(joined, false, cloud), Is.EqualTo(LanTexts.PAID_WAIT), "its START came: its match is on its way");
            Assert.That(LanHooks.LocalMatchWhy(joined, false, null), Is.EqualTo(LanTexts.PAID_WAIT), "no relay to ask yet: kept");
        }

        [Test]
        public void HostAndJoinAskTheGamesServerForAPaidMatchFirst()
        {
            Assert.That(LanHooks.TabGame.LocalMatchWhy(), Is.EqualTo(""), "no server: nothing paid");
            var api = new ServerApi(null, clock, files, game, log) { Cloud = new RoomCloud { Tid = "TID1" } };
            Services.Register(api);
            Assert.That(LanHooks.TabGame.LocalMatchWhy(), Is.EqualTo(""));
            typeof(ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(api, new object[]
            {
                new GDict { ["tid"] = "TID1", ["role"] = "host", ["code"] = "123456", ["started"] = false },
            });
            LanPage page = LanHooks.OpenPage(new VisualElement());
            Assert.That(page.Status.text, Is.EqualTo(LanTexts.PAID_ROOM));
            page.Lan.Tab.PressHost();
            page.Lan.Tab.PressJoin();
            Assert.That(LanHooks.Lan.Role != "" || LanHooks.Lan.GettingReady(), Is.False, "neither opens");
            page.Lan.Tab.OnSession(true);
            Assert.That(flow.Calls, Is.Empty, "nor a match");
            Assert.That(LanHooks.GameSession, Is.Null);
        }

        [UnityTest]
        public IEnumerator TheLobbySceneLeavingIsTheLobbysExit()
        {
            LanPage page = LanHooks.OpenPage(new VisualElement());
            Scene other = SceneManager.CreateScene(SceneNames.HudEditor);
            yield return SceneManager.UnloadSceneAsync(other);
            Assert.That(LanHooks.Page, Is.SameAs(page), "another scene leaving changes nothing");
            Scene lobbyScene = SceneManager.CreateScene(SceneNames.Lobby);
            yield return SceneManager.UnloadSceneAsync(lobbyScene);
            Assert.That(LanHooks.Page, Is.Null, "the Lobby scene unloaded: lobby.gd _exit_tree's on_lobby_exit");
            Assert.That(Stepped(page), Is.False);
            LanHooks.ResetForTests();                          // (the scenes no longer heard, until the next page)
            LanPage again = LanHooks.OpenPage(new VisualElement());
            Scene back = SceneManager.CreateScene(SceneNames.Lobby);
            yield return SceneManager.UnloadSceneAsync(back);
            Assert.That(LanHooks.Page, Is.Null, "the next page after ResetForTests is let go by the lobby's exit too");
            Assert.That(Stepped(again), Is.False);
        }

        [Test]
        public void ThereIsNoMulticastLockOffAPhone()
        {
            Assert.That(MulticastLock.Acquire(), Is.Null, "the Editor (Godot: OS.get_name() != \"Android\")");
            Assert.That(MulticastLock.TAG, Is.EqualTo("lonewolf"), "lan.gd's tag");
            Assert.That(log.Lines, Has.None.Contains(MulticastLock.NO_LOCK), "no lock off a phone is no news: no line");
            Assert.That(MulticastLock.NotHeld(true), Is.False);
            Assert.That(log.Lines, Has.None.Contains(MulticastLock.NO_LOCK));
            Assert.That(MulticastLock.NotHeld(false), Is.True, "a phone that takes acquire() and holds no lock");
            Assert.That(log.Lines.FindAll(l => l.Contains(MulticastLock.NO_LOCK)).Count, Is.EqualTo(1), "is a phone without the lock: one line");
            Assert.That(log.Lines.Find(l => l.Contains(MulticastLock.NO_LOCK)), Does.Contain("(not held)"));
        }

        [Test]
        public void OffAPhoneThereIsNoListOfNetworksAndAPhoneWithoutOneSaysWhyOnceARun()
        {
            Assert.That(AndroidNetworks.List(), Is.Null, "the Editor: the system's list of addresses alone");
            Assert.That(log.Lines, Has.None.Contains(AndroidNetworks.NO_LIST));
            AndroidNetworks.NoList("AndroidJavaException: java.lang.SecurityException: ACCESS_NETWORK_STATE");
            AndroidNetworks.NoList("no connectivity service");
            Assert.That(log.Lines.FindAll(l => l.Contains(AndroidNetworks.NO_LIST)), Is.EqualTo(new[]
            {
                "warn: WolfArena: PLAY WITHOUT INTERNET runs without Android's list of networks (AndroidJavaException: " +
                "java.lang.SecurityException: ACCESS_NETWORK_STATE): it cannot tell a Wi-Fi's address from one of mobile data or a VPN",
            }), "one warning a run, with why");
        }

        [Test]
        public void APhoneWithoutTheLockSaysWhyOnceARun()
        {
            // (Acquire's Android branch: the manifest without CHANGE_WIFI_MULTICAST_STATE makes acquire() throw)
            MulticastLock.NoLock("AndroidJavaException: java.lang.SecurityException: CHANGE_WIFI_MULTICAST_STATE");
            MulticastLock.NoLock("no Wi-Fi service");
            Assert.That(log.Lines.FindAll(l => l.Contains(MulticastLock.NO_LOCK)), Is.EqualTo(new[]
            {
                "warn: WolfArena: PLAY WITHOUT INTERNET runs without the Wi-Fi multicast lock (AndroidJavaException: " +
                "java.lang.SecurityException: CHANGE_WIFI_MULTICAST_STATE): a phone that drops broadcasts to save power may " +
                "not find the other phone",
            }), "one warning a run, with why");
            MulticastLock.ResetForTests();
            MulticastLock.NoLock("no lock made");
            Assert.That(log.Lines.FindAll(l => l.Contains(MulticastLock.NO_LOCK)).Count, Is.EqualTo(2), "said again after a reset");
        }

        sealed class ArenaFlow : ISceneFlow
        {
            public readonly List<string> Calls = new List<string>();
            public string Current => SceneNames.Lobby;
            public void GotoLogin() => Calls.Add("login");
            public void GotoLobby() => Calls.Add("lobby");
            public void GotoArena() => Calls.Add("arena");
            public void GotoHudEditor() => Calls.Add("hud_editor");
        }

        sealed class NoServer : IServerLink
        {
            public bool HelloOk => false;
            public bool Closed => false;
            public bool AccountBlocked => false;
            public bool Full => false;
            public long ServerOffset => 0;
            public void Hello() { }
        }
    }
}
