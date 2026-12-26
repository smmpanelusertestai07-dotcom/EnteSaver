using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The Login scene's entry (PLAN 2.3; scenes/login.tscn, whose root is login.gd). It builds the guest login
    /// (WolfArena.UI Login) in the scene's UIDocument for the canvas the screen has and runs it each frame, with
    /// Android back (the popups, the quit dialog). LOADING opens this scene through ISceneFlow (SceneFlow.GotoLogin:
    /// a new player, once the lobby is in too: GameScenes.WayOnFromLoading). The scene's Main Camera clears to the
    /// project's near-black clear colour (the screen covers it).
    /// </summary>
    public sealed class LoginEntry : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Reg() => SceneEntry.Register<LoginEntry>(SceneNames.Login);

        /// <summary>The scene's UI.</summary>
        public UIDocument Document { get; private set; }

        /// <summary>The guest login.</summary>
        public Login View { get; private set; }

        // In Start, not Awake: SceneEntry adds this component in its own Awake, when the scene's camera may not be
        // enabled yet (Camera.main would miss it); Start still runs before the scene's first frame is drawn.
        void Start()
        {
            var camera = Camera.main;
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Palette.ClearColor;
            }
            Document = UiRoot.Create(this);
            View = new Login { CloudService = CloudService };
            Document.rootVisualElement.Add(View);
            View.Ready(UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height)));
            FirstMoment.OnPage(this);
        }

        /// <summary>Game.cloud_service() for the page: on a first start the login is the first thing that needs the game's
        /// Cloud (the player ID, and what this phone had before a reinstall). None without the app's network step
        /// (RegisterNet: a test's scene).</summary>
        static Cloud CloudService() => Services.TryGet(out INetFactory _) ? NetHost.CloudService() : null;

        // Android back first (KeyCode.Escape: Godot's NOTIFICATION_WM_GO_BACK_REQUEST), then the frame (Godot's
        // process delta: the frame's real time; the scene flow sets the time scale back to 1 on its way here).
        void Update()
        {
            if (View == null)
                return;
            if (Input.GetKeyDown(KeyCode.Escape))
                View.GoBack();
            View.Process(Time.unscaledDeltaTime);
        }
    }
}
