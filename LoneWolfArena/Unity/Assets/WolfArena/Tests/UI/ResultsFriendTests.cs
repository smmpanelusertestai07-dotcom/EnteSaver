// After a DUO or a SQUAD (not in the Godot game): the mates stand beside the player with their names over them (HeroPlace,
// ModelHeroView.ShowTeam), and every other real player's row has a plus that asks him to be a friend (ResultsScreen.Friends.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class ResultsFriendTests
    {
        static readonly string[] NAMES = { "NEO WOLF 7", "MATE", "WWWWWWWWWWWWWW", "CAT", "FOE1", "FOE2", "FOE3", "FOE4" };

        SmalluiServices services;

        sealed class FakeHero : IHeroView
        {
            public string Shown = "";
            public void Show(VisualElement box, bool victory, string bundle, string clip) => Shown = "alone " + bundle;

            public void ShowTeam(VisualElement box, IReadOnlyList<ResultsTeam.One> team, bool victory, string clip) =>
                Shown = (victory ? "won " : "lost ") + string.Join(" ", team.Select(o => o.Bundle + (o.Best ? "*" : "")));

            public void SetActive(bool on) { }
            public void Dispose() { }
        }

        [SetUp]
        public void AMatchJustOver()
        {
            services = new SmalluiServices();
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            ReportHooks.ResetForTests();
            ReportHooks.Link = new FakeReportLink();
            CalmMotion.Forced = false;
            WolfArena.Game.World.ThisPhone.MemoryMb = () => 8000;
            services.Game.Settings["graphics"] = 2L;
        }

        [TearDown]
        public void NothingLeft()
        {
            WolfArena.Game.World.ThisPhone.AskTheDevice();
            CalmMotion.Forced = null;
            ReportHooks.ResetForTests();
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            services.Dispose();
        }

        static string Id(int seat) => new string((char)('0' + seat), 32);

        static List<object> Rows(int size)
        {
            var rows = new List<object>();
            for (int i = 0; i < 2 * size; i++)
                rows.Add(new GDict
                {
                    { "name", NAMES[i] }, { "me", i == 0 }, { "ally", i < size }, { "bot", false }, { "slot", (long)i }, { "id", i == 0 ? "" : Id(i) },
                    { "status", "up" }, { "kills", i == 1 ? 9L : 1L }, { "deaths", 2L }, { "damage", 100L }, { "headshots", 1L }, { "accuracy", 40L },
                    { "knocks", 1L }, { "revives", 1L }, { "bundle", "look" + i },
                });
            return rows;
        }

        static GDict Result(bool won, int size, List<object> rows) => new GDict
        {
            { "won", won }, { "kills", 3L }, { "damage", 412L }, { "headshots", 3L }, { "accuracy", 41.6 }, { "time", 187.0 }, { "xp", 250L },
            { "enemy", NAMES[2 * size - 1] }, { "enemy_id", Id(2 * size - 1) }, { "mode", "LONE WOLF" }, { "mode_id", size == 2 ? "duo" : "squad" },
            { "map", "CARGO CAGE" }, { "score_player", 3L }, { "score_bot", 1L }, { "hp_left", 120L }, { "taken", 140L }, { "local", false },
            { "team", true }, { "team_size", (long)size }, { "online", true }, { "rows", rows },
        };

        static ResultsScreen Open(GDict r)
        {
            var s = new ResultsScreen();
            new VisualElement().Add(s);
            s.Setup(r, null, new Vector2(1280f, 720f));
            return s;
        }

        static UiButton Plus(ResultsScreen s, int row) => s.Q("TeamRow_" + row).Q<UiButton>("AddRow");

        // ---------------------------------------------------------------- the team stands there

        [Test]
        public void TheTeamStandsThereAndTheBestOfItHasThePose()
        {
            var hero = new FakeHero();
            ResultsScreen.HeroFactory = () => hero;
            services.Game.Profile["bundle"] = "wolf";
            Open(Result(true, 4, Rows(4)));
            Assert.That(hero.Shown, Is.EqualTo("won wolf look1* look2 look3"));
            Open(Result(false, 2, Rows(2)));
            Assert.That(hero.Shown, Is.EqualTo("lost wolf look1*"));
            WolfArena.Game.World.ThisPhone.MemoryMb = () => 3700;
            Open(Result(true, 4, Rows(4)));
            Assert.That(hero.Shown, Is.EqualTo("won wolf look1*"), "two on a phone with 4 GB");
            WolfArena.Game.World.ThisPhone.MemoryMb = () => 8000;
            List<object> gone = Rows(2);
            ((GDict)gone[1])["status"] = "left";
            Open(Result(true, 2, gone));
            Assert.That(hero.Shown, Is.EqualTo("alone wolf"), "his mate has left");
        }

        [Test]
        public void EachMatesNameIsOverHimAndClearOfThePagesWords([Values("1280x720", "1600x720", "1760x720", "1280x960")] string screen, [Values(2, 4)] int size)
        {
            string[] wh = screen.Split('x');
            int w = int.Parse(wh[0]), h = int.Parse(wh[1]);
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            using var window = new GodotWindow(services.Fonts, w, h);
            var s = new ResultsScreen();
            window.Root.Add(s);
            s.Setup(Result(true, size, Rows(size)), null, new Vector2(w, h));
            window.Show(s);
            s.ShowTheEnd();
            for (int i = 0; i < 3; i++)
                window.LayOut();
            var names = new List<Rect>();
            for (int i = 1; i < size; i++)
            {
                VisualElement name = s.Q("MateName_" + i);
                Assert.That(name, Is.Not.Null, "mate " + i);
                Assert.That(name.pickingMode, Is.EqualTo(PickingMode.Ignore));
                Rect r = name.worldBound;
                Assert.That(r.width, Is.EqualTo(HeroPlace.NAME_W).Within(0.5f));
                Assert.That(r.xMin >= 0f && r.xMax <= w && r.yMin >= 0f, Is.True, i + ": in the page: " + r);
                foreach (string other in new[] { "Title", "Tagline", "PageTile_0", "PageTile_1", "Medal", "HeroPlate", "TeamBest" })
                    if (s.Q(other) is VisualElement o)
                        Assert.That(r.Overlaps(o.worldBound), Is.False, "mate " + i + " and " + other + ": " + r + " / " + o.worldBound);
                foreach (Rect n in names)
                    Assert.That(r.Overlaps(n), Is.False, "two names: " + r + " / " + n);
                names.Add(r);
            }
            Rect box = s.Q("HeroView").worldBound;
            Assert.That(box.center.x, Is.EqualTo(w * 0.5f).Within(1f), "the player stays in the middle");
            Assert.That(s.Q(HeroPlace.MIRROR), Is.Null, "one line of feet for one man: no picture upside down here");
            Assert.That(s.Q(HeroPlace.SHADOW + "_1"), Is.Not.Null, "each has his own shadow");
            Assert.That(new PageTexts(s).Faults(), Is.Empty);
        }

        [Test]
        public void ThePointsOfTheWidePictureAreTheCamerasOwn()
        {
            const float WIDE = 16f / 9f;
            Assert.That(HeroPlace.PointOf(0f, -HeroPlace.STEP_DOWN, 0f, WIDE).x, Is.EqualTo(0.5f).Within(1e-4f));
            foreach (float high in new[] { -HeroPlace.STEP_DOWN, 0.92f, 1.8f })
                Assert.That(HeroPlace.PointOf(0f, high, 0f, WIDE).y, Is.EqualTo(HeroPlace.LineOf(high)).Within(1e-3f), "as LineOf has it: " + high);
            Vector2 left = HeroPlace.PointOf(-0.75f, 0f, 0.4f, WIDE), right = HeroPlace.PointOf(0.75f, 0f, 0.4f, WIDE);
            Assert.That(left.x + right.x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(left.x, Is.InRange(0.3f, 0.4f));
            Assert.That(left.y, Is.LessThan(HeroPlace.PointOf(0f, 0f, 0f, WIDE).y), "who stands behind stands higher in the picture");
        }

        // ---------------------------------------------------------------- a friend out of the match

        [Test]
        public void EveryOtherRealPlayerHasAPlusButAFriendABlockedOneABotAndHeHimself()
        {
            ResultsScreen.HeroFactory = () => null;
            List<object> rows = Rows(4);
            ((GDict)rows[3])["bot"] = true;
            ((GDict)rows[4])["id"] = "";
            services.Game.AddFriend(Id(1), "MATE");
            services.Game.Block(Id(5), "FOE2");
            ResultsScreen s = Open(Result(true, 4, rows));
            for (int i = 0; i < 8; i++)
                Assert.That(Plus(s, i) != null, Is.EqualTo(i == 2 || i >= 6), "seat " + i);
            Assert.That(s.Q("TeamRow_1").Q<UiButton>("Report"), Is.Not.Null, "a friend can still be reported");
            Assert.That(Plus(s, 2).CustomMinimumSize, Is.EqualTo(new Vector2(68f, 44f)), "as large as the flag beside it");
            Assert.That(s.Q("TeamRow_2").Q<UiButton>("Report").CustomMinimumSize, Is.EqualTo(new Vector2(68f, 44f)));
        }

        [Test]
        public void ATapAsksHimAndThePlusBecomesATick()
        {
            ResultsScreen.HeroFactory = () => null;
            (MemRelay relay, MemRelay.Phone a, MemRelay.Phone b) = ChallengePhones.TwoPhones();
            Services.Register<IClock>(relay.Clock);
            Services.Register(a.Game);
            Services.Register(a.C);
            List<object> rows = Rows(2);
            ((GDict)rows[1])["id"] = b.Id;
            ResultsScreen s = Open(Result(true, 2, rows));
            s.ShowPage(2);
            UiButton plus = Plus(s, 1);
            Assert.That(plus, Is.Not.Null);
            Assert.That(plus.Disabled, Is.False);
            plus.EmitPressed();
            Assert.That(plus.Disabled, Is.True, "a tick, no second request");
            Assert.That(a.C.FriendAsked(b.Id), Is.True);
            relay.Until(() => b.C.FriendRequests.Has(a.Id), 0.016, 200);
            Assert.That(b.C.FriendRequests.Has(a.Id), Is.True, "his phone has the request");
            Assert.That(Plus(Open(Result(true, 2, rows)), 1).Disabled, Is.True, "asked already: the tick from the start");

            Plus(s, 2).EmitPressed();
            Assert.That(Plus(s, 2).Disabled, Is.False, "a player nobody can reach: the plus stays");
            Assert.That(s.StatusLabel.text, Is.EqualTo("COULD NOT SEND THE FRIEND REQUEST: TRY AGAIN"));
        }
    }
}
