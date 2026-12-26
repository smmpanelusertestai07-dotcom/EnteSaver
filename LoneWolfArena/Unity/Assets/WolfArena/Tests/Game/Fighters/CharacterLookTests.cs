// Chars lane, EditMode: what a character model wears (CharacterModel.Look.cs): an outfit of character.glb baked into one
// mesh on the rig, made once per bundle and shared by every model wearing it, its surfaces made by _fix_materials' rules,
// the enemy outline's hull its last submesh (the skin and outfit triangles); no hand of any look tied to the body or the
// legs; the bodies' maps imported as the Godot game imports them (CharacterImport); and the two shaders compiling for the
// phone (uwrun's Editor has no GPU).
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Game.World;
using Object = UnityEngine.Object;
using ShaderType = UnityEditor.Rendering.ShaderType;

namespace WolfArena.Game.Tests
{
    public class CharacterLookTests
    {
        GameObject parent;
        readonly List<CharacterModel> models = new List<CharacterModel>();

        [SetUp]
        public void MakeTheParent()
        {
            parent = new GameObject("CharacterLookTests");
        }

        [TearDown]
        public void RemoveTheModels()
        {
            foreach (CharacterModel m in models)
                if (m != null)
                    m.ReleaseGraph();
            models.Clear();
            Object.DestroyImmediate(parent);
        }

        CharacterModel Make(string bundle)
        {
            CharacterModel m = CharacterModel.Create(parent.transform, bundle);
            Assert.That(m, Is.Not.Null, "character.glb is in Resources/Art/character");
            models.Add(m);
            return m;
        }

        static Material Named(Material[] mats, string name)
        {
            foreach (Material m in mats)
                if (m.name == name)
                    return m;
            Assert.Fail("no material " + name + " among " + string.Join(", ", Array.ConvertAll(mats, x => x.name)));
            return null;
        }

        /// A gun shows its own colours and is metal in part: bare metal all over has nothing that a match's light falls on, and all
        /// thirteen guns were black shapes. What a GLB says without a picture of its metal (a frag's steel) stays as it is.
        [Test]
        public void AGunHasItsColoursAndIsMetalInPart()
        {
            GameObject[] guns = Resources.LoadAll<GameObject>("Art/weapons");
            Assert.That(guns.Length, Is.EqualTo(13));
            foreach (GameObject src in guns)
            {
                GameObject gun = Object.Instantiate(src, parent.transform);
                Renderer[] parts = gun.GetComponentsInChildren<Renderer>(true);
                Assert.That(parts, Is.Not.Empty, src.name);
                foreach (Renderer r in parts)
                {
                    CharacterModel.OwnMaterials(r);
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.That(m.GetTexture("_BaseMap"), Is.Not.Null, src.name + ": its colours");
                        Assert.That(m.GetFloat("_Metallic"), Is.EqualTo(CharacterModel.GUN_METALLIC).Within(1e-6f), src.name);
                        Assert.That(m.GetFloat("_Roughness"), Is.EqualTo(CharacterModel.GUN_ROUGHNESS).Within(1e-6f), src.name);
                    }
                }
            }
        }

