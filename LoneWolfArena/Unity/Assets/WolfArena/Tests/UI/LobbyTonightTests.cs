// EditMode tests of the lobby's line about the next cup (LobbyTonight.cs): it stands under TODAY where nothing else is, says when the
// cup begins, its name, its entry and how many are in, opens that cup with one tap, and is not there without a cup.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyTonightTests
    {
        const long START = FakeCupsLink.START, MIN = FakeCupsLink.MIN;
        CupsScreen screen;

        [SetUp]
        public void SetUp() => screen = new CupsScreen();

        [TearDown]
        public void TearDown() => screen.Dispose();

        static CupCard Cup(string name, int n = 0, string me = "", int entry = 0, long start = START) =>
            new CupCard { Cid = FakeCupsLink.FREE, Name = name, Start = start, Players = n, Me = me, Entry = entry, Phase = CupsRules.SIGN, Least = 4, Most = 8 };

        void Said(params CupCard[] cups) => screen.Link.ListSaid = new CupsAnswer { Ok = true, List = cups.ToList() };

        // the app's lobby (TODAY and this line), over the stand-in for the server
        Lobby Make(float wide = 1280f)
        {
            LobbyHooks.Today = true;
            var view = new Lobby();
            view.Ready(new Vector2(wide, 720f));
            return view;
        }

        static LobbyTonight Line(Lobby view) => (LobbyTonight)view.Q(LobbyTonight.NAME);

        sealed class PlainMetrics : ITextMetrics
        {
            public float StringWidth(string kind, string text, int size) => 0.55f * size * (text?.Length ?? 0);
            public float Ascent(string kind, int size) => 0.95f * size;
            public float Descent(string kind, int size) => 0.25f * size;
        }

        // the game's own fonts
        sealed class OwnLetters : ITextMetrics
        {
            public float StringWidth(string kind, string text, int size) => UiKit.StringWidth(kind, text, size);
            public float Ascent(string kind, int size) => 0.95f * size;
            public float Descent(string kind, int size) => 0.25f * size;
        }

        static List<CanvasCall> Drawn(LobbyTonight line, ITextMetrics ruler = null)
        {
            var ci = new RecordingCanvas(ruler ?? new PlainMetrics()) { Size = new Vector2(LobbyTonight.W, LobbyTonight.H) };
            line.Tile.Q<Canvas2D>().DrawTo(ci);
            return ci.Calls;
        }

        static string Words(LobbyTonight line) => string.Join(" | ", Drawn(line).Where(c => c.Op == "draw_string").Select(c => (string)c["text"]));

        [Test]
        public void ItSaysWhenWhatForHowMuchAndHowMany()
        {
            Said(Cup("SUNDAY LEAGUE", 7));
            LobbyTonight line = Line(Make());
            Assert.That(UiLayout.IsVisible(line), Is.True);
            Assert.That(Words(line), Is.EqualTo("TONIGHT 8:00 PM | FREE | 7 IN | SUNDAY LEAGUE"));
            Assert.That(Drawn(line).Where(c => c.Op == "draw_string").All(c => Convert.ToInt32(c["font_size"]) >= 17), Is.True, "nothing small");
        }

        [Test]
        public void ALongNameIsCutBeforeTheNumber()
        {
            Said(Cup("THE LAST NIGHT OF THE YEAR".Substring(0, 24), 3, CupsRules.IN, 50));
            string words = Words(Line(Make()));
            Assert.That(words, Does.StartWith("TONIGHT 8:00 PM | 50 COINS | YOU'RE IN | THE LAST NIGHT"));
            Assert.That(words, Does.EndWith("..."));
        }

        /// A name too long for its room is one size smaller before it loses a letter, and it never comes nearer than 10 to what is said beside
        /// it: with a ruler of equal letters and with the game's own.
        [Test]
        public void ANameKeepsItsLettersAsLongAsTheyFitAndStaysClearOfTheNumber([Values(false, true)] bool ownLetters)
        {
            ITextMetrics ruler = ownLetters ? (ITextMetrics)new OwnLetters() : new PlainMetrics();
            int whole = 0, smaller = 0, cut = 0;
            for (int n = 1; n <= 24; n++)
            {
                CupBar.ResetForTests();
                string name = "THE LAST MOON OF THE YEAR".Substring(0, n).Trim();
                Said(Cup(name, 3, CupsRules.IN, 50));
                List<CanvasCall> said = Drawn(Line(Make()), ruler).Where(c => c.Op == "draw_string").ToList();
                CanvasCall how = said[2], shown = said[3];
                string text = (string)shown["text"];
                int size = Convert.ToInt32(shown["font_size"]);
                double free = LobbyTonight.W - 26.0 - ruler.StringWidth("heavy", (string)how["text"], 17) - 10.0;
                Assert.That(ruler.StringWidth("bold", text, size), Is.LessThanOrEqualTo(free + 0.01), text + " is clear of " + how["text"]);
                Assert.That(size, Is.EqualTo(ruler.StringWidth("bold", name, 18) <= free ? 18 : 17), text);
                Assert.That(text == name, Is.EqualTo(ruler.StringWidth("bold", name, 17) <= free), text);
                if (text != name) cut++;
                else if (size == 18) whole++;
                else smaller++;
            }
            Assert.That(whole, Is.GreaterThanOrEqualTo("SUNDAY LEAGUE".Length), "most names are whole and large");
            Assert.That(smaller + cut, Is.GreaterThan(0), "and the longest are not");
        }

        [Test]
        public void WithoutACupOrWithoutThePageItIsNotThere()
        {
            Said();
            Assert.That(UiLayout.IsVisible(Line(Make())), Is.False);
            CupBar.ResetForTests();
            Said(Cup("NIGHT CUP"));
            screen.Link.On = false;
            Lobby view = Make();
            Assert.That(UiLayout.IsVisible(Line(view)), Is.False);
            screen.Link.On = true;
            Line(view).Follow();
            Assert.That(UiLayout.IsVisible(Line(view)), Is.True, "the owner turned the page on");
            screen.Link.On = false;
            Line(view).Follow();
            Assert.That(UiLayout.IsVisible(Line(view)), Is.False);
            LobbyHooks.Today = false;
            var bare = new Lobby();
            bare.Ready(new Vector2(1280f, 720f));
            Assert.That(Line(bare), Is.Null, "only the app has it");
        }

        [Test]
        public void TheListIsAskedForAgainEveryTenMinutes()
        {
            Said(Cup("NIGHT CUP", 2));
            LobbyTonight line = Line(Make());
            int Lists() => screen.Link.Asked.Count(x => x == "list");
            Assert.That(Lists(), Is.EqualTo(1));
            Said(Cup("NIGHT CUP", 5));
            screen.Link.NowMs += 10 * MIN - 1000;
            line.Follow();
            Assert.That((Lists(), Words(line)), Is.EqualTo((1, "TONIGHT 8:00 PM | FREE | 2 IN | NIGHT CUP")));
            screen.Link.NowMs += 1000;
            line.Follow();
            Assert.That((Lists(), Words(line)), Is.EqualTo((2, "TONIGHT 8:00 PM | FREE | 5 IN | NIGHT CUP")));
            screen.Link.NowMs = START;
            line.Follow();
            Assert.That(UiLayout.IsVisible(line), Is.False, "it has begun");
        }

        [Test]
        public void AServerThatDoesNotAnswerIsNotAskedEverySecond()
        {
            screen.Link.ListSaid = FakeCupsLink.No("net");
            LobbyTonight line = Line(Make());
            for (int i = 0; i < 60; i++)
            {
                screen.Link.NowMs += 1000;
                line.Follow();
            }
            Assert.That(screen.Link.Asked.Count(x => x == "list"), Is.EqualTo(1));
            Assert.That(UiLayout.IsVisible(line), Is.False);
        }

        [Test]
        public void ATapOpensThatCup()
        {
            Said(Cup("NIGHT CUP", 2));
            Lobby view = Make();
            Assert.That(view.Dialogs.Modal, Is.Null, "nothing opens by itself");
            screen.Link.Said[""] = FakeCupsLink.Cup("free_in");
            Line(view).Tile.EmitPressed();
            Assert.That(CupsPage.Of(view).Cid, Is.EqualTo(FakeCupsLink.FREE));
        }

        [Test]
        public void ItCoversNothingAndNothingCoversIt([Values(1280, 1600, 1607)] int wide)
        {
            Said(Cup("NIGHT CUP", 2));
            using var window = new GodotWindow(screen.Phone.Fonts, wide, 720);
            Lobby view = window.Show(Make(wide));
            window.LayOut();
            Rect line = Line(view).worldBound;
            Assert.That(line.width, Is.EqualTo(LobbyTonight.W).Within(1f));
            Assert.That(line.yMin, Is.GreaterThanOrEqualTo(view.Q("TodayCard").worldBound.yMax));
            var others = new List<string>();
            view.Query<VisualElement>().ForEach(b =>
            {
                bool there = b is UiButton || b is Label;
                for (VisualElement e = b; there && e != null; e = e.hierarchy.parent)
                    there = UiLayout.IsVisible(e) && !(e is LobbyTonight);
                if (there && b.worldBound.width > 0f && b.worldBound.Overlaps(line))
                    others.Add(b.name + " " + b.worldBound);
            });
            Assert.That(others, Is.Empty, string.Join(", ", others));
        }

        [Test]
        public void WhileNothingChangesNothingIsAllocated()
        {
            Said(Cup("NIGHT CUP", 2));
            LobbyTonight line = Line(Make());
            line.Follow();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
                line.Follow();
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }
    }
}
