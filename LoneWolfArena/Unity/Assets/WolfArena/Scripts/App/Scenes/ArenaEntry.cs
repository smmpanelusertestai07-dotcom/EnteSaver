using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    /// <summary>
    /// The Arena scene's entry (PLAN 2.3; scenes/arena.tscn, whose root is arena.gd): it builds the scene in code when
    /// the scene loads: the TRAINING GROUND on the world lane's CARGO CAGE (MapBuilder: arena.gd's map =
    /// MapBuilder.new()), the player at spawn A moving through the map's collider data at fighter.gd's speeds and the
    /// third-person camera behind it, through the scene's own Main Camera over the map's sky (its environment: MapLook's
    /// skybox). What it plays is arena.gd's practice = Game.practice and not online (PracticeToPlay): the lobby's START
    /// plays the counted 1 v 1 against the bot (the zone, the two-stage clock, the results), the mode page's TRAINING
    /// button the target dummy (the prep, then the dummy standing still in sight of the player and the clock counting
    /// up, nothing recorded). The HUD (NewHud) binds the player and the arena when there is one; without it the
    /// temporary touch driver drives the player. The bootstrap hands over to this scene directly while no scene flow is
    /// registered.
    /// </summary>
    public sealed class ArenaEntry : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Reg() => SceneEntry.Register<ArenaEntry>(SceneNames.Arena);

        /// <summary>
        /// arena.gd _ready: practice = Game.practice and not online (Arena.Create adds the "not online"): the game's own
        /// choice, GameState.Practice, which the mode page's TRAINING button sets for the match it starts and the lobby
        /// clears whenever it opens (Lobby.Ready, Lobby.StartPractice), so START plays the TRAINING GROUND against the bot
        /// and TRAINING the target dummy. With no GameState (the scene loaded on its own, as the arena's scene tests load
        /// it) the target dummy.
        /// </summary>
        public static bool PracticeToPlay() => !Services.TryGet<GameState>(out var game) || game.Practice;

        /// <summary>The match's HUD: the hud lane's (UI.Hud: hud.gd on the app's fonts).</summary>
        public static readonly Func<Transform, IHud> MatchHud = parent => WolfArena.UI.Hud.HUD.Create(parent);

        /// <summary>
        /// Makes the match's HUD under the entry (arena.gd _ready: the HUD layer, then hud.bind(player, self)): MatchHud,
        /// or null: no HUD, the temporary touch driver drives the player. The PlayMode tests that drive the player
        /// themselves set null; others set a fake.
        /// </summary>
        public static Func<Transform, IHud> NewHud { get; set; } = MatchHud;

        /// <summary>The match this scene plays.</summary>
        public Arena Arena { get; private set; }

        /// <summary>The HUD the match is bound to, or null (NewHud makes none).</summary>
        public IHud Hud { get; private set; }

        /// <summary>The player's controls while there is no HUD (null when the HUD binds them).</summary>
        public TempTouchDriver Driver { get; private set; }

        /// <summary>The screens over the match: the pause menu and the results (arena.gd's pause_layer).</summary>
        public MatchScreens Screens { get; private set; }

        /// <summary>What a warm-up shows over its match (WARM UP WITH A BOT: the search goes on behind it), or null.</summary>
        public WarmUpScene WarmUp { get; private set; }

        /// <summary>What the led first round shows over its match (SKIP, its last page), or null.</summary>
        public LessonScene Lesson { get; private set; }

        // In Start, not Awake: SceneEntry adds this component in its own Awake, when the scene's camera may not be
        // enabled yet (Camera.main would miss it); Start still runs before the scene's first frame is drawn.
        void Start()
        {
            if (WolfArena.Game.Bay.BayStart.Take())             // MONSOON BAY was asked for: its own match in this scene
            {
                gameObject.AddComponent<BayEntry>();
                enabled = false;
                return;
            }
            MatchCover.Over(this, false, Build, () => Hud as HUD, () => Arena != null && Arena.Paused);
        }

        // the scene, under the loading page where the app has one
        void Build()
        {
            var camera = Camera.main;
            if (camera == null)
                camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            // map_builder.gd _build_environment: background_mode BG_SKY (MapLook's sky is RenderSettings.skybox)
            camera.clearFlags = CameraClearFlags.Skybox;
            Hud = NewHud?.Invoke(transform);
            bool lesson = LessonStart.Take();                   // (a new player's led first round: Arena.Lesson.cs)
            bool warmUp = !lesson && WarmUpScene.Begins();
            int map = lesson || warmUp || !Services.TryGet(out GameState game) ? Maps.First : GameMaps.ToPlay(game, null);
            Arena = Arena.Create(transform, GameMaps.Create(map), camera, Hud, !lesson && !warmUp && PracticeToPlay(), warmUp, lesson);
            Screens = new MatchScreens(this);
            Arena.Screens = Screens;
            WarmUp = WarmUpScene.Over(this, Arena, Screens);
            Lesson = LessonScene.Over(this, Arena, Screens);
            FirstMoment.InMatch(this, Hud, () => Screens.ResultsView);
            if (Hud == null && Arena.Player != null)        // (no player: the session ended during the load)
                Driver = TempTouchDriver.Attach(gameObject, Arena.Player);
            Debug.Log("WolfArena: " + Arena.ModeName + " on " + Arena.Map.MapName + " against "
                + (Arena.Online ? "the other player" : Arena.Practice ? "the target dummy" : Arena.WarmUp ? "the bot (a warm-up)"
                    : Arena.Lesson ? "the bot (the led first round)" : "the bot")
                + ", the player at spawn A, "
                + (Hud == null ? "the temporary touch driver on" : "the HUD bound"));
        }

        // The pause menu's timers run on unscaled time: the match stands still while it is open. Under a warm-up's OPPONENT FOUND
        // its pages stand still too.
        void Update()
        {
            WarmUp?.Process(Time.unscaledDeltaTime);
            Lesson?.Process();
            if (WarmUp == null || !WarmUp.Holds)
                Screens?.Process(Time.unscaledDeltaTime);
        }
    }
}
