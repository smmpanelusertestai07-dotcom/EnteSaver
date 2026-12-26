using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The fight (unity/combat STEP 1: fighter.gd's combat half and player.gd's trigger on main 041233d) in the greybox's
    /// counted match: every fighter's kit, HP and items at a round's start; the hit zones (triggers on Layers.Hitbox where
    /// the stand-in skeleton has them, for each stance); perform_shot's bullets from the player to the bot 10 m away (a
    /// headshot through the helmet 76, the chest and a leg through the vest 24: the hand-worked numbers of
    /// Core.Rules' WeaponsTests), the reports (hit_landed), the stats and round_taken, the clamp to the HP left, the death
    /// (died, the zones off, a dead fighter takes nothing) and the next round; the dummy's endless HP; the trigger (the
    /// first shot at once without the aim assist, the prep holding it, the recoil, the empty magazine's click and
    /// reload), the sniper's held scope, the weapon buttons, the reload and the medkit. The shots that must land go along
    /// a focus with no spread (FocusDir, FocusSpread 0: the drag headshot's way of placing a bullet).
    /// </summary>
    public class FighterCombatTests
    {
        GameObject parent;
        Camera camera;
        GreyboxMap map;
        Arena arena;
        RecordingAudio audio;
        Func<double> keepClock;
        float scale3D;
        double now;

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();          // no GameState: a new install's settings
            scale3D = GraphicsLevels.Scale3D;
            audio = new RecordingAudio();
            Services.Register<IAudio>(audio);
            keepClock = FighterBase.Clock;
            now = 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject("FighterCombatTests");
            camera = new GameObject("FighterCombatTests camera", typeof(Camera)).GetComponent<Camera>();
            map = new GreyboxMap();
            // a counted match: the bot's HP drops (the dummy's endless HP is the practice's)
            arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera, null, false);
            arena.OnWeaponPicked(Weapons.DEFAULT_PICK);     // round 1's pick landed (the prep's pick: ArenaPickTests)
            audio.Calls.Clear();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            FighterBase.Clock = keepClock;
            GraphicsLevels.Scale3D = scale3D;         // (apply_graphics set the level's)
            Services.Reset();
        }

        // The bot `metres` ahead of the player at spawn A (who faces +X), facing the player.
        Bot BotAhead(float metres)
        {
            Bot b = arena.Bot;
            b.Place(map.SpawnA + Vector3.right * metres);
            b.AimYaw = Math.PI * 0.5;                    // Godot yaw +PI/2 faces -X, toward spawn A
            Physics.SyncTransforms();
            return b;
        }

        // A shot of the player's gun from the eyes at `target` (Unity space), along a focus with no spread.
        bool ShootAt(Vector3 target)
        {
            Player p = arena.Player;
            p.Weapon().Cooldown = 0.0;
            Vector3 from = p.EyePosition();
            Vector3 dir = (target - from).normalized;
            p.FocusDir = GodotSpace.ToGodot(dir);
            p.FocusPellets = 1;
            p.FocusSpread = 0.0;
            return p.PerformShot(from, dir);
        }

        [Test]
        public void AShotShowsItsFlash_ButNotThroughAScope()
        {
            Player p = arena.Player;
            int Flashes()
            {
                int n = 0;
                foreach (Transform t in Effects.Scene(p).transform)
                    n += t.name == "MuzzleFlash" && t.gameObject.activeSelf ? 1 : 0;
                return n;
            }
            p.HoldFire = false;
            p.SetLoadout("sniper");
            p.ToggleAds();
            Assert.That(p.IsScoped(), Is.True);
            Assert.That(ShootAt(p.EyePosition() + Vector3.up * 6f), Is.True, "through the scope");      // (up: past the bot)
            Assert.That(Flashes(), Is.EqualTo(0), "no fire in the picture's middle");
            p.ToggleAds();
            Assert.That(p.IsScoped(), Is.False);
            Assert.That(ShootAt(p.EyePosition() + Vector3.up * 6f), Is.True, "from the hip");
            Assert.That(Flashes(), Is.EqualTo(1));
        }

        // The zone of `f` whose key is `key`.
        static HitZone Zone(FighterBase f, string key)
        {
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
                if (f.ZoneAt(i).Key == key)
                    return f.ZoneAt(i);
            throw new KeyNotFoundException(key);
        }

        readonly struct Hit
        {
            public readonly IFighterView Target;
            public readonly float Amount;
            public readonly bool Head, Killed;

            public Hit(IFighterView target, float amount, bool head, bool killed)
            {
                Target = target;
                Amount = amount;
                Head = head;
                Killed = killed;
            }
        }

        List<Hit> RecordHits()
        {
            var hits = new List<Hit>();
            arena.Player.HitLanded += (target, amount, head, pos, killed) => hits.Add(new Hit(target, amount, head, killed));
            return hits;
        }

        [Test]
        public void EveryFighterStartsARoundWithTheDefaultKitFullHpAndItsItems()
        {
            foreach (FighterBase f in new FighterBase[] { arena.Player, arena.Bot })
            {
                Assert.That(f.WeaponCount, Is.EqualTo(3));
                Assert.That(f.WeaponId(Weapons.GUN), Is.EqualTo(Weapons.DEFAULT_PICK), "set_loadout: the round's gun");
                Assert.That(f.WeaponId(Weapons.FISTS), Is.EqualTo("fists"));
                Assert.That(f.WeaponId(Weapons.SIDE), Is.EqualTo(Weapons.SIDEARM));
                Assert.That(f.WeaponId(3), Is.EqualTo(""), "none");
                Assert.That(f.Current, Is.EqualTo(Weapons.GUN), "the gun in hand");
                Assert.That(f.Hp, Is.EqualTo(200f));
                Assert.That(f.HpValue, Is.EqualTo(FighterRules.MAX_HP));
                Assert.That(f.Medkits, Is.EqualTo(2));
                Assert.That(f.Shields, Is.EqualTo(2));
                Assert.That(f.Grenades, Is.EqualTo(1));
            }
            Player p = arena.Player;
            Assert.That(p.WeaponId(p.Current), Is.EqualTo("ar"));
            Assert.That(p.Ammo, Is.EqualTo(30));
            Assert.That(p.Mag, Is.EqualTo(30));
            Assert.That(p.Reserve, Is.EqualTo(120));
            Assert.That(p.Infinite, Is.False);
            Assert.That(p.Reloading, Is.False);
            Assert.That(p.ReloadProgress(), Is.Zero);
            Assert.That(p.ScopeType(), Is.EqualTo("reddot"));
            Assert.That(p.Sight, Is.EqualTo("reddot"), "sight_of: a red dot without SCOPE 2X");
            Assert.That(p.Rig.AdsFov, Is.EqualTo(43.52f).Within(0.01f), "the M4A1's ads_fov (50) in the game's view");
            Assert.That(p.IsScoped(), Is.False);
            Assert.That(p.HealProgress(), Is.Zero);
            Assert.That(p.CrosshairOnTarget, Is.False);
            Assert.That(arena.Bot.EndlessHp, Is.False, "a counted match's bot");
            Assert.That(p.HoldFire, Is.True, "the prep");
        }

        sealed class StubClock : IClock
        {
            public long TicksMs { get; set; }
            public long TicksUs => TicksMs * 1000;
            public double UnixTime => 0.0;
            public long UnixMs => 0;
        }

        /// <summary>
        /// The HUD's views (HudKitContracts; unity/integrate): the player tells its kit (IKitView: weapons.size(),
        /// weapons[i].ammo and .reserve, awaiting_pick), every fighter its full health, heal, hit boxes, aim and velocity
        /// (IHudFighterView), and the player what it carried when eliminated, its line of sight, its grenade's arc and its
        /// last shot (IHudPlayerView). last_shot_time is on the app's clock the HUD reads (UiTime: the IClock's TicksMs /
        /// 1000), not on FighterBase.Clock (the hud lane's F7): the noise cue's 0.6 s count from the shot either way. No
        /// spectating yet (the eliminated's camera: unity/arena STEP 2b).
        /// </summary>
        [Test]
        public void TheFightersTellTheHudWhatHudGdReadsOfThem()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            var kit = (IKitView)p;
            Assert.That(kit.KitSize, Is.EqualTo(3), "the gun, the fists, the sidearm");
            Assert.That(kit.AwaitingPick, Is.False, "round 1's pick landed");
            Assert.That(kit.AmmoOf(Weapons.GUN), Is.EqualTo(30));
            Assert.That(kit.ReserveOf(Weapons.GUN), Is.EqualTo(120));
            Assert.That(kit.AmmoOf(Weapons.SIDE), Is.EqualTo(17));
            Assert.That(kit.ReserveOf(Weapons.SIDE), Is.EqualTo(34));
            Assert.That(kit.AmmoOf(3) + kit.ReserveOf(-1), Is.Zero, "past the kit: 0");
            foreach (FighterBase f in new FighterBase[] { p, b })
            {
                var body = (IHudFighterView)f;
                Assert.That(body.HpMax, Is.EqualTo(200f), "hp_max");
                Assert.That(body.HeadPosition, Is.EqualTo(f.HeadPosition()), "head_position()");
                Assert.That(body.ChestPosition, Is.EqualTo(f.ChestPosition()), "chest_position()");
                Assert.That(body.Healing, Is.False);
                Assert.That(body.Velocity, Is.EqualTo(Vector3.zero), "standing");
                Assert.That(body.InAir, Is.EqualTo(!(f == p ? p.Motion.OnFloor : b.Motion.OnFloor)), "his feet");
            }
            Assert.That(((IHudFighterView)b).AimYawGodot, Is.EqualTo((float)(Math.PI * 0.5)), "aim_yaw: facing the player");
            Assert.That(((IHudFighterView)p).AimYawGodot, Is.EqualTo((float)p.AimYaw));
            Assert.That(((IHudFighterView)b).Velocity, Is.EqualTo(GodotSpace.ToUnity(b.Motion.Velocity)));

            // the shot: the magazine, and last_shot_time on the app's clock
            var view = (IHudPlayerView)p;
            Assert.That(view.LastShotTime, Is.EqualTo(-99.0), "before the first shot");
            p.HoldFire = false;
            Assert.That(ShootAt(b.HeadPosition()), Is.True);
            Assert.That(kit.AmmoOf(Weapons.GUN), Is.EqualTo(29), "weapons[GUN].ammo");
            var app = new StubClock { TicksMs = 5000000 };
            Services.Register<IClock>(app);
            now += 0.25;
            Assert.That(view.LastShotTime, Is.EqualTo(5000.0 - 0.25).Within(1e-9), "0.25 s ago on the app's clock");
            app.TicksMs += 1000;
            now += 1.0;
            Assert.That(app.TicksMs / 1000.0 - view.LastShotTime, Is.EqualTo(1.25).Within(1e-9), "the cue's clock: 1.25 s since");

            // the line of sight, the grenade's arc: the player's own, in one array a length (nothing allocated a frame)
            Assert.That(view.CanSee(b.HeadPosition()), Is.EqualTo(p.CanSee(b.HeadPosition())));
            Assert.That(view.CanSee(b.HeadPosition()), Is.True, "10 m of open floor");
            Vector3[] arc = view.GrenadeArc();
            IReadOnlyList<Vector3> own = p.GrenadeArc();
            Assert.That(arc, Is.EqualTo(own), "grenade_arc()");
            Assert.That(arc.Length, Is.GreaterThan(2));
            Assert.That(view.GrenadeArc(), Is.SameAs(arc), "the same arc: the same array");
            Assert.That(view.ArcNormal, Is.EqualTo(p.ArcNormal));

            // the heal: healing and heal_left
            p.TakeDamage(29.0 / (1.0 - Weapons.VEST_REDUCTION), "body", b, b.transform.position);
            p.UseMedkit();
            Assert.That(((IHudFighterView)p).Healing, Is.True);
            for (int i = 0; i < 30; i++)
                p.Tick();
            Assert.That(((IHudFighterView)p).HealLeft, Is.EqualTo((float)p.HealLeft));
            Assert.That(p.HealLeft, Is.LessThan(FighterRules.HEAL_TIME), "counting down");

            // eliminated: kit_at_death (what it still carried), and no spectating yet
            Assert.That(view.KitAtDeath, Is.Empty, "{} while it was never eliminated");
            p.SetGrenades(0);
            p.TakeDamage(1000.0, "body", b, b.transform.position);
            Assert.That(p.Alive, Is.False);
            Assert.That(view.KitAtDeath["walls"], Is.EqualTo((long)p.Shields));
            Assert.That(view.KitAtDeath["frags"], Is.EqualTo(0L));
            Assert.That(view.KitAtDeath["medkits"], Is.EqualTo((long)p.Medkits));
            Assert.That(view.KitAtDeath.Count, Is.EqualTo(3));
            Assert.That(view.SpectatingNow(), Is.Null, "no spectating yet");
        }

        [Test]
        public void TheHitZonesAreTriggersOnTheHitboxLayerWhereTheSkeletonHasThem()
        {
            Bot b = BotAhead(10f);
            Assert.That(b.ZoneAt(0).Key, Is.EqualTo("head"));
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
            {
                HitZone z = b.ZoneAt(i);
                HitboxDef h = FighterRules.HITBOX_DEFS[i];
                var col = z.GetComponent<Collider>();
                Assert.That(z.Key, Is.EqualTo(h.Key));
                Assert.That(z.Zone, Is.EqualTo(h.Zone), h.Key);
                Assert.That(z.Owner, Is.SameAs(b), h.Key);
                Assert.That(z.gameObject.layer, Is.EqualTo(Layers.Hitbox), h.Key);
                Assert.That(col.isTrigger, Is.True, h.Key);
                Assert.That(col.enabled, Is.True, h.Key);
                Assert.That(col.GetType(), Is.EqualTo(h.Sphere ? typeof(SphereCollider) : typeof(CapsuleCollider)), h.Key);
                Assert.That(HitZone.OwnerOf(col), Is.SameAs(b), h.Key);
                StandInSkeleton.Zone(Stance.Stand, i, out GVec3 centre, out _, out float radius, out _);
                Golden.Near(z.transform.position, b.transform.TransformPoint(GodotSpace.ToUnity(centre)), 1e-4f, h.Key);
                Assert.That(col is SphereCollider s ? s.radius : ((CapsuleCollider)col).radius, Is.EqualTo(radius), h.Key);
            }
            Golden.Near(b.HeadPosition(), b.ZoneAt(0).transform.position, 0f, "head_position()");
            Assert.That(b.HeadPosition().y, Is.EqualTo(1.607f).Within(0.01f), "the head of a standing fighter");

            // a stance's own skeleton
            Player p = arena.Player;
            p.ToggleCrouch();
            p.Tick();
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
            {
                StandInSkeleton.Zone(Stance.Crouch, i, out GVec3 centre, out _, out _, out _);
                Golden.Near(p.ZoneAt(i).transform.localPosition, GodotSpace.ToUnity(centre), 1e-5f, "crouched " + p.ZoneAt(i).Key);
            }
        }

        [Test]
        public void AHeadshotTakesItsShareThroughTheHelmetAndShowsAsOne()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            p.HoldFire = false;
            var hits = RecordHits();
            Assert.That(ShootAt(b.HeadPosition()), Is.True);
            Assert.That(hits.Count, Is.EqualTo(1), "one report: the head part");
            Assert.That(hits[0].Target, Is.SameAs(b));
            Assert.That(hits[0].Amount, Is.EqualTo(76f), "M4A1: 36 x 3.6, the helmet");
            Assert.That(hits[0].Head, Is.True);
            Assert.That(hits[0].Killed, Is.False);
            Assert.That(b.Hp, Is.EqualTo(124f));
            Assert.That(b.Alive, Is.True);
            Assert.That(p.Ammo, Is.EqualTo(29));
            Assert.That(p.Stats.Shots, Is.EqualTo(1));
            Assert.That(p.Stats.Hits, Is.EqualTo(1));
            Assert.That(p.Stats.Headshots, Is.EqualTo(1));
            Assert.That(p.Stats.Damage, Is.EqualTo(76.0));
            Assert.That(b.Stats.Taken, Is.EqualTo(76.0));
            Assert.That(b.LastAttacker, Is.SameAs(p));
            Assert.That(b.RoundTaken[p], Is.EqualTo(76.0), "round_taken: the ELIMINATED BY card's damage");
            Assert.That(b.LastDamageTime, Is.EqualTo(now));
            Assert.That(p.LastShotTime, Is.EqualTo(now));
            Assert.That(p.IsFiringRecently(), Is.True);
            now += FighterRules.FIRING_RECENTLY_S + 0.01;
            Assert.That(p.IsFiringRecently(), Is.False);
            Assert.That(audio.Calls, Does.Contain("Play " + Weapons.Def("ar").Sound + " -1"), "the own gun's shot, not placed");
        }

        [Test]
        public void TheChestAndALegTakeTheSameThroughTheVest()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            p.HoldFire = false;
            var hits = RecordHits();
            Assert.That(ShootAt(b.ChestPosition()), Is.True);
            Assert.That(ShootAt(Zone(b, "thigh_l").transform.position), Is.True);
            Assert.That(hits.Count, Is.EqualTo(2));
            foreach (Hit h in hits)
            {
                Assert.That(h.Target, Is.SameAs(b));
                Assert.That(h.Amount, Is.EqualTo(24f), "M4A1: 36 through the vest; legs count as the body");
                Assert.That(h.Head, Is.False);
            }
            Assert.That(b.Hp, Is.EqualTo(152f));
            Assert.That(p.Stats.Headshots, Is.Zero);
            Assert.That(p.Stats.Hits, Is.EqualTo(2));

            // the leg's line meets the thigh's limb zone
            Physics.SyncTransforms();
            Vector3 eye = p.EyePosition();
            Vector3 thigh = Zone(b, "thigh_l").transform.position;
            Assert.That(p.Trace(eye, (thigh - eye).normalized, 50f, Layers.HitscanMask, out RaycastHit hit), Is.True);
            Assert.That(HitZone.Of(hit.collider).Key, Is.EqualTo("thigh_l"));
            Assert.That(HitZone.Of(hit.collider).Zone, Is.EqualTo("limb"));
            // the player's own zones are never in its way (trace's _exclude)
            Assert.That(p.Trace(eye + Vector3.left * 0.6f, Vector3.right, 1.2f, Layers.HitscanMask, out _), Is.False,
                "through its own head");
        }

        /// The gun sits lower than the eyes and to their right, so its own line to the point under the crosshair can touch a man
        /// whom the crosshair passes: he is not hit for standing there (FighterRules.COVER_RAY_MEETS_FIGHTERS).
        [Test]
        public void AManBesideTheCrosshairIsNotHitForStandingInTheGunsOwnLine()
        {
            Player p = arena.Player;
            Bot b = BotAhead(3f);
            p.HoldFire = false;
            var hits = RecordHits();
            Vector3 eye = p.EyePosition(), gun = p.MuzzlePosition();
            bool between = false;
            for (float z = -1f; z <= 1f && !between; z += 0.01f)
            {
                b.Place(map.SpawnA + Vector3.right * 3f + Vector3.forward * z);
                Physics.SyncTransforms();
                Assert.That(p.Trace(eye, Vector3.right, 60f, Layers.HitscanMask, out RaycastHit seen), Is.True, "something ends the hall");
                if (HitZone.OwnerOf(seen.collider) != null)
                    continue;
                Vector3 way = seen.point - gun;
                between = p.Trace(gun, way.normalized, way.magnitude - 0.12f, Layers.HitscanMask, out RaycastHit first)
                    && HitZone.OwnerOf(first.collider) == b;
            }
            Assert.That(between, Is.True, "he stands in the gun's line, beside the crosshair");
            Assert.That(ShootAt(eye + Vector3.right * 10f), Is.True);
            Assert.That(hits, Is.Empty);
            Assert.That(b.Hp, Is.EqualTo(200f));
            Assert.That(p.Stats.Shots, Is.EqualTo(1));

            // and with the crosshair on him he is
            Assert.That(ShootAt(b.ChestPosition()), Is.True);
            Assert.That(hits.Count, Is.EqualTo(1));
            Assert.That(b.Hp, Is.EqualTo(176f));
        }

        [Test]
        public void ThreeHeadshotsKillTheLastTakingWhatWasLeft()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            p.HoldFire = false;
            var hits = RecordHits();
            var deaths = new List<string>();
            b.Died += (victim, killer, head) => deaths.Add((victim == b) + " " + (killer == p) + " " + head);
            ShootAt(b.HeadPosition());
            ShootAt(b.HeadPosition());
            Assert.That(b.Hp, Is.EqualTo(48f));
            ShootAt(b.HeadPosition());
            Assert.That(hits.Select(h => h.Amount), Is.EqualTo(new[] { 76f, 76f, 48f }), "never more than the HP left");
            Assert.That(hits[2].Killed, Is.True);
            Assert.That(hits[2].Head, Is.True);
            Assert.That(b.Hp, Is.Zero);
            Assert.That(b.Alive, Is.False);
            Assert.That(deaths, Is.EqualTo(new[] { "True True True" }), "died(victim, killer, headshot)");
            Assert.That(p.Stats.Kills, Is.EqualTo(1));
            Assert.That(p.Stats.Damage, Is.EqualTo(200.0));
            Assert.That(b.RoundTaken[p], Is.EqualTo(200.0));
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
                Assert.That(b.ZoneAt(i).GetComponent<Collider>().enabled, Is.False, "die(): the zones off");

            // a dead fighter takes nothing: the shot goes through where its head was (the death decided the round, whose
            // round_over holds every shot: ADeathInACountedMatchEndsTheRoundWithTheFightersOwnNumbers; let this one fire)
            p.RoundOver = false;
            Assert.That(ShootAt(b.HeadPosition()), Is.True);
            Assert.That(hits.Count, Is.EqualTo(3));
            Assert.That(b.TakeDamage(50.0, "body", p, p.transform.position), Is.Zero);
            Assert.That(deaths.Count, Is.EqualTo(1));

            // the next round: on its feet with all of it again; the stats carry over
            b.ResetForRound(map.SpawnB, map.SpawnBYaw);
            Assert.That(b.Alive, Is.True);
            Assert.That(b.Hp, Is.EqualTo(200f));
            Assert.That(b.RoundTaken, Is.Empty);
            Assert.That(b.LastAttacker, Is.Null);
            Assert.That(b.Stats.Taken, Is.EqualTo(200.0));
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
                Assert.That(b.ZoneAt(i).GetComponent<Collider>().enabled, Is.True, "reset_for_round: the zones on");
        }

        [Test]
        public void ADeathInACountedMatchEndsTheRoundWithTheFightersOwnNumbers()
        {
            // the round's flow meets the fighters (arena.gd _spawn_fighters: f.died.connect(_on_fighter_died)): a death
            // decides the round, _freeze_all's round_over holds every shot until the next round, and the scoreboard and
            // ELIMINATED BY read the fighters' own numbers (FighterMatchCombat)
            Assert.That(arena.Combat, Is.InstanceOf<FighterMatchCombat>(), "Arena.Create: the round's end reads the fighters");
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            p.HoldFire = false;
            for (int i = 0; i < 3; i++)
                ShootAt(b.HeadPosition());
            Assert.That(b.Alive, Is.False);
            Assert.That(arena.ScorePlayer, Is.EqualTo(1), "the killer's round");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(p.RoundOver && b.RoundOver && p.Frozen && b.Frozen, Is.True, "_freeze_all");
            Assert.That(ShootAt(b.HeadPosition()), Is.False, "no shot once the round is decided");
            IReadOnlyList<GDict> rows = arena.ScoreboardRows();
            Assert.That(rows[0]["kills"], Is.EqualTo(1L));
            Assert.That(rows[0]["damage"], Is.EqualTo(200L));
            Assert.That(rows[0]["headshots"], Is.EqualTo(3L));
            Assert.That(rows[0]["accuracy"], Is.EqualTo(100L), "3 hits of 3 shots");
            Assert.That(rows[0]["hp"], Is.EqualTo(200L));
            Assert.That(rows[0]["weapon"], Is.EqualTo(Weapons.DEFS[Weapons.DEFAULT_PICK].Name), "gun()'s name");
            Assert.That(rows[1]["alive"], Is.EqualTo(false));
            Assert.That(rows[1]["hp"], Is.EqualTo(0L), "down: 0");

            // the break, then the next round: both on their feet, round_over cleared
            for (int i = 0; i < 2000 && arena.Phase == ArenaPhase.Break; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(arena.RoundIndex, Is.EqualTo(2));
            Assert.That(b.Alive, Is.True);
            Assert.That(p.RoundOver || b.RoundOver, Is.False, "_next_round");

            // the bot's kill: the round is the bot's, ELIMINATED BY names its weapon in hand and what it took this round
            p.TakeDamage(1000.0, "body", b, b.transform.position);
            Assert.That(p.Alive, Is.False);
            Assert.That(arena.ScoreBot, Is.EqualTo(1));
            Assert.That(arena.Deaths, Is.EqualTo(1));
            Assert.That(arena.EliminatedBy["cause"], Is.EqualTo("gun"));
            Assert.That(arena.EliminatedBy["name"], Is.EqualTo(b.DisplayName));
            Assert.That(arena.EliminatedBy["gun"], Is.EqualTo(Weapons.DEFS[Weapons.DEFAULT_PICK].Name));
            Assert.That(arena.EliminatedBy["gun_id"], Is.EqualTo(Weapons.DEFAULT_PICK));
            Assert.That(arena.EliminatedBy["damage"], Is.EqualTo(200L), "round_taken[bot]");
        }

        [Test]
        public void TheDummysHitsShowButItsHpNeverDrops()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            b.EndlessHp = true;
            p.HoldFire = false;
            var hits = RecordHits();
            for (int i = 0; i < 4; i++)
                ShootAt(b.HeadPosition());
            Assert.That(hits.Select(h => h.Amount), Is.EqualTo(new[] { 76f, 76f, 76f, 76f }), "each shows what it would take");
            Assert.That(b.Hp, Is.EqualTo(200f));
            Assert.That(b.Alive, Is.True);
            Assert.That(b.Stats.Taken, Is.EqualTo(304.0));
            Assert.That(p.Stats.Kills, Is.Zero);
        }

        [Test]
        public void AnInvulnerableFighterTakesNothingSoItsHitsCountAsNone()
        {
            // fighter.gd invulnerable, the tests' switch (the Editor honours it): take_damage takes nothing, and land()
            // counts only a hit that took HP
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            b.Invulnerable = true;
            p.HoldFire = false;
            var hits = RecordHits();
            Assert.That(ShootAt(b.HeadPosition()), Is.True, "the shot goes off");
            Assert.That(hits, Is.Empty, "no hit_landed");
            Assert.That(b.Hp, Is.EqualTo(200f));
            Assert.That(b.Stats.Taken, Is.Zero);
            Assert.That(p.Stats.Shots, Is.EqualTo(1));
            Assert.That(p.Stats.Hits, Is.Zero);
            Assert.That(p.Stats.Damage, Is.Zero);
            Assert.That(b.TakeDamage(40.0, "zone", null, b.transform.position, "zone"), Is.Zero, "nor the zone's");
            Assert.That(b.Hp, Is.EqualTo(200f));

            b.Invulnerable = false;
            Assert.That(ShootAt(b.HeadPosition()), Is.True);
            Assert.That(hits.Select(h => h.Amount), Is.EqualTo(new[] { 76f }), "switched off, the headshot lands");
            Assert.That(b.Hp, Is.EqualTo(124f));
            Assert.That(p.Stats.Hits, Is.EqualTo(1));
        }

        [Test]
        public void TheTriggerFiresAtOnceKicksTheViewAndThePrepHoldsIt()
        {
            Player p = arena.Player;
            // the prep: FIRE does nothing
            p.SetFiring(true);
            p.Tick();
            Assert.That(p.Ammo, Is.EqualTo(30), "hold_fire");
            p.SetFiring(false);
            Assert.That(p.Ammo, Is.EqualTo(30), "the tap's shot is held too");

            p.HoldFire = false;
            p.AssistOn = false;                         // (manual aim: tests compare the aim with and without the assist)
            p.SetFiring(true);
            Assert.That(p.Firing, Is.True);
            p.Tick();
            Assert.That(p.Ammo, Is.EqualTo(29), "manual aim: the first shot at once");
            Assert.That(p.Stats.Shots, Is.EqualTo(1));
            WeaponDef d = Weapons.Def("ar");
            double kick = d.RecoilV * (1.0 + d.RecoilRamp);             // the burst's first shot, from the hip, standing
            Assert.That(p.Recoil.Punch, Is.Zero, "no kick of the picture alone, as in a match");
            Assert.That(p.Recoil.Pitch, Is.EqualTo(kick * PlayerRecoil.CLIMB_SHARE).Within(1e-12), "the climb");
            Assert.That(Math.Abs(p.Recoil.Yaw), Is.LessThanOrEqualTo(d.RecoilH), "its sideways part");
            Assert.That(p.Recoil.Shake, Is.EqualTo(0.1).Within(1e-12));
            Assert.That(p.AimPitch, Is.EqualTo(GMath.DegToRad(kick * PlayerRecoil.RECOIL_KEEP)).Within(1e-12),
                "RECOIL_KEEP of the kick stays in the aim");
            Assert.That(p.Weapon().Cooldown, Is.LessThan(d.Interval), "the tick ran the weapon's timers after the shot");

            // held: the automatic fires on at its interval: the next shot on the tick after the cooldown, counted down a
            // tick at a time (weapon_state.gd tick: maxf(cooldown - delta, 0.0)), is out
            int every = 0;
            for (double cooldown = d.Interval; cooldown > 0.0; every++)
                cooldown = GMath.Maxf(cooldown - FighterMotion.Dt, 0.0);
            for (int i = 0; i < 60; i++)
                p.Tick();
            Assert.That(p.Ammo, Is.EqualTo(29 - 60 / every), "a shot every " + every + " ticks");
            int left = p.Ammo;
            p.SetFiring(false);
            for (int i = 0; i < 30; i++)
                p.Tick();
            Assert.That(p.Ammo, Is.EqualTo(left), "let go: no more shots");
            Assert.That(p.CurrentSpread(), Is.GreaterThan(0f));
        }

        [Test]
        public void WithTheAssistTheFirstShotWaitsForThePresssDragToSettle()
        {
            // _think: the assist on (Aim precision 0), the first shot leaves once DRAG_SHOT_START is over with the thumb
            // still for 0.03 s: the third tick (a quick tap still fires one at once)
            Player p = arena.Player;
            p.HoldFire = false;
            Assert.That(p.AssistActive(), Is.True);
            p.SetFiring(true);
            p.Tick();
            p.Tick();
            Assert.That(p.Ammo, Is.EqualTo(30), "0.033 s: it waits");
            p.Tick();
            Assert.That(p.Ammo, Is.EqualTo(29), "0.05 s: it leaves");
            p.SetFiring(false);
            p.Weapon().Cooldown = 0.0;
            p.SetFiring(true);
            p.SetFiring(false);
            Assert.That(p.Ammo, Is.EqualTo(28), "a tap fires at once");
        }

        [Test]
        public void AnEmptyMagazineClicksThenReloads()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            p.AssistOn = false;
            p.Weapon().Ammo = 0;
            p.SetFiring(true);
            Assert.That(audio.Calls, Is.EqualTo(new[] { "Play dry_click -6" }));
            p.Tick();
            Assert.That(p.Reloading, Is.True, "_try_fire: an empty magazine reloads");
            Assert.That(audio.Calls.Last(), Is.EqualTo("PlayAt reload_ar -4"));
            p.SetFiring(false);
            int ticks = 1;
            while (p.Reloading && ticks < 400)
            {
                p.Tick();
                ticks++;
            }
            Assert.That(ticks, Is.InRange(96, 97), "M4A1: 1.6 s of 1/60 s ticks");
            Assert.That(p.Ammo, Is.EqualTo(30));
            Assert.That(p.Reserve, Is.EqualTo(90));
        }

        [Test]
        public void TheReloadButtonFillsTheMagazineFromTheReserve()
        {
            Player p = arena.Player;
            p.DoReload();
            Assert.That(p.Reloading, Is.False, "a full magazine");
            p.Weapon().Ammo = 10;
            p.DoReload();
            Assert.That(p.Reloading, Is.True);
            Assert.That(p.ReloadProgress(), Is.Zero);
            for (int i = 0; i < 48; i++)
                p.Tick();
            Assert.That(p.ReloadProgress(), Is.EqualTo((float)(0.8 / 1.216)).Within(1e-4f), "rounds left: 1.216 s");
            Assert.That(p.Ammo, Is.EqualTo(10));
            for (int i = 0; i < 25; i++)
                p.Tick();
            Assert.That(p.Reloading, Is.False);
            Assert.That(p.Ammo, Is.EqualTo(30));
            Assert.That(p.Reserve, Is.EqualTo(100));
            Assert.That(p.ReloadProgress(), Is.Zero);

            // a weapon taken in hand stops the reload
            p.Weapon().Ammo = 5;
            p.DoReload();
            p.SelectWeapon(Weapons.SIDE);
            Assert.That(p.WeaponAt(Weapons.GUN).Reloading, Is.False);
        }

        [Test]
        public void TheWeaponButtonsDrawEachWeaponAfterItsEquipTime()
        {
            Player p = arena.Player;
            p.ToggleAds();
            Assert.That(p.Ads, Is.True);
            Assert.That(audio.Calls.Last(), Is.EqualTo("Play ui_select -10"));
            p.SelectWeapon(Weapons.SIDE);
            Assert.That(p.Current, Is.EqualTo(Weapons.SIDE));
            Assert.That(p.WeaponId(p.Current), Is.EqualTo("sidearm"));
            Assert.That(p.Weapon().Cooldown, Is.EqualTo(0.3), "WREN 9's equip");
            Assert.That(p.Mag, Is.EqualTo(17));
            Assert.That(p.Ammo, Is.EqualTo(17));
            Assert.That(p.Reserve, Is.EqualTo(34));
            Assert.That(p.Ads, Is.False, "select_weapon: the sight down");
            Assert.That(p.Rig.AdsFov, Is.EqualTo(50.77f).Within(0.01f), "its ads_fov: 58");
            Assert.That(audio.Calls.Last(), Is.EqualTo("PlayAt weapon_draw -6"));
            Assert.That(p.NextWeapon(), Is.EqualTo(Weapons.GUN), "SWITCH: back to the gun, never into the fists");

            p.SelectWeapon(Weapons.FISTS);
            Assert.That(p.Infinite, Is.True);
            Assert.That(p.Mag, Is.EqualTo(-1));
            Assert.That(p.Sight, Is.EqualTo("none"));
            Assert.That(p.ScopeType(), Is.EqualTo("none"));
            p.ToggleAds();
            Assert.That(p.Ads, Is.False, "no sight on the fists");

            // before a pick round's pick only the fists
            p.AwaitPick();
            Assert.That(p.Current, Is.EqualTo(Weapons.FISTS));
            p.SelectWeapon(Weapons.GUN);
            Assert.That(p.Current, Is.EqualTo(Weapons.FISTS));
            p.SetLoadout("sniper");
            Assert.That(p.AwaitingPick, Is.False);
            Assert.That(p.WeaponId(Weapons.GUN), Is.EqualTo("sniper"));
            Assert.That(p.Current, Is.EqualTo(Weapons.GUN));
            Assert.That(p.Sight, Is.EqualTo("sniper"));
            Assert.That(p.Rig.AdsFov, Is.EqualTo(12f).Within(0.01f), "its ads_fov: 14");
        }

        [Test]
        public void ASnipersHeldFireScopesInAndLettingGoFires()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            p.SetLoadout("sniper");
            p.SetFiring(true);
            Assert.That(p.Ads, Is.True, "hold_fire_scope (on by default): FIRE held scopes in");
            Assert.That(p.IsScoped(), Is.True);
            Assert.That(p.Firing, Is.False);
            p.Tick();
            Assert.That(p.Ammo, Is.EqualTo(7), "no shot while it is held");
            p.SetFiring(false);
            Assert.That(p.Ammo, Is.EqualTo(6), "letting go fires");
            Assert.That(p.Ads, Is.True, "a moment more: the shot's end is seen in the lens");
            Assert.That(p.Weapon().Cooldown, Is.EqualTo(Weapons.Def("sniper").Interval));
            void Pass(double s)
            {
                for (int i = 0; i < (int)(s / FighterMotion.Dt) + 1; i++)
                    p.Tick();
            }
            Pass(0.71);
            Assert.That(p.Ads, Is.False, "the bolt: the scope comes down");
            Pass(1.5);
            Assert.That(p.Ads, Is.False, "FIRE had opened it: it stays down");

            // opened with SCOPE it goes up again as the gun gets ready; RUN ends that
            p.ToggleAds();
            p.SetFiring(true);
            p.Tick();
            p.SetFiring(false);
            Assert.That(p.Ammo, Is.EqualTo(5), "through the open scope FIRE shoots at once");
            Pass(0.75);
            Assert.That(p.Ads, Is.False);
            Pass(0.76);
            Assert.That(p.Ads, Is.True);
            Pass(0.4);
            p.SetFiring(true);
            p.Tick();
            p.SetFiring(false);
            Assert.That(p.Ammo, Is.EqualTo(4));
            p.SetSprint(true);
            Assert.That(p.Ads, Is.False, "RUN: at once");
            p.SetSprint(false);
            Pass(2.0);
            Assert.That(p.Ads, Is.False, "and it does not come back");

            // cancel_input closes a held scope without the shot
            p.Weapon().Cooldown = 0.0;
            p.SetFiring(true);
            Assert.That(p.Ads, Is.True);
            p.CancelInput();
            Assert.That(p.Ads, Is.False);
            p.SetFiring(false);
            Assert.That(p.Ammo, Is.EqualTo(4));
        }

        [Test]
        public void AnotherGunInHandEndsTheHeldScope()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            p.SetLoadout("sniper");
            p.SetFiring(true);
            Assert.That(p.Ads, Is.True);
            p.SelectWeapon(Weapons.FISTS);
            Assert.That(p.Ads, Is.False);
            p.SetFiring(false);
            Assert.That(p.Firing, Is.False);
            Assert.That(p.ActsAlongAim(), Is.False, "nothing is held any more: his body and his emotes are free");
        }

        [Test]
        public void TheMedkitHealsSeventyFiveAtMostAfterItsWindUp()
        {
            Player p = arena.Player;
            var taken = new List<string>();
            p.Damaged += (amount, from, head, attacker) =>
                taken.Add(amount.ToString(CultureInfo.InvariantCulture) + " " + head + " " + (attacker == (IFighterView)arena.Bot));
            Assert.That(p.TakeDamage(29.0 / (1.0 - Weapons.VEST_REDUCTION), "body", arena.Bot, arena.Bot.transform.position), Is.EqualTo(29.0));
            Assert.That(taken, Is.EqualTo(new[] { "29 False True" }));
            Assert.That(p.Hp, Is.EqualTo(171f));
            p.UseMedkit();
            Assert.That(p.Healing, Is.True);
            Assert.That(p.HealLeft, Is.EqualTo(FighterRules.HEAL_TIME));
            for (int i = 0; i < 30; i++)
                p.Tick();
            Assert.That(p.HealProgress(), Is.EqualTo((float)(0.5 / FighterRules.HEAL_TIME)).Within(1e-4f));
            Assert.That(p.Medkits, Is.EqualTo(2), "the kit goes at the wind-up's end");
            Assert.That(p.Hp, Is.EqualTo(171f));
            for (int i = 0; i < 200 && p.Healing; i++)
                p.Tick();
            Assert.That(p.Healing, Is.False);
            Assert.That(p.Medkits, Is.EqualTo(1));
            Assert.That(p.Hp, Is.EqualTo(200f), "up to hp_max");
            // (the HP is a SecureNum in thousandths, as Godot's: each tick's 25/60 lands as 0.417, so the 29 HP come in
            // 70 steps, the last 0.227, whose sum is 28.977)
            Assert.That(p.Stats.Healed, Is.EqualTo(28.977).Within(1e-6));
            Assert.That(audio.Calls.Last(), Is.EqualTo("PlayAt heal_done -4"));
            p.UseMedkit();
            Assert.That(p.Healing, Is.False, "full HP: no heal");

            // a hit stops a heal
            p.TakeDamage(29.0 / (1.0 - Weapons.VEST_REDUCTION), "body", arena.Bot, arena.Bot.transform.position);
            p.UseMedkit();
            Assert.That(p.Healing, Is.True);
            p.TakeDamage(29.0 / (1.0 - Weapons.VEST_REDUCTION), "body", arena.Bot, arena.Bot.transform.position);
            Assert.That(p.Healing, Is.False);
            Assert.That(p.Medkits, Is.EqualTo(1), "stopped before the wind-up's end: the kit is kept");
        }

        [Test]
        public void ThePracticesAmmoNeverRunsOutAndNobodysHpDrops()
        {
            // the TRAINING GROUND: arena.gd gives the dummy and the player endless_hp, and each FIGHT tick refills the gun
            // in hand's reserve (_refill_practice_ammo)
            foreach (var r in arena.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(arena.gameObject);
            var practice = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera);
            Assert.That(practice.Practice, Is.True);
            Assert.That(practice.Player.EndlessHp, Is.True);
            Assert.That(practice.Bot.EndlessHp, Is.True);
            for (int i = 0; i < 2000 && practice.Phase != ArenaPhase.Fight; i++)
                practice.Tick(FighterMotion.Dt);
            Assert.That(practice.Phase, Is.EqualTo(ArenaPhase.Fight));
            WeaponState w = practice.Player.Weapon();
            w.Reserve = 29;
            practice.Tick(FighterMotion.Dt);
            Assert.That(w.Reserve, Is.EqualTo(120), "under a magazine: full again");
            w.Reserve = 30;
            practice.Tick(FighterMotion.Dt);
            Assert.That(w.Reserve, Is.EqualTo(30), "a magazine's worth is left as it is");
            Assert.That(practice.Player.TakeDamage(100.0, "body", practice.Bot, Vector3.zero), Is.EqualTo(65.0), "shown");
            Assert.That(practice.Player.Hp, Is.EqualTo(200f), "not taken");
        }

        // The player put `metres` above the hall's middle (open to the sky: the spawns' alcoves have a ceiling at 4.6 m;
        // reset_for_round's global_position = pos: its floor state carries on, as a CharacterBody3D's does) and ticked
        // until it lands: the ticks that took (-1: it never did).
        int FallFrom(float metres)
        {
            Player p = arena.Player;
            p.ResetForRound(map.ZoneCenter + Vector3.up * metres, map.SpawnAYaw);
            int before = audio.Calls.Count(c => c == "PlayAt land -9");
            for (int i = 1; i <= 240; i++)
            {
                p.Tick();
                if (audio.Calls.Count(c => c == "PlayAt land -9") > before)
                    return i;
            }
            return -1;
        }

        [Test]
        public void AFallPastFourMetresTakesTwelveAMetreAndEveryLandingSounds()
        {
            // fighter.gd _land(): the drop from the highest point since the floor; past FALL_SAFE (4 m) the fall takes
            // FALL_DMG_PER_M (12) a metre, no armour, nobody's, as "fall"
            Player p = arena.Player;
            for (int i = 0; i < 3; i++)
                p.Tick();
            Assert.That(FallFrom(6f), Is.GreaterThan(1));
            Assert.That(p.Hp, Is.EqualTo(176f).Within(0.05f), "(6 - 4) x 12 = 24");
            Assert.That(p.Hp, Is.EqualTo(200f - (6f - p.transform.position.y - 4f) * 12f).Within(0.002f), "the drop to where it stands");
            Assert.That(p.LastHitCause, Is.EqualTo("fall"));
            Assert.That(p.LastAttacker, Is.Null);
            Assert.That(p.Alive, Is.True);
            Assert.That(audio.Calls.Count(c => c == "PlayAt land -9"), Is.EqualTo(1), "Audio.play_at(\"land\", global_position, -9.0)");

            // under FALL_SAFE: the landing's sound only
            Assert.That(FallFrom(3.9f), Is.GreaterThan(1));
            Assert.That(p.Hp, Is.EqualTo(200f));
            Assert.That(audio.Calls.Count(c => c == "PlayAt land -9"), Is.EqualTo(2));
            Assert.That(FighterMotion.FallDamage(4.0), Is.Zero, "4 m is safe");

            // the bot falls the same way
            Bot b = arena.Bot;
            b.ResetForRound(map.ZoneCenter + Vector3.right * 4f + Vector3.up * 8f, map.SpawnBYaw);
            for (int i = 0; i < 240 && audio.Calls.Count(c => c == "PlayAt land -9") < 3; i++)
                b.Tick();
            Assert.That(b.Hp, Is.EqualTo(152f).Within(0.05f), "(8 - 4) x 12 = 48");
            Assert.That(b.LastHitCause, Is.EqualTo("fall"));
        }

        [Test]
        public void TheTraceKeepsTheNearestHitWhenMoreThingsLieOnTheRayThanItsBufferHolds()
        {
            // intersect_ray gives the nearest hit however many things the ray crosses: 40 thin boxes in a row, made from
            // the far end (the nearest last), high above the map
            for (int i = 39; i >= 0; i--)
            {
                var box = new GameObject("FighterCombatTests box " + i, typeof(BoxCollider));
                box.layer = Layers.World;
                box.transform.SetParent(parent.transform, false);
                box.transform.position = new Vector3(500f + i, 50f, 0f);
                box.transform.localScale = new Vector3(0.2f, 1f, 1f);
            }
            Physics.SyncTransforms();
            Assert.That(arena.Player.Trace(new Vector3(490f, 50f, 0f), Vector3.right, 100f, Layers.HitscanMask, out RaycastHit hit), Is.True);
            Assert.That(hit.collider.name, Is.EqualTo("FighterCombatTests box 0"));
            Assert.That(hit.distance, Is.EqualTo(9.9f).Within(1e-3f));
        }

        [Test]
        public void TheReloadsSoundStopsWhenTheReloadIsGivenUp()
        {
            Audio sounds = Audio.CreateForTests();
            try
            {
                Services.Register<IAudio>(sounds);
                Player p = arena.Player;
                void Reload()
                {
                    p.Weapon().Ammo = 1;
                    Assert.That(p.StartReload(), Is.True);
                    Assert.That(p.ReloadSoundPlaying, Is.True);
                }
                Assert.That(p.ReloadSoundPlaying, Is.False);
                Reload();
                p.SwitchWeapon(Weapons.FISTS);
                Assert.That(p.ReloadSoundPlaying, Is.False, "switch_weapon");
                p.SwitchWeapon(Weapons.GUN);
                p.TakeDamage(100.0, "zone", null, p.transform.position, "zone");
                Reload();
                p.UseMedkit();
                Assert.That(p.Healing, Is.True);
                Assert.That(p.ReloadSoundPlaying, Is.False, "start_heal");
                p.CancelHeal();
                Reload();
                p.TakeDamage(500.0, "zone", null, p.transform.position, "zone");
                Assert.That(p.Alive, Is.False);
                Assert.That(p.ReloadSoundPlaying, Is.False, "die");
                p.ResetForRound(map.SpawnA, map.SpawnAYaw);
                Reload();
                p.ResetForRound(map.SpawnA, map.SpawnAYaw);
                Assert.That(p.ReloadSoundPlaying, Is.False, "reset_for_round");
                Reload();
                p.SetLoadout("sg");
                Assert.That(p.ReloadSoundPlaying, Is.False, "set_loadout: the training ground's CHANGE GUN");
            }
            finally
            {
                sounds.Shutdown();
                UnityEngine.Object.DestroyImmediate(sounds.gameObject);
                Services.Register<IAudio>(audio);
            }
        }

        [Test]
        public void TheHealsLoopPlaysFromItsStartUntilTheHealEnds()
        {
            // fighter.gd _heal_sound: Audio.play_at("heal", global_position, -6.0), a loop (Audio.LOOPING) stopped by
            // _stop_heal_sound at the heal's end, a cancel, the death and the next round
            Audio sounds = Audio.CreateForTests();
            try
            {
                Services.Register<IAudio>(sounds);
                Player p = arena.Player;
                p.TakeDamage(100.0, "zone", null, p.transform.position, "zone");
                Assert.That(p.HealSoundPlaying, Is.False);
                p.UseMedkit();
                Assert.That(p.Healing, Is.True);
                Assert.That(p.HealSoundPlaying, Is.True);
                Assert.That(sounds.Playing3D, Is.EqualTo(1));
                for (int i = 0; i < 400 && p.Healing; i++)
                    p.Tick();
                Assert.That(p.Healing, Is.False);
                Assert.That(p.HealSoundPlaying, Is.False, "the heal's end");

                p.UseMedkit();
                Assert.That(p.HealSoundPlaying, Is.True);
                p.CancelHeal();
                Assert.That(p.HealSoundPlaying, Is.False, "cancel_heal");

                p.UseMedkit();
                Assert.That(p.HealSoundPlaying, Is.True);
                p.TakeDamage(1.0, "zone", null, p.transform.position, "zone");      // (the big map's water leaves it on)
                Assert.That(p.Healing && p.HealSoundPlaying, Is.True, "other water");
                p.InFlood = true;                                                   // (the flood outside the zone ends it, as any hit)
                p.TakeDamage(1.0, "zone", null, p.transform.position, "zone");
                Assert.That(p.Healing || p.HealSoundPlaying, Is.False, "the flood");
                p.InFlood = false;
                p.UseMedkit();
                Assert.That(p.HealSoundPlaying, Is.True);
                p.TakeDamage(500.0, "zone", null, p.transform.position, "zone");
                Assert.That(p.Alive, Is.False);
                Assert.That(p.HealSoundPlaying, Is.False, "die");

                p.ResetForRound(map.SpawnA, map.SpawnAYaw);
                p.TakeDamage(50.0, "zone", null, p.transform.position, "zone");
                p.UseMedkit();
                Assert.That(p.HealSoundPlaying, Is.True);
                p.ResetForRound(map.SpawnA, map.SpawnAYaw);
                Assert.That(p.HealSoundPlaying, Is.False, "reset_for_round");
            }
            finally
            {
                sounds.Shutdown();
                Object.DestroyImmediate(sounds.gameObject);
            }
        }

        [Test]
        public void AShotThatPassesThePlayersHeadWhizzesThere()
        {
            // fighter.gd _near_miss: another fighter's shot within 1.5 m of the player's head, not on the player
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            b.HoldFire = false;
            bool BotShootsAt(Vector3 target)
            {
                b.Weapon().Cooldown = 0.0;
                Vector3 from = b.EyePosition();
                Vector3 dir = (target - from).normalized;
                b.FocusDir = GodotSpace.ToGodot(dir);
                b.FocusPellets = 1;
                b.FocusSpread = 0.0;
                return b.PerformShot(from, dir);
            }
            Assert.That(BotShootsAt(p.HeadPosition() + Vector3.forward), Is.True);
            Assert.That(audio.Calls, Does.Contain("PlayAt bullet_whiz -6"), "1 m beside the head");
            Assert.That(p.Hp, Is.EqualTo(200f));

            audio.Calls.Clear();
            Assert.That(BotShootsAt(p.HeadPosition() + Vector3.forward * 3f), Is.True);
            Assert.That(audio.Calls, Does.Not.Contain("PlayAt bullet_whiz -6"), "3 m beside it");

            audio.Calls.Clear();
            Assert.That(BotShootsAt(p.ChestPosition()), Is.True);
            Assert.That(p.Hp, Is.LessThan(200f));
            Assert.That(audio.Calls, Does.Not.Contain("PlayAt bullet_whiz -6"), "a hit on the player");

            // the player's own shots never whiz
            audio.Calls.Clear();
            p.HoldFire = false;
            ShootAt(b.HeadPosition() + Vector3.forward);
            Assert.That(audio.Calls, Does.Not.Contain("PlayAt bullet_whiz -6"));
        }

        [Test]
        public void AShotgunsAndASniperRiflesShotsBuzzAPhoneWhoseShootingVibrationIsOn()
        {
            // player.gd: if pellets > 1 or class == "SNIPER": Game.vibrate(25, "shooting")
            var phone = new Phone();
            Services.Register<IPlatform>(phone);
            var game = new GameState(new EmptyFiles(), null, null, null);
            Services.Register(game);
            Player p = arena.Player;
            p.HoldFire = false;
            p.AssistOn = false;
            void Shoot()
            {
                p.Weapon().Cooldown = 0.0;
                p.SetFiring(true);
                p.Tick();
                p.SetFiring(false);
            }

            p.SetLoadout("sg");
            p.Weapon().Cooldown = 0.0;
            Shoot();
            Assert.That(p.Stats.Shots, Is.EqualTo(1));
            Assert.That(phone.Buzzes, Is.Empty, "a new install's VIBRATION: shooting off");

            game.Settings["vibrate_shooting"] = true;
            Shoot();
            Assert.That(p.Stats.Shots, Is.EqualTo(2));
            Assert.That(phone.Buzzes, Is.EqualTo(new[] { 25 }));

            p.SetLoadout("ar");
            p.Weapon().Cooldown = 0.0;
            Shoot();
            Assert.That(p.Stats.Shots, Is.EqualTo(3));
            Assert.That(phone.Buzzes, Is.EqualTo(new[] { 25 }), "an automatic rifle's shot");

            p.SetLoadout("sniper");
            p.Weapon().Cooldown = 0.0;
            p.SetFiring(true);                          // (hold_fire_scope: held scopes in, letting go fires)
            p.SetFiring(false);
            Assert.That(p.Stats.Shots, Is.EqualTo(4));
            Assert.That(phone.Buzzes, Is.EqualTo(new[] { 25, 25 }));

            phone.Mobile = false;
            p.SetLoadout("sg");
            p.Weapon().Cooldown = 0.0;
            Shoot();
            Assert.That(p.Stats.Shots, Is.EqualTo(5));
            Assert.That(phone.Buzzes, Is.EqualTo(new[] { 25, 25 }), "not a phone: OS.has_feature(\"mobile\")");
        }

        sealed class Phone : IPlatform
        {
            public readonly List<int> Buzzes = new List<int>();
            public bool Mobile = true;
            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
            public bool HasFeature(string tag) => tag == "mobile" && Mobile;
            public void Vibrate(int ms) => Buzzes.Add(ms);
            public int VirtualKeyboardHeight => 0;
            public string ClipboardGet() => "";
            public void ClipboardSet(string text) { }
            public void OpenUrl(string url) { }
            public float ScreenRefreshRate => 60f;
            public float[] SafeAreaInsets => new float[4];
            public bool MicGranted => false;
            public void RequestMic(Action<bool> done) => done?.Invoke(false);
            public string SigningCheck(IList<byte[]> acceptedCertSha256) => "ok";
            public string ArchitectureName => "arm64";
            public bool PerAppIds() => false;
        }

        sealed class RecordingAudio : IAudio
        {
            public readonly List<string> Calls = new List<string>();

            static string Db(double db) => db.ToString(CultureInfo.InvariantCulture);

            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) => Calls.Add("Play " + soundName + " " + Db(volumeDb));

            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) =>
                Calls.Add("PlayAt " + soundName + " " + Db(volumeDb));

            public void PlayMusic(string soundName, double volumeDb = -3.0) => Calls.Add("PlayMusic " + soundName);
            public void StopMusic() => Calls.Add("StopMusic");
            public void DuckMusic(double db) => Calls.Add("DuckMusic " + Db(db));
            public void PlayAmbience(string soundName, double volumeDb = -10.0) => Calls.Add("PlayAmbience " + soundName);
            public void StopAmbience() => Calls.Add("StopAmbience");
        }
    }
}
