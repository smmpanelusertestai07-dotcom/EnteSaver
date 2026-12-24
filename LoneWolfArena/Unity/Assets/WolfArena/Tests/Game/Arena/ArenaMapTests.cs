using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The arena on the world lane's map (unity/arena STEP 2b: MapBuilder, the whole CARGO CAGE, in place of the greybox).
    /// Arena.WorldFor gives each map its movement's world (MapWorld for MapBuilder: every box of MapColliders); the spawn
    /// barriers are up for the prep in the map at once and in the movement's world from the next tick, and down from the
    /// tick after the fight starts (set_barriers' set_deferred); _ready bakes the map's navigation on the job threads
    /// (closest_nav_point() is the point itself until the bake, the mesh's closest point after it, and bot.nav_ready),
    /// and dummy_spot() on the baked map finds Godot's candidate (Goldens/Arena/dummy_spot.json "map": 14 degrees to the
    /// right, 10 m out) within the meshes' difference at an edge; apply_graphics() runs as the match starts (the HUD's
    /// layout, the level's quality level with its URP asset and so its MSAA, the level's 3D scale handed to PerfGovernor,
    /// the sun's shadows from MEDIUM up, the map's quality) and on each settings change, all of it but the layout only
    /// when the level or the visual effects changed. The Editor's edit mode sends no OnDestroy: the tests free the map as
    /// _exit_tree's port does (MapBuilder.Dispose), and put the Editor's quality level back.
    /// </summary>
    public class ArenaMapTests
    {
        static GDict golden;

        GameObject parent;
        Camera camera;
        float scale3D;
        int qualityLevel;
        Arena arena;

        static GDict Spots => golden ??= Golden.Load("dummy_spot.json");

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();          // no GameState: a new install's settings
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            GraphicsLevels.ShortSide = () => 720;       // (a screen every level's share of is under its lines: Godot's scales)
            qualityLevel = QualitySettings.GetQualityLevel();
            parent = new GameObject("ArenaMapTests");
            camera = new GameObject("ArenaMapTests camera", typeof(Camera)).GetComponent<Camera>();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            if (arena != null && arena.Map is IDisposable map)
                map.Dispose();
            arena = null;
            FreeMaterials(parent);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
            GraphicsLevels.SunShadowMap = 0;            // (the edit mode sends no OnDestroy: the match never left)
            GraphicsLevels.ShortSide = GraphicsLevels.TheScreensShortSide;
            ThisPhone.AskTheDevice();
            if (QualitySettings.GetQualityLevel() != qualityLevel)
                QualitySettings.SetQualityLevel(qualityLevel, true);
        }

        // The greybox's and the capsules' materials, made at run time (MapBuilder.Dispose frees the map's own). The
        // fighters' models first take their bodies off as a model's OnDestroy does (the edit mode sends none): a body worn
        // here (a bot's from HIGH up, BLAZE RUNNER's among them) would otherwise keep a wearer in the bodies' cache, and
        // the next fixture's last wearer (the shader warm-up's fighters) could not let it go.
        static void FreeMaterials(GameObject under)
        {
            foreach (CharacterModel m in under.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            foreach (var r in under.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial != null)
                    Object.DestroyImmediate(r.sharedMaterial);
            }
        }

        // One physics tick in Godot's tree order: the arena's _physics_process, then its children's (the player, the bot).
        static void TickAll(Arena a)
        {
            a.Tick(FighterMotion.Dt);
            a.Player.Tick();
            a.Bot.Tick();
        }

        [Test]
        public void EachMapMovesItsFightersThroughItsOwnBoxes()
        {
            Assert.That(Arena.WorldFor(new MapBuilder()).Count, Is.EqualTo(MapColliders.COUNT), "MapBuilder: MapWorld, its colliders as data");
            Assert.That(Arena.WorldFor(new GreyboxMap()).Count, Is.EqualTo(GreyboxMap.Boxes().Count), "the greybox: its shell");
            Assert.Throws<ArgumentNullException>(() => Arena.WorldFor(null));
            Assert.Throws<ArgumentException>(() => Arena.WorldFor(new RecordingMap()), "a map it does not know");
            Assert.Throws<ArgumentException>(() => Arena.Create(parent.transform, new MapBuilder(), GreyboxMap.NewMotionWorld(), camera),
                "the world lane's map with another world");
            Assert.That(parent.transform.childCount, Is.Zero, "nothing built for a refused world");
        }

        [Test]
        public void TheBarriersHoldThePrepInTheMapAtOnceAndInTheMovementFromTheNextTick()
        {
            arena = Arena.Create(parent.transform, new MapBuilder(), camera);
            Assert.That(arena.Map, Is.InstanceOf<MapBuilder>());
            Assert.That(arena.World.Count, Is.EqualTo(MapColliders.COUNT));
            IReadOnlyList<Collider> barriers = arena.Map.BarrierBodies();
            Assert.That(barriers.Count, Is.EqualTo(MapColliders.BARRIER_COUNT));
            foreach (Collider c in barriers)
                Assert.That(c.enabled, Is.True, "the prep: the map's barriers up");
            Assert.That(MapWorld.BarriersOn(arena.World), Is.False, "built off as Godot's; _start_prep's switch waits for the tick");
            TickAll(arena);
            Assert.That(MapWorld.BarriersOn(arena.World), Is.True, "up from the first tick");

            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            foreach (Collider c in barriers)
                Assert.That(c.enabled, Is.False, "the fight: the map's barriers down");
            Assert.That(MapWorld.BarriersOn(arena.World), Is.True, "the fighters' moves of the fight's first tick still meet them");
            arena.Player.Tick();
            arena.Bot.Tick();
            TickAll(arena);
            Assert.That(MapWorld.BarriersOn(arena.World), Is.False, "gone from the next tick");
        }

        [UnityTest]
        public IEnumerator TheArenaBakesTheMapsNavigationAndTheDummyStandsAtGodotsCandidate()
        {
            arena = Arena.Create(parent.transform, new MapBuilder(), camera);
            var map = (MapBuilder)arena.Map;
            Assert.That(arena.Nav, Is.SameAs(map.Nav), "map.nav");
            Assert.That(arena.Nav.Baking, Is.True, "bake_navigation_mesh(true): on the job threads");
            Assert.That(arena.NavReady, Is.False);
            var spawnA = GodotSpace.ToGodot(map.SpawnA);
            Assert.That(arena.ClosestNavPoint(spawnA), Is.EqualTo(spawnA), "before the bake: the point itself");
            float until = Time.realtimeSinceStartup + 30f;
            while (!arena.NavReady && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(arena.NavReady, Is.True, "_on_nav_baked within 30 s");
            Assert.That(arena.Bot.NavReady, Is.True, "bot.nav_ready");
            GVec3 closest = arena.ClosestNavPoint(spawnA);
            Assert.That(Flat(closest, spawnA), Is.LessThan(1e-3), "spawn A is on the mesh (Godot's closest: itself, 0.5 m up)");
            Assert.That(closest.y, Is.InRange(0f, MapNavMesh.GODOT_FLOOR_LIFT), "Unity's mesh floats over the floor, lower than Godot's");
            // a spot of the closing zone on the hall's floor inside the high ground's containers (nav_dump.json's
            // under_high_ground_b_goal): the floor beside them, as Godot's, not their roof 2.6 m over it
            GVec3 under = arena.ClosestNavPoint(new GVec3(5f, 0f, 2.6f));
            Assert.That(under.y, Is.LessThan(MapNavMesh.GODOT_FLOOR_LIFT), "on the floor: " + V(under));
            Assert.That(Flat(under, new GVec3(3.75f, 0f, 2.6f)), Is.LessThanOrEqualTo(0.35), "Godot's point beside the containers: " + V(under));

            // dummy_spot(): Godot's candidate, DUMMY_SIDES' -14 at DUMMY_DISTS' 10 m (nearer the middle, crates and the
            // container's ramp stand in the way), within SPOT_ROOM of it, on the spawn's floor
            var godot = (GDict)Spots["map"];
            double side = Golden.D(godot["side_deg"]) * (Math.PI / 180.0), dist = Golden.D(godot["dist"]);
            double yaw = map.SpawnAYaw;
            // the stick's way from spawn A (Basis(UP, yaw) * (0, 0, -1)) turned by `side`
            double ax = -Math.Sin(yaw), az = -Math.Cos(yaw);
            double wx = Math.Cos(side) * ax + Math.Sin(side) * az, wz = -Math.Sin(side) * ax + Math.Cos(side) * az;
            var candidate = new GVec3((float)(spawnA.x + wx * dist), spawnA.y, (float)(spawnA.z + wz * dist));
            GVec3 spot = GodotSpace.ToGodot(arena.DummySpot());
            GVec3 godotSpot = Golden.G(godot["spot"]);
            string line = "dummy_spot() on the map: " + V(spot) + ", Godot's " + V(godotSpot) + " (" + Cm(Flat(spot, godotSpot))
                + " apart), the candidate " + V(candidate);
            TestContext.WriteLine(line);
            Debug.Log("WolfArena test: " + line);
            Assert.That(Flat(spot, candidate), Is.LessThanOrEqualTo(0.35), "Godot's candidate, within SPOT_ROOM");
            Assert.That(spot.y, Is.EqualTo(0f).Within(1e-3f), "on the spawn's floor");
            Assert.That(Flat(spot, godotSpot), Is.LessThanOrEqualTo(0.35), "near Godot's spot");
        }

        [UnityTest]
        public IEnumerator ADummyPlacedBeforeTheNavigationIsPlacedAgainByTheFullRule([Values] bool stillThere)
        {
            arena = Arena.Create(parent.transform, new MapBuilder(), camera);
            for (int i = 0; i < 1200 && arena.Phase != ArenaPhase.Fight; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "the fight began");
            Assert.That(arena.NavReady, Is.False, "before the bake was done (its news comes with a frame)");
            Vector3 early = arena.Bot.transform.localPosition;
            // on a crate, as the search without the mesh may leave it: the mesh's word moves it off; or moved since
            GVec3 godotSpot = Golden.G(((GDict)Spots["map"])["spot"]);
            arena.Bot.AimYaw = 2.5;
            Vector3 moved = early + new Vector3(0.5f, 0f, 0f);
            if (!stillThere)
                arena.Bot.Place(moved);
            float until = Time.realtimeSinceStartup + 30f;
            while (!arena.NavReady && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(arena.NavReady, Is.True, "_on_nav_baked within 30 s");
            Vector3 now = arena.Bot.transform.localPosition;
            if (stillThere)
            {
                Assert.That(Vector3.Distance(now, arena.DummySpot()), Is.LessThan(1e-4f), "dummy_spot() with the mesh");
                Assert.That(Flat(GodotSpace.ToGodot(now), godotSpot), Is.LessThanOrEqualTo(0.35), "near Godot's spot");
                Assert.That(arena.Bot.AimYaw, Is.Not.EqualTo(2.5), "_place_dummy again: facing the player");
            }
            else
            {
                Assert.That(Vector3.Distance(now, moved), Is.LessThan(1e-4f), "moved since: left where it is");
                Assert.That(arena.Bot.AimYaw, Is.EqualTo(2.5));
            }
        }

        [Test]
        public void ApplyGraphicsSetsTheLevelUpAsTheMatchStartsAndOnEachChange()
        {
            var game = new GameState(new NoFiles(), null, null, null);
            game.Settings["graphics"] = 2L;
            game.Settings["visual_effects"] = true;
            Services.Register(game);
            var map = new RecordingMap();
            var hud = new LayoutHud();
            arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera, hud);
            Assert.That(hud.Reloads, Is.EqualTo(1), "hud.reload_layout()");
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2 }), "map.apply_quality(g)");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(1f), "HIGH's 3D scale");
            AssertQualityLevel(2, 2, "HIGH");
            Assert.That(map.Sun.shadows, Is.EqualTo(LightShadows.Soft), "sun.shadow_enabled = g >= 1");
            var governor = arena.GetComponentInChildren<PerfGovernor>();
            Assert.That(governor, Is.Not.Null, "PerfGovernor.attach(self, scale)");
            Assert.That(governor.Ceiling, Is.EqualTo(1.0));

            game.Settings["sens_general"] = 120L;            // another setting saved: the layout again, nothing else
            game.EmitSettingsChanged();
            Assert.That(hud.Reloads, Is.EqualTo(2));
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2 }), "the same level and effects: set up once");

            game.Settings["graphics"] = 0L;
            game.EmitSettingsChanged();
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2, 0 }), "LOW");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.7f), "LOW's 3D scale");
            AssertQualityLevel(0, 1, "LOW");
            Assert.That(map.Sun.shadows, Is.EqualTo(LightShadows.None), "LOW: the sun casts no shadows");
            Assert.That(arena.GetComponentsInChildren<PerfGovernor>().Length, Is.EqualTo(1), "the scene's one governor");
            Assert.That(governor.Ceiling, Is.EqualTo((double)0.7f), "the viewport's float");

            game.Settings["visual_effects"] = false;
            game.EmitSettingsChanged();
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2, 0, 0 }), "the visual effects changed: set up again");
            Assert.That(hud.Reloads, Is.EqualTo(4));
            Assert.That(map.Sun.shadows, Is.EqualTo(LightShadows.None));

            game.Settings["graphics"] = 1L;
            game.EmitSettingsChanged();
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2, 0, 0, 1 }), "MEDIUM");
            Assert.That(map.Sun.shadows, Is.EqualTo(LightShadows.Soft), "MEDIUM: the sun's shadows again");
            AssertQualityLevel(1, 1, "MEDIUM");

            // an arena gone (the edit mode sends no OnDestroy) follows the settings no more
            FreeMaterials(arena.gameObject);
            Object.DestroyImmediate(arena.gameObject);
            game.Settings["graphics"] = 3L;
            game.EmitSettingsChanged();
            Assert.That(map.Qualities, Is.EqualTo(new[] { 2, 0, 0, 1 }));
            Assert.That(hud.Reloads, Is.EqualTo(5));
            AssertQualityLevel(1, 1, "a gone arena's");
            arena = null;
        }

        /// Unity's own: EXTREME on a phone that does not hold it is drawn as HIGH, in everything (ThisPhone.Draws). The player's
        /// setting stays EXTREME, and on a phone that holds it it is EXTREME.
        [TestCase(3700, "Mali-G57 MC2", 2, 2048)]
        [TestCase(3700, "Adreno (TM) 740", 2, 2048)]           // a strong chip with 4 GB
        [TestCase(7400, "Mali-G57 MC2", 2, 2048)]              // memory to spare and a middle chip
        [TestCase(7400, "Adreno (TM) 740", 3, 4096)]
        public void ExtremeIsDrawnAsHighOnAPhoneThatDoesNotHoldIt(int memoryMb, string gpu, int level, int shadow)
        {
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => memoryMb;
            ThisPhone.Gpu = () => gpu;
            var game = new GameState(new NoFiles(), null, null, null);
            game.Settings["graphics"] = 3L;
            Services.Register(game);
            var map = new RecordingMap();
            arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera);
            Assert.That(map.Qualities, Is.EqualTo(new[] { level }), "map.apply_quality(g): its look, its lamps, its decoration");
            AssertQualityLevel(level, 2, "EXTREME");
            Assert.That(GraphicsLevels.SunShadowMap, Is.EqualTo(shadow), "the sun's shadow map");
            Assert.That(ShaderWarmup.LevelNow(), Is.EqualTo(level), "the programs made before the match are this level's");
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(3), "the setting is the player's");
            game.Settings["graphics"] = 2L;
            game.EmitSettingsChanged();
            Assert.That(map.Qualities, Is.EqualTo(level == 2 ? new[] { 2 } : new[] { 3, 2 }), "HIGH after it: nothing new to set up where it was HIGH");
            AssertQualityLevel(2, 2, "HIGH");
        }

        [Test]
        public void ANewInstallPlaysAtMediumWithoutAGameState()
        {
            QualitySettings.SetQualityLevel(3, true);       // whatever was up before (here EXTREME)
            var map = new RecordingMap();
            arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera);
            Assert.That(map.Qualities, Is.EqualTo(new[] { 1 }), "DEFAULT_SETTINGS graphics: MEDIUM");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.85f), "MEDIUM's 3D scale");
            AssertQualityLevel(1, 1, "MEDIUM");
            Assert.That(map.Sun.shadows, Is.EqualTo(LightShadows.Soft), "MEDIUM: the sun casts shadows");
            Assert.That(Arena.Setting("visual_effects"), Is.EqualTo(true));
            Assert.That(Arena.Setting("sens_fire"), Is.EqualTo(100L), "FIXED_SETTINGS over DEFAULT_SETTINGS");
            Assert.Throws<KeyNotFoundException>(() => Arena.Setting("no such setting"));
        }

        // The quality level apply_graphics put up (QualitySettings' LOW, MEDIUM, HIGH, EXTREME) and the URP asset that
        // draws the match: the level's own, with its MSAA (vp.msaa_3d: MSAA_2X from HIGH up, else none) and its main
        // light's shadow map (Godot's shadow atlas). The test assembly has no URP reference: msaaSampleCount by name.
        static void AssertQualityLevel(int level, int msaa, string what)
        {
            Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(level), what + ": the quality level");
            Assert.That(QualitySettings.names[level], Is.EqualTo(new[] { "LOW", "MEDIUM", "HIGH", "EXTREME" }[level]));
            RenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline;
            Assert.That(asset, Is.Not.Null, what + ": a URP asset draws");
            Assert.That(asset, Is.SameAs(QualitySettings.GetRenderPipelineAssetAt(level)), what + ": the level's URP asset");
            Assert.That(asset.GetType().GetProperty("msaaSampleCount")?.GetValue(asset), Is.EqualTo(msaa), what + ": MSAA");
        }

        static double Flat(GVec3 a, GVec3 b) => Math.Sqrt((a.x - b.x) * (double)(a.x - b.x) + (a.z - b.z) * (double)(a.z - b.z));

        static string V(GVec3 v) => "(" + N(v.x) + ", " + N(v.y) + ", " + N(v.z) + ")";

        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        static string Cm(double m) => (m * 100.0).ToString("0.#", CultureInfo.InvariantCulture) + " cm";

        /// <summary>The greybox, recording map.apply_quality's levels.</summary>
        sealed class RecordingMap : IMapBuilder
        {
            readonly GreyboxMap inner = new GreyboxMap();
            public readonly List<int> Qualities = new List<int>();

            public void Build(Transform p) => inner.Build(p);
            public GameObject Root => inner.Root;
            public Light Sun => inner.Sun;
            public string MapName => inner.MapName;
            public Rect MapRect => inner.MapRect;
            public Vector3 SpawnA => inner.SpawnA;
            public float SpawnAYaw => inner.SpawnAYaw;
            public Vector3 SpawnB => inner.SpawnB;
            public float SpawnBYaw => inner.SpawnBYaw;
            public Vector3 ZoneCenter => inner.ZoneCenter;
            public float ZoneStartRadius => inner.ZoneStartRadius;
            public IReadOnlyList<Rect> Obstacles => inner.Obstacles;
            public IReadOnlyList<Vector3> CoverPoints => inner.CoverPoints;
            public void SetBarriers(bool on) => inner.SetBarriers(on);
            public IReadOnlyList<Collider> BarrierBodies() => inner.BarrierBodies();
            public void ApplyQuality(int g) => Qualities.Add(g);
        }

        /// <summary>A HUD that counts reload_layout(); the practice's other calls are allowed and ignored.</summary>
        sealed class LayoutHud : IHud
        {
            public int Reloads;

            public event Action PausePressed { add { } remove { } }
            public void Bind(IPlayerControls player, IArenaView a) { }
            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") { }
            public void ReloadLayout() => Reloads++;
            public void ReleaseAll() { }
            public bool ControlsShown() => true;
            public void ShowRoundBanner(int roundIndex, string area, string sub = "") { }
            public void SkipRoundBanner() { }
            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") { }
            public string BreakStep() => "";
            public int BreakScore(bool mine) => 0;
            public void ShowResult(string title, string sub = "", float delay = -1f) { }
            public string ResultTitle() => "";
            public bool ResultWon() => false;

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) { }

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) { }

            public void CloseWeaponPick() { }
            public string WeaponPicking() => "";

            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") { }

            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName, string weaponIcon,
                bool headshot, bool mine, string verb = "") { }

            public void KnockBanner(string victimName) { }
            public void KillBanner(string victimName, bool headshot) { }
            public void OutBanner(string victimName, string cause) { }
            public string BannerKind() => "";
            public void ConfirmKill(Vector3 pos) { }
            public void Reveal(IFighterView f, float seconds = 2.5f) { }
            public void ShotHeard(IFighterView f) { }
            public void GunAlert(IFighterView f) { }
            public void Footstep(IFighterView f) { }
            public bool OnScreen(Vector3 p) => false;
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) { }
            public float ButtonDistance(Vector2 pos) => 0f;
            public float FireScale() => 1f;
            public string HitKind() => "";
            public Rect ScoreRect() => default;
            public string SpectateFriendState(IFighterView who) => "";
            public bool SpectateAddFriend() => false;
            public bool MatchOver { get; set; }
            public float TipsTime { get; set; }
            public int FeedLines { get; set; }
            public bool EditorMode { get; set; }
            public string SelectedId { get; set; }
            public GDict Layout => new GDict();
            public Rect EditorPanel { get; set; }
        }

        // A user folder with nothing in it (a new install's GameState).
        sealed class NoFiles : IFileStore
        {
            public string Root => "";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => Array.Empty<string>();
        }
    }
}
