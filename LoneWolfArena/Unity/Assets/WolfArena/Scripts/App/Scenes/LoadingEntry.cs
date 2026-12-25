using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The Loading scene's entry (PLAN 2.3; scenes/loading.tscn, whose root is loading.gd: the Godot game's main
    /// scene, where the bootstrap hands over once a scene flow is registered). It builds the BOOT screen (WolfArena.UI
    /// Loading) in the scene's UIDocument, with the studio mark on top (IntroSting: a tap on it reaches it through
    /// the document's panel), starts the boot loads (BootLoads) and runs the screen each frame (the mark's frame
    /// with it), with Android back; the screen goes on through ISceneFlow (SceneFlow.GotoLogin: the login or the
    /// lobby), once the carry-over error, if one is up, is closed; what the start does behind it is StartWatch's. The scene's Main
    /// Camera clears to the project's
    /// near-black clear colour (the screen covers it).
    /// </summary>
    public sealed class LoadingEntry : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Reg() => SceneEntry.Register<LoadingEntry>(SceneNames.Loading);

        /// <summary>The scene's UI.</summary>
        public UIDocument Document { get; private set; }

        /// <summary>The boot screen.</summary>
        public Loading View { get; private set; }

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
            View = new Loading { WarmUp = StartWatch.Begin };
            Document.rootVisualElement.Add(View);
            View.Ready(new BootLoads(), UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height)));
        }

        // Android back first (the back button is KeyCode.Escape: Godot's NOTIFICATION_WM_GO_BACK_REQUEST, which
        // skips the studio mark while it plays, then closes the carry-over error), then Godot's process delta: the
        // frame's real time (the boot runs at time scale 1; Unity's deltaTime is capped at the maximum delta time,
        // Godot's is not).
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
