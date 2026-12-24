// The light in a look's clothes (Core.Rules Looks, LookInfo.Glow; Character.shader, the branch of _EmissionEnergy;
// CharacterModel.Look.cs): whole in the lobby, in a match the same small part of it for every look and for both sides, and
// gone well before the far end of the hall, so that nobody is easier or harder to see for what he wears. A look without light
// has the shader's numbers at nothing, and the light is no variant of the shader: such a look is drawn as it was before there
// was any.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class LookLightTests
    {
        const string NightAlpha = CharacterBundles.LEGENDARY_ID;

        GameObject parent;

        [SetUp]
        public void SetUp() => parent = new GameObject(nameof(LookLightTests));

        [TearDown]
        public void TearDown()
        {
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            Object.DestroyImmediate(parent);
        }

        // the looks with a light in their clothes: ours, and NIGHT ALPHA, whose picture has the colours in it
        static List<string> Lit() => Looks.All.Where(l => l.Glow != null || l.Id == NightAlpha).Select(l => l.Id).ToList();

        static Material Surface(CharacterModel m) => m.BodyRenderer.sharedMaterials[0];

        [Test]
        public void InAMatchTheLightIsTheSameSmallPartForAllAndEndsBeforeTheHallDoes()
        {
            Assert.That(CharacterModel.MATCH_GLOW, Is.EqualTo(0.4f));
            Assert.That(CharacterModel.GLOW_OFF_M, Is.EqualTo(40f));
            foreach (string id in Lit())
            {
                CharacterModel m = CharacterModel.Create(parent.transform, id);
                m.SetGlow(true);
                Material lobby = Surface(m);
                float whole = lobby.GetFloat("_EmissionEnergy");
                Vector4 bands = lobby.GetVector("_EmissionBand");
                Assert.That(whole, Is.GreaterThan(0f), id + ": lit in the lobby");
                Assert.That(lobby.GetTexture("_EmissionMap"), Is.Not.Null, id + ": its picture");
                Assert.That(bands.w, Is.EqualTo(0f), id + ": in the lobby it never ends");
                var sides = new List<Material>();
                foreach (bool enemy in new[] { true, false })
                {
                    m.SetOutline(enemy);
                    Material match = Surface(m);
                    sides.Add(match);
                    Assert.That(match.GetFloat("_EmissionEnergy"), Is.EqualTo(whole * 0.4f).Within(1e-6f), id + (enemy ? ", the other side" : ", one's own side"));
                    Vector4 b = match.GetVector("_EmissionBand");
                    Assert.That(new Vector3(b.x, b.y, b.z), Is.EqualTo(new Vector3(bands.x, bands.y, bands.z)), id + ": the same bands");
                    // Character.shader: x saturate(8 - metres x _EmissionBand.w): whole to 35 m, out at 40 m
                    float At(float metres) => Mathf.Clamp01(8f - metres * b.w);
                    Assert.That(At(35f), Is.EqualTo(1f).Within(1e-4f), id);
                    Assert.That(At(37.5f), Is.EqualTo(0.5f).Within(1e-4f), id);
                    Assert.That(At(40f), Is.EqualTo(0f).Within(1e-4f), id);
                }
                Assert.That(sides[0].GetVector("_EmissionTint"), Is.EqualTo(sides[1].GetVector("_EmissionTint")), id + ": one colour for both sides");
                m.SetGlow(false);
                Assert.That(Surface(m).GetFloat("_EmissionEnergy"), Is.EqualTo(0f), id + ": out on LOW");
                Assert.That(Surface(m).GetTexture("_EmissionMap"), Is.Null, id + ": and its picture not loaded for it");
            }
        }

        [Test]
        public void ItHasTheTablesColourAndBands()
        {
            foreach (LookInfo l in Looks.All)
            {
                if (l.Glow == null)
                    continue;
                CharacterModel m = CharacterModel.Create(parent.transform, l.Id);
                m.SetGlow(true);
                Material lobby = Surface(m);
                Assert.That(lobby.GetTexture("_EmissionMap").name, Is.EqualTo(l.Body + "_glow"), l.Id);
                Assert.That(lobby.GetFloat("_EmissionEnergy"), Is.EqualTo(l.Glow.Energy), l.Id);
                Assert.That((Vector3)lobby.GetVector("_EmissionTint"), Is.EqualTo(new Vector3(l.Glow.Color.r, l.Glow.Color.g, l.Glow.Color.b)), l.Id);
                Assert.That((Vector3)lobby.GetVector("_EmissionBand"), Is.EqualTo(new Vector3(l.Glow.Bands, l.Glow.Speed, l.Glow.Depth)), l.Id);
            }
            CharacterModel wolf = CharacterModel.Create(parent.transform, NightAlpha);
            wolf.SetGlow(true);
            Assert.That(Surface(wolf).GetVector("_EmissionTint"), Is.EqualTo(Vector4.one), "NIGHT ALPHA's picture has its own colours");
            Assert.That((Vector3)Surface(wolf).GetVector("_EmissionBand"), Is.EqualTo(Vector3.zero), "and no bands");
        }

        [Test]
        public void ALookWithoutLightHasNoneOfIt()
        {
            List<string> lit = Lit();
            foreach (LookInfo l in Looks.All)
            {
                if (lit.Contains(l.Id))
                    continue;
                CharacterModel m = CharacterModel.Create(parent.transform, l.Id);
                foreach (int side in new[] { 0, 1, 2 })
                {
                    if (side > 0)
                        m.SetOutline(side == 1);
                    m.SetGlow(true);
                    foreach (Material s in m.BodyRenderer.sharedMaterials)
                    {
                        if (!s.HasProperty("_EmissionEnergy"))
                            continue;                   // (the outline's hull)
                        Assert.That(s.GetFloat("_EmissionEnergy"), Is.EqualTo(0f), l.Id + " " + s.name);
                        Assert.That(s.GetTexture("_EmissionMap"), Is.Null, l.Id + " " + s.name);
                    }
                }
            }
        }

        /// The light is a branch of the one program, never a program of its own: no phone makes or holds one more for it.
        [Test]
        public void TheLightIsNoVariantOfTheShader()
        {
            string[] words = MapMaterials.LoadShader(CharacterModel.SurfaceShader).keywordSpace.keywordNames;
            Array.Sort(words, StringComparer.Ordinal);
            TestContext.WriteLine(string.Join(" ", words));
            Assert.That(words, Has.None.Contain("EMISSION").And.None.Contain("GLOW"));
            foreach (string id in Lit())
            {
                CharacterModel m = CharacterModel.Create(parent.transform, id);
                m.SetGlow(false);
                LocalKeyword[] dark = Surface(m).enabledKeywords;
                m.SetGlow(true);
                Assert.That(Surface(m).enabledKeywords, Is.EqualTo(dark), id);
            }
        }
    }
}
