// How page 1 after a match comes in (ResultsScreen.Moves.cs, not in the Godot game): the title, the medal, the numbers one after the
// other, the numbers counted up, one light over a win's medal, a tap that shows the end at once, buttons that work from the start, and
// a page that stands at once for a player who has his phone's animations off. A win has its hero alone first.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class ResultsMovesTests
    {
        UiFonts fonts;
        FakeClock clock;
        GameState game;
        FakeSceneFlow flow;
        Hero hero;

        /// Counts what the page asks of a hero.
        sealed class Hero : IHeroView
        {
            public int Shown, Poses;
            public void Show(VisualElement box, bool victory, string bundle, string victoryClip) => Shown++;
            public void TakePose() => Poses++;
            public void SetActive(bool on) { }
            public void Dispose() { }
        }

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            var log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            flow = new FakeSceneFlow();
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS)
                game.Settings[pair.Key] = pair.Value;
            GDict profile = GameState.DefaultProfile();
            profile["name"] = "NEO";
            profile["name_set"] = true;
            profile["xp"] = 1130L;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            Services.Register<ISceneFlow>(flow);
            CalmMotion.Forced = false;
            game.Settings["graphics"] = 2L;
            ResultsScreen.HeroFactory = () => hero = new Hero();
        }

        [TearDown]
        public void Drop()
        {
            CalmMotion.Forced = null;
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        ResultsScreen Open(bool won, bool team = false, bool draw = false)
        {
            var r = new GDict
            {
                { "won", won }, { "draw", draw }, { "kills", 3L }, { "damage", 412L }, { "headshots", 2L }, { "accuracy", 41.6 }, { "time", 187.0 }, { "xp", 250L },
                { "enemy", "VIPER" }, { "mode", "TRAINING GROUND" }, { "mode_id", "training" }, { "map", "CARGO CAGE" }, { "score_player", 3L },
                { "score_bot", 1L }, { "hp_left", 120L }, { "taken", 140L }, { "enemy_id", "" }, { "local", false },
            };
            if (team)
            {
                r["team"] = true;
                r["team_size"] = 2L;
                r["rows"] = new List<object>
                {
                    new GDict { { "name", "NEO" }, { "me", true }, { "ally", true }, { "slot", 0L }, { "kills", 3L }, { "damage", 412L } },
                    new GDict { { "name", "ANN" }, { "me", false }, { "ally", true }, { "slot", 1L }, { "kills", 1L }, { "damage", 90L } },
                };
            }
            game.LastResult = r;
            var s = new ResultsScreen();
            new VisualElement().Add(s);
            s.Setup(r, null, new Vector2(1280f, 720f));
            return s;
        }

        void Run(ResultsScreen s, double seconds)
        {
            for (int i = 0; i < (int)Math.Round(seconds * 60.0); i++)
            {
                clock.Ms += 17;
                s.Process(1.0 / 60.0);
            }
        }

        static float Light(ResultsScreen s, string node) => s.Q<VisualElement>(node).style.opacity.value;
        static float Aside(ResultsScreen s, string node) => s.Q<VisualElement>(node).style.translate.value.x.value;
        static string Text(ResultsScreen s, string node) => s.Q<Label>(node).text;
        static float Size(ResultsScreen s, string node) => s.Q<VisualElement>(node).style.scale.keyword == StyleKeyword.Null ? 1f : s.Q<VisualElement>(node).style.scale.value.value.x;

        static readonly string[] ALL = { "Title", "Tagline", "PageScore", "Medal", "HeroPlate", "TeamBest", "XpRow", "HonourSlot" };

        /// For 1.3 seconds a win is he and his hall; he comes from a little nearer to his own size and takes the pose that stays. What can be
        /// pressed is there from the first moment.
        [Test]
        public void AWinBeginsWithItsHeroAlone()
        {
            ResultsScreen s = Open(true, true);
            Assert.That(Size(s, "HeroStage"), Is.EqualTo(ResultsTimes.GROWN).Within(1e-4f));
            Assert.That((s.PlayAgainButton ?? s.ContinueButton).style.opacity.keyword, Is.EqualTo(StyleKeyword.Null), "a button is never hidden");
            float before = 2f;
            for (int i = 0; i < 78; i++)
            {
                foreach (string node in ALL.Concat(new[] { "Head", "HeadPlate" }))
                    Assert.That(Light(s, node), Is.EqualTo(0f), node + " at picture " + i);
                Assert.That(Size(s, "HeroStage"), Is.LessThan(before), "always nearer to his own size");
                Assert.That((Size(s, "HeroView"), hero.Poses), Is.EqualTo((1f, 0)));
                before = Size(s, "HeroStage");
                Run(s, 1.0 / 60.0);
            }
            Assert.That(s.style.opacity.value, Is.EqualTo(1f));
            Run(s, ResultsTimes.MOVE_S - ResultsTimes.WIN_LEAD + 0.05);
            Assert.That((Size(s, "HeroStage"), hero.Poses), Is.EqualTo((1f, 1)), "he stands, in the pose that stays");
            Run(s, 1.2);
            Assert.That((s.ComesIn, hero.Shown, hero.Poses), Is.EqualTo((false, 1, 1)));
            Assert.That((Light(s, "Head"), Light(s, "HeadPlate")), Is.EqualTo((1f, 1f)));
        }

        [Test]
        public void OnTheLowestLevelOnlyHeHimselfComesNearer()
        {
            game.Settings["graphics"] = 0L;
            ResultsScreen s = Open(true);
            Assert.That((Size(s, "HeroStage"), Size(s, "HeroView")), Is.EqualTo((1f, ResultsTimes.GROWN)));
            Run(s, ResultsTimes.MOVE_S + 0.05);
            Assert.That((Size(s, "HeroStage"), Size(s, "HeroView"), hero.Poses), Is.EqualTo((1f, 1f, 1)));
        }

        /// A defeat and a draw say what they have to say at once.
        [TestCase(false)]
        [TestCase(true)]
        public void AnyOtherEndIsThereAsSoonAsEver(bool draw)
        {
            ResultsScreen s = Open(false, true, draw);
            Assert.That((Size(s, "HeroStage"), Size(s, "HeroView")), Is.EqualTo((1f, 1f)));
            Assert.That(s.Q("Head").style.opacity.keyword, Is.EqualTo(StyleKeyword.Null));
            Run(s, 0.4);
            Assert.That((Light(s, "Title"), Aside(s, "Title")), Is.EqualTo((1f, 0f)));
            Run(s, ResultsTimes.END - 0.4 + 0.05);
            Assert.That((s.ComesIn, hero.Poses), Is.EqualTo((false, 0)));
            foreach (string node in ALL)
                if (s.Q(node) != null)
                    Assert.That(Light(s, node), Is.EqualTo(1f), node);
        }

        [Test]
        public void EachPartComesInItsTurn()
        {
            ResultsScreen s = Open(true, true);
            Run(s, ResultsTimes.WIN_LEAD);
            foreach (string node in ALL)
                Assert.That(Light(s, node), Is.EqualTo(0f), node + ": first the ground and the man");
            Run(s, 0.2);
            Assert.That(s.style.opacity.value, Is.EqualTo(1f), "the page is there");
            Assert.That(Light(s, "Title"), Is.InRange(0.2f, 0.99f));
            Assert.That(Aside(s, "Title"), Is.InRange(ResultsTimes.TITLE_WAY, -0.1f), "from the left");
            Assert.That((Light(s, "Medal"), Light(s, "HeroPlate")), Is.EqualTo((0f, 0f)));
            Run(s, 0.2);
            Assert.That((Light(s, "Title"), Aside(s, "Title")), Is.EqualTo((1f, 0f)));
            Assert.That(Light(s, "Medal"), Is.GreaterThan(0.5f));
            Assert.That(Light(s, "HeroPlate"), Is.EqualTo(0f));
            Run(s, 0.15);
            foreach (string node in new[] { "HeroPlate", "TeamBest" })
            {
                Assert.That(Light(s, node), Is.InRange(0.2f, 0.99f), node);
                Assert.That(Aside(s, node), Is.InRange(0.1f, ResultsTimes.NUMBERS_WAY), node + ": from the right");
            }
            Assert.That(s.ComesIn, Is.True);
            Run(s, 0.6);
            Assert.That(s.ComesIn, Is.False);
            foreach (string node in ALL)
                Assert.That(Light(s, node), Is.EqualTo(1f), node);
            Assert.That((Aside(s, "HeroPlate"), Aside(s, "TeamBest")), Is.EqualTo((0f, 0f)));
        }

        [Test]
        public void TheDamageAndTheXpCountUpAndEndRight()
        {
            ResultsScreen s = Open(true);
            Assert.That((Text(s, "HeroDamage"), Text(s, "XpGain"), Text(s, "HeroKills")), Is.EqualTo(("412", "+250 XP", "3")));
            Run(s, ResultsTimes.WIN_LEAD + 0.6);
            Assert.That(int.Parse(Text(s, "HeroDamage")), Is.InRange(1, 411));
            Assert.That(Text(s, "HeroKills"), Is.EqualTo("3"), "a small number is read at once");
            var said = new HashSet<string>();
            string last = "";
            int changes = 0;
            for (int i = 0; i < 60; i++)
            {
                Run(s, 1.0 / 60.0);
                if (Text(s, "HeroDamage") != last)
                    changes++;
                last = Text(s, "HeroDamage");
                said.Add(Text(s, "XpGain"));
            }
            Assert.That(changes, Is.LessThanOrEqualTo((int)(ResultsTimes.CHANGES * ResultsTimes.COUNT_S)));
            Assert.That(said.All(x => x.StartsWith("+", StringComparison.Ordinal) && x.EndsWith(" XP", StringComparison.Ordinal)), Is.True);
            Assert.That((last, Text(s, "XpGain")), Is.EqualTo(("412", "+250 XP")));
        }

        [Test]
        public void ATapShowsTheEndAtOnce()
        {
            ResultsScreen s = Open(true);
            Run(s, 0.1);
            s.ShowTheEnd();
            Assert.That((Light(s, "Title"), Light(s, "Medal"), Light(s, "HeroPlate"), Aside(s, "HeroPlate")), Is.EqualTo((1f, 1f, 1f, 0f)));
            Assert.That((Size(s, "HeroStage"), hero.Poses, Light(s, "Head")), Is.EqualTo((1f, 1, 1f)), "he too, in the pose that stays");
            Assert.That((Text(s, "HeroDamage"), Text(s, "XpGain"), Text(s, "LevelLabel")), Is.EqualTo(("412", "+250 XP", "LV 3")));
            Assert.That(s.ComesIn, Is.False);
            for (int i = 0; i < 120; i++)
            {
                Run(s, 1.0 / 60.0);
                Assert.That((Size(s, "PageTile_0"), Size(s, "PageTile_1"), Size(s, "HeroStage"), hero.Poses), Is.EqualTo((1f, 1f, 1f, 1)), "nothing starts again");
            }
            Assert.That((Text(s, "HeroDamage"), s.MedalLight), Is.EqualTo(("412", 1f)));
        }

        [Test]
        public void EachRoundsTileSwellsOnceAsItComes()
        {
            ResultsScreen s = Open(false);
            var most = new float[2];
            for (int i = 0; i < 60; i++)
            {
                Run(s, 1.0 / 60.0);
                for (int k = 0; k < 2; k++)
                    most[k] = Mathf.Max(most[k], Size(s, "PageTile_" + k));
                if (i == 10)
                    Assert.That((most[0], most[1]), Is.EqualTo((1f, 1f)), "not before it is seen");
            }
            Assert.That(most, Is.EqualTo(new[] { ResultsTimes.POP, ResultsTimes.POP }).Within(0.05f));
            Assert.That((Size(s, "PageTile_0"), Size(s, "PageTile_1")), Is.EqualTo((1f, 1f)));
        }

        [Test]
        public void PlayAgainWorksFromTheFirstMoment()
        {
            ResultsScreen s = Open(false);
            s.PlayAgainButton.EmitPressed();
            Assert.That(s.Q("MatchLoading"), Is.Not.Null);
        }

        [Test]
        public void OnlyAWinHasTheLightOverItsMedalAndItPassesOnce()
        {
            foreach (bool won in new[] { true, false })
            {
                ResultsScreen s = Open(won);
                var medal = (DrawnElement)s.Find("Medal");
                int lit = 0;
                float before = 0f;
                if (won)
                    Run(s, ResultsTimes.WIN_LEAD);
                for (int i = 0; i < 72; i++)
                {
                    Run(s, 1.0 / 60.0);
                    Assert.That(s.MedalLight, Is.GreaterThanOrEqualTo(before));
                    before = s.MedalLight;
                    if (s.MedalLight <= 0f || s.MedalLight >= 1f)
                        continue;
                    lit++;
                    var ci = new PolyCanvas();
                    medal.OnDraw(ci, new Vector2(380f, 170f));
                    for (int k = 0; k < ci.Ops.Count; k++)
                        Assert.That(ci.Ops[k].Kind != PolyCanvas.OpKind.ColoredPolygon || ci.Ops[k].Count >= 3, Is.True);
                }
                Assert.That(lit / 60.0, won ? (NUnit.Framework.Constraints.IResolveConstraint)Is.EqualTo(ResultsTimes.LIGHT_S).Within(0.04) : Is.EqualTo(0.0));
            }
        }

        [Test]
        public void TheLightIsCutAtTheMedalsEdge()
        {
            var square = new List<Vector2> { new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(10f, 10f), new Vector2(0f, 10f) };
            var half = new List<Vector2>();
            ResultsScreen.Cut(square, new Vector2(1f, 0f), 4f, half);
            Assert.That(half.Select(p => p.x).Min(), Is.EqualTo(4f).Within(0.001f));
            Assert.That(half.Count, Is.EqualTo(4));
            ResultsScreen.Cut(square, new Vector2(1f, 0f), 11f, half);
            Assert.That(half, Is.Empty);
            ResultsScreen.Cut(square, new Vector2(1f, 0f), -1f, half);
            Assert.That(half, Is.EqualTo(square));
        }

        [Test]
        public void WithTheAnimationsOffThePageStandsFromTheStart()
        {
            CalmMotion.Forced = true;
            ResultsScreen s = Open(true);
            Assert.That(s.ComesIn, Is.False);
            Assert.That((Light(s, "Title"), Light(s, "HeroPlate"), s.style.opacity.value), Is.EqualTo((1f, 1f, 1f)));
            Assert.That((Size(s, "HeroStage"), hero.Poses), Is.EqualTo((1f, 1)), "he does not move");
            Assert.That(Text(s, "HeroDamage"), Is.EqualTo("412"));
        }
    }
}
