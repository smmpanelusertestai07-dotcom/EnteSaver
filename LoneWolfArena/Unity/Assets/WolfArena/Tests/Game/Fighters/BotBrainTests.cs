// Brain lane: Assets/WolfArena/Tests/Game/Fighters/BotBrainTests.cs. The bot's brain (Bot.Brain.cs: scripts/bot.gd on
// main b2353d6, the file's last commit 3508844) on the greybox's counted match (ArenaFightFixture): configure at the
// spawn, the frozen prep, the stance lock's count, _perceive's look and reaction, hear, _decide's states, _cover and
// _find_cover on a map without cover, _search's point, _face_point, _retarget with a team, reset_for_round's brain part
// and the first thought of the fight. The moves, the aim and the shots are STEP 2's (Bot.Move.cs, Bot.Fight.cs);
// bot_check.gd's scenes STEP 3's.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game.Tests
{
    public sealed class BotBrainTests : ArenaFightFixture
    {
        const double Dt = FighterMotion.Dt;

        // a Unity place in the arena's own Godot space (as the bot reads its target's)
        GVec3 G(Vector3 world) => GodotSpace.ToGodot(arena.transform.InverseTransformPoint(world));

        // ... and back
        Vector3 W(GVec3 godot) => arena.transform.TransformPoint(GodotSpace.ToUnity(godot));

        /// <summary>The bot `metres` ahead of the player, its back to the player (facing +X).</summary>
        Bot BotAway(float metres)
        {
            Bot b = BotAhead(metres);
            b.AimYaw = -Math.PI * 0.5;
            Physics.SyncTransforms();
            return b;
        }

        /// <summary>team_arena.gd for two teams of one: the player's (0) and the bot's (1).</summary>
        sealed class TwoTeams : IBotTeam
        {
            readonly List<FighterBase>[] teams = { new List<FighterBase>(), new List<FighterBase>() };
            public readonly HashSet<FighterBase> Down = new HashSet<FighterBase>();
            public int Cancels;

            public TwoTeams(FighterBase mine, FighterBase theirs)
            {
                teams[0].Add(mine);
                teams[1].Add(theirs);
            }

            public int TeamOf(FighterBase f) => f == null ? -1 : teams[0].Contains(f) ? 0 : 1;
            public bool Ally(FighterBase f) => TeamOf(f) == 0;
            public IReadOnlyList<FighterBase> Members(int team) => teams[team];
            public FighterBase TeamLeader(int team) => teams[team][0];
            public FighterBase ReviveCandidate(FighterBase f) => null;
            public bool StartRevive(FighterBase f, FighterBase target) => false;
            public void CancelRevive(FighterBase f) => Cancels++;
            public bool Knocked(FighterBase f) => Down.Contains(f);
            public FighterBase RevivedBy(FighterBase f) => null;
            public FighterBase HelperOf(FighterBase down) => null;
            public int SlotOf(FighterBase f) => 0;
        }

        // --- configure ------------------------------------------------------------------------------------------

        [Test]
        public void TheArenaConfiguresTheBotAtItsSpawn()
        {
            Bot b = arena.Bot;
            Assert.That(b.Difficulty, Is.EqualTo(1L), "a new install's difficulty: NORMAL");
            Assert.That(b.Level, Is.SameAs(BotRules.DIFF[1]), "its level");
            Assert.That(b.Target, Is.SameAs(arena.Player), "it fights the player");
            Assert.That(b.StrafeDir == 1.0 || b.StrafeDir == -1.0, Is.True, "the strafe's first side");
            Assert.That(b.State, Is.EqualTo(BotRules.S.SEARCH));
            Assert.That(b.TeamArena, Is.Null, "the 1 vs 1: no team arena");
            Assert.That(b.Enemies.Count + b.Allies.Count, Is.EqualTo(0), "nor enemies and allies");
            Assert.That(b.Frozen, Is.True, "frozen through the prep");
        }

        [Test]
        public void ConfigureHoldsTheLevelBetweenEasyAndHard()
        {
            Bot b = arena.Bot;
            b.Configure(-3, null);
            Assert.That(b.Difficulty, Is.EqualTo(0L), "clampi(-3, 0, 2)");
            Assert.That(b.Level, Is.SameAs(BotRules.DIFF[0]));
            Assert.That(b.Target, Is.Null);
            b.Configure(7, arena.Player);
            Assert.That(b.Difficulty, Is.EqualTo(2L), "clampi(7, 0, 2)");
            Assert.That(b.Level, Is.SameAs(BotRules.DIFF[2]));
            Assert.That(b.Target, Is.SameAs(arena.Player));
        }

        [Test]
        public void ConfigureDrawsTheStrafeSideFromTheBotsGenerator()
        {
            foreach (ulong seed in new ulong[] { 1, 7, 12345, 99991 })
            {
                var godot = new Pcg32 { Seed = seed };
                arena.Bot.SeedRng(seed);
                arena.Bot.Configure(1, arena.Player);
                Assert.That(arena.Bot.StrafeDir, Is.EqualTo(godot.Randf() < 0.5 ? 1.0 : -1.0), "seed " + seed);
            }
        }

        // --- the tick -------------------------------------------------------------------------------------------

        [Test]
        public void AFrozenBotDoesNotThink()
        {
            Bot b = arena.Bot;
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            for (int i = 0; i < 5; i++)
                b.Tick();
            Assert.That(b.PerceiveTimer, Is.EqualTo(0.0), "no look in the prep");
            Assert.That(b.SeeTarget, Is.False);
            Assert.That(b.State, Is.EqualTo(BotRules.S.SEARCH));
            Assert.That(b.Reaction, Is.EqualTo(0.0), "no timer runs");
        }

        [Test]
        public void TheStanceLockCountsDownOnceATick()
        {
            Bot b = arena.Bot;
            Assert.That(b.TakeStance(MotionStance.Prone), Is.True, "it lies down");
            double locked = b.Motion.StanceLock;
            Assert.That(locked, Is.GreaterThan(2 * Dt), "a stance change holds a while");
            b.Tick();
            Assert.That(b.Motion.StanceLock, Is.EqualTo(locked - Dt).Within(1e-12), "one tick off (the brain's count given back)");
            Assert.That(b.Motion.Stance, Is.EqualTo(MotionStance.Prone));
        }

        [Test]
        public void TheBotLooksForThePlayerOnceTheFightStarts()
        {
            Bot b = arena.Bot;
            arena.PrepLeft = 0.5 * Dt;
            arena.Tick(Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(b.Frozen, Is.False, "the fight unfreezes it");
            b.Tick();
            Assert.That(b.PerceiveTimer, Is.EqualTo(0.1).Within(1e-12), "it looked: the next look in 0.1 s");
            Assert.That(b.SeeTarget, Is.True, "the player across the open hall, ahead");
            Assert.That(b.State, Is.EqualTo(BotRules.S.ENGAGE));
            Assert.That(b.TrackTime, Is.EqualTo(Dt).Within(1e-12), "tracked one tick");
            Assert.That(b.Reaction, Is.GreaterThan(0.0), "still reacting");
        }

        // --- _perceive and hear ---------------------------------------------------------------------------------

        [Test]
        public void TheBotSeesThePlayerAheadAndDrawsItsReaction()
        {
            Bot b = BotAhead(10f);
            b.Perceive();
            Assert.That(b.SeeTarget, Is.True, "the player 10 m ahead");
            Assert.That(b.HasInfo, Is.True);
            Assert.That(b.LastSeenTime, Is.EqualTo(now));
            Assert.That(b.LastSeenPos.DistanceTo(G(arena.Player.transform.position)), Is.LessThan(1e-4f), "where it stands");
            Assert.That(b.TrackTime, Is.EqualTo(0.0));
            // NORMAL, the player silent for 3 s: the level's reaction x 0.8 to 1.25, and at least 0.6 to 0.9 s
            BotLevel lv = BotRules.DIFF[1];
            Assert.That(b.Reaction, Is.GreaterThanOrEqualTo(Math.Max(lv.Reaction * 0.8, 0.6) - 1e-6));
            Assert.That(b.Reaction, Is.LessThanOrEqualTo(Math.Max(lv.Reaction * 1.25, 0.9) + 1e-6));
            double first = b.Reaction;
            b.Perceive();
            Assert.That(b.Reaction, Is.EqualTo(first), "still in sight: no new reaction");
        }

        [Test]
        public void ThePlayerBehindAFarBotIsUnseen()
        {
            Bot b = BotAway(10f);
            b.Perceive();
            Assert.That(b.SeeTarget, Is.False, "10 m behind it, not alerted");
            Assert.That(b.HasInfo, Is.False);
        }

        [Test]
        public void AnAlertOrNearBotSeesBehindIt()
        {
            Bot b = BotAway(10f);
            b.LastSeenTime = now - 2.0;
            b.Perceive();
            Assert.That(b.SeeTarget, Is.True, "saw it 2 s ago: it looks every way");
            b.SeeTarget = false;
            b.LastSeenTime = now - 10.0;
            b.LastAttackedTime = now - 1.0;
            b.Perceive();
            Assert.That(b.SeeTarget, Is.True, "hit a second ago");

            b = BotAway(4f);
            b.SeeTarget = false;
            b.LastSeenTime = -999.0;
            b.LastAttackedTime = -99.0;
            b.Perceive();
            Assert.That(b.SeeTarget, Is.True, "4 m behind it");
        }

        [Test]
        public void TheBotHearsASoundWithinItsRange()
        {
            Bot b = BotAway(10f);
            Vector3 shot = arena.Player.transform.position;
            b.Hear(shot, 1.0);
            Assert.That(b.HasInfo, Is.True, "a shot 10 m off");
            Assert.That(b.LastSeenPos.DistanceTo(G(shot)), Is.LessThan(1e-4f), "it goes where it came from");
            Assert.That(b.LastSeenTime, Is.EqualTo(now - 1.0), "as if seen a second ago");

            b.HasInfo = false;
            GVec3 far = b.Motion.Position + new GVec3(0f, 0f, (float)(BotRules.DIFF[1].Hear + 1.0));
            b.Hear(far, 1.0);
            Assert.That(b.HasInfo, Is.False, "past its hearing");
            b.Hear(far, 2.0);
            Assert.That(b.HasInfo, Is.True, "a louder one");

            b.HasInfo = false;
            b.SeeTarget = true;
            b.Hear(shot, 1.0);
            Assert.That(b.HasInfo, Is.False, "in sight of its target, sounds change nothing");
        }

        // --- _decide, _cover, _find_cover -----------------------------------------------------------------------

        [Test]
        public void TheBotEngagesChasesAndSearches()
        {
            Bot b = BotAhead(10f);
            b.SeeTarget = true;
            b.Decide(Dt);
            Assert.That(b.State, Is.EqualTo(BotRules.S.ENGAGE), "in sight");
            b.SeeTarget = false;
            b.HasInfo = true;
            b.LastSeenTime = now - 5.0;
            b.LastSeenPos = G(arena.Player.transform.position);
            b.Decide(Dt);
            Assert.That(b.State, Is.EqualTo(BotRules.S.CHASE), "seen 5 s ago, 10 m off");
            b.LastSeenPos = b.Motion.Position + new GVec3(1f, 0f, 0f);
            b.Decide(Dt);
            Assert.That(b.State, Is.EqualTo(BotRules.S.SEARCH), "there already: nothing to chase");
            Assert.That(b.HasInfo, Is.False);
            b.HasInfo = true;
            b.LastSeenPos = G(arena.Player.transform.position);
            b.LastSeenTime = now - 12.5;
            b.Decide(Dt);
            Assert.That(b.State, Is.EqualTo(BotRules.S.SEARCH), "the trail went cold after 12 s");
        }

        [Test]
        public void HealingStopsWhenShotAtInSight()
        {
            Bot b = BotAhead(10f);
            b.State = BotRules.S.HEAL;
            b.SeeTarget = true;
            b.Decide(Dt);
            Assert.That(b.State, Is.EqualTo(BotRules.S.HEAL), "not shot at: it heals on");
            b.LastAttackedTime = now - 0.2;
            b.Decide(Dt);
            Assert.That(b.State, Is.EqualTo(BotRules.S.ENGAGE), "shot at in sight: it fights back");
        }

        [Test]
        public void TheGreyboxHasNoCoverSoTheBotFights()
        {
            Bot b = BotAhead(10f);
            Assert.That(b.FindCover(), Is.EqualTo(GVec3.INF), "no cover points");
            b.State = BotRules.S.COVER;
            b.CoverPoint = GVec3.INF;
            b.Cover(Dt);
            Assert.That(b.State, Is.EqualTo(BotRules.S.ENGAGE), "no point: it fights");

            b.State = BotRules.S.COVER;
            b.SeeTarget = false;
            b.CoverPoint = b.Motion.Position + new GVec3(0.5f, 0f, 0f);
            b.Cover(Dt);
            Assert.That(b.State, Is.EqualTo(BotRules.S.HEAL), "at its point: it heals");
            Assert.That(b.CoverPoint, Is.EqualTo(GVec3.INF), "the point used");
        }

        // --- _search and _face_point ----------------------------------------------------------------------------

        [Test]
        public void TheSearchPicksAPointAndKeepsIt()
        {
            Bot b = BotAhead(10f);
            b.Target = null;
            b.Search(Dt);
            GVec3 w = b.WanderPoint;
            Assert.That(w.IsFinite(), Is.True, "a point to walk to");
            if (arena.NavReady)
                Assert.That(Math.Abs(w.x) <= GreyboxMap.HX + GreyboxMap.AL_D + 0.6f && Math.Abs(w.z) <= GreyboxMap.HZ + 0.6f,
                    Is.True, "on the hall's floor: " + w);
            else
                Assert.That(Math.Abs(w.x - arena.ZoneCenterGodot.x) <= 8f && Math.Abs(w.z - arena.ZoneCenterGodot.z) <= 8f,
                    Is.True, "the zone's centre +- 8 m: " + w);
            if (b.Motion.Position.DistanceTo(w) >= 1.5f)
            {
                b.Search(Dt);
                Assert.That(b.WanderPoint, Is.EqualTo(w), "the same point until it is there");
            }
        }

        [Test]
        public void ASearchNeverStandsAtAPointItCannotReach([Values(false, true)] bool mesh)
        {
            Bot b = BotAhead(10f);
            b.Target = null;
            b.NavReady = mesh;                          // (this hall has no mesh: with it no way is found, without it the point is over its head)
            GVec3 above = b.Motion.Position + GVec3.UP * 2.6f;
            b.WanderPoint = above;
            int ticks = 0;
            for (; ticks < 60 && b.WanderPoint == above; ticks++)
                b.Search(Dt);
            Assert.That(b.WanderPoint, Is.Not.EqualTo(above), "another point within a second");
            Assert.That(ticks * Dt, Is.GreaterThan(0.4), "not at once: it may just be setting off");
        }

        // The fight, the bot searching with nobody in sight; it looks for nobody in this test.
        Bot BotThatSearches(float metres)
        {
            Bot b = BotAway(metres);
            arena.PrepLeft = 0.5 * Dt;
            arena.Tick(Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            b.PerceiveTimer = 1000.0;
            b.SeeTarget = false;
            b.HasInfo = false;
            return b;
        }

        /// More than half of its new places lie round where it heard him last, however long he has been somewhere else; not until it has
        /// heard nothing for 25 s do they lie round where he is.
        [Test]
        public void ItSearchesWhereItHeardHim_NotWhereHeIs()
        {
            Bot b = BotThatSearches(38f);
            arena.Player.Place(map.SpawnA + Vector3.right * 10f);       // (in the hall: a place outside the flood's ring is not searched)
            GVec3 he = G(arena.Player.transform.position), heard = b.Motion.Position + new GVec3(-4f, 0f, 0f);
            (int Heard, int He) Round()
            {
                int near = 0, his = 0;
                for (int i = 0; i < 300; i++)
                {
                    b.WanderPoint = GVec3.INF;
                    b.Search(Dt);
                    GVec3 w = b.WanderPoint;
                    if (Math.Abs(w.x - heard.x) <= 12.01 && Math.Abs(w.z - heard.z) <= 12.01)
                        near++;
                    if (Math.Abs(w.x - he.x) <= 12.01 && Math.Abs(w.z - he.z) <= 12.01)
                        his++;
                }
                return (near, his);
            }
            b.Hear(W(heard), 1.0);
            (int Heard, int He) now1 = Round();
            Assert.That(now1.Heard, Is.GreaterThan(150), "round the sound");
            Assert.That(now1.He, Is.LessThan(100), "not round him");
            for (int i = 0; i < 25.1 / Dt; i++)
                b.Hunt.Tick(Dt);
            (int Heard, int He) now2 = Round();
            Assert.That(now2.He, Is.GreaterThan(now1.He + 100), "nothing for 25 s: round him");
        }

        /// At a place it came to it stands and looks to both sides before it goes on; so it does where it saw him last.
        [Test]
        public void ItLooksToBothSidesWhereItCameTo([Values] bool chased)
        {
            Bot b = BotThatSearches(20f);
            GVec3 stood = b.Motion.Position;
            double from = b.AimYaw, most = 0.0, least = 0.0;
            if (chased)
            {
                b.HasInfo = true;
                b.LastSeenPos = stood + new GVec3(1f, 0f, 0f);
                b.LastSeenTime = now - 2.0;
            }
            else
            {
                b.WanderPoint = stood + new GVec3(1f, 0f, 0f);
            }
            int ticks = 0;
            do
            {
                now += Dt;
                b.Tick();
                ticks++;
                most = Math.Max(most, b.AimYaw - from);
                least = Math.Min(least, b.AimYaw - from);
            }
            while (b.Hunt.Looking && ticks < 200);
            Assert.That(ticks * Dt, Is.InRange(chased ? 0.75 : 0.45, 1.7));
            Assert.That(b.State, Is.EqualTo(BotRules.S.SEARCH));
            Assert.That(b.Motion.Position.DistanceTo(stood), Is.LessThan(0.5f), "it stood");
            double deg = 180.0 / Math.PI;
            Assert.That(Math.Max(most, -least) * deg, Is.GreaterThan(15.0), "it turned");
            // (a next place that lies right beside it is looked at first)
            for (int i = 0; i < 400 && b.Motion.Position.DistanceTo(stood) <= 1.0f; i++)
            {
                now += Dt;
                b.Tick();
            }
            Assert.That(b.Motion.Position.DistanceTo(stood), Is.GreaterThan(1.0f), "and it goes on");
        }

        /// A bot that stands and looks would keep its mates from getting on, in a door or a coach.
        [Test]
        public void WithAMateAtItsHeelsItDoesNotStandAndLook()
        {
            Bot b = BotThatSearches(20f);
            b.Hunt.LookRound(b.AimYaw, 1.0, 1.0, new Pcg32 { Seed = 3 });
            now += Dt;
            b.Tick();
            Assert.That(b.Hunt.Looking, Is.True);
            Assert.That(b.Motion.MoveDir.Length(), Is.Zero);
            b.Allies.Add(arena.Player);
            arena.Player.Place(W(b.Motion.Position + new GVec3(0f, 0f, 1.5f)));
            now += Dt;
            b.Tick();
            Assert.That(b.Hunt.Looking, Is.False, "it goes on");
        }

        /// Near where it heard somebody it runs, but it does not sprint: farther off it does.
        [Test]
        public void NearASoundItDoesNotSprint()
        {
            Bot b = BotThatSearches(30f);
            b.SetGrenades(0);                           // (it would stand and turn to throw one)
            void Go(float metres)
            {
                b.HasInfo = false;
                b.Hunt.ResetForRound();
                b.AimYaw = Math.PI * 0.5;               // (toward it: nobody sprints backwards)
                b.Hear(W(b.Motion.Position + new GVec3(-metres, 0f, 0f)), 1.0);
                for (int i = 0; i < 40; i++)
                {
                    now += Dt;
                    b.Tick();
                }
            }
            Go(20f);
            Assert.That(b.State, Is.EqualTo(BotRules.S.CHASE));
            Assert.That(b.Motion.Sprinting, Is.True, "18 m to go");
            Go(11f);
            Assert.That(b.State, Is.EqualTo(BotRules.S.CHASE));
            Assert.That(b.Motion.Sprinting, Is.False, "9 m to go");
            Assert.That(b.Motion.MoveDir.Length(), Is.GreaterThan(0.9f), "but it goes there");
        }

        [Test]
        public void OutOfSightItLoadsAGunThatIsHalfEmpty()
        {
            Bot b = BotThatSearches(20f);
            WeaponState gun = b.Gun();
            gun.Ammo = gun.Def.Mag / 2 - 1;
            for (int i = 0; i < 114; i++)
            {
                now += Dt;
                b.Tick();
            }
            Assert.That(gun.Reloading, Is.False, "1.9 s since the round began");
            for (int i = 0; i < 12; i++)
            {
                now += Dt;
                b.Tick();
            }
            Assert.That(gun.Reloading, Is.True);
        }

        [Test]
        public void TheBotTurnsToAPointAtItsLevelsRate()
        {
            Bot b = BotAhead(10f);                      // facing -X: yaw pi/2
            GVec3 point = b.EyeG() + new GVec3(0f, 0f, -20f);  // along -Z: yaw 0
            Assert.That(b.FacePoint(point, Dt, 1.0), Is.False, "a quarter turn away");
            Assert.That(b.AimYaw, Is.LessThan(Math.PI * 0.5).And.GreaterThan(0.0), "turning the short way");
            bool on = false;
            for (int i = 0; i < 600 && !on; i++)
                on = b.FacePoint(point, Dt, 1.0);
            Assert.That(on, Is.True, "on it within 10 s");
            Assert.That(b.AimYaw, Is.EqualTo(0.0).Within(BotRules.FACE_ON_DEG * Math.PI / 180.0), "facing -Z");
        }

        // --- the stance ---------------------------------------------------------------------------------------------

        /// It lies or crouches to fight. Once he is out of its sight it gets up and runs after him, also when it hears his steps on the
        /// way; it does not get up at once (he may show himself again), nor while it heals behind its wall.
        [Test]
        public void ItGetsUpAgainWhenItHasLostHim([Values(MotionStance.Crouch, MotionStance.Prone)] MotionStance low, [Values] bool hears)
        {
            Bot b = BotAhead(20f);
            arena.PrepLeft = 0.5 * Dt;
            arena.Tick(Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(b.TakeStance(low), Is.True);
            b.SetGrenades(0);
            b.PerceiveTimer = 1000.0;                   // (it looks no more: he is behind something)
            b.SeeTarget = false;
            b.HasInfo = true;
            b.LastSeenPos = G(arena.Player.transform.position);
            double lost = b.LastSeenTime = now;
            void To(double s)
            {
                while (now < lost + s - 1e-9)
                {
                    now += Dt;
                    if (hears)
                        b.Hear(arena.Player.transform.position, 1.0);
                    b.Tick();
                }
            }
            To(0.8);
            Assert.That(b.State, Is.EqualTo(BotRules.S.CHASE), "after him");
            Assert.That(b.Motion.Stance, Is.EqualTo(low), "not at once");
            To(1.2);
            Assert.That(b.Motion.Stance, Is.EqualTo(MotionStance.Stand), "up again");
            To(1.6);
            Assert.That(b.State, Is.EqualTo(BotRules.S.CHASE));
            Assert.That(b.Motion.Sprinting, Is.True, "and it runs (once it is near him it does not sprint any more)");
            Assert.That(b.TakeStance(low), Is.True);
            b.SetHp(b.HpMax * 0.3);
            b.State = BotRules.S.HEAL;
            To(3.0);
            Assert.That(b.State, Is.EqualTo(BotRules.S.HEAL), "(it heals)");
            Assert.That(b.Motion.Stance, Is.EqualTo(low), "and stays down for it");
        }

        // --- teams ----------------------------------------------------------------------------------------------

        [Test]
        public void ATeamBotTargetsTheOtherTeam()
        {
            Bot b = BotAhead(10f);
            var teams = new TwoTeams(arena.Player, b);
            b.JoinTeam(teams);
            Assert.That(b.TeamArena, Is.SameAs(teams));
            Assert.That(b.Enemies, Is.EqualTo(new List<FighterBase> { arena.Player }), "the other team");
            Assert.That(b.Allies, Is.Empty, "itself is no ally");
            b.Target = null;
            b.SeeTarget = true;
            b.TrackTime = 1.0;
            b.Retarget();
            Assert.That(b.Target, Is.SameAs(arena.Player), "the enemy in sight");
            Assert.That(b.SeeTarget, Is.False, "a new face: the reaction again");
            Assert.That(b.TrackTime, Is.EqualTo(0.0));

            b.AimYaw = -Math.PI * 0.5;
            b.SeeTarget = true;
            b.Retarget();
            Assert.That(b.SeeTarget, Is.True, "the same target: nothing new");

            b.JoinTeam(null);
            Assert.That(b.TeamArena, Is.Null);
            Assert.That(b.Enemies.Count + b.Allies.Count, Is.EqualTo(0), "back to the 1 vs 1");
        }

        // --- reset_for_round ------------------------------------------------------------------------------------

        [Test]
        public void ANewRoundForgetsTheLastOne()
        {
            Bot b = BotAhead(10f);
            b.Perceive();
            Assert.That(b.SeeTarget, Is.True);
            b.State = BotRules.S.CHASE;
            b.CoverPoint = GVec3.ZERO;
            b.WanderPoint = GVec3.ONE;
            b.Zone.Goal = GVec3.ONE;
            b.Zone.Hold = true;
            b.ResetForRound(map.SpawnB, map.SpawnBYaw);
            Assert.That(b.State, Is.EqualTo(BotRules.S.SEARCH));
            Assert.That(b.SeeTarget, Is.False);
            Assert.That(b.HasInfo, Is.False);
            Assert.That(b.LastSeenTime, Is.EqualTo(-999.0));
            Assert.That(b.Reaction, Is.EqualTo(0.0));
            Assert.That(b.TrackTime, Is.EqualTo(0.0));
            Assert.That(b.CoverPoint, Is.EqualTo(GVec3.INF));
            Assert.That(b.WanderPoint, Is.EqualTo(GVec3.INF));
            Assert.That(b.Zone.Goal, Is.EqualTo(GVec3.INF), "the zone's goal");
            Assert.That(b.Zone.Hold, Is.True, "(reset_for_round leaves _zone_hold)");
            Assert.That(b.Level, Is.SameAs(BotRules.DIFF[1]), "the level stays the match's");
            Assert.That(b.Target, Is.SameAs(arena.Player), "and so does its enemy");
        }
    }
}
