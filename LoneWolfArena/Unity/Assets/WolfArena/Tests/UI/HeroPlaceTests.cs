using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The place the results' hero stands in (Screens/Results/HeroView.cs; Tools/ported_from/look.txt, THE RESULTS' PLACE): the
    /// monsoon hall behind him, his feet on its floor in every window, his gun in his hand, and a picture that is quiet and
    /// dark where the page's words are.
    /// </summary>
    public sealed class HeroPlaceTests
    {
        const string FILE = "Assets/WolfArena/Resources/Art/Look/results_place.jpg";

        /// Where the line under the title ends (ResultsScreen: "Tagline", its letters' feet), px from the page's top.
        const float LINE_BOTTOM = 164f;

        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
        UiFonts fonts;

        [SetUp]
        public void MakeTheFonts()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
        }

        [TearDown]
        public void RemoveWhatWasMade()
        {
            foreach (UnityEngine.Object o in made)
                if (o != null)
                    UnityEngine.Object.DestroyImmediate(o);
            made.Clear();
            Services.Reset();
            fonts.Dispose();
        }

        // results_screen.gd _build_hero_view's page: a backdrop, a glow, the hero's box, the title over it
        static VisualElement Page(out VisualElement box)
        {
            var page = new VisualElement { name = "Page1" };
            foreach (string under in new[] { "HeroBackdrop", "HeroHalo" })
            {
                var e = new VisualElement { name = under };
                UiKit.FullRect(e);
                page.Add(e);
            }
            box = new VisualElement { name = "HeroView", pickingMode = PickingMode.Ignore };
            UiKit.Anchor(box, 0.3f, 0.2f, 0.7f, 0.99f);
            page.Add(box);
            page.Add(new VisualElement { name = "ResultTitle" });
            return page;
        }

        static List<string> Names(VisualElement page)
        {
            var names = new List<string>();
            foreach (VisualElement e in page.Children())
                names.Add(e.name);
            return names;
        }

        [Test]
        public void TheHeroStandsInTheMonsoonHallNotOnADisc()
        {
            foreach (IHeroView hero in new IHeroView[] { new ModelHeroView(), new CapsuleHeroView() })
            {
                VisualElement page = Page(out VisualElement box);
                hero.Show(box, true, "default", "victory_pose");
                Assert.That(Names(page), Is.EqualTo(new[] { "HeroBackdrop", "HeroHalo", HeroPlace.NODE, HeroPlace.GROUND, "HeroView", "ResultTitle" }),
                    "over the page's plain backdrop, under the hero and the words");
                var place = (UiTextureRect)page.Q<VisualElement>(HeroPlace.NODE);
                Assert.That(place.Texture, Is.SameAs(Resources.Load<Texture2D>(HeroPlace.PICTURE)).And.Not.Null);
                Assert.That(place.StretchMode, Is.EqualTo(UiTextureRect.STRETCH_KEEP_ASPECT_COVERED), "over the whole page");
                Assert.That((double)place.Texture.width / place.Texture.height, Is.EqualTo(20.0 / 9.0).Within(0.01), "drawn for a phone's screen");
                foreach (string node in new[] { HeroPlace.NODE, HeroPlace.GROUND, HeroPlace.SHADOW })
                    Assert.That(page.Q<VisualElement>(node).pickingMode, Is.EqualTo(PickingMode.Ignore), node + " lets touches through");
                Assert.That(page.Q<VisualElement>("Disc"), Is.Null);
                hero.Dispose();
            }
        }

        [Test]
        public void HisFeetAreOnTheHallsFloorInEveryWindow()
        {
            Assert.That(HeroPlace.GroundLine(), Is.EqualTo(0.877f).Within(0.002f), "where the camera sees the ground under him");
            foreach ((int w, int h) in new[] { (1600, 720), (1280, 720), (1280, 960), (1680, 720) })
            {
                using (var window = new GodotWindow(fonts, w, h))
                {
                    VisualElement page = Page(out VisualElement box);
                    var hero = new ModelHeroView();
                    hero.Show(box, false, "default", "");
                    window.Show(page);
                    window.LayOut();
                    Rect shadow = page.Q<VisualElement>(HeroPlace.SHADOW).worldBound, his = box.worldBound;
                    string what = w + " x " + h;
                    Assert.That(shadow.center.x, Is.EqualTo(his.center.x).Within(1f), what + ": under him");
                    Rect film = HeroPlace.FilmIn(his);
                    float feet = film.y + film.height * HeroPlace.GroundLine();
                    Assert.That(shadow.yMin, Is.LessThan(feet), what + ": his feet stand in the shadow");
                    Assert.That(shadow.yMax, Is.GreaterThan(feet), what);
                    // the hall's floor begins at two thirds of the picture's height (Tools/look/monsoon_hall.py) and ends with it
                    Assert.That(feet / h, Is.InRange(0.70f, 0.95f), what + ": on the floor");
                    hero.Dispose();
                }
            }
        }

        [Test]
        public void HisPictureIsAsBigAsFitsInTheMiddleOfTheBox()
        {
            Rect wide = HeroPlace.FilmIn(new Rect(480f, 144f, 640f, 569f));
            Assert.That(wide.height, Is.EqualTo(569f).Within(0.01f));
            Assert.That(wide.width, Is.EqualTo(569f * 0.8f).Within(0.01f));
            Assert.That(wide.center.x, Is.EqualTo(800f).Within(0.01f));
            Rect tall = HeroPlace.FilmIn(new Rect(0f, 0f, 512f, 758f));
            Assert.That((tall.width, tall.height), Is.EqualTo((512f, 640f)));
            Assert.That(tall.y, Is.EqualTo(59f).Within(0.01f));
            Assert.That(CapsuleHeroView.FILM_H, Is.GreaterThanOrEqualTo(569 * 3 / 2), "filmed finer than a 1280 x 720 page shows it");
        }

        /// Two seconds of each way he stands, turned and as low as on the page: a win raises the gun in his hand, muzzle up, all of
        /// it in his picture and under the title's words; else he holds it low.
        [Test]
        public void TheHeroHasHisGunInHisHand()
        {
            Assert.That(HeroPlace.LineOf(CapsuleHeroView.LOOK.y), Is.EqualTo(0.5f).Within(1e-4f), "where his camera looks");
            Assert.That(HeroPlace.LineOf(2.18f), Is.EqualTo(0f).Within(1e-3f), "how high it sees at his place");
            Assert.That(HeroPlace.LineOf(2.15f, 0.1f), Is.EqualTo(0f).Within(1e-3f), "and a hand before it");
            foreach ((bool victory, string clip) in new[] { (true, "victory_pose"), (true, "victory"), (false, "") })
            {
                var parent = new GameObject("results hero");
                made.Add(parent);
                parent.transform.position = new Vector3(0f, -HeroPlace.STEP_DOWN, 0f);
                parent.transform.rotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(ModelHeroView.MODEL_YAW), 0f);
                CharacterModel model = CharacterModel.Create(parent.transform, "default");
                Assert.That(model, Is.Not.Null);
                try
                {
                    ModelHeroView.Pose(model, victory, clip);
                    Assert.That(model.WeaponShown, Is.True, victory ? "a win" : "a defeat");
                    Assert.That(model.Locomotion.WeaponId, Is.EqualTo(victory ? ModelHeroView.GUN_RAISED : ModelHeroView.GUN));
                    float top = 0f, line = 1f;
                    for (int frame = 0; frame < 60; frame++)
                    {
                        if (!victory)
                            model.UpdateLocomotion(Vector2.zero, 0, true, 1f / 30f);       // (HeroStand's call)
                        model.Animate(1f / 30f);
                        model.EvaluateGraph();
                        model.UpdateSkeleton();
                        if (frame < 10) continue;                                          // (he comes into the pose)
                        string when = clip + " frame " + frame + ": ";
                        Assert.That(Vector3.Distance(model.Weapon.position, model.Bone("hand_r").position), Is.LessThan(0.15f), when + "the gun is in his hand");
                        if (victory)
                            Assert.That((model.Weapon.rotation * Vector3.forward).y, Is.GreaterThan(0.9f), when + "the muzzle up, never at the player who looks");
                        foreach (MeshRenderer part in model.Weapon.GetComponentsInChildren<MeshRenderer>())
                        {
                            top = Mathf.Max(top, part.bounds.max.y);
                            line = Mathf.Min(line, HeroPlace.LineOf(part.bounds.max.y, -part.bounds.min.z));      // (the camera stands at -Z)
                        }
                    }
                    if (!victory)
                    {
                        Assert.That(top, Is.InRange(0.6f, 1.5f), "held low");
                        continue;
                    }
                    Assert.That(line, Is.InRange(0.005f, 0.2f), clip + ": the whole gun is in his picture");
                    foreach (int w in new[] { 1280, 1600 })
                    {
                        Rect film = HeroPlace.FilmIn(new Rect(w * 0.3f, 720 * 0.2f, w * 0.4f, 720 * 0.79f));     // (ResultsScreen's box)
                        Assert.That(film.y + film.height * (HeroPlace.SINK + line), Is.GreaterThan(LINE_BOTTOM),
                            clip + " in a page " + w + " wide: under the title's words");
                    }
                }
                finally
                {
                    model.ReleaseGraph();
                }
            }
        }

        /// The arena's sun shines at the hero's stage too, however far away it is: it leaves his layer out while the page is
        /// there and has it back afterwards; the lights near him keep him.
        [Test]
        public void TheArenasSunLeavesTheHeroToHisOwnLight()
        {
            Light Lamp(string name, LightType type, int mask)
            {
                var go = new GameObject(name);
                made.Add(go);
                var l = go.AddComponent<Light>();
                l.type = type;
                l.cullingMask = mask;
                return l;
            }
            const int HIS = 1 << ModelHeroView.LAYER;
            Light sun = Lamp("Sun", LightType.Directional, ~(1 << Layers.Walls)), without = Lamp("Fill", LightType.Directional, ~HIS);
            Light near = Lamp("Key", LightType.Spot, ~0);
            var stage = new GameObject("stage");
            made.Add(stage);
            var part = new GameObject("part");
            part.transform.SetParent(stage.transform, false);
            part.SetActive(false);
            var suns = new List<Light>();
            ModelHeroView.KeepTheSunsOff(stage, suns);
            Assert.That((stage.layer, part.layer), Is.EqualTo((ModelHeroView.LAYER, ModelHeroView.LAYER)), "his own layer, hidden parts too");
            Assert.That(sun.cullingMask, Is.EqualTo(~(1 << Layers.Walls) & ~HIS), "the sun leaves him out, and nobody else");
            Assert.That(near.cullingMask, Is.EqualTo(~0), "his own lamps light him");
            Assert.That(suns, Has.Member(sun).And.No.Member(without));
            ModelHeroView.LetTheSunsIn(suns);
            Assert.That(sun.cullingMask, Is.EqualTo(~(1 << Layers.Walls)), "afterwards as it was");
            Assert.That(without.cullingMask, Is.EqualTo(~HIS), "a light that never had him");
            Assert.That(suns, Is.Empty);
        }

        [Test]
        public void TheLowSunIsWarmAtHisRightAndTheSkyCoolAtHisLeft()
        {
            Color sun = ModelHeroView.RIM_SUN_COLOR, sky = ModelHeroView.RIM_SKY_COLOR;
            Assert.That(ModelHeroView.RIM_SUN.x, Is.GreaterThan(0f), "the sun of the picture stands at the right");
            Assert.That(ModelHeroView.RIM_SKY.x, Is.LessThan(0f));
            Assert.That(sun.r - sun.b, Is.GreaterThan(0.4f), "warm");
            Assert.That(sky.b - sky.r, Is.GreaterThan(0.1f), "cool");
            Assert.That(sky.g, Is.GreaterThan(sky.r), "a slate sky's blue-green, no purple");
        }

        // ------------------------------------------------------------------ the picture

        Color32[] Pixels(out int w, out int h)
        {
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            made.Add(picture);
            Assert.That(picture.LoadImage(File.ReadAllBytes(FILE)), Is.True, FILE);
            w = picture.width;
            h = picture.height;
            return picture.GetPixels32();                    // (rows from the bottom up)
        }

        [Test]
        public void ThePictureIsQuietAndHasNoPurpleInIt()
        {
            Color32[] px = Pixels(out _, out _);
            int loud = 0, purple = 0, count = 0;
            for (int i = 0; i < px.Length; i += 7, count++)
            {
                Color.RGBToHSV(px[i], out float hue, out float sat, out float val);
                if (val < 0.16f || sat < 0.25f) continue;
                if (hue > 0.70f && hue < 0.93f) purple++;
                if (sat > 0.62f && val > 0.45f) loud++;
            }
            Assert.That(purple / (double)count, Is.LessThan(0.002), "no purple");
            Assert.That(loud / (double)count, Is.LessThan(0.10), "nine tenths of a picture are quiet");
        }

        /// The page's words on the picture under its veil, each where ResultsScreen puts it: the title and the line under it on the
        /// hall's roof, the match's own name at the left of it, the level's line on the wet floor.
        [TestCase(1600, 720)]
        [TestCase(1280, 720)]
        [TestCase(1280, 960)]
        public void ThePagesWordsReadOnThePicture(int w, int h)
        {
            Color32[] px = Pixels(out int pw, out int ph);
            float cover = Mathf.Max(w / (float)pw, h / (float)ph);              // (the picture is as big as covers the page)
            void Reads(string words, Color ink, float x0, float x1, float y0, float y1)
            {
                var light = new List<double>();
                for (float y = y0; y < y1; y += 2f)
                    for (float x = x0; x < x1; x += 2f)
                    {
                        int u = (int)((x - w * 0.5f) / cover + pw * 0.5f), v = (int)((y - h * 0.5f) / cover + ph * 0.5f);
                        Color ground = PaletteTests.Over(UiColor.WithAlpha(UiKit.PAGE_BOTTOM, Ink(x / w, y / h)), px[(ph - 1 - v) * pw + u]);
                        light.Add(PaletteTests.Contrast(ink, ground));
                    }
                light.Sort();
                Assert.That(light[(int)(light.Count * 0.03)], Is.GreaterThanOrEqualTo(4.5), words + " on the brightest places under it, " + w + " x " + h);
            }
            void Middle(string words, string font, int size, float y0, float y1)
            {
                float half = UiKit.StringWidth(font, words, size) * 0.5f;
                Reads(words, UiKit.TEXT, w * 0.5f - half, w * 0.5f + half, y0, y1);
            }
            foreach (KeyValuePair<string, string[]> lines in ResultsRules.TAGLINES)
            {
                Middle(ResultsRules.TitleText(lines.Key), "italic", 80, 62f, 134f);
                foreach (string line in lines.Value)
                    Middle(line, "bold", 22, 142f, LINE_BOTTOM);
            }
            Reads("the mode's name", UiKit.TEXT, 40f, 40f + UiKit.StringWidth("heavy", "TRAINING GROUND", 36), 24f, 64f);
            Reads("the arena's name", new Color(0.72f, 0.72f, 0.74f), 40f, 40f + UiKit.StringWidth("heavy", "CARGO CAGE", 28), 64f, 92f);
            Reads("the level", UiKit.TEXT, w * 0.026f + 110f, w * 0.37f, h * 0.885f, h * 0.925f);
            Reads("how far to the next", UiKit.TEXT_DIM, w * 0.37f - 80f, w * 0.37f, h * 0.885f, h * 0.925f);
        }

        /// How much ink lies over the picture at a share of the page's width and height: the veil and the corner on it.
        static float Ink(float x, float y)
        {
            float Of((float at, float ink)[] s, float at)
            {
                for (int i = 1; i < s.Length; i++)
                    if (at <= s[i].at)
                        return Mathf.Lerp(s[i - 1].ink, s[i].ink, Mathf.InverseLerp(s[i - 1].at, s[i].at, at));
                return s[s.Length - 1].ink;
            }
            float veil = Of(HeroPlace.VEIL_STOPS, y);
            float corner = Of(HeroPlace.CORNER_STOPS, new Vector2(x / HeroPlace.CORNER_W, y / HeroPlace.CORNER_H).magnitude);
            return 1f - (1f - veil) * (1f - corner);
        }

        [Test]
        public void TheVeilLeavesTheYardAndTheHeroClear()
        {
            VisualElement page = Page(out VisualElement box);
            var hero = new ModelHeroView();
            hero.Show(box, true, "default", "");
            VisualElement ground = page.Q<VisualElement>(HeroPlace.GROUND);
            Assert.That(Names(ground), Is.EqualTo(new[] { HeroPlace.VEIL, HeroPlace.CORNER, HeroPlace.SHADOW }), "right on the picture, under his shadow");
            foreach (VisualElement e in ground.Children())
                Assert.That(e.pickingMode, Is.EqualTo(PickingMode.Ignore), e.name);
            foreach (float x in new[] { 0.3f, 0.5f, 0.7f, 1f })
                Assert.That(new[] { Ink(x, 0.35f), Ink(x, 0.5f), Ink(x, 0.74f) }, Is.All.EqualTo(0f).Within(1e-4f), "the yard and its sun stay as painted");
            Assert.That(Ink(0.5f, 0f), Is.LessThan(0.5f), "the roof is still seen");
            hero.Dispose();
        }
    }
}
