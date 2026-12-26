// The boot screen's way (Loading.Way.cs): the files fill the water to 70 %, the next page is asked for in the moment they are in, and
// the percent goes on with it to 95. (Where the shader warm-up begins: App's StartWatchTests.)
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class LoadingWayTests
    {
        const double DT = 1.0 / 60.0;

        /// <summary>A scene flow that knows how far the page is.</summary>
        sealed class Flow : ISceneFlow, ISceneComing
        {
            public int Asked;
            public double Coming { get; set; } = 1.0;       // (1: nothing is on its way)
            public void GotoLogin()
            {
                Asked++;
                Coming = 0.0;
            }

            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneNames.Loading;
        }

        UiFonts fonts;
        Flow flow;

        [SetUp]
        public void AStart()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(new FakeClock());
            Services.Register<ILog>(new FakeLog());
            Services.Register<ISceneFlow>(flow = new Flow());
            Loading.ResetMarksForTests();
            IntroSting.AutomatedRun = true;             // (no studio mark)
            CarryOver.ResetForTests();
            CarryOverNotice.ResetForTests();
        }

        [TearDown]
        public void NothingLeft()
        {
            IntroSting.AutomatedRun = false;
            Loading.ResetMarksForTests();
            CarryOver.ResetForTests();
            CarryOverNotice.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Loading Boot()
        {
            var view = new Loading();
            view.Ready(null, new Vector2(1280f, 720f));         // (no files: all in at once)
            return view;
        }

        [TestCase(0.0, false, 0.0, ExpectedResult = 0.0)]
        [TestCase(0.5, false, 1.0, ExpectedResult = 0.35)]
        [TestCase(1.0, false, 1.0, ExpectedResult = 0.7)]
        [TestCase(1.2, false, 0.0, ExpectedResult = 0.7)]
        [TestCase(0.4, true, 0.0, ExpectedResult = 0.7)]        // (after the timeout: on from the files' end)
        [TestCase(1.0, true, 0.6, ExpectedResult = 0.85)]
        [TestCase(1.0, true, 1.0, ExpectedResult = 0.95)]
        [TestCase(1.0, true, 7.0, ExpectedResult = 0.95)]
        public double TheFilesHaveSeventyThePageTheRest(double files, bool leaving, double coming) =>
            System.Math.Round(Loading.WayOf(files, leaving, coming), 6);

        [Test]
        public void ThePercentGoesOnWithThePageThatComes()
        {
            Loading view = Boot();
            double stand = 0.0;
            void Frames(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    view.Process(DT);
                    Assert.That(view.Stand, Is.GreaterThanOrEqualTo(stand), "never back");
                    stand = view.Stand;
                }
            }

            while (flow.Asked == 0 && view.Stand < 0.99)
            {
                Assert.That(view.Leaving, Is.False);
                Frames(1);
            }
            Assert.That(view.Done, Is.True, "asked for in the moment the files are in");
            Assert.That(view.Text.text, Does.EndWith("%"), "no sentence that has to stand first");
            Assert.That(stand, Is.LessThanOrEqualTo(0.7), "the files' part");
            Frames(60);
            Assert.That(view.Text.text, Is.EqualTo("69%").Or.EqualTo("70%"), "the page is not coming yet");
            flow.Coming = 0.6;
            Frames(1);
            Assert.That(stand, Is.GreaterThan(0.7));
            Frames(120);
            Assert.That(stand, Is.EqualTo(0.85).Within(0.001));
            flow.Coming = 1.0;
            Frames(120);
            Assert.That(stand, Is.EqualTo(0.95).Within(0.001));
            Assert.That(view.Text.text, Is.EqualTo("94%").Or.EqualTo("95%"), "short of all: the page's own picture is the rest");
            Assert.That(flow.Asked, Is.EqualTo(1));
        }

        [Test]
        public void WhatTheScreenWasGivenStartsTheWarmUpOnce()
        {
            int own = 0, others = 0;
            System.Action was = Loading.StartShaderWarmup;
            Loading.StartShaderWarmup = () => others++;
            try
            {
                Loading view = Boot();
                view.WarmUp = () => own++;
                IntroSting.AutomatedRun = false;
                for (int i = 0; i < 180; i++)
                    view.Process(DT);
                Assert.That(view.Leaving, Is.True);
                Assert.That((own, others), Is.EqualTo((1, 0)));
            }
            finally
            {
                Loading.StartShaderWarmup = was;
            }
        }

        [Test]
        public void AFrameOnTheWayAllocatesNothing()
        {
            Loading view = Boot();
            for (int i = 0; i < 180; i++)
                view.Process(DT);
            Assert.That(view.Leaving, Is.True);
            QuietFrame.AllocatesNothing(() =>
            {
                flow.Coming = System.Math.Min(1.0, flow.Coming + 0.01);
                view.Process(DT);
            }, "a frame of the boot screen while the next page comes");
        }
    }
}
