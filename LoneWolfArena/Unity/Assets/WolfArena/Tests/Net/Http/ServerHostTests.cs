using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Net.Tests
{
    /// <summary>
    /// The server lane's step of AppRoot.Start (App/RegisterServer.cs: ServerHost.Register with App's Pump): the game's
    /// HTTP (UnityHttp as IHttp, its answers handed over by the frame loop, on the main thread) and Godot's autoload
    /// "Server" (ServerApi as itself and as IServerLink, its Process in the frame loop before UnityHttp's, as Godot
    /// processes the Server node before its HTTPRequest children; the app's focus, pause and quit as server_api.gd
    /// _notification gets them). The frame loop here is a list of steps run as App's Pump runs them. Nothing here
    /// reaches a server: the one request goes to a closed port of this machine. Each test starts from empty services
    /// and leaves them empty.
    /// </summary>
    public class ServerHostTests
    {
        /// <summary>The services Godot's Server finds before it (Guard, Game, the engine's clock, files and log).</summary>
        const string PlatformServices = "IClock, ILog, IFileStore, GameState";

        sealed class Clock : IClock
        {
            readonly Stopwatch watch = Stopwatch.StartNew();
            public long TicksMs => watch.ElapsedMilliseconds;
            public long TicksUs => watch.ElapsedTicks * 1000000L / Stopwatch.Frequency;
            public double UnixTime => UnixMs / 1000.0;
            public long UnixMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        sealed class Lines : ILog
        {
            public readonly List<string> All = new List<string>();
            public void Print(string line) => All.Add(line);
            public void Warn(string line) => All.Add("WARNING: " + line);
            public void Error(string line) => All.Add("ERROR: " + line);
        }

        /// <summary>A user:// that holds nothing (ServerHost only hands it to ServerApi).</summary>
        sealed class NoFiles : IFileStore
        {
            public string Root => "";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => new string[0];
        }

        /// <summary>An HTTP that keeps the requests and never answers.</summary>
        sealed class Held : IHttp
        {
            public readonly List<HttpReq> Sent = new List<HttpReq>();
            public void Send(HttpReq req, Action<HttpResp> done) => Sent.Add(req);
        }

        sealed class LobbyFlow : ISceneFlow
        {
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneNames.Lobby;
        }

        /// <summary>The frame loop: the steps in the order added, as App's Pump keeps them (Add once, Remove).</summary>
        readonly List<Action<double>> steps = new List<Action<double>>();

        void Add(Action<double> step)
        {
            if (step != null && !steps.Contains(step))
                steps.Add(step);
        }

        void Remove(Action<double> step) => steps.Remove(step);

        /// <summary>One frame of the loop (Pump.Update).</summary>
        void Frame(double delta)
        {
            for (int i = 0; i < steps.Count; i++)
                steps[i](delta);
        }

        static void Empty()
        {
            ServerHost.ResetForTests();
            Services.Reset();
        }

        [SetUp]
        public void Begin()
        {
            Empty();
            steps.Clear();
        }

        [TearDown]
        public void End() => Empty();

        /// <summary>
        /// The data lane's GameState as RegisterData leaves it registered. ServerHost only hands it to ServerApi, which
        /// reads it only when a call needs the player's name: an object of the type, made without its constructor
        /// (the contract's still throws until the data lane's is merged).
        /// </summary>
        static GameState SomeGameState() => (GameState)FormatterServices.GetUninitializedObject(typeof(GameState));

        /// <summary>Whether a step of the loop is `method` of `target`.</summary>
        static bool StepIs(Action<double> step, object target, string method) => ReferenceEquals(step.Target, target) && step.Method.Name == method;

        /// <summary>
        /// The game's IHttp is UnityHttp, its Process in the frame loop: a request's done runs in a later frame, on the
        /// main thread. Without the platform's services (RegisterPlatform, RegisterData) no ServerApi is made: one log
        /// line, no IServerLink, UnityHttp's Process the loop's only step.
        /// </summary>
        [UnityTest]
        public IEnumerator TheGameSendsWithUnityHttpThroughTheFrameLoop()
        {
            LogAssert.Expect(LogType.Log, ServerHost.WaitingLine(PlatformServices));
            ServerHost.Register(Add, Remove);
            Assert.That(Services.Get<IHttp>(), Is.InstanceOf<UnityHttp>(), "IHttp");
            var http = (UnityHttp)Services.Get<IHttp>();
            Assert.That(Services.TryGet(out IServerLink _), Is.False, "no ServerApi without the platform's services");
            Assert.That(Services.TryGet(out ServerApi _), Is.False);
            Assert.That(ServerHost.Events, Is.Null, "nothing hears the app for a ServerApi not made");
            Assert.That(steps.Count, Is.EqualTo(1));
            Assert.That(StepIs(steps[0], http, nameof(UnityHttp.Process)), Is.True, "UnityHttp.Process in the frame loop");
            int main = Thread.CurrentThread.ManagedThreadId;
            HttpResp got = null;
            int thread = -1;
            http.Send(new HttpReq { Url = "http://127.0.0.1:" + LocalHttpServer.ClosedPort() + "/v1/status" }, r =>
            {
                got = r;
                thread = Thread.CurrentThread.ManagedThreadId;
            });
            Assert.That(got, Is.Null, "not from inside Send");
            var watch = Stopwatch.StartNew();
            double last = 0.0;
            while (got == null && watch.Elapsed.TotalSeconds < 10.0)
            {
                double now = watch.Elapsed.TotalSeconds;
                Frame(now - last);
                last = now;
                yield return null;
            }
            Assert.That(got, Is.Not.Null, "the frame loop handed the answer over");
            Assert.That(got.Result, Is.EqualTo(UnityHttp.RESULT_CANT_CONNECT), "nothing listens there");
            Assert.That(thread, Is.EqualTo(main), "on the main thread");
        }

        /// <summary>
        /// With the platform's services, ServerApi is the game's Server: registered as itself (the pages) and as
        /// IServerLink (Cloud), made over the registered UnityHttp with those services, its Process in the frame loop
        /// before UnityHttp's (Godot: the Server node, then its HTTPRequest children), and an object of its own that
        /// hears the app (DontDestroyOnLoad while playing). Started again (tests), the new one takes the old one's
        /// place in the loop and on that object.
        /// </summary>
        [Test]
        public void WithThePlatformsServicesServerApiIsTheServerLink()
        {
            var clock = new Clock();
            var log = new Lines();
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            Services.Register<IFileStore>(new NoFiles());
            Services.Register(SomeGameState());
            ServerHost.Register(Add, Remove);
            var http = (UnityHttp)Services.Get<IHttp>();
            Assert.That(Services.TryGet(out ServerApi api), Is.True, "ServerApi made");
            Assert.That(Services.Get<IServerLink>(), Is.SameAs(api), "as IServerLink");
            Assert.That(steps.Count, Is.EqualTo(2));
            Assert.That(StepIs(steps[0], api, nameof(ServerApi.Process)), Is.True, "ServerApi.Process first");
            Assert.That(StepIs(steps[1], http, nameof(UnityHttp.Process)), Is.True, "then UnityHttp.Process");
            ServerAppEvents events = ServerHost.Events;
            Assert.That(events, Is.Not.Null, "the object that hears the app");
            Assert.That(events.Api, Is.SameAs(api));
            Assert.That(events.gameObject.name, Is.EqualTo(ServerHost.HostName));
            Assert.That(log.All, Is.Empty, "nothing logged: " + string.Join(" | ", log.All));

            ServerApi again = ServerHost.Start(new Held(), clock, null, null, log, Add, Remove);
            Assert.That(again, Is.Not.SameAs(api));
            Assert.That(Services.Get<ServerApi>(), Is.SameAs(again));
            Assert.That(Services.Get<IServerLink>(), Is.SameAs(again));
            Assert.That(steps.Count, Is.EqualTo(2), "the old ServerApi left the loop");
            Assert.That(steps.Exists(s => ReferenceEquals(s.Target, api)), Is.False);
            Assert.That(steps.Exists(s => StepIs(s, again, nameof(ServerApi.Process))), Is.True);
            Assert.That(ServerHost.Events, Is.SameAs(events), "one object");
            Assert.That(events.Api, Is.SameAs(again), "it hears for the ServerApi registered now");

            GameObject host = events.gameObject;
            ServerHost.ResetForTests();
            Assert.That(ServerHost.Events, Is.Null);
            Assert.That(host == null, Is.True, "the object is gone");
        }

        /// <summary>
        /// server_api.gd _notification through Unity's messages to that object: APPLICATION_FOCUS_OUT / _PAUSED take
        /// the focus away (the lobby asks the server nothing), _FOCUS_IN / _RESUMED give it back.
        /// </summary>
        [Test]
        public void TheAppsFocusAndPauseReachServerApi()
        {
            ServerApi api = ServerHost.Start(new Held(), new Clock(), null, null, new Lines(), Add, Remove);
            ServerAppEvents events = ServerHost.Events;
            Assert.That(api.Focused, Is.True, "focused from the start (_focused := true)");
            events.OnApplicationFocus(false);
            Assert.That(api.Focused, Is.False, "focus out");
            events.OnApplicationFocus(true);
            Assert.That(api.Focused, Is.True, "focus in");
            events.OnApplicationPause(true);
            Assert.That(api.Focused, Is.False, "paused");
            events.OnApplicationPause(false);
            Assert.That(api.Focused, Is.True, "resumed");
        }

        /// <summary>
        /// _mark_started's get_tree().current_scene.get_instance_id(): ServerApi's CurrentSceneId is the active scene's
        /// handle (a played paid challenge is forgotten once a lobby shows whose scene is another one).
        /// </summary>
        [Test]
        public void ThePaidMatchsLobbyIsTheActiveScene()
        {
            ServerApi api = ServerHost.Start(new Held(), new Clock(), null, null, new Lines(), Add, Remove);
            Assert.That(api.CurrentSceneId, Is.Not.Null, "ServerHost sets it");
            Assert.That(api.CurrentSceneId(), Is.EqualTo((long)(int)SceneManager.GetActiveScene().handle), "the active scene's handle");
        }

        // ------------------------------------------------------------------ DeviceRestore (STEP 3c)

        /// <summary>A phone's id as Android gives it to this game (restore_unit.gd's ID: 16 hex digits that look random).</summary>
        const string PhoneId = "3f9a6c1e2b7d4058";

        /// <summary>A test server of this machine: ServerConfig.MaySend lets every call go there (no request leaves the
        /// test: the IHttp is the test's own).</summary>
        const string TestServer = "http://127.0.0.1:47841";

        /// <summary>The phone's user:// folder, in memory (the key file, the restore's state, the profile).</summary>
        sealed class MemoryStore : IFileStore
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public string Root => "memory";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => Files.ContainsKey(userPath);
            public string ReadText(string userPath) => Files.TryGetValue(userPath, out byte[] b) ? new UTF8Encoding(false).GetString(b) : null;
            public byte[] ReadBytes(string userPath) => Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;
            public bool WriteText(string userPath, string text) => WriteBytes(userPath, new UTF8Encoding(false).GetBytes(text));

            public bool WriteBytes(string userPath, byte[] data)
            {
                Files[userPath] = (byte[])data.Clone();
                return true;
            }

            public bool Rename(string fromUserPath, string toUserPath)
            {
                if (!Files.TryGetValue(fromUserPath, out byte[] b))
                    return false;
                Files.Remove(fromUserPath);
                Files[toUserPath] = b;
                return true;
            }

            public bool Remove(string userPath) => Files.Remove(userPath);
            public string[] List(string userDirPath) => new string[0];
        }

        /// <summary>An Android phone (IPlatform as the data lane's Platform answers there): Android 8 or newer (an id per
        /// app signer), an ARM build, a phone's model.</summary>
        sealed class AndroidPhone : IPlatform
        {
            public string OsName => "Android";
            public string UniqueId => PhoneId;
            public string Model => "SM-A155F";
            public string ArchitectureName => "arm64";
            public bool PerAppIds() => true;
            public bool HasFeature(string tag) => false;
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
        }

        /// <summary>
        /// The game's server as restore_unit.gd's fake one answers a look-up (server/src/restore.js find): the copy filed
        /// under the look-up id (Copies: dev -> blob), else 404 "none". It keeps every request; nothing leaves the test.
        /// </summary>
        sealed class RestoreFinds : IHttp
        {
            public readonly List<HttpReq> Sent = new List<HttpReq>();
            public readonly Dictionary<string, string> Copies = new Dictionary<string, string>(StringComparer.Ordinal);

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Sent.Add(req);
                var body = GodotJson.ParseString(req.Body ?? "") as GDict ?? new GDict();
                bool found = req.Url == ServerApi.BaseUrl() + DeviceRestore.FIND_PATH && body.Get("dev") is string dev && Copies.ContainsKey(dev);
                GDict answer = found
                    ? new GDict { ["ok"] = true, ["blob"] = Copies[(string)body["dev"]] }
                    : new GDict { ["ok"] = false, ["err"] = "none" };
                done(new HttpResp { Result = 0, Code = found ? 200 : 404, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(answer)) });
            }
        }

        /// <summary>The game's profile and settings (the data lane's GameState) over `store`, loaded as RegisterData leaves
        /// them: a new install's.</summary>
        static GameState NewGame(IFileStore store, IClock clock, ILog log)
        {
            var game = new GameState(store, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.LoadAll();
            return game;
        }

        /// <summary>LW_SERVER_URL for a block (ServerApi.BaseUrl in the Editor; "" none: ServerConfig.DeadUrl, so the
        /// live server only where a test names it), as it was again after it.</summary>
        sealed class ServerUrl : IDisposable
        {
            readonly string was = Environment.GetEnvironmentVariable("LW_SERVER_URL");

            public ServerUrl(string url) => Environment.SetEnvironmentVariable("LW_SERVER_URL", string.IsNullOrEmpty(url) ? null : url);

            public void Dispose() => Environment.SetEnvironmentVariable("LW_SERVER_URL", was);
        }

        /// <summary>
        /// The relay lane's Cloud (Net.Protocol) made with the services as RegisterNet makes it (Game.cloud_service()),
        /// its restore the registered IRestoreLink (cloud.gd: `var restore := DeviceRestore.new()`), then its first run
        /// (prepare_identity) played frame by frame (_process: _tick_identity) until its key is settled.
        /// </summary>
        static Net.Protocol.Cloud FirstRun(IClock clock, IFileStore store, GameState game, ServerApi api, ILog log)
        {
            var cloud = new Net.Protocol.Cloud(null, clock, store, game, api, log) { Restore = Services.Get<IRestoreLink>() };
            api.Cloud = cloud;
            cloud.PrepareIdentity();
            var watch = Stopwatch.StartNew();
            while (!cloud.HasIdentity() && watch.Elapsed.TotalSeconds < 120.0)
            {
                Thread.Sleep(5);
                cloud.Process(0.005);
            }
            return cloud;
        }

        /// <summary>
        /// RegisterServer's restore: with ServerApi, the game's DeviceRestore (scripts/device_restore.gd; in Godot each
        /// Cloud's own, `restore`), made with it and the platform's services, registered as Core's IRestoreLink (RegisterNet
        /// gives it to Cloud) and as itself (the screens: WELCOME BACK's notice, DELETE MY DATA). Cloud ticks it
        /// (cloud.gd _tick_identity), so it is no step of the frame loop. On an Android phone with an id of its own it is
        /// on. Started again (tests), a new restore goes with the new ServerApi.
        /// </summary>
        [Test]
        public void WithThePlatformsServicesDeviceRestoreIsTheRestoreLink()
        {
            var clock = new Clock();
            var log = new Lines();
            var store = new MemoryStore();
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            Services.Register<IFileStore>(store);
            Services.Register(NewGame(store, clock, log));
            Services.Register<IPlatform>(new AndroidPhone());
            ServerHost.Register(Add, Remove);
            ServerApi api = Services.Get<ServerApi>();
            Assert.That(Services.TryGet(out IRestoreLink link), Is.True, "an IRestoreLink is registered");
            Assert.That(link, Is.InstanceOf<DeviceRestore>(), "the game's DeviceRestore");
            var restore = (DeviceRestore)link;
            Assert.That(Services.TryGet(out DeviceRestore itself) && ReferenceEquals(itself, restore), Is.True, "registered as itself too");
            Assert.That(log.All, Is.Empty, "nothing said before it is used: " + string.Join(" | ", log.All));
            Assert.That(restore.Enabled() && restore.Device == PhoneId, Is.True, "on, with this phone's id (IPlatform.UniqueId)");
            Assert.That(log.All, Is.EqualTo(new[] { "[LoneWolf] restore on" }), "said once, as device_restore.gd prints it");
            Assert.That(steps.Count, Is.EqualTo(2), "Cloud ticks it: the loop is ServerApi's and UnityHttp's");
            Assert.That(steps.Exists(s => ReferenceEquals(s.Target, restore)), Is.False);

            ServerApi again = ServerHost.Start(new Held(), clock, store, Services.Get<GameState>(), log, Add, Remove);
            Assert.That(again, Is.Not.SameAs(api));
            Assert.That(Services.Get<IRestoreLink>(), Is.Not.SameAs(restore), "a new restore with the new ServerApi");
            Assert.That(Services.Get<DeviceRestore>(), Is.SameAs(Services.Get<IRestoreLink>()));
        }

        /// <summary>
        /// Without an Android phone (no IPlatform registered: the Editor, a desktop) the restore is off, as Godot's on a
        /// desktop: a first run's look-up ends at once ("off"), nothing is said or sent, and DELETE MY DATA has no copy
        /// to forget.
        /// </summary>
        [Test]
        public void WithoutAPhoneTheRestoreIsOff()
        {
            var log = new Lines();
            var http = new Held();
            ServerHost.Start(http, new Clock(), new MemoryStore(), null, log, Add, Remove);
            Assert.That(Services.TryGet(out IRestoreLink link), Is.True, "an IRestoreLink is registered");
            var restore = (DeviceRestore)link;
            restore.BeginLookup(null);
            bool? told = null;
            restore.Forget(null, ok => told = ok);
            Assert.That(!restore.Enabled() && restore.Answer == "off" && !restore.Busy(), Is.True, "off: no look-up");
            Assert.That(told, Is.True, "nothing filed: nothing to forget");
            Assert.That(http.Sent.Count + log.All.Count, Is.EqualTo(0), "nothing sent or said");
        }

        /// <summary>
        /// cloud.gd's first run (_begin_identity, _tick_identity, _settle_identity) with the registered restore, in a
        /// build whose calls may not leave for the live server (ServerConfig.LiveWrites false; no test server): the
        /// look-up ends at once with nothing asked ("net"), so the new key is never held for it; the key settles, its
        /// state is kept for the look before its first save, and nothing is sent. (The live server as a dev APK has
        /// it, named on purpose: the Editor's own without LW_SERVER_URL is ServerConfig.DeadUrl; RestoreFinds sends
        /// nothing.)
        /// </summary>
        [Test]
        public void CloudsFirstRunAsksTheRestoreAndNothingLeavesForTheLiveServer()
        {
            using var url = new ServerUrl(ServerApi.BASE_URL);
            var clock = new Clock();
            var log = new Lines();
            var store = new MemoryStore();
            var http = new RestoreFinds();
            GameState game = NewGame(store, clock, log);
            Services.Register<IPlatform>(new AndroidPhone());
            ServerApi api = ServerHost.Start(http, clock, store, game, log, Add, Remove);
            Assert.That(Services.TryGet(out IRestoreLink link), Is.True, "an IRestoreLink is registered");
            var restore = (DeviceRestore)link;
            Net.Protocol.Cloud cloud = FirstRun(clock, store, game, api, log);
            Assert.That(cloud.HasIdentity(), Is.True, "the first run's key settles");
            Assert.That(restore.Answer == "net" && !restore.Busy() && !restore.Restored, Is.True, "the look-up ended with nothing asked: " + restore.Answer);
            Assert.That(http.Sent.Count, Is.EqualTo(0), "nothing was sent");
            Assert.That(log.All.Contains(DeviceRestore.LiveOffLine), Is.True, "the log says why");
            var state = GodotJson.ParseString(store.ReadText(DeviceRestore.STATE_PATH) ?? "") as GDict;
            Assert.That(state != null && GV.Str(state.Get("id", "")) == cloud.MyId && GV.Str(state.Get("was", "")) == "net", Is.True,
                "the key's restore state is kept (user://restore_state.json): its first look-up could not see what is filed");
        }

        /// <summary>
        /// The same with a test server that holds this phone's copy (a reinstall): Cloud's first run waits for the
        /// registered restore's look-up (unsigned, the look-up id only), then the new profile takes the copy's name, look
        /// and counts (DeviceRestore.apply) and WELCOME BACK is due; the key settles after the look-up, a new player ID.
        /// </summary>
        [Test]
        public void CloudsFirstRunTakesThisPhonesCopyThroughTheRegisteredRestore()
        {
            using var url = new ServerUrl(TestServer);
            var clock = new Clock();
            var log = new Lines();
            var store = new MemoryStore();
            var http = new RestoreFinds();
            RestoreKeys keys = DeviceRestore.Derive(PhoneId);
            string before = "0123456789abcdef0123456789abcdef";      // (the player ID before the reinstall)
            GDict old = GameState.DefaultProfile();
            old.Merge(new GDict { ["name"] = "WOLFIE", ["xp"] = 3000L, ["wins"] = 3L, ["banner"] = "hive" }, true);
            http.Copies[keys.Dev] = DeviceRestore.Seal(DeviceRestore.FieldsOf(old, before, "i1", clock.UnixMs - 60000), keys);
            GameState game = NewGame(store, clock, log);
            Services.Register<IPlatform>(new AndroidPhone());
            ServerApi api = ServerHost.Start(http, clock, store, game, log, Add, Remove);
            Assert.That(Services.TryGet(out IRestoreLink link), Is.True, "an IRestoreLink is registered");
            var restore = (DeviceRestore)link;
            Net.Protocol.Cloud cloud = FirstRun(clock, store, game, api, log);
            Assert.That(cloud.HasIdentity() && cloud.MyId != before, Is.True, "the key settles: a new player ID");
            Assert.That(http.Sent.Count, Is.EqualTo(1), "one call: the look-up");
            HttpReq find = http.Sent[0];
            Assert.That(find.Method + " " + find.Url, Is.EqualTo("POST " + TestServer + DeviceRestore.FIND_PATH));
            Assert.That(find.Body, Is.EqualTo(GodotJson.Stringify(new GDict { ["dev"] = keys.Dev })), "only the look-up id");
            Assert.That(Array.Exists(find.Headers ?? new string[0], h => h.StartsWith("X-WA-", StringComparison.Ordinal)), Is.False, "unsigned");
            Assert.That(restore.Answer == "found" && restore.Restored && restore.Notice, Is.True, "found: WELCOME BACK is due (" + restore.Answer + ")");
            Assert.That(GV.Str(game.Profile["name"]) == "WOLFIE" && GV.Int(game.Profile["xp"]) == 3000 && GV.Int(game.Profile["wins"]) == 3
                && GV.Str(game.Profile["banner"]) == "hive" && GV.Truthy(game.Profile["guest_ok"]), Is.True,
                "the new profile has the copy's name, look and counts");
            Assert.That(log.All.Contains("[LoneWolf] restore found"), Is.True, "the log's marker");
        }

        /// <summary>
        /// The same through the frame loop: paused or without the focus, the lobby asks the server nothing; with it
        /// back, its settings are asked at once (GET /v1/status, fetch_config) from ServerApi.Process. A quit with no paid
        /// challenge open sends nothing (drop_paid).
        /// </summary>
        [Test]
        public void TheLobbyAsksOnlyWithTheFocusAndAQuitSendsNothing()
        {
            Services.Register<ISceneFlow>(new LobbyFlow());
            var http = new Held();
            ServerHost.Start(http, new Clock(), null, null, new Lines(), Add, Remove);
            ServerAppEvents events = ServerHost.Events;
            events.OnApplicationPause(true);
            Frame(0.1);
            Assert.That(http.Sent.Count, Is.EqualTo(0), "paused: nothing asked");
            events.OnApplicationPause(false);
            events.OnApplicationFocus(false);
            Frame(0.1);
            Assert.That(http.Sent.Count, Is.EqualTo(0), "without the focus: nothing asked");
            events.OnApplicationFocus(true);
            Frame(0.1);
            Assert.That(http.Sent.Count, Is.EqualTo(1), "with the focus: the lobby's settings");
            Assert.That(http.Sent[0].Method + " " + http.Sent[0].Url, Is.EqualTo("GET " + ServerApi.BaseUrl() + ServerApi.STATUS_PATH));
            events.OnApplicationQuit();
            Assert.That(http.Sent.Count, Is.EqualTo(1), "a quit with no paid challenge open sends nothing");
        }
    }
}
