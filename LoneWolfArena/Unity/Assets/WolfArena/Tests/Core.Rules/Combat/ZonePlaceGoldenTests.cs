// Lane sp-zones: fighter.gd _update_hitboxes and _build_hitboxes (FighterRules.PlaceZone, ZoneHeight) against the Godot
// game's own zones: Goldens/Combat/zones.json (make_zones.gd: a Bot's model in 14 poses, standing, crouched and lying,
// still, running, sprinting, in the air, turned and reloading; the bones it read and the zones _update_hitboxes put on
// them) and combat.json's skeleton (make_combat.gd: the Player in each stance at main 041233d, the stand-in skeleton's
// source). ZonePlaceTests: the rule's edges (typed by hand).
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using static WolfArena.Core.Rules.Tests.CombatGolden;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class ZonePlaceGoldenTests
    {
        const float EPS = 2e-6f;

        static GDict Zones() => Load(ZonesFile, false);

        static void Near(GVec3 got, GVec3 want, string what)
        {
            Assert.That(got.x, Is.EqualTo(want.x).Within(EPS), what + " x");
            Assert.That(got.y, Is.EqualTo(want.y).Within(EPS), what + " y");
            Assert.That(got.z, Is.EqualTo(want.z).Within(EPS), what + " z");
        }

        static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        [Test]
        public void TheGoldenHoldsFighterGdsZones()
        {
            GDict defs = Obj(Zones()["defs"]);
            Assert.That(D(defs["head_radius"]), Is.EqualTo(FighterRules.HEAD_RADIUS));
            Assert.That(D(defs["head_lift"]), Is.EqualTo(FighterRules.HEAD_LIFT));
            List<object> rows = List(defs["rows"]);
            Assert.That(rows.Count, Is.EqualTo(FighterRules.HITBOX_DEFS.Count), "HITBOX_DEFS' entries");
            for (int i = 0; i < rows.Count; i++)
            {
                List<object> r = List(rows[i]);
                HitboxDef h = FighterRules.HITBOX_DEFS[i];
                Assert.That(S(r[0]), Is.EqualTo(h.Key), "entry " + GStr.Num(i) + "'s key (in Godot's order)");
                Assert.That(S(r[1]), Is.EqualTo(h.Zone), h.Key + " zone");
                Assert.That(S(r[2]), Is.EqualTo(h.BoneA), h.Key + " bone A");
                Assert.That(S(r[3]), Is.EqualTo(h.BoneB), h.Key + " bone B");
                Assert.That(D(r[4]), Is.EqualTo(h.Radius), h.Key + " radius");
                Assert.That(D(r[5]), Is.EqualTo(h.Extend), h.Key + " extension");
            }
        }

        // _build_hitboxes: each capsule sized once on the bones of the model as setup_fighter left it
        [Test]
        public void TheCapsulesAreSizedOnTheBonesTheZonesWereBuiltOn()
        {
            GDict built = Obj(Zones()["built"]);
            GDict bones = Obj(built["bones"]);
            GDict heights = Obj(built["heights"]);
            foreach (HitboxDef h in FighterRules.HITBOX_DEFS)
            {
                if (h.Sphere)
                {
                    Assert.That(D(heights[h.Key]), Is.EqualTo(0.0), h.Key + ": a sphere");
                    continue;
                }
                float dist = V3(bones[h.BoneA]).DistanceTo(V3(bones[h.BoneB]));
                Assert.That(FighterRules.ZoneHeight(h, dist), Is.EqualTo(F(heights[h.Key])), h.Key + " height");
            }
        }

        static IEnumerable<string> CaseIds()
        {
            foreach (object c in List(Zones()["cases"]))
                yield return S(Obj(c)["id"]);
        }

        static GDict Case(string id)
        {
            foreach (object c in List(Zones()["cases"]))
                if (S(Obj(c)["id"]) == id)
                    return Obj(c);
            Assert.Fail("no case " + id + " in " + ZonesFile);
            return null;
        }

        // _update_hitboxes: every zone where the rule puts it on the bones of the pose (the capsules keep their built size)
        [TestCaseSource(nameof(CaseIds))]
        public void EveryZoneSitsOnItsBonesInThePose(string id)
        {
            GDict c = Case(id);
            GDict heights = Obj(Obj(Zones()["built"])["heights"]);
            List<object> rows = List(c["rows"]);
            Assert.That(rows.Count, Is.GreaterThan(0), id + ": its rows");
            foreach (object o in rows)
            {
                GDict row = Obj(o);
                string at = id + " frame " + GStr.Num(I(row["frame"]));
                GDict bones = Obj(row["bones"]);
                GDict zones = Obj(row["zones"]);
                GVec3 headUp = V3(row["head_up"]);
                Assert.That(zones.Count, Is.EqualTo(FighterRules.HITBOX_DEFS.Count), at);
                foreach (HitboxDef h in FighterRules.HITBOX_DEFS)
                {
                    GDict z = Obj(zones[h.Key]);
                    GVec3 a = V3(bones[h.BoneA]);
                    GVec3 b = h.Sphere ? a : V3(bones[h.BoneB]);
                    bool turned = FighterRules.PlaceZone(h, a, b, headUp, out GVec3 centre, out GVec3 axis);
                    Assert.That(S(z["zone"]), Is.EqualTo(h.Zone), at + " " + h.Key);
                    Assert.That(S(z["shape"]), Is.EqualTo(h.Sphere ? "sphere" : "capsule"), at + " " + h.Key);
                    Near(centre, V3(z["centre"]), at + " " + h.Key + " centre");
                    Assert.That(turned, Is.EqualTo(!h.Sphere), at + " " + h.Key + ": a capsule turns along its bones");
                    if (turned)
                        Near(axis, V3(z["axis"]), at + " " + h.Key + " axis");
                    Assert.That(F(z["radius"]), Is.EqualTo((float)h.Radius), at + " " + h.Key + " radius");
                    if (!h.Sphere)
                        Assert.That(F(z["height"]), Is.EqualTo(F(heights[h.Key])), at + " " + h.Key + ": the height it was built with");
                }
                Near(V3(row["head_position"]), V3(Obj(zones["head"])["centre"]), at + " head_position() is the head's zone");
                Near(V3(row["chest_position"]), V3(Obj(zones["chest"])["centre"]), at + " chest_position() is the chest's zone");
            }
        }

        // The poses differ where the zones should follow the drawn body: the head's zone moves with the head
        [Test]
        public void TheHeadsZoneFollowsTheDrawnBody()
        {
            GVec3 Head(string id)
            {
                List<object> rows = List(Case(id)["rows"]);
                return V3(Obj(Obj(Obj(rows[rows.Count - 1])["zones"])["head"])["centre"]);
            }
            GVec3 stand = Head("stand_idle"), crouch = Head("crouch_idle"), prone = Head("prone_idle");
            Assert.That(stand.y, Is.GreaterThan(1.5f), "standing: " + Num(stand.y));
            Assert.That(crouch.y, Is.InRange(1.0f, 1.35f), "crouched: " + Num(crouch.y));
            Assert.That(prone.y, Is.LessThan(0.5f), "lying: " + Num(prone.y));
            // a run's frames move the head (the run's bob and sway)
            List<object> run = List(Case("run_fwd")["rows"]);
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (object o in run)
            {
                float y = V3(Obj(Obj(Obj(o)["zones"])["head"])["centre"]).y;
                lo = System.Math.Min(lo, y);
                hi = System.Math.Max(hi, y);
            }
            Assert.That(hi - lo, Is.GreaterThan(0.005f), "the run's head bob: " + Num(hi - lo) + " m");
        }

        // combat.json's skeleton (the stand-in's source) is the same rule on that game's bones
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void TheStandInSkeletonIsTheRuleOnGodotsIdleBones(int stance)
        {
            var golden = Obj(Obj(Section("skeleton")["stances"])[stance.ToString(CultureInfo.InvariantCulture)]);
            GDict bones = Obj(golden["bones"]);
            GDict zones = Obj(golden["zones"]);
            GVec3 headUp = V3(golden["head_up"]);
            foreach (HitboxDef h in FighterRules.HITBOX_DEFS)
            {
                GDict z = Obj(zones[h.Key]);
                GVec3 a = V3(bones[h.BoneA]);
                GVec3 b = h.Sphere ? a : V3(bones[h.BoneB]);
                if (FighterRules.PlaceZone(h, a, b, headUp, out GVec3 centre, out GVec3 axis))
                    Near(axis, V3(z["axis"]), h.Key + " axis");
                Near(centre, V3(z["centre"]), h.Key + " centre");
            }
        }
    }

    /// <summary>FighterRules.PlaceZone and ZoneHeight at their edges (fighter.gd _update_hitboxes, _build_hitboxes).</summary>
    [TestFixture]
    [Category("Golden")]
    public sealed class ZonePlaceTests
    {
        static HitboxDef Def(string key)
        {
            foreach (HitboxDef h in FighterRules.HITBOX_DEFS)
                if (h.Key == key)
                    return h;
            throw new KeyNotFoundException(key);
        }

        [Test]
        public void TheHeadSitsHeadLiftAlongTheHeadsUpOverTheHeadBone()
        {
            var bone = new GVec3(0.1f, 1.5f, -0.2f);
            var up = new GVec3(0f, 0f, -1f);               // lying on its back, the crown ahead
            Assert.That(FighterRules.PlaceZone(Def("head"), bone, GVec3.ZERO, up, out GVec3 c, out _), Is.False, "a sphere keeps its turn");
            Assert.That(c, Is.EqualTo(bone + up * (float)FighterRules.HEAD_LIFT));
        }

        [Test]
        public void ACapsuleRunsFromBoneAToItsExtensionPastBoneB()
        {
            HitboxDef fore = Def("forearm_r");             // 0.09 m past the hand
            var a = new GVec3(0f, 1f, 0f);
            var b = new GVec3(0.3f, 1f, 0f);
            Assert.That(FighterRules.PlaceZone(fore, a, b, GVec3.UP, out GVec3 c, out GVec3 axis), Is.True);
            Assert.That(axis, Is.EqualTo(new GVec3(1f, 0f, 0f)));
            Assert.That(c.x, Is.EqualTo((0.3f + 0.09f) * 0.5f).Within(1e-6f));
            Assert.That(c.y, Is.EqualTo(1f));
            Assert.That(c.z, Is.EqualTo(0f));
        }

        [Test]
        public void BonesCloserThanAMillimetreLeaveTheZoneOnBoneAWithItsTurn()
        {
            var a = new GVec3(0.2f, 0.9f, 0.1f);
            Assert.That(FighterRules.PlaceZone(Def("hips"), a, a + new GVec3(0.0005f, 0f, 0f), GVec3.UP, out GVec3 c, out GVec3 axis),
                Is.False);
            Assert.That(c, Is.EqualTo(a));
            Assert.That(axis, Is.EqualTo(GVec3.ZERO), "not set");
        }

        [Test]
        public void ACapsulesHeightIsItsBonesDistanceItsExtensionAndBothCaps()
        {
            // the forearm: 0.25 m of bone, 0.09 past the hand, two caps of 0.052
            Assert.That(FighterRules.ZoneHeight(Def("forearm_l"), 0.25f), Is.EqualTo((float)(0.25f + 0.09 + 2.0 * 0.052)));
            Assert.That(FighterRules.ZoneHeight(Def("chest"), 0.06312055f), Is.EqualTo((float)(0.06312055f + 0.0 + 0.36)));
        }
    }
}
