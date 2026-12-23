// unity/sp-start, tests only: Assets/WolfArena/Tests/UI/LobbyMatchNoticeTests.cs (EditMode, WolfArena.UI.Tests).
// The end of a match explained once by the lobby it goes back to, as lobby_friends.gd on_lobby_ready does with
// Game.match_notice: the app's one is Arena.MatchNotice (the 1 vs 1 between phones says CONNECTION LOST / OPPONENT LEFT
// there; the server match's ends, OnlineEnd.MatchNotice, are the same list); Lobby.Ready shows a [title, text] notice
// once (GameScenes.TakePendingNotice) and empties it whatever it held, over the first name editor too (Godot's deferred
// notice opens after the editor's, in its place); a match that could not start (SceneFlow's ArenaMissing) goes first.
// A paid match that ended without its results: the notice also says what becomes of the entry fee (gap_money.txt).
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyMatchNoticeTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        GameState game;
        FakeLog log;
        FakeClock clock;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Arena.MatchNotice = new List<object>();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            // a new install's settings and a player who has a name (as LobbyTests')
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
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
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });     // SETTINGS'
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
        }

        [TearDown]
        public void DropTheServices()
        {
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Arena.MatchNotice = new List<object>();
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

        static string Title(Lobby view)
        {
            VisualElement m = view.Dialogs.Modal;
            if (m == null)
                return null;
            var t = m.Q<Label>("PageTitle") ?? m.Q<Label>("Title");
            return t?.text;
        }

        static string Text(Lobby view) => view.Dialogs.Modal?.Q<Label>("NoticeText")?.text;

        [Test]
        public void AMatchThatEndedEarlyIsExplainedOnceAsTheLobbyOpens()
        {
            Arena.MatchNotice = new List<object>
            {
                "CONNECTION LOST", "The connection was lost: the match counts as LEFT (a defeat).",
            };
            var view = Make();
            Assert.That(Title(view), Is.EqualTo("CONNECTION LOST"));
            Assert.That(Text(view), Is.EqualTo("The connection was lost: the match counts as LEFT (a defeat)."));
            Assert.That(view.Dialogs.Modal.Q<UiButton>("NoticeOk"), Is.Not.Null, "OK closes it");
            Assert.That(Arena.MatchNotice, Is.Empty, "Game.match_notice = []");
            view.Dialogs.CloseModal();
            var again = Make();
            Assert.That(again.Dialogs.Modal, Is.Null, "said once");
        }

        [Test]
        public void TheServerMatchsEndIsTheSameNotice()
        {
            OnlineEnd.MatchNotice = new List<object> { OnlineEnd.CALLED_OFF, OnlineEnd.NOT_STARTED_NOTICE };
            Assert.That(Arena.MatchNotice, Is.SameAs(OnlineEnd.MatchNotice), "the app's one (game.gd match_notice)");
            var view = Make();
            Assert.That(Title(view), Is.EqualTo("MATCH CALLED OFF"));
            Assert.That(Text(view), Is.EqualTo("The match could not start. Nothing was counted."));
            Assert.That(OnlineEnd.MatchNotice, Is.Empty, "emptied as the lobby opened");
            view.Dialogs.CloseModal();
            OnlineEnd.MatchNotice = new List<object> { "OPPONENT LEFT", "ORANGE TEAM left before the match began. Nothing was counted." };
            var next = Make();
            Assert.That(Title(next), Is.EqualTo("OPPONENT LEFT"), "the next match's end, in the next lobby");
            Assert.That(Text(next), Is.EqualTo("ORANGE TEAM left before the match began. Nothing was counted."));
        }

        // ---------------------------------------------------------------- a paid match that ended without its results

        /// <summary>The game's server: its requests kept, each answered when the test says so.</summary>
        sealed class HeldServer : IHttp
        {
            public readonly List<string> Sent = new List<string>();
            readonly List<Action<HttpResp>> waiting = new List<Action<HttpResp>>();

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Sent.Add(req.Method + " " + new Uri(req.Url).AbsolutePath);
                waiting.Add(done);
            }

            public void Answer(GDict body)
            {
                Action<HttpResp> done = waiting[0];
                waiting.RemoveAt(0);
                done(new HttpResp { Code = 200, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(body)) });
            }
        }

        sealed class KeyedPhone : ICloudLink
        {
            public string MyId => new string('a', 32);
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

        /// <summary>A phone whose paid match "t5" (20 COINS) is on, decided by the match server; `ends` runs with it.</summary>
        void WithAPaidMatch(Action<HeldServer> ends)
        {
            string urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:47841");     // (a local test address: HeldServer sends nothing)
            try
            {
                var http = new HeldServer();
                var api = new ServerApi(http, clock, new FakeFiles(), game, log) { Cloud = new KeyedPhone(), PaidResult = new RefereeResult() };
                Set(api, "Paid", new GDict { ["tid"] = "t5", ["fee"] = 20L, ["role"] = "player", ["code"] = "424242", ["size"] = 1L, ["started"] = true, ["team"] = 1L });
                Set(api, "PaidBound", true);
                Assert.That(api.ResultDue(), Is.True, "its match is on");
                Services.Register(api);
                ends(http);
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            }
        }

        static void Set(ServerApi api, string name, object value) => typeof(ServerApi).GetProperty(name).GetSetMethod(true).Invoke(api, new[] { value });

        [Test]
        public void APaidMatchCalledOffSaysThatTheEntryFeesComeBack()
        {
            WithAPaidMatch(http =>
            {
                OnlineEnd.MatchNotice = new List<object> { OnlineEnd.CALLED_OFF, OnlineEnd.NOT_STARTED_NOTICE };
                var view = Make();
                Assert.That(Title(view), Is.EqualTo("MATCH CALLED OFF"));
                Assert.That(Text(view), Is.EqualTo("The match could not start. Nothing was counted.\nPAID MATCH: EVERY ENTRY FEE COMES BACK BY ITSELF."));
                Assert.That(http.Sent, Is.EqualTo(new[] { "GET /v1/t/t5" }), "what the server settled is read, no vote goes");
                http.Answer(new GDict
                {
                    ["ok"] = true, ["t"] = new GDict { ["state"] = "refunded", ["outcome"] = new GDict { ["win_team"] = -1L } },
                    ["me"] = new GDict { ["st"] = "refunded", ["prize"] = 0L },
                });
                Assert.That(Text(view), Is.EqualTo("The match could not start. Nothing was counted.\nPAID MATCH: ENTRY FEE 20 REFUNDED"));
                StringAssert.DoesNotContain("LOST", Text(view));
                view.Dialogs.CloseModal();
                Assert.That(Make().Dialogs.Modal, Is.Null, "said once");
                Assert.That(http.Sent.Count, Is.EqualTo(1));
            });
        }

        [Test]
        public void APaidMatchTheOtherSideLeftSaysThePrize()
        {
            WithAPaidMatch(http =>
            {
                OnlineEnd.MatchNotice = new List<object> { "OPPONENT LEFT", "The other player left before the match began. Nothing was counted." };
                var view = Make();
                Assert.That(Text(view), Does.EndWith("\nPAID MATCH: WAITING FOR THE RESULT..."));
                view.Dialogs.CloseModal();                              // (closed before the answer: it goes to nobody)
                http.Answer(new GDict
                {
                    ["ok"] = true, ["t"] = new GDict { ["state"] = "done", ["outcome"] = new GDict { ["win_team"] = 1L, ["prize_each"] = 38L } },
                    ["me"] = new GDict { ["st"] = "won", ["prize"] = 38L },
                });
                Assert.That(view.Dialogs.Modal, Is.Null);
            });
            WithAPaidMatch(http =>
            {
                OnlineEnd.MatchNotice = new List<object> { "OPPONENT LEFT", "The other player left before the match began. Nothing was counted." };
                var view = Make();
                http.Answer(new GDict
                {
                    ["ok"] = true, ["t"] = new GDict { ["state"] = "done", ["outcome"] = new GDict { ["win_team"] = 1L, ["prize_each"] = 38L } },
                    ["me"] = new GDict { ["st"] = "won", ["prize"] = 38L },
                });
                Assert.That(Text(view), Does.EndWith("\nPAID MATCH: +38 DIAMONDS WON"));
            });
        }

        [Test]
        public void APaidMatchThePlayerLeftHimselfAsksNothing()
        {
            WithAPaidMatch(http =>
            {
                var view = Make();                                      // (QUIT: no notice)
                Assert.That(view.Dialogs.Modal, Is.Null);
                OnlineEnd.MatchNotice = new List<object> { "OPPONENT LEFT", "The other player left before the match began. Nothing was counted." };
                Assert.That(Text(Make()), Is.EqualTo("The other player left before the match began. Nothing was counted."), "a later match is not the paid one");
                Assert.That(http.Sent, Is.Empty);
            });
        }

        [Test]
        public void ANoticeThatIsNotATitleAndALineIsEmptiedUnsaid()
        {
            Arena.MatchNotice = new List<object> { "CONNECTION LOST" };
            var view = Make();
            Assert.That(view.Dialogs.Modal, Is.Null, "match_notice.size() == 2 only");
            Assert.That(Arena.MatchNotice, Is.Empty, "emptied all the same");
        }

        [Test]
        public void AMatchThatCouldNotStartGoesFirstAndBothAreEmptied()
        {
            GameScenes.PendingNotice = ("LONE WOLF DUO", ServerApi.CLOSED_TEXT);
            Arena.MatchNotice = new List<object> { "OPPONENT LEFT", "The other player left before the match began. Nothing was counted." };
            var view = Make();
            Assert.That(Title(view), Is.EqualTo("LONE WOLF DUO"));
            Assert.That(GameScenes.PendingNotice, Is.Null);
            Assert.That(Arena.MatchNotice, Is.Empty);
            view.Dialogs.CloseModal();
            Assert.That(Make().Dialogs.Modal, Is.Null, "nothing left for the next lobby");
        }

        [Test]
        public void TheNoticeOpensInTheFirstNameEditorsPlace()
        {
            game.Profile["name_set"] = false;
            Arena.MatchNotice = new List<object> { "OPPONENT LEFT", "The other player left before the match began. Nothing was counted." };
            var view = Make();
            Assert.That(Title(view), Is.EqualTo("OPPONENT LEFT"), "lobby.gd's _edit_name, then on_lobby_ready's notice: the notice");
            view.Dialogs.CloseModal();
            var next = Make();
            Assert.That(Title(next), Is.EqualTo("CHOOSE YOUR NAME"), "the name is asked again in the next lobby");
        }
    }
}
