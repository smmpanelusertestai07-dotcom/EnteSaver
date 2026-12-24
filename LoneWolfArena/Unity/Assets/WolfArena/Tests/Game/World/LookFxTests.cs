// What an outfit of this game's own does in the lobby and the WARDROBE (Scripts/Game/World/LookFx.cs, LookFxFrame.cs and the
// shows LookFx<name>.cs), without a stage round it: the time of an entrance and of its rest, the cut, what LOW and VISUAL
// EFFECTS off leave, that it stays small (24 pieces, two draws, no piece over 3 % of the screen, nothing allocated), and what
// every show keeps to: his face free, no blinking, our own colours, the stage's light given back. The stage that starts it:
// Tests/App/LookFxStageTests.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;
using ShaderType = UnityEditor.Rendering.ShaderType;

namespace WolfArena.Game.Tests.World
{
    public class LookFxTests
    {
        const float Frame = 1f / 60f;

        // more pieces than there may be, every light moved
        sealed class Everything : LookShow
        {
            public override Color Plate => Color.white;

            public override void Draw(LookFrame f, float t)
            {
                for (int i = 0; i < 3; i++)
                    f.Ring(new Vector3(0f, 1f, -0.3f), 0.3f + 0.2f * i, 0.02f, false, Color.white);
                for (int i = 0; i < 40; i++)
                    f.Put((LookPicture)(i % 16), new Vector3(1f, 0.1f * i, 0f), Vector2.one * 0.2f, i, new Color(1f, 1f, 1f, 0.5f));
                float now = 1f - Ease(1f, 2f, t);
                f.Shadow = 0.5f * now;
                f.ShadowSize = 0.5f;
                f.Hall = 1f - 0.3f * now;
                f.Back = 1f + now;
                f.Plate = 1f + 0.5f * now;
            }
        }

        sealed class Stage : ILookStage
        {
            public Camera Camera { get; set; }
            public bool LineupOn { get; set; }
            public bool CameraOnWardrobe { get; set; }
            public bool InMatchOn { get; set; }
        }

        GameObject parent;
        MeshRenderer edge, pool;
        Light back;
        Stage stage;
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            parent = new GameObject(nameof(LookFxTests));
            edge = Plate("PodiumEdge", new Color(0.1f, 0.2f, 0.3f, 1f));
            pool = Plate("PodiumPool", new Color(0.4f, 0.5f, 0.6f, 0.24f));
            back = new GameObject("RimLight2", typeof(Light)).GetComponent<Light>();
            back.transform.SetParent(parent.transform, false);
            back.color = new Color(1f, 0.7f, 0.42f);
            back.intensity = 5f;
            stage = new Stage();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (LookFx fx in parent.GetComponentsInChildren<LookFx>(true))
                fx.Release();
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            foreach (Object o in made)
                Object.DestroyImmediate(o);
            made.Clear();
        }

        MeshRenderer Plate(string name, Color c)
        {
            var r = new GameObject(name, typeof(MeshRenderer)).GetComponent<MeshRenderer>();
            r.transform.SetParent(parent.transform, false);
            var m = new Material(MapMaterials.LoadShader(MapMaterials.MapShader));
            m.SetVector("_BaseColor", c);
            r.sharedMaterial = m;
            made.Add(m);
            return r;
        }

        LookFx New(CharacterModel model = null)
        {
            Transform hero = model != null ? model.transform : new GameObject("Hero").transform;
            if (model == null)
                hero.SetParent(parent.transform, false);
            LookFx fx = LookFx.Create(stage, parent.transform, hero, model, edge, pool, back);
            fx.SetQuality(2, true);
            return fx;
        }

        static void Run(LookFx fx, float seconds)
        {
            for (int i = 0, n = Mathf.RoundToInt(seconds / Frame); i < n; i++)
                fx.Step(Frame);
        }

        static Color Of(MeshRenderer r) => r.sharedMaterial.GetVector("_BaseColor");

        static IEnumerable<string> Shown() => Looks.All.Where(l => LookFx.ShowOf(l.Effect) != null).Select(l => l.Id);

        // ---------------------------------------------------------------- the time

