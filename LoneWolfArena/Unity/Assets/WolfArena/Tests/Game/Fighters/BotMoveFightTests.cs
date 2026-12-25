// Brain lane: Assets/WolfArena/Tests/Game/Fighters/BotMoveFightTests.cs. The bot's moves and fight (Bot.Move.cs,
// Bot.Fight.cs, Bot.Team.cs: scripts/bot.gd on main b2353d6, the file's last commit 3508844) on the greybox's counted
// match (ArenaFightFixture): _move_to without the navigation (the greybox has none: straight lines) and its sprint,
// _blocked (the map and the walls within 1.3 m), _engage's range band, strafe and walls, _aim_and_shoot's reaction,
// bursts and pauses, _choose_arm and _arm_up, _maybe_grenade's chance, timer and throw, _check_stuck's detour at the
// hall's wall, _team_errand (the revive and the follow) and _crawl over a team arena of two (IBotTeam). The path on a
// baked map is BotNavAgent's (its golden) and BotCheckSceneTests' (PlayMode, the world lane's map).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class BotMoveFightTests : ArenaFightFixture
    {
        const double Dt = FighterMotion.Dt;

        // a Unity place in the arena's own Godot space, and back
        GVec3 G(Vector3 world) => GodotSpace.ToGodot(arena.transform.InverseTransformPoint(world));
        Vector3 W(GVec3 godot) => arena.transform.TransformPoint(GodotSpace.ToUnity(godot));

        /// <summary>A box collider (no renderer) of `size` (Unity axes) centred at `godot` on `layer`, under the scene.</summary>
        void Box(GVec3 godot, Vector3 size, int layer)
        {
            var go = new GameObject("Test box") { layer = layer };
            go.transform.SetParent(parent.transform, false);
            go.transform.position = W(godot);
            go.AddComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
        }

        /// <summary>The bot `metres` ahead of the player, its back to the player (facing +X).</summary>
        Bot BotAway(float metres)
        {
            Bot b = BotAhead(metres);
            b.AimYaw = -Math.PI * 0.5;
            Physics.SyncTransforms();
            return b;
        }

        // One tick of the fighters in Godot's tree order (the arena's own tick left out: no clock, no zone)
        void Tick(Player p, Bot b)
        {
            now += Dt;
            p.Tick();
            b.Tick();
        }

        /// <summary>team_arena.gd for one team (`mates`) against nobody: its knocked, its revives and who revives whom.</summary>
        sealed class Mates : IBotTeam
        {
            readonly List<FighterBase> team;
            readonly List<FighterBase> none = new List<FighterBase>();
            public readonly HashSet<FighterBase> Down = new HashSet<FighterBase>();
            public readonly Dictionary<FighterBase, FighterBase> Reviver = new Dictionary<FighterBase, FighterBase>();
            public readonly List<string> Revives = new List<string>();
            public int Slot;

            public Mates(params FighterBase[] mates)
            {
                team = new List<FighterBase>(mates);
            }

            public int TeamOf(FighterBase f) => team.Contains(f) ? 0 : 1;
            public bool Ally(FighterBase f) => team.Contains(f);
            public IReadOnlyList<FighterBase> Members(int t) => t == 0 ? team : none;
            public FighterBase TeamLeader(int t) => t == 0 ? team[0] : null;
            public FighterBase ReviveCandidate(FighterBase f) => null;

            public bool StartRevive(FighterBase f, FighterBase target)
            {
                Revives.Add(f.name + " revives " + target.name);
                return true;
            }

            public void CancelRevive(FighterBase f)
            {
            }

            public bool Knocked(FighterBase f) => Down.Contains(f);
            public FighterBase RevivedBy(FighterBase f) => Reviver.TryGetValue(f, out FighterBase by) ? by : null;
            public FighterBase Helper;
            public FighterBase HelperOf(FighterBase down) => Knocked(down) ? RevivedBy(down) ?? Helper : null;
            public int SlotOf(FighterBase f) => Slot;
        }

        // --- _move_to and _blocked --------------------------------------------------------------------------------

        [Test]
        public void WithoutNavigationTheBotWalksStraightAtItsPointAndSprintsToAFarOne()
        {
            Bot b = BotAhead(10f);                      // facing -X (Godot yaw pi/2): its right is Godot's -Z
            Assert.That(b.NavReady, Is.False, "the greybox has no navigation: straight lines (before nav_ready)");
            GVec3 at = b.Motion.Position;
            b.WalkTo(at + new GVec3(0f, 0f, -20f), Dt);
            Assert.That(b.Motion.MoveDir.x, Is.EqualTo(1f).Within(1e-5f), "20 m to its right: the stick right");
            Assert.That(b.Motion.MoveDir.y, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(b.Motion.Sprinting, Is.True, "farther than 8 m, nothing in sight, standing: it sprints");
            b.WalkTo(at + new GVec3(-5f, 0f, 0f), Dt);
            Assert.That(b.Motion.MoveDir.y, Is.EqualTo(1f).Within(1e-5f), "5 m ahead: forward");
            Assert.That(b.Motion.Sprinting, Is.False, "within 8 m: it walks");
            b.SeeTarget = true;
            b.WalkTo(at + new GVec3(20f, 0f, 0f), Dt);
            Assert.That(b.Motion.MoveDir.y, Is.EqualTo(-1f).Within(1e-5f), "20 m behind it: back");
            Assert.That(b.Motion.Sprinting, Is.False, "its target in sight: no sprint");
            b.SeeTarget = false;
            Assert.That(b.TakeStance(MotionStance.Crouch), Is.True);
            b.WalkTo(at + new GVec3(20f, 0f, 0f), Dt);
            Assert.That(b.Motion.Sprinting, Is.False, "crouched: no sprint");
            b.WalkTo(at + new GVec3(0.03f, 5f, 0f), Dt);
            Assert.That(b.Motion.MoveDir.Length(), Is.EqualTo(0f), "there (3 cm off, the height not counted): at rest");
        }

        [Test]
        public void TheWayIsBlockedByTheMapOrAWallWithinItsReach()
        {
            Bot b = arena.Bot;
            b.Place(W(new GVec3(20f, 0f, 10f)));       // the hall's east wall's face at x 20.92: 0.92 m ahead along +X
            Physics.SyncTransforms();
            Assert.That(b.Blocked(new GVec3(1f, 0f, 0f)), Is.True, "the hall's wall 0.92 m off (the map: LAYER_WORLD)");
            Assert.That(b.Blocked(new GVec3(1f, 5f, 0f)), Is.True, "(flattened)");
            Assert.That(b.Blocked(new GVec3(-1f, 0f, 0f)), Is.False, "the open hall the other way");
            Assert.That(b.Blocked(new GVec3(0f, 0f, 1f)), Is.False, "the south wall 4.9 m off: past its 1.3 m");
            Assert.That(b.Blocked(new GVec3(0.05f, 0f, 0f)), Is.False, "a direction shorter than 0.1: nothing");

            b.Place(W(new GVec3(-2f, 0f, 0f)));
            Physics.SyncTransforms();
            Assert.That(b.Blocked(new GVec3(1f, 0f, 0f)), Is.False, "the hall's middle");
            Box(new GVec3(-1f, 1f, 0f), new Vector3(0.2f, 2f, 2f), Layers.Shield);
            Assert.That(b.Blocked(new GVec3(1f, 0f, 0f)), Is.True, "a shield wall 0.9 m ahead (LAYER_SHIELD)");
            Box(new GVec3(-3f, 1f, 0f), new Vector3(0.2f, 2f, 2f), Layers.Body);
            Assert.That(b.Blocked(new GVec3(-1f, 0f, 0f)), Is.True, "LAYER_BODY is in its mask too (bot.gd _blocked, 214088be)");
        }

        [Test]
        public void AnotherFightersBodyWithinItsReachIsInTheWayToo()
        {
            // bot.gd _blocked (214088be, lane sp-body): bots walk round other fighters, team mates too; no fighter has a
            // collider here, so the bodies are the motion world's (FighterBodies.SegmentMeetsBodies)
            Player p = arena.Player;
            Bot b = arena.Bot;
            b.Place(W(new GVec3(-2f, 0f, 0f)));
            p.Place(W(new GVec3(-2f, 0f, -1.5f)));       // its capsule (r 0.36) 1.14 m off along -Z
            Physics.SyncTransforms();
            Assert.That(b.Blocked(new GVec3(0f, 0f, -1f)), Is.True, "the player's body 1.14 m off that way");
            Assert.That(b.Blocked(new GVec3(0f, 0f, 1f)), Is.False, "nothing the other way");
            Assert.That(b.Blocked(new GVec3(1f, 0f, -0.2f)), Is.False, "nor past its side");
            p.Place(W(new GVec3(-2f, 0f, -1.7f)));       // 1.34 m off: past the 1.3 m
            Assert.That(b.Blocked(new GVec3(0f, 0f, -1f)), Is.False, "past its reach");
            // lying with the legs toward the bot: the legs' pad (0.93 m behind the feet, r 0.28, its middle 0.3 m up) is
            // under the knee-high ray, the lying capsule at the feet (r 0.32) is not
            p.Place(W(new GVec3(-2f, 0f, -2.3f)));
            p.AimYaw = 0.0;                              // facing -Z: the legs toward +Z, the bot
            for (int t = 0; t < 5; t++)
                p.Tick();
            Assert.That(p.ToggleProne(), Is.True);
            Assert.That(b.Blocked(new GVec3(0f, 0f, -1f)), Is.False, "the lying legs 1.1 m off are under the ray");
            p.Place(W(new GVec3(-2f, 0f, -1.5f)));
            Assert.That(b.Blocked(new GVec3(0f, 0f, -1f)), Is.True, "the lying capsule's round top (r 0.32) within reach");
        }

        // --- _engage ----------------------------------------------------------------------------------------------

        [TestCase(30f, 1f)]
        [TestCase(15f, 0f)]
        [TestCase(5f, BotFight.BACK_OFF)]
        public void InAFightTheBotKeepsItsGunsRangeWhileItStrafes(float metres, float forward)
        {
            Bot b = BotAhead(metres);
            Assert.That(BotRules.RangeBand(b.Weapon().Def.Class), Is.EqualTo(new GVec2(9f, 22f)), "the M4A1's band: 9 to 22 m");
            b.Think(Dt);
            Assert.That(b.SeeTarget, Is.True, "the player " + metres + " m ahead");
            Assert.That(b.State, Is.EqualTo(BotRules.S.ENGAGE));
            GVec2 want = new GVec2((float)(b.StrafeDir * BotRules.DIFF[1].Strafe), forward).LimitLength(1f);
            Assert.That(b.Motion.MoveDir.x, Is.EqualTo(want.x).Within(1e-6f), "sideways: the strafe's side x the level's strafe");
            Assert.That(b.Motion.MoveDir.y, Is.EqualTo(want.y).Within(1e-6f), "forward into the band, back out of it, or neither");
            Assert.That(b.Reaction, Is.GreaterThan(0.0), "a first sight: still reacting");
            Assert.That(b.Stats.Shots, Is.Zero, "no shot before its reaction time");
        }

        [Test]
        public void AWallAtItsSideTurnsTheStrafeAndOneAheadStopsTheAdvance()
        {
            Bot b = BotAhead(15f);
            b.Think(Dt);                                 // the strafe's first turn drawn (the next in 0.35 to 1.2 s)
            b.StrafeDir = 1.0;                           // to its right: Godot's -Z
            Box(b.Motion.Position + new GVec3(0f, 1f, -1f), new Vector3(2f, 2f, 0.2f), Layers.World);
            b.Think(Dt);
            Assert.That(b.StrafeDir, Is.EqualTo(-1.0), "a wall 0.9 m to its right: the strafe turns");
            Assert.That(b.Motion.MoveDir.x, Is.EqualTo((float)-BotRules.DIFF[1].Strafe).Within(1e-6f), "to its left");

            b = BotAhead(30f);
            Box(b.Motion.Position + new GVec3(-1f, 0.5f, 0f), new Vector3(0.2f, 1f, 2f), Layers.World);
            b.Think(Dt);
            Assert.That(b.Motion.MoveDir.y, Is.EqualTo(0f), "30 m off but a low wall 0.9 m ahead: no step forward");
            Assert.That(Math.Abs(b.Motion.MoveDir.x), Is.EqualTo((float)BotRules.DIFF[1].Strafe).Within(1e-6f), "it strafes on");
        }

        // --- _aim_and_shoot ---------------------------------------------------------------------------------------

        [Test]
        public void AfterItsReactionTheBotFiresABurstThenPauses()
        {
            Player p = arena.Player;
            p.EndlessHp = true;                          // (the round goes on)
            arena.PrepLeft = 0.5 * Dt;
            arena.Tick(Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Bot b = BotAhead(15f);
            BotLevel lv = BotRules.DIFF[1];
            int first = -1;
            for (int i = 0; i < 300 && first < 0; i++)
            {
                Tick(p, b);
                if (b.Stats.Shots > 0)
                    first = i;
            }
            Assert.That(first, Is.GreaterThan(0), "it fired within 5 s");
            Assert.That((first + 1) * Dt, Is.GreaterThanOrEqualTo(0.6 - 1e-9), "NORMAL waits at least 0.6 s for a player who has not fired");
            Assert.That(b.Reaction, Is.LessThanOrEqualTo(0.0), "its reaction time over");
            Assert.That(b.Stats.Shots, Is.EqualTo(1));
            Assert.That(b.BurstLeft + 1, Is.InRange(lv.BurstMin, lv.BurstMax), "a burst of the level's length");
            for (int i = 0; i < 240 && b.BurstLeft > 0; i++)
                Tick(p, b);
            Assert.That(b.BurstLeft, Is.EqualTo(0L), "the burst fired");
            Assert.That(b.BurstPause, Is.InRange(lv.Pause * 0.7 - 1e-6, lv.Pause * 1.4 + 1e-6), "then the level's pause x 0.7 to 1.4");
            int shots = b.Stats.Shots;
            for (int i = 0; i < (int)(lv.Pause * 0.7 / Dt) - 1; i++)
                Tick(p, b);
            Assert.That(b.Stats.Shots, Is.EqualTo(shots), "no shot through the pause");
        }

        // --- _choose_arm and _arm_up ------------------------------------------------------------------------------

        [Test]
        public void UpCloseWithAnEmptyMagazineTheBotDrawsItsSidearmAndPutsItAwayAfter()
        {
            Bot b = BotAhead(5f);
            b.Gun().Ammo = 0;
            b.ChooseArm(5.0);
            Assert.That(b.Current, Is.EqualTo(Weapons.SIDE), "within 8 m: the sidearm instead of a reload in the open");
            b.ChooseArm(BotRules.SIDEARM_KEEP_M + 1.0);
            Assert.That(b.Current, Is.EqualTo(Weapons.GUN), "past 12 m: the gun again (to reload)");
            b.ChooseArm(5.0);
            Assert.That(b.Current, Is.EqualTo(Weapons.SIDE));

            // out of sight _arm_up puts the sidearm away for the gun, and _think reloads it
            b = BotAway(10f);
            b.Think(Dt);
            Assert.That(b.SeeTarget, Is.False, "its back to the player 10 m off");
            Assert.That(b.Current, Is.EqualTo(Weapons.GUN), "out of sight: the gun");
            Assert.That(b.Gun().Reloading, Is.True, "and its reload");

            WeaponState gun = b.Gun(), side = b.WeaponAt(Weapons.SIDE);
            gun.CancelReload();
            gun.Ammo = 0;
            gun.Reserve = 0;
            side.Ammo = 0;
            side.Reserve = 0;
            b.ChooseArm(5.0);
            Assert.That(b.Current, Is.EqualTo(Weapons.FISTS), "both dry: the fists");
            side.Reserve = 7;
            b.ChooseArm(5.0);
            Assert.That(b.Current, Is.EqualTo(Weapons.SIDE), "the sidearm has rounds to load: the sidearm");
        }

        // --- _maybe_grenade ---------------------------------------------------------------------------------------

        // A seed whose generator's first randf() is below `chance` (or not)
        static ulong SeedWhoseFirstDraw(bool below, double chance)
        {
            for (ulong s = 1; ; s++)
                if (new Pcg32 { Seed = s }.Randf() < chance == below)
                    return s;
        }

        // The bot with its back to the player `metres` off, which it saw 2 s ago where it stands; no look this tick.
        Bot BotThatLostThePlayer(float metres)
        {
            Bot b = BotAway(metres);
            b.HoldFire = false;                          // (the prep holds it)
            b.SeeTarget = false;
            b.HasInfo = true;
            b.LastSeenTime = now - 2.0;
            b.LastSeenPos = G(arena.Player.transform.position);
            b.PerceiveTimer = 1.0;
            return b;
        }

        [Test]
        public void TheBotThrowsAFragWhereItLastSawItsTargetAtItsLevelsChance()
        {
            double chance = BotRules.DIFF[1].Grenade;
            Bot b = BotThatLostThePlayer(12f);
            b.SeedRng(SeedWhoseFirstDraw(false, chance));
            b.Think(Dt);
            Assert.That(b.Throwing, Is.False, "seen 2 s ago 12 m off, but the level's chance says no");
            Assert.That(b.Grenades, Is.EqualTo(FighterRules.START_GRENADES));
            b.SeedRng(SeedWhoseFirstDraw(true, chance));
            b.Think(Dt);
            Assert.That(b.Throwing, Is.False, "one try every 2.5 s");

            b.ResetForRound(map.SpawnB, map.SpawnBYaw);
            b = BotThatLostThePlayer(5f);
            b.SeedRng(SeedWhoseFirstDraw(true, chance));
            b.Think(Dt);
            Assert.That(b.Throwing, Is.False, "within 7 m: no frag");

            b.ResetForRound(map.SpawnB, map.SpawnBYaw);
            b = BotThatLostThePlayer(12f);
            b.LastSeenTime = now - 0.5;
            b.Think(Dt);
            Assert.That(b.Throwing, Is.False, "seen half a second ago: no frag yet");

            b.ResetForRound(map.SpawnB, map.SpawnBYaw);
            b = BotThatLostThePlayer(12f);
            b.SeedRng(SeedWhoseFirstDraw(true, chance));
            b.AimYaw = Math.PI * 0.5 - 1.2;              // (69 degrees off)
            b.Think(Dt);
            Assert.That(b.TurnsToThrow, Is.True, "the level's chance says yes");
            Assert.That(b.Throwing, Is.False, "but it has to turn there first");
            double yaw = b.AimYaw, rate = BotRules.DIFF[1].Turn * Math.PI / 180.0 * Dt;
            int turned = 0;
            for (; !b.Throwing && turned < 60; turned++)
            {
                b.Think(Dt);
                Assert.That(Math.Abs(b.AimYaw - yaw), Is.LessThanOrEqualTo(rate * 1.001), "no faster than it turns in a fight");
                yaw = b.AimYaw;
            }
            Assert.That(b.Throwing, Is.True, "it faces there: the throw's wind-up");
            Assert.That(turned * Dt, Is.InRange(0.25, BotHunt.THROW_TURN_S));
            Assert.That(b.Grenades, Is.EqualTo(FighterRules.START_GRENADES - 1), "its frag spent");
            Assert.That(BotSteer.Facing(b.AimYaw).Dot(new GVec3(-1f, 0f, 0f)), Is.GreaterThan(0.99f), "where it saw the player");
            b.Think(Dt);
            Assert.That(b.Motion.MoveDir.Length(), Is.EqualTo(0f), "its next thought: it stands for the wind-up");
            Assert.That(b.Motion.Sprinting, Is.False);

            for (int i = 0; i < 60 && b.Throwing; i++)
                b.Tick();                                // (frozen in the prep: the throw goes on all the same)
            Assert.That(b.Throwing, Is.False, "the frag left the hand");
            Grenade g = Object.FindObjectsByType<Grenade>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(x => x.Thrower == b);
            Assert.That(g, Is.Not.Null, "a grenade of the bot's");
            Vector3 toPlayer = arena.Player.transform.position - b.transform.position;
            Vector3 v = g.Body.linearVelocity;
            toPlayer.y = 0f;
            v.y = 0f;
            Assert.That(Vector3.Dot(v.normalized, toPlayer.normalized), Is.GreaterThan(0.95f), "thrown toward where it saw the player");
        }

        /// The player comes in sight as it turns to throw, or it would have to turn too far: it keeps its frag.
        [Test]
        public void ItKeepsItsFragWhenItCannotThrowItInTime([Values] bool seen)
        {
            Bot b = BotThatLostThePlayer(12f);           // (its back to where it saw him: half a turn takes a NORMAL bot 0.97 s)
            b.SeedRng(SeedWhoseFirstDraw(true, BotRules.DIFF[1].Grenade));
            b.Think(Dt);
            Assert.That(b.TurnsToThrow, Is.True);
            b.PerceiveTimer = 100.0;
            if (seen)
                b.SeeTarget = true;
            int ticks = 0;
            for (; b.TurnsToThrow && ticks < 120; ticks++)
                b.Think(Dt);
            Assert.That(b.Throwing, Is.False);
            Assert.That(b.Grenades, Is.EqualTo(FighterRules.START_GRENADES));
            Assert.That(ticks * Dt, seen ? Is.LessThan(0.05) : Is.EqualTo(BotHunt.THROW_TURN_S).Within(0.05));
        }

        // --- _check_stuck -----------------------------------------------------------------------------------------

        [Test]
        public void ABotThatGetsNowhereStepsAsideTurnsItsStrafeAndPicksAnotherPoint()
        {
            Bot b = arena.Bot;
            b.Frozen = false;
            b.Target = null;
            b.Place(W(new GVec3(19.5f, 0f, 10f)));
            b.AimYaw = -Math.PI * 0.5;                   // facing +X: the hall's east wall 1.4 m ahead
            Physics.SyncTransforms();
            var beyond = new GVec3(30f, 0f, 10f);         // its wander point past the wall: it walks into it
            b.WanderPoint = beyond;
            bool detoured = false;
            for (int i = 0; i < 300 && !detoured; i++)   // 5 s
            {
                GVec3 before = b.Motion.Position;
                double strafe = b.StrafeDir;
                now += Dt;
                b.Tick();
                if (b.DetourT <= 0.0)
                    continue;
                detoured = true;
                Assert.That(i * Dt, Is.GreaterThan(Bot.STUCK_S), "after trying for STUCK_S");
                Assert.That(b.DetourT, Is.EqualTo(BotRules.DETOUR_S), "a detour for DETOUR_S");
                Assert.That(b.StrafeDir, Is.EqualTo(-strafe), "the strafe turns");
                Assert.That(b.WanderPoint, Is.Not.EqualTo(beyond), "another wander point");
                Assert.That(b.Detour.DistanceTo(before), Is.EqualTo(Math.Sqrt(2.5 * 2.5 + 0.5 * 0.5)).Within(0.01),
                    "2.5 m to a side and 0.5 m back from where it stood");
                Assert.That(b.Detour.x, Is.EqualTo(before.x - 0.5f).Within(0.01f), "back from the wall it pushed at");
                Assert.That(before.x, Is.LessThan(20.92f), "(the wall held it)");
            }
            Assert.That(detoured, Is.True, "stuck at the wall: a detour within 5 s");
        }

        [Test]
        public void ABotThatDoesNotGetToItsCoverHealsWhereItStands()
        {
            Bot b = arena.Bot;
            b.Frozen = false;
            b.Target = null;
            b.Place(W(new GVec3(19.5f, 0f, 10f)));
            b.AimYaw = -Math.PI * 0.5;
            b.SetHp(b.HpMax * 0.3);
            Physics.SyncTransforms();
            b.State = BotRules.S.COVER;
            b.CoverPoint = new GVec3(30f, 0f, 10f);       // past the hall's east wall
            int detours = 0;
            for (int i = 0; i < 900 && b.State == BotRules.S.COVER; i++)   // 15 s
            {
                double was = b.DetourT;
                now += Dt;
                b.Tick();
                if (was <= 0.0 && b.DetourT > 0.0)
                    detours++;
            }
            Assert.That(detours, Is.GreaterThanOrEqualTo(1), "held up once, it steps aside and tries again");
            Assert.That(b.State, Is.EqualTo(BotRules.S.HEAL), "held up once more, it heals there");
            Assert.That(b.CoverPoint, Is.EqualTo(GVec3.INF));
            for (int i = 0; i < 30; i++)
            {
                now += Dt;
                b.Tick();
            }
            Assert.That(b.Motion.Healing, Is.True, "it heals");
        }

        // A bot 12 m from the player that heard him there and sees nobody, and a shield wall 3 m ahead of it, so far to its side.
        Bot BeforeAWall(float off, out ShieldWall wall, out GVec3 way, long level = 1)
        {
            Bot b = BotAhead(12f);
            b.Configure(level, arena.Player);
            arena.PrepLeft = 0.5 * Dt;
            arena.Tick(Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            b.SetGrenades(0);
            b.PerceiveTimer = 1000.0;                   // (it looks for nobody)
            b.SeeTarget = false;
            b.HasInfo = true;
            b.LastSeenPos = G(arena.Player.transform.position);
            b.LastSeenTime = now;
            way = (b.LastSeenPos - b.Motion.Position).Normalized();
            wall = ShieldWall.Place(arena.transform, arena.World, GodotSpace.ToUnity(b.Motion.Position + way * 3f + Beside(way) * off), GodotSpace.ToUnity(way * -1f));
            Physics.SyncTransforms();
            return b;
        }

        static GVec3 Beside(GVec3 way) => new GVec3(-way.z, 0f, way.x);

        // s until this, or `most`
        double Until(Bot b, double most, Func<bool> over)
        {
            double took = 0.0;
            for (; took < most && !over(); took += Dt)
            {
                now += Dt;
                b.Tick();
            }
            return took;
        }

        // what the end of the frame does with a wall that is down (outside play mode it says that it goes and no more: ShieldWall.QueueFree)
        void TakeAway(ShieldWall wall)
        {
            Assert.That(wall.Queued, Is.True, "it goes");
            foreach (int box in wall.MotionBoxes)
                arena.World.RemoveBox(box);
            UnityEngine.Object.DestroyImmediate(wall.gameObject);
            Physics.SyncTransforms();
        }

        // the map's own walls at both hands of the way there, as on a ramp or in a door
        void ShutBothSides(GVec3 at, GVec3 way)
        {
            for (int i = -1; i <= 1; i += 2)
            {
                var side = new GameObject("side") { layer = Layers.World };
                side.transform.SetParent(parent.transform, false);
                side.transform.position = W(at + Beside(way) * (i * 1.6f) + GVec3.UP);
                side.transform.rotation = Quaternion.LookRotation(W(at + way) - W(at));
                side.AddComponent<BoxCollider>().size = new Vector3(0.4f, 2f, 5f);
            }
            Physics.SyncTransforms();
        }

        /// Not in the Godot game, whose bot pushes at it and steps to one side and to the other before it: a shield wall in its way is
        /// walked round in one go, wherever the bot meets it and whichever side it would step to.
        [Test]
        public void AShieldWallInItsWayIsWalkedRound([Values(-1.2f, 0f, 1.2f)] float off, [Values(-1.0, 1.0)] double strafe)
        {
            Bot b = BeforeAWall(off, out ShieldWall wall, out GVec3 _);
            b.StrafeDir = strafe;
            GVec3 before = b.Motion.Position;
            double stood = 0.0;
            double took = Until(b, 7.0, () =>
            {
                if (b.Motion.Position.DistanceTo(before) < 0.5 * Dt && now > 1.0)
                    stood += Dt;
                before = b.Motion.Position;
                return b.Motion.Position.DistanceTo(b.LastSeenPos) <= 1.6;
            });
            Assert.That(took, Is.LessThan(4.5), "it came to where it heard him");
            Assert.That(stood, Is.LessThan(0.5), "and did not stand before the wall");
            Assert.That(wall.Hp, Is.EqualTo(ShieldWall.MAX_HP), "nor shot at it");
        }

        /// Its way round a wall is over when a fight came between.
        [Test]
        public void AFightLaterItsWayRoundAWallIsOver()
        {
            Bot b = BeforeAWall(0f, out ShieldWall _, out GVec3 way);
            Until(b, 3.0, () => b.DetourT > 0.0);
            Assert.That(b.DetourT, Is.GreaterThan(0.0), "it walks round it");
            now += 5.0;                                 // (a fight: it does not walk by its way)
            b.LastSeenTime = now;
            b.Place(W(b.LastSeenPos - way * 5f));
            now += Dt;
            b.Tick();
            Assert.That(b.DetourT, Is.EqualTo(0.0));
        }

        /// An easy bot does not look ahead for a wall: it walks into it first, and then round it.
        [Test]
        public void AnEasyBotFindsAShieldWallByWalkingIntoIt()
        {
            Bot b = BeforeAWall(0f, out ShieldWall wall, out GVec3 way, 0);
            GVec3 start = b.Motion.Position;
            double took = Until(b, 5.0, () => b.DetourT > 0.0);
            Assert.That(took, Is.LessThan(4.0), "it goes round it");
            Assert.That((b.Motion.Position - start).Dot(way), Is.GreaterThan(2f), "from right before it");
            took += Until(b, 6.0, () => b.Motion.Position.DistanceTo(b.LastSeenPos) <= 1.6);
            Assert.That(took, Is.LessThan(7.0), "and comes to where it heard him");
            Assert.That(wall.Hp, Is.EqualTo(ShieldWall.MAX_HP));
        }

        /// On a ramp or in a door there is no way round it: it shoots the wall down and goes on.
        [Test]
        public void AShieldWallThatShutsItsWayIsShotDown()
        {
            Bot b = BeforeAWall(0f, out ShieldWall wall, out GVec3 way);
            ShutBothSides(b.Motion.Position + way * 3f, way);
            double took = Until(b, 6.0, () => wall == null || wall.Hp <= 0.0);
            Assert.That(took, Is.LessThan(5.0), "the wall is down");
            Assert.That(b.Stats.Shots, Is.GreaterThan(3));
            TakeAway(wall);
            took += Until(b, 6.0, () => b.Motion.Position.DistanceTo(b.LastSeenPos) <= 1.6);
            Assert.That(took, Is.LessThan(9.0), "and it came to where it heard him");
        }

        /// One that a player of its own side stands at may be his: that one it lets stand.
        [Test]
        public void TheShieldWallOfAPlayerOfItsSideStands()
        {
            Bot b = BeforeAWall(0f, out ShieldWall wall, out GVec3 way);
            ShutBothSides(b.Motion.Position + way * 3f, way);
            arena.Player.Place(W(b.Motion.Position + way * 5f));
            b.Allies.Add(arena.Player);
            Until(b, 3.0, () => false);
            Assert.That(b.ShootsAWallDown, Is.False);
            Assert.That(wall.Hp, Is.EqualTo(ShieldWall.MAX_HP));
        }

        /// The same wall holds it up once more: it is tired of it. And with somebody in sight a wall is no matter.
        [Test]
        public void HeldUpByTheSameWallOnceMoreItShootsItDown()
        {
            Bot b = BeforeAWall(0f, out ShieldWall wall, out GVec3 way);
            GVec3 start = b.Motion.Position;
            Until(b, 3.0, () => b.DetourT > 0.0);
            Assert.That(b.DetourT, Is.GreaterThan(0.0), "it walks round it");
            Until(b, 4.0, () => (b.Motion.Position - start).Dot(way) > 4f && b.DetourT <= 0.0);
            Assert.That(b.ShootsAWallDown, Is.False);
            b.Place(W(start));
            Until(b, 2.0, () => b.ShootsAWallDown);
            Assert.That(b.ShootsAWallDown, Is.True, "the second time it shoots");
            Assert.That(wall != null, Is.True);
            b.SeeTarget = true;
            now += Dt;
            b.Tick();
            Assert.That(b.ShootsAWallDown, Is.False, "it has somebody to fight");
        }

        /// Between two walls there is no side to step to: it goes back a bit, and whoever stands before it can come out.
        [Test]
        public void InANarrowPlaceItStepsBack()
        {
            Bot b = arena.Bot;
            b.Frozen = false;
            b.Target = null;
            b.Place(W(new GVec3(19.5f, 0f, 10f)));
            b.AimYaw = -Math.PI * 0.5;                   // the hall's east wall 1.4 m ahead, and a wall at each hand
            foreach (float z in new[] { 9f, 11f })
            {
                var wall = new GameObject("wall") { layer = Layers.World };
                wall.transform.SetParent(parent.transform, false);
                wall.transform.position = W(new GVec3(19.5f, 1f, z));
                wall.AddComponent<BoxCollider>().size = new Vector3(4f, 2f, 0.4f);
            }
            Physics.SyncTransforms();
            b.WanderPoint = new GVec3(30f, 0f, 10f);
            for (int i = 0; i < 300 && b.DetourT <= 0.0; i++)
            {
                now += Dt;
                b.Tick();
            }
            Assert.That(b.DetourT, Is.GreaterThan(0.0));
            Assert.That(b.Detour.x, Is.EqualTo(b.Motion.Position.x - 2.0f).Within(0.1f), "2 m back");
            Assert.That(b.Detour.z, Is.EqualTo(b.Motion.Position.z).Within(0.1f), "and to no side");
        }

        // --- _team_errand and _crawl ------------------------------------------------------------------------------

        [Test]
        public void TheBotGoesToHelpAKnockedPlayerUp_WhenTheTeamsArenaNamesIt()
        {
            // (who is named and when: ArenaTeamTests; a knocked bot of its team: the same place)
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            var team = new Mates(b, p) { Helper = b };
            b.JoinTeam(team);
            Assert.That(b.Allies, Is.EqualTo(new List<FighterBase> { p }));
            Assert.That(b.RunTeamErrand(Dt, false), Is.False, "nobody knocked, may not follow: no errand");
            Assert.That(b.HelpsNow(), Is.Null);

            team.Down.Add(p);
            Assert.That(b.HelpsNow(), Is.SameAs(p));
            Assert.That(b.RunTeamErrand(Dt, false), Is.True, "the player knocked 10 m off");
            Assert.That(b.Motion.MoveDir.y, Is.GreaterThan(0.99f), "it walks there (straight ahead)");
            Assert.That(b.Motion.Sprinting, Is.True, "at a run");
            Assert.That(team.Revives, Is.Empty, "not there yet");

            team.Helper = null;
            Assert.That(b.RunTeamErrand(Dt, false), Is.False, "another one is named, or nobody: it stays at its work");
            team.Helper = b;
            team.Reviver[p] = p;
            Assert.That(b.RunTeamErrand(Dt, false), Is.False, "someone else revives it");
            team.Reviver.Clear();
            Assert.That(b.RunTeamErrand(Dt, false), Is.True);
            b.State = BotRules.S.COVER;
            Assert.That(b.HelpsNow(), Is.Null, "on its way behind a cover: it needs help itself");
            b.State = BotRules.S.SEARCH;

            b = BotAhead((float)(FighterRules.REVIVE_RANGE - 0.5));
            Assert.That(b.RunTeamErrand(Dt, false), Is.True);
            Assert.That(b.Motion.MoveDir.Length(), Is.EqualTo(0f), "within REVIVE_RANGE - 0.3 on the floor: it stands");
            Assert.That(b.Motion.Sprinting, Is.False);
            Assert.That(team.Revives, Is.EqualTo(new[] { b.name + " revives " + p.name }), "and the team arena's revive starts");
        }

        [Test]
        public void TheBotRevivesAMateLyingUpASlopeFromWhereItsLegsHoldItOff()
        {
            // bot.gd _team_errand (b5f1a20c, lane sp-body): near enough on the floor (REVIVE_RANGE - 0.3) and within the
            // revive's range in 3-D (REVIVE_RANGE): a mate knocked down up a slope or stairs holds the bot off with its
            // lying legs farther than REVIVE_RANGE - 0.4 in 3-D, where the bot used to press into the legs for good
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            var team = new Mates(b, p) { Helper = b };
            b.JoinTeam(team);
            team.Down.Add(p);
            GVec3 at = G(p.transform.position);
            // the bot 1.62 m off on the floor and 0.6 m below: 1.73 m in 3-D
            b.Place(W(at + new GVec3(1.62f, -0.6f, 0f)));
            Physics.SyncTransforms();
            Assert.That(b.RunTeamErrand(Dt, false), Is.True);
            Assert.That(b.Motion.MoveDir.Length(), Is.EqualTo(0f), "it stands to revive (3-D 1.73 m: past the old 1.6 m)");
            Assert.That(team.Revives, Has.Count.EqualTo(1));
            // 1.75 m off on the floor: it walks on
            team.Revives.Clear();
            b.Place(W(at + new GVec3(1.75f, 0f, 0f)));
            Physics.SyncTransforms();
            Assert.That(b.RunTeamErrand(Dt, false), Is.True);
            Assert.That(b.Motion.MoveDir.Length(), Is.GreaterThan(0.5f), "past REVIVE_RANGE - 0.3 on the floor: on its way");
            Assert.That(team.Revives, Is.Empty);
            // 1.5 m off on the floor but 1.4 m below: 2.05 m in 3-D, past the revive's range
            b.Place(W(at + new GVec3(1.5f, -1.4f, 0f)));
            Physics.SyncTransforms();
            Assert.That(b.RunTeamErrand(Dt, false), Is.True);
            Assert.That(b.Motion.MoveDir.Length(), Is.GreaterThan(0.5f), "out of REVIVE_RANGE in 3-D: on its way");
            Assert.That(team.Revives, Is.Empty);
        }

        [Test]
        public void TheBotKeepsNearItsHumanTeammate()
        {
            Player p = arena.Player;
            Bot b = BotAhead(12f);
            var team = new Mates(b, p);
            b.JoinTeam(team);
            Assert.That(b.RunTeamErrand(Dt, true), Is.True, "12 m from the player (past FOLLOW_M): it goes to it");
            Assert.That(b.Following, Is.True);
            Assert.That(b.Motion.MoveDir.y, Is.GreaterThan(0.9f), "toward the spot behind the player");

            b = BotAhead(5f);
            Assert.That(b.RunTeamErrand(Dt, true), Is.True, "on its way: on until within 4 m");
            b = BotAhead(3f);
            Assert.That(b.RunTeamErrand(Dt, true), Is.False, "3 m off: there");
            Assert.That(b.Following, Is.False);
            b = BotAhead(9.5f);
            Assert.That(b.RunTeamErrand(Dt, true), Is.False, "9.5 m off, not on its way: it stays (within FOLLOW_M)");

            team.Down.Add(p);
            b = BotAhead(12f);
            Assert.That(b.RunTeamErrand(Dt, true), Is.False, "a knocked teammate is not followed");
        }

        [Test]
        public void KnockedTheBotCrawlsToTheNearestTeammateUp()
        {
            // (_think crawls a knocked bot; the knock itself is the squad lane's team arena: RunCrawl drives _crawl here)
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            var team = new Mates(b, p);
            b.JoinTeam(team);
            b.RunCrawl(Dt);
            Assert.That(b.Motion.MoveDir.y, Is.GreaterThan(0.99f), "toward the player 10 m ahead");
            b = BotAhead((float)Bot.CRAWL_NEAR_M - 0.3f);
            b.RunCrawl(Dt);
            Assert.That(b.Motion.MoveDir.Length(), Is.EqualTo(0f), "within 1.5 m: still");
            b = BotAhead(10f);
            team.Reviver[b] = p;
            b.RunCrawl(Dt);
            Assert.That(b.Motion.MoveDir.Length(), Is.EqualTo(0f), "being revived: still");
            team.Reviver.Clear();
            team.Down.Add(p);
            b.RunCrawl(Dt);
            Assert.That(b.Motion.MoveDir.Length(), Is.EqualTo(0f), "no teammate up: still");
        }
    }
}
