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

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The other phone's player (duelnet STEP 1: remote_fighter.gd on main b2353d6) in the greybox's counted match, where
    /// it stands at spawn B in the bot's stead (the arena's own bot put away): its states (the place drawn through the
    /// smoother, a jump past 4 m, the quick blend; the stance, the sprint, the sight, the weapon and the grace of the one
    /// held a moment ago; the take-off and the landing; the healing; a knocked state; the states dropped), its HP (only
    /// this phone's player's hits, sent on and shown as what they will take there; the reports catching up after
    /// RESYNC_S; away and decided here, a fighter's own; back, no healing what it lost), its body's facing and a shot's,
    /// its shots (the sound, the whiz past the player, no damage), a new round, and pack() of the player and of it.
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