        [Test]
        public void AnEntranceIsShortAndGoesOverIntoItsRest()
        {
            LookFx fx = New();
            fx.Wear(null, new Everything(), true);
            Assert.That(fx.Playing, Is.True);
            Assert.That(fx.At, Is.EqualTo(0f));
            Run(fx, LookFx.ENTRANCE_S - 0.1f);
            Assert.That(fx.Playing, Is.True);
            Run(fx, 0.15f);
            Assert.That(fx.Playing, Is.False, "over after 2.4 s");
            Assert.That(fx.At, Is.EqualTo(LookFx.ENTRANCE_S + 0.05f).Within(0.02f), "and its last feather goes on falling");
            fx.Wear(null, new Everything(), false);
            Assert.That(fx.Playing, Is.False, "a rest without an entrance");
            Assert.That(fx.At, Is.EqualTo(LookFx.REST_S));
        }

        [Test]
        public void ALongFrameSkipsNothingOfAnEntrance()
        {
            LookFx fx = New();
            fx.Wear(null, new Everything(), true);
            fx.Step(3f);
            Assert.That(fx.At, Is.EqualTo(LookFx.STEP_MAX_S), "the lobby's first frame is a long one");
        }

        [Test]
        public void ATapEndsTheEntranceInAMomentAndASecondTapChangesNothing()
        {
            LookFx fx = New();
            fx.Wear(null, new Everything(), true);
            Run(fx, 0.5f);
            Assert.That(fx.Shadow.enabled, Is.True);
            fx.Cut();
            Run(fx, 0.05f);
            fx.Cut();
            Assert.That(fx.Playing, Is.True, "it goes over softly");
            Run(fx, LookFx.CUT_S - 0.05f + 2f * Frame);
            Assert.That(fx.Playing, Is.False);
            Assert.That(fx.At, Is.InRange(LookFx.REST_S, LookFx.REST_S + 0.1f), "at rest");
            Assert.That(fx.Shadow.enabled, Is.False);
            float at = fx.At;
            fx.Cut();
            fx.Step(Frame);
            Assert.That(fx.At, Is.EqualTo(at + Frame).Within(1e-4f), "nothing left to cut");
        }

        [Test]
        public void LeavingTheWardrobeEndsAnEntranceThatPlaysThere()
        {
            stage.CameraOnWardrobe = true;
            LookFx fx = New();
            fx.Wear(null, new Everything(), true);
            Run(fx, 0.5f);
            stage.CameraOnWardrobe = false;
            Run(fx, LookFx.CUT_S + 0.05f);
            Assert.That(fx.Playing, Is.False);
            fx.Wear(null, new Everything(), true);
            Run(fx, 0.5f);
            Assert.That(fx.Playing, Is.True, "one that began in the lobby goes on");
        }

        // ---------------------------------------------------------------- what LOW, the switch and a group leave

        [TestCase(0, true, false, false)]
        [TestCase(1, true, false, true)]
        [TestCase(2, false, false, false)]
        [TestCase(3, true, false, true)]
        [TestCase(3, true, true, false)]
        public void TheSmallPicturesAreForMediumAndUpWithTheEffectsOnAndNoRowBeside(int graphics, bool effects, bool row, bool pieces)
        {
            stage.LineupOn = row;
            LookFx fx = New();
            fx.Wear(null, new Everything(), true);
            fx.SetQuality(graphics, effects);
            Run(fx, 0.5f);
            Assert.That(fx.Pieces.enabled, Is.EqualTo(pieces));
            Assert.That(fx.Shadow.enabled, Is.EqualTo(pieces));
            Assert.That(back.intensity, Is.EqualTo(10f).Within(0.5f), "the light is there on every level");
            Assert.That(Of(edge).r, Is.GreaterThan(1f), "and the plate's");
        }

