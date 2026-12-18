// sp-fixnow R6-2 (the audit's S18: shot pairs as test code for the integration pass): tests/shots_restore.gd (pin
// 524c5cd, its last commit 93d27040), the RESTORE AFTER A REINSTALL tour as a script tour, end to end through the
// screens a player sees (R6-2 item 3, WELCOME BACK): the restore is off in the Editor (no phone id), so the tour gives the
// game's Cloud a DeviceRestore on a made-up phone id whose calls go to a fake server (a ServerApi over its own IHttp,
// never the network) holding a copy of an account's progress made here. Then: the guest login's note (the progress comes
// back after a reinstall); PLAY AS GUEST with no key finds the copy, and WELCOME BACK shows its name and level on the card
// with the new player ID; the lobby after it (no second WELCOME BACK); the lobby's own quiet WELCOME BACK toast (progress
// that came back after the login was gone); SETTINGS, ACCOUNT; DELETE MY DATA with the server out of reach (it is asked
// again later, the signed forgets kept). Its PNGs keep the Godot tour's names (RestoreTourRules.SHOTS), so the integration
// pass pairs each with Godot's: tools/qa/capture.sh <dir> 1560x720 script:res://tests/shots_restore.gd. Returns the
// number of failed checks (no last line of its own: the harness's summary ends the run). Without a renderer (the Editor
// under -nographics) no PNG is saved and one line says so; the checks run. LW_AUTOTEST=script:res://tests/shots_restore.gd,
// or the PlayMode test ShotToursTests.TheRestoreTourPasses.
// Done differently (the port's own wiring, Godot's behaviour): the login reads whether the restore is on from the
// registered IRestoreLink (Godot: the Cloud's restore), so the tour registers its restore there too while it runs; the
// Cloud's key file's path is Cloud._key_path(), internal in the port, reached by its name (KeyPath); goto_lobby waits
// for the new lobby's scene (AutoTour.GotoLobby: Unity loads a scene over frames, Godot's change is done by the next
// one); the profile, the Cloud's restore and the registered one are put back at the end (Godot's run ends its process
// instead).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using LobbyScreen = WolfArena.UI.Lobby;

namespace WolfArena.Tour.Tests
{
    [GodotScript(RestoreTourRules.SCRIPT)]
    public sealed class RestoreTour : ScriptTour
    {
        AutoTour at;
        int fails;
        bool noRendererSaid;
        readonly Dictionary<string, string> rows = new Dictionary<string, string>(StringComparer.Ordinal);   // _rows: dev -> blob
        bool down;                                                                                              // _down

        static bool NoRenderer => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        public override IEnumerator Run(AutoTour autotest)
        {
            at = autotest;
            GameState game = at.Game;
            GDict savedProfile = game.Profile.Duplicate(true);
            yield return WaitScene(SceneNames.Lobby, RestoreTourRules.FIRST_LOBBY_S);
            Cloud cloud = NetHost.CloudService();
            Services.TryGet(out IFileStore files);
            Services.TryGet(out IClock clock);
            Services.TryGet(out ILog log);
            Services.TryGet(out IPlatform platform);
            var api = new ServerApi(new FakeServer(this), clock, files, game, log) { Cloud = cloud };   // api.transport = _transport
            // The account this phone had before the reinstall, and the copy of its progress on the server.
            string oldId = GStr.HexEncode(GCrypto.GenerateRandomBytes(16));
            GDict before = GameState.DefaultProfile();
            before.Merge(RestoreTourRules.Before(), true);
            RestoreKeys keys = DeviceRestore.Derive(RestoreTourRules.ID, RestoreTourRules.ROUNDS);
            long nowMs = clock != null ? clock.UnixMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();     // DeviceRestore._now_ms()
            rows[keys.Dev] = DeviceRestore.Seal(DeviceRestore.FieldsOf(before, oldId, RestoreTourRules.INSTALL, nowMs), keys);
            // The reinstall: no key, a new profile, the restore on.
            cloud.ForgetMe();
            foreach (string f in new[] { KeyPath(), RestoreTourRules.STATE, RestoreTourRules.OWED })
            {
                if (files.Exists(f))
                    files.Remove(f);
            }
            var restore = new DeviceRestore(api, game, files, clock, log, platform, RestoreTourRules.ID)
            {
                Rounds = RestoreTourRules.ROUNDS,
                StatePath = RestoreTourRules.STATE,
                OwedPath = RestoreTourRules.OWED,
            };
            IRestoreLink cloudsBefore = cloud.Restore;
            Services.TryGet(out IRestoreLink registeredBefore);
            cloud.Restore = restore;
            Services.Register<IRestoreLink>(restore);
            game.Profile = GameState.DefaultProfile();
            try
            {
                yield return Tour(game, cloud, files, restore, oldId);
            }
            finally
            {
                game.Profile = savedProfile;
                cloud.Restore = cloudsBefore;
                if (registeredBefore != null)
                    Services.Register(registeredBefore);
            }
            yield return Gave(RestoreTourRules.Verdict(fails));
        }

