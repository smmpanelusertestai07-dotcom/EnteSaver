// Whether cover stands before the gun (MuzzleCover): the offline player at a crate's edge. The online one: OnlineArenaViewTests.
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core.Rules.Combat;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.Game.Tests
{
    public class MuzzleCoverTests : ArenaFightFixture
    {
        GameObject crate;

        [TearDown]
        public void RemoveTheCrate()
        {
            if (crate != null)
                Object.DestroyImmediate(crate);
        }

        /// A small crate before the player's muzzle, on the way to what the crosshair is on; the crosshair's own line goes past it.
        void CrateBeforeTheGun(Player p)
        {
            p.ShotRay(out Vector3 eye, out Vector3 along);
            Assert.That(Physics.Raycast(eye, along, out RaycastHit end, 120f, Layers.CamMask, QueryTriggerInteraction.Ignore), "a wall ahead");
            Vector3 muzzle = p.MuzzlePosition();
            crate = new GameObject("MuzzleCoverTests crate") { layer = Layers.World };
            crate.transform.position = muzzle + (end.point - muzzle).normalized * 0.5f;
            var box = crate.AddComponent<BoxCollider>();
            box.size = Vector3.one * 0.08f;
            Physics.SyncTransforms();
            Assert.That(box.Raycast(new Ray(eye, along), out _, 120f), Is.False, "the crosshair sees past it");
        }

        static int TicksUntil(Player p, bool blocked)
        {
            int n = 0;
            while (p.CrosshairBlocked != blocked && n < 60)
            {
                p.Tick();
                n++;
            }
            return n;
        }

        Player Ready()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            arena.Bot.Place(map.SpawnA - Vector3.right * 3f);       // (behind him)
            for (int i = 0; i < 20; i++)
                p.Tick();
            return p;
        }

        [Test]
        public void ACrateBeforeTheGunIsToldATenthOfASecondLaterWithItsPlace()
        {
            Player p = Ready();
            Assert.That(p.CrosshairBlocked, Is.False, "the gun sees what the crosshair is on");
            CrateBeforeTheGun(p);
            Assert.That(TicksUntil(p, true), Is.InRange(6, 14), "two looks");
            Assert.That(Vector3.Distance(p.CrosshairBlockedAt, crate.transform.position), Is.LessThan(0.1f));
            Assert.That(p.Ammo, Is.EqualTo(30));
            Object.DestroyImmediate(crate);
            Physics.SyncTransforms();
            Assert.That(TicksUntil(p, false), Is.InRange(1, 14), "and free again");
        }

        [Test]
        public void NothingIsToldWhileTheGunCannotFireOrTheFistsAreOut()
        {
            Player p = Ready();
            CrateBeforeTheGun(p);
            Assert.That(TicksUntil(p, true), Is.LessThan(20));
            p.UseGrenade();
            p.Tick();
            Assert.That(p.CrosshairBlocked, Is.False, "a grenade in hand");
            p.PutAwayItem();
            Assert.That(TicksUntil(p, true), Is.LessThan(20));
            p.SelectWeapon(Weapons.FISTS);
            p.Tick();
            Assert.That(p.CrosshairBlocked, Is.False, "the fists");
        }

        [Test]
        public void ManyLooksAllocateNothing()
        {
            var cover = new MuzzleCover();
            cover.Tick(0.1, Vector3.up, Vector3.forward, Vector3.up, 60f, float.PositiveInfinity);
            Assert.That(() =>
            {
                for (int i = 0; i < 100; i++)
                    cover.Tick(0.05, Vector3.up, Vector3.forward, Vector3.up, 60f, 5f);
            }, Is.Not.AllocatingGCMemory());
        }
    }
}
