// Looks lane, tests only (EditMode, WolfArena.Game.Tests): the softness of the map's sun shadow (Game/World/SunShadow.cs)
// follows the graphics level as map_builder.gd apply_quality's directional_soft_shadow_filter_set_quality does: SOFT_LOW,
// SOFT_MEDIUM on EXTREME (Unity's own: there only on a phone that holds EXTREME's big shadow map). (The levels' URP assets:
// ProjectSetupTests; the match's own sun: FarFightersSceneTests.)
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class SunShadowTests
    {
        [TearDown]
        public void ThisDeviceAgain() => ThisPhone.AskTheDevice();

        [TestCase(true, 7400, "Adreno (TM) 740", true)]
        [TestCase(true, 3700, "Adreno (TM) 740", false)]           // a strong chip with 4 GB
        [TestCase(true, 7400, "Mali-G57 MC2", false)]              // memory to spare and a middle chip
        [TestCase(true, 3700, "PowerVR Rogue GE8320", false)]
        [TestCase(false, 0, "", true)]                             // a computer
        public void TheSunsShadowGetsTheFinerFilterOnExtreme(bool mobile, int memoryMb, string gpu, bool big)
        {
            ThisPhone.Mobile = () => mobile;
            ThisPhone.MemoryMb = () => memoryMb;
            ThisPhone.Gpu = () => gpu;
            Assert.That(ThisPhone.HoldsTheBigShadow(), Is.EqualTo(big));
            var go = new GameObject("Sun", typeof(Light));
            try
            {
                var sun = go.GetComponent<Light>();
                foreach (int g in new[] { 3, 1, 2, 0, 3 })
                {
                    SunShadow.SetFilter(sun, g);
                    var data = go.GetComponents<UniversalAdditionalLightData>();
                    Assert.That(data, Has.Length.EqualTo(1), "one component, however often the level changes");
                    Assert.That(data[0].softShadowQuality, Is.EqualTo(g == 3 && big ? SoftShadowQuality.Medium : SoftShadowQuality.Low),
                        "level " + g);
                }
                Assert.DoesNotThrow(() => SunShadow.SetFilter(null, 1), "a map without a sun");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
