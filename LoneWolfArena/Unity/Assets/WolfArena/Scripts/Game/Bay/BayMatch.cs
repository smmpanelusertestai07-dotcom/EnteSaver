// MONSOON BAY's match: the player with today's body, camera and HUD on the big map, nineteen bots (BayMatchBots.cs), what lies
// on the ground (BayMatchLoot.cs) and the water by the clock (BayWater): the river rises in steps, the nine places are flooded
// one after the other, each told before; the last one who stands has won. The HUD reads it as it reads the hall (IArenaView);
// what is the bay's own on the screen is UI.Hud/BayHud.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Save;

namespace WolfArena.Game.Bay
{
    /// <summary>The way into the bay: the lobby's PLAY asks for it, the Arena scene's entry takes it once.</summary>
    public static class BayStart
    {
        public static bool Wanted { get; set; }
        /// <summary>The next match's seed (0: any), once: the speed test plays always the same one.</summary>
        public static ulong Seed { get; set; }

        /// <summary>The next match is the bay's. (The loading page goes on to its scene, or who asks does.)</summary>
        public static void Go()
        {
            Wanted = true;
            if (Services.TryGet<GameState>(out var game))
                game.TeamMatch = new GDict();
        }

        public static bool Take()
        {
            bool was = Wanted;
            Wanted = false;
            return was;
        }

        public static ulong TakeSeed()
        {
            ulong seed = Seed;
            Seed = 0;
            return seed;
        }
    }

    [DefaultExecutionOrder(-5)]                                   // (the water of a tick before the fighters' ticks)
    public sealed partial class BayMatch : MonoBehaviour, IArenaView
    {
        static readonly IReadOnlyDictionary<int, string> NoPicks = new Dictionary<int, string>();
        static readonly IReadOnlyDictionary<string, int> NoCooldowns = new Dictionary<string, int>();
        static readonly Color Cream = new Color32(0xF3, 0xEB, 0xD8, 255), Marigold = new Color32(0xF0, 0xA2, 0x1C, 255);

        ArenaSetup setup;
        IFighterView[] fighters = Array.Empty<IFighterView>();
        string place = "";
        float placeIn;

        public BayWorld World { get; private set; }
        public MotionWorld Motion { get; private set; }
        public Player You { get; private set; }
        public IHud Hud { get; private set; }
        public BayWater Water { get; private set; }
        public BayWaterView WaterView { get; private set; }
        public double Clock => Town.Clock;
        Transform eye;                                            // the camera
        public string Place => place;
        /// <summary>More than the player are in it.</summary>
        public bool Many => fighters.Length > 1;
        public int AliveCount { get; private set; } = 1;
        public int YourKills => Me.Kills;
        /// <summary>One man stands: the match is played (the player may be out long before, BayMatchEnd.cs).</summary>
        public bool Over => Town.Winner != null;

        /// <summary>The match with so many `bots` (0: the player walks alone) of a `level` (-1: the page's EASY, NORMAL, HARD).</summary>
        public static BayMatch Create(Transform parent, Camera camera, IHud hud, ulong seed = 0, int bots = 0, int level = -1)
        {
            BayMatch m = Begin(parent, camera, () => hud, seed, bots, level);
            m.Make();
            return m;
        }

        /// <summary>The same match, made part after part under a page that says how far it is (BayMatchMake.cs): Make goes on with it. Its
        /// screen `hud` is made last.</summary>
        public static BayMatch Begin(Transform parent, Camera camera, Func<IHud> hud, ulong seed = 0, int bots = 0, int level = -1)
        {
            var go = new GameObject("Bay match");
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<BayMatch>();
            m.enabled = false;                                   // (no tick before all is there)
            m.parts = m.Parts(camera, hud, seed, bots, level).GetEnumerator();
            return m;
        }

