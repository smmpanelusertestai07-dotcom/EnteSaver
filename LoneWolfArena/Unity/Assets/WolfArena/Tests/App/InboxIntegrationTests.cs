using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Net;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: INBOX and SUPPORT (new in Unity: OWNER CHANGE 23 Dec) as the app has them: the Lobby scene with the app's own
    /// hooks (IntegrationHooks) and the game's ServerApi, over a server whose answers are written here, each one a frame after
    /// its call. The lobby's own poll brings the envelope and its count; a tap opens the page; what was shown is said to be read
    /// and the count goes down; a long talk opens at its newest message, and SUPPORT's first page stands where he left it; the
    /// row in SETTINGS > ACCOUNT opens the same page, and a question goes out from it.
    /// The last test is the page on THE SERVER'S OWN CODE and its real admin panel (Goldens/Support/local_support.mjs), started
    /// beside the run and ignored when it does not listen on the port of the run's own LW_SERVER_URL:
    ///   node Goldens/Support/local_support.mjs 47898
    ///   LW_SERVER_URL=http://127.0.0.1:47898 uwrun test &lt;worktree&gt; playmode WolfArena.App.Tests.InboxIntegrationTests
    /// The page's parts one by one: Tests/UI/InboxPageTests (EditMode); the calls alone against the server's own code:
    /// Tests/Server/SupportLocalTests.
    /// </summary>
    public class InboxIntegrationTests
    {
        const long NOW = 1766500000000L, HOUR = 3600000L;

        /// The game's server, as far as these tests ask it.
        sealed class Desk : IHttp
        {
            public readonly List<string> Asked = new List<string>();        // "GET /v1/lobby", in their order
            public readonly Dictionary<string, GDict> Sent = new Dictionary<string, GDict>(StringComparer.Ordinal);     // a call's last body
            readonly List<(Action<HttpResp> done, string body)> due = new List<(Action<HttpResp>, string)>();
            public long NotesUnread = 2, AnswersUnread = 1;
            public readonly List<object> Tickets = new List<object>();

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string call = req.Method + " " + new Uri(req.Url).AbsolutePath;
                Asked.Add(call);
                if (req.Method == "POST")
                    Sent[call] = GodotJson.ParseString(req.Body) as GDict;
                GDict says = Says(call);
                says["ok"] = true;
                says["now"] = NOW;
                due.Add((done, GodotJson.Stringify(says)));
            }

            GDict Says(string call)
            {
                switch (call)
                {
                    case "GET /v1/lobby":
                        return new GDict { ["coins"] = 0L, ["inbox"] = Unread(NotesUnread), ["support"] = Unread(AnswersUnread) };
                    case "GET /v1/notes":
                        return new GDict
                        {
                            ["notes"] = new List<object> { Note("n7", "Coins added", "Your 100 coins are here."), Note("c3", "Back online", "Online play is back.") },
                            ["unread"] = NotesUnread, ["n"] = 7L, ["c"] = NOW - HOUR, ["keep_days"] = 30L,
                        };
                    case "POST /v1/notes/read":
                        NotesUnread = 0;
                        return Unread(0);
                    case "GET /v1/support":
                        return new GDict { ["open_max"] = 2L, ["left_today"] = 5L, ["keep_days"] = 90L, ["tickets"] = Tickets };
                    case "POST /v1/support/read":
                        AnswersUnread = 0;
                        foreach (object t in Tickets)
                            ((GDict)t)["unread"] = false;
                        return Unread(0);
                    case "POST /v1/support/send":
                        Tickets.Insert(0, Ticket(30, "bug", "open", false, Said("me", 0, GV.Str(Sent[call]["words"]))));
                        return new GDict { ["id"] = 30L, ["left_today"] = 4L };
                    default:
                        return new GDict();
                }
            }

            static GDict Unread(long n) => new GDict { ["unread"] = n };

            static GDict Note(string id, string title, string body) =>
                new GDict { ["id"] = id, ["title"] = title, ["body"] = body, ["go"] = "", ["at"] = NOW - HOUR, ["read"] = false };

            public static GDict Said(string who, long before, string words) => new GDict { ["who"] = who, ["at"] = NOW - before, ["words"] = words };

            public static GDict Ticket(long id, string topic, string state, bool unread, params object[] msgs) => new GDict
            {
                ["id"] = id, ["topic"] = topic, ["ref"] = "", ["state"] = state, ["at"] = NOW - 5 * HOUR, ["upd"] = NOW - id * 60000L, ["unread"] = unread,
                ["msgs"] = msgs.ToList(),
            };

            public void Process()
            {
                var now = due.ToArray();
                due.Clear();
                foreach (var (done, body) in now)
                    done(new HttpResp { Result = 0, Code = 200, Headers = new string[0], Body = Encoding.UTF8.GetBytes(body) });
            }
        }

        /// The lobby is on screen (the poll runs then).
        sealed class LobbyFlow : ISceneFlow
        {
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneManager.GetActiveScene().name;
        }

        Desk desk;
        UnityHttp http;                     // (the last test's)
        ServerApi api;
        Lobby view;
        Func<Transform, ICharacterModel> heroWas;

        static void Reset()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            Game.World.GraphicsLevels.Scale3D = 1f;
            InboxHooks.ResetForTests();
        }

        [SetUp]
        public void TheAppsHooksOverTheDesk()
        {
            heroWas = LobbyStage.NewHero;
            Reset();
            LobbyStage.NewHero = null;
            UiServices.Register();
            var game = new GameState(new NetarenaHooksTests.MemoryStore(), new Clock(), null, new Log());
            game.LoadAll();
            game.Profile["name"] = "TESTER";
            game.Profile["name_set"] = true;        // (no question for a name over the lobby)
            Services.Register(game);
            Services.Register<ISceneFlow>(new LobbyFlow());
            IntegrationHooks.InstallPopups();
            desk = new Desk();
            http = null;
            TheServer(desk);
        }

        void TheServer(IHttp to)
        {
            api = new ServerApi(to, new Clock(), new NetarenaHooksTests.MemoryStore(), null, new Log()) { Cloud = new E2eKey() };
            Services.Register(api);
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            var lobby = SceneManager.GetSceneByName(SceneNames.Lobby);
            if (lobby.IsValid() && lobby.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("InboxIntegrationTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(lobby);
            }
            http?.AbortAll();
            Reset();
            LobbyStage.NewHero = heroWas;
        }

        // the game's frames until `done`: the calls' answers, and the ServerApi's own work (its waits go by faster here)
        IEnumerator Until(Func<bool> done, string what)
        {
            float until = Time.realtimeSinceStartup + 20f;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what + "; asked: " + string.Join(", ", desk.Asked));
                yield return null;
                desk.Process();
                http?.Process(Time.unscaledDeltaTime);
                api.Process(0.25);
            }
        }

        IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
                yield return null;
        }

        IEnumerator TheLobby()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
            yield return Until(() => Object.FindAnyObjectByType<LobbyEntry>()?.View != null, "LobbyEntry builds the lobby");
            view = Object.FindAnyObjectByType<LobbyEntry>().View;
        }

        string Count()
        {
            var badge = view.Letters.Q<Label>("UnreadBadge");
            return UiLayout.IsVisible(badge) ? badge.text : "";
        }

        T Shown<T>(string name) where T : VisualElement => view.Dialogs.Modal?.Q<T>(name);

        [UnityTest]
        public IEnumerator TheLobbysPollBringsTheEnvelopeAndAllOfItIsRead()
        {
            var talk = new List<object>();
            for (int i = 0; i < 20; i++)
                talk.Add(Desk.Said(i % 2 == 0 ? "me" : "team", (20 - i) * 60000L, "Message " + i + " of a long talk\nwith two lines."));
            desk.Tickets.Add(Desk.Ticket(12, "bug", "answered", true, talk.ToArray()));
            for (int i = 13; i < 21; i++)
                desk.Tickets.Add(Desk.Ticket(i, "idea", "open", false, Desk.Said("me", HOUR, "A map in the hills, please.")));

            yield return TheLobby();
            yield return Until(() => view.Letters.Shown, "the lobby's own poll says that both parts are on");
            Assert.That(UiLayout.IsVisible(view.Letters), Is.True);
            Assert.That(Count(), Is.EqualTo("3"), "two messages and an answer");
            Assert.That(InboxPage.Of(view), Is.Null);

            view.Letters.Tile.EmitPressed();
            InboxPage page = InboxPage.Of(view);
            Assert.That(page, Is.Not.Null, "the app's hook opens the page");
            Assert.That(page.Tab, Is.EqualTo(InboxPage.INBOX));
            yield return Until(() => desk.Asked.Contains("POST /v1/notes/read"), "what was shown is read");
            Assert.That(Shown<Label>("InboxTitle").text, Is.EqualTo("Coins added"));
            Assert.That((GV.Int(desk.Sent["POST /v1/notes/read"]["n"]), GV.Int(desk.Sent["POST /v1/notes/read"]["c"])), Is.EqualTo((7L, NOW - HOUR)));
            yield return Until(() => Count() == "1", "the count of the envelope goes down");

            Shown<UiButton>("SupportTab").EmitPressed();
            yield return Until(() => Shown<UiButton>("SupportRow_12") != null, "MY QUESTIONS");
            Shown<UiButton>("SupportAll").EmitPressed();
            yield return Frames(4);
            var home = Shown<UiScroll>("SupportRowsScroll");
            home.ScrollVertical = 40f;
            yield return Frames(2);
            float at = home.ScrollVertical;
            Assert.That(at, Is.GreaterThan(0f), "all nine of his questions are longer than the screen");

            Shown<UiButton>("SupportRow_12").EmitPressed();
            yield return Until(() => Count() == "", "the answer is read");
            Assert.That(GV.Int(desk.Sent["POST /v1/support/read"]["id"]), Is.EqualTo(12L));
            Assert.That(GV.Int(desk.Sent["POST /v1/support/read"]["at"]), Is.EqualTo(NOW - 60000L), "up to the newest answer shown");
            yield return Frames(6);
            Rect list = Shown<UiScroll>("SupportTalkRowsScroll").worldBound;
            Assert.That(Shown<VisualElement>("SupportMsg_0").worldBound.yMax, Is.LessThan(list.yMin), "the talk is longer than its place");
            Assert.That(Shown<VisualElement>("SupportMsg_19").worldBound.yMax, Is.LessThanOrEqualTo(list.yMax + 1f), "it stands at its newest message");

            view.GoBack();
            Assert.That(page.At, Is.EqualTo(""), "back: SUPPORT's first page");
            yield return Frames(6);
            Assert.That(Shown<UiScroll>("SupportRowsScroll").ScrollVertical, Is.EqualTo(at).Within(1f), "where he left it");
            view.GoBack();
            Assert.That(view.ModalOpen(), Is.False, "back again: the lobby");
        }

        [UnityTest]
        public IEnumerator SettingsHasSupportToo_AQuestionGoesOutFromThere()
        {
            yield return TheLobby();
            view.OpenSettings();
            var panel = view.Q<SettingsPanel>();
            panel.ShowTab(5);
            panel.Q<UiButton>("SupportOpen").EmitPressed();
            InboxPage page = InboxPage.Of(view);
            Assert.That(page.Tab, Is.EqualTo(InboxPage.SUPPORT));
            yield return Until(() => Shown<UiButton>("SupportTopic_bug") != null, "HOW CAN WE HELP?");
            Shown<UiButton>("SupportTopic_bug").EmitPressed();
            page.Write.Words.Text = "The game stops\n\u092C\u0939\u0941\u0924 \U0001F64F";
            page.Write.Words.EmitTextChanged();
            Assert.That(page.Write.Send.Disabled, Is.False);
            page.Write.Send.EmitPressed();
            yield return Until(() => page.At == "#30", "it is sent, and stands as a talk");
            GDict sent = desk.Sent["POST /v1/support/send"];
            Assert.That((GV.Str(sent["topic"]), GV.Str(sent["words"]), GV.Int(sent["ver"])),
                Is.EqualTo(("bug", "The game stops\n\u092C\u0939\u0941\u0924 \U0001F64F", api.InstalledCode)));
            Assert.That(Shown<Label>("SupportLine").text, Is.EqualTo(SupportRules.SENT_TEXT));
            view.GoBack();
            view.GoBack();
            Assert.That(InboxPage.Of(view), Is.Null, "back: SUPPORT's first page, then the page closes");
            Assert.That(view.Q<SettingsPanel>(), Is.SameAs(panel), "and he is in the settings again");
        }

        // one of local_support.mjs' own calls (what the team does in its panel)
        IEnumerator Team(string call, GDict body)
        {
            E2e.Call c = E2e.Ask(http, "POST", "/local/" + call, GodotJson.Stringify(body));
            yield return Until(() => c.Done, "/local/" + call);
            Assert.That(c.Resp.Code, Is.EqualTo(200), "/local/" + call + ": " + c.Text);
        }

        [UnityTest]
        public IEnumerator OnTheServersOwnCodeAQuestionIsAskedAnsweredAndRead()
        {
            string how = ": start node Goldens/Support/local_support.mjs <port> beside the run and give the run LW_SERVER_URL=http://127.0.0.1:<port>";
            if (!E2e.Listening(LocalMatchStack.Port))
                Assert.Ignore("nothing listens on " + E2e.Api + how);
            http = new UnityHttp();
            E2e.Call there = E2e.Ask(http, "POST", "/local/support", "{}");
            yield return Until(() => there.Done, "an answer of " + E2e.Api);
            if (there.Resp.Code != 200)
                Assert.Ignore("another local server listens on " + E2e.Api + how);
            Assert.That(ServerConfig.IsTestServer(ServerApi.BaseUrl()), Is.True, "the run's own LW_SERVER_URL");
            TheServer(http);

            yield return TheLobby();
            yield return Until(() => view.Letters.Shown, "both parts are switched on: the envelope");
            Assert.That(Count(), Is.EqualTo(""), "nothing to read yet");
            yield return Team("cast", new GDict { ["title"] = "Back online", ["body"] = "Online play is back." });
            yield return Until(() => Count() == "1", "a message to everybody");
            view.Letters.Tile.EmitPressed();
            InboxPage page = InboxPage.Of(view);
            yield return Until(() => Shown<Label>("InboxTitle")?.text == "Back online", "it is on the page");
            yield return Until(() => Count() == "", "and read");

            string words = "\u092E\u0947\u0930\u093E \u0917\u0947\u092E \U0001F64F stops in the first round.\n\nPlease help.";
            Shown<UiButton>("SupportTab").EmitPressed();
            yield return Until(() => Shown<UiButton>("SupportTopic_bug") != null, "HOW CAN WE HELP?");
            Shown<UiButton>("SupportTopic_bug").EmitPressed();
            page.Write.Words.Text = words;
            page.Write.Words.EmitTextChanged();
            page.Write.Send.EmitPressed();
            yield return Until(() => page.At.StartsWith("#", StringComparison.Ordinal), "the server took it");
            Assert.That(Shown<Label>("SupportLine").text, Is.EqualTo(SupportRules.SENT_TEXT));
            long id = long.Parse(page.At.Substring(1), System.Globalization.CultureInfo.InvariantCulture);
            view.GoBack();
            view.GoBack();
            Assert.That(view.ModalOpen(), Is.False);

            yield return Team("answer", new GDict { ["id"] = id, ["text"] = "We repaired it.\nGet the new version." });
            yield return Until(() => Count() == "1", "the answer: the envelope's red count");
            view.Letters.Tile.EmitPressed();
            page = InboxPage.Of(view);
            Assert.That(page.Tab, Is.EqualTo(InboxPage.SUPPORT), "the page opens where something is new");
            string row = "SupportRow_" + GStr.Format("%d", id);
            yield return Until(() => Shown<UiButton>(row)?.Q("SupportNew") != null, "MY QUESTIONS: the answer is NEW");
            Shown<UiButton>(row).EmitPressed();
            Assert.That(view.Dialogs.Modal.Query<Label>("SupportMsgWords").ToList().Select(l => l.text), Is.EqualTo(new[] { words, "We repaired it.\nGet the new version." }));
            yield return Until(() => Count() == "", "it is read");
        }
    }
}
