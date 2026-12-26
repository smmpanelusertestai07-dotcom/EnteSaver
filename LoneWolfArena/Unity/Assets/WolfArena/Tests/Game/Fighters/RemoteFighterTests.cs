// duelnet lane, tests only (EditMode): remote_fighter.gd as RemoteFighter (STEP 1) in the greybox arena of the combat
// lane's ArenaFightFixture, with the fixture's clock (FighterBase.Clock) and sound log; the engine-free state and
// smoother are Tests/Core.Rules/Net's.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The other phone's player (duelnet STEP 1: remote_fighter.gd on main b2353d6) in the greybox's counted match, where
    /// it stands at spawn B in the bot's stead (the arena's own bot put away): its states (the place drawn through the
    /// smoother, a jump past 4 m, the quick blend; the stance, the sprint, the sight, the weapon and the grace of the one
    /// held a moment ago; the take-off and the landing; the healing; a knocked state; the states dropped), its HP (only
    /// this phone's player's hits, sent on and shown as what they will take there; the reports catching up after
    /// RESYNC_S; away and decided here, a fighter's own; back, no healing what it lost), its body's facing and a shot's,
    /// its shots (the sound, the whiz past the player, no damage), a new round, and pack() of the player and of it; its body
    /// among the others' (the player stops at it, is pushed by it, holds back from where its phone has it) and its character
    /// (what the goldens' OpponentGoldenTests do not hold: the reload, the throw, its gun's muzzle, its hit places, a wall in
    /// the way of a late state, nothing allocated).
    /// </summary>
    public class RemoteFighterTests : ArenaFightFixture
    {
        const double Dt = FighterMotion.Dt;

        RemoteFighter remote;

        [SetUp]
        public void MakeTheOtherPlayer()
        {
            arena.Bot.gameObject.SetActive(false);         // (the arena's own bot: away from spawn B)
            remote = RemoteFighter.Create(arena.transform, arena.World);
            remote.ResetForRound(map.SpawnB, map.SpawnBYaw);
            Physics.SyncTransforms();
            audio.Calls.Clear();
        }

        // A state of the other phone's (RemotePack's layout) with its feet at `at` (Unity space, the arena's).
        static float[] State(Vector3 at, double yaw = 0.0, double pitch = 0.0, int stance = 0, long flags = RemotePack.ON_FLOOR,
            int weapon = Weapons.GUN, double hp = FighterRules.MAX_HP, long round = 1)
        {
            var s = new float[RemotePack.STATE_SIZE];
            RemotePack.Pack(s, GodotSpace.ToGodot(at), yaw, pitch, stance, flags, weapon, hp, round);
            return s;
        }

        static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        [Test]
        public void ItStandsInForTheBot()
        {
            Assert.That(remote, Is.InstanceOf<Bot>());
            Assert.That(remote.gameObject.name, Is.EqualTo("Bot"));
            Assert.That(remote.gameObject.layer, Is.EqualTo(Layers.Body));
            Assert.That(((IFighterView)remote).IsPlayer, Is.False);
            Assert.That(remote.WeaponCount, Is.EqualTo(3));
            Assert.That(remote.HpLeft, Is.EqualTo(200.0));
            Assert.That(remote.HpCap, Is.EqualTo(-1.0));
            Assert.That(remote.Away, Is.False);
            Assert.That(remote.Motion.Position, Is.EqualTo(GodotSpace.ToGodot(map.SpawnB)));
        }

        [Test]
        public void AStateMoreThanFourMetresAwayIsAJumpThere()
        {
            Vector3 to = map.SpawnB + new Vector3(0f, 0f, 6f);
            remote.ApplyState(State(to), 5000);
            remote.NetTick(Dt);
            Assert.That(remote.Motion.Position, Is.EqualTo(GodotSpace.ToGodot(to)));
            Assert.That(remote.Motion.Velocity, Is.EqualTo(GVec3.ZERO), "a jump: no run");
            Assert.That(remote.transform.localPosition, Is.EqualTo(to));
        }

        [Test]
        public void ACloseStateIsBlendedInQuickly()
        {
            GVec3 start = remote.Motion.Position;
            Vector3 to = map.SpawnB + new Vector3(0f, 0f, 1f);
            remote.ApplyState(State(to), 5000);
            remote.NetTick(Dt);
            GVec3 expected = start.Lerp(GodotSpace.ToGodot(to), (float)(1.0 - Math.Exp(-30.0 * Dt)));
            Assert.That(remote.Motion.Position, Is.EqualTo(expected));
            Assert.That(remote.Motion.Velocity, Is.EqualTo((expected - start) / (float)Dt));
            for (int i = 0; i < 120; i++)
                remote.NetTick(Dt);
            Assert.That(remote.Motion.Position.DistanceTo(GodotSpace.ToGodot(to)), Is.LessThan(1e-4f));
        }

        [Test]
        public void TheStatesAreDrawnTheSmoothersDelayInThePast()
        {
            Vector3 a = map.SpawnB, b = map.SpawnB + new Vector3(0f, 0f, 1f);
            remote.ApplyState(State(a), 1000);
            now += 0.05;
            remote.ApplyState(State(b), 1050);
            now += 0.075;                                   // 125 ms after the first: 25 ms past it, of 50
            remote.NetTick(1.0);                            // (a long tick: the blend lands on the smoother's place)
            GVec3 expected = GodotSpace.ToGodot(a).Lerp(GodotSpace.ToGodot(b), 0.5f);
            Assert.That(remote.Motion.Position.DistanceTo(expected), Is.LessThan(1e-4f));
        }

        [Test]
        public void TheStateSetsTheStanceTheSprintTheSightAndTheWeapon()
        {
            remote.ApplyState(State(map.SpawnB, stance: 1, flags: RemotePack.ON_FLOOR | RemotePack.SPRINT | RemotePack.ADS,
                weapon: Weapons.SIDE));
            Assert.That(remote.Motion.Stance, Is.EqualTo(Stance.Crouch));
            Assert.That(remote.Motion.Sprinting, Is.True);
            Assert.That(remote.Motion.Ads, Is.True);
            Assert.That(remote.Current, Is.EqualTo(Weapons.SIDE));
            remote.ApplyState(State(map.SpawnB, stance: 7, weapon: 9));         // clamped to the stances and the kit
            Assert.That(remote.Motion.Stance, Is.EqualTo(Stance.Prone));
            Assert.That(remote.Motion.Sprinting, Is.False);
            Assert.That(remote.Current, Is.EqualTo(Weapons.SIDE));
        }

        [Test]
        public void AWeaponHeldWithinHeldGraceMsStillCounts()
        {
            remote.ApplyState(State(map.SpawnB, weapon: Weapons.SIDE));
            now += 0.5;
            remote.ApplyState(State(map.SpawnB, weapon: Weapons.GUN));
            Assert.That(remote.Current, Is.EqualTo(Weapons.GUN));
            Assert.That(remote.HeldRecently(Weapons.SIDE), Is.True);
            Assert.That(remote.NetArms(), Has.Count.EqualTo(3), "the gun, the fists, the sidearm");
            now += 2.5;                                     // 3000 ms after the sidearm's state
            Assert.That(remote.HeldRecently(Weapons.SIDE), Is.True, "within HELD_GRACE_MS");
            now += 0.01;
            Assert.That(remote.HeldRecently(Weapons.SIDE), Is.False);
            Assert.That(remote.NetArms(), Has.Count.EqualTo(2));
            Assert.That(remote.HeldRecently(Weapons.GUN), Is.True, "in hand");
            Assert.That(remote.HeldRecently(Weapons.FISTS), Is.False, "never reported");
        }

        [Test]
        public void ATakeOffIsAJumpAndALandingSoundsWhereItLands()
        {
            int jumps = 0;
            remote.ModelJumped += () => jumps++;
            remote.ApplyState(State(map.SpawnB));
            remote.ApplyState(State(map.SpawnB + Vector3.up * 0.5f, flags: 0));       // off the floor going up
            Assert.That(jumps, Is.EqualTo(1));
            remote.ApplyState(State(map.SpawnB + Vector3.up * 0.2f, flags: 0));       // falling
            Assert.That(jumps, Is.EqualTo(1));
            Assert.That(audio.Calls, Does.Not.Contain("PlayAt land -9"));
            remote.ApplyState(State(map.SpawnB));
            Assert.That(audio.Calls, Does.Contain("PlayAt land -9"));
            remote.ApplyState(State(map.SpawnB + Vector3.down * 0.5f, flags: 0));     // a drop: no take-off
            Assert.That(jumps, Is.EqualTo(1));
        }

        [Test]
        public void HealingAndRevivingPlayTheHealOnceEachWay()
        {
            var heals = new List<bool>();
            remote.ModelHealing += on => heals.Add(on);
            remote.ApplyState(State(map.SpawnB, flags: RemotePack.ON_FLOOR | RemotePack.HEALING));
            remote.ApplyState(State(map.SpawnB, flags: RemotePack.ON_FLOOR | RemotePack.REVIVING));
            remote.ApplyState(State(map.SpawnB));
            Assert.That(heals, Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void AStateWithAPlaceOrAnAimNotFiniteOrPastFiveHundredMetresIsDropped()
        {
            float[] s = State(map.SpawnB, weapon: Weapons.SIDE);
            s[RemotePack.X] = float.NaN;
            remote.ApplyState(s);
            s = State(map.SpawnB, weapon: Weapons.SIDE);
            s[RemotePack.YAW] = float.PositiveInfinity;
            remote.ApplyState(s);
            s = State(map.SpawnB, weapon: Weapons.SIDE);
            s[RemotePack.PITCH] = float.NaN;
            remote.ApplyState(s);
            remote.ApplyState(State(new Vector3(501f, 0f, 0f), weapon: Weapons.SIDE));
            Assert.That(remote.Current, Is.EqualTo(Weapons.GUN));
            remote.NetTick(Dt);
            Assert.That(remote.Motion.Position, Is.EqualTo(GodotSpace.ToGodot(map.SpawnB)));
        }

        [Test]
        public void APlayersHitIsSentAndShowsWhatItWillTakeThere()
        {
            Player p = arena.Player;
            var sent = new List<string>();
            remote.HitSent += (target, attacker, amount, zone, from) =>
                sent.Add((target == remote) + " " + (attacker == p) + " " + N(amount) + " " + zone);
            double expected = remote.HitPoints(100.0, "body");
            double dmg = remote.TakeDamage(100.0, "body", p, p.transform.position);
            Assert.That(dmg, Is.EqualTo(expected));
            Assert.That(remote.HpLeft, Is.EqualTo(200.0 - expected));
            Assert.That(remote.HpValue, Is.EqualTo(200.0), "its phone takes the HP");
            Assert.That(sent, Is.EqualTo(new[] { "True True 100 body" }), "the damage before the armour");
            Assert.That(remote.HitReacts, Is.EqualTo(1));
            // never more than is left
            remote.ApplyState(State(map.SpawnB, hp: 10.0));
            Assert.That(remote.HpLeft, Is.EqualTo(10.0));
            Assert.That(remote.TakeDamage(100.0, "head", p, p.transform.position), Is.EqualTo(10.0));
            Assert.That(remote.HpLeft, Is.EqualTo(0.0));
            Assert.That(remote.IsAlive, Is.True, "its phone decides its death");
        }

        [Test]
        public void OnlyHitsOfFightersRunHereAreSent()
        {
            int sent = 0;
            remote.HitSent += (target, attacker, amount, zone, from) => sent++;
            Assert.That(remote.TakeDamage(50.0, "zone", null, Vector3.zero, "zone"), Is.EqualTo(0.0), "the zone: its phone's");
            Assert.That(remote.TakeDamage(50.0, "body", arena.Bot, Vector3.zero), Is.EqualTo(0.0), "not net_local");
            Assert.That(remote.TakeDamage(50.0, "body", remote, Vector3.zero), Is.EqualTo(0.0), "itself");
            Assert.That(sent, Is.EqualTo(0));
            arena.Bot.NetLocal = true;
            Assert.That(remote.TakeDamage(50.0, "body", arena.Bot, Vector3.zero), Is.GreaterThan(0.0), "net_local");
            Assert.That(sent, Is.EqualTo(1));
            remote.RoundOver = true;
            Assert.That(remote.TakeDamage(50.0, "body", arena.Player, Vector3.zero), Is.EqualTo(0.0), "the round is over");
            Assert.That(sent, Is.EqualTo(1));
        }

        [Test]
        public void TheReportsCatchUpAtOnceWhenLowerElseOnceNoHitWasSentForResyncS()
        {
            Player p = arena.Player;
            double dmg = remote.TakeDamage(100.0, "body", p, p.transform.position);
            remote.ApplyState(State(map.SpawnB, hp: 200.0));               // the hit has not reached its phone yet
            Assert.That(remote.HpLeft, Is.EqualTo(200.0 - dmg));
            now += 0.5;
            remote.ApplyState(State(map.SpawnB, hp: 200.0 - dmg));         // it has
            Assert.That(remote.HpValue, Is.EqualTo(200.0 - dmg));
            Assert.That(remote.HpLeft, Is.EqualTo(200.0 - dmg));
            remote.ApplyState(State(map.SpawnB, hp: 100.0));               // the zone, a fall: lower, at once
            Assert.That(remote.HpLeft, Is.EqualTo(100.0));
            remote.ApplyState(State(map.SpawnB, hp: 150.0));               // a heal adds to what is left
            Assert.That(remote.HpLeft, Is.EqualTo(150.0));
            double dmg2 = remote.TakeDamage(100.0, "body", p, p.transform.position);
            now += 0.8;
            remote.ApplyState(State(map.SpawnB, hp: 150.0));
            Assert.That(remote.HpLeft, Is.EqualTo(150.0 - dmg2), "within RESYNC_S");
            now += 0.01;
            remote.ApplyState(State(map.SpawnB, hp: 150.0));
            Assert.That(remote.HpLeft, Is.EqualTo(150.0), "the hit never landed there");
        }

        [Test]
        public void AKnockedStateLeavesTheHp()
        {
            remote.ApplyState(State(map.SpawnB, flags: RemotePack.ON_FLOOR | RemotePack.KNOCKED, hp: 50.0));
            Assert.That(remote.HpValue, Is.EqualTo(200.0));
            Assert.That(remote.HpLeft, Is.EqualTo(200.0));
        }

        [Test]
        public void AwayAndDecidedHereItTakesHitsAsItsOwnAndBackItsReportsMayNotHealThat()
        {
            Player p = arena.Player;
            remote.SetAway(true, true);
            Assert.That(remote.Away && remote.DecidedHere, Is.True);
            int sent = 0;
            remote.HitSent += (target, attacker, amount, zone, from) => sent++;
            double dmg = remote.TakeDamage(100.0, "body", p, p.transform.position);
            Assert.That(dmg, Is.EqualTo(remote.HitPoints(100.0, "body")));
            Assert.That(remote.HpValue, Is.EqualTo(200.0 - dmg));
            Assert.That(remote.HpLeft, Is.EqualTo(200.0 - dmg));
            Assert.That(sent, Is.EqualTo(0), "decided here: nothing to send");
            remote.SetAway(false, false);
            Assert.That(remote.Away || remote.DecidedHere, Is.False);
            Assert.That(remote.HpCap, Is.EqualTo(200.0 - dmg));
            remote.ApplyState(State(map.SpawnB, hp: 200.0));               // its phone has not taken the word yet
            Assert.That(remote.HpValue, Is.EqualTo(200.0 - dmg));
            Assert.That(remote.HpCap, Is.EqualTo(200.0 - dmg));
            remote.ApplyState(State(map.SpawnB, hp: 200.0 - dmg + 0.5));   // it has
            Assert.That(remote.HpCap, Is.EqualTo(-1.0));
            Assert.That(remote.HpValue, Is.EqualTo(200.0 - dmg + 0.5));
        }

        /// <summary>A match between two phones has no teams: at 0 HP it is out at once, so its tick has nobody knocked to
        /// bleed while its phone is away (RemoteFighter.cs's head).</summary>
        [Test]
        public void AwayAndDecidedHereItIsOutAtZeroNeverKnocked()
        {
            Player p = arena.Player;
            Assert.That(remote.Team, Is.EqualTo(-1));
            int knocks = 0;
            remote.KnockedDown += (victim, by, head) => knocks++;
            remote.SetAway(true, true);
            for (int i = 0; i < 20 && remote.IsAlive; i++)
            {
                remote.TakeDamage(60.0, "body", p, p.transform.position);
                remote.NetTick(Dt);
                Assert.That(remote.Knocked, Is.False, "hit " + i);
            }
            Assert.That(remote.IsAlive, Is.False);
            Assert.That(remote.HpValue, Is.EqualTo(0.0));
            Assert.That(knocks, Is.EqualTo(0));
        }

        [Test]
        public void AwayItStandsStillWhereItWas()
        {
            remote.ApplyState(State(map.SpawnB + new Vector3(0f, 0f, 6f)), 1000);
            remote.NetTick(Dt);
            GVec3 at = remote.Motion.Position;
            remote.SetAway(true, false);
            Assert.That(remote.DecidedHere, Is.False);
            remote.ApplyState(State(map.SpawnB), 1050);
            now += 0.5;
            remote.NetTick(Dt);
            Assert.That(remote.Motion.Position, Is.EqualTo(at));
            Assert.That(remote.Motion.Velocity, Is.EqualTo(GVec3.ZERO));
            Assert.That(remote.Locomotion, Is.EqualTo(Vector2.zero));
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        // Two standing bodies' sides just touching (m between their middles).
        static readonly float Reach = (float)(2.0 * FighterMotion.StanceRadius(Stance.Stand));

        // One tick of both: the player's, then the other phone's fighter's (their order in play mode), the clock on.
        void TickBoth(Player p)
        {
            p.Tick();
            remote.NetTick(Dt);
            now += Dt;
        }

        // The other phone's fighter standing at `at` (Unity space), as its states have it, the player at rest at spawn A.
        Player PlayerAtSpawnAAndItAt(Vector3 at)
        {
            Player p = arena.Player;
            remote.TripMs = 10.0;
            for (int t = 0; t < 12; t++)
            {
                if (t % 3 == 0)
                    remote.ApplyState(State(at), 5000 + t / 3 * 50);
                TickBoth(p);
            }
            Assert.That(remote.transform.localPosition, Is.EqualTo(at));
            return p;
        }

        [Test]
        public void ThePlayerWalkingIntoItStopsAtItsSide()
        {
            Vector3 at = map.SpawnA + Vector3.right * 2f;       // 2 m ahead of spawn A, in the alcove's mouth
            Player p = PlayerAtSpawnAAndItAt(at);
            p.MoveDir = new Vector2(0f, 1f);                    // forward: +X, at it
            for (int t = 0; t < 90; t++)
            {
                TickBoth(p);
                Assert.That(Flat(p.transform.position, remote.transform.position), Is.GreaterThanOrEqualTo(Reach - 0.003f),
                    "tick " + t + ": never inside the other player");
                Assert.That(remote.transform.localPosition, Is.EqualTo(at), "tick " + t + ": it is never moved here");
            }
            Assert.That(p.transform.position.x, Is.LessThan(remote.transform.position.x), "never through it");
            Assert.That(Flat(p.transform.position, remote.transform.position), Is.LessThan(Reach + 0.05f), "walked up to its side");
        }

        [Test]
        public void WalkingIntoThePlayerItPushesItSoftlyAside()
        {
            Player p = PlayerAtSpawnAAndItAt(map.SpawnA + Vector3.right * 2f + Vector3.forward * 0.1f);
            Vector3 stood = p.transform.position;
            float most = 0f;
            Vector3 last = stood;
            for (int t = 0; t < 90; t++)
            {
                // it walks through where the player stands, at a run's 4.6 m/s
                if (t % 3 == 0)
                    remote.ApplyState(State(map.SpawnA + Vector3.right * Mathf.Max(2f - 4.6f * t / 60f, 0f) + Vector3.forward * 0.1f), 5200 + t / 3 * 50);
                TickBoth(p);
                most = Mathf.Max(most, Vector3.Distance(p.transform.position, last));
                last = p.transform.position;
            }
            Assert.That(Flat(p.transform.position, stood), Is.GreaterThan(0.3f), "pushed off where it walked in");
            Assert.That(most, Is.LessThanOrEqualTo((float)FighterBodies.SOFT_PUSH + 0.001f), "a light push, never a jerk");
            Assert.That(Flat(p.transform.position, remote.transform.position), Is.GreaterThanOrEqualTo(Reach - 0.05f), "out of it");
        }

        [Test]
        public void ThePlayerStopsWhereItsPhoneHasItNowNotOnlyWhereItIsDrawn()
        {
            // it runs at the player, a trip of 200 ms late: drawn further off than its phone has it
            Player p = PlayerAtSpawnAAndItAt(map.SpawnA + Vector3.right * 6f);
            remote.TripMs = 200.0;
            p.MoveDir = new Vector2(0f, 1f);
            float nearest = float.PositiveInfinity;
            for (int t = 0; t < 40; t++)
            {
                if (t % 3 == 0)
                    remote.ApplyState(State(map.SpawnA + Vector3.right * (6f - 4.6f * t / 60f)), 5200 + t / 3 * 50);
                TickBoth(p);
                Assert.That(remote.AheadMotion(out NetAhead ahead), Is.True);
                if (t > 6)
                {
                    Assert.That(ahead.Vel.Length(), Is.EqualTo(4.6f).Within(0.02f), "carried on at its run");
                    Assert.That(ahead.Age, Is.GreaterThanOrEqualTo((200.0 + NetSmoother.AHEAD_MARGIN_MS) / 1000.0 - 1e-9), "its trip and the margin on");
                }
                nearest = Mathf.Min(nearest, Flat(p.transform.position, remote.transform.position));
            }
            Assert.That(nearest, Is.GreaterThan(Reach + 0.3f), "held short of the drawn body: its phone has it nearer by then");
            remote.SetAway(true, true);
            Assert.That(remote.AheadMotion(out _), Is.False, "away: it is where it stands");
        }

        [Test]
        public void OutOfTheSceneAndBackItIsTheOtherPhonesAgain()
        {
            Vector3 at = map.SpawnA + Vector3.right * 2f;
            remote.gameObject.SetActive(false);
            EditModeCalls("OnDisable");
            Player p = arena.Player;
            p.MoveDir = new Vector2(0f, 1f);
            for (int t = 0; t < 60; t++)
                p.Tick();
            Assert.That(p.transform.position.x, Is.GreaterThan(at.x), "nothing there: the player walks on");
            p.MoveDir = Vector2.zero;
            p.ResetForRound(map.SpawnA, p.AimYaw);
            remote.gameObject.SetActive(true);
            EditModeCalls("OnEnable");
            ThePlayerWalkingIntoItStopsAtItsSide();
        }

        // (edit mode calls neither OnEnable nor OnDisable: as the engine does in play)
        void EditModeCalls(string message) =>
            typeof(RemoteFighter).GetMethod(message, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(remote, null);

        [Test]
        public void LyingOnASlopeItLeansWithItAsItsPhoneHasIt()
        {
            // a ramp up along +X at spawn B, its top 30 cm over B's floor there
            const float Rise = 0.3f;                            // radians
            Vector3 on = map.SpawnB + Vector3.up * 0.3f;
            var ramp = new GameObject("ramp", typeof(BoxCollider)) { layer = Layers.World };
            ramp.transform.SetParent(arena.transform, false);
            ramp.transform.localRotation = Quaternion.Euler(0f, 0f, Rise * Mathf.Rad2Deg);
            ramp.transform.localPosition = on - ramp.transform.up * 0.5f;
            ramp.transform.localScale = new Vector3(6f, 1f, 4f);
            Physics.SyncTransforms();
            for (int t = 0; t < 120; t++)
            {
                if (t % 3 == 0)
                    remote.ApplyState(State(on, -Math.PI * 0.5, stance: 2), 5000 + t / 3 * 50);       // facing +X: up the ramp
                remote.NetTick(Dt);
                now += Dt;
            }
            GVec3 tilt = remote.Motion.ProneTilt;
            Assert.That(tilt.x, Is.EqualTo(Rise).Within(0.002), "nose up the slope");
            Assert.That(tilt.z, Is.EqualTo(0.0).Within(0.002));
            Assert.That(GMath.Wrapf(FighterBodies.DrawnYaw(remote.Motion) - remote.Motion.ProneYaw, -Math.PI, Math.PI), Is.EqualTo(0.0).Within(1e-9),
                "its pads lie the way it is drawn");
            for (int t = 0; t < 120; t++)
            {
                if (t % 3 == 0)
                    remote.ApplyState(State(on + Vector3.up, -Math.PI * 0.5, stance: 2, flags: 0), 7000 + t / 3 * 50);   // off the floor
                remote.NetTick(Dt);
                now += Dt;
            }
            Assert.That(remote.Motion.ProneTilt.Length(), Is.LessThan(0.002f), "level in the air");
        }

        // ------------------------------------------------------------------ its character

        CharacterModel Hero
        {
            get
            {
                Assert.That(remote.Model, Is.Not.Null, "drawn as the character model");
                return remote.Model;
            }
        }

        // A frame as play mode has it: its tick, then its drawn body's (the lean, the clips, the pose, the hands, the hit places).
        void Frame()
        {
            remote.NetTick(Dt);
            remote.DrawBody((float)Dt);
            CharacterModel m = remote.Model;
            m.Animate((float)Dt);
            m.EvaluateGraph();
            m.UpdateSkeleton();
            now += Dt;
        }

        [Test]
        public void ItReloadsAndThrowsAsItsPlayerDoes()
        {
            T tree = Hero.Locomotion.Tree;
            Player p = arena.Player;                            // in the stead of the player on the other phone
            p.HoldFire = false;
            var s = new float[RemotePack.STATE_SIZE];
            long sent = 1000;
            void Send(int frames)
            {
                for (int f = 0; f < frames; f++)
                {
                    p.Tick();
                    if (f % 3 == 0)
                    {
                        RemoteFighter.Pack(p, s);
                        remote.ApplyState(s, sent);
                        sent += 50;
                    }
                    Frame();
                }
            }
            Send(30);
            Assert.That(tree.ShotActive(T.ShotReload), Is.False);
            Assert.That(tree.ShotActive(T.ShotThrow), Is.False);
            p.Gun().Ammo = 3;
            Assert.That(p.StartReload(), Is.True);
            Send(4);
            Assert.That(tree.ShotActive(T.ShotReload), Is.True, "it reloads as its player does");
            int left = (int)Math.Ceiling(p.Gun().ReloadTakes / Dt) - 4;
            Send(left - 12);
            Assert.That(p.Gun().Reloading, Is.True);
            Assert.That(tree.ShotActive(T.ShotReload), Is.True, "for as long as its gun takes");
            Send(30);
            Assert.That(p.Gun().Reloading, Is.False);
            Assert.That(tree.ShotActive(T.ShotReload), Is.False, "once: over with its player's");
            Assert.That(p.ThrowGrenade(), Is.True);
            Send(4);
            Assert.That(tree.ShotActive(T.ShotThrow), Is.True, "the toss, before the grenade leaves its hand");
            Assert.That(p.Throwing, Is.True);
            Send(120);
            Assert.That(tree.ShotActive(T.ShotThrow), Is.False, "once");
            remote.ShowToss();
            Send(1);
            Assert.That(tree.ShotActive(T.ShotThrow), Is.True, "a wall's toss (the session's word: no state tells of it)");
        }

        [Test]
        public void ItsReloadPlaysAgainForAnotherWeaponAndNotForAStateLost()
        {
            CharacterModel m = Hero;
            T tree = m.Locomotion.Tree;
            void Told(long flags, int weapon, long sent)
            {
                remote.ApplyState(State(map.SpawnB, flags: RemotePack.ON_FLOOR | flags, weapon: weapon), sent);
                Frame();
            }
            Told(RemoteFighter.RELOADING, Weapons.GUN, 1000);
            double gun = tree.ShotScale[T.ShotReload];
            Told(RemoteFighter.RELOADING, Weapons.SIDE, 1050);
            Assert.That(tree.ShotScale[T.ShotReload], Is.Not.EqualTo(gun), "the sidearm's own reload, as long as it takes");
            Assert.That(tree.ShotActive(T.ShotReload), Is.True);
            // (a Godot phone's reader: the facing alone out of these flags)
            long both = RemotePack.FacingBits(-2.0) | RemoteFighter.RELOADING | RemoteFighter.THROWING | RemoteFighter.ROUNDS_LEFT;
            Assert.That(RemotePack.FacingFrom(both), Is.EqualTo(RemotePack.FacingFrom(RemotePack.FacingBits(-2.0))));
            Assert.That((long)(float)(both | 0x7f), Is.EqualTo(both | 0x7f), "whole in the state's single precision");
        }

        [Test]
        public void AHealTheRoundsEndCutShortIsOver()
        {
            CharacterModel m = Hero;
            remote.ApplyState(State(map.SpawnB, flags: RemotePack.ON_FLOOR | RemotePack.HEALING, hp: 120.0), 1000);
            Assert.That(m.Locomotion.Healing, Is.True, "it heals: the kit in its hand");
            Assert.That(m.KitShown, Is.True);
            remote.ResetForRound(map.SpawnB, map.SpawnBYaw);
            Assert.That(m.Locomotion.Healing, Is.False, "the next round begins with its gun in both hands");
            Assert.That(m.KitShown, Is.False);
        }

        [Test]
        public void ItsShotStartsAtItsGunAlongItsAim()
        {
            // it runs across, its body turned 1.2 rad off its aim, which is on the player at spawn A (Unity's -X)
            double yaw = Math.PI * 0.5;
            long flags = RemotePack.ON_FLOOR | RemotePack.FacingBits(1.2);
            for (int t = 0; t < 60; t++)
            {
                if (t % 3 == 0)
                    remote.ApplyState(State(map.SpawnB + Vector3.forward * (4.6f * t / 60f), yaw, flags: flags), 1000 + t / 3 * 50);
                Frame();
            }
            Assert.That(remote.ZonesOnBones, Is.True);
            Assert.That(remote.BodyTurn, Is.EqualTo(1.2).Within(0.05));
            Vector3 aim = remote.AimForward();
            Assert.That(aim.x, Is.LessThan(-0.99f));
            double kick = Hero.Locomotion.Kick;
            remote.RemoteShot(GodotSpace.ToGodot(remote.EyePosition()), GodotSpace.ToGodot(aim));
            Assert.That(Hero.Locomotion.Kick, Is.GreaterThan(kick), "its gun kicks");
            Vector3 off = remote.MuzzlePosition() - remote.EyePosition();
            float along = Vector3.Dot(off, aim);
            TestContext.WriteLine("the muzzle " + along + " m ahead of its eyes, " + (off - along * aim).magnitude + " m beside the line of its aim");
            Assert.That(along, Is.InRange(0.4f, 1.2f), "ahead of it, where its gun points: at the player");
            Assert.That((off - along * aim).magnitude, Is.LessThan(0.45f));
            Assert.That(Hero.GunUp(), Is.True, "its gun up");
        }

        [Test]
        public void ItsPunchIsAJab()
        {
            remote.ApplyState(State(map.SpawnB, weapon: Weapons.FISTS), 1000);
            Frame();
            bool left = Hero.Locomotion.PunchLeft;
            remote.RemoteShot(GodotSpace.ToGodot(remote.EyePosition()), GodotSpace.ToGodot(remote.AimForward()));
            Assert.That(Hero.Locomotion.PunchLeft, Is.Not.EqualTo(left), "as the bot's: one hand, then the other");
            Frame();
            Assert.That(Hero.Locomotion.Tree.ShotActive(left ? T.ShotPunchR : T.ShotPunchL), Is.True);
        }

        [Test]
        public void ItsHitPlacesAreWhereItIsSeen()
        {
            // its head's hit place over its feet as it stands, crouches and lies (it stood whatever its player did)
            float Head(int stance)
            {
                long sent = (long)(now * 1000.0);
                for (int t = 0; t < 90; t++)
                {
                    if (t % 3 == 0)
                        remote.ApplyState(State(map.SpawnB, map.SpawnBYaw, stance: stance), sent + t / 3 * 50);
                    Frame();
                }
                Vector3 head = remote.ZoneAt(0).transform.position;
                Assert.That(Vector3.Distance(head, Hero.Bone("head").position), Is.LessThan(0.15f), "on its head");
                return head.y - remote.transform.position.y;
            }
            float stands = Head(0), crouches = Head(1), lies = Head(2);
            TestContext.WriteLine("the head's hit place: standing " + stands + " m, crouched " + crouches + " m, lying " + lies + " m");
            Assert.That(stands, Is.InRange(1.4f, 1.8f));
            Assert.That(crouches, Is.LessThan(stands - 0.3f), "down behind the cover it crouches behind");
            Assert.That(lies, Is.LessThan(0.6f), "flat on the floor");
        }

        /// <summary>Its states stop as it runs up to a wall: carried on it stops at it (the Godot game draws it through).</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void ALateStateNeverTakesItThroughAWall(bool shield)
        {
            var from = new Vector3(0f, 1f, 2f);
            if (shield)
                ShieldWall.Place(arena.transform, arena.World, new Vector3(0f, 0f, 9f), Vector3.back);
            Physics.SyncTransforms();
            Assert.That(Physics.Raycast(from, Vector3.forward, out RaycastHit hit, 30f, 1 << Layers.World | 1 << Layers.Shield), Is.True);
            Assert.That(hit.collider.gameObject.layer, Is.EqualTo(shield ? Layers.Shield : Layers.World));
            float side = hit.point.z - (float)FighterMotion.StanceRadius(Stance.Stand);        // where it stands with its side at the wall
            const int Last = 20;                                    // its last state: 5 cm short of it, at 7 m/s
            float z = 0f;
            for (int t = 0; t < 3 * Last + 40; t++)
            {
                if (t % 3 == 0 && t / 3 <= Last)
                    remote.ApplyState(State(new Vector3(0f, 0f, side - 0.05f - (Last - t / 3) * 0.35f)), 1000 + t / 3 * 50);
                remote.NetTick(Dt);
                now += Dt;
                z = remote.transform.localPosition.z;
                Assert.That(z, Is.LessThanOrEqualTo(side + 0.002f), "tick " + t + ": in the wall");
            }
            Assert.That(z, Is.GreaterThan(side - 0.051f), "up to the wall");
        }

        [Test]
        public void UpARampItIsCarriedOnAsTheSmootherHasIt()
        {
            // 17 degrees up along +X from here; it runs up at 4.6 m/s and its states stop: nothing in its way
            const float Rise = 0.3f;
            var foot = new GVec3(-2f, 0f, 3f);
            float c = Mathf.Cos(Rise), s = Mathf.Sin(Rise), r = (float)FighterMotion.StanceRadius(Stance.Stand);
            var up = new GVec3(-s, c, 0f);
            arena.World.AddBox(foot + new GVec3(c, s, 0f) * 5f - up * 0.5f, new GVec3(5f, 0.5f, 2f), new GVec3(c, s, 0f), up, new GVec3(0f, 0f, 1f),
                MotionWorld.LayerWorld);
            GVec3 On(float way) => foot + new GVec3(c * way, s * way + r * (1f / c - 1f), 0f);        // its feet, `way` m up
            remote.ResetForRound(GodotSpace.ToUnity(On(1f)), 0.0);
            var twin = new NetSmoother();
            GVec3 at = On(1f);
            const int Last = 16;
            for (int t = 0; t < 3 * Last + 40; t++)
            {
                if (t % 3 == 0 && t / 3 <= Last)
                {
                    float[] state = State(GodotSpace.ToUnity(On(1f + 0.23f * (t / 3))));
                    remote.ApplyState(state, 1000 + t / 3 * 50);
                    twin.Push(new GVec3(state[0], state[1], state[2]), 0.0, 0.0, 1000 + t / 3 * 50, (long)(now * 1000.0));
                }
                remote.NetTick(Dt);
                if (twin.Sample((long)(now * 1000.0), out NetPose pose))
                    at = at.Lerp(pose.Pos, (float)(1.0 - Math.Exp(-30.0 * Dt)));
                now += Dt;
                Assert.That(remote.Motion.Position.DistanceTo(at), Is.LessThan(1e-5f), "tick " + t);
            }
            Assert.That(at.x, Is.GreaterThan(On(1f + 0.23f * Last).x + 0.5f), "on past its last state, up the ramp");
        }

        [Test]
        public void ItsStatesAndFramesAllocateNothing()
        {
            Services.Reset();                                       // (the fixture's audio keeps a list of its sounds)
            Assert.That(Hero, Is.Not.Null);
            var s = new float[RemotePack.STATE_SIZE];
            long sent = 1000;
            // 6 s: it stands, runs, sprints, aims, crouches, lies crawling, reloads, heals; every tenth 0.4 s of its states late
            void Play()
            {
                for (int t = 0; t < 360; t++)
                {
                    if (t % 3 == 0)
                    {
                        int k = t / 60;
                        long flags = RemotePack.ON_FLOOR | RemotePack.FacingBits(k * 0.4) | (k == 2 ? RemotePack.SPRINT : k == 3 ? RemotePack.ADS : 0)
                            | (k == 1 ? RemoteFighter.RELOADING : 0) | (k == 0 && t > 30 ? RemotePack.HEALING : 0);
                        RemotePack.Pack(s, GodotSpace.ToGodot(map.SpawnB) + new GVec3(0f, 0f, 1.5f * Mathf.Sin(t * 0.05f)), 0.3 * k, 0.1 * k, k == 4 ? 1 : k == 5 ? 2 : 0,
                            flags, Weapons.GUN, FighterRules.MAX_HP, 1);
                        if (t % 60 < 36)
                            remote.ApplyState(s, sent);
                        sent += 50;
                    }
                    Frame();
                }
            }
            Play();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Play();
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L), "bytes allocated by 6 s of its states and frames");
        }

        [Test]
        public void ItsBodyFacesWhereItsPhoneDrawsItAndTheAimForAMomentAfterAShot()
        {
            double turn = RemotePack.FacingFrom(RemotePack.FacingBits(1.0));
            remote.ApplyState(State(map.SpawnB, flags: RemotePack.ON_FLOOR | RemotePack.FacingBits(1.0)));
            for (int i = 0; i < 60; i++)
                remote.NetTick(Dt);
            Assert.That(remote.BodyTurn, Is.EqualTo(turn).Within(1e-9));
            Assert.That(((IFighterView)remote).DrawnYawGodot, Is.EqualTo((float)(remote.AimYaw + remote.BodyTurn)));
            Assert.That(remote.DrawnYaw(), Is.EqualTo(remote.AimYaw + remote.BodyTurn));
            Vector3 eye = remote.EyePosition();
            remote.RemoteShot(GodotSpace.ToGodot(eye), GodotSpace.ToGodot(remote.AimForward()));
            Assert.That(remote.BodyTurn, Is.EqualTo(0.0), "its phone turned it to the crosshair for the shot");
            remote.NetTick(Dt);
            Assert.That(remote.BodyTurn, Is.EqualTo(0.0), "within SHOT_FACE_S");
            now += RemotePack.SHOT_FACE_S + 0.01;
            remote.NetTick(Dt);
            Assert.That(remote.BodyTurn, Is.GreaterThan(0.0));
        }

        [Test]
        public void ItsShotSoundsAndWhizzesPastThePlayerWithoutDamage()
        {
            Player p = arena.Player;
            int shots = 0;
            remote.Gunshot += f => shots++;
            Vector3 eye = remote.EyePosition();
            Vector3 over = p.HeadPosition() + Vector3.up * 0.8f;           // over the head: a whiz, no hit
            Vector3 dir = (over - eye).normalized;
            remote.RemoteShot(GodotSpace.ToGodot(eye), GodotSpace.ToGodot(dir) * 3f);
            Assert.That(shots, Is.EqualTo(1));
            Assert.That(audio.Calls, Does.Contain("PlayAt " + remote.Weapon().Def.Sound + " 2"));
            Assert.That(audio.Calls, Does.Contain("PlayAt bullet_whiz -6"));
            Assert.That(p.HpValue, Is.EqualTo(200.0), "no damage here");
            Assert.That(remote.Weapon().Ammo, Is.EqualTo(remote.Weapon().Def.Mag), "its phone counts its ammo");
            remote.RemoteShot(GodotSpace.ToGodot(eye), GVec3.ZERO);        // no direction: nothing
            Assert.That(shots, Is.EqualTo(1));
        }

        [Test]
        public void ItsPunchShowsOnlyTheSwing()
        {
            remote.ApplyState(State(map.SpawnB, weapon: Weapons.FISTS));
            int shots = 0, swings = 0;
            remote.Gunshot += f => shots++;
            remote.ModelFired += () => swings++;
            audio.Calls.Clear();
            remote.RemoteShot(GodotSpace.ToGodot(remote.EyePosition()), GodotSpace.ToGodot(remote.AimForward()));
            Assert.That(swings, Is.EqualTo(1));
            Assert.That(shots, Is.EqualTo(0));
            Assert.That(audio.Calls, Is.Empty);
        }

        [Test]
        public void DownItTakesNoStateNoHitAndShowsNoShot()
        {
            remote.Die(null);
            remote.ApplyState(State(map.SpawnB + new Vector3(0f, 0f, 6f), weapon: Weapons.SIDE));
            remote.NetTick(Dt);
            Assert.That(remote.Current, Is.EqualTo(Weapons.GUN));
            Assert.That(remote.Motion.Position, Is.EqualTo(GodotSpace.ToGodot(map.SpawnB)));
            Assert.That(remote.TakeDamage(50.0, "body", arena.Player, Vector3.zero), Is.EqualTo(0.0));
            int shots = 0;
            remote.Gunshot += f => shots++;
            remote.RemoteShot(GodotSpace.ToGodot(remote.EyePosition()), GodotSpace.ToGodot(remote.AimForward()));
            Assert.That(shots, Is.EqualTo(0));
        }

        /// <summary>Eliminated in a jump it comes down (the Godot game leaves it hanging there until the next round).</summary>
        [Test]
        public void EliminatedInTheAirItFallsToTheFloor()
        {
            Vector3 at = map.SpawnA + Vector3.right * 2f + Vector3.up * 1.2f;      // 2 m ahead of the player's spawn
            for (int t = 0; t < 30; t++)
            {
                if (t % 3 == 0)
                    remote.ApplyState(State(at, flags: 0), 5000 + t / 3 * 50);
                Frame();
            }
            Assert.That(remote.transform.localPosition, Is.EqualTo(at));
            remote.Die(arena.Player);
            float y = at.y;
            for (int t = 0; t < 90; t++)
            {
                Frame();
                Vector3 here = remote.transform.localPosition;
                Assert.That(here.y, Is.LessThanOrEqualTo(y + 1e-4f), "tick " + t + ": down");
                Assert.That(Flat(here, at), Is.LessThan(1e-3f), "tick " + t + ": straight down");
                if (t == 12)
                    Assert.That(here.y, Is.InRange(0.3f, 1.0f), "tick " + t + ": as fast as anything falls");
                y = here.y;
            }
            Assert.That(y, Is.EqualTo(map.SpawnA.y).Within(0.01f), "on the floor");
            Assert.That(remote.Motion.Position, Is.EqualTo(GodotSpace.ToGodot(remote.transform.localPosition)));

            // the next round it is where its states say again, and nothing of it is left where it fell
            remote.ResetForRound(map.SpawnB, map.SpawnBYaw);
            Player p = arena.Player;
            p.ResetForRound(map.SpawnA, p.AimYaw);
            p.MoveDir = new Vector2(0f, 1f);                        // forward: over that place
            for (int t = 0; t < 60; t++)
                TickBoth(p);
            Assert.That(p.transform.position.x, Is.GreaterThan(at.x + 0.5f), "the player walks on over it");
            Assert.That(remote.transform.localPosition, Is.EqualTo(map.SpawnB));
        }

        /// <summary>Eliminated on its feet it lies where it was drawn, to the last bit (as the Godot game's).</summary>
        [Test]
        public void EliminatedOnTheFloorItIsNotMoved()
        {
            foreach (float off in new[] { -0.004f, 0f, 0.004f })            // (its states' places are to the centimetre)
            {
                Vector3 at = map.SpawnA + new Vector3(2f, off, 0f);         // (the arena's own bot has a body at spawn B)
                remote.ResetForRound(at, 0.0);
                Frame();
                remote.Die(arena.Player);
                for (int t = 0; t < 30; t++)
                    Frame();
                Assert.That(remote.transform.localPosition, Is.EqualTo(at));
                Assert.That(remote.Motion.Position, Is.EqualTo(GodotSpace.ToGodot(at)));
            }
        }

        [Test]
        public void ANewRoundStartsItsNetStateAnew()
        {
            Player p = arena.Player;
            remote.ApplyState(State(map.SpawnB + new Vector3(0f, 0f, 1f), weapon: Weapons.SIDE,
                flags: RemotePack.ON_FLOOR | RemotePack.FacingBits(1.0)));
            for (int i = 0; i < 10; i++)
                remote.NetTick(Dt);
            remote.TakeDamage(100.0, "body", p, p.transform.position);
            remote.SetAway(true, true);
            remote.TakeDamage(100.0, "body", p, p.transform.position);
            remote.SetAway(false, false);
            remote.ResetForRound(map.SpawnB, map.SpawnBYaw);
            Assert.That(remote.HpValue, Is.EqualTo(200.0));
            Assert.That(remote.HpLeft, Is.EqualTo(200.0));
            Assert.That(remote.HpCap, Is.EqualTo(-1.0));
            Assert.That(remote.BodyTurn, Is.EqualTo(0.0));
            Assert.That(remote.Current, Is.EqualTo(Weapons.GUN));
            Assert.That(remote.HeldRecently(Weapons.SIDE), Is.False, "the held times went with the round");
            remote.NetTick(Dt);
            Assert.That(remote.Motion.Position, Is.EqualTo(GodotSpace.ToGodot(map.SpawnB)), "no state of the last round drawn");
        }

        [Test]
        public void PackCarriesThePlayersFacingAndNotTheBots()
        {
            var s = new float[RemotePack.STATE_SIZE];
            Player p = arena.Player;
            RemoteFighter.Pack(p, s, 3);
            long flags = RemotePack.Int(s[RemotePack.FLAGS]);
            Assert.That(flags & RemotePack.FACING_SENT, Is.EqualTo((long)RemotePack.FACING_SENT));
            Assert.That(RemotePack.FacingFrom(flags), Is.EqualTo(RemotePack.FacingFrom(RemotePack.FacingBits(p.BodyTurn))));
            Assert.That(new GVec3(s[RemotePack.X], s[RemotePack.Y], s[RemotePack.Z]), Is.EqualTo(p.Motion.Position));
            Assert.That(s[RemotePack.YAW], Is.EqualTo((float)p.AimYaw));
            Assert.That(s[RemotePack.HP], Is.EqualTo(200f));
            Assert.That(s[RemotePack.ROUND], Is.EqualTo(3f));
            RemoteFighter.Pack(remote, s);
            flags = RemotePack.Int(s[RemotePack.FLAGS]);
            Assert.That(flags & RemotePack.FACING_SENT, Is.EqualTo(0L), "a bot's body faces its aim");
            Assert.That(new GVec3(s[RemotePack.X], s[RemotePack.Y], s[RemotePack.Z]), Is.EqualTo(remote.Motion.Position));
            Assert.That(s[RemotePack.ROUND], Is.EqualTo(1f));
            Assert.Throws<ArgumentNullException>(() => RemoteFighter.Pack(null, s));
        }
    }
}