        [Test]
        public void AnOutfitIsOneMeshOnTheRigMadeOncePerBundle()
        {
            CharacterModel a = Make("neon"), b = Make("neon");
            SkinnedMeshRenderer ra = a.BodyRenderer, rb = b.BodyRenderer;
            Assert.That(a.GetComponentsInChildren<SkinnedMeshRenderer>(true), Has.Length.EqualTo(1), "one renderer");
            Assert.That(ra.sharedMesh, Is.SameAs(rb.sharedMesh), "baked once, shared");
            Assert.That(ra.sharedMaterials, Is.EqualTo(rb.sharedMaterials), "one material set");
            Assert.That(ra.bones[0], Is.Not.SameAs(rb.bones[0]), "each on its own rig");
            Assert.That(ra.bones, Has.None.Null, "every joint found on the rig");
            Assert.That(a.Shows("Outfit_neon_Jacket") && a.Shows("Outfit_neon_Mask"), Is.True, "NEON's pieces");
            Assert.That(a.Shows("Outfit_default_Top"), Is.False, "not ROOKIE's");
            a.SetOutline(true);
            Assert.That(ra.sharedMaterials[0], Is.Not.SameAs(rb.sharedMaterials[0]), "an outlined set of its own");
            Assert.That(ra.sharedMaterials, Has.Length.EqualTo(ra.sharedMesh.subMeshCount), "the hull's submesh drawn");
            Assert.That(ra.sharedMaterials[ra.sharedMaterials.Length - 1], Is.SameAs(CharacterModel.OutlineMaterial()));
            a.SetOutline(false);
            b.SetOutline(false);
            Assert.That(ra.sharedMaterials, Is.EqualTo(rb.sharedMaterials), "one's own side: a shared set again");
            a.SetVisible(false);
            Assert.That(ra.enabled, Is.False, "visible = false");
            a.SetVisible(true);
            Assert.That(ra.enabled, Is.True);
        }

        static Vector4 Edge(Material m) => m.GetVector("_Edge");

        static void HasEdge(CharacterModel m, Color colour, string who)
        {
            Vector3 linear = MapLook.SrgbToLinear(new Vector3(colour.r, colour.g, colour.b));
            Material[] worn = m.BodyRenderer.sharedMaterials;
            int own = worn.Length - (m.Outlined && worn[worn.Length - 1] == CharacterModel.OutlineMaterial() ? 1 : 0);
            Assert.That(own, Is.GreaterThan(0), who);
            for (int i = 0; i < own; i++)
                Assert.That(Edge(worn[i]), Is.EqualTo(new Vector4(linear.x, linear.y, linear.z, 1f)), who + ": " + worn[i].name);
        }

        /// In a match one's own side's edge is lit in its colour, in the character's pieces or in a body of its own:
        /// teal on one's own; an enemy has none, with the line and without it (the line is all that marks him), nor has a man in the
        /// lobby, where nobody has a side.
        [Test]
        public void OnlyOnesOwnSideHasALightOnItsEdge()
        {
            foreach (string bundle in new[] { "default", "wolf" })
            {
                CharacterModel enemy = Make(bundle), own = Make(bundle), mate = Make(bundle), lobby = Make(bundle);
                enemy.SetOutline(true);
                own.SetOutline(false);
                mate.SetOutline(false);
                Assert.That((enemy.Side, own.Side, lobby.Side), Is.EqualTo((FighterSide.Enemy, FighterSide.Own, FighterSide.None)), bundle);
                Assert.That((enemy.Outlined, own.Outlined, lobby.Outlined), Is.EqualTo((true, false, false)), bundle);
                foreach (Material m in enemy.BodyRenderer.sharedMaterials)
                    Assert.That(m == CharacterModel.OutlineMaterial() || Edge(m) == Vector4.zero, Is.True, bundle + ", an enemy: " + m.name);
                HasEdge(own, CharacterModel.EDGE_OWN, bundle + ", the player");
                Assert.That(mate.BodyRenderer.sharedMaterials, Is.EqualTo(own.BodyRenderer.sharedMaterials), bundle + ": one set a side");
                foreach (Material m in lobby.BodyRenderer.sharedMaterials)
                    Assert.That(Edge(m), Is.EqualTo(Vector4.zero), bundle + ", in the lobby: " + m.name);
                enemy.SetOutline(false);
                HasEdge(enemy, CharacterModel.EDGE_OWN, bundle + ", changed to one's own side");
            }
        }

