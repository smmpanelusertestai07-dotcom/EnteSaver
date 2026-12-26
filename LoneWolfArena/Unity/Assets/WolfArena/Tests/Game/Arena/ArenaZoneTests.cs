using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// A counted match's fight (unity/arena STEP 2b; arena.gd with `practice` false: the TRAINING GROUND against the bot):
    /// the match counted as round 1's fight starts, round 1's band, the two-stage clock and the safe zone. Checked against
    /// Goldens/Arena/zone.json, made by Godot at the pin with Goldens/Arena/make_zone.gd (arena.gd's own zone functions on
    /// the built CARGO CAGE): zone_final_for() for 36 seeds of the arena's _rng (a first spot taken, spots turned down off
    /// the cover), under a cover over the whole hall and with no cover, and a counted fight tick by tick from the fight's
    /// start to its time-out (the clock, stage(), stage_left(), zone_next(), the zone's state, warning, centre and radius,
    /// and the zone wall's scale and place), every number exact: GDScript's doubles (the golden holds their bits),
    /// Godot's float32 vectors; the wall's place within 10 microns (Unity's transform). The fight ticks the arena alone,
    /// as the golden's does.
    /// </summary>
    public class ArenaZoneTests
    {
        static GDict golden;

        GameObject parent;
        Camera camera;
        MatchAudio audio;
        float scale3D;
        readonly List<Arena> arenas = new List<Arena>();

        static GDict Zone => golden ??= Golden.Load("zone.json");

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();          // no GameState: a new install's
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            audio = new MatchAudio();
            Services.Register<IAudio>(audio);
            parent = new GameObject("ArenaZoneTests");
            camera = new GameObject("ArenaZoneTests camera", typeof(Camera)).GetComponent<Camera>();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            // (the Editor's edit mode sends no OnDestroy: what _exit_tree's port frees, freed here)
            foreach (Arena a in arenas)
            {
                if (a.Map is IDisposable map)
                    map.Dispose();
                a.ZoneWall?.Dispose();
            }
            arenas.Clear();
            foreach (var r in parent.GetComponentsInChildren<Renderer>(true))
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
        }

        Arena NewArena(IMapBuilder map, IHud hud = null, bool practice = false)
        {
            var a = Arena.Create(parent.transform, map, camera, hud, practice);
            arenas.Add(a);
            return a;
        }

        static Rect RectOf(object o)
        {
            var l = Golden.List(o);
            return new Rect(Golden.F(l[0]), Golden.F(l[1]), Golden.F(l[2]), Golden.F(l[3]));
        }

        static List<Rect> Rects(object o) => Golden.List(o).Select(RectOf).ToList();

        static void Same(GVec3 actual, GVec3 expected, string what)
        {
            Assert.That(new[] { actual.x, actual.y, actual.z }, Is.EqualTo(new[] { expected.x, expected.y, expected.z }), what);
        }

        [Test]
        public void TheZoneIsArenaGdsOnTheCargoCage()
        {
            var c = Golden.Obj(Zone["constants"]);
            Assert.That(Golden.D(c["ZONE_EDGE"]), Is.EqualTo(Arena.ZONE_EDGE), "ZONE_EDGE");
            Assert.That(Golden.D(c["ROUND_TIME"]), Is.EqualTo(Arena.ROUND_TIME), "ROUND_TIME");
            Assert.That(Golden.D(c["ZONE_HOLD"]), Is.EqualTo(Arena.ZONE_HOLD), "ZONE_HOLD");
            Assert.That(Golden.D(c["ZONE_SHRINK"]), Is.EqualTo(Arena.ZONE_SHRINK), "ZONE_SHRINK");
            Assert.That(Golden.D(c["ZONE_MIN"]), Is.EqualTo(Arena.ZONE_MIN), "ZONE_MIN");
            Assert.That(Golden.D(c["HX"]), Is.EqualTo(MapBuilder.HX), "map_builder.gd HX");
            Assert.That(Golden.D(c["HZ"]), Is.EqualTo(MapBuilder.HZ), "map_builder.gd HZ");
            Assert.That(Golden.Bits(c["delta"]), Is.EqualTo(FighterMotion.Dt), "the physics tick");

            // the world lane's map as arena.gd reads it: what zone_final_for and the zone's start stand on
            var arena = NewArena(new MapBuilder());
            Assert.That(arena.MapRect, Is.EqualTo(RectOf(c["map_rect"])), "map_rect");
            Golden.Near(arena.Map.ZoneCenter, Golden.U(c["zone_center"]), 0f, "zone_center");
            // (Godot's starts at 0.58 of the diagonal, here just beyond the farthest floor: Tools/ported_from/flood_ring.txt)
            var across = new GVec2(arena.MapRect.width, arena.MapRect.height);
            Assert.That(0.58 * across.Length(), Is.EqualTo(Golden.Bits(c["zone_start_radius"])), "RoundRules.zone_start_for, offline: of the same diagonal");
            Assert.That(arena.ZoneStartRadius, Is.EqualTo(RoundRules.ZONE_START_DIAG * across.Length()));
            List<Rect> obstacles = Rects(c["obstacles"]);
            Assert.That(arena.Obstacles.Count, Is.EqualTo(obstacles.Count), "the map's obstacles");
            for (int i = 0; i < obstacles.Count; i++)
                Assert.That(arena.Obstacles[i], Is.EqualTo(obstacles[i]), "obstacle " + i.ToString(CultureInfo.InvariantCulture));
        }

        [Test]
        public void TheZoneClosesWhereGodotsDrawsCloseIt()
        {
            var c = Golden.Obj(Zone["constants"]);
            List<Rect> obstacles = Rects(c["obstacles"]);
            GVec3 center = Golden.G(c["zone_center"]);
            var arena = NewArena(new MapBuilder());
            var tries = new HashSet<int>();
            foreach (object o in Golden.List(Zone["finals"]))
            {
                var row = Golden.Obj(o);
                ulong seed = (ulong)Golden.D(row["seed"]);
                GVec3 want = Golden.G(row["final"]);
                string s = "seed " + seed.ToString(CultureInfo.InvariantCulture);
                // zone_final_for(1) offline: a generator seeded with the arena's _rng.randi()
                arena.Rng.Seed = seed;
                Same(arena.ZoneFinalFor(1), want, s + ": zone_final_for(1) with the arena's _rng");
                Same(Arena.ZoneFinalFor(new Pcg32(seed).Randi(), obstacles, center), want, s + ": over Godot's obstacles");
                tries.Add((int)Golden.D(row["tries"]));
            }
            Assert.That(tries, Does.Contain(1), "the golden has a first spot taken");
            Assert.That(tries.Max(), Is.GreaterThanOrEqualTo(2), "and spots turned down off the cover");

            // under a cover over the whole hall no spot is free: the map's centre on the floor; with no cover, the first
            var covered = Golden.Obj(Zone["covered"]);
            List<Rect> cover = Rects(covered["obstacles"]);
            foreach (object o in Golden.List(covered["finals"]))
            {
                var row = Golden.Obj(o);
                ulong seed = (ulong)Golden.D(row["seed"]);
                Assert.That(Golden.D(row["tries"]), Is.Zero);
                Same(Arena.ZoneFinalFor(new Pcg32(seed).Randi(), cover, new GVec3(0f, 3f, 0f)), new GVec3(0f, 0f, 0f),
                    "covered: the centre at y 0");
                Same(Arena.ZoneFinalFor(new Pcg32(seed).Randi(), cover, center), Golden.G(row["final"]), "covered");
            }
            foreach (object o in Golden.List(Golden.Obj(Zone["bare"])["finals"]))
            {
                var row = Golden.Obj(o);
                ulong seed = (ulong)Golden.D(row["seed"]);
                Assert.That(Golden.D(row["tries"]), Is.EqualTo(1.0));
                Same(Arena.ZoneFinalFor(new Pcg32(seed).Randi(), Array.Empty<Rect>(), center), Golden.G(row["final"]), "no cover");
            }
        }

        [Test]
        public void ACountedFightsClockAndZoneAreGodotsTickByTick()
        {
            var fight = Golden.Obj(Zone["fight"]);
            var hud = new MatchHud();
            var arena = NewArena(new MapBuilder(), hud);
            Assert.That(arena.Practice, Is.False, "the TRAINING GROUND against the bot");
            Assert.That(arena.Counted, Is.False, "not before its first fight");
            Assert.That(arena.ZoneWall.Visible, Is.False, "_build_zone: the wall hidden");
            Assert.That(arena.ZoneWall.Root.transform.parent, Is.SameAs(arena.transform));
            Assert.That(arena.Bot.DisplayName, Does.StartWith("BOT "), "_spawn_fighters: BOT and a name");
            Assert.That(Arena.BOT_NAMES, Does.Contain(arena.Bot.DisplayName.Substring(4)));
            Assert.That(arena.Bot.EndlessHp, Is.False);
            // (the closing itself is Godot's: checked from Godot's own start)
            Assert.That(arena.ZoneRadius, Is.EqualTo(arena.ZoneStartRadius), "the prep's zone");
            arena.ZoneStartRadius = Golden.Bits(Golden.Obj(Zone["constants"])["zone_start_radius"]);
            Assert.That(arena.ZoneState, Is.EqualTo("stationary"));

            // make_zone.gd's arena has no fighters: endless HP keeps both up through the zone's damage (counted taken)
            arena.Player.EndlessHp = true;
            arena.Bot.EndlessHp = true;

            // the fight starts (make_zone.gd seeds the arena's _rng with FIGHT_SEED before zone_final_for(1))
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Rng.Seed = (ulong)Golden.D(fight["seed"]);
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(arena.Counted, Is.True, "counted as round 1's fight starts");
            Assert.That(arena.ZoneWall.Visible, Is.True, "_zone_mesh.visible = not practice");
            Same(arena.ZoneFinal, Golden.G(fight["final"]), "zone_final = zone_final_for(round_index)");
            Assert.That(hud.Calls, Is.EqualTo(new[] { "OpenWeaponPick", "CloseWeaponPick", "ShowRoundBanner 1|CARGO CAGE|" }),
                "the prep's pick panel, closed by the fight with no pick; round 1's band (no FINAL ROUND, no MATCH POINT!)");
            Assert.That(audio.Calls.Last(), Is.EqualTo("Play countdown_go 0"));
            CheckRow(arena, Golden.Obj(fight["start"]));

            // each tick: elapsed += delta, time_left -= delta, _update_zone(delta), until the time-out
            List<object> rows = Golden.List(fight["rows"]);
            int next = 0;
            var spawnA = GodotSpace.ToGodot(arena.Map.SpawnA);
            var spawnB = GodotSpace.ToGodot(arena.Map.SpawnB);
            double outA = 0.0, outB = 0.0, takenA = 0.0, takenB = 0.0;
            int lastTick = (int)Golden.D(Golden.Obj(rows[rows.Count - 1])["tick"]);
            Assert.That(lastTick, Is.EqualTo(6601), "Godot's time-out: 110 s of 1/60 s ticks, and one");
            for (int tick = 1; tick < lastTick; tick++)
            {
                arena.Tick(FighterMotion.Dt);
                if (!InZoneGodot(arena, spawnA))
                {
                    outA += FighterMotion.Dt;
                    takenA += Arena.ZoneDps(outA) * FighterMotion.Dt;
                }
                if (!InZoneGodot(arena, spawnB))
                {
                    outB += FighterMotion.Dt;
                    takenB += Arena.ZoneDps(outB) * FighterMotion.Dt;
                }
                var row = Golden.Obj(rows[next]);
                if ((int)Golden.D(row["tick"]) == tick)
                {
                    CheckRow(arena, row);
                    next++;
                }
            }
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "the fight runs to its last tick");
            Assert.That(arena.ZoneState, Is.EqualTo("shrinking"), "closed only as the time runs out");

            // the time-out's tick: the zone closed, then the round decided by the fighters' HP (both at full health until the
            // combat lane's fighters: a draw)
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Break), "the time-out ended the round");
            CheckRow(arena, Golden.Obj(rows[next]));
            Assert.That(next, Is.EqualTo(rows.Count - 1), "every row of the golden checked");

            // the time each living fighter stood outside the zone (both still at their spawns)
            Assert.That(outA, Is.GreaterThan(0.0));
            Assert.That(outB, Is.GreaterThan(0.0));
            Assert.That(arena.Outside(arena.Player), Is.EqualTo(outA + (InZoneGodot(arena, spawnA) ? 0.0 : FighterMotion.Dt)).Within(1e-9),
                "_outside[player]");
            Assert.That(arena.Outside(arena.Bot), Is.EqualTo(outB + (InZoneGodot(arena, spawnB) ? 0.0 : FighterMotion.Dt)).Within(1e-9),
                "_outside[bot]");
            Assert.That(arena.Outside(arena.Bot), Is.LessThan(arena.Elapsed - RoundRules.STAGE1_S), "never in stage 1");
            // and the zone's damage for it: ZoneDps(time outside) a second, "zone" (no armour, the fractions kept)
            if (!InZoneGodot(arena, spawnA))
                takenA += Arena.ZoneDps(outA + FighterMotion.Dt) * FighterMotion.Dt;
            if (!InZoneGodot(arena, spawnB))
                takenB += Arena.ZoneDps(outB + FighterMotion.Dt) * FighterMotion.Dt;
            Assert.That(takenA, Is.GreaterThan(0.0));
            Assert.That(arena.Player.Stats.Taken, Is.EqualTo(takenA).Within(1e-9), "the player's zone damage");
            Assert.That(arena.Bot.Stats.Taken, Is.EqualTo(takenB).Within(1e-9), "the bot's zone damage");
            Assert.That(arena.Player.HpValue, Is.EqualTo(200.0), "endless HP");
            Assert.That(arena.Player.LastHitCause, Is.EqualTo("zone"));
        }

        // arena.gd in_zone(p): Vector2(p.x - zone_center.x, p.z - zone_center.z).length() <= zone_radius (GDScript's double
        // differences, Godot's float32 vector)
        static bool InZoneGodot(Arena a, GVec3 p)
        {
            var d = new GVec2((float)((double)p.x - a.ZoneCenterGodot.x), (float)((double)p.z - a.ZoneCenterGodot.z));
            return d.Length() <= a.ZoneRadius;
        }

        static void CheckRow(Arena arena, GDict row)
        {
            string at = "tick " + ((int)Golden.D(row["tick"])).ToString(CultureInfo.InvariantCulture) + ": ";
            Assert.That(arena.Elapsed, Is.EqualTo(Golden.Bits(row["elapsed"])), at + "elapsed");
            Assert.That(arena.TimeLeft, Is.EqualTo(Golden.Bits(row["time_left"])), at + "time_left");
            Assert.That(arena.Stage(), Is.EqualTo((int)Golden.D(row["stage"])), at + "stage()");
            Assert.That(arena.StageLeft(), Is.EqualTo(Golden.Bits(row["stage_left"])), at + "stage_left()");
            Assert.That(arena.ZoneNext(), Is.EqualTo(Golden.Bits(row["zone_next"])), at + "zone_next()");
            Assert.That(arena.ZoneState, Is.EqualTo(Golden.S(row["state"])), at + "zone_state");
            Assert.That(Golden.S(row["warning"]), Is.Empty, at + "zone_warning: Godot's 1 vs 1 says nothing");
            Assert.That(arena.ZoneWarning, Is.EqualTo(arena.Phase == ArenaPhase.Fight ? ArenaRules.ZoneWarning(arena.Elapsed, true) : ""), at + "ours for a few seconds");
            Same(arena.ZoneCenterGodot, Golden.G(row["center"]), at + "zone_center");
            Assert.That(arena.ZoneRadius, Is.EqualTo(Golden.Bits(row["radius"])), at + "zone_radius");
            CheckZoneWall(arena, row, at);
            IArenaView view = arena;
            Assert.That(view.StageLeft(), Is.EqualTo((float)arena.StageLeft()), at + "IArenaView.StageLeft");
            Assert.That(view.ZoneNext(), Is.EqualTo((float)arena.ZoneNext()), at + "IArenaView.ZoneNext");
        }

        // _update_zone_mesh: the flood round the circle Godot's wall of light stood on (scaled to the radius across, 6 m over the zone's
        // centre)
        static void CheckZoneWall(Arena arena, GDict row, string at)
        {
            GVec3 scale = Golden.G(row["mesh_scale"]);
            Assert.That(new Vector3(arena.ZoneWall.Radius, 1f, arena.ZoneWall.Radius), Is.EqualTo(new Vector3(scale.x, scale.y, scale.z)), at + "the circle's radius");
            Golden.Near(arena.ZoneWall.Center + Vector3.up * 6f, Golden.U(row["mesh_position"]), 1e-5f, at + "the circle's middle");
        }

        /// The rule's line and the water's are one: whoever the rule hurts stands in the water, with a ring of foam round him, and
        /// whoever is safe stands on dry ground.
        [Test]
        public void WhoIsOutsideTheZoneStandsInTheWater()
        {
            var arena = NewArena(new MapBuilder());
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            ZoneWall flood = arena.ZoneWall;
            for (int i = 0; i < 6; i++)
                flood.Frame(1f / 60f);
            Assert.That(flood.AnyWater || flood.Water.Drawn, Is.False, "the first seconds: the hall is dry");
            Vector3 man = arena.Player.Position;
            foreach (float off in new[] { -0.05f, 0.05f })
            {
                // a circle whose edge runs 5 cm before or behind him
                Vector3 middle = man + new Vector3(8f + off, 0f, 0f);
                flood.Place(middle, 8f);
                flood.Frame(1f / 60f);
                flood.Frame(1f / 60f);
                bool wet = off > 0f;
                Assert.That(flood.Water.LevelAt(man) > 0f, Is.EqualTo(wet));
                Assert.That(Shader.GetGlobalVectorArray(WaterSurface.SpotsId)[0].w > 0f, Is.EqualTo(wet), "the ring round " + (wet ? "who stands in it" : "nobody"));
            }
        }

        /// Every step a fighter takes in the water splashes, in the same tick and as quiet; on dry ground, on a ramp or a box over the
        /// water none does. And the horn sounds once, as the flood starts to come: also in the 1 vs 1, which says no word then.
        [Test]
        public void EveryStepInTheWaterSplashesAndTheHornSoundsOnce([Values(1, 2, 3, 4)] int seed)
        {
            var arena = NewArena(new MapBuilder());
            arena.Bot.SeedRng((ulong)seed);
            arena.Rng.Seed = (ulong)seed;                           // (where a bot goes next is drawn from the arena's luck
            Pcg32.Global.Seed = (ulong)seed;                        // and, on the walkable ground, from the game's)
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            ZoneWall flood = arena.ZoneWall;
            int dry = 0, water = 0, over = 0, horns = 0;
            void Run(Func<bool> on, double until, bool wet, bool hunt)
            {
                while (on() && arena.Elapsed < until)
                {
                    Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "the round goes on");
                    arena.Player.SetHp(arena.Player.HpMax);                 // (whatever the bot hits)
                    audio.Calls.Clear();
                    arena.Tick(FighterMotion.Dt);
                    if (hunt)
                        arena.Bot.Tick();
                    if (wet)
                        flood.Place(new Vector3(60f, 0f, 0f), 1f);          // (the whole hall lies outside)
                    flood.Frame((float)FighterMotion.Dt);
                    float feet = arena.Bot.transform.position.y;
                    bool swims = wet && feet < WaterSurface.LEVEL;
                    // as the floor's step, WaterSounds.STEP_DB quieter
                    var want = audio.Calls.Where(c => c.StartsWith("PlayAt footstep_", StringComparison.Ordinal))
                        .Select(c => double.Parse(c.Substring(c.LastIndexOf(' ')), CultureInfo.InvariantCulture) + WaterSounds.STEP_DB).ToList();
                    var got = audio.Calls.Where(c => c.StartsWith("PlayAt " + WaterSounds.DIR, StringComparison.Ordinal))
                        .Select(c => double.Parse(c.Substring(c.LastIndexOf(' ')), CultureInfo.InvariantCulture)).ToList();
                    Assert.That(got, swims ? Is.EqualTo(want) : Is.Empty, "at " + arena.Elapsed.ToString("0.00") + " s, the feet at " + feet.ToString("0.00") + " m");
                    water += got.Count;
                    if (wet)
                        over += want.Count - got.Count;
                    else
                        dry += want.Count;
                    horns += audio.Calls.Count(c => c == "Play " + WaterSounds.HORN + " -12");
                }
            }
            // (where the bot runs is his own affair: until he has taken a few steps)
            Run(() => dry < 4, 9.0, false, true);
            Assert.That(dry, Is.EqualTo(4), "the bot runs");
            Run(() => water < 6, 18.0, true, true);
            TestContext.WriteLine("seed " + seed + ": " + water + " steps in the water, " + over + " on something over it, by " + arena.Elapsed.ToString("0.0") + " s");
            Assert.That(water, Is.EqualTo(6), "through the water too");
            Assert.That(horns, Is.Zero);
            Run(() => true, RoundRules.STAGE1_S + 3.0, false, false);
            Assert.That(horns, Is.EqualTo(1));
        }

        [Test]
        public void TheZonesDamageGrowsWithTheTimeOutside()
        {
            // _update_zone: 5 HP a second for the first 10 s outside, 10 up to 20 s, then 20
            Assert.That(Arena.ZoneDps(0.0), Is.EqualTo(5.0));
            Assert.That(Arena.ZoneDps(9.999), Is.EqualTo(5.0));
            Assert.That(Arena.ZoneDps(10.0), Is.EqualTo(10.0));
            Assert.That(Arena.ZoneDps(19.999), Is.EqualTo(10.0));
            Assert.That(Arena.ZoneDps(20.0), Is.EqualTo(20.0));
            Assert.That(Arena.ZoneDps(500.0), Is.EqualTo(20.0));
            // the announced stage change (DUO / SQUAD): the last 10 s of stage 1 counted down in whole seconds
            Assert.That(Arena.ZoneWarningAt(10.0, false), Is.EqualTo(""), "10 s before: not yet");
            Assert.That(Arena.ZoneWarningAt(10.001, false), Is.EqualTo("FLOOD IN 10s"));
            Assert.That(Arena.ZoneWarningAt(19.5, false), Is.EqualTo("FLOOD IN 1s"));
            Assert.That(Arena.ZoneWarningAt(20.0, false), Is.EqualTo("WATER RISING"), "stage 2: in the same place, not across the middle");
            Assert.That(Arena.ZoneWarningAt(22.0, false), Is.EqualTo(""));
            Assert.That(Arena.ZoneWarningAt(15.0, true), Is.EqualTo(""), "the 1 vs 1 not yet");
            Assert.That(Arena.ZoneWarningAt(15.001, true), Is.EqualTo("FLOOD IN 5s"));
            Assert.That(Arena.ZoneWarningAt(20.0, true), Is.EqualTo("WATER RISING"));
            Assert.That(Arena.ZoneWarningAt(22.0, true), Is.EqualTo(""));
        }

        /// The water and a med kit: none is begun in it, one going on ends in it, and on dry ground it is as before. Every tick says
        /// who stands in it; the next round begins dry.
        [Test]
        public void NoMedKitInTheWater()
        {
            var arena = NewArena(new MapBuilder());
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Player man = arena.Player;
            man.EndlessHp = arena.Bot.EndlessHp = true;
            while (arena.Elapsed < RoundRules.STAGE1_S - 1.5 * FighterMotion.Dt)
                arena.Tick(FighterMotion.Dt);
            Assert.That(man.InFlood, Is.False, "stage 1: the hall is dry");
            man.EndlessHp = false;
            man.TakeDamage(100.0, "body", null, man.transform.position, "fall");
            Assert.That(man.StartHeal(), Is.True);
            // stage 2 with a circle of half a metre in the middle of the hall: he stands far outside it
            arena.ZoneStartRadius = 0.5;
            while (arena.Elapsed < RoundRules.STAGE1_S)
                arena.Tick(FighterMotion.Dt);
            Assert.That(man.InFlood, Is.True);
            Assert.That(man.Healing, Is.False, "the water stops it");
            int kits = man.Medkits;
            Assert.That(man.StartHeal(), Is.False, "and none is begun in it");
            Assert.That(man.Healing, Is.False);
            Assert.That(man.Medkits, Is.EqualTo(kits), "none used up");
            // on dry ground again
            arena.ZoneStartRadius = 60.0;
            arena.Tick(FighterMotion.Dt);
            Assert.That(man.InFlood, Is.False);
            Assert.That(man.StartHeal(), Is.True);
            man.CancelHeal();
            man.InFlood = true;
            man.ResetForRound(arena.Map.SpawnA, arena.Map.SpawnAYaw);
            Assert.That(man.InFlood, Is.False, "the next round begins dry");
        }

        [Test]
        public void ACountedMatchIsCountedOnceAndMarked()
        {
            var log = new MatchLog();
            var game = new GameState(new EmptyFiles(), null, null, log);
            game.LoadAll();         // (a running game's settings: the prep's pick saves last_pick)
            Services.Register(game);
            var hud = new MatchHud();
            var arena = NewArena(new GreyboxMap(), hud);
            Assert.That(GV.Int(game.Profile["matches"]), Is.Zero);
            Assert.That(arena.RoundsToWin, Is.EqualTo(game.RoundsToWin(false)), "Game.rounds_to_win(online)");
            Assert.That(arena.LastRound(), Is.EqualTo(Math.Min(2 * arena.RoundsToWin - 1, Arena.MAX_ROUNDS)));
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(arena.Counted, Is.True);
            Assert.That(GV.Int(game.Profile["matches"]), Is.EqualTo(1L), "Game.count_match(mode): the profile's matches");
            var modes = (GDict)game.Profile["modes"];
            Assert.That(GV.Int(((GDict)modes["training"])["matches"]), Is.EqualTo(1L), "and the TRAINING GROUND's");
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] prep started", "[LoneWolf] weapon picked: ar", "[LoneWolf] match started" }));
            Assert.That(hud.Calls, Is.EqualTo(new[] { "OpenWeaponPick", "CloseWeaponPick", "ShowRoundBanner 1|" + arena.MapName + "|" }));
            Assert.That(arena.Stage(), Is.EqualTo(1), "the fight starts in stage 1 (00:20)");
            Assert.That(arena.StageLeft(), Is.EqualTo(RoundRules.STAGE1_S));
            Assert.That(arena.TimeLeft, Is.EqualTo(arena.RoundTime()));
            arena.RecordLeft();
            Assert.That(GV.Int(game.Profile["matches"]), Is.EqualTo(1L), "a counted match left is recorded as LEFT");
            Assert.That(((System.Collections.IList)game.Profile["history"]).Count, Is.EqualTo(1));
        }

        [Test]
        public void AgainstTheDummyTheZoneIsDrawnButNeverShown()
        {
            var arena = NewArena(new GreyboxMap(), null, practice: true);
            Assert.That(arena.Bot.DisplayName, Is.EqualTo(Arena.DUMMY_NAME));
            ulong before = arena.Rng.State;
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(arena.ZoneWall.Visible, Is.False, "_zone_mesh.visible = not practice");
            Assert.That(arena.ZoneRadius, Is.EqualTo(999.0));
            Assert.That(arena.Counted, Is.False);
            // zone_final_for(round_index) draws one _rng.randi() against the dummy too (the arena's draws stay Godot's)
            var replay = new Pcg32(0UL) { State = before };
            uint drawn = replay.Randi();
            Assert.That(arena.Rng.State, Is.EqualTo(replay.State), "one draw as the fight starts");
            Same(arena.ZoneFinal, Arena.ZoneFinalFor(drawn, arena.Obstacles, GodotSpace.ToGodot(arena.Map.ZoneCenter)),
                "zone_final from that draw");
            for (int i = 0; i < 30 * 60; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(arena.ZoneRadius, Is.EqualTo(999.0), "practice: no zone");
            Assert.That(arena.ZoneState, Is.EqualTo("stationary"));
            Assert.That(arena.Outside(arena.Player) + arena.Outside(arena.Bot), Is.Zero);
        }
    }
}