        [Test]
        public void ALookWithoutAShowGetsTheStagesOwnLightAndCostsNothing()
        {
            LookFx fx = New();
            Assert.That(fx.enabled, Is.False, "asleep before anything is worn");
            Color edgeWas = Of(edge), poolWas = Of(pool), backWas = back.color;
            float strength = back.intensity;
            fx.Wear(null, new Everything(), true);
            Run(fx, 1f);
            Assert.That(LobbyLook.Hall, Is.LessThan(0.75f));
            Assert.That(Of(edge), Is.Not.EqualTo(edgeWas));
            fx.Wear(Looks.Of("neon"), true);
            Assert.That(fx.Show, Is.Null);
            Assert.That(fx.enabled, Is.False, "it sleeps");
            Assert.That(fx.Pieces.enabled || fx.Shadow.enabled, Is.False);
            Assert.That(Of(edge), Is.EqualTo(edgeWas));
            Assert.That(Of(pool), Is.EqualTo(poolWas));
            Assert.That(back.color, Is.EqualTo(backWas));
            Assert.That(back.intensity, Is.EqualTo(strength));
            Assert.That(LobbyLook.Hall, Is.EqualTo(1f));
        }

        [Test]
        public void TheHallsDarkIsNotTheLooksOwnLightsAndEndsWithIt()
        {
            LookFx fx = New();
            fx.Wear(null, new Everything(), true);
            Run(fx, 0.5f);
            Assert.That(LobbyLook.Hall, Is.EqualTo(0.7f).Within(0.01f));
            Assert.That(Of(edge).r, Is.EqualTo(1.5f / 0.7f).Within(0.05f), "his plate is as bright as in a light hall");
            fx.Release();
            Assert.That(LobbyLook.Hall, Is.EqualTo(1f), "the next stage is as bright as ever");
        }

        [Test]
        public void AsTheOthersSeeHimInAMatchOnlyTheLightInHisClothesIsLeftAndIsAsDimAsThere()
        {
            CharacterModel model = CharacterModel.Create(parent.transform, "m_cheel", false);
            var block = new MaterialPropertyBlock();
            float Energy()
            {
                model.BodyRenderer.GetPropertyBlock(block);
                return block.GetFloat("_EmissionEnergy");
            }
            Color edgeWas = Of(edge), poolWas = Of(pool), backWas = back.color;
            float inAMatch = Looks.Of("m_cheel").Glow.Energy * CharacterModel.MATCH_GLOW;
            LookFx fx = New(model);
            fx.Wear(Looks.Of("m_cheel"), true);
            Run(fx, 0.8f);
            stage.InMatchOn = true;                     // (WARDROBE's eye)
            Run(fx, LookFx.CUT_S + LookFx.AWAY_S);
            Assert.That(fx.Playing, Is.False);
            Assert.That(Energy(), Is.EqualTo(inAMatch).Within(1e-3f));
            Assert.That(fx.Pieces.enabled || fx.Shadow.enabled, Is.False);
            Assert.That(Of(edge), Is.EqualTo(edgeWas));
            Assert.That(Of(pool), Is.EqualTo(poolWas));
            Assert.That(back.color, Is.EqualTo(backWas));
            Assert.That(LobbyLook.Hall, Is.EqualTo(1f));
            back.intensity = 1.25f;                     // (the stage dims its own lamps)
            Run(fx, 3f);
            Assert.That(back.intensity, Is.EqualTo(1.25f), "which are the stage's meanwhile");
            stage.InMatchOn = false;
            Run(fx, 2f * LookFx.AWAY_S);
            Assert.That(Energy(), Is.GreaterThan(1.5f * inAMatch), "and all of it is back");
            Assert.That(Of(edge), Is.Not.EqualTo(edgeWas));
            Assert.That(back.intensity, Is.Not.EqualTo(1.25f));
        }

        // ---------------------------------------------------------------- small

        [Test]
        public void ItIsTwoDrawsAndTwentyFourPiecesAtTheMost()
        {
            LookFx fx = New();
            fx.Wear(null, new Everything(), true);
            Run(fx, 0.2f);
            Assert.That(fx.Frame.Count, Is.EqualTo(LookFrame.PIECES));
            MeshRenderer[] draws = fx.GetComponentsInChildren<MeshRenderer>();
            Assert.That(draws.Length, Is.EqualTo(2));
            foreach (MeshRenderer r in draws)
            {
                Assert.That(r.sharedMaterials.Length, Is.EqualTo(1));
                Assert.That(r.sharedMaterial.passCount, Is.EqualTo(1));
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Mesh m = r.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(m.subMeshCount, Is.EqualTo(1));
                Assert.That(m.GetIndexCount(0) / 3, Is.LessThanOrEqualTo(600));
                Assert.That(m.vertexCount, Is.LessThanOrEqualTo(500));
            }
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            LookFx fx = New();
            var shows = new List<LookShow> { new Everything() };
            shows.AddRange(Shown().Select(id => LookFx.ShowOf(Looks.Of(id).Effect)));
            foreach (LookShow show in shows)
            {
                fx.Wear(null, show, true);
                Run(fx, 0.2f);
                Assert.That(() =>
                {
                    for (int i = 0; i < 600; i++)
                        fx.Step(Frame);
                }, Is.Not.AllocatingGCMemory(), show.GetType().Name);
            }
        }

