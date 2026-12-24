using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// GET A NEW CODE on the COINS page's ACCOUNT (CoinsAccount; not in Godot: Tools/ported_from/gap_keep.txt): the line and
    /// its button while no recovery code is kept here, the question first, the new code at once with I SAVED IT, and why not.
    /// What is kept and sent, and when: Tests/Server/NewRecoveryCodeTests. The server's answers come from PathHttp, a stand-in
    /// in the test (LW_SERVER_URL: a local test server's address; nothing leaves the test).
    /// </summary>
    public class RecoveryCodePageTests
    {
        const string ME = "a0000000000000000000000000000001", CODE = "WXYZ-ABCD-EFGH";
        const string TEST_SERVER = "http://127.0.0.1:47841";
        const string NEW = "/v1/recovery/new", SAVED = "/v1/recovery/saved";

        /// <summary>The server's answers by path, in order (none left: no answer). Hold keeps the calls to that path.</summary>
        sealed class PathHttp : IHttp
        {
            public readonly List<string> Sent = new List<string>();
            readonly Dictionary<string, Queue<KeyValuePair<int, GDict>>> answers = new Dictionary<string, Queue<KeyValuePair<int, GDict>>>(StringComparer.Ordinal);
            readonly List<KeyValuePair<string, Action<HttpResp>>> held = new List<KeyValuePair<string, Action<HttpResp>>>();
            public string Hold = "";

            public void Answer(string path, int code, GDict body)
            {
                if (!answers.TryGetValue(path, out Queue<KeyValuePair<int, GDict>> q))
                    answers[path] = q = new Queue<KeyValuePair<int, GDict>>();
                q.Enqueue(new KeyValuePair<int, GDict>(code, body));
            }

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string path = req.Url.Substring(ServerApi.BaseUrl().Length).Split('?')[0];
                Sent.Add(path);
                if (path == Hold)
                    held.Add(new KeyValuePair<string, Action<HttpResp>>(path, done));
                else
                    done(Next(path));
            }

            public void Release()
            {
                Hold = "";
                var list = new List<KeyValuePair<string, Action<HttpResp>>>(held);
                held.Clear();
                foreach (KeyValuePair<string, Action<HttpResp>> h in list)
                    h.Value(Next(h.Key));
            }

            HttpResp Next(string path)
            {
                if (!answers.TryGetValue(path, out Queue<KeyValuePair<int, GDict>> q) || q.Count == 0)
                    return new HttpResp { Result = 2, Code = 0 };
                KeyValuePair<int, GDict> a = q.Dequeue();
                return new HttpResp { Result = 0, Code = a.Key, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a.Value)) };
            }

            public int Times(string path) => Sent.FindAll(p => p == path).Count;
        }

        sealed class KeyedPhone : ICloudLink
        {
            public string MyId => ME;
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

        UiFonts fonts;
        ServerApi api;
        PathHttp http;
        VisualElement host;
        IPopupFrame frame;
        string urlWas;

        [SetUp]
        public void SetUp()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            http = new PathHttp();
            api = new ServerApi(http, new FakeClock(), new FakeFiles(), null, new FakeLog()) { Cloud = new KeyedPhone() };
            api.SetCfg(ServerApi.DefaultCfg());         // (the server said its settings: every part on)
            Services.Register(api);
            host = new VisualElement();
            frame = CoinsFrame.For(host);
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            CoinsFrame.LobbyFrame = null;
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
            Services.Reset();
            fonts.Dispose();
        }

        T Find<T>(string name) where T : VisualElement => host.Q<T>(name);

        string Text(string name) => Find<Label>(name)?.text;

        static string Caption(UiButton b) => UiKit.Child(b, "Caption") is Label cap ? cap.text : b.text;

        static GDict Ok(string key, object value) => new GDict { ["ok"] = true, [key] = value };

        static GDict No(string err) => new GDict { ["ok"] = false, ["err"] = err };

        void Hello()
        {
            http.Answer("/v1/hello", 200, new GDict { ["ok"] = true, ["coins"] = 200L, ["fresh"] = false, ["recovery"] = "" });
            api.Hello();
            Assert.That(api.HelloOk, Is.True);
        }

        /// The question open over the page.
        void Question()
        {
            Hello();
            CoinsPage.Open(host);
            Find<UiButton>("CoinsNewCode").EmitPressed();
            Assert.That(Find<UiButton>("NewCodeGo"), Is.Not.Null);
        }

        [Test]
        public void WhileNoCodeIsKeptAccountOffersANewOne()
        {
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsNewCodeRow"), Is.Null, "the server does not know this account yet");
            Hello();
            Assert.That(Text("CoinsNewCodeLine"), Is.EqualTo("Recovery code lost, or never written down? Get a new one here."));
            Assert.That(Find<Label>("CoinsNewCodeLine").style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal));
            Assert.That(Caption(Find<UiButton>("CoinsNewCode")), Is.EqualTo("GET A NEW CODE"));
            Assert.That(Find<VisualElement>("CoinsRecovery"), Is.Null);
            api.KeepRecovery("ABCD-EFGH-JKMN", ME);
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsNewCodeRow"), Is.Null, "a code is kept: that one");
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo("ABCD-EFGH-JKMN"));
            Assert.That(Text("CoinsRecoveryWhy"), Is.EqualTo(CoinsTexts.RECOVERY_WHY), "the first code's own words");
            api.Process(0.0);
            Assert.That(http.Times(SAVED), Is.EqualTo(0), "and no word about it");
        }

        [Test]
        public void ItAsksFirstAndCancelChangesNothing()
        {
            Question();
            Assert.That(Text("NewCodeText"), Is.EqualTo("You get a new recovery code for your coins and diamonds: write it down. The code you had before stops working then."));
            Find<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(http.Times(NEW), Is.EqualTo(0));
            Assert.That(Find<UiButton>("CoinsNewCode"), Is.Not.Null);
        }

        [Test]
        public void TheNewCodeShowsAtOnceWithISavedIt()
        {
            Question();
            http.Hold = NEW;
            Find<UiButton>("NewCodeGo").EmitPressed();
            Assert.That(Text("NewCodeNote"), Is.EqualTo("ASKING THE SERVER..."));
            Assert.That(Find<UiButton>("NewCodeGo").Disabled, Is.True);
            Assert.That(Find<UiButton>("ConfirmCancel").Disabled, Is.True);
            UiButton x = Find<VisualElement>("Frame").Q<UiButton>("Close");
            Assert.That(x.Disabled, Is.True);
            VisualElement modal = frame.Modal;
            Assert.That(CoinsPage.Back(), Is.True);
            Assert.That(frame.Modal, Is.SameAs(modal), "back does nothing meanwhile");
            Find<UiButton>("NewCodeGo").EmitPressed();
            Assert.That(http.Times(NEW), Is.EqualTo(1), "asked once");
            http.Answer(NEW, 200, Ok("recovery", CODE));
            http.Release();
            Assert.That(Find<VisualElement>("NewCodeGo"), Is.Null);
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo(CODE));
            Assert.That(Text("CoinsRecoveryWhy"), Is.EqualTo(NewRecoveryCode.WHY));
            Assert.That(Text("CoinsRecoveryWhy"), Does.Contain("The code you had before stops working.").And.Not.Contain("never sent"));
            Assert.That(http.Times(SAVED), Is.EqualTo(0));
            http.Answer(SAVED, 200, Ok("saved", true));
            api.Process(0.0);
            Assert.That(http.Times(SAVED), Is.EqualTo(1), "it is on the screen: its word goes");
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo(CODE), "and it stays there");

            // back: the page has it too, until I SAVED IT
            CoinsPage.Back();
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo(CODE));
            Assert.That(Text("CoinsRecoveryWhy"), Is.EqualTo(NewRecoveryCode.WHY));
            api.Process(0.0);
            Assert.That(http.Times(SAVED), Is.EqualTo(1), "once");
            Find<UiButton>("CoinsSaved").EmitPressed();
            Assert.That(Caption(Find<UiButton>("ConfirmOk")), Is.EqualTo("I SAVED IT"));
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Find<VisualElement>("CoinsRecovery"), Is.Null);
            Assert.That(api.KeptRecovery(ME), Is.EqualTo(""));
            Assert.That(Find<UiButton>("CoinsNewCode"), Is.Not.Null, "another one, should he lose it");
        }

        [Test]
        public void WhyNotIsSaidInThePopupWhichIsUsableAgain()
        {
            Question();
            Find<UiButton>("NewCodeGo").EmitPressed();
            Assert.That(Text("NewCodeNote"), Is.EqualTo("SERVER NOT REACHABLE" + NewRecoveryCode.ASKED_TEXT));
            Assert.That(Find<UiButton>("NewCodeGo").Disabled, Is.False);
            Assert.That(Find<UiButton>("ConfirmCancel").Disabled, Is.False);
            Find<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(Text("CoinsNewCodeLine"), Is.EqualTo(NewRecoveryCode.LINE_ASKED), "the page says what it means for the code on paper");
            Find<UiButton>("CoinsNewCode").EmitPressed();
            http.Answer(NEW, 429, No("slow"));
            Find<UiButton>("NewCodeGo").EmitPressed();
            Assert.That(Text("NewCodeNote"), Does.StartWith("TOO MANY REQUESTS, TRY LATER"));
            http.Answer(NEW, 200, Ok("recovery", CODE));
            Find<UiButton>("NewCodeGo").EmitPressed();
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo(CODE));
        }

        [Test]
        public void AServerWithoutTheCallShowsTryAgainLaterAndNoButton()
        {
            Question();
            http.Answer(NEW, 404, No("route"));
            Find<UiButton>("NewCodeGo").EmitPressed();
            Assert.That(Text("NewCodeNote"), Is.EqualTo("NEW RECOVERY CODES ARE NOT READY YET: TRY AGAIN LATER"));
            CoinsPage.Back();
            Assert.That(Text("CoinsNewCodeLine"), Is.EqualTo("NEW RECOVERY CODES ARE NOT READY YET: TRY AGAIN LATER"));
            Assert.That(Find<UiButton>("CoinsNewCode"), Is.Null, "not shown again in this run");
        }

        /// The server's word comes while the new code's popup is open, or once the player went back to the page.
        [Test]
        public void ACodeThatIsNotTheNewestGoesFromTheScreenAndThePageSaysWhy([Values(false, true)] bool backOnThePage)
        {
            Question();
            http.Answer(NEW, 200, Ok("recovery", CODE));
            Find<UiButton>("NewCodeGo").EmitPressed();
            if (backOnThePage)
                CoinsPage.Back();
            Assert.That(Find<VisualElement>("CoinsPage") != null, Is.EqualTo(backOnThePage));
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo(CODE));
            http.Answer(SAVED, 404, No("code"));
            api.Process(0.0);
            Assert.That(Find<VisualElement>("CoinsRecoveryCode"), Is.Null);
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(Text("CoinsNewCodeLine"), Is.EqualTo("The last code shown here is not the newest any more: get a new one here."));
            Assert.That(Find<UiButton>("CoinsNewCode"), Is.Not.Null);
        }

        static readonly string[] SCREENS = { "1280x720", "1280x960", "1760x720" };

        /// Every state of it over the lobby on a 16:9, a 4:3 and a 22:9 screen: each text is whole and stands on no other one.
        [Test]
        public void EachOfItsPagesIsReadable([ValueSource(nameof(SCREENS))] string screen)
        {
            string[] size = screen.Split('x');
            int w = int.Parse(size[0], CultureInfo.InvariantCulture), h = int.Parse(size[1], CultureInfo.InvariantCulture);
            using var services = new SmalluiServices();
            LobbyHooks.ResetForTests();
            try
            {
                Services.Register<ISceneFlow>(new FakeSceneFlow());
                Services.Register(api);
                using var window = new GodotWindow(services.Fonts, w, h);
                var lobby = new Lobby();
                lobby.Ready(new Vector2(w, h));
                window.Show(lobby);
                IPopupFrame popups = lobby.Dialogs;
                VisualElement Read(params string[] texts)
                {
                    VisualElement root = popups.Modal;
                    EveryPage.Settle(root);
                    var read = new PageTexts(root);
                    foreach (string text in texts)
                        Assert.That(read.Find(text), Is.Not.Null, screen + ": \"" + text + "\" is there once");
                    Assert.That(read.Faults(), Is.Empty, screen + ": " + texts[0]);
                    return root;
                }
                void Tap(string name) => popups.Modal.Q<UiButton>(name).EmitPressed();
                // (no keyboard comes up for it: it stands where the other popups do)
                void InTheMiddle(VisualElement popup) => Assert.That(popup.Q("Frame").worldBound.center.y,
                    Is.EqualTo(popup.worldBound.center.y).Within(1f), screen + ": in the middle of the screen");

                Hello();
                CoinsPage.Open(popups);
                VisualElement page = Read(NewRecoveryCode.LINE, "GET A NEW CODE");
                Rect row = page.Q("CoinsNewCodeRow").worldBound, button = page.Q("CoinsNewCode").worldBound;
                Assert.That(button.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), "high enough for a finger");
                Assert.That(button.xMax, Is.EqualTo(row.xMax).Within(1f), "at the right, as RESTORE COINS under it");
                Assert.That(button.xMax, Is.EqualTo(page.Q("CoinsRestore").worldBound.xMax).Within(1f));

                Tap("CoinsNewCode");
                InTheMiddle(Read(NewRecoveryCode.TITLE, NewRecoveryCode.TEXT, NewRecoveryCode.GO));
                http.Answer(NEW, 429, No("slow"));
                Tap("NewCodeGo");
                Tap("NewCodeGo");                                          // (no answer)
                Read("SERVER NOT REACHABLE" + NewRecoveryCode.ASKED_TEXT);
                Tap("ConfirmCancel");
                Read(NewRecoveryCode.LINE_ASKED);

                Tap("CoinsNewCode");
                http.Answer(NEW, 200, Ok("recovery", CODE));
                Tap("NewCodeGo");
                InTheMiddle(Read(NewRecoveryCode.SHOWN_TITLE, CODE, NewRecoveryCode.WHY, "I SAVED IT"));
                popups.Back();
                Read("RECOVERY CODE", CODE, NewRecoveryCode.WHY);
                http.Answer(SAVED, 404, No("code"));
                api.Process(0.0);
                CoinsPage.Open(popups);                                    // (the page's own next frame: a test's panel runs no scheduler)
                Read(NewRecoveryCode.LINE_OLD);

                Tap("CoinsNewCode");
                http.Answer(NEW, 404, No("route"));
                Tap("NewCodeGo");
                Read(NewRecoveryCode.LINE_OFF);
                popups.Back();
                Read(NewRecoveryCode.LINE_OFF);
                lobby.Dialogs.CloseModal();
            }
            finally
            {
                LobbyHooks.ResetForTests();
            }
        }
    }
}
