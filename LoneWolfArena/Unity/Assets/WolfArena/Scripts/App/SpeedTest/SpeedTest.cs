using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    /// <summary>
    /// The speed test of a test build (never in a release build: DebugOverlay.ShownIn), which finds what is slow on a phone in
    /// about four minutes: a hall first, then the big map (SpeedTest.Bay.cs). It starts with a tap (SETTINGS > DISPLAY, SettingsPanel.SpeedTest) or with the app (the launch extra
    /// wa_speedtest: AtLaunch), opens TRAINING GROUND, 4 against 4 with bots (the heaviest match a phone plays without the
    /// server), stands the player in the open and turns the view through eight directions, in every step the same, while the
    /// bots fight. The steps are SpeedTestRules.STEPS: the four graphics levels, then HIGH with one thing after another taken
    /// away. Nobody can die and the round cannot end meanwhile (Arena.BeginSpeedTest), and what else changes the picture by
    /// itself stands still (the governor: AutoGraphics.Autotest; the phone's heat steps: PhoneHost asks Measuring). Then one
    /// page has the result (SpeedTestPage), and the log the same lines with SPEEDTEST in front.
    /// Everything it changes is as before when it is over, however it is over: the last step done, BACK or the pause button,
    /// the app sent to the background (the home button, a call), the scene gone. The graphics level is changed in memory only:
    /// nothing saves the settings during the steps, so an app that is killed in the middle starts with the player's own.
    /// </summary>
    public sealed partial class SpeedTest : MonoBehaviour
    {
        /// <summary>
        /// The launch intent's boolean extra that starts the test by itself, once the login or the lobby is there:
        /// am start -S -a android.intent.action.MAIN -c android.intent.category.LAUNCHER --ez wa_speedtest true
        /// com.lonewolf.arena.unity
        /// </summary>
        public const string LaunchExtra = "wa_speedtest";

        /// <summary>The fighters of a side.</summary>
        public const int SIDE = 4;

        /// <summary>The fight goes on this long before the first step (the bots have to find each other), and the hall has this
        /// long to open (s).</summary>
        public const double WARM_S = 4.0;
        public const double OPEN_S = 60.0;

        /// <summary>The pictures a second the test asks for at least: a player's limit of 30 would hide what the phone can do.</summary>
        public const int RATE = 60;

        public const string NOT_READY = "The game is not ready yet. Try again.";
        public const string BUSY = "Leave the room, the team or the search first.";

        /// <summary>The test that is on (from its start until its page is closed), or null.</summary>
        public static SpeedTest Current { get; private set; }

        /// <summary>Whether a test's match is on: until its page shows, nothing else may change the graphics.</summary>
        public static bool Measuring => Current != null && Current.state != State.Page;

        /// <summary>Tests only: the steps' time runs so many times faster.</summary>
        public static double FasterForTests = 1.0;

        /// <summary>The step that is on (-1: none yet, or none any more), its match, and the page once it shows.</summary>
        public int Step => state == State.Steps ? step : -1;
        public Arena Match => arena;
        public SpeedTestPage Page => page;

        enum State { Opening, Warming, Steps, BayOpening, BaySteps, Page }

        State state;
        string back = SceneNames.Lobby;             // where DONE goes: the scene the test was started from
        double waited;                              // Opening, Warming: so long already
        int step;
        double t;                                   // seconds into the step
        bool counting;                              // its measured part has begun
        readonly SpeedMeter meter = new SpeedMeter();
        SpeedRow[] rows;
        int heatBefore = -1;
        Arena arena, last;                          // the test's match, and the one before it (AGAIN: still there while the new one loads)
        GameState game;
        AutoGraphics auto;

        // What it changes, as it was.
        bool held;
        Dictionary<string, object> settingsWas;
        GDict teamWas;
        bool practiceWas, onlineWas;
        string autotestWas;
        int rateWas, hallWas;

        // The one thing that is off, as it was.
        SpeedOff off;
        LightShadows shadowsWas;
        bool glowWas, fillWas, lightsWas, canvasWas;
        int msaaWas;
        float scaleWas;
        readonly List<Renderer> hidden = new List<Renderer>();

        // The step that runs and fires.
        List<Vector3> way;                          // round the hall (the arena's space)
        int corner, act;                            // where he runs to, what he does next
        Vector2 push;                               // the way he is pushed (as a stick would)

        Canvas sign;                                // the line on the screen while it runs
        Text signText;
        SpeedTestPage page;

        // ------------------------------------------------------------------ the start

        /// <summary>
        /// Starts the test from the login or the lobby. "" when it is on its way, else why not (a paid match holds this phone,
        /// a room, a team or a search is on).
        /// </summary>
        public static string Begin()
        {
            if (Current != null)
                return "";
            if (!Services.TryGet(out GameState game) || !Services.TryGet(out ISceneFlow flow) || DebugOverlay.IsMatchScene(flow.Current))
                return NOT_READY;
            if (Services.TryGet(out ServerApi server))
            {
                string why = server.LocalMatchWhy();
                if (!string.IsNullOrEmpty(why))
                    return why;
            }
            ILobbyOnline online = LobbyHooks.Online;
            if (online != null && (online.InRoom() || online.IsMember() || online.DuelWaiting() || !string.IsNullOrEmpty(online.SearchKind())))
                return BUSY;
            var go = new GameObject("WolfArena.SpeedTest");
            DontDestroyOnLoad(go);
            var test = go.AddComponent<SpeedTest>();
            test.game = game;
            test.back = flow.Current == SceneNames.Login ? SceneNames.Login : SceneNames.Lobby;
            Current = test;
            test.Open();
            return "";
        }

        void Open()
        {
            state = State.Opening;
            waited = 0.0;
            step = 0;
            last = arena;
            arena = null;
            rows = new SpeedRow[SpeedTestRules.STEPS.Count];
            bay = null;
            bayRows = new SpeedRow[SpeedTestRules.BAY_LEVELS.Count];
            Hold();
            Log("begins: " + Number(rows.Length) + " steps, " + Number((int)Math.Ceiling(WARM_S + SpeedTestRules.Whole())) + " seconds, then the big map, "
                + Number((int)Math.Ceiling(SpeedTestRules.BayWhole(BayMatch.SPEED_SPOTS))) + " seconds");
            Services.Get<ISceneFlow>().GotoArena();
        }

        // What stands still or is changed while the test runs, kept as it was (once: until PutBack).
        void Hold()
        {
            if (held)
                return;
            held = true;
            settingsWas = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> s in game.Settings)
                settingsWas[s.Key] = s.Value;
            teamWas = game.TeamMatch;
            practiceWas = game.Practice;
            onlineWas = game.Online;
            hallWas = game.TrainingMap;
            game.TrainingMap = 0;                            // (always the first hall: its numbers can be compared)
            game.Practice = false;
            game.Online = false;
            game.TeamMatch = TeamRules.OfflineMatch(SIDE, "training", (int)GV.Int(Arena.Setting("difficulty")), Arena.ProfileName(),
                GV.Str(game.Profile.Get("bundle", "default")));
            if (Services.TryGet(out auto))
            {
                autotestWas = auto.Autotest;
                auto.Autotest = "speedtest";                 // (PerfGovernor.Process: an automated run, it stands still)
            }
            rateWas = Application.targetFrameRate;
            heatBefore = PhoneFacts.Heat();
        }

        /// <summary>Everything as it was before the test; nothing the second time.</summary>
        void PutBack()
        {
            Switch(SpeedOff.Nothing);
            Stand();
            if (sign != null)
                sign.enabled = false;
            if (!held)
                return;
            held = false;
            if (auto != null)
                auto.Autotest = autotestWas;
            game.TeamMatch = teamWas;
            game.Practice = practiceWas;
            game.Online = onlineWas;
            game.TrainingMap = hallWas;
            foreach (KeyValuePair<string, object> s in settingsWas)
                game.Settings[s.Key] = s.Value;
            // (written too: the test's match saved the gun it took, and the file must not keep a level of the test)
            game.SaveSettings();
            if (arena != null)
                arena.ApplyGraphics();
            if (bay != null)
                bay.ApplyGraphics();
            Application.targetFrameRate = rateWas;
        }

        // ------------------------------------------------------------------ the steps

        void Update()
        {
            switch (state)
            {
                case State.Opening:
                    Opening(Time.unscaledDeltaTime);
                    break;
                case State.Warming:
                case State.Steps:
                    Playing(Time.unscaledDeltaTime * FasterForTests);
                    break;
                case State.BayOpening:
                    BayOpening(Time.unscaledDeltaTime);
                    break;
                case State.BaySteps:
                    BayPlaying(Time.unscaledDeltaTime * FasterForTests);
                    break;
                case State.Page:
                    if (Input.GetKeyDown(KeyCode.Escape))
                        Done();
                    break;
            }
        }

        // The HUD gives the player its stick's direction in its own Update, none here: what the step wants of him counts after it.
        void LateUpdate()
        {
            if (state == State.Steps && way != null && arena != null && arena.Player != null)
                arena.Player.MoveDir = push;
        }

        void Opening(double delta)
        {
            waited += delta;
            if (waited > OPEN_S)
            {
                Stop("the hall did not open");
                return;
            }
            if (SceneManager.GetActiveScene().name != SceneNames.TeamArena)
                return;
            var entry = FindFirstObjectByType<TeamArenaEntry>();
            if (entry == null || entry.Arena == null || entry.Arena == last || entry.Arena.Player == null)
                return;
            arena = entry.Arena;
            arena.BeginSpeedTest();
            if (arena.Phase != ArenaPhase.Fight)
                return;                                     // (its prep is over at the next tick)
            arena.Player.Place(arena.SpeedTestSpot(SpeedTestRules.VIEWS));
            Sign("GET READY");
            state = State.Warming;
            waited = 0.0;
        }

        void Playing(double delta)
        {
            if (arena == null)
            {
                Stop("the match is gone");
                return;
            }
            if (arena.Paused || arena.Phase != ArenaPhase.Fight)
            {
                Stop(arena.Paused ? "stopped by the player" : "the fight is over");
                return;
            }
            arena.HoldSpeedTestClock();
            if (state == State.Warming)
            {
                waited += delta;
                Look(waited / WARM_S * (SpeedTestRules.SETTLE_S + SpeedTestRules.MEASURE_S));
                if (waited < WARM_S)
                    return;
                state = State.Steps;
                BeginStep(0);
                return;
            }
            t += delta;
            if (counting)
                Measure(delta);
            else if (t >= SpeedTestRules.SETTLE_S)
            {
                counting = true;
                meter.Begin(GC.CollectionCount(0), PhoneFacts.Limit(Application.targetFrameRate, PhoneFacts.ScreenHz()));
            }
            SpeedStep now = SpeedTestRules.STEPS[step];
            if (t < SpeedTestRules.SETTLE_S + now.Seconds)
            {
                if (now.Run)
                    Run(delta);
                else
                    Look(t);
                return;
            }
            rows[step] = meter.Row(SpeedTestRules.STEPS[step].Name, GC.CollectionCount(0));
            if (step + 1 < rows.Length)
                BeginStep(step + 1);
            else
                OpenBay();
        }

        // A picture that took `delta` s, and what the phone tells of those before it: for the step, and for `too`.
        void Measure(double delta, SpeedMeter too = null)
        {
            meter.Picture(delta);
            too?.Picture(delta);
            FrameTimes.Read();
            for (int i = 0; i < FrameTimes.Count; i++)
            {
                ref readonly FrameTimes.Parts p = ref FrameTimes.At(i);
                meter.Parts(p.Main, p.Draw, p.Gpu, p.Wait);
                too?.Parts(p.Main, p.Draw, p.Gpu, p.Wait);
            }
        }

        void Look(double at)
        {
            arena.Player.AimYaw = SpeedTestRules.Yaw(SpeedTestRules.View(at));
            arena.Player.AimPitch = 0.0;
        }

        // The step that runs and fires: he runs on to the way's next corner and looks where he runs, and does what is due. The same in
        // every run of the test (nobody's health goes down, his magazine is full). Allocates nothing.
        void Run(double delta)
        {
            Player p = arena.Player;
            Vector3 to = ToCorner(p);
            if (to.magnitude < SpeedTestRules.RUN_NEAR && way.Count > 0)
            {
                corner = (corner + 1) % way.Count;
                to = ToCorner(p);
            }
            if (to.sqrMagnitude > 0.0001f)
            {
                to.Normalize();
                p.AimYaw += SpeedTestRules.Turn(Math.Atan2(-to.x, to.z) - p.AimYaw, delta);
                float sin = (float)Math.Sin(p.AimYaw), cos = (float)Math.Cos(p.AimYaw);
                push = new Vector2(to.x * cos + to.z * sin, to.z * cos - to.x * sin);     // (right and ahead of where he looks)
            }
            p.AimPitch = 0.0;
            while (act < SpeedTestRules.ACTS.Count && t - SpeedTestRules.SETTLE_S >= SpeedTestRules.ACTS[act].At)
                Act(p, SpeedTestRules.ACTS[act++].Act);
        }

        Vector3 ToCorner(Player p)
        {
            if (way == null || way.Count == 0)
                return Vector3.zero;
            Vector3 to = way[corner] - p.transform.localPosition;
            to.y = 0f;
            return to;
        }

        static void Act(Player p, SpeedAct what)
        {
            switch (what)
            {
                case SpeedAct.Fire: p.SetFiring(true); break;
                case SpeedAct.Stop: p.SetFiring(false); break;
                case SpeedAct.Reload: p.DoReload(); break;
                case SpeedAct.SideGun: p.SelectWeapon(Weapons.SIDE); break;
                case SpeedAct.Gun: p.SelectWeapon(Weapons.GUN); break;
                case SpeedAct.TakeGrenade: p.UseGrenade(); p.SetFiring(true); break;
                case SpeedAct.Throw: p.SetFiring(false); break;
                case SpeedAct.Wall: p.QuickWall(); break;
            }
        }

        // He stands still again.
        void Stand()
        {
            if (way == null)
                return;
            way = null;
            if (arena == null || arena.Player == null)
                return;
            arena.Player.MoveDir = Vector2.zero;
            arena.Player.SetFiring(false);
        }

        void BeginStep(int i)
        {
            step = i;
            t = 0.0;
            counting = false;
            SpeedStep s = SpeedTestRules.STEPS[i];
            Switch(SpeedOff.Nothing);
            Application.targetFrameRate = Math.Max(rateWas, RATE);       // (here: the match's own save set the player's again)
            game.Settings["graphics"] = (long)s.Level;       // (in memory: the class comment)
            arena.ApplyGraphics();
            Switch(s.Off);
            Stand();
            if (s.Run)
            {
                way = arena.SpeedTestWay(SpeedTestRules.RUN_PLACES, SpeedTestRules.RUN_REACH);
                corner = act = 0;
                push = Vector2.zero;
            }
            else
                Look(0.0);
            Sign("SPEED TEST  " + Number(i + 1) + " / " + Number(rows.Length) + "   " + s.Name);
        }

        /// <summary>The one thing that is off now: the one before is back as it was first.</summary>
        void Switch(SpeedOff what)
        {
            if (off != SpeedOff.Nothing)
                SwitchOne(off, true);
            off = SpeedOff.Nothing;
            if (what == SpeedOff.Nothing || arena == null)
                return;
            SwitchOne(what, false);
            off = what;
        }

        void SwitchOne(SpeedOff what, bool back)
        {
            Light sun = arena != null ? arena.Map.Sun : null;
            Light fill = arena != null && arena.Map is MapBuilder map ? map.Fill : null;
            switch (what)
            {
                case SpeedOff.Hud:
                    // Not drawn, not worked out, and the UI's texture not laid over the picture.
                    if (arena != null && arena.Hud is HUD hud && hud != null)
                    {
                        hud.Visible = back;
                        hud.enabled = back;
                    }
                    if (UiCompositor.Current != null)
                    {
                        if (!back)
                            canvasWas = UiCompositor.Current.Canvas.enabled;
                        UiCompositor.Current.Canvas.enabled = back && canvasWas;
                    }
                    break;
                case SpeedOff.SunShadow:
                    if (sun == null)
                        break;
                    if (!back)
                        shadowsWas = sun.shadows;
                    sun.shadows = back ? shadowsWas : LightShadows.None;
                    break;
                case SpeedOff.Glow:
                    if (!back)
                        glowWas = GlowPass.Enabled;
                    GlowPass.Enabled = back && glowWas;
                    break;
                case SpeedOff.EdgeSmoothing:
                    if (!back)
                        msaaWas = GraphicsLevels.Msaa;
                    GraphicsLevels.Msaa = back ? msaaWas : 1;
                    break;
                case SpeedOff.ExtraLamps:
                    if (!back)
                    {
                        lightsWas = Effects.LightsEnabled;
                        fillWas = fill != null && fill.enabled;
                    }
                    Effects.LightsEnabled = back && lightsWas;
                    if (fill != null)
                        fill.enabled = back && fillWas;
                    break;
                case SpeedOff.HalfSize:
                    if (!back)
                        scaleWas = GraphicsLevels.Scale3D;
                    GraphicsLevels.Scale3D = back ? scaleWas : 0.5f * scaleWas;
                    break;
                case SpeedOff.Fighters:
                    if (!back)
                    {
                        hidden.Clear();
                        for (int i = 0; i < arena.Fighters.Count; i++)
                        {
                            if (arena.Fighters[i] is Component f && f != null)
                                hidden.AddRange(f.GetComponentsInChildren<Renderer>(true));
                        }
                    }
                    foreach (Renderer r in hidden)
                    {
                        if (r != null)
                            r.forceRenderingOff = !back;
                    }
                    if (back)
                        hidden.Clear();
                    break;
            }
        }

        // ------------------------------------------------------------------ the end

        void Finish()
        {
            int limit = Application.targetFrameRate;
            Switch(SpeedOff.Nothing);
            SpeedPhone phone = PhoneFacts.Ask(heatBefore, limit);
            PutBack();
            foreach (string line in SpeedTestReport.Lines(phone, rows, bayRows))
                Say(line);
            state = State.Page;
            Time.timeScale = 0f;                             // the match stands still under the page
            if (bay != null && bay.Hud is HUD hud && hud != null)
                hud.Visible = false;
            page = new SpeedTestPage(this, phone, rows, Again, Done, bayRows);
        }

        /// <summary>The test ends before its last step: everything as it was, back to where it was started.</summary>
        void Stop(string why)
        {
            Log("stopped: " + why);
            Leave();
        }

        /// <summary>AGAIN: the same once more, in a new match.</summary>
        public void Again()
        {
            if (state != State.Page)
                return;
            ClosePage();
            Open();
        }

        /// <summary>DONE (and BACK on the page).</summary>
        public void Done()
        {
            if (state == State.Page)
                Leave();
        }

        void Leave()
        {
            PutBack();
            ClosePage();
            if (arena != null)
                arena.HoldForLeave();                        // (the scene loads over a few frames: nobody fights meanwhile)
            Current = null;
            Destroy(gameObject);
            if (!Services.TryGet(out ISceneFlow flow))
                return;
            if (back == SceneNames.Login)
                flow.GotoLogin();
            else
                flow.GotoLobby();
        }

        void ClosePage()
        {
            page?.Close();
            page = null;
        }

        // The home button, a call that covers the screen: Android may end the app there, so everything is put back now. (The
        // page stays: the player leaves it to send the picture.)
        void OnApplicationPause(bool paused)
        {
            if (paused && Current == this && state != State.Page)
                Stop("the app went to the background");
        }

        void OnDestroy()
        {
            PutBack();
            if (Current == this)
                Current = null;
        }

        // ------------------------------------------------------------------ the line on the screen, the log

        // A canvas of its own over the UI: the HUD's step takes the game's away.
        void Sign(string text)
        {
            if (sign == null)
            {
                var go = new GameObject("Sign", typeof(Canvas), typeof(CanvasScaler));
                go.transform.SetParent(transform, false);
                sign = go.GetComponent<Canvas>();
                sign.renderMode = RenderMode.ScreenSpaceOverlay;
                sign.sortingOrder = DebugOverlay.SortingOrder;
                var scaler = go.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(UiRoot.VIEWPORT_WIDTH, UiRoot.VIEWPORT_HEIGHT);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                var line = new GameObject("Text", typeof(RectTransform), typeof(Text));
                line.transform.SetParent(go.transform, false);
                var at = (RectTransform)line.transform;
                at.anchorMin = at.anchorMax = new Vector2(0.5f, 0f);
                at.anchoredPosition = new Vector2(0f, 190f);
                at.sizeDelta = new Vector2(1000f, 80f);
                signText = line.GetComponent<Text>();
                signText.font = Resources.Load<Font>("Fonts/number");
                signText.fontSize = 30;
                signText.alignment = TextAnchor.MiddleCenter;
                signText.color = Palette.Accent;
                signText.raycastTarget = false;
            }
            sign.enabled = true;
            signText.text = text + "\nPLEASE WAIT, DO NOT TOUCH";
        }

        static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
        static void Log(string what) => Say(SpeedTestReport.TAG + " " + what);

        // (without a stack trace: it would cost more than the line)
        static void Say(string line) => Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line);
    }

    /// <summary>The launch extra wa_speedtest: once the login or the lobby has been there for a moment, the test starts.</summary>
    public sealed class SpeedTestAtLaunch : MonoBehaviour
    {
        /// <summary>The page has this long to come up first (s).</summary>
        public const float WAIT_S = 3f;

        float there;

        void Update()
        {
            string scene = SceneManager.GetActiveScene().name;
            there = scene == SceneNames.Login || scene == SceneNames.Lobby ? there + Time.unscaledDeltaTime : 0f;
            if (there < WAIT_S)
                return;
            string why = SpeedTest.Begin();
            if (why.Length > 0)
                Debug.Log(SpeedTestReport.TAG + " not started: " + why);
            Destroy(this);
        }
    }
}
