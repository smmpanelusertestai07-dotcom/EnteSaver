// A bot's fight from behind a cover (Bot.Peek.cs; its times: BotPeekTests), on the greybox with one crate and a place behind it: its
// gun empty, it goes there, loads out of his sight, steps out to the side, shoots and goes back; never the first bot of a new player.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// The greybox hall with places behind covers, and with ways through it when it has data (Ways).
    sealed class HallWithCovers : IGameMap
    {
        readonly GreyboxMap hall = new GreyboxMap();
        public readonly List<Vector3> Places = new List<Vector3>();
        public MapData Data { get; set; }
        public void Build(Transform parent) => hall.Build(parent);
        public GameObject Root => hall.Root;
        public Light Sun => hall.Sun;
        public string MapName => hall.MapName;
        public Rect MapRect => hall.MapRect;
        public Vector3 SpawnA => hall.SpawnA;
        public float SpawnAYaw => hall.SpawnAYaw;
        public Vector3 SpawnB => hall.SpawnB;
        public float SpawnBYaw => hall.SpawnBYaw;
        public Vector3 ZoneCenter => hall.ZoneCenter;
        public float ZoneStartRadius => hall.ZoneStartRadius;
        public IReadOnlyList<Rect> Obstacles => hall.Obstacles;
        public IReadOnlyList<Vector3> CoverPoints => Places;
        public void SetBarriers(bool on) => hall.SetBarriers(on);
        public IReadOnlyList<Collider> BarrierBodies() => hall.BarrierBodies();
        public void ApplyQuality(int g) => hall.ApplyQuality(g);
        public IReadOnlyList<BoxCollider> Colliders => Array.Empty<BoxCollider>();
        public IReadOnlyDictionary<string, MeshRenderer[]> Props => new Dictionary<string, MeshRenderer[]>();
        public void Dispose(ICollection<Material> keep) { }
        public void Dispose() { }
    }

    public sealed class BotCoverTests : ArenaFightFixture
    {
        const double Dt = FighterMotion.Dt;

        HallWithCovers hall;

        GVec3 G(Vector3 world) => GodotSpace.ToGodot(arena.transform.InverseTransformPoint(world));
        Vector3 W(GVec3 godot) => arena.transform.TransformPoint(GodotSpace.ToUnity(godot));

        // The fight in the hall with a crate 1.4 m wide before `place`, the bot 14 m from the player, at `level`; it sees him.
        Bot TheFight(GVec3 crate, GVec3 place, long level, bool first = false, float high = 2f)
        {
            foreach (Renderer r in arena.GetComponentsInChildren<Renderer>())
                if (r.sharedMaterial != null && r.sharedMaterial != ShieldWall.GhostMaterial())
                    Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(arena.gameObject);
            hall = new HallWithCovers();
            hall.Places.Add(GodotSpace.ToUnity(place));
            arena = Arena.Create(parent.transform, hall, GreyboxMap.NewMotionWorld(), camera, null, false);
            arena.OnWeaponPicked(Weapons.DEFAULT_PICK);
            var box = new GameObject("Crate") { layer = Layers.World };
            box.transform.SetParent(parent.transform, false);
            box.transform.position = W(crate + GVec3.UP * (high * 0.5f));
            box.AddComponent<BoxCollider>().size = new Vector3(1.4f, high, 1.4f);
            Bot b = BotAhead(14f);
            arena.PrepLeft = 0.5 * Dt;
            arena.Tick(Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            b.SeedRng(11);
            b.Configure(level, arena.Player, first);
            Physics.SyncTransforms();
            Tick(b);
            Assert.That(b.SeeTarget, Is.True, "(they see each other)");
            return b;
        }

        // One tick of both; what hits the player does him no harm for long.
        void Tick(Bot b)
        {
            now += Dt;
            arena.Player.Tick();
            b.Tick();
            arena.Player.SetHp(arena.Player.HpMax);
        }

        static readonly GVec3 CRATE = new GVec3(-8f, 0f, 4f), PLACE = new GVec3(-6.6f, 0f, 4.4f);

        // Its gun runs empty again and again, until it goes behind the crate: true when it does.
        bool RunsEmpty(Bot b, int times)
        {
            GVec3 stands = b.Motion.Position;
            for (int i = 0; i < times && !b.Peek.On; i++)
            {
                b.Place(W(stands));
                b.Weapon().Ammo = b.Weapon().Def.Mag;
                b.Weapon().Reloading = false;
                for (double t = 0.0; t < BotPeek.ASK_S; t += Dt)
                    Tick(b);
                if (b.Peek.On)
                    break;
                b.Place(W(stands));
                b.Weapon().Ammo = 0;
                Physics.SyncTransforms();
                b.SeeTarget = true;
                b.State = BotRules.S.ENGAGE;
                Tick(b);
            }
            return b.Peek.On;
        }

        [Test]
        public void ItLoadsBehindTheCrate_StepsOutToTheSide_ShootsAndGoesBack()
        {
            Bot b = TheFight(CRATE, PLACE, 2);
            Assert.That(RunsEmpty(b, 12), Is.True, "HARD: eight times of ten");
            var did = new List<BotPeek.P>();
            double hidden = 0.0, waited = 0.0, all = 0.0, farthest = 0.0;
            long most = 0, shots = 0;
            for (; b.Peek.On && all < 12.0; all += Dt)
            {
                BotPeek.P p = b.Peek.Phase;
                if (did.Count == 0 || did[did.Count - 1] != p)
                    did.Add(p);
                long before = b.Weapon().Ammo;
                Tick(b);
                if (p == BotPeek.P.BEHIND)
                {
                    waited += Dt;
                    if (!b.CanSee(arena.Player.ChestPosition()) && !b.CanSee(arena.Player.HeadPosition()))
                        hidden += Dt;
                    farthest = Math.Max(farthest, Flat(b.Motion.Position, PLACE));
                    most = Math.Max(most, b.Weapon().Ammo);
                }
                if (p == BotPeek.P.FIRE && b.Weapon().Ammo < before)
                    shots++;
            }
            Assert.That(all, Is.LessThan(BotPeek.ALL_S + 0.1), "done with it after nine seconds at most");
            Assert.That(did.GetRange(0, 5), Is.EqualTo(new[] { BotPeek.P.IN, BotPeek.P.BEHIND, BotPeek.P.OUT, BotPeek.P.FIRE, BotPeek.P.BACK }));
            Assert.That(hidden, Is.GreaterThan(waited * 0.9), "behind the crate he does not see it");
            Assert.That(farthest, Is.LessThan(0.5), "at its place");
            Assert.That(most, Is.EqualTo(b.Weapon().Def.Mag), "it loaded there");
            Assert.That(shots, Is.GreaterThan(0), "and shot from beside it");
            Assert.That(b.Peek.Looked, Is.InRange(1, BotPeek.LOOKS));
        }

        static double Flat(GVec3 a, GVec3 b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

        [Test]
        public void BehindALowCrateItCrouches_AndStandsUpToShoot()
        {
            Bot b = TheFight(CRATE, PLACE, 2, high: 1.35f);
            Assert.That(RunsEmpty(b, 12), Is.True);
            bool low = false, up = false;
            for (double t = 0.0; b.Peek.On && t < 12.0; t += Dt)
            {
                Tick(b);
                low |= b.Peek.Phase == BotPeek.P.BEHIND && b.Motion.Stance == Core.Rules.Motion.Stance.Crouch;
                if (b.Peek.Phase == BotPeek.P.FIRE)
                {
                    up |= b.Motion.Stance == Core.Rules.Motion.Stance.Stand;
                    Assert.That(Flat(b.Motion.Position, PLACE), Is.LessThan(0.5), "it shoots over it, from where it is");
                }
            }
            Assert.That(low, Is.True, "its head would be seen over it");
            Assert.That(up, Is.True);
        }

        [Test]
        public void TheFirstBotStaysInTheOpen_AndSoDoesOneWithNoCoverNear()
        {
            Bot b = TheFight(CRATE, PLACE, 0, first: true);
            Assert.That(b.Level, Is.SameAs(BotRules.FIRST));
            Assert.That(RunsEmpty(b, 12), Is.False, "the first bot");
            b = TheFight(CRATE + new GVec3(3f, 0f, 2f), PLACE + new GVec3(3f, 0f, 2f), 2);
            Assert.That(RunsEmpty(b, 12), Is.False, "the crate is more than 6 m off");
        }

        [Test]
        public void TheCoverOfAMateIsHis([Values(false, true)] bool onHisWayThere)
        {
            Bot b = TheFight(CRATE, PLACE, 2);
            Bot mate = Bot.Create(arena.transform, arena.World, "default", null);
            mate.Place(W(onHisWayThere ? PLACE + new GVec3(4f, 0f, 3f) : PLACE));
            if (onHisWayThere)
                mate.Peek.Go(PLACE);
            b.Allies.Add(mate);
            Assert.That(RunsEmpty(b, 12), Is.False);
            b.Allies.Remove(mate);
            Assert.That(RunsEmpty(b, 12), Is.True, "(without him it goes there)");
        }

        [Test]
        public void HurtBehindItsCover_ItHealsThere()
        {
            Bot b = TheFight(CRATE, PLACE, 2);
            Assert.That(b.Medkits, Is.GreaterThan(0));
            Assert.That(RunsEmpty(b, 12), Is.True);
            for (double t = 0.0; t < 3.0 && !b.Peek.Hidden; t += Dt)
                Tick(b);
            Assert.That(b.Peek.Hidden, Is.True, "(behind it)");
            GVec3 at = b.Motion.Position;
            b.SetHp(b.HpMax * 0.3);
            Tick(b);
            Tick(b);
            Assert.That(b.State, Is.EqualTo(BotRules.S.HEAL));
            Assert.That(b.Motion.Healing, Is.True);
            Assert.That(Flat(b.Motion.Position, at), Is.LessThan(0.2), "it goes nowhere else for it");
        }
    }
}
