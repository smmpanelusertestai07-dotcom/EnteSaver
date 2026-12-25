using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.Game
{
    /// <summary>arena.gd Phase, with Godot's values: PREP, FIGHT, END, BREAK (the pause between two rounds).</summary>
    public enum ArenaPhase
    {
        Prep = 0,
        Fight = 1,
        End = 2,
        Break = 3,
    }

    /// <summary>
    /// A match: scripts/arena.gd at the pin 19eeff1. unity/arena STEPS 1b and 1c are the TRAINING GROUND's start:
    /// _ready builds the map under the arena (map.build(self)) and _spawn_fighters puts the player at spawn A facing
    /// spawn A's yaw (the TRAINING GROUND plays on the phone: never the guest's end); the player moves through the
    /// map's boxes as data (a MotionWorld: the greybox's today, the world lane's collider data with its MapBuilder).
    /// STEP 1f: the TRAINING GROUND's practice, the match against the target dummy as arena.gd plays it (`practice`:
    /// the bot is the dummy, no zone, the clock counting up, nothing recorded): _spawn_fighters' bot (named DUMMY_NAME,
    /// endless HP, frozen at spawn B), _start_prep (PREP_TIME; the barriers up, nobody fires, the player free and the
    /// bot frozen), the prep's countdown beeps, _start_fight (the barriers down; _place_dummy: the dummy frozen at
    /// dummy_spot(), facing the player; the zone off, radius 999; the centre line TARGET DUMMY: IT NEVER GOES DOWN; the
    /// go sound) and the fight's clock (elapsed and match_time run, time_left = elapsed: it counts the practice time
    /// up), with the HUD bound when there is one (hud.bind(player, self); without it the scene's temporary touch driver
    /// drives the player). The match is never counted (Game.count_match is not practice's) and so never recorded:
    /// record_left() has nothing to record. Godot's _physics_process runs the arena before its children, so this runs
    /// before the fighters in each tick. STEP 2a: the fighters as the HUD reads them (IArenaView.Fighters, Player and
    /// Bot: the player named by the profile, the dummy by DUMMY_NAME). Until the bot (STEP 3: bot.gd on the world
    /// lane's navigation) the scene's match is the dummy's (arena.gd: practice = Game.practice and not online). The
    /// rest of arena.gd comes with STEP 2b's next parts (the round's end, the phases' END and BREAK, rounds and score,
    /// the results, the pause menu, the other "[LoneWolf] ..." marks), 2c (the weapon pick, the fighters' health and
    /// practice's endless ammo, after the guns lane's merge) and the online lanes; IArenaView's members of those steps
    /// throw NotSupportedException naming the step. STEP 2b starts on the world lane's map (MapBuilder, the whole CARGO
    /// CAGE, in place of the greybox): the fighters move through its collider data (MapWorld: MapColliders, its spawn
    /// barriers switching with the phases one tick late, as Godot's set_deferred switches them), _ready bakes its
    /// navigation (closest_nav_point() on it once baked: dummy_spot() and the bot's), applies the graphics level
    /// (apply_graphics(): the 3D scale to PerfGovernor, the sun's shadows and the map's quality, again on
    /// Game.settings_changed) and renders the minimap once (_render_minimap(): the map's floor plan,
    /// Layers.MinimapMask, from straight above), and _exit_tree frees the map (MapBuilder.Dispose). Then _start_prep's
    /// and _start_fight's marks ("prep started", "match started": Game.mark through the data lane's GameState.Mark,
    /// once a run) and the profile's first match's tips (hud.tips_time, 9 s). Then a counted match's fight (`practice`
    /// false: the match against the bot, which Create makes when asked; the scene's entry plays practice until the
    /// bot's brain, STEP 3, and the fighters' health, STEP 2c): Game.count_match(mode) as round 1's fight starts, round
    /// 1's band (the round, the map, round_sub()), the two-stage clock (time_left counting down round_time(): stage 1
    /// with the zone over the whole hall, stage 2 with it closing; stage(), stage_left(), zone_next(); the time-out at
    /// 0) and the safe zone (_build_zone: the world lane's ZoneWall, shown in a counted fight; zone_final_for(r): where
    /// it closes, drawn with the arena's _rng over the hall's floor off the obstacles, every round; _update_zone: its
    /// state, centre and radius each tick, the wall placed on it, each living fighter's time outside it), and the bot's
    /// name drawn with _rng. Numbers are GDScript's doubles; IArenaView takes them as floats. Places are the arena's
    /// own space (Unity's; the map stands at its origin).
    /// </summary>
    [DefaultExecutionOrder(-1)]
    public sealed partial class Arena : MonoBehaviour, IArenaView, ILastRound
    {
        /// <summary>The prep of a round that opens a pick pair (the pick panel closes a second before it ends).</summary>
        public const double PREP_TIME = 15.0;

        /// <summary>The second round of a pick keeps the gun: no pick panel.</summary>
        public const double PREP_SHORT = 5.0;

        /// <summary>
        /// arena.gd ROUND_TIME, the 1 vs 1's fight: RoundRules.STAGE1_S + RoundRules.STAGE2_S, what round_time() gives it
        /// (RoundRules.fight_time(stage2_time())).
        /// </summary>
        public const double ROUND_TIME = RoundRules.STAGE1_S + RoundRules.STAGE2_S;

        /// <summary>arena.gd ZONE_HOLD, ZONE_SHRINK and ZONE_MIN: RoundRules.STAGE1_S, STAGE2_S and ZONE_FINAL_R.</summary>
        public const double ZONE_HOLD = RoundRules.STAGE1_S;
        public const double ZONE_SHRINK = RoundRules.STAGE2_S;
        public const double ZONE_MIN = RoundRules.ZONE_FINAL_R;

        /// <summary>The final centre keeps this far (m, and a metre more) from the hall's walls (zone_final_for).</summary>
        public const double ZONE_EDGE = 4.0;

        /// <summary>
        /// The most rounds a match lasts (the best-of, 2 x rounds_to_win - 1, is never longer): rounds that keep ending in
        /// draws still end the match, which the most rounds won wins (level: a DRAW).
        /// </summary>
        public const int MAX_ROUNDS = 9;

        /// <summary>zone_final_for: the most spots of the hall's floor it draws, in turn, for the zone's final centre.
        /// </summary>
        public const int ZONE_FINAL_TRIES = 16;

        /// <summary>The bot's name after "BOT " (_spawn_fighters draws one).</summary>
        public static readonly ReadOnlyCollection<string> BOT_NAMES =
            Array.AsReadOnly(new[] { "KAI", "REX", "VIPER", "NOVA", "BLAZE", "GHOST", "RAPTOR", "ONYX", "TITAN", "ZED" });

        public const string DUMMY_NAME = "TARGET DUMMY";

        /// <summary>A new install's name (game.gd DEFAULT_PROFILE "name"): the player's until the profile has one.</summary>
        public const string NEW_PLAYER_NAME = "ROOKIE";

        /// <summary>
        /// The target dummy's distance from the player's spawn (m, in the order tried) and the angles from straight ahead
        /// (degrees, in the order tried; negative is to the right: the camera looks over the right shoulder, so the
        /// player's own figure covers what stands a little to the left).
        /// </summary>
        public static readonly ReadOnlyCollection<double> DUMMY_DISTS = Array.AsReadOnly(new[] { 10.0, 12.0, 8.0, 14.0 });

        public static readonly ReadOnlyCollection<double> DUMMY_SIDES =
            Array.AsReadOnly(new[] { 0.0, -6.0, -10.0, -14.0, -18.0, -22.0, 6.0, 10.0, 14.0, 18.0, 22.0 });

        /// <summary>fighter.gd MASK_SIGHT (LAYER_WORLD | LAYER_SHIELD) as Unity layers: what the sight checks meet.</summary>
        public const int MASK_SIGHT = (1 << Layers.World) | (1 << Layers.Shield);

        // dummy_spot(): the heights and the offsets across of the figure's points it must see (the whole figure, not a
        // sliver of it past a crate), the room a candidate needs round the navigation's closest point, and how near the
        // spawn's own level its floor must be.
        static readonly double[] SightHeights = { 0.25, 0.9, FighterMotion.EYE_HEIGHT, FighterMotion.EYE_HEIGHT + 0.25 };
        static readonly double[] SightAcross = { -0.4, 0.0, 0.4 };
        const double SPOT_ROOM = 0.35;
        const double FLOOR_LEVEL = 0.03;

        // _start_fight's centre line against the dummy: Color(1.0, 0.82, 0.22), 2 s, size 80.
        static readonly Color PracticeGold = new Color(1f, 0.82f, 0.22f);
        const string PracticeLine = "TARGET DUMMY: IT NEVER GOES DOWN";

        // _update_zone's line where stage 2 is announced, 1.6 s, size 64: the flood's words in our thin teal, 3FE0C5 (Godot: ZONE
        // SHRINKING in light blue).
        internal static readonly Color FloodTeal = new Color32(0x3F, 0xE0, 0xC5, 0xFF);

        static readonly IReadOnlyDictionary<string, int> NoCooldowns = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>());

        // Physics.RaycastNonAlloc's results (dummy_spot runs on the main thread, once a fight)
        static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>apply_graphics: the 3D view's scale of each graphics level, LOW to EXTREME (the viewport's scaling_3d_scale).</summary>
        public static readonly ReadOnlyCollection<double> LEVEL_SCALE_3D = Array.AsReadOnly(new[] { 0.7, 0.85, 1.0, 1.0 });

        /// <summary>
        /// How far closest_nav_point() looks for the navigation mesh (m): Godot's map_get_closest_point searches the whole
        /// map, and every point of the hall and its alcoves is within this of the mesh (the map rect's diagonal is 62 m).
        /// </summary>
        public const float NAV_REACH = 64f;

        /// <summary>
        /// The first reach (m) of ClosestOnMesh: a place on a floor that is walked has the mesh nearer than this (half a
        /// metre over it, as Godot's: NAV_FLOOR_LIFT), so one look answers it.
        /// </summary>
        public const float NAV_NEAR = 0.6f;

        /// <summary>
        /// How high Unity's navigation mesh floats over the floor it was baked from (m): half a voxel. Godot's floats
        /// MapNavMesh.GODOT_FLOOR_LIFT over it.
        /// </summary>
        public const float NAV_FLOOR_LIFT = 0.125f;

        int lastCount = 99;             // _last_count: the prep's last beep (the HUD draws the countdown)
        bool worldBarriers;             // the movement's world holds the map's spawn barriers (MapWorld): they switch with the phases
        bool barriersWanted;            // set_barriers' last state: the movement's world takes it at the next tick's start
        ArenaSetup setup;               // the match's set-up (the graphics, the sound, the minimap), the online match's too
        readonly double[] outside = new double[TeamRules.MAX_FIGHTERS];     // _outside: their seconds outside the zone, in fighters' order
        long warnedSeconds;             // the seconds ZoneWarning's text names

        public IMapBuilder Map { get; private set; }

        /// <summary>The map's static boxes the fighters move through (FighterMotion).</summary>
        public MotionWorld World { get; private set; }

        /// <summary>map.nav: the map's navigation region, which the arena bakes as it starts; null on a map with none (the greybox).</summary>
        public MapNavMesh Nav { get; private set; }

        /// <summary>nav_map.is_valid(): the map's navigation has baked (_on_nav_baked), and closest_nav_point() uses it.</summary>
        public bool NavReady { get; private set; }

        public Player Player { get; private set; }

        /// <summary>The bot: against the target dummy (practice), the dummy.</summary>
        public Bot Bot { get; private set; }

        /// <summary>fighters: the player, then the bot (arena.gd _spawn_fighters' order).</summary>
        public IReadOnlyList<IFighterView> Fighters { get; private set; } = Array.Empty<IFighterView>();

        /// <summary>The HUD this match is bound to, or null (the scene's temporary touch driver drives the player).</summary>
        public IHud Hud { get; private set; }

        /// <summary>phase</summary>
        public ArenaPhase Phase { get; private set; } = ArenaPhase.Prep;

        /// <summary>prep_left: the prep's seconds left (a test may shorten it).</summary>
        public double PrepLeft { get; set; } = PREP_TIME;

        /// <summary>time_left: against the dummy, the practice time so far (it counts up).</summary>
        public double TimeLeft { get; private set; } = ROUND_TIME;

        /// <summary>elapsed: the seconds into this round's fight.</summary>
        public double Elapsed { get; private set; }

        /// <summary>match_time: the seconds of fighting in the whole match.</summary>
        public double MatchTime { get; private set; }

        public int RoundIndex { get; private set; } = 1;

        /// <summary>rounds_to_win: Game.rounds_to_win(online), offline ROUNDS_TO_WIN.</summary>
        public int RoundsToWin { get; private set; } = GameState.ROUNDS_TO_WIN;

        /// <summary>practice: the target dummy with endless HP, no zone, no clock, no record.</summary>
        public bool Practice { get; private set; }

        /// <summary>
        /// A warm-up (new in Unity: the QUICK MATCH search goes on behind it, Game/Online/SearchBehind.cs): the match against
        /// the bot as ever, but it counts for nothing (no match played, no record, no XP) and its bot is NORMAL at the most.
        /// </summary>
        public bool WarmUp { get; private set; }

        /// <summary>
        /// online: a 1 vs 1 against another phone over Game.session (Arena.Net.cs: Session, PLAY WITHOUT INTERNET's; the
        /// online match on the match server is the unet and netarena lanes').
        /// </summary>
        public bool Online => Session != null;

        /// <summary>mode: "training" (a key of Game.MODE_NAMES; "lonewolf" online).</summary>
        public string Mode { get; private set; } = GameState.DEFAULT_MODE;

        /// <summary>mode_name: what the HUD, the pause menu and the results show.</summary>
        public string ModeName { get; private set; } = GameState.MODE_NAMES[GameState.DEFAULT_MODE];

        public int ScorePlayer { get; private set; }
        public int ScoreBot { get; private set; }

        /// <summary>picked_weapon: the round's gun ("" while a pick round's pick is awaited).</summary>
        public string PickedWeapon { get; private set; } = "";

        /// <summary>pick_note: the prep's line under PREPARE (who picks the gun, or which it is).</summary>
        public string PickNote { get; private set; } = "";

        /// <summary>zone_center (Godot space), zone_radius, zone_start_radius, zone_state and zone_warning.</summary>
        public GVec3 ZoneCenterGodot { get; private set; }
        public double ZoneRadius { get; private set; } = 999.0;
        public double ZoneStartRadius { get; private set; } = 30.0;
        public string ZoneState { get; private set; } = "stationary";
        public string ZoneWarning { get; private set; } = "";

        /// <summary>zone_final: the safe zone's centre (Godot space) once it has closed this round (zone_final_for).
        /// </summary>
        public GVec3 ZoneFinal { get; private set; }

        /// <summary>The same for the HUD's small map (Unity space); null outside a counted fight.</summary>
        public Vector3? ZoneGoal => Phase == ArenaPhase.Fight && !Practice ? GodotSpace.ToUnity(ZoneFinal) : (Vector3?)null;

        /// <summary>_zone_mesh: the flood round the safe zone (_build_zone: the world lane's ZoneWall), shown in a counted fight.
        /// </summary>
        public ZoneWall ZoneWall { get; private set; }

        /// <summary>
        /// rules: the rules this match plays by (RoomRules.active(): a custom room's online, today's otherwise; the zone's
        /// on or off is read here, the rest with the fighters and the guns).
        /// </summary>
        public RoomRules Rules { get; private set; } = new RoomRules();

        /// <summary>
        /// _rng: the match's random draws (the bot's name and outfit, where the zone closes each round), Godot's
        /// RandomNumberGenerator randomized as the arena starts (Pcg32: the same seed draws Godot's numbers).
        /// </summary>
        public Pcg32 Rng { get; } = new Pcg32();

        /// <summary>eliminated_by: {} until the player goes down this round (STEP 2b fills it).</summary>
        public GDict EliminatedBy { get; private set; } = new GDict();

        /// <summary>
        /// _counted: whether Game.count_match counted this match (as its first fight began): never against the dummy.
        /// </summary>
        public bool Counted { get; private set; }

        /// <summary>
        /// An arena under `parent` on `map` (built here, and freed with the arena when it is IDisposable: the world lane's
        /// MapBuilder), the fighters moving through the map's boxes as data (WorldFor), its player seen through `camera`,
        /// bound to `hud` when there is one (arena.gd _ready); `practice`: against the target dummy, else the counted match
        /// against the bot, or the uncounted one (`warmUp`: see WarmUp and the other Create).
        /// </summary>
        public static Arena Create(Transform parent, IMapBuilder map, Camera camera, IHud hud = null,
            bool practice = true, bool warmUp = false, bool lesson = false) =>
            Create(parent, map, WorldFor(map), camera, hud, practice, warmUp, lesson);

        /// <summary>
        /// An arena under `parent` on `map` (built here, and freed with the arena when it is IDisposable) whose boxes as
        /// data are `world` (the world lane's map moves through its MapWorld, whose spawn barriers the phases switch), its
        /// player seen through `camera`, bound to `hud` when there is one (arena.gd _ready: the map, the zone's wall, the
        /// fighters, the HUD, the navigation's bake, the graphics level, the match's ambience, the minimap, then the first
        /// prep). `practice` is arena.gd's practice (Game.practice and not online): the TRAINING GROUND against the target
        /// dummy (endless HP, no zone, the clock counting up, nothing counted); false, the TRAINING GROUND against the bot,
        /// counted, with the zone and the two-stage clock. The bot's brain comes with STEP 3 (bot.gd: until then it stands
        /// at its spawn), its health and the round's end by HP with STEP 2c (the fighters): the scene's entry plays
        /// practice until then.
        /// </summary>
        public static Arena Create(Transform parent, IMapBuilder map, MotionWorld world, Camera camera, IHud hud = null,
            bool practice = true, bool warmUp = false, bool lesson = false)
        {
            if (map == null)
                throw new ArgumentNullException(nameof(map));
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            if (camera == null)
                throw new ArgumentNullException(nameof(camera));
            MapData data = GameMaps.DataOf(map);
            bool mapWorld = data != null;
            if (mapWorld && world.Map != data.Id)
                throw new ArgumentException("WolfArena: " + data.Name + " moves through its own MapWorld (Arena.WorldFor)", nameof(world));
            var go = new GameObject("Arena");
            go.transform.SetParent(parent, false);
            var arena = go.AddComponent<Arena>();
            Services.TryGet<GameState>(out var game);
            arena.Rng.Randomize();
            arena.Map = map;
            arena.World = world;
            arena.worldBarriers = mapWorld;
            map.Build(go.transform);
            arena.ZoneCenterGodot = GodotSpace.ToGodot(map.ZoneCenter);
            arena.ZoneStartRadius = ZoneStartFor(map.MapRect, map.ZoneStartRadius, arena.Online);
            arena.Practice = practice && !arena.Online;
            arena.WarmUp = warmUp && !practice && !arena.Online;
            arena.Lesson = lesson && !practice && !warmUp && !arena.Online;     // (Arena.Lesson.cs)
            arena.Mode = arena.Online ? "lonewolf" : "training";
            arena.ModeName = GameState.RECORD_MODES[arena.Mode];        // Game.mode_name(mode)
            if (game != null)
                arena.RoundsToWin = game.RoundsToWin(arena.Online);
            arena.Rules = RoomRules.Active(arena.Online, game?.RoomRules);
            if (arena.NetLoading())
                return arena;               // the session ended during the load: back to the lobby (the map alone here)
            arena.ZoneWall = ZoneWall.Build(go.transform, map, arena);  // _build_zone(): the flood
            arena.Combat = new FighterMatchCombat();                    // (what the round's end reads of the fighters)
            arena.SpawnFighters(camera);
            if (hud != null)
            {
                arena.Hud = hud;
                hud.Bind(arena.Player, arena);
                hud.PausePressed += arena.OpenPause;          // hud.pause_pressed.connect(open_pause)
            }
            arena.BakeNavigation();
            // apply_graphics(), now and on Game.settings_changed; Audio.stop_music(), Audio.play_ambience(...);
            // _render_minimap.call_deferred()
            arena.setup = new ArenaSetup(arena, map, arena.OnApplyGraphics, arena.OnGraphicsLevel, () => arena.Hud);
            arena.setup.Begin();
            WarmUpEffects?.Invoke(arena);                           // Effects.warm_up(self)
            if (arena.NetReady())
                return arena;               // online: _net_setup (the first prep starts on both phones together)
            arena.StartPrep();
            return arena;
        }

        /// <summary>arena.gd _ready's Effects.warm_up(self) (sp-fixnow: it had no caller): every effect once, out of sight,
        /// so its shaders compile during the prep, not on the match's first shot, hit or wall; after the ambience, before
        /// the minimap. Only in play (the Editor's edit mode draws nothing, and its tests count the effects they make).
        /// Tests put theirs in.</summary>
        public static Action<Component> WarmUpEffects = ctx =>
        {
            if (Application.isPlaying)
                Effects.WarmUp(ctx);
        };

        /// <summary>
        /// The boxes `map` moves its fighters through as data: a map of the game's are its collider table (MapWorld:
        /// MapData.Boxes, the barriers off as Godot builds them), the greybox's its own shell.
        /// </summary>
        public static MotionWorld WorldFor(IMapBuilder map)
        {
            switch (map)
            {
                case null:
                    throw new ArgumentNullException(nameof(map));
                case IGameMap game:
                    return MapWorld.Build(game.Data);
                case GreyboxMap _:
                    return GreyboxMap.NewMotionWorld();
                default:
                    throw new ArgumentException("WolfArena: no movement world for a " + map.GetType().Name
                        + " (Arena.Create takes one)", nameof(map));
            }
        }

        void OnDestroy()
        {
            ForgetEmotes();
            keptPick.Write();                   // (the match left before its round was over)
            // _exit_tree: the ambience off; then the map goes with the arena (Godot frees it with its node tree; Unity
            // keeps its meshes, materials, look and navigation until MapBuilder.Dispose), and with it the minimap
            setup?.Leave();
            if (Hud != null)
                Hud.PausePressed -= OpenPause;
            if (Paused)
                Time.timeScale = 1f;
            if (Nav != null)
                Nav.BakeFinished -= OnNavBaked;
            if (Map is IDisposable disposable)
                disposable.Dispose();
            ZoneWall?.Dispose();                // (its mesh and material are the arena's own)
            ZoneWall = null;
            NetExit();                          // _exit_tree's session part (leave_session)
        }

        // _spawn_fighters: the player, named by the profile, at spawn A facing spawn A's yaw (offline: never the guest's
        // end), the bot named "BOT " and one of BOT_NAMES at spawn B facing spawn B's yaw, frozen and holding fire;
        // against the dummy it is the dummy, with endless HP (the player's too: unity/combat); `fighters` holds the
        // two. Both get the gun this player last picked (setup_fighter(bundle, pick): the setting last_pick, a gun of
        // DEFS, else DEFAULT_PICK) and are drawn as the character holding it (the player in the profile's outfit, the
        // bot in the one BundleBody.pick_bot_bundle draws, so the arena's draws stay Godot's); the bot's level (bot.gd
        // configure) comes with STEP 3. Each fighter's death goes to the round's flow (f.died.connect(_on_fighter_died):
        // OnFighterDied).
        void SpawnFighters(Camera camera)
        {
            tryGun = TakeTryGun();
            if (TeamSpawnFighters(camera)) return;      // DUO / SQUAD (Arena.CreateTeam): Arena.Team.cs
            string pick = tryGun.Length != 0 ? tryGun : LastPick();
            if (!Weapons.DEFS.ContainsKey(pick))
                pick = Weapons.DEFAULT_PICK;
            Player = Player.Create(transform, camera, World);
            Player.DisplayName = ProfileName();
            Player.ResetForRound(Map.SpawnA, Map.SpawnAYaw);
            Player.SetLoadout(pick);
            Player.HoldFire = true;
            // (the draws in Godot's order: the name, then BundleBody.pick_bot_bundle's outfit)
            string botName = "BOT " + BOT_NAMES[(int)(Rng.Randi() % (uint)BOT_NAMES.Count)];
            string botBundle = CharacterBundles.PickBotBundle(Rng, (int)Player.Setting("graphics", 1.0), Array.Empty<string>(),
                new[] { Player.ProfileBundle() });      // (never the player's own look)
            Bot = Online ? RemoteFighter.Create(transform, World, NetOpponentBundle(), CharacterModel.GunModel(pick))
                : Bot.Create(transform, World, botBundle, CharacterModel.GunModel(pick));
            Bot.DisplayName = botName;
            Bot.ResetForRound(Map.SpawnB, Map.SpawnBYaw);
            Bot.SetLoadout(pick);
            Bot.Configure(BotLevel(), Player, FirstBot());     // bot.configure(Game.settings.difficulty, player)
            Bot.HoldFire = true;
            Bot.Frozen = true;
            if (Practice)
            {
                Bot.DisplayName = DUMMY_NAME;
                Bot.EndlessHp = true;
                Player.EndlessHp = true;
            }
            Fighters = Array.AsReadOnly(new IFighterView[] { Player, Bot });
            Player.Died += FighterDied;
            Bot.Died += FighterDied;
            Player.Gunshot += OnGunshot;                // fighter.gd: arena.on_gunshot(self), arena.on_footstep(self)
            Bot.Gunshot += OnGunshot;                   // (the arena's senses: Arena.Senses.cs)
            Player.Footstep += OnFootstep;
            Bot.Footstep += OnFootstep;
            NetSpawned();                       // online: the guest's ends, the opponent; _rules_to_fighters
        }

        // int(Game.settings.difficulty): the bot's level, 0 EASY, 1 NORMAL, 2 HARD (a warm-up's: SearchBehind.BotLevel); a
        // new player's is EASY until his first match won (GameState.BotLevel: Core.Rules' BotLadder)
        long BotLevel()
        {
            if (Lesson)
                return 0L;                  // (the led round's page says 1 EASY BOT, also to who plays it again with HARD ones set)
            long level = Services.TryGet<GameState>(out var game) ? game.BotLevel() : GV.Int(Setting("difficulty"));
            return WarmUp ? WolfArena.Game.Online.SearchBehind.BotLevel(level) : level;
        }

        // The bot across from a new player is the first bot (BotRules.FIRST) until he has won three rounds against bots, and so is
        // the led round's, whoever plays it. Asked when a match begins and before each of its rounds.
        bool FirstBot() => Lesson || !Online && Services.TryGet<GameState>(out var game) && game.FirstBot();

        // A round against bots is over: won by the player's side it counts for his first steps (a warm-up's too; not the
        // dummy's, nor a match that is void).
        void CountBotRound(bool won)
        {
            if (won && !Practice && !Online && !invalid && Services.TryGet<GameState>(out var game))
                game.CountBotRound();
        }

        // died(victim, killer, headshot) -> _on_fighter_died: the fighters are the round flow's IFighterViews (a null
        // killer is nobody's kill: the zone, a fall)
        void FighterDied(FighterBase victim, FighterBase killer, bool headshot) =>
            OnFighterDied((IFighterView)victim, killer as IFighterView, headshot);

        /// <summary>
        /// String(Game.profile.name), the player's name: the data lane's GameState's profile once AppRoot registers it
        /// (Services), a new install's (NEW_PLAYER_NAME) until then.
        /// </summary>
        public static string ProfileName() =>
            Services.TryGet<GameState>(out var game) ? GV.Str(game.Profile["name"]) : NEW_PLAYER_NAME;

        /// <summary>int(Game.profile.matches): the profile's matches so far; a new install's 0 until GameState is registered.</summary>
        public static long ProfileMatches() =>
            Services.TryGet<GameState>(out var game) ? GV.Int(game.Profile["matches"]) : 0L;

        /// <summary>
        /// Game.mark(what): "[LoneWolf] what" in the log once a run (the emulator test reads these from logcat), through
        /// the data lane's GameState once AppRoot registers it; nothing until then.
        /// </summary>
        static void Mark(string what)
        {
            if (Services.TryGet<GameState>(out var game))
                game.Mark(what);
        }

        /// <summary>
        /// RoundRules.zone_start_for(map_rect, fallback, online): offline, 0.58 x the diagonal of the map's rect (outside
        /// the walls); online, or for a map without a rect, the map's own (the foundation lane's RoundRules).
        /// </summary>
        public static double ZoneStartFor(Rect mapRect, double fallback, bool online) =>
            RoundRules.ZoneStartFor(new GRect2(mapRect.x, mapRect.y, mapRect.width, mapRect.height), fallback, online);

        // _reset_zone: the zone as a round starts, over the whole hall and still, its wall placed on it. The prep resets it
        // too, so the strip and the map never show the round before's closing zone; the fight's start then draws the spot
        // it closes on (zone_final).
        void ResetZone()
        {
            Elapsed = 0.0;
            ZoneRadius = ZoneStartRadius;
            ZoneState = "stationary";
            ZoneCenterGodot = GodotSpace.ToGodot(Map.ZoneCenter);
            ZoneWarning = "";
            UpdateZoneMesh();
        }

        // _update_zone_mesh: the water outside the zone's circle, from the next picture on.
        void UpdateZoneMesh()
        {
            ZoneWall.Place(transform.TransformPoint(GodotSpace.ToUnity(ZoneCenterGodot)), (float)ZoneRadius);
        }

        // _start_prep for this match: the zone back over the hall, the barriers up, nobody fires, the player free and the
        // bot frozen. A pick round's prep is PREP_TIME, the next round's PREP_SHORT. A pick round (not against the dummy)
        // takes a custom room's forced gun (forced_pick) without the panel; else nobody holds a gun until the pick lands
        // (await_pick: the fists) and the pick panel opens until a second before the prep's end: this player's to pick
        // (on preselected_pick, the cooldowns and the rounds strip), or the bot's to watch while it picks (offline, in
        // 2.5 to 5 s: the prep's ticks). The pair's second round says its gun. The profile's first match shows the HUD's
        // tips (9 s); then the "prep started" mark. The round's deaths and the room's rules come with STEP 2b's next parts.
        void StartPrep()
        {
            if (TeamStartPrep()) return;                // DUO / SQUAD: Arena.Team.cs
            if (LessonStarts()) return;                 // the led first round: Arena.Lesson.cs
            EliminatedBy = new GDict();
            downCause.Clear();
            NetPrep();                          // the round's deaths and items used, the room's rules (_apply_room_rules)
            ResetZone();
            Phase = ArenaPhase.Prep;
            bool pickRound = (RoundIndex - 1) % 2 == 0;
            PrepLeft = pickRound ? PREP_TIME : PREP_SHORT;
            SetBarriers(true);
            Player.HoldFire = true;
            Bot.HoldFire = true;
            Player.Frozen = false;
            Bot.Frozen = true;
            PickNote = "";
            botPickT = -1.0;
            repickOpen = false;                 // (a new prep: no panel of the dummy's CHANGE GUN is up)
            string forced = pickRound && !Practice ? ForcedPick() : tryGun;
            tryGun = "";                        // (once: the training's next prep starts with the panel)
            if (forced != "" && Weapons.DEFS.ContainsKey(forced))
            {
                ApplyPick(forced);
                PickNote = "WEAPON: " + Weapons.DEFS[forced].Name;
                if (Practice)
                    PickIsOver();               // (nothing to wait for: the gate opens as after a pick)
            }
            else if (pickRound)
            {
                PickedWeapon = "";
                Player.AwaitPick();             // (fists only until the pick: never the last pair's gun)
                Bot.AwaitPick();
                IReadOnlyList<bool> strip = Practice ? NoStrip : RoundRules.PickerRows(LastRound(), !NetGuest);
                if (IPick())
                {
                    Hud?.OpenWeaponPick(Weapons.PICKABLE, PreselectedPick(), (float)(PrepLeft - 1.0), OnWeaponPicked,
                        PickCooldowns(), strip);
                }
                else
                {
                    // The same panel read-only, until the bot's pick lands (the HUD watches picked_weapon); the line
                    // under PREPARE says it too once the panel is closed.
                    PickNote = Bot.DisplayName + " IS PICKING THE WEAPON";
                    Hud?.WatchWeaponPick(Weapons.PICKABLE, (float)(PrepLeft - 1.0), Bot.DisplayName, PickCooldowns(), strip);
                    if (!Online)
                        botPickT = Rng.RandfRange(2.5, 5.0);      // (long enough to see the panel it watches)
                }
            }
            else
            {
                PickNote = "WEAPON: " + Player.Gun().Def.Name;
            }
            if (Hud != null && HudTips.Due(RoundIndex, ProfileMatches()))       // (the profile's first two matches)
                Hud.TipsTime = HudTips.SECONDS;
            Mark("prep started");
        }

        // map.set_barriers(on): the map's barriers (their glow, and their Unity colliders at once: a sight check skips
        // them, BarrierBodies), and in the movement's world from the next tick's start (Godot's shapes switch with
        // set_deferred: the fighters' moves of this tick still meet them as they were).
        void SetBarriers(bool on)
        {
            Map.SetBarriers(on);
            barriersWanted = on;
        }

        void FixedUpdate()
        {
            Tick(FighterMotion.Dt);
        }

        /// <summary>
        /// The arena's part of a physics tick of `delta` s (arena.gd _physics_process offline): at the first tick what the
        /// integrity check found before the match (CheckBeforeTheMatch); then the barriers the last tick switched (set_deferred's flush, before this tick's moves), then the prep's: the bot's pick when its time
        /// comes, the countdown (a beep at 3, 2 and 1; the fight at 0), then the fight's clock: against the dummy it counts
        /// up; in a counted fight time_left counts down, the zone moves (_update_zone) and at 0 the time-out decides the
        /// round (the round's end: STEP 2b's next part).
        /// </summary>
        public void Tick(double delta)
        {
            if (standsStill)
                return;                                 // (StandStill: Arena.Round.cs)
            sounds.Tick(delta);
            if (Player != null)
                EmotesTick(delta);                      // (Arena.Emotes.cs)
            CheckBeforeTheMatch();
            if (TeamTick(delta)) return;                // DUO / SQUAD: Arena.Team.cs
            if (LessonTick(delta)) return;              // the led first round: Arena.Lesson.cs
            if (worldBarriers && MapWorld.BarriersOn(World) != barriersWanted)
                MapWorld.SetBarriers(World, barriersWanted);
            NetPhysics(delta);                  // the room's rules; online the player's state (or "back") goes out
            switch (Phase)
            {
                case ArenaPhase.Prep:
                    if (NetHoldsPrep())
                        break;                  // online the first prep starts on both phones together, never alone
                    if (botPickT > 0.0)
                    {
                        botPickT -= delta;
                        if (botPickT <= 0.0)
                        {
                            ApplyPick(BotChoice());
                            PickIsOver();
                        }
                    }
                    PrepLeft -= delta;
                    int n = (int)Math.Ceiling(PrepLeft);
                    if (PrepLeft <= 3.0 && n != lastCount && n > 0)
                    {
                        lastCount = n;        // the HUD draws the prep countdown; this only beeps
                        Play("countdown_beep", -2.0);
                    }
                    if (PrepLeft <= 0.0)
                        StartFight();
                    break;
                case ArenaPhase.Fight:
                    Elapsed += delta;
                    MatchTime += delta;
                    if (Practice)
                    {
                        TimeLeft = Elapsed;          // the clock counts the practice time up
                        RefillPracticeAmmo();
                    }
                    else
                    {
                        TimeLeft -= delta;
                        UpdateZone(delta);
                        if (NetFightTick(delta))
                            break;              // online: the host's settling of the deaths, the guest's wait at 0
                        if (TimeLeft <= 0.0)
                            Timeout();
                    }
                    break;
                case ArenaPhase.End:
                    TickEnd(delta);
                    break;
                case ArenaPhase.Break:
                    TickBreak(delta);
                    break;
            }
        }

        // _ready's last lines (every arena's: team_arena.gd's _ready runs them with super()): what the integrity check found
        // before this match counts for it as well (Guard says each reason once a session), looked up once, at the first tick
        // (call_deferred), in a 1 vs 1, a DUO and a SQUAD alike. (NetPhysics' own lines for it, the 1 vs 1's alone, find it done.)
        void CheckBeforeTheMatch()
        {
            if (!tamperCheckDue)
                return;
            tamperCheckDue = false;
            foreach (string reason in TamperReasons)
            {
                if (guard != null && guard.Flags.Contains(reason))
                {
                    OnTampered(reason);
                    break;
                }
            }
        }

        // _refill_practice_ammo: practice's endless ammo (unity/combat): the gun in hand's reserve full again whenever it
        // holds less than a magazine.
        void RefillPracticeAmmo()
        {
            WolfArena.Core.Rules.Combat.WeaponState w = Player.Weapon();
            if (!w.Infinite() && w.Reserve < w.Def.Mag)
                w.Reserve = w.Def.Reserve;
        }

        // _update_zone: the zone of a counted fight, each tick. Through stage 1 it holds over the whole hall (where stage 2
        // is announced, a warning counts down its last 10 s: never in the 1 vs 1, quiet_stage_change()); from the first
        // tick of stage 2 it shrinks (once: the horn, and THE FLOOD IS COMING where announced), its centre and radius
        // zone_at(elapsed), closed once stage 2 has run out, the water placed round it. A custom room without the zone has
        // neither warning nor closing. Then every fighter the zone hurts (zone_hurts: the living) counts its time outside
        // and takes the zone's damage for it (ZoneDps a second, take_damage's "zone": no armour, the fractions kept).
        void UpdateZone(double delta)
        {
            if (!Rules.Zone())
            {
                ZoneWarning = "";                // a custom room without the zone: it never closes
                return;
            }
            bool quiet = QuietStageChange();
            double toStart = RoundRules.STAGE1_S - Elapsed;
            if (toStart > 0.0 && toStart < 10.0 && !quiet)
            {
                long n = GMath.Ceili(toStart);
                if (n != warnedSeconds || ZoneWarning.Length == 0)
                {
                    warnedSeconds = n;           // (a new text only when its number changes: no string a tick)
                    ZoneWarning = ZoneWarningAt(Elapsed, false);
                }
            }
            else
            {
                ZoneWarning = "";
            }
            sounds.Flood(ZoneWarning.Length != 0, toStart);
            if (Elapsed >= RoundRules.STAGE1_S)
            {
                if (ZoneState == "stationary")
                {
                    ZoneState = "shrinking";
                    Play(WaterSounds.HORN, WaterSounds.HORN_DB);
                    if (!quiet)
                        Hud?.ShowCenter(ArenaRules.FloodComes, 1.6f, FloodTeal, 64);
                }
                (GVec3 center, double radius) = ZoneAt(Elapsed);
                ZoneCenterGodot = center;
                ZoneRadius = radius;
                if (RoundRules.ZoneT(Elapsed, Stage2Time()) >= 1.0)
                    ZoneState = "closed";
                UpdateZoneMesh();
            }
            for (int i = 0; i < Fighters.Count; i++)
            {
                IFighterView f = Fighters[i];
                if (ZoneHurts(f) && !InZone(transform.InverseTransformPoint(f.Position)))
                {
                    outside[i] += delta;
                    if (f is FighterBase fighter)
                        fighter.TakeDamage(ZoneDps(outside[i]) * delta, "zone", null, f.Position, "zone");
                }
            }
        }

        /// <summary>
        /// _update_zone's warning `elapsed` s into the fight: "FLOOD IN n s" through the last 10 s of stage 1
        /// where stage 2 is announced (n the whole seconds left, rounded up), "" otherwise and wherever it comes quietly.
        /// </summary>
        public static string ZoneWarningAt(double elapsed, bool quiet)
        {
            double toStart = RoundRules.STAGE1_S - elapsed;
            return toStart > 0.0 && toStart < 10.0 && !quiet ? GStr.Format(ArenaRules.FloodIn, GMath.Ceili(toStart)) : "";
        }

        /// <summary>
        /// The zone's damage a second to a fighter `outside` s outside it this round (_update_zone): 5 HP for the first
        /// 10 s, 10 to 20 s, then 20.
        /// </summary>
        public static double ZoneDps(double outside) => outside < 10.0 ? 5.0 : (outside < 20.0 ? 10.0 : 20.0);

        /// <summary>_outside[f]: the seconds fighter `f` spent outside the zone (never reset within a round, as the reference).</summary>
        public double Outside(IFighterView f)
        {
            for (int i = 0; i < Fighters.Count; i++)
            {
                if (ReferenceEquals(Fighters[i], f))
                    return outside[i];
            }
            throw new ArgumentException("WolfArena: not a fighter of this arena", nameof(f));
        }

        /// <summary>zone_hurts(f): whether this arena applies the zone's damage to `f`: every living fighter.</summary>
        public bool ZoneHurts(IFighterView f) => IsTeamArena ? TeamZoneHurts(f) : f.Alive;

        /// <summary>stage2_time(): stage 2's length (s), RoundRules.STAGE2_S (a SQUAD's is longer: team_arena.gd).</summary>
        public double Stage2Time() => IsTeamArena ? TeamStage2Time() : RoundRules.STAGE2_S;

        /// <summary>round_time(): the whole fight of a round (s), stage 1 and stage 2.</summary>
        public double RoundTime() => RoundRules.FightTime(Stage2Time());

        /// <summary>stage(): the stage being fought (1 or 2; the HUD's clock and the checks read it).</summary>
        public int Stage() => (int)RoundRules.StageAt(Elapsed);

        /// <summary>stage_left(): what the top clock shows in the fight, the seconds left of the current stage.</summary>
        public double StageLeft() => RoundRules.StageLeft(Elapsed, Stage2Time());

        /// <summary>
        /// zone_next(): seconds until the zone changes state (the HUD's SAFE ZONE strip): to the start of the closing in
        /// stage 1, to its end in stage 2, 0 once closed.
        /// </summary>
        public double ZoneNext() => ZoneState == "closed" ? 0.0 : RoundRules.ZoneNext(Elapsed, Stage2Time());

        /// <summary>
        /// zone_at(t): where the zone is `t` s into this round's fight (Godot space; the bot heads there): its centre, from
        /// the map's centre to zone_final through stage 2, and its radius, from the start radius to ZONE_MIN.
        /// </summary>
        public (GVec3 center, double radius) ZoneAt(double t) =>
            (RoundRules.ZoneCenterAt(t, GodotSpace.ToGodot(Map.ZoneCenter), ZoneFinal, Stage2Time()),
                RoundRules.ZoneRadiusAt(t, ZoneStartRadius, Stage2Time()));

        /// <summary>
        /// zone_final_for(r): where the safe zone closes in round `r` offline (Godot space): a spot of the hall's floor
        /// drawn with the arena's _rng (Rng), a new one every round (online every phone draws the same from the room's key
        /// and the round: the online lanes').
        /// </summary>
        public GVec3 ZoneFinalFor(int r) => Online ? NetZoneFinalFor(r)
            : ZoneFinalFor(Rng.Randi(), HallX, HallZ, Map.Obstacles, GodotSpace.ToGodot(Map.ZoneCenter));

        // the hall's half length and half width (map.HX, map.HZ), inside which the last circle stays: the map's own; the
        // first arena's for a map of no number (the greybox has its shell)
        double HallX => GameMaps.DataOf(Map)?.HX ?? MapBuilder.HX;
        double HallZ => GameMaps.DataOf(Map)?.HZ ?? MapBuilder.HZ;

        /// <summary>
        /// zone_final_for's draw from the seed `seed` (what _rng.randi() gave): a RandomNumberGenerator seeded with it draws
        /// up to ZONE_FINAL_TRIES spots of the hall's floor (x, then z) with the last circle inside the walls (the hall's half
        /// length and half width, `hx` and `hz`: the first arena's MapBuilder.HX / HZ without them; less ZONE_EDGE and a
        /// metre) and takes the first off the cover (no obstacle grown by 1 m holds it), else the
        /// map's centre `zoneCenter` at y 0. (The start circle, from the map's centre, always holds the final one, and the
        /// circles of stage 2 are nested: the centre moves at most 18.9 m in stage 2, less than the 46.5 m the radius
        /// shrinks.) `obstacles` are Godot X / Z footprints (IMapBuilder.Obstacles); Godot's float32 throughout.
        /// </summary>
        public static GVec3 ZoneFinalFor(uint seed, IReadOnlyList<Rect> obstacles, GVec3 zoneCenter) =>
            ZoneFinalFor(seed, MapBuilder.HX, MapBuilder.HZ, obstacles, zoneCenter);

        /// <summary>ZoneFinalFor in a hall of half length `hx` and half width `hz`.</summary>
        public static GVec3 ZoneFinalFor(uint seed, double hx, double hz, IReadOnlyList<Rect> obstacles, GVec3 zoneCenter)
        {
            var rng = new Pcg32(seed);
            double mx = hx - ZONE_EDGE - 1.0;
            double mz = hz - ZONE_EDGE - 1.0;
            for (int i = 0; i < ZONE_FINAL_TRIES; i++)
            {
                float x = (float)rng.RandfRange(-mx, mx);
                float z = (float)rng.RandfRange(-mz, mz);
                bool free = true;
                for (int k = 0; k < obstacles.Count; k++)
                {
                    if (GrownHasPoint(obstacles[k], 1f, x, z))
                    {
                        free = false;
                        break;
                    }
                }
                if (free)
                    return new GVec3(x, 0f, z);
            }
            return new GVec3(zoneCenter.x, 0f, zoneCenter.z);
        }

        // Rect2.grow(by).has_point(Vector2(x, z)) in Godot's float32 (real_t): the rect grown by `by` on every side holds
        // the point from its position up to, not including, its end. Each step is cast back to float: C# may keep more
        // precision between steps (the Editor's Mono does), a cast never does.
        static bool GrownHasPoint(Rect o, float by, float x, float z)
        {
            float px = (float)(o.x - by), pz = (float)(o.y - by);
            float w = (float)(o.width + (float)(by * 2f)), d = (float)(o.height + (float)(by * 2f));
            return !(x < px) && !(z < pz) && !(x >= (float)(px + w)) && !(z >= (float)(pz + d));
        }

        /// <summary>last_round(): the round this match ends with at the latest (FINAL ROUND on its band).</summary>
        public int LastRound() => Math.Min(2 * RoundsToWin - 1, MAX_ROUNDS);

        /// <summary>round_sub(r): the sub-line of round `r`'s band from the score now: FINAL ROUND, MATCH POINT! or "".</summary>
        public string RoundSub(int r) => RoundRules.RoundSub(r, LastRound(), ScorePlayer, ScoreBot, RoundsToWin);

        // _start_fight: a counted match is counted as round 1's fight starts (Game.count_match(mode), once: never against
        // the dummy, never a warm-up); the barriers down, everyone may move and fire, the clock at round_time(), the zone's wall shown in a
        // counted fight (hidden against the dummy), the zone over the hall and the spot it closes on drawn (zone_final:
        // every round, against the dummy too, so the arena's draws stay Godot's), the "match started" mark; then against
        // the dummy, the dummy in sight of the player, the zone off (radius 999) and the centre line; in a counted match,
        // round 1's band (later rounds show theirs at the end of the break); the go sound. A pick round whose pick this
        // player has not made by now closes the panel and takes the preselected gun; a fighter still without the round's
        // gun takes it (_round_gun): never a fight with the fists only.
        void StartFight()
        {
            if (TeamStartFight()) return;               // DUO / SQUAD: Arena.Team.cs
            Phase = ArenaPhase.Fight;
            if (!Practice && !WarmUp && RoundIndex == 1 && !Counted)
            {
                if (Services.TryGet<GameState>(out var game))
                    game.CountMatch(Mode);
                Counted = true;
            }
            NetFightStarts();                   // the guest's wait at the time-out anew; the session file's note
            if (PickedWeapon == "" && (RoundIndex - 1) % 2 == 0 && IPick())
            {
                ClosePick();
                OnWeaponPicked(PreselectedPick());
            }
            if (Player.AwaitingPick)
                Player.SetLoadout(RoundGun());
            if (Bot.AwaitingPick)
                Bot.SetLoadout(RoundGun());
            PickNote = "";
            SetBarriers(false);
            Player.HoldFire = false;
            Bot.HoldFire = false;
            Player.Frozen = false;
            Bot.Frozen = false;
            TimeLeft = RoundTime();
            ZoneWall.Visible = !Practice;
            ResetZone();
            ZoneFinal = ZoneFinalFor(RoundIndex);
            Mark("match started");
            if (Practice)
            {
                PlaceDummy();
                ZoneRadius = 999.0;
                Hud?.ShowCenter(ModeName, 2f, PracticeGold, 80, PracticeLine);
            }
            else if (RoundIndex == 1 && quietRound != RoundIndex)
            {
                // (a rejoin into round 1's prep shows none: _quiet_round)
                Hud?.ShowRoundBanner(RoundIndex, MapName, RoundSub(RoundIndex));
            }
            Play("countdown_go", 0.0);
        }

        /// <summary>
        /// arena.gd _place_dummy: the bot stands still in plain sight of the player's spawn (practice starts at once, with
        /// no search for it), facing the player, and takes every hit without going down.
        /// </summary>
        void PlaceDummy()
        {
            Bot.Frozen = true;
            Bot.HoldFire = true;
            Bot.Place(DummySpot());
            GVec3 d = GodotSpace.ToGodot(Player.transform.localPosition) - GodotSpace.ToGodot(Bot.transform.localPosition);
            Bot.AimYaw = Math.Atan2(-d.x, -d.z);
            dummyEarly = NavReady ? (Vector3?)null : Bot.transform.localPosition;      // (OnNavBaked places it again)
        }

        Vector3? dummyEarly;            // _dummy_early: where the target dummy was placed before the navigation was ready

        /// <summary>
        /// arena.gd dummy_spot(): where the target dummy stands (Unity space, the arena's own): the first clear spot ahead
        /// of the player's spawn (straight ahead first, then a little to the right, then to the left; DUMMY_DISTS metres
        /// away) on the spawn's own floor, seen from the spawn's eye from its feet to its head; the open centre bay when the
        /// map has no such spot. Its rays are the scene's (the map's colliders, MASK_SIGHT, the barriers skipped: open in
        /// the fight, whatever they are now) and its maths Godot's floats.
        /// </summary>
        public Vector3 DummySpot()
        {
            return ClearSpot(GodotSpace.ToGodot(Map.SpawnA), Map.SpawnAYaw, DUMMY_SIDES, DUMMY_DISTS, out Vector3 spot) ? spot
                : GodotSpace.ToUnity(ClosestNavPoint(ZoneCenterGodot));
        }

        // dummy_spot's search: the first place on the floor of `from` (Godot space) where a figure can stand and is seen whole
        // from there, at `sides` degrees from straight ahead of `yaw` and `dists` metres away, in their order.
        bool ClearSpot(GVec3 from, float yaw, IReadOnlyList<double> sides, IReadOnlyList<double> dists, out Vector3 spot)
        {
            Physics.SyncTransforms();        // (the map's colliders as they stand now)
            GVec3 eye = from + Up((float)FighterMotion.EYE_HEIGHT);
            GVec3 ahead = TurnY(new GVec3(0f, 0f, -1f), yaw);
            GVec3 across = TurnY(ahead, (float)(Math.PI * 0.5));
            IReadOnlyList<Collider> skip = Map.BarrierBodies();
            foreach (double side in sides)
            {
                foreach (double dist in dists)
                {
                    GVec3 want = from + TurnY(ahead, (float)(side * (Math.PI / 180.0))) * (float)dist;
                    GVec3 at = ClosestNavPoint(want);
                    float ox = at.x - want.x, oz = at.z - want.z;
                    if (MathF.Sqrt(ox * ox + oz * oz) > SPOT_ROOM)
                        continue;                      // no room to stand there (a crate, a wall)
                    // the floor under that spot (the navigation mesh floats above it): the spawn's own level only, never
                    // a ramp or a roof (GDScript takes the heights' difference in doubles)
                    if (!Ray(at + Up(1.2f), at + Up(-1.8f), skip, out GVec3 feet) || Math.Abs((double)feet.y - from.y) > FLOOR_LEVEL)
                        continue;
                    if (InSight(eye, feet, across, skip))
                    {
                        spot = GodotSpace.ToUnity(feet);
                        return true;
                    }
                }
            }
            spot = default;
            return false;
        }

        // dummy_spot's sight check: every point of the figure standing at `feet` seen from `eye` (the first blocked one
        // ends it).
        bool InSight(GVec3 eye, GVec3 feet, GVec3 across, IReadOnlyList<Collider> skip)
        {
            foreach (double h in SightHeights)
            {
                foreach (double w in SightAcross)
                {
                    GVec3 point = feet + Up((float)h) + across * (float)w;
                    if (Ray(eye, point, skip, out _))
                        return false;
                }
            }
            return true;
        }

        /// <summary>
        /// arena.gd closest_nav_point(): the navigation mesh's closest point to `p` (Godot space, the arena's own), or `p`
        /// itself while there is none (nav_map not valid: before the bake, or a map without navigation, the greybox).
        /// The nearest point in space, as Godot's map_get_closest_point answers (ClosestOnMesh); Unity's mesh floats lower
        /// over the floor than Godot's (NAV_FLOOR_LIFT, MapNavMesh.GODOT_FLOOR_LIFT), so the point's height is Unity's:
        /// dummy_spot() reads its place across and finds the floor under it with a ray.
        /// </summary>
        public GVec3 ClosestNavPoint(GVec3 p)
        {
            if (!NavReady)
                return p;
            Vector3 at = transform.TransformPoint(GodotSpace.ToUnity(p));
            if (!ClosestOnMesh(at, out NavMeshHit hit, out _))
                return p;
            return GodotSpace.ToGodot(transform.InverseTransformPoint(hit.position));
        }

        /// <summary>
        /// The navigation mesh's nearest point to a place of the world within NAV_REACH, measured as Godot measures it
        /// (false: none), and how many looks at the mesh (`looks`) that took. NavMesh.SamplePosition is not that by itself:
        /// what its reach meets straight above or below the place wins over anything beside it, however near. Asked with
        /// NAV_REACH at once, a spot of the hall's floor inside the containers of the high ground came back as their roof,
        /// 2.6 m up, where Godot gives the floor 1.3 to 1.9 m beside it: a bot whose spot in the closing zone lay there
        /// walked out of the zone and up the ramp. So the reach grows, NAV_NEAR first, then twice the last: what the first
        /// reach that meets the mesh finds is less than twice as far as the nearest point; and a point straight above or
        /// below stands only when one look more finds nothing nearer (the floor under a place's own feet stands at once:
        /// half a metre over the look's start, and nothing is nearer). The looks go out from a little under the place, by
        /// what Godot's mesh floats higher than Unity's over the same floors: so every distance is the one Godot compares,
        /// also from a jump or a crate, where a roof is nearly as near as the floor beside it.
        /// It allocates nothing (a bot can ask at every tick of the zone's last seconds, an ally that follows at every one).
        /// </summary>
        public static bool ClosestOnMesh(Vector3 place, out NavMeshHit hit, out int looks)
        {
            var from = new Vector3(place.x, place.y - (MapNavMesh.GODOT_FLOOR_LIFT - NAV_FLOOR_LIFT), place.z);
            float reach = NAV_NEAR;
            looks = 1;
            while (!NavMesh.SamplePosition(from, out hit, reach, NavMesh.AllAreas))
            {
                if (reach >= NAV_REACH)
                    return false;
                reach = Mathf.Min(reach * 2f, NAV_REACH);
                looks++;
            }
            Vector3 way = hit.position - from;
            if (way.x * way.x + way.z * way.z > 1e-6f || (way.y >= 0f && way.y <= NAV_NEAR))
                return true;
            looks++;
            if (NavMesh.SamplePosition(from, out NavMeshHit nearer, Mathf.Abs(way.y) * 0.99f, NavMesh.AllAreas))
                hit = nearer;
            return true;
        }

        // map.nav.bake_finished.connect(_on_nav_baked); map.nav.bake_navigation_mesh(true): the map's navigation baked on
        // the job threads (its sources parsed here, on the main thread); a map without one (the greybox) has none.
        void BakeNavigation()
        {
            if (Map.Root == null || !Map.Root.TryGetComponent(out MapNavMesh nav))
                return;
            Nav = nav;
            nav.BakeFinished += OnNavBaked;
            nav.Bake(true);
        }

        // _nav_ready: the navigation is ready, for closest_nav_point() and the bot (bot.nav_ready); a target dummy that a
        // fight placed before (on the spawn's floor in sight, without the mesh's word on room to stand) and that still
        // stands there is placed again by the full rule.
        void OnNavBaked()
        {
            if (TeamNavBaked()) return;                 // DUO / SQUAD: Arena.Team.cs
            if (this == null)
                return;
            NavReady = true;
            if (Bot != null)
            {
                Bot.NavReady = true;
                if (Practice && Phase == ArenaPhase.Fight && dummyEarly is Vector3 early
                    && Vector3.Distance(Bot.transform.localPosition, early) < 0.1f)
                    PlaceDummy();
            }
            dummyEarly = null;
        }

        // space.intersect_ray(from -> to, MASK_SIGHT, exclude `skip`) in the arena's space (Godot's): the nearest hit's
        // place. Like Godot's ray, a collider it starts inside is not hit, nor a trigger (the hit boxes).
        bool Ray(GVec3 from, GVec3 to, IReadOnlyList<Collider> skip, out GVec3 hitAt)
        {
            Vector3 a = transform.TransformPoint(GodotSpace.ToUnity(from));
            Vector3 b = transform.TransformPoint(GodotSpace.ToUnity(to));
            Vector3 d = b - a;
            float length = d.magnitude;
            hitAt = default;
            if (!(length > 0f))
                return false;
            int n = Physics.RaycastNonAlloc(a, d / length, Hits, length, MASK_SIGHT);
            int best = -1;
            for (int i = 0; i < n; i++)
            {
                if (Skipped(Hits[i].collider, skip))
                    continue;
                if (best < 0 || Hits[i].distance < Hits[best].distance)
                    best = i;
            }
            if (best < 0)
                return false;
            hitAt = GodotSpace.ToGodot(transform.InverseTransformPoint(Hits[best].point));
            return true;
        }

        static bool Skipped(Collider c, IReadOnlyList<Collider> skip)
        {
            for (int i = 0; i < skip.Count; i++)
                if (skip[i] == c)
                    return true;
            return false;
        }

        static GVec3 Up(float k) => new GVec3(0f, k, 0f);

        // Vector3.rotated(Vector3.UP, angle): Godot's Basis(Vector3.UP, angle) * v, the right-handed turn about +Y.
        static GVec3 TurnY(GVec3 v, float angle)
        {
            float c = MathF.Cos(angle);
            float s = MathF.Sin(angle);
            return new GVec3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z);
        }

        static void Play(string sound, double volumeDb, double pitch = 1.0)
        {
            if (Services.TryGet<IAudio>(out var audio))
                audio.Play(sound, volumeDb, pitch);
        }

        // ------------------------------------------------------------------ settings (arena.gd apply_graphics)

        /// <summary>
        /// arena.gd apply_graphics(): the graphics level and the visual effects on the match, as it starts and on
        /// Game.settings_changed: ArenaSetup.Apply, which the online match runs too. Every time the HUD's layout again and
        /// the outlines (apply_outlines); with another level or other visual effects also the outfits' glow on each
        /// fighter's character model (set_glow(g >= 1): a body's glow map, off on LOW).
        /// </summary>
        public void ApplyGraphics() => setup?.Apply();

        void OnApplyGraphics()
        {
            Hud?.ReloadLayout();
            ApplyOutlines();                        // apply_outlines() (Arena.Senses.cs)
        }

        void OnGraphicsLevel(int g)
        {
            foreach (IFighterView f in Fighters)
            {
                CharacterModel model = ModelOf(f);
                if (model != null)
                    model.SetGlow(g >= 1);        // an outfit's emission (CharacterModel.GlowWanted): off on LOW
            }
        }

        // f.model: a fighter's character model (null while it is drawn as a capsule): the glow here, the enemy outline
        // in apply_outlines (Arena.Senses.cs)
        static CharacterModel ModelOf(IFighterView f) => f is Player p ? p.Model : f is Bot b ? b.Model : null;

        /// <summary>
        /// Game.settings[key]: the data lane's GameState's once AppRoot registers it (Services), until then a new install's
        /// (FIXED_SETTINGS over DEFAULT_SETTINGS, as game.gd's settings start).
        /// </summary>
        public static object Setting(string key)
        {
            object v;
            if (Services.TryGet<GameState>(out var game) && game.Settings.TryGetValue(key, out v))
                return v;
            if (GameState.FIXED_SETTINGS.TryGetValue(key, out v) || GameState.DEFAULT_SETTINGS.TryGetValue(key, out v))
                return v;
            throw new KeyNotFoundException("WolfArena: no setting \"" + key + "\"");
        }

        /// <summary>
        /// arena.gd in_zone(): `pos` (Unity space, the arena's own) within the zone's radius on the ground, as GDScript works
        /// it out: Vector2(p.x - zone_center.x, p.z - zone_center.z).length() <= zone_radius (the differences in doubles,
        /// the vector and its length in float32).
        /// </summary>
        public bool InZone(Vector3 pos)
        {
            GVec3 p = GodotSpace.ToGodot(pos);
            var d = new GVec2((float)((double)p.x - ZoneCenterGodot.x), (float)((double)p.z - ZoneCenterGodot.z));
            return d.Length() <= ZoneRadius;
        }

        /// <summary>arena.gd quiet_stage_change(): the 1 vs 1 announces nothing when stage 1 turns into stage 2.</summary>
        public bool QuietStageChange() => !IsTeamArena;

        /// <summary>
        /// arena.gd pick_cooldowns(): the guns on cooldown at this round's pick (gun -> rounds left; none against the dummy).
        /// Worked out again only when the round or the picks changed (the HUD may read it every frame).
        /// </summary>
        public IReadOnlyDictionary<string, int> PickCooldowns()
        {
            if (Practice)
                return NoCooldowns;
            if (cooldownsRound != RoundIndex || cooldownsPicks != picksChanged)
            {
                cooldowns.Clear();
                foreach (KeyValuePair<string, long> kv in RoundRules.Cooldowns(Weapons.PICKABLE, RoundIndex, picks))
                    cooldowns[kv.Key] = (int)kv.Value;
                cooldownsRound = RoundIndex;
                cooldownsPicks = picksChanged;
            }
            return cooldownsView ??= new ReadOnlyDictionary<string, int>(cooldowns);
        }

        // ------------------------------------------------------------------ the weapon pick (combat lane STEP 2)

        readonly Dictionary<long, string> picks = new Dictionary<long, string>();     // arena.gd picks: pick round -> gun
        readonly Dictionary<int, string> picksShown = new Dictionary<int, string>();  // (the same, as IArenaView reads it)
        int picksChanged;               // (picks' writes, for PickCooldowns' cache)
        readonly Dictionary<string, int> cooldowns = new Dictionary<string, int>();
        IReadOnlyDictionary<string, int> cooldownsView;
        int cooldownsRound = -1, cooldownsPicks = -1;
        static readonly IReadOnlyList<bool> NoStrip = Array.AsReadOnly(new bool[0]);
        readonly List<string> botFree = new List<string>();
        readonly KeptPick keptPick = new KeptPick();        // this player's own pick, until its file has it (a team match's too)
        double botPickT = -1.0;         // _bot_pick_t: the bot's pick in (s), offline, while it picks this prep's gun

        // The pick panel Repick opened is up (hud.panels.pick_open, which the arena cannot ask: IHud has no such member):
        // until its pick lands (OnWeaponPicked), the arena closes the panel (ClosePick) or a new prep starts; the panel
        // has no other way to close (hud_panels.gd: finish_pick, close_pick).
        bool repickOpen;

        // hud.close_weapon_pick(): the arena closes the pick panel (no callback).
        void ClosePick()
        {
            repickOpen = false;
            Hud?.CloseWeaponPick();
        }

        // String(Game.settings.get("last_pick", Weapons.DEFAULT_PICK)): the gun this player last picked, as the setting
        // holds it (no GameState: a new install's).
        static string LastPick() =>
            Services.TryGet<GameState>(out var game) && game.Settings.TryGetValue("last_pick", out object v) && v is string id
                ? id
                : Weapons.DEFAULT_PICK;

        // The gun the page GUNS wants to try (GameState.TryGun), taken once at the match's start: against the dummy it is in hand
        // from the first prep on, without the pick panel, and never kept as this player's own pick. "": none, or one that is no gun.
        string tryGun = "";

        string TakeTryGun()
        {
            if (!Services.TryGet<GameState>(out var game))
                return "";
            string id = game.TryGun;
            game.TryGun = "";
            return Practice && Weapons.GunIds().Contains(id) ? id : "";
        }

        // forced_pick(): a custom room's gun for this pick round without the pick panel (RoomRules.ForcedGun: its fixed gun
        // or one drawn), "" for the panel; offline the draw is the arena's _rng's (online the match's seed: Arena.Net.cs).
        // Never a draw for today's rules.
        string ForcedPick() => Rules.Custom ? Rules.ForcedGun(Online ? NetGunDraw() : Rng.Randi()) : "";

        // _i_pick(): this player picks the first pair's gun, then every other pair's (online the guest the other pairs).
        bool IPick() => ((RoundIndex - 1) / 2 % 2 == 0) != NetGuest;

        // _bot_choice(): the bot's pick: one of the guns free this round (RoundRules.cooldown_left 0), drawn with _rng;
        // none free: legal_pick(DEFAULT_PICK).
        string BotChoice()
        {
            botFree.Clear();
            foreach (string g in Weapons.PICKABLE)
                if (RoundRules.CooldownLeft(g, RoundIndex, picks) == 0)
                    botFree.Add(g);
            if (botFree.Count == 0)
                return LegalPick(Weapons.DEFAULT_PICK);
            return botFree[(int)(Rng.Randi() % (uint)botFree.Count)];
        }

        /// <summary>
        /// arena.gd preselected_pick(): the gun the pick panel starts on and the one taken when nothing is chosen in time:
        /// the last one this player picked (the setting last_pick), or the first free gun when that one rests.
        /// </summary>
        public string PreselectedPick() => LegalPick(LastPick());

        /// <summary>
        /// arena.gd legal_pick(id): `id` when it may be picked for this round, else the first free gun (both phones alike);
        /// against the dummy any gun of DEFS (else DEFAULT_PICK).
        /// </summary>
        public string LegalPick(string id)
        {
            if (Practice)
                return id != null && Weapons.DEFS.ContainsKey(id) ? id : Weapons.DEFAULT_PICK;
            return RoundRules.LegalPick(id, Weapons.PICKABLE, RoundIndex, picks);
        }

        /// <summary>
        /// arena.gd repick(): against the target dummy the weapon pick opens again during the fight (the HUD's CHANGE GUN
        /// slot), so guns can be compared without leaving the match; both fighters get the new gun at once.
        /// </summary>
        public void Repick()
        {
            if (Practice && Phase == ArenaPhase.Fight && Hud != null && !repickOpen)
            {
                repickOpen = true;
                Hud.OpenWeaponPick(Weapons.PICKABLE, RoundGun(), (float)PREP_TIME, OnWeaponPicked);
            }
        }

        /// <summary>arena.gd _round_gun(): the round's gun, picked_weapon (DEFAULT_PICK until a pick).</summary>
        public string RoundGun() => Weapons.DEFS.ContainsKey(PickedWeapon) ? PickedWeapon : Weapons.DEFAULT_PICK;

        /// <summary>
        /// arena.gd _on_weapon_picked(id): this phone's player picked (or the pick timer ran out on its turn): the legal
        /// gun, kept as the setting last_pick (KeptPick: its file is written when the round is over), and every fighter gets
        /// it (_apply_pick).
        /// </summary>
        public void OnWeaponPicked(string id)
        {
            repickOpen = false;
            if (id == null || !Weapons.DEFS.ContainsKey(id))
                id = Weapons.DEFAULT_PICK;
            id = LegalPick(id);
            keptPick.Set(id);
            ApplyPick(id);
            PickIsOver();
            NetPicked(id);                      // online: the pick to the other phone ("pick")
        }

        // Nobody is left who picks (the round's one pick in a 1 vs 1; DUO and SQUAD here have one player, their bots pick
        // meanwhile): the prep goes on as a round's without a pick, PICK_SEEN_S later, and never lasts longer than it would
        // have. Against the target dummy nobody gets ready behind the gate: it opens as soon as the gun was seen. `late`: s
        // the news took from the other phone. Unity's own: the Godot game waits out the pick's time.
        void PickIsOver(double late = 0.0)
        {
            if (Phase == ArenaPhase.Prep)
                PrepLeft = Math.Min(PrepLeft, RoundRules.PICK_SEEN_S + (Practice ? 0.0 : PREP_SHORT) - late);
        }

        // _apply_pick(id): the round's gun (it rests for the next rounds' picks in a counted match), every fighter's kit
        // (set_loadout), the prep's line (whose pick it was) and the "weapon picked" mark.
        void ApplyPick(string id)
        {
            PickedWeapon = id;
            if (!Practice)
            {
                long round = RoundRules.PickRoundOf(RoundIndex);
                picks[round] = id;
                picksShown[(int)round] = id;
                picksChanged++;
            }
            Player.SetLoadout(id);
            Bot.SetLoadout(id);
            PickNote = IPick() ? "" : Bot.DisplayName + " PICKED: " + Weapons.DEFS[id].Name;
            Mark("weapon picked: " + id);
        }

        // ------------------------------------------------------------------ IArenaView (arena.gd's state for the HUD)

        int IArenaView.Phase => (int)Phase;
        float IArenaView.PrepLeft => (float)PrepLeft;
        float IArenaView.TimeLeft => (float)TimeLeft;
        float IArenaView.Elapsed => (float)Elapsed;
        float IArenaView.MatchTime => (float)MatchTime;
        float IArenaView.ZoneRadius => (float)ZoneRadius;
        Vector3 IArenaView.ZoneCenter => GodotSpace.ToUnity(ZoneCenterGodot);
        IFighterView IArenaView.Player => Player.Fighter;
        IFighterView IArenaView.Bot => Bot;

        /// <summary>picks: pick round -> the gun picked (never against the dummy).</summary>
        public IReadOnlyDictionary<int, string> Picks => picksShown;

        public string MapName => Map.MapName;
        public Rect MapRect => Map.MapRect;
        public IReadOnlyList<Rect> Obstacles => Map.Obstacles;

        /// <summary>minimap_texture: _render_minimap's image of the floor plan; null until it is drawn (and without graphics).</summary>
        public Texture MinimapTexture => setup?.Minimap;

        float IArenaView.StageLeft() => (float)StageLeft();
        float IArenaView.ZoneNext() => (float)ZoneNext();

        internal static NotSupportedException NotYet(string member, string step) =>
            new NotSupportedException("WolfArena: Arena." + member + " comes with unity/arena STEP " + step);
    }
}
