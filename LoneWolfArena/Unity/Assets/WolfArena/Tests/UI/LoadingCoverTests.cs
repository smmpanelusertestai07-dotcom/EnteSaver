// One loading page on two scenes (Loading.Cover.cs): the match card's part of the percent, and the same page again in the match's own
// scene, which goes on from there with what the join has reached (App's NetarenaHooksTests show it over a match).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Bay;

namespace WolfArena.UI.Tests
{
    public sealed class LoadingCoverTests
    {
        static readonly Vector2 SCREEN = new Vector2(1280f, 720f);

        SmalluiServices services;
        FakeSceneFlow flow;

        [SetUp]
        public void AMatchAboutToBegin()
        {
            services = new SmalluiServices();
            flow = new FakeSceneFlow();
            Services.Register<ISceneFlow>(flow);
            Loading.ForgetTheCardForTests();
        }

        [TearDown]
        public void NothingLeft()
        {
            Loading.CoverAll = false;
            BayStart.Wanted = false;
            Loading.ForgetTheCardForTests();
            services.Dispose();
        }

        static GDict Seat(long size, string id, long map = 1) => new GDict { { "size", size }, { "online", true }, { "mode_id", id }, { "map", map } };

        static Loading Card(double seconds)
        {
            Loading card = Loading.StartMatch(new VisualElement(), SCREEN);
            for (int i = 0; i < seconds * 60.0; i++)
                card.Process(1.0 / 60.0);
            return card;
        }

        /// The pictures in the memory, but for the fonts' own pages: those grow with the letters a page writes.
        static List<Texture2D> Pictures()
        {
            var letters = new HashSet<Texture2D>(Resources.FindObjectsOfTypeAll<UnityEngine.TextCore.Text.FontAsset>()
                .SelectMany(f => f.atlasTextures ?? Array.Empty<Texture2D>()));
            return Resources.FindObjectsOfTypeAll<Texture2D>().Where(t => !letters.Contains(t)).ToList();
        }

        static List<string> Words(VisualElement page) => page.Query<Label>().ToList().ConvertAll(l => l.name + ": " + l.text);

        [Test]
        public void TheCardBringsAnOnlineMatchOnlyItsPartOfTheWay()
        {
            services.Game.TeamMatch = Seat(2, "duo");
            Loading card = Card(3.0);
            Assert.That(card.Leaving, Is.True, "as soon as before");
            Assert.That(card.Progress, Is.EqualTo(Loading.CARD_SHARE).Within(1e-3));
            Assert.That(card.Pct.text, Is.EqualTo("59%").Or.EqualTo("60%"));
            services.Game.TeamMatch = new GDict();
            Assert.That(Card(3.0).Progress, Is.EqualTo(1.0).Within(1e-3), "a match on this phone has its whole way under the card");
        }

        [Test]
        public void ThePageStandsAgainAsItWasAndGoesOnStepByStep()
        {
            foreach (string lesson in Loading.TOPIC_KEYS)
            {
                Loading.TopicForTest = lesson;
                Loading card;
                try
                {
                    services.Game.TeamMatch = Seat(4, "squad");
                    card = Card(1.2);
                }
                finally
                {
                    Loading.TopicForTest = "";
                }
                int asked = flow.Calls.Count;
                List<Texture2D> pictures = Pictures();
                Loading cover = Loading.StartCover(new VisualElement(), SCREEN);
                Assert.That(Pictures().Except(pictures).Select(t => t.name + ", " + t.width + " x " + t.height), Is.Empty, "no picture is made for it");
                Assert.That(Words(cover), Is.EqualTo(Words(card)), lesson + ": word for word");
                Assert.That(cover.Topic, Is.EqualTo(lesson));
                double was = card.Progress;
                Assert.That(cover.Progress, Is.EqualTo(was), "the percent stands where it stood");
                for (int step = 0; step < Loading.COVER_STEPS.Count; step++)
                {
                    cover.Reached = step;
                    for (int i = 0; i < 90; i++)
                    {
                        cover.Process(1.0 / 60.0);
                        Assert.That(cover.Progress, Is.GreaterThanOrEqualTo(was), "never back");
                        was = cover.Progress;
                    }
                    Assert.That(was, Is.EqualTo(Loading.COVER_STEPS[step]).Within(1e-3), "step " + step);
                }
                cover.Reached = 0;
                cover.Process(1.0);
                Assert.That(cover.Progress, Is.EqualTo(was), "never back");
                Assert.That(flow.Calls.Count, Is.EqualTo(asked), "the page itself goes nowhere");
            }
        }

