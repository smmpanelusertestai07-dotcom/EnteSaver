using System;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The Lobby scene's entry (scenes/lobby.tscn, whose root is lobby.gd): it builds the lobby's 3D stage (LobbyStage:
    /// the sky, the floor, the podium, the yard, the motes, the hero and his lights, seen by the scene's Main Camera; the
    /// motes follow the graphics settings, as lobby.gd's _apply_quality on settings_changed) and its screen (WolfArena.UI Lobby)
    /// in the scene's UIDocument for the canvas the screen has, and runs it each frame: Android back (the popups, the
    /// TEAM box, the quit question) and lobby.gd _input's drag that turns the hero (only in the drag zone round him,
    /// with nothing open over the lobby). LOADING and the login open this scene through ISceneFlow (SceneFlow.GotoLogin
    /// and GotoLobby: GameScenes); START goes on to the arena (the match card, then SceneFlow.GotoArena).
    /// </summary>
    public sealed class LobbyEntry : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Reg() => SceneEntry.Register<LobbyEntry>(SceneNames.Lobby);

        /// <summary>The scene's UI.</summary>
        public UIDocument Document { get; private set; }

        /// <summary>The lobby's screen.</summary>
        public Lobby View { get; private set; }

        /// <summary>The lobby's 3D stage.</summary>
        public LobbyStage Stage { get; private set; }

        /// <summary>lobby.gd STAGE_QUALITY's 3D scale per graphics level (LOW 0.85, else 1.0: "the stage [...] is a little
        /// lighter than the arena, so each level gets a bit more than in a match").</summary>
        public static readonly ReadOnlyCollection<float> STAGE_SCALE_3D = Array.AsReadOnly(new[] { 0.85f, 1f, 1f, 1f });

        GameState watched;          // the GameState whose settings_changed the stage follows
        (int level, bool effects)? qualityOn;      // the graphics level and VISUAL EFFECTS ApplyQuality last set
        int dragId = NONE;          // the touch (or the mouse: MOUSE) that turns the hero, NONE when none
        Vector2 dragLast;

        const int NONE = -1;
        const int MOUSE = 1000;

        // In Start, not Awake: SceneEntry adds this component in its own Awake, when the scene's camera may not be
        // enabled yet (Camera.main would miss it); Start still runs before the scene's first frame is drawn.
        void Start()
        {
            var camera = Camera.main;
            if (camera == null)
                camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            string bundle = "";
            if (Services.TryGet<GameState>(out var game))
            {
                bundle = GV.Str(game.Profile.Get("bundle", ""));
                watched = game;
                game.SettingsChanged += ApplyQuality;        // lobby.gd: settings_changed -> _apply_quality
            }
            Stage = LobbyStage.Build(transform, camera, bundle, Graphics(), Effects());
            ApplyQuality();
            Document = UiRoot.Create(this);
            View = new Lobby();
            Document.rootVisualElement.Add(View);
            View.Ready(UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height)));
        }

        // Android back first (KeyCode.Escape: Godot's NOTIFICATION_WM_GO_BACK_REQUEST), the drag, then the frame (Godot's
        // process delta: the frame's real time; the scene flow sets the time scale back to 1 on its way here).
        void Update()
        {
            if (View == null)
                return;
            if (Input.GetKeyDown(KeyCode.Escape))
                View.GoBack();
            Drag();
            View.Process(Time.unscaledDeltaTime);
        }

        void OnDestroy()
        {
            if (watched != null)
                watched.SettingsChanged -= ApplyQuality;
            watched = null;
            Stage?.Dispose();
        }

        /// <summary>The settings' graphics level and VISUAL EFFECTS (a new install's until AppRoot registers the
        /// GameState: Arena.Setting).</summary>
        static int Graphics() => (int)GV.Int(Game.Arena.Setting("graphics"));

        static bool Effects() => GV.Truthy(Game.Arena.Setting("visual_effects"));

        /// <summary>
        /// lobby.gd _apply_quality (at the start and on settings_changed), when the graphics level or VISUAL EFFECTS
        /// changed (another save leaves the governor's measurements alone, as Arena.ApplyGraphics): the level's Unity
        /// quality level (its URP asset: its MSAA), the stage's 3D scale (STAGE_SCALE_3D as GraphicsLevels.Scale3D),
        /// the hero's glow and the motes (LobbyStage.SetQuality), then PerfGovernor.Attach with no dynamic resolution: "The stage's
        /// PerfGovernor only measures the phone for AUTO graphics". Not here: the stage's own MSAA steps (MEDIUM 2x,
        /// EXTREME 4x) and FXAA at LOW (URP's camera data: this assembly has no URP reference) and the key light's
        /// shadow (LobbyStage.BuildLights).
        /// </summary>
        void ApplyQuality()
        {
            int g = Mathf.Clamp(Graphics(), 0, STAGE_SCALE_3D.Count - 1);
            bool effects = Effects();
            if (qualityOn.HasValue && qualityOn.Value.level == g && qualityOn.Value.effects == effects)
                return;
            qualityOn = (g, effects);
            QualitySettings.SetQualityLevel(g, true);
            float scale = STAGE_SCALE_3D[g];
            GraphicsLevels.Scale3D = scale;
            Stage?.SetQuality(g, effects);
            PerfGovernor.Attach(gameObject, scale, false);
        }

        /// <summary>lobby.gd _input: a touch that starts in the drag zone (_in_drag_zone) with nothing open over the lobby
        /// (_modal_open) turns the hero as it moves (LobbyRules.TurnYaw), until it lifts; the mouse does the same in
        /// the editor.</summary>
        void Drag()
        {
            var vs = new Vector2(Screen.width, Screen.height);
            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.phase == TouchPhase.Began)
                        Begin(t.fingerId, t.position, vs);
                    else if (t.fingerId == dragId && (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled))
                        dragId = NONE;
                    else if (t.fingerId == dragId && t.phase == TouchPhase.Moved)
                        Move(t.position, vs);
                }
                return;
            }
            if (Input.GetMouseButtonDown(0))
                Begin(MOUSE, Input.mousePosition, vs);
            else if (dragId == MOUSE && !Input.GetMouseButton(0))
                dragId = NONE;
            else if (dragId == MOUSE)
                Move(Input.mousePosition, vs);
        }

        void Begin(int id, Vector2 screenPos, Vector2 vs)
        {
            // (Input's y goes up from the bottom; Godot's touch positions go down from the top)
            var p = new Vector2(screenPos.x, vs.y - screenPos.y);
            if (dragId == NONE && !View.ModalOpen() && Lobby.InDragZone(p, vs))
            {
                dragId = id;
                dragLast = screenPos;
            }
        }

        void Move(Vector2 screenPos, Vector2 vs)
        {
            float dx = screenPos.x - dragLast.x;
            dragLast = screenPos;
            if (dx != 0f)
                Stage.TurnHero(LobbyRules.TurnYaw(LobbyStage.HeroYaw, dx, vs.x));
        }
    }
}
