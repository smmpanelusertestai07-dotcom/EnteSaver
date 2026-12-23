// social lane, tests only: Assets/WolfArena/Tests/UI/LoginRestoreTests.cs (EditMode, WolfArena.UI.Tests).
// The game put on the same phone again, from PLAY AS GUEST to what a friend sees: one phone's id and two folders, the one
// before the reinstall and the new, empty one. Each install is the real thing: its GameState, its client of the game's
// server (ServerApi), its restore copy (DeviceRestore), its Cloud, which a new install makes only when something asks for it
// (NetHost.CloudService), and the login page, which gets that from its scene (LoginEntry). A friend's phone stands on the
// relay in memory (MemRelay). The game's server is a stand-in that keeps the copies and can let a look-up wait. Nothing
// here talks to a network.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class LoginRestoreTests
    {
        const string TEST_SERVER = "http://127.0.0.1:47831";
        const string PHONE_ID = "a1b2c3d4e5f60718";             // (made up: what Android gives this game on this phone)
        const double FRAME = 0.016;

        /// The scene on the screen, as the scene flow tells it.
        sealed class Scenes : ISceneFlow
        {
            public string Current { get; set; } = SceneNames.Lobby;
            public void GotoLogin() => Current = SceneNames.Login;
            public void GotoLobby() => Current = SceneNames.Lobby;
            public void GotoArena() => Current = SceneNames.Arena;
            public void GotoHudEditor() => Current = SceneNames.HudEditor;
        }

        /// The game's server as far as a first run needs it: every hello is answered, and the encrypted copies are kept by the
        /// look-up id they are filed under. `Waits`: a look-up gets no answer before Answer(). `Away`: the phone has no internet.
        sealed class CopyServer : IHttp
        {
            public readonly Dictionary<string, string> Copies = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly List<string> Asked = new List<string>();
            public bool Waits, Away;
            public int Saves;
            readonly List<Action> waiting = new List<Action>();

            public int LookUpsWaiting => waiting.Count;

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string path = req.Url.Substring(ServerApi.BaseUrl().Length);
                Asked.Add(path);
                GDict body = string.IsNullOrEmpty(req.Body) ? new GDict() : GodotJson.ParseString(req.Body) as GDict ?? new GDict();
                if (Away)
                    done(new HttpResp { Result = 2, Code = 0 });
                else if (Waits && path == DeviceRestore.FIND_PATH)
                    waiting.Add(() => done(To(path, body)));
                else
                    done(To(path, body));
            }

            /// The look-ups that wait are answered now, and the later ones at once.
            public void Answer()
            {
                Waits = false;
                foreach (Action a in waiting.ToArray())
                    a();
                waiting.Clear();
            }

            HttpResp To(string path, GDict body)
            {
                string dev = GV.Str(body.Get("dev", ""));
                if (path == DeviceRestore.SAVE_PATH)
                {
                    Copies[dev] = GV.Str(body.Get("blob", ""));
                    Saves++;
                    return Reply(200, new GDict { ["ok"] = true });
                }
                if (path == DeviceRestore.FIND_PATH)
                    return Copies.TryGetValue(dev, out string blob) ? Reply(200, new GDict { ["ok"] = true, ["blob"] = blob })
                        : Reply(404, new GDict { ["ok"] = false, ["err"] = "none" });
                return Reply(200, new GDict { ["ok"] = true, ["coins"] = 0L, ["win_coins"] = 0L, ["fresh"] = false });
            }

            static HttpResp Reply(int code, GDict body) =>
                new HttpResp { Result = 0, Code = code, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(body)) };
        }

        /// One install of the game on the phone.
        sealed class Install
        {
            public readonly MemRelay.Phone P;
            public readonly ServerApi Api;
            public readonly DeviceRestore Restore;
            public GDict Profile => P.Game.Profile;

            internal Install(MemRelay.Phone p, IHttp server, IClock clock)
            {
                P = p;
                Api = new ServerApi(server, clock, p.Files, p.Game, p.Log);
                Restore = new DeviceRestore(Api, p.Game, p.Files, clock, p.Log, null, PHONE_ID) { Rounds = 1000 };
            }
        }

        MemRelay relay;
        MemRelay.Phone friend;
        CopyServer server;
        Scenes scenes;
        UiFonts fonts;
        Login page;
        Install install;                                        // the one that runs
        string urlWas;

        [SetUp]
        public void AFriendIsOnline()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            Services.Reset();
            ChallengePhones.Fresh();
            relay = new MemRelay();
            friend = relay.Add("friend", 2, "PACKMATE");
            relay.Online();
            friend.C.StartDirectory();
            server = new CopyServer();
            scenes = new Scenes();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ISceneFlow>(scenes);
            Services.Register<IClock>(relay.Clock);
            GameMarks.ResetForTests();
            page = null;
            install = null;
        }

        [TearDown]
        public void LetGo()
        {
            GameMarks.ResetForTests();
            ChallengePhones.Forget();
            Services.Reset();
            fonts.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        // ------------------------------------------------------------------ the phone

        /// Frames until `done`. The key and the copy's keys are made on worker threads: a frame waits a moment for them.
        void Until(Func<bool> done, string what)
        {
            var real = Stopwatch.StartNew();
            while (!done())
            {
                Assert.That(real.Elapsed.TotalSeconds, Is.LessThan(60.0), what);
                Frame();
                Thread.Sleep(1);
            }
        }

        void Frame()
        {
            relay.Frame(FRAME);
            install.Api.Process(FRAME);
            page?.Process(FRAME);
        }

        void Run(double seconds)
        {
            for (double t = 0.0; t < seconds; t += FRAME)
                Frame();
        }

        /// In the lobby: the phone's link opens, its hello is answered, and its copy is saved.
        void InTheLobby()
        {
            int saves = server.Saves;
            install.P.C.StartLobby();
            install.P.Ws.State = WsState.Open;
            install.Api.Hello();
            Until(() => install.P.C.Status == "online" && server.Saves > saves, "online, and the copy is on the server");
            Run(1.0);
        }

        /// The phone before the reinstall: a player who has played, his copy on the server and his card on the relay; then
        /// the game is taken off the phone.
        string PlayedAndTakenOffThePhone()
        {
            install = new Install(relay.Add("before", 1, "OLD WOLF"), server, relay.Clock);
            install.P.C.Restore = install.Restore;
            install.Api.Cloud = install.P.C;
            install.Profile.Merge(new GDict
            {
                ["name_set"] = true, ["guest_ok"] = true, ["bundle"] = "shadow", ["avatar"] = "howler", ["banner"] = "hive",
                ["xp"] = 4200L, ["matches"] = 21L, ["wins"] = 9L, ["kills"] = 57L,
            }, true);
            Assert.That(install.P.Game.AvatarIds(), Does.Contain("howler"));
            Assert.That(GameState.BANNERS, Does.Contain("hive"));
            Services.Register(install.P.Game);
            InTheLobby();
            string id = install.P.Id;
            Assert.That(Seen(id), Is.EqualTo("OLD WOLF"), "the friend sees him");
            relay.Cut(install.P);
            relay.Phones.Remove(install.P);
            return id;
        }

        /// The new install on the same phone, at the login: nothing has made its Cloud yet, and the page is given the way to it.
        void PutOnAgain()
        {
            install = new Install(relay.Add("after", MemRelay.NO_KEY, null), server, relay.Clock);
            Install now = install;
            now.P.Stopped = true;                               // (no Cloud: nothing of it runs)
            Services.Register(now.P.Game);
            Services.Register<IRestoreLink>(now.Restore);
            scenes.Current = SceneNames.Login;
            page = new Login
            {
                CloudService = () =>
                {
                    now.P.C.Restore = now.Restore;              // (NetHost.CloudService: made on first use)
                    now.Api.Cloud = now.P.C;
                    Services.Register(now.P.C);
                    now.P.Stopped = false;
                    return now.P.C;
                },
            };
            page.Ready(new Vector2(1280f, 720f));
        }

        void Press(string button)
        {
            var b = page.Q<UiButton>(button);
            Assert.That(b, Is.Not.Null, button);
            b.EmitPressed();
        }

        string PlayerId => page.ProfileBox.Q<Label>("PlayerId").text;

        /// The name on the card the friend's phone has of player `id` ("" none).
        string Seen(string id) => friend.C.Directory.Get(id) is GDict card ? GV.Str(card["name"]) : "";

        /// What the server's copy of this phone holds.
        GDict Copy()
        {
            Assert.That(server.Copies.Count, Is.EqualTo(1), "one copy for this phone");
            RestoreKeys keys = DeviceRestore.Derive(PHONE_ID, 1000);
            return (GDict)DeviceRestore.OpenBlob(server.Copies[keys.Dev], keys)["fields"];
        }

        void AssertTheOldPlayer(GDict p, string when)
        {
            Assert.That((p["name"], p["bundle"], p["avatar"], p["banner"]), Is.EqualTo(((object)"OLD WOLF", (object)"shadow", (object)"howler", (object)"hive")),
                when + ": his name, clothes, picture and name card");
            Assert.That((p["xp"], p["matches"], p["wins"], p["kills"]), Is.EqualTo(((object)4200L, (object)21L, (object)9L, (object)57L)), when + ": his progress");
        }

        void AssertTheCopyAndTheFriendHaveTheOldPlayer(string oldId)
        {
            InTheLobby();
            GDict copy = Copy();
            Assert.That(copy["id"], Is.EqualTo(install.P.Id), "the copy is the new account's");
            Assert.That((copy["name"], copy["outfit"], copy["avatar"], copy["banner"], copy["xp"]),
                Is.EqualTo(((object)"OLD WOLF", (object)"shadow", (object)"howler", (object)"hive", (object)4200L)), "and still holds the player");
            Assert.That(install.P.Id, Is.Not.EqualTo(oldId), "a new player ID");
            Until(() => Seen(install.P.Id) != "", "the friend sees the new account");
            Assert.That(Seen(install.P.Id), Is.EqualTo("OLD WOLF"), "under the name he knows");
        }

        // ------------------------------------------------------------------ the tests

        [Test]
        public void ANewPlayerHasHisIdBeforeHeIsReady()
        {
            PutOnAgain();
            Press("GuestButton");
            Assert.That(PlayerId, Does.StartWith("CREATING"));
            Until(() => !PlayerId.StartsWith("CREATING", StringComparison.Ordinal), "the player ID is on the name page");
            Assert.That(PlayerId, Is.EqualTo(Cloud.FriendCode(install.P.Id)));
            Assert.That(page.Step, Is.EqualTo("profile"), "nothing to welcome him back to: he chooses his name");
        }

        [Test]
        public void WithoutInternetANewPlayerHasHisIdAndGoesOnWithHisName()
        {
            server.Away = true;
            PutOnAgain();
            Press("GuestButton");
            Until(() => !PlayerId.StartsWith("CREATING", StringComparison.Ordinal), "the player ID is on the name page");
            Assert.That(server.Asked, Does.Contain(DeviceRestore.FIND_PATH), "asked, and no answer");
            Assert.That(PlayerId, Is.EqualTo(Cloud.FriendCode(install.P.Id)));
            page.ProfileBox.Q<UiLineEdit>("NameField").Text = "NEW WOLF";
            Press("ConfirmButton");
            Until(() => scenes.Current == SceneNames.Lobby, "on to the lobby");
            Assert.That((install.Profile["name"], install.Profile["guest_ok"]), Is.EqualTo(((object)"NEW WOLF", (object)true)));
        }

        [Test]
        public void HisNameAndClothesAndProgressAreBackWhileHeIsAtTheNamePage()
        {
            string oldId = PlayedAndTakenOffThePhone();
            PutOnAgain();
            Press("GuestButton");
            Until(() => page.Step == "welcome", "WELCOME BACK");
            Assert.That(page.ProfileBox.Q<Label>("Welcome").text, Is.EqualTo("WELCOME BACK"));
            AssertTheOldPlayer(install.Profile, "at the name page");
            Until(() => scenes.Current == SceneNames.Lobby, "on to the lobby");
            AssertTheCopyAndTheFriendHaveTheOldPlayer(oldId);
        }

        [Test]
        public void AnAnswerThatComesAfterConfirmStillBringsHimBack()
        {
            string oldId = PlayedAndTakenOffThePhone();
            server.Waits = true;
            PutOnAgain();
            Press("GuestButton");
            Until(() => server.LookUpsWaiting == 1, "the server is asked for this phone's copy");
            page.ProfileBox.Q<UiLineEdit>("NameField").Text = "NEW WOLF";
            Press("ConfirmButton");
            Assert.That(install.Profile["name"], Is.EqualTo("NEW WOLF"), "a new name on an empty profile");
            Until(() => scenes.Current == SceneNames.Lobby, "on to the lobby");
            server.Answer();
            Until(() => install.P.Id != "", "the new account");
            AssertTheOldPlayer(install.Profile, "after CONFIRM");
            Assert.That(install.Restore.Notice, Is.True, "the lobby says WELCOME BACK");
            AssertTheCopyAndTheFriendHaveTheOldPlayer(oldId);
        }
    }
}
