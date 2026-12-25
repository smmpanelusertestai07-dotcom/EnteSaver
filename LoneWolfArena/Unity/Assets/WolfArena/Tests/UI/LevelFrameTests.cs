// EditMode tests of the frame round a player's picture by his level (LevelFrame.cs over Core.Rules/LevelFrames.cs) and of its sheet.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class LevelFrameTests
    {
        const string FILE = "Assets/WolfArena/Resources/Art/Look/level_frames.png";

        UiFonts fonts;
        GameState game;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            LobbyHooks.LevelFrames = true;              // (the app's)
            fonts = new UiFonts();
            var log = new FakeLog();
            var clock = new FakeClock();
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            Services.Register<IUiFonts>(fonts);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
        }

        [TearDown]
        public void DropTheServices()
        {
            LobbyHooks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static List<CanvasCall> Banner(long level, out Texture sheet)
        {
            var info = new GDict { ["name"] = "Asha", ["avatar"] = "wolf", ["banner"] = "default", ["level"] = level };
            PlayerBanner b = PlayerBanner.Make(info, 340f, 60f);
            var ci = new RecordingCanvas { Size = new Vector2(340f, 60f) };
            PlayerBanner.Paint(ci, new Vector2(340f, 60f), b.Look, info, false, 5f, 50f);
            sheet = UiKit.Texture(LevelFrame.SHEET);
            Texture its = sheet;
            return ci.Calls.Where(c => c.Has("texture") && ReferenceEquals(c["texture"], its)).ToList();
        }

        [TestCase(1L, -1)]
        [TestCase(2L, 0)]
        [TestCase(12L, 2)]
        [TestCase(20L, 4)]
        [TestCase(70L, 7)]
        public void ANameCardShowsTheFrameOfItsPlayersLevel(long level, int frame)
        {
            List<CanvasCall> drawn = Banner(level, out Texture sheet);
            Assert.That(sheet, Is.Not.Null);
            if (frame < 0)
            {
                Assert.That(drawn, Is.Empty);
                return;
            }
            Assert.That(drawn.Count, Is.EqualTo(1));
            Assert.That((Rect)drawn[0]["src_rect"], Is.EqualTo(new Rect(frame % 4 * 128f, frame / 4 * 128f, 128f, 128f)));
        }

        [Test]
        public void OnlyTheAppShowsThem()
        {
            LobbyHooks.LevelFrames = false;
            Assert.That(Banner(50L, out _), Is.Empty);
            Assert.That(LevelFrame.Has(50L), Is.False);
        }

        [Test]
        public void ThePictureLiesInTheFramesOpening()
        {
            Rect open = LevelFrame.Opening(new Rect(10f, 20f, 80f, 80f));
            Assert.That(open, Is.EqualTo(new Rect(20f, 30f, 60f, 60f)));
        }

        /// The sheet: eight frames, each closed all round, each with an empty opening, no two alike.
        [Test]
        public void EveryFrameIsClosedAndEmptyInTheMiddle()
        {
            var t = new Texture2D(2, 2);
            try
            {
                Assert.That(t.LoadImage(File.ReadAllBytes(FILE)), Is.True);
                Assert.That((t.width, t.height), Is.EqualTo((512, 256)));
                var seen = new HashSet<Color32>();
                for (int i = 0; i < LevelFrames.LEVELS.Count; i++)
                {
                    int x0 = i % 4 * 128, y0 = 256 - (i / 4 + 1) * 128;
                    for (int k = 22; k < 106; k += 6)
                    {
                        foreach ((int x, int y) in new[] { (k, 9), (k, 118), (9, k), (118, k) })
                            Assert.That(t.GetPixel(x0 + x, y0 + y).a, Is.GreaterThan(0.9f), LevelFrames.NAMES[i] + " at " + x + ", " + y);
                        for (int m = 22; m < 106; m += 12)
                            Assert.That(t.GetPixel(x0 + k, y0 + m).a, Is.Zero, LevelFrames.NAMES[i] + ": its opening at " + k + ", " + m);
                    }
                    Assert.That(seen.Add(t.GetPixel(x0 + 40, y0 + 9)), Is.True, LevelFrames.NAMES[i]);
                }
            }
            finally
            {
                Object.DestroyImmediate(t);
            }
        }

        [Test]
        public void TheSheetIsPackedOnThePhoneAndHasMipmaps()
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(FILE);
            Assert.That((ti.mipmapEnabled, ti.isReadable, ti.ignoreMipmapLimit, ti.alphaIsTransparency), Is.EqualTo((true, false, true, true)));
            TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
            Assert.That((android.overridden, android.format), Is.EqualTo((true, TextureImporterFormat.ASTC_4x4)));
        }

        [Test]
        public void TheSoundOfANewLevelIsThere() =>
            Assert.That(Resources.Load<AudioClip>("Audio/" + ResultsScreen.LEVEL_SOUND), Is.Not.Null);
    }
}
