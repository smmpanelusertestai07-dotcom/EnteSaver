using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    /// <summary>
    /// The TeamArena scene's entry (unity/squad STEP 2; scenes/team_arena.tscn, whose root is team_arena.gd): DUO (2 vs 2)
    /// and SQUAD (4 vs 4) on this phone, as game.gd's arena_scene opens it for a team_match that is not online (TRAINING
    /// GROUND DUO / SQUAD, a team search that found nobody; the lobby's way to the arena: GameScenes.ArenaWayOn). It builds
    /// the scene in code when the scene loads, as ArenaEntry: the world lane's CARGO CAGE (MapBuilder) with the team arena
    /// (Arena.CreateTeam) set up from Game.team_match, the player in its my_slot seen through the scene's Main Camera over
    /// the map's sky, the HUD (ArenaEntry.NewHud) bound when there is one, else the temporary touch driver on the player,
    /// and the screens over the match (MatchScreens). Opened with no team_match (the scene loaded straight away: a test, a
    /// screenshot) it plays a TRAINING GROUND DUO against bots at the setting's level (Godot's scene has no player then).
    /// </summary>
    public sealed class TeamArenaEntry : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Reg() => SceneEntry.Register<TeamArenaEntry>(SceneNames.TeamArena);

        /// <summary>The team match this scene plays.</summary>
        public Arena Arena { get; private set; }

        /// <summary>The HUD the match is bound to, or null (ArenaEntry.NewHud makes none).</summary>
        public IHud Hud { get; private set; }

        /// <summary>The player's controls while there is no HUD (null when the HUD binds them).</summary>
        public TempTouchDriver Driver { get; private set; }

        /// <summary>The counter's page (GUN COUNTER, the team match's "shop"); null in every other match.</summary>
        public HudShop Shop { get; private set; }

        /// <summary>The screens over the match: the pause menu and the results (arena.gd's pause_layer).</summary>
        public MatchScreens Screens { get; private set; }

        // In Start, as ArenaEntry: the scene's camera may not be enabled yet in SceneEntry's Awake.
        void Start() => MatchCover.Over(this, false, Build, () => Hud as HUD, () => Arena != null && Arena.Paused);

        // the scene, under the loading page where the app has one
        void Build()
        {
            var camera = Camera.main;
            if (camera == null)
                camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;       // map_builder.gd _build_environment: the map's sky
            Hud = ArenaEntry.NewHud?.Invoke(transform);
            GDict match = MatchToPlay();
            int map = GameMaps.ToPlay(Services.TryGet(out GameState game) ? game : null, match);
            Arena = Arena.CreateTeam(transform, GameMaps.Create(map), camera, match, Hud);
            Shop = HudShop.Attach(Hud as HUD, Arena);
            Screens = new MatchScreens(this);
            Arena.Screens = Screens;
            FirstMoment.InMatch(this, Hud, () => Screens.ResultsView);
            if (Hud == null && Arena.Player != null)        // (no player: the session ended during the load, as ArenaEntry)
                Driver = TempTouchDriver.Attach(gameObject, Arena.Player);
            Debug.Log("WolfArena: " + Arena.ModeName + " on " + Arena.Map.MapName + ", "
                + GStr.Format("%d", Arena.Fighters.Count) + " fighters, the player in slot " + GStr.Format("%d", Arena.MySlot)
                + ", " + (Hud == null ? "the temporary touch driver on" : "the HUD bound"));
        }

        // The pause menu's timers run on unscaled time: the match stands still while it is open.
        void Update()
        {
            Screens?.Process(Time.unscaledDeltaTime);
            if (Shop == null && Arena != null && Arena.Shop != null)
                Shop = HudShop.Attach(Hud as HUD, Arena);           // (the match's screen comes with its canvas)
        }

        /// <summary>
        /// The team match to play: Game.team_match (GameState.TeamMatch) when it holds one, else an offline TRAINING GROUND
        /// DUO (team_arena.gd offline_match(2, "training", the setting difficulty): the profile's player in slot 0, bots
        /// in the other three).
        /// </summary>
        public static GDict MatchToPlay()
        {
            Services.TryGet<GameState>(out var game);
            if (game != null && !game.TeamMatch.IsEmpty())
                return game.TeamMatch;
            string bundle = game != null ? GV.Str(game.Profile.Get("bundle", "default")) : "default";
            return TeamRules.OfflineMatch(2, "training", (int)GV.Int(Arena.Setting("difficulty")), Arena.ProfileName(), bundle);
        }
    }
}
