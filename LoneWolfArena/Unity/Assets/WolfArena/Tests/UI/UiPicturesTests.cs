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
        const string RES = "Assets/WolfArena/Resources/", HUD_ICONS = "Art/Hud/", SCREEN_ICONS = "Art/UI/icons/";

        /// <summary>What a screen holds (as the game's panels hold their elements: a field is a root for the sweep, a local is not).</summary>
        static VisualElement onTheScreen;

        [SetUp]
        public void NothingAskedForYet()
        {
            UiKit.NewScene();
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

        static string Mib(long bytes) => (bytes / 1048576.0).ToString("0.00", CultureInfo.InvariantCulture) + " MiB";

        [Test]
        public void AnIconThatAScreenAndTheHudShowIsInMemoryOnce()
        {
            List<string> twice = Icons(HUD_ICONS).Intersect(Icons(SCREEN_ICONS)).ToList();
            Assert.That(twice, Has.Count.EqualTo(32), "the icons whose file lies in both folders");
            long once = 0;
            foreach (string name in twice)
            {
                Texture2D hud = HudDraw.Tex(name);
                Assert.That(hud, Is.Not.Null, name);
                Assert.That(UiKit.IconTexture(name), Is.SameAs(hud), name + ": one picture for both");
                Assert.That(UiKit.Texture("icons/" + name + ".png"), Is.SameAs(hud), name + ": by the short path too");
                once += Profiler.GetRuntimeMemorySizeLong(hud);
            }
            foreach (string name in twice)
                Assert.That(InMemory(SCREEN_ICONS + name), Is.False, name + ": its second file stays on the disk");
            TestContext.WriteLine(twice.Count + " icons that the screens and the HUD share: " + Mib(2 * once) + " in two caches, " + Mib(once) + " in one");
            // an icon that only the screens have, one that nobody has
            Assert.That(UiKit.IconTexture("v_info"), Is.SameAs(Resources.Load<Texture2D>(SCREEN_ICONS + "v_info")));
            Assert.That(HudDraw.Tex("v_info"), Is.SameAs(UiKit.IconTexture("v_info")));
            Assert.That(UiKit.IconTexture("no_such_icon"), Is.Null);
            Assert.That(HudDraw.Tex("no_such_icon"), Is.Null);
            Assert.That(HudDraw.Tex("no_such_icon", "v_skull"), Is.SameAs(HudDraw.Tex("v_skull")));
        }

        [Test]
        public void ThePicturesOfTheSceneBeforeGoAndTheOnesInUseStay()
        {
            // a lobby shows a name card, the emblem and the logo, a match before it had its skull
            UiKit.Texture("banners/banner_3.png");
            UiKit.Texture("logo.png");
            HudDraw.Tex("v_skull");
            onTheScreen = new VisualElement();
            onTheScreen.style.backgroundImage = UiKit.Texture("emblem.png");
            Assert.That(UiKit.ForgetPictures(), Is.Zero, "all of them are the scene's that is up");

            UiKit.NewScene();
            UiKit.Texture("logo.png");                  // the next scene asks for one of them again
            Assert.That(UiKit.ForgetPictures(), Is.EqualTo(3), "the other three");
            Assert.That(UiKit.ForgetPictures(), Is.Zero, "once");
            Sweep();
            Assert.That(InMemory("Art/UI/banners/banner_3"), Is.False, "nobody shows the name card now");
            Assert.That(InMemory(HUD_ICONS + "v_skull"), Is.False, "nor the skull");
            Assert.That(InMemory("Art/UI/logo"), Is.True, "the scene that is up asked for the logo");
            Assert.That(InMemory("Art/UI/emblem"), Is.True, "an element on the screen still shows the emblem");
            Assert.That(onTheScreen.style.backgroundImage.value.texture != null, Is.True);

            // with the scene's own: the logo too, not the emblem, which is still shown
            Assert.That(UiKit.ForgetPictures(true), Is.EqualTo(1));
            Sweep();
            Assert.That(InMemory("Art/UI/logo"), Is.False);
            Assert.That(InMemory("Art/UI/emblem"), Is.True);

            // asked for again they are there again, the emblem as the same picture
            Assert.That(UiKit.Texture("banners/banner_3.png") != null, Is.True);
            Assert.That(HudDraw.Tex("v_skull") != null, Is.True);
            Assert.That(UiKit.Texture("emblem.png"), Is.SameAs(onTheScreen.style.backgroundImage.value.texture));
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
