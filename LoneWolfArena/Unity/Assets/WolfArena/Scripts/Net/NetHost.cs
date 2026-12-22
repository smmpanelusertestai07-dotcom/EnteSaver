// Relay lane, STEP 2e: the engine half of the relay lane's step of AppRoot.Start() (App/RegisterNet.cs calls Register
// with App's Pump): the game's sockets (NetFactory as INetFactory) and Godot's Game.cloud_service() (autoload/game.gd
// at the pin 19eeff1: "The online service (made on first use; it outlives scene changes)"): the Cloud is made the
// first time something asks for it (CloudService), with the platform's services, the game's server (IServerLink),
// DeviceRestore (IRestoreLink) once the server lane registers it, and THE LIVE RELAY GATE (PLAN 2.6) between it and
// its sockets. Held to that by NetHostTests (Tests/Net/Transport), the gate itself by CloudConnectionTests, the sockets
// by UnityWebSocketPeerTests and the whole way to a relay by RelayEndToEndTests (tests/mqtt_mock.gd on this machine).
// STEP 3d: the game's NetVoice (net_voice.gd's hub(): made on first use, for the app's whole life; cloud.gd's _ready
// asks for it, so the Cloud's making makes it too): VoiceService, with Unity's microphone and players (Voice/
// UnityVoiceIo), its Process in App's Pump after the Cloud's, the app's pause, focus and end from its object.
// Social lane: the Cloud's making installs the social classes' links (Net.Protocol/Rooms/SocialLinks.cs: what
// net_rooms.gd, net_group.gd, net_chat.gd and net_match.gd read of Game); ResetForTests takes them back.
// The usec lane: Register also registers the phone's key store for the account key (AndroidKeys.Register: on an Android
// phone only; IdentityKeys' switch decides whether a new account uses it).
// Register also lets an Android phone's own system make a new account's RSA key (AndroidRsa.Register: GCrypto.KeyMaker;
// the game's own code makes it everywhere else, and when the phone's system does not).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Net
{
    /// <summary>
    /// The game's Cloud (scripts/cloud.gd), made lazily as Game.cloud_service() makes it, and its sockets. Register is
    /// AppRoot's RegisterNet step (after RegisterPlatform, RegisterData and RegisterServer: the services the Cloud is
    /// made with); CloudService() is Game.cloud_service() and Cloud is Game.cloud (null until then). The Cloud made:
    ///   - talks to the relay through LiveRelayGate(the registered INetFactory, ServerConfig.LiveWrites): while live
    ///     writes are off (every dev and test build) RELAY_URL is never opened, only a test relay (LW_MQTT_URL, read
    ///     in the Editor only: cloud.gd relay_url; without it the Editor's relay is RelayConfig.DeadUrl, a port of
    ///     this machine where nothing listens);
    ///   - gets the registered IRestoreLink as Restore (cloud.gd's `restore := DeviceRestore.new()`), if there is one;
    ///   - is the registered ServerApi's Cloud when it has none (server_api.gd _cloud(): Game.cloud), and is
    ///     registered as itself and as ICloudLink (Services.TryGet&lt;Cloud&gt; is Godot's `Game.cloud != null`);
    ///   - runs: its Ready() (the node's _ready) at once, its Process in App's Pump from then on (the node's _process,
    ///     every frame from the next), and the app's pause and resume reach its PauseChanged (cloud.gd _notification:
    ///     NOTIFICATION_APPLICATION_PAUSED / _RESUMED, which Godot sends on Android and iOS only);
    ///   - makes the game's NetVoice if nothing did yet (cloud.gd _ready: NetVoice.hub()): VoiceService.
    /// </summary>
    public static class NetHost
    {
        /// <summary>The object that gives the app's pause and resume to the Cloud (DontDestroyOnLoad while playing).</summary>
        public const string HostName = "WolfArena.Cloud";
        /// <summary>The voice's object: its players under it, the app's events to NetVoice (DontDestroyOnLoad while
        /// playing; net_voice.gd's "NetVoiceHub" under the tree's root).</summary>
        public const string VoiceHostName = "WolfArena.Voice";

        static Action<Action<double>> pumpAdd;
        static Cloud cloud;
        static CloudAppEvents events;
        static NetVoice voice;
        static VoiceAppEvents voiceEvents;

        /// <summary>Game.cloud: the Cloud once something asked for it (CloudService), else null.</summary>
        public static Cloud Cloud => cloud;

        /// <summary>The object that hears the app for the Cloud (null before the Cloud is made).</summary>
        public static CloudAppEvents Events => events;

        /// <summary>NetVoice.hub() once something asked for it (VoiceService), else null.</summary>
        public static NetVoice Voice => voice;

        /// <summary>The voice's object's events (null before the voice is made).</summary>
        public static VoiceAppEvents VoiceEvents => voiceEvents;

        /// <summary>AppRoot's RegisterNet: NetFactory as the game's INetFactory; the Cloud's Process goes into the frame
        /// loop through `pumpAdd` (App's Pump.Add) when the Cloud is made.</summary>
        public static void Register(Action<Action<double>> pumpAdd)
        {
            Services.Register<INetFactory>(new NetFactory());
            NetHost.pumpAdd = pumpAdd;
            AndroidKeys.Register();                       // (the usec lane: an Android phone's key store, IIdentityKeystore)
            AndroidRsa.Register();                        // (an Android phone's RSA key generator: a new player's ID in no time)
        }

        /// <summary>
        /// Game.cloud_service(): the Cloud, made on first use with the registered services (MakeCloud). A service it
        /// needs that is not registered is an error of the app's start (Services.Get says which): Godot's autoloads
        /// Guard, Game and Server always exist before anything asks for the Cloud.
        /// </summary>
        public static Cloud CloudService()
        {
            if (cloud != null)
                return cloud;
            var log = Services.Get<ILog>();
            Cloud made = MakeCloud(Services.Get<INetFactory>(), Services.Get<IClock>(), Services.Get<IFileStore>(),
                Services.Get<GameState>(), Services.Get<IServerLink>(), log);
            if (Services.TryGet(out IRestoreLink restore))
                made.Restore = restore;
            cloud = made;
            SocialLinks.Install(Services.Get<GameState>(), () => cloud, () => UnityEngine.Time.frameCount);   // (the social classes' Game and Engine.get_process_frames(); social lane)
            Services.Register(made);
            Services.Register<ICloudLink>(made);
            if (Services.TryGet(out ServerApi api) && api.Cloud == null)
                api.Cloud = made;
            made.Ready();
            pumpAdd?.Invoke(made.Process);
            VoiceService();                               // (cloud.gd _ready: NetVoice.hub())
            if (events == null)
            {
                var host = new GameObject(HostName);
                if (Application.isPlaying)
                    UnityEngine.Object.DontDestroyOnLoad(host);
                events = host.AddComponent<CloudAppEvents>();
            }
            events.Cloud = made;
            return made;
        }

        /// <summary>
        /// NetVoice.hub(): the game's one NetVoice, made on first use with the registered GameState, IClock, ILog and
        /// IPlatform (none: not a phone, as Godot's desktops) and Unity's microphone and players (UnityVoiceIo, its
        /// players under the object VoiceHostName at the Voice bus's volume, NetVoice.VoiceGain); NetVoice.Hub is it,
        /// Game.cloud is NetHost.Cloud (null until made). It runs: Ready (_ready: the MIC TEST's player, a saved MIC
        /// MODE checked) at once, its Process in App's Pump from then on, the app's pause (a phone's), focus and end
        /// through VoiceAppEvents. A service it needs that is not registered is an error of the app's start.
        /// </summary>
        public static NetVoice VoiceService()
        {
            if (voice != null)
                return voice;
            var game = Services.Get<GameState>();
            var clock = Services.Get<IClock>();
            var log = Services.Get<ILog>();
            Services.TryGet(out IPlatform platform);
            var host = new GameObject(VoiceHostName);
            if (Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(host);
            var io = new UnityVoiceIo(host.transform, () => NetVoice.VoiceGain(game));
            var made = new NetVoice(game, platform, clock, log, io, () => cloud);
            voiceEvents = host.AddComponent<VoiceAppEvents>();
            voiceEvents.Voice = made;
            voiceEvents.Io = io;
            voice = made;
            NetVoice.Hub = made;
            made.Ready();
            pumpAdd?.Invoke(made.Process);
            return made;
        }

        /// <summary>
        /// A Cloud as the game makes it: its sockets from `sockets` through THE LIVE RELAY GATE with
        /// ServerConfig.LiveWrites (PLAN 2.6: a dev or test build never logs in to the live relay: each login there
        /// costs one of the accounts the live server allows). CloudService makes the game's with it; the end-to-end
        /// tests make theirs with it too.
        /// </summary>
        public static Cloud MakeCloud(INetFactory sockets, IClock clock, IFileStore files, GameState game, IServerLink server, ILog log)
        {
            bool liveWrites = ServerConfig.LiveWrites;
            return new Cloud(new LiveRelayGate(sockets, liveWrites, log), clock, files, game, server, log);
        }

        /// <summary>
        /// Tests only (with Services.Reset and Pump.ResetForTests): forgets the Cloud (a test that opened a link stops
        /// it first: StopLobby), the NetVoice (out of the tree: its microphone stopped; NetVoice.Hub none) and the
        /// objects that hear the app, at once. The next CloudService makes a new Cloud, the next VoiceService a new
        /// NetVoice.
        /// </summary>
        public static void ResetForTests()
        {
            cloud = null;
            SocialLinks.Uninstall();
            pumpAdd = null;
            if (events != null)
                UnityEngine.Object.DestroyImmediate(events.gameObject);
            events = null;
            voice?.ExitTree();
            voice = null;
            NetVoice.ResetForTests();
            if (voiceEvents != null)
            {
                voiceEvents.Io?.MicStop();
                UnityEngine.Object.DestroyImmediate(voiceEvents.gameObject);
            }
            voiceEvents = null;
        }
    }

    /// <summary>
    /// cloud.gd _notification for the game's Cloud, from Unity's messages to this object: the app paused or resumed
    /// (NOTIFICATION_APPLICATION_PAUSED / _RESUMED). Godot sends those on Android and iOS only (the Editor and a desktop
    /// build lose the focus instead), so only a phone's pause reaches the Cloud.
    /// </summary>
    public sealed class CloudAppEvents : MonoBehaviour
    {
        /// <summary>The Cloud it speaks for (NetHost.CloudService sets it).</summary>
        public Cloud Cloud { get; internal set; }

        public void OnApplicationPause(bool paused)
        {
            if (Application.isMobilePlatform)
                Cloud?.PauseChanged(paused);
        }
    }
}