        [Test]
        public void AMatchWithoutACardIsReadAnewWithTheFirstLesson()
        {
            services.Game.TeamMatch = Seat(4, "squad");
            Loading other = Card(1.2);
            GDict back = Seat(1, "solo");
            back["vs"] = "RIVAL";
            services.Game.TeamMatch = back;                         // (gone back to: no card of its own)
            Loading cover = Loading.StartCover(new VisualElement(), SCREEN);
            Assert.That(cover.Topic, Is.EqualTo(Loading.FIRST_LESSON));
            Assert.That(cover.Q<Label>("MatchBadge").text.Trim(), Is.EqualTo("1 VS 1"), "not the last card's match: " + other.Q<Label>("MatchBadge").text);
            Assert.That(string.Join("|", Words(cover)), Does.Contain("VS RIVAL"));
            Assert.That(cover.Pct.text, Is.EqualTo("0%"));
            cover.Process(1.0);
            Assert.That(cover.Pct.text, Is.EqualTo("60%"));
        }

        /// In the app the page stands over every match: the card leaves the percent where the scene's goes on, and a match that had no card
        /// (the same again from the end of one) has the next lesson.
        [Test]
        public void AMatchOnThisPhoneGoesOnUnderTheSamePage()
        {
            Loading.CoverAll = true;
            services.Game.TeamMatch = new GDict();
            Loading card = Card(1.5);
            Assert.That(card.Progress, Is.EqualTo(Loading.CARD_SHARE).Within(0.01));
            Loading cover = Loading.StartCover(new VisualElement(), SCREEN);
            Assert.That(Words(cover), Is.EqualTo(Words(card)));
            Assert.That(cover.Progress, Is.EqualTo(card.Progress));
            Loading again = Loading.StartCover(new VisualElement(), SCREEN);
            Assert.That(again.Topic, Is.Not.EqualTo(card.Topic), "the next match, the next lesson");
            Assert.That(again.Pct.text, Is.EqualTo("0%"));
            again.Reached = 3;
            again.Process(1.0);
            Assert.That(again.Pct.text, Is.EqualTo("94%").Or.EqualTo("95%"));
        }

        /// MONSOON BAY's page says what is played there and nothing of a hall's rounds; its tips are true, one line each, one after the
        /// other.
        [Test]
        public void TheBigMapHasAPageOfItsOwn()
        {
            services.Game.TeamMatch = new GDict();
            BayStart.Wanted = true;
            Loading card = Loading.StartMatch(new VisualElement(), SCREEN);
            string[] words = card.Query<Label>().ToList().Select(l => l.text.Trim()).ToArray();
            Assert.That(card.Q<Label>("MatchArena").text, Is.EqualTo("MONSOON BAY"));
            Assert.That(card.Q<Label>("MatchMode").text, Is.EqualTo("LAST ONE STANDING"));
            Assert.That(words, Is.SupersetOf(new[] { "SOLO", BayTown.MEN + " PLAYERS", "9 MINUTES", "BOT: EASY", Loading.BAY_WORDS.title, Loading.BAY_TIPS[0] }));
            Assert.That(words.Any(w => w.StartsWith("FIRST TO", StringComparison.Ordinal)), Is.False, "no rounds there");
            Assert.That(card.Topic, Is.EqualTo(Loading.BAY_TOPIC));
            Assert.That(BayStart.Wanted, Is.True, "the scene takes it");
            BayStart.Wanted = false;                                    // (the scene took it)
            Loading cover = Loading.StartCover(new VisualElement(), SCREEN, true);
            Assert.That(Words(cover), Is.EqualTo(Words(card)));
            for (int i = 1; i <= Loading.BAY_TIPS.Count; i++)
                Assert.That(Loading.StartCover(new VisualElement(), SCREEN, true).Tip.text, Is.EqualTo(Loading.BAY_TIPS[i % Loading.BAY_TIPS.Count]), "another match there");
            Assert.That(Loading.StartMatch(new VisualElement(), SCREEN).Topic, Is.EqualTo(Loading.LESSONS[0]), "a hall's next: its own lessons go on where they were");

            foreach (string tip in Loading.BAY_TIPS)
            {
                Assert.That(tip.Length, Is.LessThanOrEqualTo(Loading.TIP_MOST), tip);
                Assert.That(tip, Does.EndWith("."));
            }
            Assert.That(Loading.BAY_TIPS[1], Does.Contain(BayWater.WARN.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " seconds before"));
            Assert.That(BayWater.BREAKS.Min(), Is.EqualTo(180.0), "no place goes under in the first 3 minutes");
            Assert.That(BayWater.WET_FREE, Is.EqualTo(3.0), "deep water hurts after 3 seconds");
        }