        /// The edge light lies on the rim alone, more on the shoulders than under the arms, and it takes more of a fighter the
        /// farther he is: a twelfth of the rim near, where the clothes' own folds show, 0.6 at 25 m and beyond.
        [Test]
        public void TheEdgeLight_GrowsWithTheDistance()
        {
            Assert.That(CharacterModel.EdgeCover(0f, 1f, 3f), Is.EqualTo(0.08f).Within(1e-5f), "a near fighter's shoulder");
            Assert.That(CharacterModel.EdgeCover(0f, 1f, 25f), Is.EqualTo(0.6f).Within(1e-5f), "a far one's");
            Assert.That(CharacterModel.EdgeCover(0f, 1f, 60f), Is.EqualTo(0.6f).Within(1e-5f), "and no more");
            foreach (float up in new[] { -1f, 0f, 1f })
                foreach (float facing in new[] { 0f, 0.3f, 0.6f, 0.9f })
                {
                    float before = 0f;
                    for (float d = 2f; d <= 30f; d += 1f)
                    {
                        float cover = CharacterModel.EdgeCover(facing, up, d);
                        Assert.That(cover, Is.GreaterThanOrEqualTo(before).And.LessThanOrEqualTo(0.6f + 1e-5f), "at " + d + " m");
                        before = cover;
                    }
                }
            Assert.That(CharacterModel.EdgeCover(1f, 0f, 4f), Is.LessThan(0.001f), "what looks at the camera is himself");
            Assert.That(CharacterModel.EdgeCover(1f, 0f, 30f), Is.LessThan(0.001f));
            Assert.That(CharacterModel.EdgeCover(0f, 1f, 10f), Is.GreaterThan(CharacterModel.EdgeCover(0f, -1f, 10f)), "from above");
        }

        /// The names of what a pass's program reads of the materials and the frame.
        static HashSet<string> Reads(string shader, ShaderType stage)
        {
            ShaderData.VariantCompileInfo info = ShaderUtil.GetShaderData(MapMaterials.LoadShader(shader)).GetSubshader(0).GetPass(0)
                .CompileVariant(stage, Array.Empty<string>(), ShaderCompilerPlatform.GLES3x, BuildTarget.Android, true);
            Assert.That(info.Success, Is.True, shader);
            var read = new HashSet<string>(StringComparer.Ordinal);
            foreach (ShaderData.ConstantBufferInfo b in info.ConstantBuffers)
                foreach (ShaderData.ConstantInfo f in b.Fields)
                    read.Add(f.Name);
            return read;
        }

        /// The line is thin, a little wider on LOW, whose picture is drawn smaller: its program picks the width by the level. At 960
        /// lines of height it is never more than two pixels.
        [Test]
        public void TheOutline_IsThinAndWiderOnLow()
        {
            Material outline = CharacterModel.OutlineMaterial();
            Assert.That(outline.GetFloat("_WidthPx"), Is.EqualTo(CharacterModel.OUTLINE_PX).And.LessThan(1f));
            Assert.That(outline.GetFloat("_WidthLowPx"), Is.EqualTo(CharacterModel.OUTLINE_LOW_PX).And.GreaterThan(CharacterModel.OUTLINE_PX));
            Assert.That(CharacterModel.OUTLINE_LOW_PX * 960f / 720f, Is.LessThan(2f));
            Assert.That(outline.GetFloat("_GrowM"), Is.Zero, "no millimetres on top of the pixels");
            Assert.That(Reads(CharacterModel.OutlineShader, ShaderType.Vertex), Is.SupersetOf(new[] { "_WidthPx", "_WidthLowPx", "_WorldPasses" }));
            Assert.That(Reads(CharacterModel.SurfaceShader, ShaderType.Fragment), Is.SupersetOf(new[] { "_Edge", "_EdgeShape" }));
        }

