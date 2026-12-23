using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The HudEditor scene's entry (scenes/hud_editor.tscn, whose root is the Control "HudEditor" running
    /// scripts/hud_editor.gd): the custom HUD editor (WolfArena.UI HudEditor) in the scene's UIDocument for the canvas
    /// the screen has, with Android back (BACK: a second one discards unsaved changes, then the lobby). The settings'
    /// CUSTOM opens this scene from the lobby (ISceneFlow.GotoHudEditor: Game.goto_hud_editor, the time running). The
    /// HUD that shows the widgets is HudEditor.NewHud's (its objects under this entry). The scene's Main Camera clears to
    /// the project's near-black clear colour (the editor's backdrop covers it).
    /// </summary>
    public sealed class HudEditorEntry : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Reg() => SceneEntry.Register<HudEditorEntry>(SceneNames.HudEditor);

        /// <summary>The scene's UI.</summary>
        public UIDocument Document { get; private set; }

        /// <summary>The editor.</summary>
        public HudEditor View { get; private set; }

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
            View = new HudEditor();
            Document.rootVisualElement.Add(View);
            View.Ready(UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height)), transform);
            FirstMoment.OnPage(this);
        }

        // Android back (KeyCode.Escape: Godot's NOTIFICATION_WM_GO_BACK_REQUEST). The editor has no frame work of its own
        // (the HUD draws itself each frame).
        void Update()
        {
            if (View != null && Input.GetKeyDown(KeyCode.Escape))
                View.GoBack();
        }
    }
}
