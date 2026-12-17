// CONTRACT: Assets/WolfArena/Scripts/App/AppRoot.cs
// Committed in core's pre-branch commit (PLAN 6) with Bootstrap calling AppRoot.Start() first thing in Awake;
// owned by the foundation lane afterwards. Each lane adds ONE file with its partial step. Assembly WolfArena.App.
// The composition root: Bootstrap calls AppRoot.Start() once; it registers the services in Godot's autoload
// order (Guard, Game, Server, Audio, Keyboard; Cloud is made lazily as Game.cloud_service() does), then the
// rest. A lane implements its step in its own file (App/Register<Lane>.cs: `static partial void
// RegisterData() { ... }`); a step nobody implements yet is simply skipped (C# partial methods).
using System.Globalization;
using System.Threading;

namespace WolfArena.App
{
    public static partial class AppRoot
    {
        static bool started;

        public static void Start()
        {
            if (started) return;
            started = true;
            // Godot's number and text rules never follow the phone's language (a comma decimal separator
            // would break JSON, signatures and the player id): the whole app runs in the invariant culture.
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
            Pump.Ensure();
            RegisterPlatform();     // data:   IClock, ILog, IFileStore, IPlatform (Android JNI), the first-run
                                    //         snapshot of the Godot files (PLAN 2.5 rule a) before anything writes
            RegisterMobile();       // mobile: IPhoneLife, IPhoneControls (the phone's pause, network, calls, heat)
            RegisterData();         // data:   Guard, GameState (loads the Godot files; quarantine, never overwrite)
            RegisterServer();       // server: IHttp (UnityHttp), ServerApi (IServerLink), DeviceRestore (IRestoreLink)
            RegisterNet();          // relay:  INetFactory, Cloud (lazy, like Game.cloud_service(); gets IServerLink
                                    //         and IRestoreLink from Services)
            RegisterAudio();        // data:   IAudio
            RegisterUi();           // ui:     IUiFonts, ISceneFlow, keyboard lift
            RegisterWorld();        // world:  graphics levels, shader warm-up
        }

        /// Tests only: lets an EditMode / PlayMode test start the app again (with Services.Reset and Pump.ResetForTests).
        /// The phone's host goes too (mobile: no earlier start's clock or listener survives into the next test).
        public static void ResetForTests()
        {
            started = false;
            PhoneHost.ResetForTests();
        }

        static partial void RegisterPlatform();
        static partial void RegisterMobile();
        static partial void RegisterData();
        static partial void RegisterServer();
        static partial void RegisterNet();
        static partial void RegisterAudio();
        static partial void RegisterUi();
        static partial void RegisterWorld();
    }
}
