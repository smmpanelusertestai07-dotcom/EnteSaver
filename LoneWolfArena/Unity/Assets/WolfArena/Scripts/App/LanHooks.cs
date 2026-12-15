// The lan lane, STEP 2: Assets/WolfArena/Scripts/App/LanHooks.cs. Godot's Game.lan_service() and Game.local_match()
// (autoload/game.gd at main b2353d6): PLAY WITHOUT INTERNET's Lan (scripts/lan.gd) is made the first time something
// asks for it (the LAN tab, lobby_lan.gd: STEP 3) and outlives scene changes, as the Game autoload's child does: its
// Ready() at once (the node's _ready), its Process in App's Pump from then on (the node's _process, every frame from
// the next), and the app's pause and resume reach its Cloud (cloud.gd _notification, which a Lan inherits; Godot sends
// them on Android and iOS only) from its object. Its sockets are the game's (Net's UnityLanNet: UnityUdpPeer,
// UnityTcpPeer, UnityTcpServer and this phone's addresses) with Android's Wi-Fi multicast lock (App/Platform/
// MulticastLock.cs); its key is the online mode's, from Game.cloud_service() (Net's NetHost.CloudService, behind THE
// LIVE RELAY GATE as always), asked only while the Lan has none (lan.gd _identity).
// local_match() is `online and session is Lan`. Game.online and Game.session are the duelnet lane's (the arena's
// session over its ISession: TODO(duelnet), it sets Online and Session here); until then no match is local.
// Hooks are set here, never in AppRoot (the lane rule); nothing is made before something asks for the Lan.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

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

        /// <summary>Game.lan: the Lan once something asked for it (LanService), else null.</summary>
        public static Lan Lan => lan;

        /// <summary>The object that hears the app for the Lan (null before the Lan is made).</summary>
        public static LanAppEvents Events => events;

        /// <summary>Game.online: the next arena run is a match against another phone. TODO(duelnet): the arena's.</summary>
        public static Func<bool> Online { get; set; }

        /// <summary>Game.session: the session that connected the two phones (the online Cloud or a Lan's, or what holds
        /// it). TODO(duelnet): the arena's.</summary>
        public static Func<object> Session { get; set; }

        /// <summary>
        /// Game.lan_service(): the Lan, made on first use with the registered services (MakeLan), its Ready() run, its
        /// Process added to App's Pump. A service it needs that is not registered is an error of the app's start
        /// (Services.Get says which): Godot's autoloads always exist before the LAN tab opens.
        /// </summary>
        public static Lan LanService()
        {
            if (lan != null)
                return lan;
            Lan made = MakeLan(new UnityLanNet(MulticastLock.Acquire), Services.Get<IClock>(), Services.Get<IFileStore>(),
                Services.Get<GameState>(), Services.Get<IServerLink>(), Services.Get<ILog>());
            lan = made;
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

        /// <summary>Lan.new() as the game makes it: on `net`, its key the online mode's (Game.cloud_service()).</summary>
        public static Lan MakeLan(ILanNet net, IClock clock, IFileStore files, GameState game, IServerLink server, ILog log)
            => new Lan(net, clock, files, game, server, log, NetHost.CloudService);

        /// <summary>Game.local_match(): the match against another phone is on the local network.</summary>
        public static bool LocalMatch() => LocalMatch(Online != null && Online(), Session?.Invoke());

        /// <summary>`online and session is Lan`: `session` a Lan, or a Lan's Cloud.</summary>
        public static bool LocalMatch(bool online, object session)
            => online && (session is Lan || (session is Cloud c && Lan.Of(c) != null));

        /// <summary>
        /// Tests only (with Services.Reset and Pump.ResetForTests): the Lan stopped (HOST and JOIN closed; a test that
        /// paired leaves the room first) and forgotten, its step out of the Pump, its object gone, Online and Session
        /// unset, at once. The next LanService makes a new Lan.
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
            Online = null;
            Session = null;
        }
    }

    /// <summary>
    /// cloud.gd _notification for the Lan's Cloud, from Unity's messages to this object: the app paused or resumed
    /// (NOTIFICATION_APPLICATION_PAUSED / _RESUMED). Godot sends those on Android and iOS only, so only a phone's pause
    /// reaches it (the away time a match measures from it).
    /// </summary>
    public sealed class LanAppEvents : MonoBehaviour
    {
        /// <summary>The Lan it speaks for (LanHooks.LanService sets it).</summary>
        public Lan Lan { get; internal set; }

        public void OnApplicationPause(bool paused)
        {
            if (Application.isMobilePlatform)
                Lan?.Cloud.PauseChanged(paused);
        }
    }
}
