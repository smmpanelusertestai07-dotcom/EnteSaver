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
    /// TEAM box, the quit question), lobby.gd _input's drag that turns the hero (HeroDrag: only in the drag zone round
    /// him, or WARDROBE's while it is open, with nothing open over the lobby), _process's camera move (LobbyStage.StepCamera)
    /// and _on_viewport_resized (LobbyStage.FollowViewport). LOADING and the login open this scene through ISceneFlow
    /// (SceneFlow.GotoLogin and GotoLobby: GameScenes); START goes on to the arena (the match card, then SceneFlow.GotoArena).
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

        /// <summary>[sp-lineup] lobby.gd _apply_quality's camera part, which URP keeps in its pipeline asset and camera
        /// data (this assembly has no URP reference): the integrator's URP code sets it here and gets the stage's camera
        /// and the graphics level 0..3 at the start and on each change, then -1 when the lobby goes (its own settings
        /// back). What each level wants: Core.Rules LobbyLookRules (Msaa: LOW none, MEDIUM and HIGH 2x, EXTREME 4x; Fxaa
        /// on LOW only; Glow from MEDIUM up: GLOW_INTENSITY, GLOW_BLOOM, GLOW_HDR_THRESHOLD). Null: nothing done.</summary>
        public static Action<Camera, int> StageCamera { get; set; }

        GameState watched;          // the GameState whose settings_changed the stage follows
        (int level, bool effects)? qualityOn;      // the graphics level and VISUAL EFFECTS ApplyQuality last set
        readonly HeroDrag drag = new HeroDrag();    // lobby.gd _input's drag (the lobby's and WARDROBE's)
        int screenW, screenH;       // the screen's size the camera last followed (_on_viewport_resized)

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
            View.Lineup = Stage;                    // [sp-lineup] the group's line-up stands on this stage (lobby.gd show_group_members)
            Document.rootVisualElement.Add(View);
            View.Ready(UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height)));
            screenW = Screen.width;
            screenH = Screen.height;
        }

        // Android back first (KeyCode.Escape: Godot's NOTIFICATION_WM_GO_BACK_REQUEST), the screen's size, the drag, the
        // camera, then the frame (Godot's process delta: the frame's real time; the scene flow sets the time scale back to
        // 1 on its way here).
        void Update()
        {
            if (View == null)
                return;
            if (Input.GetKeyDown(KeyCode.Escape))
                View.GoBack();
            if (Screen.width != screenW || Screen.height != screenH)
            {
                screenW = Screen.width;
                screenH = Screen.height;
                Stage?.FollowViewport();                // lobby.gd _on_viewport_resized
            }
            Drag();
            Stage?.StepCamera(Time.unscaledDeltaTime);  // lobby.gd _process's camera move
            View.Process(Time.unscaledDeltaTime);
        }

        void OnDestroy()
        {
            if (watched != null)
                watched.SettingsChanged -= ApplyQuality;
            watched = null;
            if (qualityOn.HasValue)
                StageCamera?.Invoke(Stage?.Camera, -1);        // [sp-lineup]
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
        /// the hero's glow, the motes, the look and the key light's shadow (LobbyStage.SetQuality), the stage's own MSAA
        /// steps (MEDIUM 2x, EXTREME 4x), FXAA on LOW and the glow (StageCamera: the integrator's URP side), then
        /// PerfGovernor.Attach with no dynamic resolution: "The stage's PerfGovernor only measures the phone for AUTO
        /// graphics".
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
            StageCamera?.Invoke(Stage?.Camera, g);             // [sp-lineup]
            PerfGovernor.Attach(gameObject, scale, false);
        }

        /// <summary>lobby.gd _input: a touch that starts in the drag zone (_in_drag_zone: WARDROBE's while it is open)
        /// with nothing open over the lobby (_modal_open) turns the hero as it moves (LobbyRules.TurnYaw), until it lifts;
        /// the mouse does the same in the editor (HeroDrag).</summary>
        void Drag() => Turn(drag.Poll(View));

        /// <summary>The hero turned by a drag `dx` pixels across (0: nothing). [sp-lineup] Apart from Drag, so the menus
        /// tour's scripted finger, which Unity's Input never sees, turns him through the same code (MenusTour's
        /// HeroFingers drives this entry's HeroDrag and calls this).</summary>
        void Turn(float dx)
        {
            if (dx != 0f && Stage != null)
                Stage.TurnHero(LobbyRules.TurnYaw(LobbyStage.HeroYaw, dx, Screen.width));
        }
    }
}
