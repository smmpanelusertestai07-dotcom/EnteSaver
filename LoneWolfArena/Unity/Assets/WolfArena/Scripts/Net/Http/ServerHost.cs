// The engine half of the server lane's step of AppRoot.Start() (App/RegisterServer.cs calls Register with App's Pump):
// the game's HTTP (UnityHttp as IHttp) and Godot's autoload "Server" (scripts/server_api.gd at the pin 19eeff1:
// ServerApi as itself, for the pages, and as IServerLink, for Cloud), with server_api.gd _notification from the app's
// messages, and the game's DeviceRestore (scripts/device_restore.gd: Cloud's `restore` in Godot) as Core's IRestoreLink.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Net
{
    /// <summary>
    /// Starts the game's server services. Register is AppRoot's RegisterServer step, in Godot's autoload order after
    /// RegisterPlatform (IClock, ILog, IFileStore) and RegisterData (GameState): project.godot's [autoload] makes Guard
    /// and Game before Server, and server_api.gd uses them. UnityHttp is the game's IHttp; ServerApi is made with those
    /// services (Start). Both run in App's Pump (`pumpAdd`), ServerApi's Process first: Godot processes the Server node
    /// before its HTTPRequest children (tree order), so a frame runs server_api.gd _process (PROCESS_MODE_ALWAYS:
    /// every frame, paused or not), then hands over the answers that came (request_completed), then the time limits.
    /// An object of its own (HostName, as long as the app) gives ServerApi the app's focus, pause and quit
    /// (_notification). Without the platform's services ServerApi is not made (WaitingLine in the log): nothing would
    /// sign, count time or keep a file. ServerApi's Cloud (server_api.gd _cloud(): Game.cloud) is set by whoever makes
    /// Cloud (RegisterNet: Cloud is made lazily). With ServerApi comes the game's DeviceRestore (Start): Core's
    /// IRestoreLink, which RegisterNet gives to Cloud (Cloud.Restore; in Godot each Cloud makes its own,
    /// `var restore := DeviceRestore.new()`, and only the online service's does anything), and itself for the screens
    /// (the login's and the lobby's WELCOME BACK: Notice; DELETE MY DATA: Forget). Cloud ticks it (cloud.gd
    /// _tick_identity: restore.tick), so it is no step of the frame loop.
    /// </summary>
    public static class ServerHost
    {
        /// <summary>The object that hears the app for ServerApi (DontDestroyOnLoad while playing).</summary>
        public const string HostName = "WolfArena.Server";

        static ServerAppEvents events;

        /// <summary>The object that gives the app's focus, pause and quit to ServerApi (null before Start).</summary>
        public static ServerAppEvents Events => events;

        /// <summary>The log line of a ServerApi that is not made: `missing` names the services not registered.</summary>
        public static string WaitingLine(string missing)
        {
            return "WolfArena: server: ServerApi not started: no " + missing + " registered yet (RegisterPlatform, RegisterData)";
        }

        /// <summary>
        /// AppRoot's RegisterServer: UnityHttp as IHttp, then ServerApi with the platform's services (Start); then
        /// UnityHttp's Process into the frame loop (`pumpAdd`: App's Pump.Add; `pumpRemove`: Pump.Remove), after
        /// ServerApi's.
        /// </summary>
        public static void Register(Action<Action<double>> pumpAdd, Action<Action<double>> pumpRemove)
        {
            var http = new UnityHttp();
            Services.Register<IHttp>(http);
            var missing = new List<string>();
            if (!Services.TryGet(out IClock clock))
                missing.Add(nameof(IClock));
            if (!Services.TryGet(out ILog log))
                missing.Add(nameof(ILog));
            if (!Services.TryGet(out IFileStore files))
                missing.Add(nameof(IFileStore));
            if (!Services.TryGet(out GameState game))
                missing.Add(nameof(GameState));
            if (missing.Count > 0)
                Debug.Log(WaitingLine(string.Join(", ", missing)));
            else
                Start(http, clock, files, game, log, pumpAdd, pumpRemove);
            pumpAdd(http.Process);
        }

        /// <summary>
        /// Makes the game's ServerApi over `http`, registers it (as itself and as IServerLink), puts its Process in the
        /// frame loop in place of the one registered before (if any) and gives it the app's messages. Returns it. Its
        /// CurrentSceneId (Godot's current_scene.get_instance_id(): the lobby a paid match started from, forgotten once
        /// another lobby shows) is the active scene's handle, a new one each time a scene is loaded. Then the game's
        /// DeviceRestore over it (StartRestore).
        /// </summary>
        public static ServerApi Start(IHttp http, IClock clock, IFileStore files, GameState game, ILog log,
            Action<Action<double>> pumpAdd, Action<Action<double>> pumpRemove)
        {
            var api = new ServerApi(http, clock, files, game, log) { CurrentSceneId = ActiveSceneId };
            if (Services.TryGet(out ServerApi before))
                pumpRemove(before.Process);
            Services.Register(api);
            Services.Register<IServerLink>(api);
            pumpAdd(api.Process);
            if (events == null)
            {
                var host = new GameObject(HostName);
                if (Application.isPlaying)
                    UnityEngine.Object.DontDestroyOnLoad(host);
                events = host.AddComponent<ServerAppEvents>();
            }
            events.Api = api;
            StartRestore(api, clock, files, game, log);
            return api;
        }

        /// <summary>
        /// The game's DeviceRestore (device_restore.gd _init(id, api) with Godot's autoloads given: ServerApi as its
        /// server, GameState as Game, the platform's files, clock and log), registered as Core's IRestoreLink and as
        /// itself, in place of the one registered before (if any). The phone's id comes from the registered IPlatform
        /// when it is first needed (phone_id: OS.get_unique_id(), the raw ANDROID_ID); none registered (the Editor, a
        /// desktop): off, as Godot's on a desktop. Its calls leave only where ServerApi's may (ServerConfig.MaySend:
        /// LiveWrites, a const false, or a test server). Returns it.
        /// </summary>
        public static DeviceRestore StartRestore(ServerApi api, IClock clock, IFileStore files, GameState game, ILog log)
        {
            Services.TryGet(out IPlatform platform);
            var restore = new DeviceRestore(api, game, files, clock, log, platform);
            Services.Register(restore);
            Services.Register<IRestoreLink>(restore);
            return restore;
        }

        /// <summary>The active scene's handle (ServerApi.CurrentSceneId): Unity's id of a loaded scene, a new one each
        /// time a scene is loaded (an EntityId: unique in the run), through its int conversion.</summary>
        public static long ActiveSceneId() => (int)SceneManager.GetActiveScene().handle;

        /// <summary>
        /// Tests only (with Services.Reset, Pump.ResetForTests and AppRoot.ResetForTests): drops the calls out of the
        /// registered UnityHttp (no answers), the registered restore's work (a key derivation still running is waited
        /// for: no worker thread outlives the test) and the object that hears the app, at once.
        /// </summary>
        public static void ResetForTests()
        {
            if (Services.TryGet(out IHttp http) && http is UnityHttp unity)
                unity.AbortAll();
            if (Services.TryGet(out DeviceRestore restore))
                restore.Reset();
            if (events != null)
                UnityEngine.Object.DestroyImmediate(events.gameObject);
            events = null;
        }
    }

    /// <summary>
    /// server_api.gd _notification for the game's ServerApi, from Unity's messages to this object:
    /// APPLICATION_FOCUS_OUT / _PAUSED and _FOCUS_IN / _RESUMED (FocusChanged: the lobby's calls only with the focus),
    /// WM_CLOSE_REQUEST (CloseRequested: a paid challenge not started yet is called off, best effort) as the app quits.
    /// </summary>
    public sealed class ServerAppEvents : MonoBehaviour
    {
        /// <summary>The ServerApi it speaks for (ServerHost.Start sets it).</summary>
        public ServerApi Api { get; internal set; }

        public void OnApplicationFocus(bool hasFocus) => Api?.FocusChanged(hasFocus);

        public void OnApplicationPause(bool paused) => Api?.FocusChanged(!paused);

        public void OnApplicationQuit() => Api?.CloseRequested();
    }
}