        [Test]
        public void TheSurfacesFollowFixMaterials()
        {
            Material[] mats = Make("default").BodyRenderer.sharedMaterials;
            Shader surface = MapMaterials.LoadShader(CharacterModel.SurfaceShader);
            foreach (Material m in mats)
            {
                Assert.That(m.shader, Is.SameAs(surface), m.name);
                Assert.That(m.GetFloat("_Rim"), Is.EqualTo(CharacterModel.RIM), m.name + ": rim");
                Assert.That(m.GetFloat("_RimTint"), Is.EqualTo(CharacterModel.RIM_TINT), m.name + ": rim_tint");
                Assert.That(m.GetFloat("_Roughness"), Is.GreaterThanOrEqualTo(0.35f), m.name + ": no roughness under 0.35");
            }
            Assert.That(Named(mats, "M_default_Top").GetFloat("_Grow"), Is.EqualTo(CharacterModel.TEE_GROW_M), "the tee's grow");
            Assert.That(Named(mats, "M_default_Shorts").GetFloat("_Grow"), Is.EqualTo(0f));
            Material hair = Named(mats, "M_Hair");
            Assert.That(hair.GetFloat("_Specular"), Is.EqualTo(CharacterModel.HAIR_SPECULAR), "the hair's sheen");
            Assert.That(hair.GetFloat("_Roughness"), Is.EqualTo(0.8f).Within(1e-6f), "at least 0.75 (the GLB's 0.8)");
            Assert.That(Named(mats, "M_Eyes").GetFloat("_Roughness"), Is.EqualTo(0.55f), "0.15, under 0.35: 0.55");
            Material skin = Named(mats, "M_Skin_Body");
            Assert.That(skin.GetFloat("_Specular"), Is.EqualTo(0.5f));
            Assert.That(skin.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Back), "single-sided");
            Assert.That(skin.GetFloat("_AlphaClip"), Is.EqualTo(0f));
            Assert.That(skin.renderQueue, Is.EqualTo((int)RenderQueue.Geometry));
            Assert.That(Named(mats, "M_default_Shorts").GetFloat("_Cull"), Is.EqualTo((float)CullMode.Off), "doubleSided");
            Material brows = Named(mats, "M_Eyebrows");
            Assert.That(brows.GetFloat("_AlphaClip"), Is.EqualTo(1f), "MASK: alpha scissor");
            Assert.That(brows.GetFloat("_Cutoff"), Is.EqualTo(0.45f));
            Assert.That(brows.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Off));
            Assert.That(brows.renderQueue, Is.EqualTo((int)RenderQueue.AlphaTest));
            // ROYAL's shoes: 0.35 stored as a float is under 0.35 as GDScript compares it
            Material shoes = Named(Make("royal").BodyRenderer.sharedMaterials, "M_royal_Shoes");
            Assert.That(shoes.GetFloat("_Roughness"), Is.EqualTo(0.55f));
            Assert.That(shoes.GetFloat("_Metallic"), Is.EqualTo(0.6f).Within(1e-6f));
        }

        /// Each surface shows the picture of its GLB material, a file of its own, and WornFiles (what the boot loads) names
        /// exactly those.
        [Test]
        public void AnOutfitShowsItsOwnPicturesAndNoOthers()
        {
            // the material that has a colour and no picture (Godot's character.glb has none for the first shirt either: ours does)
            string[] plain = { "M_desert_Cap" };
            foreach (string bundle in new[] { "default", "desert", "neon", "shadow", "royal" })
            {
                var shown = new List<string>();
                foreach (Material m in Make(bundle).BodyRenderer.sharedMaterials)
                {
                    Texture t = m.GetTexture("_BaseMap");
                    if (Array.IndexOf(plain, m.name) >= 0)
                    {
                        Assert.That(t, Is.Null, m.name + " has only a colour");
                        continue;
                    }
                    Assert.That(t, Is.Not.Null, bundle + ": " + m.name + "'s picture");
                    Assert.That(t.name, Is.EqualTo("character_" + m.name.Substring(2)).IgnoreCase);
                    shown.Add("Art/character/" + t.name);
                }
                Assert.That(CharacterModel.WornFiles(bundle, 1), Is.EquivalentTo(shown), bundle);
            }
            Assert.That(CharacterModel.WornFiles("default", 0), Is.EquivalentTo(new[]
            {
                "Art/character/character_skin_body", "Art/character/character_skin_head", "Art/character/character_eyebrows",
                "Art/character/character_eyelashes", "Art/character/character_eyes", "Art/character/character_hair",
                "Art/character/character_default_Top", "Art/character/character_default_Shorts", "Art/character/character_default_Shoes",
            }), "ROOKIE");
        }

        /// The first shirt is cloth: a picture of our own has its folds and its stripe, and its white is the one that the level shows
        /// well (StageLightTests.TheFirstShirtIsWhiteClothWithItsFolds measures both under the lobby's lamps).
        [Test]
        public void TheFirstShirtIsAsWhiteAsTheLevelShowsWell()
        {
            CharacterModel m = Make("default"), low = Make("default");
            m.SetGlow(true);
            low.SetGlow(false);
            Material cloth = Named(m.BodyRenderer.sharedMaterials, "M_default_Top"), onLow = Named(low.BodyRenderer.sharedMaterials, "M_default_Top");
            Assert.That(cloth.GetVector("_BaseColor"), Is.EqualTo((Vector4)CharacterModel.TEE_CLOTH), "MEDIUM and up");
            Assert.That(onLow.GetVector("_BaseColor"), Is.EqualTo((Vector4)CharacterModel.TEE_CLOTH_LOW), "LOW");
            Assert.That(cloth.GetTexture("_BaseMap"), Is.Not.Null.And.SameAs(onLow.GetTexture("_BaseMap")), "one picture");
            m.SetGlow(false);
            Assert.That(m.BodyRenderer.sharedMaterials, Is.EqualTo(low.BodyRenderer.sharedMaterials), "one set of materials a level");
            CharacterModel other = Make("desert");
            Material[] his = other.BodyRenderer.sharedMaterials;
            other.SetGlow(false);
            Assert.That(other.BodyRenderer.sharedMaterials, Is.EqualTo(his), "an outfit without that shirt has one set for all levels");
        }

        /// The low-memory step (App's PhoneHost): an outfit that no model wears any more goes, its mesh and materials at once,
        /// its pictures with Unity's sweep; one that a model wears stays, a hidden model's too; and one that went is there again,
        /// whole, as it is worn again.
        [Test]
        public void AnOutfitThatNobodyWearsGoes()
        {
            CharacterModel.ForgetOutfits();
            int others = CharacterModel.Outfits;        // (worn by a model that another test left)
            CharacterModel a = Make("neon"), b = Make("desert");
            Mesh neon = a.BodyRenderer.sharedMesh, desert = b.BodyRenderer.sharedMesh;
            Material jacket = Named(a.BodyRenderer.sharedMaterials, "M_neon_Jacket");
            a.SetOutline(true);
            a.gameObject.SetActive(false);
            Assert.That(CharacterModel.ForgetOutfits(), Is.Zero, "each is worn, one by a hidden model");
            a.gameObject.SetActive(true);
            a.ApplyBundle("desert");
            Assert.That(a.BodyRenderer.sharedMesh, Is.SameAs(desert));
            Assert.That(CharacterModel.ForgetOutfits(), Is.EqualTo(1), "nobody wears NEON now");
            Assert.That(CharacterModel.Outfits, Is.EqualTo(others + 1));
            Assert.That(neon == null && jacket == null, Is.True, "its mesh and its materials");
            EditorUtility.UnloadUnusedAssetsImmediate(true);
            Assert.That(PictureInMemory("character_neon_Jacket"), Is.False, "and its pictures");
            foreach (CharacterModel m in new[] { a, b })
            {
                Assert.That(m.BodyRenderer.sharedMesh, Is.SameAs(desert), "DESERT stays");
                Assert.That(m.BodyRenderer.sharedMaterials, Has.None.Null);
            }
            Assert.That(Named(b.BodyRenderer.sharedMaterials, "M_desert_Shirt").GetTexture("_BaseMap") != null, Is.True);
            Assert.That(PictureInMemory("character_desert_Shirt"), Is.True);
            a.ApplyBundle("neon");
            Assert.That(Named(a.BodyRenderer.sharedMaterials, "M_neon_Jacket (outlined)").GetTexture("_BaseMap") != null, Is.True, "worn again");
        }

        static bool PictureInMemory(string name)
        {
            foreach (Texture2D t in Resources.FindObjectsOfTypeAll<Texture2D>())
                if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        [Test]
        public void TheHullIsTheSkinAndOutfitsTriangles()
        {
            CharacterModel m = Make("default");
            Mesh mesh = m.BodyRenderer.sharedMesh;
            Material[] mats = m.BodyRenderer.sharedMaterials;
            Assert.That(mesh.subMeshCount, Is.EqualTo(mats.Length + 1), "the surfaces, then the hull (drawn only when outlined)");
            long expected = 0;
            for (int s = 0; s < mats.Length; s++)
            {
                string n = mats[s].name;
                if (n != "M_Hair" && n != "M_Eyes" && n != "M_Eyebrows" && n != "M_Eyelashes")
                    expected += (long)mesh.GetIndexCount(s);
            }
            Assert.That(expected, Is.GreaterThan(0));
            Assert.That((long)mesh.GetIndexCount(mesh.subMeshCount - 1), Is.EqualTo(expected),
                "the hull: every surface of the skin and the outfit (OUTLINE_SKIP's and alpha-cut meshes left out)");
            Assert.That(CharacterModel.OutlineMeshOk("Body_Head") && CharacterModel.OutlineMeshOk("Outfit_default_Top")
                && CharacterModel.OutlineMeshOk("Char_hero_75"), Is.True);
            Assert.That(CharacterModel.OutlineMeshOk("Hair_Default") || CharacterModel.OutlineMeshOk("Eyes")
                || CharacterModel.OutlineMeshOk("Eyelashes") || CharacterModel.OutlineMeshOk("Weapon"), Is.False);
            Assert.That(m.Worn, Has.Count.EqualTo(14), "ROOKIE's pieces");
            Assert.That(mesh.indexFormat, Is.EqualTo(IndexFormat.UInt16), "under 65536 vertices");
        }

        [Test]
        public void NoHandIsTiedToTheBodyOrTheLegs()
        {
            // a point of a glove that follows the hip a little stays behind when the arm goes up: a long spike at the wrist
            // in the winner's cheer
            string[] trunk = { "root", "pelvis", "spine_", "neck_", "head", "thigh_", "calf_", "foot_", "ball_" };
            string[] hand = { "hand_", "thumb_", "index_", "middle_", "ring_", "pinky_" };
            foreach (string id in CharacterModel.BundleIds)
            {
                SkinnedMeshRenderer r = Make(id).BodyRenderer;
                bool[] ofTrunk = Array.ConvertAll(r.bones, b => Starts(b.name, trunk)), ofHand = Array.ConvertAll(r.bones, b => Starts(b.name, hand));
                Unity.Collections.NativeArray<byte> per = r.sharedMesh.GetBonesPerVertex();
                Unity.Collections.NativeArray<BoneWeight1> weights = r.sharedMesh.GetAllBoneWeights();
                int at = 0, hands = 0, tied = 0;
                for (int v = 0; v < per.Length; v++)
                {
                    float h = 0f, t = 0f;
                    for (int k = 0; k < per[v]; k++, at++)
                    {
                        BoneWeight1 w = weights[at];
                        h += ofHand[w.boneIndex] ? w.weight : 0f;
                        t += ofTrunk[w.boneIndex] ? w.weight : 0f;
                    }
                    if (h < 0.1f)
                        continue;
                    hands++;
                    if (t > 0.05f)
                        tied++;
                }
                Assert.That(hands, Is.GreaterThan(500), id + ": points of the hands");
                Assert.That(tied, Is.EqualTo(0), id + ": points of the hands that follow the body or a leg");
            }
        }

        static bool Starts(string bone, string[] names) => Array.Exists(names, n => bone.StartsWith(n, StringComparison.Ordinal));

        [Test]
        public void TheBodiesMapsAreImportedAsTheGodotGameImportsThem()
        {
            const string dir = CharacterImportFolder;
            string[] files =
            {
                "hero_75_albedo.jpg", "hero_75_normal.png", "hero_75_orm.jpg", "hero_75_glow.png", "orange_albedo.jpg",
                "purple_albedo.jpg", "yellow_albedo.jpg",
            };
            foreach (string file in files)
            {
                var ti = AssetImporter.GetAtPath(dir + file) as TextureImporter;
                Assert.That(ti, Is.Not.Null, file);
                bool normal = file.Contains("_normal");
                bool data = normal || file.Contains("_orm");
                Assert.That(ti.textureType, Is.EqualTo(normal ? TextureImporterType.NormalMap : TextureImporterType.Default), file);
                Assert.That(ti.sRGBTexture, Is.EqualTo(!data), file + ": sRGB (colour) or linear (data)");
                Assert.That(ti.mipmapEnabled, Is.True, file + ": mipmaps/generate");
                Assert.That(ti.textureCompression, Is.EqualTo(TextureImporterCompression.Compressed), file + ": VRAM compressed");
                Assert.That(ti.wrapMode, Is.EqualTo(TextureWrapMode.Repeat), file);
                Assert.That(ti.filterMode, Is.EqualTo(FilterMode.Trilinear), file);
                Assert.That(ti.isReadable, Is.False, file);
            }
            Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "hero_75_albedo.jpg").width, Is.EqualTo(2048), "its own size");
            Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "hero_75_orm.jpg").width, Is.EqualTo(1024));
        }

        const string CharacterImportFolder = "Assets/WolfArena/Resources/Art/character/meshy/";

        /// Character.shader and CharacterOutline.shader compile for the phone's APIs, every pass, with the graphics
        /// levels' keywords (as MapBuilderTests compiles the world's: the vertex-stage compile returns both stages).
        [Test]
        public void TheCharacterShadersCompileForThePhone()
        {
            string[][] keywordSets =
            {
                Array.Empty<string>(),
                new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT_MEDIUM", "_ADDITIONAL_LIGHTS" },
                new[] { "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_CASTING_PUNCTUAL_LIGHT_SHADOW", MapMaterials.CUT_OUT },
            };
            var problems = new List<string>();
            int compiled = 0;
            foreach (string name in new[] { CharacterModel.SurfaceShader, CharacterModel.OutlineShader })
            {
                Shader shader = MapMaterials.LoadShader(name);
                if (ShaderUtil.ShaderHasError(shader))
                    foreach (ShaderMessage m in ShaderUtil.GetShaderMessages(shader))
                        problems.Add(name + ": " + m.message);
                ShaderData data = ShaderUtil.GetShaderData(shader);
                for (int si = 0; si < data.SubshaderCount; si++)
                {
                    ShaderData.Subshader sub = data.GetSubshader(si);
                    for (int pi = 0; pi < sub.PassCount; pi++)
                    {
                        ShaderData.Pass pass = sub.GetPass(pi);
                        foreach (ShaderCompilerPlatform platform in new[] { ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                            foreach (string[] keywords in keywordSets)
                            {
                                ShaderData.VariantCompileInfo info = pass.CompileVariant(ShaderType.Vertex, keywords, platform,
                                    BuildTarget.Android);
                                compiled++;
                                string what = name + " pass " + pass.Name + " " + platform + " [" + string.Join(" ", keywords) + "]";
                                if (!info.Success)
                                    problems.Add(what + ": does not compile");
                                foreach (ShaderMessage m in info.Messages)
                                    if (m.severity == ShaderCompilerMessageSeverity.Error)
                                        problems.Add(what + ": " + m.message + " " + m.messageDetails + " (" + m.file + ":" + m.line + ")");
                                if (info.ShaderData == null || info.ShaderData.Length == 0)
                                    problems.Add(what + ": no code");
                                else if (platform == ShaderCompilerPlatform.GLES3x)
                                {
                                    string text = Encoding.ASCII.GetString(info.ShaderData);
                                    if (!text.Contains("#ifdef VERTEX") || !text.Contains("#ifdef FRAGMENT"))
                                        problems.Add(what + ": the program does not hold both stages");
                                }
                            }
                    }
                }
            }
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
            Assert.That(compiled, Is.EqualTo((3 + 1) * 2 * 3), "variants compiled (Character: 3 passes, Character Outline: 1)");
        }
    }
}