        IEnumerable<float> Parts(Camera camera, Func<IHud> hud, ulong seed, int bots, int level)
        {
            World = new BayWorld();
            yield return 0.03f;
            Motion = World.NewMotionWorld();
            yield return 0.05f;
            foreach (float done in World.Parts(transform))
                yield return 0.05f + 0.6f * done;
            if (seed == 0)
                seed = (ulong)DateTime.UtcNow.Ticks;
            eye = camera != null ? camera.transform : transform;
            Water = BayWater.Fair(World.Map, seed);
            WaterView = new BayWaterView(World, Water, Motion);
            BaySplashes.Put(World, Water, this, eye);
            yield return 0.67f;
            KnowWays();
            Physics.SyncTransforms();
            yield return 0.69f;
            You = Player.Create(transform, camera, Motion);
            You.DisplayName = Arena.ProfileName();
            You.ResetForRound(World.SpawnA, World.SpawnAYaw);
            string pick = Arena.Setting("last_pick") as string;
            You.SetLoadout(pick != null && Weapons.DEFS.ContainsKey(pick) ? pick : Weapons.DEFAULT_PICK);
            fighters = new IFighterView[] { You };
            World.Watch(camera);
            yield return 0.71f;
            foreach (float done in MakeMen(seed, bots, level))
                yield return 0.71f + 0.24f * done;
            Hud = hud?.Invoke();                                 // (from here on in one part: who goes back meanwhile leaves no half screen)
            if (Hud != null)
            {
                Hud.Bind(You, this);
                Hud.PausePressed += OpenPause;
                if (bots > 0)
                    Hud.FeedLines = 3;
            }
            setup = new ArenaSetup(this, World, null, null, () => Hud);
            setup.Begin();
        }

        void FixedUpdate() => Tick();

        /// <summary>One tick of the match: who thinks, the water, what lies there, how it stands (the bodies tick themselves).</summary>
        public void Tick()
        {
            MenTick(FighterMotion.Dt);
            WaterTick(FighterMotion.Dt);
            LootTick(FighterMotion.Dt);
            MarkTick();
            HitTick();
            CountTick();
            WatchTick();
            OverTick();
            WeaponState w = You.Weapon();
            if (!Many && !w.Infinite() && w.Reserve < w.Def.Mag)
                w.Reserve = w.Def.Reserve;                       // (alone there is nothing to pick up)
            if (You.transform.localPosition.y < -6f)
                You.Place(World.SpawnA);
        }

        void Update()
        {
            World.Frame(Time.deltaTime);
            WaterView.Frame(Time.deltaTime);
            lootView?.Frame(eye, Time.deltaTime);
            placeIn -= Time.deltaTime;
            if (placeIn > 0f)
                return;
            placeIn = 0.5f;
            Vector3 p = You.transform.localPosition;
            string now = World.Map.PlaceAt(p.x, -p.z);
            if (now == place)
                return;
            place = now;
            if (now != "" && Clock > saidUntil && !InBoats)
                Hud?.ShowPlace(now, 2.2f);
        }

        void OnDestroy()
        {
            parts?.Dispose();
            setup?.Leave();
            if (Hud != null)
                Hud.PausePressed -= OpenPause;
            WaterView?.Dispose();
            lootView?.Dispose();
            boats?.Dispose();
            World?.Dispose();
        }

        // ------------------------------------------------------------------ what the HUD reads

        public int Phase => 1;
        public float PrepLeft => 0f;
        public float TimeLeft => (float)Clock;
        public float Elapsed => (float)Clock;
        public float MatchTime => (float)Clock;
        public int RoundIndex => 1;
        public int RoundsToWin => 1;
        public int ScorePlayer => 0;
        public int ScoreBot => 0;
        public string PickedWeapon => You.WeaponId(0);
        public string PickNote => "";
        public string Mode => "bay";
        public string ModeName => World.MapName;
        public bool Practice => false;
        public bool Online => false;
        public int Stage() => 1;
        public float StageLeft() => (float)NextIn;
        public string ZoneState => Water.DryFields == 0 ? "closed" : Rising ? "shrinking" : "stationary";
        public float ZoneRadius => World.ZoneStartRadius;
        public Vector3 ZoneCenter => Vector3.zero;
        public string ZoneWarning => ZoneDanger ? "DEEP WATER: GET TO DRY GROUND!" : "";
        public bool ZoneDanger => You.Wet > 0.0 && You.IsAlive;
        public float ZoneNext() => (float)NextIn;
        public bool InZone(Vector3 pos) => true;
        public bool QuietStageChange() => true;
        public IReadOnlyDictionary<int, string> Picks => NoPicks;
        public IReadOnlyDictionary<string, int> PickCooldowns() => NoCooldowns;
        public string PreselectedPick() => PickedWeapon;
        public string LegalPick(string id) => id;
        public GDict EliminatedBy { get; } = new GDict();
        public string WatchedPlayerId(IFighterView f) => "";
        public IReadOnlyList<IFighterView> Fighters => fighters;
        IFighterView IArenaView.Player => You;
        public IFighterView Bot => null;
        public string MapName => World.MapName;
        public Rect MapRect => World.MapRect;
        public Texture MinimapTexture => World.MapPicture;
        public IReadOnlyList<Rect> Obstacles => World.Obstacles;
        public IReadOnlyList<GDict> ScoreboardRows() => Array.Empty<GDict>();
        public void Repick() { }
    }
}
