// GRect2, Godot 4.7.2's Rect2: has_area() on the sizes Godot treats as no area (zero, -0.0, negative, NaN on either
// side) and as an area (tiny, infinite), grow() and has_point() at the edges, the constructors, and == as Godot's
// beside Equals as C#'s. Godot's own answers for has_area() on these sizes are Goldens/Rules/round_rules.json's
// zone_start_for rows (WolfArena.Core.Rules.Tests' RoundRulesGoldenTests): a rect without an area gives the fallback
// there; for grow(1.0).has_point() they are arena_rules.json's zone_final_for rows (ArenaRulesGoldenTests), whose
// obstacles' grown edges lie exactly on the spot tried.
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GRect2Tests
    {
        [Test]
        public void HasAreaOnlyWhenBothSidesArePositive()
        {
            Assert.That(new GRect2(-27.6f, -15.6f, 55.2f, 31.2f).HasArea(), Is.True);
            Assert.That(new GRect2(0f, 0f, 1e-45f, 1f).HasArea(), Is.True, "the smallest float32 is a side");
            Assert.That(new GRect2(0f, 0f, float.PositiveInfinity, 1f).HasArea(), Is.True);
            Assert.That(new GRect2().HasArea(), Is.False, "Rect2(): no area");
            Assert.That(new GRect2(0f, 0f, 0f, 5f).HasArea(), Is.False);
            Assert.That(new GRect2(0f, 0f, 5f, 0f).HasArea(), Is.False);
            Assert.That(new GRect2(0f, 0f, -0f, 5f).HasArea(), Is.False);
            Assert.That(new GRect2(0f, 0f, -5f, 5f).HasArea(), Is.False, "a negative size is no area");
            Assert.That(new GRect2(0f, 0f, 5f, -5f).HasArea(), Is.False);
            Assert.That(new GRect2(0f, 0f, float.NaN, 1f).HasArea(), Is.False);
            Assert.That(new GRect2(0f, 0f, 1f, float.NaN).HasArea(), Is.False);
            Assert.That(new GRect2(float.NaN, float.NegativeInfinity, 3f, 4f).HasArea(), Is.True, "the position does not count");
        }

        [Test]
        public void GrowAndHasPointAreGodots()
        {
            var r = new GRect2(1f, 2f, 3f, 4f);
            Assert.That(r.Grow(1f) == new GRect2(0f, 1f, 5f, 6f), Is.True, "grow(1): one more on every side");
            Assert.That(r.Grow(-0.5f) == new GRect2(1.5f, 2.5f, 2f, 3f), Is.True, "a negative amount shrinks it");
            Assert.That(r.HasPoint(new GVec2(1f, 2f)), Is.True, "the start corner is inside");
            Assert.That(r.HasPoint(new GVec2(4f, 3f)), Is.False, "the end edge is outside (x)");
            Assert.That(r.HasPoint(new GVec2(2f, 6f)), Is.False, "the end edge is outside (y)");
            Assert.That(r.HasPoint(new GVec2(3.99999976f, 5.99999952f)), Is.True, "the floats just before the end are inside");
            Assert.That(r.HasPoint(new GVec2(0.99999994f, 3f)), Is.False, "the float just before the start is outside");
            Assert.That(r.HasPoint(new GVec2(float.NaN, 3f)) && r.HasPoint(new GVec2(2f, float.NaN)), Is.True,
                "a NaN fails no comparison, so it is inside");
            Assert.That(new GRect2(0f, 0f, -2f, 2f).HasPoint(new GVec2(-1f, 1f)), Is.False, "a negative size holds nothing");
            // the end is position + size in float32: 16777216 + 1 rounds back to 16777216, so nothing is inside
            Assert.That(new GRect2(16777216f, 0f, 1f, 1f).HasPoint(new GVec2(16777216f, 0.5f)), Is.False,
                "the end is summed in float32");
        }

        [Test]
        public void TheConstructorsAgree()
        {
            var a = new GRect2(1.5f, -2f, 3f, 4.25f);
            var b = new GRect2(new GVec2(1.5f, -2f), new GVec2(3f, 4.25f));
            Assert.That(a.position, Is.EqualTo(new GVec2(1.5f, -2f)));
            Assert.That(a.size, Is.EqualTo(new GVec2(3f, 4.25f)));
            Assert.That(a == b && a.Equals(b) && a.GetHashCode() == b.GetHashCode(), Is.True);
            Assert.That(new GRect2().position == GVec2.ZERO && new GRect2().size == GVec2.ZERO, Is.True);
        }

        [Test]
        public void EqualityIsGodotsAndEqualsIsCSharps()
        {
            var zero = new GRect2(0f, 0f, 1f, 1f);
            var negZero = new GRect2(-0f, 0f, 1f, 1f);
            Assert.That(zero == negZero, Is.True, "Godot: 0.0 == -0.0");
            Assert.That(zero != new GRect2(0f, 0f, 1f, 2f), Is.True);
            var nan = new GRect2(float.NaN, 0f, 1f, 1f);
            var sameNan = new GRect2(float.NaN, 0f, 1f, 1f);
            Assert.That(nan == sameNan, Is.False, "Godot: a NaN is never equal");
            Assert.That(nan.Equals(sameNan), Is.True, "C#: Equals finds a NaN equal to a NaN (a dictionary key)");
        }
    }
}
