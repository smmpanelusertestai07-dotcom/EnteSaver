// A test build's watch over long pictures (App/SpeedTest/SlowFrames), its rules without an engine: which pictures are told,
// how the late answer about a picture's parts finds it, how many lines a match has, and that a normal picture costs nothing.
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class SlowFrameRulesTests
    {
        [Test]
        public void OnlyALongPictureOutsideOfLoadingIsTold()
        {
            Assert.That(SlowFrameRules.Told(50.0, false), Is.False);
            Assert.That(SlowFrameRules.Told(50.1, false), Is.True);
            Assert.That(SlowFrameRules.Told(400.0, true), Is.False, "a scene loads");
        }

        [Test]
        public void ALineSaysHowLongWhatWorkedAndWhatElseHappened()
        {
            var w = new SlowFrameRules();
            Assert.That(w.Long(134.4, FrameMarks.Heat | FrameMarks.ScreenRate, 1, "FIGHT", 45.23, "TeamArena"), Is.Null, "its parts are not known yet");
            Assert.That(w.Parts(16.7, 5.0, 4.0, 9.0), Is.Null, "the answer about a picture before it");
            Assert.That(w.Step(), Is.Null);
            Assert.That(w.Parts(133.0, 120.12, 12.0, 0.0, 3.0), Is.EqualTo(
                "SLOWFRAME 134 ms: cpu 120.1 wait 3.0 draw 12.0 gpu -, garbage 1, FIGHT 45.2 s, TeamArena, with heat, screen rate"));
            Assert.That(w.Parts(133.0, 120.12, 12.0, 0.0), Is.Null, "told once");
        }

        [Test]
        public void APictureWithoutAnAnswerIsToldAfterAWhile()
        {
            var w = new SlowFrameRules();
            w.Long(70.0, 0, 0, "", -1.0, "Lobby");
            var lines = new List<string>();
            for (int i = 0; i < 2 * SlowFrameRules.WAIT; i++)
                lines.Add(w.Step());
            Assert.That(lines.Take(SlowFrameRules.WAIT - 1), Is.All.Null);
            Assert.That(lines[SlowFrameRules.WAIT - 1], Is.EqualTo("SLOWFRAME 70 ms: cpu - wait - draw - gpu -, garbage 0, Lobby, with -"));
            Assert.That(lines.Skip(SlowFrameRules.WAIT), Is.All.Null);
        }

        /// <summary>The engine measures a picture from another point of it than the watch does: an answer nearly as long is kept
        /// for it, the closest of several, and told when no closer one comes.</summary>
        [Test]
        public void TheClosestAnswerIsThePicturesOwn()
        {
            var w = new SlowFrameRules();
            w.Long(60.0, 0, 0, "FIGHT", 3.0, "Arena");
            Assert.That(w.Parts(52.0, 1.0, 1.0, 1.0), Is.Null, "the picture before it, nearly as long: it may be the one");
            Assert.That(w.Parts(61.0, 2.0, 1.0, 1.0), Does.StartWith("SLOWFRAME 60 ms: cpu 2.0 "), "as long: it is");
            w.Long(60.0, 0, 0, "FIGHT", 4.0, "Arena");
            foreach ((double total, double main) in new[] { (69.0, 3.0), (66.0, 4.0), (70.0, 5.0), (16.7, 6.0) })
                Assert.That(w.Parts(total, main, 1.0, 1.0), Is.Null, "none is as long");
            string line = null;
            for (int i = 0; i < SlowFrameRules.WAIT; i++)
                line ??= w.Step();
            Assert.That(line, Does.StartWith("SLOWFRAME 60 ms: cpu 4.0 "), "66 is the closest");
        }

        [Test]
        public void SeveralWaitAtOnceAndNoneIsLost()
        {
            var w = new SlowFrameRules();
            for (int i = 0; i < SlowFrameRules.PENDING; i++)
                Assert.That(w.Long(100.0 + 20.0 * i, 0, 0, "FIGHT", i, "Arena"), Is.Null);
            Assert.That(w.Long(300.0, 0, 0, "FIGHT", 9.0, "Arena"), Does.StartWith("SLOWFRAME 100 ms: cpu - "), "the oldest makes room");
            Assert.That(w.Parts(141.0, 1.0, 1.0, 1.0), Does.StartWith("SLOWFRAME 140 ms: cpu 1.0 "));
            Assert.That(w.Parts(120.0, 2.0, 1.0, 1.0), Does.StartWith("SLOWFRAME 120 ms: cpu 2.0 "));
            var rest = new List<string>();
            for (int i = 0; i < 3 * SlowFrameRules.WAIT; i++)
            {
                string line = w.Step();
                if (line != null)
                    rest.Add(line.Substring(0, 16));
            }
            Assert.That(rest, Is.EqualTo(new[] { "SLOWFRAME 160 ms", "SLOWFRAME 300 ms" }), "each once, one line a picture");
        }

        [Test]
        public void AMatchHasSixtyLinesAtMost()
        {
            var w = new SlowFrameRules();
            string Tell() { w.Long(80.0, FrameMarks.Log, 0, "FIGHT", 1.0, "Arena"); return w.Parts(80.0, 70.0, 5.0, 5.0); }
            for (int i = 1; i < SlowFrameRules.MOST_LINES; i++)
                Assert.That(Tell(), Does.EndWith(", with log"));
            Assert.That(Tell(), Does.EndWith("(the last line of this match)"));
            Assert.That(w.Left, Is.Zero);
            Assert.That(Tell(), Is.Null);
            w.Begin();
            Assert.That(Tell(), Is.Not.Null, "the next match has its own");
        }

        /// <summary>A mark that most pictures have is in most long ones too: the match's last line says how often each was set at
        /// all, and counts the long pictures that got no line of their own.</summary>
        [Test]
        public void TheLineAtAMatchsEndSaysHowOftenEachMarkIsSet()
        {
            var w = new SlowFrameRules();
            Assert.That(w.Sum("Arena"), Is.Null, "no picture, no line");
            for (int i = 0; i < 199; i++)
                w.Count(16.7, i < 60 ? FrameMarks.BotWay : i == 60 ? FrameMarks.Heat | FrameMarks.Log : 0);
            w.Count(120.0, FrameMarks.Heat);
            Assert.That(w.Sum("Arena"), Is.EqualTo(
                "SLOWFRAME sum Arena: 200 pictures, 1 over 50 ms; marks in all pictures: heat 1.0 %, bot way 30.0 %, log 0.5 %"));
            w.Begin();
            Assert.That(w.Sum("Arena"), Is.Null, "the next match counts its own");
            w.Count(20.0, 0);
            Assert.That(w.Sum("TeamArena"), Is.EqualTo("SLOWFRAME sum TeamArena: 1 pictures, 0 over 50 ms; marks in all pictures: -"));
        }

        [Test]
        public void EveryMarkHasItsName()
        {
            FrameMarks.Take();
            FrameMarks.Set(FrameMarks.Heat);
            FrameMarks.Set(FrameMarks.Sweep);
            FrameMarks.Set(FrameMarks.BotWay);
            var text = new System.Text.StringBuilder();
            FrameMarks.Write(FrameMarks.Take(), text);
            Assert.That(text.ToString(), Is.EqualTo("heat, bot way, sweep"));
            Assert.That(FrameMarks.Now, Is.Zero, "taken: the next picture starts afresh");
            int[] all =
            {
                FrameMarks.Heat, FrameMarks.Network, FrameMarks.Call, FrameMarks.ScreenRate, FrameMarks.Memory, FrameMarks.Level,
                FrameMarks.Size3D, FrameMarks.Picture, FrameMarks.Sound, FrameMarks.Asset, FrameMarks.Page, FrameMarks.BotWay,
                FrameMarks.Save, FrameMarks.Log, FrameMarks.Server, FrameMarks.Sweep, FrameMarks.Wall, FrameMarks.Blast,
                FrameMarks.Fall,
            };
            Assert.That(all, Has.Length.EqualTo(FrameMarks.Count));
            var names = new List<string>();
            foreach (int mark in all)
            {
                text.Clear();
                FrameMarks.Write(mark, text);
                names.Add(text.ToString());
            }
            Assert.That(names, Has.None.EqualTo("-"));
            Assert.That(names, Is.Unique);
            text.Clear();
            FrameMarks.Write(FrameMarks.Wall | FrameMarks.Blast | FrameMarks.Fall, text);
            Assert.That(text.ToString(), Is.EqualTo("wall, blast, fall"));
        }

        /// <summary>A file written beside the picture (Server/FileJobs) holds none up: its mark is not the picture's.</summary>
        [Test]
        public void AMarkFromAnotherThreadIsNotThePictures()
        {
            FrameMarks.Take();
            FrameMarks.Set(FrameMarks.Page);
            var beside = new Thread(() => FrameMarks.Set(FrameMarks.Save));
            beside.Start();
            Assert.That(beside.Join(20000), Is.True);
            Assert.That(FrameMarks.Take(), Is.EqualTo(FrameMarks.Page));
            FrameMarks.Set(FrameMarks.Save);
            Assert.That(FrameMarks.Take(), Is.EqualTo(FrameMarks.Save), "a file written in the picture");
        }

        [Test]
        public void ANormalPictureAllocatesNothing()
        {
            var w = new SlowFrameRules();
            Allocations.AssertNone("600 pictures without a hang", () =>
            {
                for (int i = 0; i < 600; i++)
                {
                    FrameMarks.Set(FrameMarks.BotWay);
                    int marks = FrameMarks.Take();
                    w.Count(16.7, marks);
                    if (SlowFrameRules.Told(16.7, false))
                        w.Long(16.7, marks, 0, "", 0.0, "");
                    w.Parts(16.7, 5.0, 4.0, 9.0);
                    w.Step();
                }
            });
        }
    }
}
