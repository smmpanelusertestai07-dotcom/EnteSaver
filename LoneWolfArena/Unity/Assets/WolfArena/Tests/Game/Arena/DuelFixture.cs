// duelnet lane, tests only (EditMode): two phones' arenas in a 1 vs 1 over a LoopbackLink, in one process, as
// tests/sync_check.gd and tests/drop_check.gd run two copies of the Godot game over tests/mqtt_mock.gd. Each phone has
// its own GameState (profile, settings, Game.online), scene flow, HUD and screens, registered while it runs its frame;
// the fighters' clock is held; both phones' frames run in turn, FighterMotion.Dt each: the session's messages due by
// then, the arena's Tick, the player's (TickPlayers), the other phone's fighter and the arena's frag watch, in their
// FixedUpdate order of play mode (Arena -1, Player 0, RemoteFighter 1, ArenaNetWatch 2); with SimulatePhysics the
// engine's physics step follows each frame (Physics.Simulate). OnDestroy does not run in edit mode: a phone whose
// arena goes to the lobby calls leave_session as _exit_tree does.
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public abstract class DuelFixture
    {
        protected const double Dt = FighterMotion.Dt;
        const string RoundsVar = "LW_ROUNDS_TO_WIN";        // GameState.RoundsToWin's test setting (no "template" feature)

        /// <summary>One phone: its game, its session's end, its arena (null while it loads) and what it showed.</summary>
        private protected sealed class Phone
        {
            public readonly string Name;
            public readonly MatchLog Log = new MatchLog();
            public readonly GameState Game;
            public readonly MatchHud Hud = new MatchHud();
            public readonly DuelScreens Screens = new DuelScreens();
            public readonly SceneFlow Flow = new SceneFlow();
            public LoopbackSession Session;
            public GameObject Root;
            public Camera Camera;
            public Arena Arena;
            public bool Frozen;         // its app runs nothing (away: in the background, out of signal)
            public bool Left;           // its arena went to the lobby (and left its session, as _exit_tree does)

            public Phone(string name)
            {
                Name = name;
                Game = new GameState(new EmptyFiles(), null, null, Log);
            }

            public Player Player => Arena.Player;
            public RemoteFighter Remote => (RemoteFighter)Arena.Bot;
            public IList History => (IList)Game.Profile["history"];
            public GDict LastEntry => History.Count > 0 ? (GDict)History[0] : new GDict();
            public long Count(string key) => GV.Int(Game.Profile.Get(key, 0L));

            /// <summary>The HUD calls from index `from` on that start with `prefix`.</summary>
            public int HudCalls(string prefix, int from = 0)
            {
                int n = 0;
                for (int i = from; i < Hud.Calls.Count; i++)
                {
                    if (Hud.Calls[i].StartsWith(prefix, StringComparison.Ordinal))
                        n++;
                }
                return n;
            }
        }

        /// <summary>The results and the pause menu over a phone's match (IMatchScreens).</summary>
        private protected sealed class DuelScreens : IMatchScreens
        {
            public readonly List<string> Calls = new List<string>();
            public GDict Shown;
            Action closed;

            public bool PauseOpen { get; private set; }

            public void ShowResults(GDict result, Arena arena)
            {
                Shown = result;
                Calls.Add("ShowResults");
            }

            public void OpenPause(Arena arena, Action closed)
            {
                PauseOpen = true;
                this.closed = closed;
                Calls.Add("OpenPause");
            }

            public void ClosePause()
            {
                if (!PauseOpen)
                    return;
                PauseOpen = false;
                Calls.Add("ClosePause");
                Action c = closed;
                closed = null;
                c?.Invoke();
            }

            public void Back() => Calls.Add("Back");
            public void AppPaused() => Calls.Add("AppPaused");
        }

        /// <summary>Game.goto_lobby() and the rest of the scene flow: counted, nothing loads.</summary>
        private protected sealed class SceneFlow : ISceneFlow
        {
            public int Lobby;

            public void GotoLogin() { }
            public void GotoLobby() => Lobby++;
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => Lobby > 0 ? SceneNames.Lobby : SceneNames.Arena;
        }

        // A phone without the release build's "template" feature, so GameState reads LW_ROUNDS_TO_WIN.
        sealed class TestPhone : IPlatform
        {
            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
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
            public string ArchitectureName => "arm64";
            public bool PerAppIds() => false;
        }

        private protected Phone host, guest;
        private protected LoopbackLink link;
        private protected MatchAudio audio;
        protected double now;
        readonly TestPhone platform = new TestPhone();
        Func<double> keepClock;
        string keepRounds;
        float scale3D;
        SimulationMode keepSimulation;
        bool physicsDue;

        /// <summary>The frames tick the phones' players too (their FixedUpdate: moves, shots, throws). Off by default.</summary>
        protected bool TickPlayers;

        /// <summary>The engine's physics step after each frame (UsePhysics). Off by default.</summary>
        protected bool SimulatePhysics { get; private set; }

        /// <summary>From now on each frame's physics step runs (Physics.Simulate, the mode Script until the teardown).</summary>
        protected void UsePhysics()
        {
            Physics.simulationMode = SimulationMode.Script;
            SimulatePhysics = true;
        }

        [SetUp]
        public void MakeTheTwoPhones()
        {
            Services.Reset();
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            keepClock = FighterBase.Clock;
            keepSimulation = Physics.simulationMode;
            TickPlayers = false;
            SimulatePhysics = false;
            physicsDue = false;
            now = 100.0;
            FighterBase.Clock = () => now;
            keepRounds = Environment.GetEnvironmentVariable(RoundsVar);
            Time.timeScale = 1f;
            audio = new MatchAudio();
            Arena.GameSession = null;
            Arena.MatchNotice = new List<object>();
            host = NewPhone("HOST");
            guest = NewPhone("GUEST");
            link = new LoopbackLink(host.Name, guest.Name);
            host.Session = link.Host;
            guest.Session = link.Guest;
        }

        Phone NewPhone(string name)
        {
            var p = new Phone(name);
            Use(p);
            p.Game.LoadAll();
            p.Game.Profile["name"] = name;
            p.Root = new GameObject(GetType().Name + " " + name);
            p.Camera = new GameObject(GetType().Name + " " + name + " camera", typeof(Camera)).GetComponent<Camera>();
            return p;
        }

        [TearDown]
        public void RemoveTheTwoPhones()
        {
            foreach (Phone p in new[] { host, guest })
            {
                if (p.Arena == null)
                    continue;
                Use(p);
                p.Arena.LeaveSession();                 // (_exit_tree)
                if (p.Arena.Map is IDisposable map)
                    map.Dispose();
                p.Arena.ZoneWall?.Dispose();
            }
            // (frags first: their model's materials are the asset's, which the loop below must not destroy)
            foreach (Grenade g in Object.FindObjectsByType<Grenade>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(g.gameObject);
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (Phone p in new[] { host, guest })
            {
                foreach (var r in p.Root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.sharedMaterial != null && r.sharedMaterial != ShieldWall.GhostMaterial())
                        Object.DestroyImmediate(r.sharedMaterial);
                }
                Object.DestroyImmediate(p.Root);
                Object.DestroyImmediate(p.Camera.gameObject);
            }
            Physics.SyncTransforms();
            Physics.simulationMode = keepSimulation;
            NavMesh.RemoveAllNavMeshData();
            FighterBase.Clock = keepClock;
            Environment.SetEnvironmentVariable(RoundsVar, keepRounds);
            Time.timeScale = 1f;
            Arena.GameSession = null;
            Arena.MatchNotice = new List<object>();
            GraphicsLevels.Scale3D = scale3D;
            Services.Reset();
        }

        /// <summary>The services of phone `p` (its game, its scene flow), as while its frame runs.</summary>
        private protected void Use(Phone p)
        {
            Services.Register(p.Game);
            Services.Register<ISceneFlow>(p.Flow);
            Services.Register<IPlatform>(platform);
            Services.Register<IAudio>(audio);
        }

        /// <summary>
        /// Phone `p` loads the Arena scene for its session (lobby_lan.gd: Game.online and Game.session first), the match
        /// first to `roundsToWin` as this phone counts it.
        /// </summary>
        private protected Arena Load(Phone p, int roundsToWin = 2)
        {
            Use(p);
            Environment.SetEnvironmentVariable(RoundsVar, GStr.Format("%d", (long)roundsToWin));
            p.Game.Online = true;
            Arena.GameSession = p.Session;
            p.Arena = Arena.Create(p.Root.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), p.Camera, p.Hud, false);
            p.Arena.Screens = p.Screens;
            return p.Arena;
        }

        /// <summary>
        /// One frame of both phones (with SimulatePhysics, the last frame's physics step first: what a frame's ticks put
        /// in the world is where they left it until the next Step).
        /// </summary>
        protected void Step()
        {
            if (physicsDue)
                Physics.Simulate((float)Dt);
            physicsDue = SimulatePhysics;
            now += Dt;
            Frame(host);
            Frame(guest);
        }

        void Frame(Phone p)
        {
            if (p.Frozen || p.Left)
                return;
            Use(p);
            p.Session.Pump();
            if (p.Arena == null)
                return;
            p.Arena.Tick(Dt);
            if (TickPlayers && p.Arena.Player != null)
                p.Arena.Player.Tick();
            if (p.Arena.Bot is RemoteFighter remote)
                remote.NetTick(Dt);
            if (p.Arena.NetWatch != null)
                p.Arena.NetWatch.Tick();
            if (p.Flow.Lobby > 0)
            {
                p.Left = true;                          // Game.goto_lobby(): the arena leaves the tree (_exit_tree)
                p.Arena.LeaveSession();
            }
        }

        /// <summary>`seconds` of both phones' frames.</summary>
        protected void Run(double seconds)
        {
            long n = (long)Math.Round(seconds / Dt);
            for (long i = 0; i < n; i++)
                Step();
        }

        /// <summary>Frames until `cond` holds, at most `seconds`: whether it held.</summary>
        protected bool RunUntil(Func<bool> cond, double seconds)
        {
            long n = (long)Math.Round(seconds / Dt);
            for (long i = 0; i < n && !cond(); i++)
                Step();
            return cond();
        }

        /// <summary>Both phones in round `r`'s fight.</summary>
        protected bool BothFighting(int r) => Fighting(host, r) && Fighting(guest, r);

        private protected static bool Fighting(Phone p, int r) => p.Arena.RoundIndex == r && p.Arena.Phase == ArenaPhase.Fight;

        /// <summary>Phone `p`'s round is over: a break or the match's end.</summary>
        private protected static bool RoundOver(Phone p) => p.Arena.Phase == ArenaPhase.Break || p.Arena.Phase == ArenaPhase.End;

        /// <summary>The player of phone `p` down in the zone (autotest: take_damage(999, "zone", null, its place, "zone")).</summary>
        private protected void ZoneDeath(Phone p)
        {
            Use(p);
            p.Player.TakeDamage(999.0, "zone", null, p.Player.transform.position, "zone");
        }

        /// <summary>The score as the host counts it, "host:guest", read on phone `p`.</summary>
        private protected string HostFirst(Phone p) => p == host
            ? GStr.Format("%d:%d", (long)p.Arena.ScorePlayer, (long)p.Arena.ScoreBot)
            : GStr.Format("%d:%d", (long)p.Arena.ScoreBot, (long)p.Arena.ScorePlayer);
    }
}