        /// <summary>run() from the login on.</summary>
        IEnumerator Tour(GameState game, Cloud cloud, IFileStore files, DeviceRestore restore, string oldId)
        {
            Time.timeScale = 1f;
            SceneManager.LoadSceneAsync(SceneNames.Login, LoadSceneMode.Single);   // change_scene_to_file("res://scenes/login.tscn")
            bool up = false;
            yield return WaitScene(SceneNames.Login, RestoreTourRules.SCENE_S, found => up = found);
            Login login = up ? ShownLogin() : null;
            if (login == null)
                yield break;
            yield return Settle(RestoreTourRules.LOGIN_SETTLE_S);
            yield return Shot(RestoreTourRules.SHOT_GUEST_NOTE);
            Check(Texts(login).Contains(Login.GUEST_NOTE_BACK), RestoreTourRules.NOTE_SAYS);
            login.GuestButton.EmitPressed();
            Label hi = null;
            double t = 0.0;
            while (hi == null && t < RestoreTourRules.WELCOME_WAIT_S)
            {
                yield return Wait(RestoreTourRules.WELCOME_STEP_S);
                t += RestoreTourRules.WELCOME_STEP_S;
                hi = login.Q<Label>("Welcome");
            }
            Check(hi != null && hi.text == RestoreTourRules.WELCOME_BACK, RestoreTourRules.Found(t));
            yield return Settle(RestoreTourRules.WELCOME_SETTLE_S);
            yield return Shot(RestoreTourRules.SHOT_WELCOME);
            string said = Texts(login);
            string myId = cloud.MyId ?? "";
            Check(myId != "" && myId != oldId && GV.Str(game.Profile.Get("name", "")) == RestoreTourRules.NAME
                && said.Contains(RestoreTourRules.NAME) && said.Contains(Cloud.FriendCode(myId))
                && !said.Contains(Cloud.FriendCode(oldId)) && said.Contains(RestoreTourRules.LEVEL)
                && said.Contains(RestoreTourRules.RESTORED), RestoreTourRules.CARD_SAYS);
            yield return WaitScene(SceneNames.Lobby, RestoreTourRules.SCENE_S);
            LobbyScreen lobby = ShownLobby();
            yield return Settle(RestoreTourRules.LOBBY_SETTLE_S);
            yield return Shot(RestoreTourRules.SHOT_LOBBY);
            Check(lobby != null && lobby.Q("LobbyToast") == null && !restore.Notice, RestoreTourRules.NO_SECOND);
            // Progress that came back after the login was gone: the lobby says it, once and quietly.
            restore.Notice = true;
            yield return at.GotoLobby();              // Game.goto_lobby(), done: a new lobby scene (a load can take longer than the wait)
            yield return Wait(RestoreTourRules.AGAIN_WAIT_S);
            yield return WaitScene(SceneNames.Lobby, RestoreTourRules.SCENE_S);
            lobby = ShownLobby();
            yield return Settle(RestoreTourRules.TOAST_SETTLE_S);
            yield return Shot(RestoreTourRules.SHOT_TOAST);
            VisualElement toast = lobby?.Q("LobbyToast");
            Check(toast != null && Texts(toast).Contains(RestoreTourRules.WELCOME_BACK) && Texts(toast).Contains(RestoreTourRules.RESTORED)
                && !restore.Notice, RestoreTourRules.TOAST_ONCE);
            if (lobby == null)
                yield break;
            lobby.OpenSettings();                     // lobby._open_settings()
            yield return Settle(RestoreTourRules.OPEN_SETTLE_S);
            SettingsPanel panel = lobby.FindSettings();
            if (panel == null)
                throw new InvalidOperationException("WolfArena: the lobby's settings did not open (lobby._find_settings() is null)");
            panel.ShowTab(RestoreTourRules.ACCOUNT_TAB);
            yield return Settle(RestoreTourRules.TAB_SETTLE_S);
            yield return Shot(RestoreTourRules.SHOT_ACCOUNT);
            Check(Texts(panel).Contains(RestoreTourRules.ACCOUNT_TEXT), RestoreTourRules.ACCOUNT_SAYS);
            // DELETE MY DATA with the game's server out of reach: the copy's deletion is owed.
            down = true;
            Pressed(panel.Q<UiButton>("DeleteData"), "DeleteData");
            yield return Settle(RestoreTourRules.ASK_SETTLE_S);
            yield return Shot(RestoreTourRules.SHOT_ASK);
            Check(Texts(panel).Contains(RestoreTourRules.ASK_TEXT), RestoreTourRules.ASK_SAYS);
            Pressed(panel.Q<UiButton>("ConfirmOk"), "ConfirmOk");
            yield return Settle(RestoreTourRules.SURE_SETTLE_S);
            Pressed(panel.Q("Confirm")?.Q<UiButton>("ConfirmOk"), "Confirm's ConfirmOk");
            UiButton ok = null;
            t = 0.0;
            while (t < RestoreTourRules.ERASE_WAIT_S && (ok == null || !UiLayout.IsVisible(ok)))
            {
                yield return Wait(RestoreTourRules.ERASE_STEP_S);
                t += RestoreTourRules.ERASE_STEP_S;
                ok = panel.Q<UiButton>("EraseOk");
            }
            yield return Settle(RestoreTourRules.ERASED_SETTLE_S);
            yield return Shot(RestoreTourRules.SHOT_DELETED);
            string erased = panel.Q<Label>("EraseText")?.text ?? "";
            Check(ok != null && UiLayout.IsVisible(ok) && erased.Contains(RestoreTourRules.ASKED_LATER_TEXT)
                && files.Exists(RestoreTourRules.OWED), RestoreTourRules.KEPT_SAYS);
        }