        /// Its drawing: nine places between canals, those that are gone under water, the next one with the map's sign round it, each word's
        /// line at what it names.
        [Test]
        public void TheBigMapsDrawingHasNinePlaces()
        {
            foreach (var size in new[] { new Vector2(640f, 432f), new Vector2(537.6f, 432f) })
            {
                var ci = new RecordingCanvas { Size = size };
                Loading.TeachCard.Paint(ci, Loading.BAY_TOPIC, 0);
                var card = new Rect(Vector2.zero, size);
                List<Rect> Of(Color c) => ci.Calls.Where(x => x.Op == "draw_rect" && (Color)x["color"] == c).Select(x => (Rect)x["rect"]).ToList();
                List<Rect> dry = Of(Loading.TeachCard.DRY), under = Of(Loading.TeachCard.WATER), ground = Of(Loading.TeachCard.CANAL), next = Of(Loading.TeachCard.WARNED);
                Assert.That((dry.Count, under.Count, ground.Count, next.Count), Is.EqualTo((6, 3, 1, 1)));
                Assert.That(card.Contains(ground[0].min) && card.Contains(ground[0].max), Is.True);
                foreach (Rect p in dry.Concat(under))
                {
                    Assert.That(ground[0].Contains(p.center), Is.True);
                    Assert.That(dry.Concat(under).Count(o => o.Overlaps(p)), Is.EqualTo(1), "canals between them");
                }
                Assert.That(dry, Does.Contain(next[0]), "the next one is dry still");
                var at = ci.Calls.Where(x => x.Op == "draw_circle" && (Color)x["color"] == UiKit.ACCENT_LINE).Select(x => (Vector2)x["position"]).ToList();
                Assert.That(at.Count, Is.EqualTo(3));
                Assert.That(under.Any(p => p.Contains(at[0])), Is.True, "UNDER WATER");
                Assert.That(dry.Any(p => p.Contains(at[1])) && !next[0].Contains(at[1]), Is.True, "DRY GROUND");
                Assert.That(next[0].Contains(at[2]), Is.True, "THE NEXT ONE");
                foreach (CanvasCall c in ci.Calls)
                    foreach (object value in c.Values)
                    {
                        if (!(value is Color color) || color.a < 0.05f) continue;
                        Color.RGBToHSV(color, out float hue, out float full, out _);
                        Assert.That(full > 0.08f && hue > 0.597f && hue < 0.93f, Is.False, "no indigo, no purple: " + c.Op + " " + color);
                    }
            }
        }

        [Test]
        public void TheLogSaysHowLongTheWayTook()
        {
            Assert.That(Loading.WayLine(10.0, 11.5, 12.0), Is.EqualTo("WolfArena: the match is seen after 2.00 s: scene 10.00, built 11.50, seen 12.00"));
            Loading.Asked();
            Assert.That(Loading.WayLine(10.0, -1.0, 12.0), Does.Match("after -?[0-9.]+ s: tap [0-9.]+, scene 10\\.00, seen 12\\.00$"));
            Loading.StartMatch(new VisualElement(), SCREEN);
            Assert.That(Loading.WayLine(10.0, 11.5, 12.0), Does.Match("card [0-9.]+, scene"));
            Assert.That(Loading.WayLine(10.0, 11.5, 12.0), Does.Not.Contain("card"), "said once");
        }

        [Test]
        public void AFrameOfThePageAllocatesNothing()
        {
            services.Game.TeamMatch = Seat(2, "duo");
            Loading cover = Loading.StartCover(new VisualElement(), SCREEN);
            cover.Reached = 1;
            for (int i = 0; i < 30; i++)
                cover.Process(1.0 / 60.0);
            QuietFrame.AllocatesNothing(() => cover.Process(0.001), "a frame of the page");
        }
    }
}
