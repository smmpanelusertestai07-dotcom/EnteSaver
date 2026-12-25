// How page 1 after a match comes in (ResultsScreen.Moves.cs, not in the Godot game): the title, the medal, the numbers one after the
// other, the numbers counted up, one light over a win's medal, a tap that shows the end at once, buttons that work from the start, and
// a page that stands at once for a player who has his phone's animations off.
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
            ResultsScreen.HeroFactory = () => null;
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

        ResultsScreen Open(bool won, bool team = false)
        {
            var r = new GDict
            {
                { "won", won }, { "kills", 3L }, { "damage", 412L }, { "headshots", 2L }, { "accuracy", 41.6 }, { "time", 187.0 }, { "xp", 250L },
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

        [Test]
        public void EachPartComesInItsTurn()
        {
            ResultsScreen s = Open(true, true);
            string[] all = { "Title", "Tagline", "PageScore", "Medal", "HeroPlate", "TeamBest", "XpRow", "HonourSlot" };
            foreach (string node in all)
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
            foreach (string node in all)
                Assert.That(Light(s, node), Is.EqualTo(1f), node);
            Assert.That((Aside(s, "HeroPlate"), Aside(s, "TeamBest")), Is.EqualTo((0f, 0f)));
        }

        [Test]
        public void TheDamageAndTheXpCountUpAndEndRight()
        {
            ResultsScreen s = Open(true);
            Assert.That((Text(s, "HeroDamage"), Text(s, "XpGain"), Text(s, "HeroKills")), Is.EqualTo(("412", "+250 XP", "3")));
            Run(s, 0.6);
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
            Assert.That((Text(s, "HeroDamage"), Text(s, "XpGain"), Text(s, "LevelLabel")), Is.EqualTo(("412", "+250 XP", "LV 3")));
            Assert.That(s.ComesIn, Is.False);
            Run(s, 0.5);
            Assert.That((Text(s, "HeroDamage"), s.MedalLight), Is.EqualTo(("412", 1f)), "nothing starts again");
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
            Assert.That(Text(s, "HeroDamage"), Is.EqualTo("412"));
        }
    }
}