        // ------------------------------------------------------------------ the fake server

        /// <summary>The ServerApi's transport (_transport): RestoreTourRules.Answer on the call's path, never the
        /// network. No answer (code 0) is a call that could not connect.</summary>
        sealed class FakeServer : IHttp
        {
            readonly RestoreTour tour;

            public FakeServer(RestoreTour tour) => this.tour = tour;

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string text = RestoreTourRules.Answer(PathOf(req.Url), req.Body ?? "", tour.down, tour.rows, out int code);
                if (code == 0)
                    done(new HttpResp { Result = 2, Code = 0 });       // (HTTPRequest.RESULT_CANT_CONNECT)
                else
                    done(new HttpResp { Result = 0, Code = code, Body = new UTF8Encoding(false).GetBytes(text) });
            }

            /// <summary>req.path: the URL from /v1 on (the URL without ServerApi.BaseUrl()).</summary>
            static string PathOf(string url)
            {
                string u = url ?? "";
                string b = ServerApi.BaseUrl();
                return u.StartsWith(b, StringComparison.Ordinal) ? u.Substring(b.Length) : u;
            }
        }

        /// <summary>Cloud._key_path(): internal in the port (Cloud.KeyPath), reached by its name; one renamed stops the
        /// run with a SCRIPT ERROR naming it.</summary>
        static string KeyPath()
        {
            MethodInfo m = typeof(Cloud).GetMethod("KeyPath", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                null, Type.EmptyTypes, null);
            if (m == null || m.ReturnType != typeof(string))
                throw new InvalidOperationException("WolfArena: Cloud has no static KeyPath() to reach by its name (Tests/Tour/Shots/RestoreTour.cs)");
            return (string)m.Invoke(null, null);
        }

