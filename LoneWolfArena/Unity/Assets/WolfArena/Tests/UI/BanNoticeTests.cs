using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The ban notice (new in Unity, OWNER CHANGE 15 Dec): ONLINE MATCHES ARE OFF FOR YOUR ACCOUNT, why in plain words
    /// (the reason code's line; the rules line for none or an unknown one), until when in India's clock or FOR GOOD,
    /// TRAINING STILL WORKS., one OK; no HELP and no APPEAL; one notice at a time; OK, the X and Android back close it.
    /// Every code's words and the dates under any culture are BanWordsTests'.
    /// </summary>
    public sealed class BanNoticeTests
    {
        const long DEC18_1600 = 1797609600;         // 18 Dec 2026, 16:00 UTC: 9:30 PM in India

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            BanNotice.ResetForTests();
        }

        [TearDown]
        public void DropTheServices()
        {
            BanNotice.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static List<string> Words(VisualElement under)
        {
            var seen = new List<string>();
            under.Query<Label>().ForEach(l => seen.Add(l.text));
            under.Query<UiButton>().ForEach(b => seen.Add(b.text));
            return seen;
        }

        [Test]
        public void ATimedBanSaysWhyAndUntilWhenInIndiasClock()
        {
            var screen = new VisualElement();
            var n = BanNotice.Show(DEC18_1600, 2, "aim", screen);
            Assert.That(n, Is.Not.Null);
            Assert.That(n.parent, Is.SameAs(screen), "over the screen");
            Assert.That(screen[screen.childCount - 1], Is.SameAs(n), "as its last child");
            Assert.That(BanNotice.Current, Is.SameAs(n));
            Assert.That(n.TitleLabel.text, Is.EqualTo("ONLINE MATCHES ARE OFF FOR YOUR ACCOUNT"));
            Assert.That(n.Q<Label>("BanWhy").text, Is.EqualTo("AIM HELP WAS FOUND IN YOUR MATCHES."));
            Assert.That(n.Q<Label>("BanUntil").text, Is.EqualTo("UNTIL 18 DEC 2026, 9:30 PM IST"));
            Assert.That(n.Q<Label>("BanTraining").text, Is.EqualTo("TRAINING STILL WORKS."));
            Assert.That(n.Q<UiButton>("BanOk").text, Is.EqualTo("OK"));
            Assert.That((n.UntilS, n.Level, n.Reason), Is.EqualTo((DEC18_1600, 2L, "aim")));
            Assert.That(log.Lines, Has.Some.EqualTo("[LoneWolf] ban notice: aim, UNTIL 18 DEC 2026, 9:30 PM IST, level 2"));
        }

        [Test]
        public void ABanWithoutAnEndIsForGood()
        {
            var n = BanNotice.Show(0, 3, "tamper", new VisualElement());
            Assert.That(n.Why.text, Is.EqualTo("YOUR GAME SENT MATCH DATA THAT AN UNCHANGED GAME NEVER SENDS."));
            Assert.That(n.Until.text, Is.EqualTo("FOR GOOD"));
        }

        [TestCase("cheat", "CHEATING.")]
        [TestCase("abuse_chat", "ABUSIVE CHAT.")]
        [TestCase("abuse_voice", "ABUSIVE VOICE CHAT.")]
        [TestCase("name", "AN OFFENSIVE NAME.")]
        [TestCase("leaving", "LEAVING MATCHES AGAIN AND AGAIN.")]
        [TestCase("other", "BREAKING THE GAME'S RULES.")]
        [TestCase("", "BREAKING THE GAME'S RULES.")]
        [TestCase("spam", "BREAKING THE GAME'S RULES.")]
        [TestCase(null, "BREAKING THE GAME'S RULES.")]
        public void EachReasonHasItsLine(string reason, string line)
        {
            var n = BanNotice.Show(DEC18_1600, 1, reason, new VisualElement());
            Assert.That(n.Why.text, Is.EqualTo(line));
            Assert.That(n.Reason, Is.EqualTo(reason ?? ""));
        }

        [Test]
        public void ThePhonesLanguageDoesNotChangeTheDate()
        {
            CultureInfo was = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                var n = BanNotice.Show(DEC18_1600, 1, "cheat", new VisualElement());
                Assert.That(n.Until.text, Is.EqualTo("UNTIL 18 DEC 2026, 9:30 PM IST"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = was;
            }
        }

        /// <summary>No HELP, no APPEAL, no FAQ (OWNER CHANGE 15 Dec): the X and OK are its only buttons.</summary>
        [Test]
        public void ItHasNoHelpAndNoAppeal()
        {
            var n = BanNotice.Show(DEC18_1600, 1, "abuse_chat", new VisualElement());
            var buttons = new List<string>();
            n.Query<UiButton>().ForEach(b => buttons.Add(b.name));
            Assert.That(buttons, Is.EquivalentTo(new[] { "Close", "BanOk" }));
            foreach (string w in Words(n))
            {
                Assert.That(w, Does.Not.Contain("HELP"));
                Assert.That(w, Does.Not.Contain("APPEAL"));
                Assert.That(w, Does.Not.Contain("FAQ"));
            }
        }

        [Test]
        public void OkTheXAndBackCloseIt()
        {
            var screen = new VisualElement();
            var n = BanNotice.Show(DEC18_1600, 1, "cheat", screen);
            int closed = 0;
            n.Closed += () => closed++;
            n.Ok.EmitPressed();
            Assert.That(n.IsClosed && n.parent == null && closed == 1, Is.True, "OK");
            Assert.That(BanNotice.Current, Is.Null);
            n.Ok.EmitPressed();
            Assert.That(closed, Is.EqualTo(1), "once");

            n = BanNotice.Show(DEC18_1600, 1, "cheat", screen);
            n.X.EmitPressed();
            Assert.That(n.IsClosed && n.parent == null, Is.True, "the X");
            Assert.That(BanNotice.Current, Is.Null);

            n = BanNotice.Show(DEC18_1600, 1, "cheat", screen);
            Assert.That(BanNotice.Back(), Is.True, "Android back closes it");
            Assert.That(n.IsClosed && n.parent == null, Is.True);
            Assert.That(BanNotice.Back(), Is.False, "then the screen's own back goes on");
        }

        [Test]
        public void OneNoticeAtATime()
        {
            var screen = new VisualElement();
            var first = BanNotice.Show(DEC18_1600, 1, "cheat", screen);
            var second = BanNotice.Show(0, 2, "aim", screen);
            Assert.That(first.IsClosed, Is.True);
            Assert.That(first.parent, Is.Null);
            Assert.That(BanNotice.Current, Is.SameAs(second));
            Assert.That(screen.Query<BanNotice>().ToList().Count, Is.EqualTo(1));
        }

        [Test]
        public void OverAScreenItGoesOnTheScreensDocument()
        {
            var doc = new VisualElement { name = "Document" };
            var screen = new VisualElement { name = "Screen" };
            doc.Add(screen);
            doc.Add(new VisualElement { name = "Toast" });
            var n = BanNotice.ShowOver(screen, DEC18_1600, 1, "cheat");
            Assert.That(n.parent, Is.SameAs(doc), "the screen's parent");
            Assert.That(doc[doc.childCount - 1], Is.SameAs(n), "its last child: over the screen and what came after it");
            var alone = new VisualElement();
            n = BanNotice.ShowOver(alone, DEC18_1600, 1, "cheat");
            Assert.That(n.parent, Is.SameAs(alone), "a screen in no document: over the screen itself");
            Assert.That(BanNotice.Current, Is.SameAs(n));
            Assert.That(BanNotice.ShowOver(null, DEC18_1600, 1, "cheat"), Is.Null, "nothing without a screen");
            Assert.That(BanNotice.Current, Is.SameAs(n), "the one shown stays");
        }

        [Test]
        public void ItGoesWhereTheScreenSaysAndClosesWithIt()
        {
            var layer = new VisualElement();
            BanNotice.Layer = () => layer;
            var n = BanNotice.Show(DEC18_1600, 1, "name");
            Assert.That(n.parent, Is.SameAs(layer));
            Assert.That(BanNotice.Show(DEC18_1600, 1, "name", null), Is.Null, "nothing without a screen");
            Assert.That(BanNotice.Current, Is.SameAs(n), "the one shown stays");
        }

        [Test]
        public void WithNoLayerItGoesOnTheScenesUiNeverOnTheKeyboardsLayer()
        {
            Services.Register<IClock>(new FakeClock { Ms = 1000 });
            KeyboardLift.Ensure(fonts);
            VisualElement keyboard = KeyboardLift.Document.rootVisualElement;
            var host = new UnityEngine.GameObject("BanHost");
            try
            {
                BanNotice.Show(DEC18_1600, 1, "cheat");
                Assert.That(keyboard.Q<BanNotice>(), Is.Null, "no scene UI: still never on the keyboard lift's layer");
                VisualElement root = UiRoot.Create(host.transform, fonts).rootVisualElement;
                var n = BanNotice.Show(DEC18_1600, 1, "cheat");
                Assert.That(n, Is.Not.Null);
                Assert.That(n.panel, Is.SameAs(root.panel), "on the app's panel, with the scene's UI");
                Assert.That(keyboard.Q<BanNotice>(), Is.Null, "never on the keyboard lift's layer: it outlives the scene");
            }
            finally
            {
                BanNotice.Current?.Close();
                UnityEngine.Object.DestroyImmediate(host);
                KeyboardLift.ResetForTests();
            }
        }
    }
}
