// Looks lane: one's own man as a chalk drawing (CharacterModel.Chalk.cs, Shaders/Resources/OwnChalk.shader): what is drawn of
// him, his gun, the gun on his back and the kit in his hand, in which order, and that he is whole again afterwards, with the
// materials he had. (The picture itself: no test's Editor draws one; it was looked at in the app's own pictures.)
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class OwnChalkTests
    {
        GameObject parent;
        readonly List<CharacterModel> models = new List<CharacterModel>();

        [SetUp]
        public void MakeTheParent()
        {
            parent = new GameObject("OwnChalkTests");
        }

        [TearDown]
        public void RemoveAll()
        {
            foreach (CharacterModel m in models)
                if (m != null)
                    m.ReleaseGraph();
            models.Clear();
            Object.DestroyImmediate(parent);
        }

        CharacterModel Make(string bundle, string gun = "weapon_ar")
        {
            CharacterModel m = CharacterModel.Create(parent.transform, bundle);
            Assert.That(m, Is.Not.Null);
            models.Add(m);
            m.EquipWeapon(gun);
            m.SetOutline(false);
            return m;
        }

        static long Triangles(Mesh mesh, int surfaces)
        {
            long n = 0;
            for (int s = 0; s < surfaces; s++)
                n += mesh.GetIndexCount(s);
            return n / 3;
        }

        // every renderer of him but the body
        static List<Renderer> Things(CharacterModel m)
        {
            var all = new List<Renderer>(m.GetComponentsInChildren<Renderer>(true));
            all.Remove(m.BodyRenderer);
            return all;
        }

        [Test]
        public void HeAndHisGunAreDrawnTwice_TheirNearestSurfaceFirst([Values("default", "wolf", "neon")] string bundle)
        {
            CharacterModel m = Make(bundle);
            SkinnedMeshRenderer body = m.BodyRenderer;
            Mesh whole = body.sharedMesh;
            Material[] own = body.sharedMaterials;
            var things = Things(m);
            Assert.That(things, Is.Not.Empty, "his gun");
            var their = things.ConvertAll(r => r.sharedMaterials);
            m.SetChalk(false, 0f);
            Assert.That(m.IsChalk, Is.False);
            Assert.That(body.sharedMaterials, Is.EqualTo(own), "whole: nothing changes");

            m.SetChalk(true, 0f);
            Assert.That(m.IsChalk, Is.True);
            Assert.That(body.sharedMesh.subMeshCount, Is.EqualTo(1), "his surfaces as one");
            Assert.That(Triangles(body.sharedMesh, 1), Is.EqualTo(Triangles(whole, own.Length)), "all of them");
            Assert.That(body.sharedMesh.vertexCount, Is.EqualTo(whole.vertexCount));
            Assert.That(body.sharedMesh.bindposes, Has.Length.EqualTo(whole.bindposes.Length), "on the same bones");
            Material[] two = body.sharedMaterials;
            Assert.That(two, Has.Length.EqualTo(2), "two draws for him");
            Assert.That(two[0].renderQueue, Is.GreaterThan((int)RenderQueue.Transparent + 2), "after what is seen through him");
            Assert.That(two[1].renderQueue, Is.GreaterThan(two[0].renderQueue), "everybody's depth before anybody's chalk");
            Assert.That(two[0].GetShaderPassEnabled("SRPDefaultUnlit"), Is.True);
            Assert.That(two[0].GetShaderPassEnabled("UniversalForward"), Is.False, "the first draws no colour");
            Assert.That(two[0].GetShaderPassEnabled("ShadowCaster"), Is.True, "his shadow stays");
            Assert.That(two[1].GetShaderPassEnabled("SRPDefaultUnlit"), Is.False);
            Assert.That(two[1].GetShaderPassEnabled("UniversalForward"), Is.True);
            Assert.That(two[1].GetShaderPassEnabled("ShadowCaster"), Is.False, "one shadow");
            foreach (Renderer r in things)
                Assert.That(r.sharedMaterials, Is.EqualTo(two), r.name + ": drawn as he is");

            m.SetChalk(false, 0f);
            Assert.That(body.sharedMesh, Is.SameAs(whole));
            Assert.That(body.sharedMaterials, Is.EqualTo(own));
            for (int i = 0; i < things.Count; i++)
                Assert.That(things[i].sharedMaterials, Is.EqualTo(their[i]), things[i].name + ": its own again");
        }

        [Test]
        public void AnotherGunOrOutfitTakenMeanwhileIsDrawnSoToo()
        {
            CharacterModel m = Make("default");
            m.SetChalk(true, 0.5f);
            Material[] two = m.BodyRenderer.sharedMaterials;
            m.EquipWeapon("weapon_sg");
            m.ApplyBundle("neon");
            Assert.That(m.BodyRenderer.sharedMaterials, Is.Not.EqualTo(two), "dressed anew: whole");
            m.SetChalk(true, 0.5f);
            Assert.That(m.BodyRenderer.sharedMaterials, Is.EqualTo(two), "the next picture: chalk again");
            Assert.That(m.BodyRenderer.sharedMesh.subMeshCount, Is.EqualTo(1));
            List<Renderer> things = Things(m).FindAll(r => r.gameObject.activeInHierarchy);
            Assert.That(things, Is.Not.Empty);
            foreach (Renderer r in things)
                Assert.That(r.sharedMaterials, Is.EqualTo(two), r.name);
            m.SetChalk(false, 0f);
            foreach (Renderer r in things)
                Assert.That(r.sharedMaterials, Has.None.EqualTo(two[0]), r.name + ": its own");
        }

        [Test]
        public void TheKitInHisHandIsDrawnSoToo()
        {
            CharacterModel m = Make("default");
            m.PlayHeal(true);
            m.SetChalk(true, 0f);
            Renderer kit = Things(m).Find(r => r.sharedMaterials.Length > 1 && r.GetComponent<MeshFilter>().sharedMesh.subMeshCount > 1);
            Assert.That(kit, Is.Not.Null, "the kit is in his hand");
            foreach (Material part in kit.sharedMaterials)
                Assert.That(part.GetShaderPassEnabled("UniversalForwardOnly"), Is.True, "each of its surfaces, once");
        }

        [Test]
        public void OnceMadeAPictureOfHimAllocatesNothing()
        {
            CharacterModel m = Make("default");
            for (int i = 0; i < 4; i++)
                m.SetChalk(i % 2 == 0, 0.3f * i);
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 20; i++)
                    m.SetChalk(i % 10 < 5, i * 0.05f);
            }, "whole and chalk by turns");
        }
    }
}