        [Test]
        public void TheSheetIsOneSmallTextureAndEachPictureStaysInItsPartOfIt()
        {
            string file = AssetDatabase.GetAssetPath(Resources.Load<Texture2D>(LookFx.SHEET));
            Assert.That(file, Is.EqualTo("Assets/WolfArena/Resources/Art/Aura/look_sheet.png"));
            var importer = (TextureImporter)AssetImporter.GetAtPath(file);
            Assert.That(importer.sRGBTexture, Is.False, "how bright a point is, not a colour");
            Assert.That(importer.alphaSource, Is.EqualTo(TextureImporterAlphaSource.FromInput));
            Assert.That(importer.mipmapEnabled, Is.True);
            Assert.That(importer.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));
            Assert.That(importer.isReadable, Is.False);
            TextureImporterPlatformSettings phone = importer.GetPlatformTextureSettings("Android");
            Assert.That(phone.overridden, Is.True);
            Assert.That(phone.format, Is.EqualTo(TextureImporterFormat.ASTC_4x4));

            var sheet = new Texture2D(2, 2);
            made.Add(sheet);
            Assert.That(sheet.LoadImage(File.ReadAllBytes(file)), Is.True);
            Assert.That(new Vector2Int(sheet.width, sheet.height), Is.EqualTo(new Vector2Int(512, 512)));
            Color32[] px = sheet.GetPixels32();
            const int cell = 128;
            Assert.That(LookFrame.BOXES.Count, Is.EqualTo(16));
            for (int i = 0; i < 16; i++)
            {
                Vector4 box = LookFrame.BOXES[i];
                int left = i % 4 * cell, bottom = (3 - i / 4) * cell, inside = 0;
                for (int y = 0; y < cell; y++)
                    for (int x = 0; x < cell; x++)
                    {
                        byte there = px[(bottom + y) * 512 + left + x].a;
                        bool isIn = x + 1 >= box.x * cell && x <= box.z * cell && y + 1 >= box.y * cell && y <= box.w * cell;
                        if (!isIn)
                            Assert.That(there, Is.LessThanOrEqualTo(6), (LookPicture)i + " stands out of its box at " + x + ", " + y);
                        if (x == 0 || y == 0 || x == cell - 1 || y == cell - 1)
                            Assert.That(there, Is.EqualTo(0), (LookPicture)i + " touches its neighbour");
                        inside += there > 128 ? 1 : 0;
                    }
                Assert.That(inside, Is.GreaterThan(60), (LookPicture)i + " is there");
            }
        }

        [Test]
        public void ItsShaderIsOneProgramAndThePhoneCanDrawIt()
        {
            Shader shader = MapMaterials.LoadShader(LookFx.ShaderName);
            Assert.That(shader.name, Does.StartWith("WolfArena/"));
            foreach (string keyword in shader.keywordSpace.keywordNames)
                Assert.That(keyword.StartsWith("STEREO_", StringComparison.Ordinal) || keyword.StartsWith("UNITY_SINGLE_PASS_STEREO", StringComparison.Ordinal),
                    Is.True, keyword + ": one program (the engine's own for two eyes are in no phone's app)");
            ShaderData.Pass pass = ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);
            foreach (ShaderCompilerPlatform platform in new[] { ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                foreach (ShaderType part in new[] { ShaderType.Vertex, ShaderType.Fragment })
                {
                    ShaderData.VariantCompileInfo info = pass.CompileVariant(part, Array.Empty<string>(), platform, BuildTarget.Android);
                    Assert.That(info.Success, Is.True, platform + " " + part + ": " + string.Join("\n", info.Messages.Select(m => m.message)));
                    if (platform == ShaderCompilerPlatform.GLES3x && part == ShaderType.Vertex)
                    {
                        string text = Encoding.UTF8.GetString(info.ShaderData);
                        text = text.Substring(text.IndexOf("#ifdef FRAGMENT", StringComparison.Ordinal));
                        Assert.That(text.Split(new[] { "texture(" }, StringSplitOptions.None).Length - 1, Is.EqualTo(1), "one picture a pixel");
                    }
                }
        }

        // ---------------------------------------------------------------- every show

        // calls `look` with each frame of the look's entrance and of twenty seconds of its rest
        void EachFrame(string id, Action<LookFx, float> look, int graphics = 2)
        {
            CharacterModel model = CharacterModel.Create(parent.transform, id, false);
            model.SetGlow(true);
            LookFx fx = New(model);
            fx.SetQuality(graphics, true);
            fx.Wear(Looks.Of(id), true);
            for (int i = 0; i < 24 * 60; i++)
            {
                look(fx, fx.At);
                fx.Step(Frame);
            }
            fx.Release();
            model.ReleaseGraph();
            Object.DestroyImmediate(model.gameObject);
        }

        /// The lobby's camera sees 2.19 m by 4.9 m where he stands (LobbyStage: 38 degrees, 3.18 m). No piece hides more than 3 %
        /// of that, none lies on his face, and none that is nearly gone is still a large one.
        [TestCaseSource(nameof(Shown))]
        public void NoPieceIsLargeAndHisFaceStaysFree(string id)
        {
            const float Screen = 2.19f * 2.19f * 16f / 9f;
            int most = 0;
            EachFrame(id, (fx, t) =>
            {
                LookFrame f = fx.Frame;
                most = Mathf.Max(most, f.Count);
                Vector3 head = f.Head;
                for (int i = 0; i < LookFrame.PIECES; i++)
                {
                    LookFrame.Corner[] c = f.Corners;
                    Vector3 a = c[i * 4].At, b = c[i * 4 + 1].At, d = c[i * 4 + 3].At, m = (b + d) * 0.5f;
                    float area = Mathf.Abs(Vector3.Dot(Vector3.Cross(b - a, d - a), new Vector3(0f, 0.22f, 0.975f)));     // (as the camera sees it)
                    if (area <= 0f || c[i * 4].Light.w < 0.05f)
                        continue;
                    Assert.That(area, Is.LessThanOrEqualTo(0.03f * Screen), $"{id} at {t:0.00} s: a piece of {area:0.000} square metres");
                    // (without a camera the show's right is the world's -x, and towards the camera is +z)
                    if (m.z < 0.02f)
                        continue;                       // (behind his face's plane)
                    float wide = Mathf.Abs(b.x - a.x) + Mathf.Abs(d.x - a.x), high = Mathf.Abs(b.y - a.y) + Mathf.Abs(d.y - a.y);
                    bool over = Mathf.Abs(-m.x - head.x) < wide * 0.5f + 0.1f && Mathf.Abs(m.y - head.y) < high * 0.5f + 0.13f;
                    Assert.That(over, Is.False, $"{id} at {t:0.00} s: a piece lies on his face");
                }
                for (int i = LookFrame.PIECES * 4; i < f.Corners.Length; i++)
                {
                    LookFrame.Corner c = f.Corners[i];              // (a big ring: a thin line)
                    if (c.Light.w > 0.05f && c.At.z > 0.02f)
                        Assert.That(Mathf.Abs(-c.At.x - head.x) < 0.11f && Mathf.Abs(c.At.y - head.y) < 0.14f, Is.False, $"{id} at {t:0.00} s: a line goes over his face");
                }
                if (f.Shadow > 0.02f)
                {
                    Assert.That(f.ShadowSize * f.ShadowSize * 0.74f, Is.LessThanOrEqualTo(0.085f * Screen), id + ": the shadow that crosses him");
                    Assert.That(f.ShadowAt.y + f.ShadowSize * 0.5f, Is.LessThan(head.y - 0.1f), $"{id} at {t:0.00} s: the shadow is under his chin");
                }
            });
            Assert.That(most, Is.InRange(1, LookFrame.PIECES), id);
        }

        /// Nothing blinks: no light of the show turns round more than three times in any second, and none is a flash over the
        /// whole picture.
        [TestCaseSource(nameof(Shown))]
        public void NothingBlinksAndNothingFlashesOverTheWholePicture(string id)
        {
            var names = new[] { "his clothes", "the plate", "the light behind him", "the hall" };
            var last = new float[4];
            var way = new int[4];
            var turns = new List<float>[4].Select(_ => new List<float>()).ToArray();
            EachFrame(id, (fx, t) =>
            {
                LookFrame f = fx.Frame;
                Assert.That(f.Hall, Is.InRange(0.6f, 1f), id + ": the hall never flashes");
                Assert.That(f.Back, Is.InRange(0.5f, 3f), id);
                Assert.That(f.Plate, Is.InRange(0f, 1.8f), id);
                Assert.That(f.Glow, Is.InRange(0f, 4f), id);
                float[] now = { f.Glow, f.Plate, f.Back, f.Hall };
                for (int i = 0; i < 4; i++)
                {
                    float d = now[i] - last[i];
                    if (t <= 0f)
                    {
                        last[i] = now[i];
                        continue;
                    }
                    if (Mathf.Abs(d) < 0.15f)
                        continue;                       // (a swing smaller than that is no blink)
                    int w = d > 0f ? 1 : -1;
                    if (w != way[i] && way[i] != 0)
                        turns[i].Add(t);
                    way[i] = w;
                    last[i] = now[i];
                }
            });
            for (int i = 0; i < 4; i++)
                for (int k = 6; k < turns[i].Count; k++)
                    Assert.That(turns[i][k] - turns[i][k - 6], Is.GreaterThan(1f), $"{id}: {names[i]} at {turns[i][k]:0.00} s (three blinks are six turns)");
        }

        /// Its light has one of the four colours, and at rest his clothes are lit as the table says.
        [TestCaseSource(nameof(Shown))]
        public void ItsLightIsOneOfOursAndAtRestItIsTheTables(string id)
        {
            LookInfo look = Looks.Of(id);
            LookShow show = LookFx.ShowOf(look.Effect);
            var c = new GColor(show.Plate.r, show.Plate.g, show.Plate.b, 1f);
            Assert.That(Looks.LIGHTS, Does.Contain(c), id + ": the plate's colour");
            EachFrame(id, (fx, t) =>
            {
                if (t < LookFx.REST_S)
                    return;
                LookFrame f = fx.Frame;
                Assert.That(f.Glow, Is.InRange(0.6f, 1.6f), $"{id} at {t:0.00} s");
                Assert.That(f.GlowFrom - f.GlowReach, Is.LessThanOrEqualTo(0f), id + ": lit from the ground");
                Assert.That(f.Hall, Is.EqualTo(1f), id);
                Assert.That(f.Back, Is.EqualTo(1f).Within(0.35f), id);
                Assert.That(f.Plate, Is.InRange(0.8f, 1.3f), id);
                Assert.That(f.Shadow, Is.EqualTo(0f), id);
            });
        }

        /// On LOW the look still has its light: his clothes' picture is in his renderer's own block, not in the shared material.
        [TestCaseSource(nameof(Shown))]
        public void HisClothesAreLitOnEveryLevel(string id)
        {
            foreach (int graphics in new[] { 0, 2 })
            {
                CharacterModel model = CharacterModel.Create(parent.transform, id, false);
                model.SetGlow(graphics >= 1);
                LookFx fx = New(model);
                fx.SetQuality(graphics, true);
                fx.Wear(Looks.Of(id), false);
                Run(fx, 1f);
                var block = new MaterialPropertyBlock();
                model.BodyRenderer.GetPropertyBlock(block);
                Assert.That(block.GetTexture("_EmissionMap"), Is.SameAs(Resources.Load<Texture2D>(CharacterModel.GlowPath(Looks.Of(id).Body))), id);
                Assert.That(block.GetFloat("_EmissionEnergy"), Is.GreaterThan(0.2f), id);
                Assert.That(block.GetVector("_EmissionBand").w, Is.EqualTo(0f), id + ": no end in the lobby");
                fx.Wear(Looks.Of("neon"), true);
                Assert.That(model.BodyRenderer.HasPropertyBlock(), Is.False, id + ": given back");
                fx.Release();
                model.ReleaseGraph();
                Object.DestroyImmediate(model.gameObject);
            }
        }
    }
}
