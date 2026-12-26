using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game.World;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The page GUNS as a player uses it: its door in the lobby's bottom bar, the classes and their guns, a gun's name and
    /// nothing to study beside it, the finger on the gun, TRY IT (the training with that gun, and back to the same gun, once), and that it
    /// closes like every page. How the gun looks is the app's to show (GunsSceneTests).
    /// </summary>
    public class GunsPageTests
    {
        static readonly Vector2 VIEW = new Vector2(1600f, 720f);

        UiFonts fonts;
        FakeAudio audio;
        FakeFiles files;
        FakeClock clock;
        FakeLog log;
        GameState game;

        static List<string> Guns => Weapons.GunIds();

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
        }

        [TearDown]
        public void DropTheServices()
        {
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Lobby Make()
        {
            var view = new Lobby();
            view.Ready(VIEW);
            return view;
        }

        static GunsPage OpenByTheDoor(Lobby view)
        {
            view.BottomBar.Q<UiButton>("GunsButton").EmitPressed();
            GunsPage page = GunsPage.Of(view);
            Assert.That(page, Is.Not.Null, "the door opens the page");
            return page;
        }

        static string Text(GunsPage page, string node) => page.Q<Label>(node).text;

        static List<string> Cards(GunsPage page) =>
            page.Query<UiButton>().ToList().Where(b => b.name.StartsWith("GunCard_", StringComparison.Ordinal)).Select(b => b.name.Substring(8)).ToList();

        [Test]
        public void TheDoorOpensItOnThePlayersOwnGun()
        {
            game.Settings["last_pick"] = "kar98k";
            Lobby view = Make();
            Assert.That(GunsPage.Of(view), Is.Null);
            Assert.That(view.BottomBar.Q<UiButton>("GunsButton").text, Is.EqualTo("GUNS"));
            GunsPage page = OpenByTheDoor(view);
            Assert.That(page.Gun, Is.EqualTo("kar98k"));
            Assert.That(page.Q<Label>("PageTitle").text, Is.EqualTo("GUNS"));
            Assert.That(view.ModalOpen(), Is.True, "over the lobby: the hero is not turned under it");
            Assert.That(view.Bare(), Is.False);
            view.GoBack();
            Assert.That(GunsPage.Of(view), Is.Null, "Android back closes it");
            page = OpenByTheDoor(view);
            page.Q<UiButton>("Close").EmitPressed();
            Assert.That(GunsPage.Of(view), Is.Null, "and the X");
            Assert.That(view.Bare(), Is.True);
        }

        [Test]
        public void EveryClassShowsItsGunsAndEveryGunItsName()
        {
            GunsPage page = OpenByTheDoor(Make());
            var seen = new List<string>();
            foreach ((string of, string word) in GunWords.CLASSES)
            {
                UiButton tab = page.Q<UiButton>("GunClass_" + of);
                Assert.That(tab.text, Is.EqualTo(word));
                tab.EmitPressed();
                Assert.That(GV.Truthy(UiLayout.GetMeta(tab, "on")), Is.True, word + " is lit");
                List<string> cards = Cards(page);
                Assert.That(cards, Is.EqualTo(GunWords.GunsOf(GunWords.ClassOf(cards[0]))), word);
                Assert.That(cards, Does.Contain(page.Gun), "a gun of this class is on the page");
                foreach (string id in cards)
                {
                    page.Q<UiButton>("GunCard_" + id).EmitPressed();
                    Assert.That(page.Gun, Is.EqualTo(id));
                    Assert.That(page.View.Gun, Is.EqualTo(id), "the big one is the same");
                    Assert.That(Text(page, "GunName"), Is.EqualTo(Weapons.DEFS[id].Name));
                }
                seen.AddRange(cards);
            }
            Assert.That(seen, Is.EquivalentTo(Guns), "every gun of the game, the one on the hip too");
        }

        /// No tables, bars and lines of a gun. The page's words are its title, the classes, the guns' names, the two
        /// buttons and MY GUN; no number stands on it but in a gun's name.
        [Test]
        public void ThePageSaysAGunsNameAndNothingToStudy()
        {
            Lobby view = Make();
            GunsPage page = OpenByTheDoor(view);
            foreach (string id in Guns)
            {
                page.Show(id);
                var said = page.Query<Label>().ToList().Select(l => l.text).Where(t => !string.IsNullOrEmpty(t)).ToList();
                said.AddRange(page.Query<UiButton>().ToList().Select(b => b.text).Where(t => !string.IsNullOrEmpty(t)));
                var may = new List<string> { GunsPage.TITLE, GunsPage.TRY, GunsPage.MAKE_MINE, Weapons.DEFS[id].Name };
                may.AddRange(GunWords.CLASSES.Select(c => c.word));
                Assert.That(said.Except(may), Is.Empty, id);
                Assert.That(page.Query<Canvas2D>().ToList().Where(c => c.name.StartsWith("Gun", StringComparison.Ordinal) && !c.name.StartsWith("GunCard_", StringComparison.Ordinal)).Select(c => c.name),
                    Is.EqualTo(new[] { "GunMine" }), id + ": nothing else is drawn on the page");
            }
        }

        [Test]
        public void NothingIsLockedAndNothingIsForSale()
        {
            GunsPage page = OpenByTheDoor(Make());
            foreach ((string of, string _) in GunWords.CLASSES)
            {
                page.Q<UiButton>("GunClass_" + of).EmitPressed();
                foreach (UiButton b in page.Query<UiButton>().ToList())
                    Assert.That(b.Disabled, Is.False, b.name);
                foreach (Label l in page.Query<Label>().ToList())
                    foreach (string word in new[] { "BUY", "COIN", "DIAMOND", "LOCK", "LEVEL", "SKIN", "%", "RS", "\u20b9" })
                        Assert.That(l.text, Does.Not.Contain(word));
            }
        }

        [Test]
        public void TryItStartsTheTrainingWithThisGunAndComesBackToIt()
        {
            game.Settings["last_pick"] = "ar";
            Lobby view = Make();
            GunsPage page = OpenByTheDoor(view);
            page.Show("sidearm");
            page.Q<UiButton>("GunTry").EmitPressed();
            Assert.That(view.Match, Is.Not.Null, "the match card loads");
            Assert.That(game.Practice, Is.True);
            Assert.That(game.TryGun, Is.EqualTo("sidearm"));
            Assert.That(game.Settings["last_pick"], Is.EqualTo("ar"), "the player's own pick stays");
            Assert.That(GunsPage.Of(view), Is.Null, "the page is closed");

            game.TryGun = "";                               // (the match took it)
            Lobby back = Make();
            Assert.That(GunsPage.Of(back), Is.Not.Null, "back from the training: the page again");
            Assert.That(GunsPage.Of(back).Gun, Is.EqualTo("sidearm"), "on the same gun");
            Assert.That(game.Practice, Is.False);
            back.GoBack();
            Assert.That(GunsPage.Of(Make()), Is.Null, "once: the next lobby is a lobby");
        }

        // the gun the pick opens on after the app's next start (Arena.PreselectedPick reads this setting: ArenaPickTests)
        string PickAtTheNextStart()
        {
            var next = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            next.LoadAll();
            return next.Settings["last_pick"] as string;
        }

        static bool Shown(VisualElement e) => e.style.display != DisplayStyle.None;

        /// Whether `id`'s card has the teal corner at its upper left, along the plate's cut: clear of a long gun's muzzle.
        static bool HasTheOwnCorner(Lobby view, GunsPage page, string id)
        {
            var ci = new RecordingCanvas { Size = GunsLayout.Card(0).size };
            view.CanvasOf(page.Q<UiButton>("GunCard_" + id)).DrawTo(ci);
            return ci.Calls.Any(c => c.Op == "draw_colored_polygon" && (Color)c["color"] == UiKit.ACCENT_LINE
                && ((Vector2[])c["points"]).Contains(new Vector2(GunsPage.OWN_CORNER, 0f)) && ((Vector2[])c["points"]).Contains(new Vector2(0f, GunsPage.OWN_CORNER)));
        }

        [Test]
        public void AGunIsMadeOnesOwnWithOnePress_WrittenAtOnce()
        {
            game.Settings["last_pick"] = "ar";
            Lobby view = Make();
            GunsPage page = OpenByTheDoor(view);
            UiButton make = page.Q<UiButton>("GunMakeMine");
            VisualElement plate = page.Q("GunMine");
            Assert.That(page.Own, Is.EqualTo("ar"));
            Assert.That((Shown(make), Shown(plate)), Is.EqualTo((false, true)), "on the own gun: a plate that says so, no button");
            Assert.That(plate.pickingMode, Is.EqualTo(PickingMode.Ignore));

            page.Show("sg");
            Assert.That((Shown(make), Shown(plate)), Is.EqualTo((true, false)));
            Assert.That(make.Q<Label>("Caption").text, Is.EqualTo("MAKE IT MY GUN"));
            Assert.That(game.Settings["last_pick"], Is.EqualTo("ar"), "looking at a gun changes nothing");
            int sounds = audio.Played.Count;
            make.EmitPressed();
            Assert.That((game.Settings["last_pick"] as string, page.Own), Is.EqualTo(("sg", "sg")));
            Assert.That(PickAtTheNextStart(), Is.EqualTo("sg"), "in the settings' file at once");
            Assert.That((Shown(make), Shown(plate)), Is.EqualTo((false, true)));
            Assert.That(audio.Played.Skip(sounds).Select(p => p.name), Is.EqualTo(new[] { "ui_select" }), "one sound");
            page.Show("ar");
            Assert.That(Shown(make), Is.True, "the one before can be made it again");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("sg"));
        }

        [Test]
        public void TheOwnGunsCardHasTheCorner_AlsoInAClassJustOpened()
        {
            game.Settings["last_pick"] = "ar";
            Lobby view = Make();
            GunsPage page = OpenByTheDoor(view);
            Assert.That(Cards(page).Where(id => HasTheOwnCorner(view, page, id)), Is.EqualTo(new[] { "ar" }));
            page.Show("sg");
            Assert.That(Cards(page).Where(id => HasTheOwnCorner(view, page, id)), Is.Empty);
            page.MakeMine();
            Assert.That(Cards(page).Where(id => HasTheOwnCorner(view, page, id)), Is.EqualTo(new[] { "sg" }));
            page.ShowClass(GunWords.ClassOf("ar"));
            Assert.That(Cards(page).Where(id => HasTheOwnCorner(view, page, id)), Is.Empty, "the old one's is gone");
            page.ShowClass(GunWords.ClassOf("sg"));
            Assert.That(Cards(page).Where(id => HasTheOwnCorner(view, page, id)), Is.EqualTo(new[] { "sg" }));
        }

        [Test]
        public void ItsCardPopsOnceAndComesToRest()
        {
            Lobby view = Make();
            GunsPage page = OpenByTheDoor(view);
            page.Show("sg");
            page.MakeMine();
            UiButton card = page.Q<UiButton>("GunCard_sg");
            float most = 0f;
            for (int k = 0; k < 24; k++)
            {
                page.Process(0.01);
                most = Mathf.Max(most, card.style.scale.value.value.x);
                if (k == 11)
                    Assert.That(most, Is.EqualTo(1f + GunsPage.POP).Within(1e-3f), "at its largest after 0.12 s");
            }
            page.Process(0.01);
            Assert.That(most, Is.EqualTo(1f + GunsPage.POP).Within(1e-3f));
            Assert.That(card.style.scale.keyword, Is.EqualTo(StyleKeyword.Null), "at rest: no scale of its own");
        }

        /// The pistol on the hip is everybody's: the gun pick does not offer it.
        [Test]
        public void OnlyAGunOfTheGunPickCanBeMadeOnesOwn()
        {
            game.Settings["last_pick"] = "smg";
            GunsPage page = OpenByTheDoor(Make());
            foreach (string id in Guns)
            {
                page.Show(id);
                bool may = Weapons.PICKABLE.Contains(id);
                Assert.That((Shown(page.Q("GunMakeMine")), Shown(page.Q("GunMine"))), Is.EqualTo((may && id != "smg", id == "smg")), id);
            }
            page.Show(Weapons.SIDEARM);
            page.MakeMine();
            Assert.That((game.Settings["last_pick"] as string, page.Own), Is.EqualTo(("smg", "smg")));
        }

        [Test]
        public void TheTrainingFromTheModePageIsAsEver()
        {
            Lobby view = Make();
            view.StartPractice();
            Assert.That(game.Practice, Is.True);
            Assert.That(game.TryGun, Is.Empty);
            Assert.That(GunsPage.Of(Make()), Is.Null, "and leads back to the lobby");
        }

        [Test]
        public void ANoticeOfTheLastMatchComesBeforeThePage()
        {
            GunsPage.Tried = "ak";
            GameScenes.PendingNotice = ("MATCH", "THE MATCH COULD NOT START");
            Lobby view = Make();
            Assert.That(view.Dialogs.Modal, Is.Not.Null);
            Assert.That(GunsPage.Of(view), Is.Null, "the notice stays readable");
            Assert.That(GunsPage.Tried, Is.Empty);
        }

        [Test]
        public void AnUnknownGunOpensOnThePlayersOwn()
        {
            Lobby view = Make();
            game.Settings["last_pick"] = "gone";
            Assert.That(GunsPage.Open(view, "nothing").Gun, Is.EqualTo(Weapons.DEFAULT_PICK));
            Assert.That(GunsPage.Open(view, "fists").Gun, Is.EqualTo(Weapons.DEFAULT_PICK), "the fists are no gun");
        }

        [Test]
        public void TheFingerTurnsTheGunAndAShortTapDoesNot()
        {
            GunsPage page = OpenByTheDoor(Make());
            GunWindow window = page.Q<GunWindow>("GunWindow");
            window.Down(1, new Vector2(100f, 100f));
            Assert.That(page.View.Turn.Held, Is.True);
            window.Down(2, new Vector2(300f, 100f));
            Assert.That(window.Finger, Is.EqualTo(1), "one finger at a time");
            window.Up(2, new Vector2(300f, 100f));
            Assert.That(page.View.Turn.Held, Is.True, "the other finger's lift changes nothing");
            window.Up(1, new Vector2(100f, 100f));
            Assert.That(page.View.Turn.Held, Is.False);
        }

        /// pick_<id>: every gun of the game once, in colour, for the cards here and in the gun pick (tools/guns). A picture and no
        /// glyph: packed on the phone, and as large as the phone draws it, so there are no smaller copies, and cut to the gun: no empty
        /// room round it that would make it small on its card. (Its own .meta says so:
        /// no import rule speaks for this folder.)
        [Test]
        public void EveryGunHasItsPictureInColourAndItIsALightOne()
        {
            const string folder = "Assets/WolfArena/Resources/Art/guns/";
            var files = new List<string>();
            foreach (string path in Directory.GetFiles(folder, "pick_*.png"))
                files.Add(Path.GetFileNameWithoutExtension(path).Substring(5));
            Assert.That(files, Is.EquivalentTo(Weapons.GunIds()));
            foreach (string id in files)
            {
                string path = folder + "pick_" + id + ".png";
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
                Assert.That(android.overridden && android.format == TextureImporterFormat.ASTC_6x6, Is.True, path + ": packed on the phone");
                Assert.That(ti.mipmapEnabled || ti.isReadable, Is.False, path + ": one copy in memory");
                Assert.That(ti.wrapMode == TextureWrapMode.Clamp && ti.alphaIsTransparency, Is.True, path + ": clean edges");
                ti.GetSourceTextureWidthAndHeight(out int w, out int h);
                Assert.That(w == 512 && h <= 288 || h == 288 && w <= 512, Is.True, path + ": sharp on a tall screen " + w + "x" + h);
                var t = new Texture2D(2, 2);
                t.LoadImage(File.ReadAllBytes(path));
                Color32[] px = t.GetPixels32();
                UnityEngine.Object.DestroyImmediate(t);
                bool Any(int x, int y, int dx, int dy, int n) => Enumerable.Range(0, n).Any(k => px[(y + dy * k) * w + x + dx * k].a > 60);
                Assert.That(Enumerable.Range(0, 6).Any(k => Any(k, 0, 0, 1, h)) && Enumerable.Range(w - 6, 6).Any(k => Any(k, 0, 0, 1, h)), Is.True, path + ": the gun from side to side");
                Assert.That(Enumerable.Range(0, 6).Any(k => Any(0, k, 1, 0, w)) && Enumerable.Range(h - 6, 6).Any(k => Any(0, k, 1, 0, w)), Is.True, path + ": and from top to bottom");
                var canvas = new RecordingCanvas();
                GunsPage.Picture(canvas, id, new Rect(0f, 0f, w, h), 1f);
                Assert.That(((Texture2D)canvas.Calls[0]["texture"]).name, Is.EqualTo("pick_" + id), "the cards draw it");
            }
        }

        /// The gun's and its ground's shaders are made by the phone's own compiler: the pictures we look at come from a desk's.
        [Test]
        public void ItsShadersCompileForAPhone()
        {
            foreach (string shader in new[] { "GunShow", "GunGround" })
            {
                ShaderData.Pass pass = ShaderUtil.GetShaderData(Resources.Load<Shader>(shader)).GetSubshader(0).GetPass(0);
                foreach (ShaderCompilerPlatform on in new[] { ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.Vulkan })
                {
                    ShaderData.VariantCompileInfo made = pass.CompileVariant(ShaderType.Vertex, Array.Empty<string>(), on, BuildTarget.Android);
                    Assert.That(made.Success, Is.True, shader + " on " + on + ": " + string.Join("; ", made.Messages.Select(m => m.message)));
                    Assert.That(made.ShaderData.Length, Is.GreaterThan(200), shader + " on " + on);
                }
            }
        }

        [Test]
        public void AFrameOfThePageAllocatesNothing()
        {
            Lobby view = Make();
            GunsPage page = OpenByTheDoor(view);
            for (int k = 0; k < 5; k++)
                page.Process(1.0 / 60.0);
            Assert.That(() => page.Process(1.0 / 60.0), Is.Not.AllocatingGCMemory());
            Assert.That(() => { GunsPage.Of(view); }, Is.Not.AllocatingGCMemory());
        }
    }
}
