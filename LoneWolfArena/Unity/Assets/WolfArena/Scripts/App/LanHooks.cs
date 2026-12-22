// The lan lane, STEP 2: Assets/WolfArena/Scripts/App/LanHooks.cs. Godot's Game.lan_service() and Game.local_match()
// (autoload/game.gd at main b2353d6): PLAY WITHOUT INTERNET's Lan (scripts/lan.gd) is made the first time something
// asks for it (the LAN tab, lobby_lan.gd: STEP 3) and outlives scene changes, as the Game autoload's child does: its
// Ready() at once (the node's _ready), its Process in App's Pump from then on (the node's _process, every frame from
// the next), and the app's pause and resume reach its Cloud (cloud.gd _notification, which a Lan inherits; Godot sends
// them on Android and iOS only) from its object. Its sockets are the game's (Net's UnityLanNet: UnityUdpPeer,
// UnityTcpPeer, UnityTcpServer and this phone's addresses) with Android's Wi-Fi multicast lock (App/Platform/
// MulticastLock.cs) and Android's list of the phone's networks (App/Platform/AndroidNetworks.cs); its key is the online
// mode's, from Game.cloud_service() (Net's NetHost.CloudService, behind THE LIVE RELAY GATE as always), asked only while
// the Lan has none (lan.gd _identity).
// STEP 3: the LAN tab's side of Game (TabGame: Game.lan, lan_service(), the GameState, Game.session = lan),
// Game.session as the tab sets it (SetSession: a LanArenaSession, the arena's ISession over the Lan, put in
// Arena.GameSession with the match HUD's SessionHudLink over it), and the page PLAY WITHOUT INTERNET over a lobby
// (OpenPage: UI's LanPage in the lobby's popup stack, its Process in App's Pump; the social screens'
// SocialEnv.OpenOther("local") opens it through LobbyHooks.OpenLocal, which Install sets), let go when the lobby
// leaves (LobbyExit: lobby.gd's _exit_tree calls friends.on_lobby_exit(); here the Lobby scene's unload,
// SceneManager.sceneUnloaded, calls it), so a lobby that comes back after a match gets a new page whose START is
// enabled; the lobby's own START, while it is greyed (a match against the bot loading: Lobby.StartButton.Disabled, or
// the StartBusy hook when set), refuses a pairing too. The match starts with the lobby's match card (MatchCard:
// Lobby.LoadMatch(true), which goes on to the arena), its "1 VS 1 LOCAL" and the other player's name from the session
// (CardSession, given to Loading.Session while the LAN tab's session is Game.session).
// local_match() is `online and session is Lan`: GameState.Online (which the arena reads) and Game.session (the arena's
// Arena.GameSession), unless the Online or Session hook says otherwise.
// STEP 4: the voice's Game.lan and Game.session (NetVoice.GameLan and GameSession: the Lan's Cloud, and the LAN tab's
// session's), so the voice hub sends a PLAY WITHOUT INTERNET match's frames in its match room (net_voice.gd's "match"
// channel) and plays the other phone's.
// Hooks are set here, never in AppRoot (the lane rule); nothing is made before something asks for the Lan.
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>Game.lan_service(), Game.lan and Game.local_match() for PLAY WITHOUT INTERNET.</summary>
    public static class LanHooks
    {
        /// <summary>The object that gives the app's pause and resume to the Lan's Cloud (DontDestroyOnLoad while playing).</summary>
        public const string HostName = "WolfArena.Lan";

        static Lan lan;
        static Action<double> step;
        static LanAppEvents events;
        static LanArenaSession session;
        static LanPage page;
        static VisualElement pageHost;
        static Action<double> pageStep;
        static bool hearsScenes;
        static readonly Func<(string opponent, bool local)?> cardSession = CardSession;

        /// <summary>Game.lan: the Lan once something asked for it (LanService), else null.</summary>
        public static Lan Lan => lan;

        /// <summary>The object that hears the app for the Lan (null before the Lan is made).</summary>
        public static LanAppEvents Events => events;

        /// <summary>Game.online for local_match(): null reads GameState.Online (which the arena reads too).</summary>
        public static Func<bool> Online { get; set; }

        /// <summary>Game.session for local_match() (the online Cloud or a Lan's, or what holds it): null reads the
        /// arena's (Arena.GameSession: the session the LAN tab set, SetSession, or another the arena was given).</summary>
        public static Func<object> Session { get; set; }

        /// <summary>The Game autoload as the LAN tab reaches it (LanTab's ILanGame).</summary>
        public static readonly ILanGame TabGame = new LanGame();

        /// <summary>Game.session as the LAN tab set it (lobby_lan.gd _on_session: Game.session = lan): the Lan's session,
        /// null before.</summary>
        public static LanSession GameSession => session;

        /// <summary>The page PLAY WITHOUT INTERNET of the lobby it last opened over (null before, and once that lobby
        /// left).</summary>
        public static LanPage Page => page;

        /// <summary>lobby.start_btn.disabled of the lobby a page opens over (`host`): START pressed, a match against the
        /// bot loading, so a pairing that completes then is left (lobby_lan.gd _on_session). Null: the lobby's own START
        /// (LobbyStartBusy: a Lobby's StartButton.Disabled; a host that is no Lobby has no START).</summary>
        public static Func<VisualElement, bool> StartBusy { get; set; }

        /// <summary>The lobby's START of `host` greyed (lobby.start_btn.disabled): a Lobby's StartButton.Disabled.</summary>
        public static bool LobbyStartBusy(VisualElement host)
            => host is Lobby l && l.StartButton != null && l.StartButton.Disabled;

        /// <summary>Loading.start_match(lobby) (lobby_lan.gd _on_session): the match card over the lobby `host`, as every online
        /// match has it (Lobby.LoadMatch(true): Game.online kept, START greyed with LOADING; the card's frames are the
        /// lobby's), which loads the arena once it has been seen. False: `host` is no Lobby, nothing shows.</summary>
        public static bool MatchCard(VisualElement host)
        {
            if (!(host is Lobby l) || l.StartButton == null)
                return false;
            l.LoadMatch(true);
            return true;
        }

        /// <summary>
        /// The lobby's way to PLAY WITHOUT INTERNET (lobby_friends.gd open("local"): the social screens'
        /// SocialEnv.OpenOther("local") calls LobbyHooks.OpenLocal), set before the first scene. Sets a hook only:
        /// nothing is made before something asks for the Lan. Not as Godot (OWNER CHANGE 15 Dec): while
        /// LobbyRules.LAN_SHOWN is off the hook opens nothing (OpenLocal), as every other way to the page; OpenPage
        /// itself stays whole for the lane that turns it on (U3).
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Install()
        {
            LobbyHooks.OpenLocal = OpenLocal;
        }

        /// <summary>LobbyHooks.OpenLocal: the page over `lobby` (OpenPage), nothing while LobbyRules.LAN_SHOWN is off.</summary>
        static void OpenLocal(Lobby lobby)
        {
            if (!LobbyRules.LAN_SHOWN)
                return;
            OpenPage(lobby);
        }

        /// <summary>
        /// Game.lan_service(): the Lan, made on first use with the registered services (MakeLan), its Ready() run, its
        /// Process added to App's Pump. A service it needs that is not registered is an error of the app's start
        /// (Services.Get says which): Godot's autoloads always exist before the LAN tab opens.
        /// </summary>
        public static Lan LanService()
        {
            if (lan != null)
                return lan;
            var clock = Services.Get<IClock>();
            Lan made = MakeLan(new UnityLanNet(MulticastLock.Acquire, AndroidNetworks.List, clock), clock, Services.Get<IFileStore>(),
                Services.Get<GameState>(), Services.Get<IServerLink>(), Services.Get<ILog>());
            lan = made;
            made.Version = VersionFor(Application.version);
            HookVoice();
            made.Ready();
            step = made.Process;
            Pump.Add(step);
            if (events == null)
            {
                var host = new GameObject(HostName);
                if (Application.isPlaying)
                    UnityEngine.Object.DontDestroyOnLoad(host);
                events = host.AddComponent<LanAppEvents>();
            }
            events.Lan = made;
            return made;
        }

        /// <summary>lan.gd app_version() for this phone's app: `installed` (Application.version, the version name a player
        /// reads in the phone's list of apps) as the other phone shows it beside UPDATE NEEDED; one that no beacon takes
        /// (Lan.VersionText) gives the game's own (BuildInfo.Version).</summary>
        public static string VersionFor(string installed)
        {
            string v = Lan.VersionText(installed);
            return v != "" ? v : BuildInfo.Version;
        }

        /// <summary>Lan.new() as the game makes it: on `net`, its key the online mode's (Game.cloud_service()).</summary>
        public static Lan MakeLan(ILanNet net, IClock clock, IFileStore files, GameState game, IServerLink server, ILog log)
            => new Lan(net, clock, files, game, server, log, NetHost.CloudService);

        /// <summary>
        /// Game.session = lan (lobby_lan.gd _on_session): the next arena plays its 1 vs 1 over this Lan's session (null:
        /// none): Arena.GameSession is a LanArenaSession over the Lan, and the match HUD reads it (hud_net.gd's
        /// Game.session: a SessionHudLink over it, registered as the HUD's IHudNetLink; as Godot's Game.session, it
        /// stays until the next one), and so does the match card (CardSession).
        /// </summary>
        public static void SetSession(Lan lan)
        {
            session = lan != null ? new LanArenaSession(lan) : null;
            Arena.GameSession = session;
            if (session != null)
            {
                Services.Register<IHudNetLink>(new SessionHudLink(session));
                Loading.Session = cardSession;
            }
            HookVoice();
        }

        /// <summary>loading.gd _build_match's Game.session for the match card (Loading.Session): the other player's name, and
        /// that it is a Lan ("1 VS 1 LOCAL"); null once Game.session is no longer the LAN tab's.</summary>
        static (string opponent, bool local)? CardSession()
            => session != null && ReferenceEquals(Arena.GameSession, session)
                ? (GV.Str(session.Opponent.Get("name", "")), true)
                : ((string, bool)?)null;

        /// <summary>net_voice.gd's Game.lan and Game.session for the voice hub (NetVoice.GameLan, NetVoice.GameSession): the
        /// Lan's Cloud and the LAN tab's session's, read when the hub asks (null while there is none).</summary>
        static void HookVoice()
        {
            NetVoice.GameLan = LanCloud;
            NetVoice.GameSession = SessionCloud;
        }

        static Cloud LanCloud() => lan?.Cloud;

        static Cloud SessionCloud() => session?.Lan.Cloud;

        /// <summary>server_api.gd local_match_why() of the registered game server: why no match without internet may start
        /// now, "" when one may. ServerApi's own once it has one, else PaidGuard's.</summary>
        public static string LocalMatchWhy() => Services.TryGet(out ServerApi server) ? server.LocalMatchWhy() : "";

        /// <summary>
        /// server_api.gd local_match_why() (G1) over the paid challenge `paid` (ServerApi.Paid; `bound`: its match is this
        /// phone's, PaidBound) and the relay's rooms: seated in a paid room before its START, or its START gone and its
        /// result not in. A started one whose match never began and whose room this phone is out of (closed, left) holds
        /// nothing: Godot forgets it there and then (_forget_unplayed: nobody can play it from here, the server gives every
        /// fee back); the port's ServerApi keeps it until the next lobby.
        /// </summary>
        public static string LocalMatchWhy(GDict paid, bool bound, ICloudLink cloud)
        {
            if (paid == null || paid.IsEmpty() || Says(paid, "reported"))
                return "";
            if (!Says(paid, "started"))
                return LanTexts.PAID_ROOM;
            bool left = !bound && cloud != null && !cloud.InSession() && !cloud.SessionMulti
                && !ServerApi.PaidAlive(paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState) && !StartCame(paid, cloud);
            return left ? "" : LanTexts.PAID_WAIT;
        }

        static bool Says(GDict paid, string key) => paid.TryGetValue(key, out object v) && GV.Truthy(v);

        /// <summary>server_api.gd _start_came: the START of a paid room this phone joined came, its match is on its way.</summary>
        static bool StartCame(GDict paid, ICloudLink cloud)
        {
            string code = cloud.RoomStartedCode();
            return !string.IsNullOrEmpty(code) && paid.Get("role") is string role && role == "player"
                && paid.Get("code") is string of && of == code;
        }

        /// <summary>Game.local_match(): the match against another phone is on the local network.</summary>
        public static bool LocalMatch()
            => LocalMatch(Online != null ? Online() : Services.TryGet<GameState>(out var game) && game.Online,
                Session != null ? Session() : Arena.GameSession);

        /// <summary>`online and session is Lan`: `session` a Lan, a Lan's Cloud or a Lan's session.</summary>
        public static bool LocalMatch(bool online, object session)
            => online && (session is Lan || session is LanSession || (session is Cloud c && Lan.Of(c) != null));

        /// <summary>
        /// lobby_friends.gd open("local") over `host` (the lobby: its popup stack, CoinsFrame.For): the page made once
        /// for a lobby (as lobby_friends.gd makes its LobbyLan), its Process in App's Pump (the lobby's process, every
        /// frame), and opened. Its match start is LanMatchStart: the window closed, the lobby's match card (MatchCard; a
        /// host that is no Lobby: the arena at once); a pairing while the lobby's START is greyed is left (StartBusy, else
        /// LobbyStartBusy). The social screens' SocialEnv.OpenOther("local") calls it (LobbyHooks.OpenLocal: Install).
        /// </summary>
        public static LanPage OpenPage(VisualElement host)
        {
            if (page == null || pageHost != host)
            {
                LobbyExit();
                IPopupFrame frame = CoinsFrame.For(host);
                var start = new LanMatchStart(frame.CloseModal, Services.Get<ISceneFlow>(),
                    () => StartBusy != null ? StartBusy(host) : LobbyStartBusy(host), () => MatchCard(host));
                var tab = new LanTab(null, start, TabGame);
                page = new LanPage(frame, tab);
                pageHost = host;
                pageStep = page.Process;
                Pump.Add(pageStep);
                HearScenes();
            }
            lan?.Look();                 // (this phone's networks as they are now)
            page.Open();
            return page;
        }

        /// <summary>lobby.gd _exit_tree's friends.on_lobby_exit(): from the first page on, the scenes that leave are heard
        /// (SceneManager.sceneUnloaded), the Lobby scene's is the lobby's exit.</summary>
        static void HearScenes()
        {
            if (hearsScenes)
                return;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            hearsScenes = true;
        }

        static void OnSceneUnloaded(Scene scene) => SceneLeft(scene.name);

        /// <summary>A scene left (its name: SceneManager.sceneUnloaded): the Lobby scene's is the lobby leaving the tree
        /// (lobby.gd _exit_tree), so LobbyExit; any other changes nothing.</summary>
        public static void SceneLeft(string scene)
        {
            if (scene == SceneNames.Lobby)
                LobbyExit();
        }

        /// <summary>lobby_friends.gd on_lobby_exit's lan part: discovery stops, the tab no longer listens, the page's step
        /// leaves the Pump, and the page and its match start are let go (the next lobby gets its own, START enabled). The
        /// Lobby scene's unload calls it (SceneLeft).</summary>
        public static void LobbyExit()
        {
            if (page == null)
                return;
            page.OnLobbyExit();
            Pump.Remove(pageStep);
            page = null;
            pageHost = null;
            pageStep = null;
        }

        /// <summary>
        /// Tests only (with Services.Reset and Pump.ResetForTests): the Lan stopped (HOST and JOIN closed; a test that
        /// paired leaves the room first) and forgotten, its step out of the Pump, its object gone, the page and its step
        /// forgotten, the scenes no longer heard, Game.session (Arena.GameSession too while it is the LAN tab's), Online,
        /// Session and StartBusy unset (and the voice's Game.lan and Game.session, and the match card's session), at once.
        /// The next LanService makes a new Lan. LobbyHooks.OpenLocal stays (LobbyHooks.ResetForTests unsets it; Install
        /// sets it).
        /// </summary>
        public static void ResetForTests()
        {
            if (lan != null)
            {
                lan.Stop();
                Pump.Remove(step);
            }
            lan = null;
            step = null;
            if (events != null)
                UnityEngine.Object.DestroyImmediate(events.gameObject);
            events = null;
            if (pageStep != null)
                Pump.Remove(pageStep);
            page = null;
            pageHost = null;
            pageStep = null;
            if (hearsScenes)
                SceneManager.sceneUnloaded -= OnSceneUnloaded;
            hearsScenes = false;
            StartBusy = null;
            if (session != null && ReferenceEquals(Arena.GameSession, session))
                Arena.GameSession = null;
            if (Loading.Session == cardSession)
                Loading.Session = null;
            session = null;
            Online = null;
            Session = null;
            NetVoice.GameLan = null;
            NetVoice.GameSession = null;
        }
    }

    /// <summary>
    /// server_api.gd local_match_why() for a ServerApi without it (LanHooks.LocalMatchWhy's rule). An extension on purpose: C#
    /// takes a class's own method before one of these, so a ServerApi that has it (the paid rooms' lane, which also holds a
    /// challenge while its seat on the match server is asked for, whatever its room shows) is asked itself from then on.
    /// </summary>
    static class PaidGuard
    {
        public static string LocalMatchWhy(this ServerApi server) => LanHooks.LocalMatchWhy(server.Paid, server.PaidBound, server.Cloud);
    }

    /// <summary>The Game autoload as the LAN tab reaches it (LanTab's ILanGame): Game.lan and lan_service() (LanHooks),
    /// the registered GameState, Game.session = lan (LanHooks.SetSession), and the Server autoload's local_match_why()
    /// (LanHooks.LocalMatchWhy).</summary>
    sealed class LanGame : ILanGame
    {
        public Lan Lan => LanHooks.Lan;
        public Lan LanService() => LanHooks.LanService();
        public GameState State => Services.Get<GameState>();
        public void SetSession(Lan lan) => LanHooks.SetSession(lan);
        public string LocalMatchWhy() => LanHooks.LocalMatchWhy();
    }

    /// <summary>
    /// Game.session = lan as the arena and the match HUD read it (lobby_lan.gd _on_session): the duelnet lane's ISession
    /// over a Lan's Cloud. LanSession has every member of ISession under its name and signature (the lan lane's
    /// Net.Protocol cannot see the Game assembly), so this only declares the interface.
    /// </summary>
    public sealed class LanArenaSession : LanSession, ISession
    {
        public LanArenaSession(Lan lan) : base(lan)
        {
        }
    }

    /// <summary>
    /// cloud.gd _notification for the Lan's Cloud, from Unity's messages to this object: the app paused or resumed
    /// (NOTIFICATION_APPLICATION_PAUSED / _RESUMED). Godot sends those on Android and iOS only, so only a phone's pause
    /// reaches it: the away time a match measures from it, and (Unity only) HOST and JOIN closed meanwhile (Lan.PauseChanged).
    /// </summary>
    public sealed class LanAppEvents : MonoBehaviour
    {
        /// <summary>The Lan it speaks for (LanHooks.LanService sets it).</summary>
        public Lan Lan { get; internal set; }

        public void OnApplicationPause(bool paused)
        {
            if (Application.isMobilePlatform)
                Lan?.PauseChanged(paused);
        }
    }
}
