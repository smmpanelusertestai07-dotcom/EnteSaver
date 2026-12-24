// A test build's watch over long pictures (App/SpeedTest/SlowFrames), its rules without an engine: which pictures are told,
// how the late answer about a picture's parts finds it, how many lines a match has, and that a normal picture costs nothing.
using System.Collections.Generic;
using System.Linq;
using System.Text;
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

        /// <summary>A picture can hang because the phone gave the game's thread no core: neither its parts nor a mark say so.</summary>
        [Test]
        public void ALineSaysHowLongThePhoneHadNoCoreFree()
        {
            string Told(double noCore)
            {
                var w = new SlowFrameRules();
                w.Long(60.2, 0, 0, "FIGHT", 3.0, "Arena", noCore);
                return w.Parts(60.0, 30.0, 9.0, 11.0, 2.0);
            }
            Assert.That(Told(28.4), Is.EqualTo("SLOWFRAME 60 ms: cpu 30.0 wait 2.0 draw 9.0 gpu 11.0, no core 28, garbage 0, FIGHT 3.0 s, Arena, with -"));
            const string without = "SLOWFRAME 60 ms: cpu 30.0 wait 2.0 draw 9.0 gpu 11.0, garbage 0, FIGHT 3.0 s, Arena, with -";
            Assert.That(Told(0.0), Is.EqualTo(without));
            Assert.That(Told(0.4), Is.EqualTo(without), "hardly any");
        }

        /// <summary>The kernel's line about a thread: its ns at work, its ns ready without a core, its turns. Read the same in
        /// every language of the phone.</summary>
        [Test]
        [SetCulture("de-DE")]
        public void TheKernelsLineIsReadRight()
        {
            double Of(string line) => SlowFrameRules.NoCore(Encoding.ASCII.GetBytes(line), line.Length);
            Assert.That(Of("1234567890 28400000 57\n"), Is.EqualTo(28.4).Within(1e-9));
            Assert.That(Of("0 0 0\n"), Is.Zero, "a kernel that does not count");
            Assert.That(Of("987654321012345 123456789012345 99999999\n"), Is.EqualTo(123456789.012345).Within(1e-5), "after days");
            foreach (string other in new[] { "", " ", "1234", "1234 ", "1234 x 5", "a 2 3", "-1 5 3" })
                Assert.That(Of(other), Is.LessThan(0.0), "'" + other + "'");
            Assert.That(SlowFrameRules.NoCore(Encoding.ASCII.GetBytes("7 5000000 1\n999"), 4), Is.EqualTo(50e-6).Within(1e-12), "no more than was read");
        }

        [Test]
        public void TheMemoryIsToldAtAMatchsEnd()
        {
            var phone = new SpeedPhone { AppMb = 812.4, EngineMb = 402.0, DriverMb = 188.0, FreeMb = 640.0, MemoryMb = 3700.0 };
            Assert.That(SlowFrameRules.Memory("TeamArena", phone),
                Is.EqualTo("SLOWFRAME memory TeamArena: app 812, engine 402, driver 188, free 640 of 3700 MB"));
            phone.AppMb = phone.DriverMb = -1.0;
            phone.MemoryLow = true;
            Assert.That(SlowFrameRules.Memory("Arena", phone),
                Is.EqualTo("SLOWFRAME memory Arena: app -, engine 402, driver -, free 640 of 3700 MB (SHORT)"));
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
            var text = new StringBuilder();
            FrameMarks.Write(FrameMarks.Take(), text);
            Assert.That(text.ToString(), Is.EqualTo("heat, bot way, sweep"));
            Assert.That(FrameMarks.Now, Is.Zero, "taken: the next picture starts afresh");
            int[] all =
            {
                FrameMarks.Heat, FrameMarks.Network, FrameMarks.Call, FrameMarks.ScreenRate, FrameMarks.Memory, FrameMarks.Level,
                FrameMarks.Size3D, FrameMarks.Picture, FrameMarks.Sound, FrameMarks.Asset, FrameMarks.Page, FrameMarks.BotWay,
                FrameMarks.Save, FrameMarks.Log, FrameMarks.Server, FrameMarks.Sweep, FrameMarks.Wall, FrameMarks.Blast,
                FrameMarks.Fall, FrameMarks.Signature, FrameMarks.MapPicture,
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
            text.Clear();
            FrameMarks.Write(FrameMarks.Signature | FrameMarks.MapPicture, text);
            Assert.That(text.ToString(), Is.EqualTo("signature, map picture"));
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
