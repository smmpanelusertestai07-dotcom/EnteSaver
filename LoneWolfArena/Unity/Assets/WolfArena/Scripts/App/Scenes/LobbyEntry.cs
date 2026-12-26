using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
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
    /// Not as Godot (LobbyRests), so that the phone is cool when the match begins: the stage is not drawn behind a page that
    /// fills the screen, and a lobby nobody touches is drawn every second frame. Nor is this: the GPU programs of a graphics level
    /// picked in SETTINGS are made as soon as it closes, behind a plate (Plate), not in the middle of the next fight.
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

        /// <summary>How long (s) the yard and the page over it took to build: the start's line in the log says it (StartWatch).</summary>
        public (double yard, double page) Took { get; private set; }

        /// <summary>lobby.gd STAGE_QUALITY's 3D scale per graphics level (LOW 0.85, else 1.0: "the stage [...] is a little
        /// lighter than the arena, so each level gets a bit more than in a match").</summary>
        public static readonly ReadOnlyCollection<float> STAGE_SCALE_3D = Array.AsReadOnly(new[] { 0.85f, 1f, 1f, 1f });

        /// <summary>The lobby rests: see the class. False: every frame is drawn whole, as Godot's (a bench).</summary>
        public static bool LobbyRests { get; set; } = true;

        /// <summary>The stage goes this long after a page opened over it (s; the page's fade takes 0.12 to 0.18) ...</summary>
        public const float COVERED_AFTER_S = 0.25f;

        /// <summary>How long the lobby's controls take to go when a match begins and the yard's door opens (s).</summary>
        public const float CONTROLS_GO_S = 0.15f;

        /// <summary>... and every second frame is left out this long after the last touch, key or change of what is open (s).</summary>
        public const float RESTS_AFTER_S = 2f;

        /// <summary>The stage is not drawn now: a page covers it.</summary>
        public bool StageCovered { get; private set; }

        /// <summary>The plate over the whole lobby while a graphics level's GPU programs are made (null: none), its name and its
        /// words.</summary>
        public VisualElement Plate { get; private set; }
        public const string PLATE = "GraphicsPlate";
        public const string PLATE_WORDS = "SETTING GRAPHICS...";

        /// <summary>The plate goes after this long at the latest (s).</summary>
        public const float PLATE_MAX_S = 15f;

        bool settingsOpen;          // SETTINGS was open in the last frame
        int plateFrames;            // the plate's frames so far, and for how long it has been there (s)
        float plateFor;

        Loading door;               // the match card that waits for the yard's door (or came without it), and for how long (s)
        float doorFor = -1f;

        VisualElement page;         // the page that covers the stage (null: none), and for how long it has been open (s)
        float pageFor;
        float calmFor;              // since the last touch, key or change of what is open (s)
        (int lobby, int document, VisualElement modal) open;        // what was open over the stage in the last frame
        (int mask, CameraClearFlags clear, Color colour) draws;     // the camera's own settings while the stage is covered

        GameState watched;          // the GameState whose settings_changed the stage follows
        (int level, bool effects)? qualityOn;      // the graphics level and VISUAL EFFECTS ApplyQuality last set
        readonly HeroDrag drag = new HeroDrag();    // lobby.gd _input's drag (the lobby's and WARDROBE's)
        readonly LobbyTap tap = new LobbyTap();     // ... and a tap on the hero
        readonly LobbyTap mates = new LobbyTap();   // ... or on a friend of the row (not in Godot)
        readonly HeroSpin spin = new HeroSpin();    // how he goes on turning when the finger has left him (not in Godot)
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
            double began = Time.realtimeSinceStartupAsDouble;
            Stage = LobbyStage.Build(transform, camera, bundle, Graphics(), Effects());
            ApplyQuality();
            double yard = Time.realtimeSinceStartupAsDouble;
            Document = UiRoot.Create(this);
            View = new Lobby();
            View.Lineup = Stage;                    // [sp-lineup] the group's line-up stands on this stage (lobby.gd show_group_members)
            Document.rootVisualElement.Add(View);
            View.Ready(UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height)));
            View.Dialogs.PagesFade = true;
            Took = (yard - began, Time.realtimeSinceStartupAsDouble - yard);
            FirstMoment.OnPage(this, RoomPage);     // (START lies where the results' LOBBY was)
            screenW = Screen.width;
            screenH = Screen.height;
            var root = Document.rootVisualElement;
            root.RegisterCallback<PointerDownEvent>(Heard, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerMoveEvent>(Heard, TrickleDown.TrickleDown);
            root.RegisterCallback<KeyDownEvent>(Heard, TrickleDown.TrickleDown);
            RenderPipelineManager.beginContextRendering += BeforeAPicture;
        }

        // Android back first (KeyCode.Escape: Godot's NOTIFICATION_WM_GO_BACK_REQUEST), the screen's size, the drag, the
        // camera, then the frame (Godot's process delta: the frame's real time; the scene flow sets the time scale back to
        // 1 on its way here).
        void Update()
        {
            if (View == null)
                return;
            if (Input.GetKeyDown(KeyCode.Escape) && Plate == null)
                View.GoBack();
            if (Screen.width != screenW || Screen.height != screenH)
            {
                screenW = Screen.width;
                screenH = Screen.height;
                Stage?.FollowViewport();                // lobby.gd _on_viewport_resized
            }
            Drag();
            Stage?.StepCamera(Time.unscaledDeltaTime);  // lobby.gd _process's camera move
            Stage?.StepYard(Time.unscaledDeltaTime);
            Stage?.StepActs(Time.unscaledDeltaTime);
            View.Process(Time.unscaledDeltaTime);
        }

        // After all that opened, closed or was touched in this frame.
        void LateUpdate()
        {
            if (View == null)
                return;
            SetTheLevel();
            TheDoor();
            float delta = Mathf.Min(Time.unscaledDeltaTime, 0.05f);     // (a page's fade waits for a long frame, and so does this)
            bool may = LobbyRests && !Measuring();
            VisualElement now = may ? Page() : null;
            pageFor = now != null && now == page ? pageFor + delta : 0f;
            page = now;
            Cover();
            var over = (View.childCount, Document.rootVisualElement.childCount, View.Dialogs.Modal);
            if (over != open)
            {
                spin.Stop();                        // (a page opened, or closed: he stands still and stops what he did by himself)
                Stage?.EndOwnAct();
            }
            calmFor = over == open && Input.touchCount == 0 && !Input.anyKey ? calmFor + delta : 0f;
            open = over;
            EverySecondFrame(may && calmFor >= RESTS_AFTER_S && View.Match == null);
        }

        /// <summary>SETTINGS has closed with a graphics level whose GPU programs this run of the app has not made: they are made now
        /// (ShaderWarmup.Prepare, each level's once), behind a plain plate, for the hall's look draws over the lobby's meanwhile.
        /// The match card waits for them by itself (Loading.ArenaPrepared): a match that comes takes the plate away. Not while AUTO
        /// measures the stage, nor in an automated run.</summary>
        void SetTheLevel()
        {
            bool open = View.FindSettings() != null, closed = settingsOpen && !open;
            settingsOpen = open;
            if (Plate == null)
            {
                if (closed && View.Match == null && !IntroSting.AutomatedRun && !Measuring() && ShaderWarmup.IsMissing())
                    LayThePlate();
                return;
            }
            plateFor += Time.unscaledDeltaTime;
            if (++plateFrames <= 2)
                return;                                     // (its picture is on the screen before the phone is busy)
            if (View.Match == null && plateFor < PLATE_MAX_S && !ShaderWarmup.Prepare())
                return;
            Plate.RemoveFromHierarchy();
            Plate = null;
        }

        void LayThePlate()
        {
            Plate = new UiColorRect { name = PLATE, Color = OnlineScreens.COVER_COLOR };
            UiKit.FullRect(Plate);                          // (it takes every tap)
            Label words = UiKit.Label(PLATE_WORDS, 26, UiKit.TEXT, "heavy");
            words.pickingMode = PickingMode.Ignore;
            words.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiKit.Anchor(words, 0f, 0.5f, 1f, 0.5f, 0f, -24f, 0f, 24f);
            Plate.Add(words);
            Document.rootVisualElement.Add(Plate);
            plateFrames = 0;
            plateFor = 0f;
        }

        /// <summary>AUTO measures how fast this phone draws the stage.</summary>
        static bool Measuring() => Services.TryGet<AutoGraphics>(out var auto) && auto.AutoGraphicsPending;

        /// <summary>The page over the lobby that lets nothing of the stage through, null while the stage is seen: Plate, START's match card,
        /// SETTINGS, a page of the dialogs' that fills the screen (LobbyDialogs.COVERS: a popup does not, nor do the friends' side
        /// panel, the chat and the TEAM panel, beside which the yard goes on), PROFILE once it stands on its blurred picture
        /// of the lobby (LOW has none: the stage shines through its shade). Under WARDROBE and what opens over it the stage is
        /// seen. Allocates nothing.</summary>
        VisualElement Page()
        {
            if (Plate != null)
                return Plate;
            if (View.Match != null && View.Match.panel != null)
                return View.Match;
            if (Wardrobe.IsOpenOn(View))
                return null;
            if (View.FindSettings() is SettingsPanel settings)
                return settings;
            if (View.Dialogs.Modal is VisualElement modal && GV.Truthy(UiLayout.GetMeta(modal, LobbyDialogs.COVERS)))
                return modal;
            for (int i = View.childCount - 1; i >= 0; i--)
                if (string.Equals(View[i].name, "Profile", StringComparison.Ordinal))
                    return View[i].childCount > 0 && View[i][0] is UiBlurShade shade && shade.Blurred != null ? View[i] : null;
            return null;
        }

        /// <summary>Not in Godot: a match begins in the yard. Its card is made and runs as ever, but it is seen only once the door behind
        /// the hero has rolled up (LobbyStage.RollDoor, DOOR_S of the card's own MATCH_MIN_S), and the lobby's controls go meanwhile;
        /// the way into the match takes as long as without it. No door with calm motion on, nor while the card has the arena's GPU
        /// programs to make (its picture has to stand for that).</summary>
        void TheDoor()
        {
            Loading card = View.Match;
            if (card != door)
            {
                if (door == null)               // (one that takes the place of another, a seat under a warm-up's card, opens none)
                    doorFor = Stage != null && !CalmMotion.Calm && ShaderWarmup.IsPrepared() ? 0f : -1f;
                door = card;
            }
            if (card == null || doorFor < 0f)
                return;
            bool up = doorFor >= LobbyStage.DOOR_S || card.Leaving;
            card.style.opacity = up ? 1f : 0f;                  // (it takes the touches all the same)
            float controls = Mathf.Clamp01(1f - doorFor / CONTROLS_GO_S);
            for (int i = 0; i < View.childCount; i++)
            {
                if (View[i] != card)
                    View[i].style.opacity = controls;
            }
            Stage.RollDoor(up ? 1f : doorFor / LobbyStage.DOOR_S);
            doorFor = up ? -1f : doorFor + Time.unscaledDeltaTime;
        }

        // The last moment before a picture is drawn: a page that a touch closed since LateUpdate leaves no picture without the stage.
        // The same for a match that a touch began.
        void BeforeAPicture(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (View != null && View.Match != door)
                TheDoor();
            Cover();
        }

        /// <summary>The stage's camera draws black and nothing else while a page covers the stage (it stays on: the interface is
        /// laid over its picture), and what it drew before as soon as none does.</summary>
        void Cover()
        {
            bool cover = page != null && pageFor >= COVERED_AFTER_S && page.resolvedStyle.opacity >= 1f && Page() == page;
            var camera = Stage?.Camera;
            if (cover == StageCovered || camera == null)
                return;
            StageCovered = cover;
            if (cover)
                draws = (camera.cullingMask, camera.clearFlags, camera.backgroundColor);
            else if (Page() == null)
                Stage.ComeHome();           // (not in Godot: a page has closed, and the camera settles on the hero)
            (camera.cullingMask, camera.clearFlags, camera.backgroundColor) = cover ? (0, CameraClearFlags.SolidColor, Color.black) : draws;
        }

        static void EverySecondFrame(bool on) => OnDemandRendering.renderFrameInterval = on ? 2 : 1;

        /// <summary>A finger or a key on the interface.</summary>
        void Heard(EventBase _) => WakeUp();

        void OnApplicationPause(bool paused) => WakeUp();

        void WakeUp()
        {
            calmFor = 0f;
            EverySecondFrame(false);
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginContextRendering -= BeforeAPicture;
            EverySecondFrame(false);
            if (watched != null)
                watched.SettingsChanged -= ApplyQuality;
            watched = null;
            if (qualityOn.HasValue)
            {
                GraphicsLevels.Msaa = 0;        // lobby.gd _exit_tree: a match draws with the levels' own
                GraphicsLevels.Lamps = 0;
            }
            Stage?.Dispose();
        }

        /// <summary>The settings' graphics level and VISUAL EFFECTS (a new install's until AppRoot registers the
        /// GameState: Arena.Setting).</summary>
        static int Graphics() => (int)GV.Int(Game.Arena.Setting("graphics"));

        static bool Effects() => GV.Truthy(Game.Arena.Setting("visual_effects"));

        /// <summary>
        /// lobby.gd _apply_quality (at the start and on settings_changed), when the graphics level or VISUAL EFFECTS
        /// changed (another save leaves the governor's measurements alone, as Arena.ApplyGraphics): the level's Unity
        /// quality level (its URP asset), the stage's own MSAA steps, not the arena's (STAGE_QUALITY: MEDIUM and HIGH 2x,
        /// EXTREME 4x: LobbyLookRules.Msaa as GraphicsLevels.Msaa), its 3D scale (STAGE_SCALE_3D as GraphicsLevels.Scale3D,
        /// and no more lines than the level's: LobbyLookRules.Scale3D),
        /// the hero's glow, the motes, the look and the key light's shadow (LobbyStage.SetQuality), then
        /// PerfGovernor.Attach with no dynamic resolution: "The stage's PerfGovernor only measures the phone for AUTO
        /// graphics". LOW has no anti-aliasing, as the Godot game shows it: lobby.gd asks for FXAA there, which Godot's
        /// Compatibility renderer does not have. The glow follows the look's level (Game/World/GlowPass.cs).
        /// </summary>
        void ApplyQuality()
        {
            int g = ThisPhone.Draws(Mathf.Clamp(Graphics(), 0, STAGE_SCALE_3D.Count - 1));     // (as the match draws it)
            bool effects = Effects();
            if (qualityOn.HasValue && qualityOn.Value.level == g && qualityOn.Value.effects == effects)
                return;
            qualityOn = (g, effects);
            QualitySettings.SetQualityLevel(g, true);
            GraphicsLevels.Msaa = LobbyLookRules.Msaa(g);
            GraphicsLevels.Lamps = LobbyLookRules.LAMPS;
            GraphicsLevels.Scale3D = LobbyLookRules.Scale3D(g, GraphicsLevels.ShortSide());
            Stage?.SetQuality(g, effects);
            PerfGovernor.Attach(gameObject, side => LobbyLookRules.Scale3D(g, side), false);
        }

        /// <summary>The room's page while it is over the lobby (null: it is not): it comes back by itself after a room's match, its
        /// START where the results' BACK TO ROOM was, and from the lobby's START, which lies there too (FirstMoment).</summary>
        static object RoomPage() => RoomsHost.Screen is { Page: "room" } room && room.panel != null ? room : null;

        /// <summary>lobby.gd _input: a touch that starts in the drag zone (_in_drag_zone: WARDROBE's while it is open)
        /// with nothing open over the lobby (_modal_open) turns the hero as it moves (LobbyRules.TurnYaw), until it lifts;
        /// the mouse does the same in the editor (HeroDrag). Not in Godot: a finger that only tapped him (LobbyTap) is answered
        /// (LobbyStage.TouchHero), in the lobby itself, not in WARDROBE.</summary>
        void Drag()
        {
            float dx = drag.Poll(View);
            int finger = drag.Pointer;
            float canvasPx = UiRoot.Scale(new Vector2(Screen.width, Screen.height));
            TapAFriend(finger, canvasPx);
            if (tap.Step(finger, FingerAt(finger), canvasPx, Time.unscaledDeltaTime))
            {
                Stage?.CutEntrance();
                spin.Stop();
                if (!Wardrobe.IsOpenOn(View))
                    Stage?.TouchHero(tap.At);
            }
            else if (tap.Rested && View.Bare())
                View.OpenEmotes();              // (his emotes: a finger that rests on him)
            Turn(dx);
            float on = spin.Step(finger != HeroDrag.NONE, dx == 0f ? 0f : LobbyRules.TurnOf(dx, Screen.width), Time.unscaledDeltaTime);
            if (on != 0f && Stage != null)
                Stage.TurnHero(LobbyRules.Turned(LobbyStage.HeroYaw, on));
        }

        // a tap on a friend of the row, where nothing of the interface lies over him (his plate has its own)
        void TapAFriend(int heroFinger, float canvasPx)
        {
            int finger = HeroDrag.NONE;
            if (heroFinger == HeroDrag.NONE && Stage != null && Stage.MemberCount > 0 && View.Bare())
                finger = Input.touchCount > 0 ? Input.GetTouch(0).fingerId : Input.GetMouseButton(0) ? HeroDrag.MOUSE : HeroDrag.NONE;
            if (mates.Step(finger, FingerAt(finger), canvasPx, Time.unscaledDeltaTime) && View.Bare() && !OverSomething(mates.At))
                Stage.TouchMember(mates.At);
        }

        bool OverSomething(Vector2 screen)
        {
            VisualElement at = View.panel?.Pick(RuntimePanelUtils.ScreenToPanel(View.panel, new Vector2(screen.x, Screen.height - screen.y)));
            return LobbyRules.TakesTaps(at, View);
        }

        // where a finger, or the mouse, is now (screen pixels, y up)
        static Vector2 FingerAt(int pointer)
        {
            if (pointer == HeroDrag.MOUSE)
                return Input.mousePosition;
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.fingerId == pointer)
                    return t.position;
            }
            return Vector2.zero;
        }

        /// <summary>The hero turned by a drag `dx` pixels across (0: nothing). [sp-lineup] Apart from Drag, so the menus
        /// tour's scripted finger, which Unity's Input never sees, turns him through the same code (MenusTour's
        /// HeroFingers drives this entry's HeroDrag and calls this).</summary>
        void Turn(float dx)
        {
            if (dx != 0f && Stage != null)
            {
                Stage.CutEntrance();
                Stage.EndOwnAct();
                Stage.TurnHero(LobbyRules.TurnYaw(LobbyStage.HeroYaw, dx, Screen.width));
            }
        }
    }
}