        // ------------------------------------------------------------------ the scenes

        /// <summary>_wait_scene(name, timeout): the scene on the screen with its screen up (looked for every 0.1 s);
        /// a FAIL "scene &lt;name&gt; within &lt;timeout&gt;s" when it does not come.</summary>
        IEnumerator WaitScene(string sceneName, double timeout, Action<bool> found = null)
        {
            double t = 0.0;
            while (t < timeout)
            {
                if (Shown(sceneName))
                {
                    found?.Invoke(true);
                    yield break;
                }
                yield return Wait(RestoreTourRules.SCENE_STEP_S);
                t += RestoreTourRules.SCENE_STEP_S;
            }
            Check(false, RestoreTourRules.SceneCheck(sceneName, timeout));
            found?.Invoke(false);
        }

        static bool Shown(string sceneName)
        {
            Scene s = SceneManager.GetActiveScene();
            if (!s.IsValid() || !s.isLoaded || s.name != sceneName)
                return false;
            if (sceneName == SceneNames.Lobby)
                return ShownLobby() != null;
            if (sceneName == SceneNames.Login)
                return ShownLogin() != null;
            return true;
        }

        /// <summary>The lobby on the screen (its screen on its panel), else null.</summary>
        static LobbyScreen ShownLobby()
        {
            Scene s = SceneManager.GetActiveScene();
            if (!s.IsValid() || !s.isLoaded || s.name != SceneNames.Lobby)
                return null;
            LobbyEntry entry = AutoTour.Find<LobbyEntry>();
            return entry != null && entry.View != null && entry.View.panel != null ? entry.View : null;
        }

        /// <summary>The login on the screen (its screen on its panel), else null.</summary>
        static Login ShownLogin()
        {
            Scene s = SceneManager.GetActiveScene();
            if (!s.IsValid() || !s.isLoaded || s.name != SceneNames.Login)
                return null;
            LoginEntry entry = AutoTour.Find<LoginEntry>();
            return entry != null && entry.View != null && entry.View.panel != null ? entry.View : null;
        }

        // ------------------------------------------------------------------ the tour's helpers

        /// <summary>_texts(root): every Label's text under `root`, joined by "|".</summary>
        static string Texts(VisualElement root)
        {
            if (root == null)
                return "";
            var parts = new List<string>();
            foreach (Label l in root.Query<Label>().ToList())
            {
                if (l != root)
                    parts.Add(l.text ?? "");
            }
            return string.Join("|", parts);
        }

        /// <summary>(b as Button).pressed.emit(): a button that is not there stops the run (Godot: a SCRIPT ERROR on
        /// null).</summary>
        static void Pressed(UiButton b, string what)
        {
            if (b == null)
                throw new InvalidOperationException("WolfArena: no " + what + " button to press (tests/shots_restore.gd)");
            b.EmitPressed();
        }

        /// <summary>_check(ok, what).</summary>
        void Check(bool ok, string what)
        {
            if (!ok)
                fails++;
            at.LogLine(RestoreTourRules.CheckLine(ok, what));
        }

        /// <summary>at.shot(name); without a renderer one line says no PNG is saved (once).</summary>
        IEnumerator Shot(string shotName)
        {
            if (NoRenderer)
            {
                if (!noRendererSaid)
                {
                    noRendererSaid = true;
                    at.LogLine(RestoreTourRules.NO_RENDERER);
                }
                yield break;
            }
            yield return at.Shot(shotName);
        }

        /// <summary>_settle(sec): at least `sec` of the frames' time and at least 3 frames.</summary>
        static IEnumerator Settle(double sec)
        {
            double t = 0.0;
            int frames = 0;
            while (t < sec || frames < 3)
            {
                yield return null;
                t += Time.unscaledDeltaTime;
                frames++;
            }
        }

        /// <summary>at.wait(sec): real time, at least one frame.</summary>
        static IEnumerator Wait(double sec)
        {
            double left = sec;
            do
            {
                yield return null;
                left -= Time.unscaledDeltaTime;
            }
            while (left > 0.0);
        }
    }
}
