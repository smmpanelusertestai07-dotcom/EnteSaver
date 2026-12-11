// Combat lane: StandInSkeleton against Goldens/Combat/combat.json "skeleton" (the Godot game's Player in each stance,
// make_combat.gd): every hit zone's place, axis, shape and size, the muzzle, the head's up, and head_position() /
// chest_position() as the head's and the chest's zones.
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using static WolfArena.Core.Rules.Tests.CombatGolden;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class StandInSkeletonTests
    {
        const float EPS = 2e-6f;

        static void Near(GVec3 got, GVec3 want, string what)
        {
            Assert.That(got.x, Is.EqualTo(want.x).Within(EPS), what + " x");
            Assert.That(got.y, Is.EqualTo(want.y).Within(EPS), what + " y");
            Assert.That(got.z, Is.EqualTo(want.z).Within(EPS), what + " z");
        }

        [TestCase(Stance.Stand)]
        [TestCase(Stance.Crouch)]
        [TestCase(Stance.Prone)]
        public void TheZonesOfAStanceAreGodots(Stance stance)
        {
            var golden = Obj(Obj(Section("skeleton")["stances"])[((int)stance).ToString(CultureInfo.InvariantCulture)]);
            Assert.That(B(golden["on_floor"]), Is.True);
            Assert.That(D(golden["aim_yaw"]), Is.EqualTo(0.0));
            GVec3 feet = V3(golden["position"]);
            var zones = Obj(golden["zones"]);
            Assert.That(zones.Count, Is.EqualTo(FighterRules.HITBOX_DEFS.Count));
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
            {
                HitboxDef h = FighterRules.HITBOX_DEFS[i];
                var z = Obj(zones[h.Key]);
                StandInSkeleton.Zone(stance, i, out GVec3 centre, out GVec3 axis, out float radius, out float height);
                Assert.That(S(z["zone"]), Is.EqualTo(h.Zone), h.Key);
                Assert.That(S(z["shape"]), Is.EqualTo(h.Sphere ? "sphere" : "capsule"), h.Key);
                Near(centre + feet, V3(z["centre"]), h.Key + " centre");
                Near(axis, V3(z["axis"]), h.Key + " axis");
                Assert.That(radius, Is.EqualTo(F(z["radius"])), h.Key + " radius");
                Assert.That((double)radius, Is.EqualTo(h.Radius).Within(1e-7), h.Key + " radius is HITBOX_DEFS'");
                if (h.Sphere)
                    Assert.That(height, Is.EqualTo(0f), h.Key);
                else
                    Assert.That(height, Is.EqualTo(F(z["height"])), h.Key + " height");
            }
            Near(StandInSkeleton.Muzzle(stance) + feet, V3(golden["muzzle"]), "muzzle");
            Near(StandInSkeleton.HeadUp(stance), V3(golden["head_up"]), "head_up");
            StandInSkeleton.Zone(stance, 0, out GVec3 head, out _, out _, out _);
            StandInSkeleton.Zone(stance, 2, out GVec3 chest, out _, out _, out _);
            Near(head + feet, V3(golden["head_position"]), "head_position");
            Near(chest + feet, V3(golden["chest_position"]), "chest_position");
        }
    }
}
