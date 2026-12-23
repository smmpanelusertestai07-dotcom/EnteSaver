using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The interface's pictures in memory (UiKit.Picture; HudDraw.Tex takes its icons from the same cache): an icon that a
    /// screen and the HUD both show is there once; and UiKit.ForgetPictures, the low-memory step's part: the pictures that the
    /// scene that is up has not asked for go with Unity's next sweep, the ones it asks for or still shows stay, and a picture
    /// that went is loaded again when it is asked for again.
    /// </summary>
    public class UiPicturesTests
    {
        const string RES = "Assets/WolfArena/Resources/", HUD_ICONS = "Art/Hud/", SCREENS = "Art/UI/", SCREEN_ICONS = SCREENS + "icons/";

        /// <summary>What a screen holds (as the game's panels hold their elements: a field is a root for the sweep, a local is not).</summary>
        static VisualElement onTheScreen;

        [SetUp]
        public void NothingAskedForYet()
        {
            UiKit.NewScene();
            Login.ForgetPictures();                     // (made of them)
            UiKit.ForgetPictures();
            Sweep();
        }

        [TearDown]
        public void NothingShown() => onTheScreen = null;

        /// <summary>Unity's sweep at once (the game's Resources.UnloadUnusedAssets takes a few frames).</summary>
        static void Sweep() => EditorUtility.UnloadUnusedAssetsImmediate(true);

        /// <summary>Whether the file with this Resources.Load name is in memory now (asking loads nothing).</summary>
        static bool InMemory(string resource) => Resources.FindObjectsOfTypeAll<Texture2D>()
            .Any(t => Path.ChangeExtension(AssetDatabase.GetAssetPath(t), null) == RES + resource);

        static List<string> Icons(string folder) => Directory.GetFiles(RES + folder, "*.png").Select(Path.GetFileNameWithoutExtension)
            .OrderBy(n => n, StringComparer.Ordinal).ToList();

        /// <summary>The screens' pictures but the icons, by the names that the screens ask for ("banners/banner_3.png").</summary>
        static IEnumerable<string> Pictures() => Directory.GetFiles(RES + SCREENS, "*.*", SearchOption.AllDirectories)
            .Select(f => f.Replace('\\', '/').Substring((RES + SCREENS).Length))
            .Where(f => (f.EndsWith(".png", StringComparison.Ordinal) || f.EndsWith(".jpg", StringComparison.Ordinal)) && !f.StartsWith("icons/", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal);

        static string Resource(string picture) => SCREENS + Path.ChangeExtension(picture, null);

        static string Mib(long bytes) => (bytes / 1048576.0).ToString("0.00", CultureInfo.InvariantCulture) + " MiB";

        [Test]
        public void AnIconThatAScreenAndTheHudShowIsInMemoryOnce()
        {
            List<string> huds = Icons(HUD_ICONS), twice = huds.Intersect(Icons(SCREEN_ICONS)).ToList();
            // (how many they are changes as files come and go; these three are on the screens and on the HUD)
            Assert.That(huds, Is.SupersetOf(new[] { "v_medkit", "v_skull", "weapon_sidearm" }), "the icons of the HUD's folder");
            long once = 0;
            foreach (string name in huds)
            {
                Texture2D hud = HudDraw.Tex(name);
                Assert.That(hud, Is.Not.Null, name);
                Assert.That(UiKit.IconTexture(name), Is.SameAs(hud), name + ": one picture for both");
                Assert.That(UiKit.Texture("icons/" + name + ".png"), Is.SameAs(hud), name + ": by the short path too");
                once += Profiler.GetRuntimeMemorySizeLong(hud);
            }
            foreach (string name in twice)
                Assert.That(InMemory(SCREEN_ICONS + name), Is.False, name + ": its second file stays on the disk");
            TestContext.WriteLine(huds.Count + " icons that the screens and the HUD may share: " + Mib(2 * once) + " in two caches, " + Mib(once)
                + " in one; " + twice.Count + " of them have a second file");
            // an icon that only the HUD has, one that only the screens have, one that nobody has
            Assert.That(UiKit.IconTexture("weapon_lever"), Is.Not.Null.And.SameAs(Resources.Load<Texture2D>(HUD_ICONS + "weapon_lever")), "a screen finds the HUD's own too");
            Assert.That(UiKit.IconTexture("v_info"), Is.SameAs(Resources.Load<Texture2D>(SCREEN_ICONS + "v_info")));
            Assert.That(HudDraw.Tex("v_info"), Is.SameAs(UiKit.IconTexture("v_info")));
            Assert.That(UiKit.IconTexture("no_such_icon"), Is.Null);
            Assert.That(HudDraw.Tex("no_such_icon"), Is.Null);
            Assert.That(HudDraw.Tex("no_such_icon", "v_skull"), Is.SameAs(HudDraw.Tex("v_skull")));
        }

        [Test]
        public void ThePicturesOfTheSceneBeforeGoAndTheOnesInUseStay()
        {
            // a lobby shows three pictures, the match before it had its icon (ones that no closed screen of another test still holds)
            List<string> free = Pictures().Where(p => !InMemory(Resource(p))).Take(3).ToList();
            Assert.That(free, Has.Count.EqualTo(3));
            string closed = free[0], asked = free[1], shown = free[2], icon = Icons(HUD_ICONS).First(n => !InMemory(HUD_ICONS + n));
            UiKit.Texture(closed);
            UiKit.Texture(asked);
            HudDraw.Tex(icon);
            onTheScreen = new VisualElement();
            onTheScreen.style.backgroundImage = UiKit.Texture(shown);
            Assert.That(UiKit.ForgetPictures(), Is.Zero, "all of them are the scene's that is up");

            UiKit.NewScene();
            UiKit.Texture(asked);                       // the next scene asks for one of them again
            Assert.That(UiKit.ForgetPictures(), Is.EqualTo(3), "the other three");
            Assert.That(UiKit.ForgetPictures(), Is.Zero, "once");
            Sweep();
            Assert.That(InMemory(Resource(closed)), Is.False, "nobody shows this one now");
            Assert.That(InMemory(HUD_ICONS + icon), Is.False, "nor the match's icon");
            Assert.That(InMemory(Resource(asked)), Is.True, "the scene that is up asked for this one");
            Assert.That(InMemory(Resource(shown)), Is.True, "an element on the screen still shows this one");
            Assert.That(onTheScreen.style.backgroundImage.value.texture != null, Is.True);

            // with the scene's own: the one it asked for too, not the one that is still shown
            Assert.That(UiKit.ForgetPictures(true), Is.EqualTo(1));
            Sweep();
            Assert.That(InMemory(Resource(asked)), Is.False);
            Assert.That(InMemory(Resource(shown)), Is.True);

            // asked for again they are there again, the shown one as the same picture
            Assert.That(UiKit.Texture(closed) != null, Is.True);
            Assert.That(HudDraw.Tex(icon) != null, Is.True);
            Assert.That(UiKit.Texture(shown), Is.SameAs(onTheScreen.style.backgroundImage.value.texture));
            Assert.That(UiKit.ForgetPictures(), Is.Zero, "and they are this scene's now");
        }

        [Test]
        public void AskingForAPictureAllocatesNothing()
        {
            // (a word written in the measured code itself would be made as that code first runs)
            string skull = "v_skull", none = "no_such_icon", gun = "weapon_ar", emblem = "emblem.png";
            void Frame()
            {
                HudDraw.Tex(skull);
                HudDraw.Tex(none, gun);
                UiKit.Texture(emblem);
            }
            Frame();
            Assert.That(() =>
            {
                for (int i = 0; i < 60; i++)
                    Frame();
            }, Is.Not.AllocatingGCMemory(), "a second of drawing");
        }
    }
}
