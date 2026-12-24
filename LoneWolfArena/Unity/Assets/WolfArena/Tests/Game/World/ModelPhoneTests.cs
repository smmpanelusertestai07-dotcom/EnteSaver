// speed lane: the frame-rate governor plays whole matches on phones made of numbers (ModelPhone): pictures come only at whole
// refreshes of the screen, so what counts is an even beat, few changes of the 3D size and none that is for nothing. The numbers
// of the phones are estimates, worked out for each class of processor and graphics chip. Every match prints what the player saw.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.Game.Tests.World
{
    public sealed class ModelPhoneTests
    {
        const int LOW = 0, MEDIUM = 1, HIGH = 2, EXTREME = 3;

        // a match's fights in seconds, over and over
        static readonly double[] Rounds = { 75.0, 100.0, 60.0, 110.0, 90.0 };
        const double TEN_MINUTES = 600.0;
        // what a rule promises holds however the luck of a match falls: so many runs of it, not the one that happened to be first
        const int RUNS = 12;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            PerfGovernor.KnowsTheBeat = true;
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        static ModelPhone.Seen Play(ModelPhone phone, int level, double seconds, params double[] fights)
        {
            ModelPhone.Seen seen = phone.Play(level, seconds, fights);
            TestContext.WriteLine(seen.Story());
            // what no player may ever see
            Assert.That(seen.Levels, Is.Ordered.Descending, "a level that comes back");
            Assert.That(seen.Said, Has.Count.EqualTo(seen.Levels.Count - 1), "a level that goes without its line");
            for (int i = 0; i < seen.SizesInFights.Count && fights.Length > 0; i++)
                Assert.That(seen.SizesInFights[i], Is.LessThanOrEqualTo(i == 0 || seen.NewLevelAfter.Contains(i) ? 2 : 1),
                    "changes of the size in fight " + (i + 1) + " (a level's first one: two)");
            return seen;
        }

        // ---------------------------------------------------------------- one minute

        /// A minute of a fight at MEDIUM on a screen of 60 Hz: the size goes at once to where the fastest beat in reach comes, also where the
        /// picture saves less, or more, by a smaller size than the rule thinks (`stays`), and nothing changes where the
        /// processor holds the pictures or where all is well.
        [TestCase(39.0, 21.0, 29.0, 1)]
        [TestCase(20.0, 10.0, 57.0, 1)]
        [TestCase(17.0, 10.0, 57.0, 1)]
        [TestCase(27.0, 10.0, 29.5, 0)]
        [TestCase(14.0, 24.0, 29.5, 0)]
        [TestCase(10.0, 10.0, 59.5, 0)]
        public void AMinuteOfAFightComesAtTheFastestBeatInReach(double chip, double main, double atLeast, int changes)
        {
            foreach (double stays in new[] { 0.5, 0.3, 0.6 })
                using (var phone = new ModelPhone
                {
                    Name = "chip " + chip + ", processor " + main + ", stays " + stays, Main = main, Chip = new[] { chip, chip, chip, chip },
                    Stays = new[] { stays, stays, stays, stays }, SlowFor = 0.0, Noise = 0.03, Side = 1080,
                })
                {
                    ModelPhone.Seen seen = Play(phone, MEDIUM, 75.0, 60.0);
                    Assert.That(seen.Rate, Is.GreaterThan(atLeast), "stays " + stays);
                    Assert.That(seen.SizesInAll, Is.LessThanOrEqualTo(changes + (stays == 0.5 ? 0 : changes)), "stays " + stays);
                    Assert.That(seen.Levels, Is.EqualTo(new[] { MEDIUM }));
                }
        }

        // ---------------------------------------------------------------- ten minutes

        // a phone with 4 GB, a screen of 720 lines and a cheap chip; the same with one core of a middle one
        static ModelPhone Cheap(double main) => new ModelPhone { Main = main, Chip = new[] { 11.0, 17.0, 28.0, 28.0 }, Stays = new[] { 0.6, 0.5, 0.4, 0.4 } };

        static ModelPhone OneCore(double main) => new ModelPhone
        {
            Main = main, Chip = new[] { 19.0, 35.0, 54.0, 54.0 }, Stays = new[] { 0.6, 0.5, 0.4, 0.4 }, Gpu = "Mali-G57",
        };

        static ModelPhone Strong(double hz, double asked) => new ModelPhone
        {
            Hz = hz, Asked = asked, Main = 6.0, Chip = new[] { 2.5, 4.0, 6.5, 8.0 }, Side = 1080, MemoryMb = 7600, Gpu = "Adreno (TM) 730",
        };

        static ModelPhone At90(double asked) => new ModelPhone
        {
            Hz = 90.0, Asked = asked, Main = 9.0, Chip = new[] { 7.0, 12.0, 21.0, 21.0 }, Side = 1080, MemoryMb = 5600, Gpu = "Mali-G57 MC2",
        };

        static ModelPhone Old(double main, double chip) => new ModelPhone
        {
            Main = main, Chip = new[] { chip, 60.0, 90.0, 95.0 }, Told = 0.0, MemoryMb = 2800, Gpu = "PowerVR Rogue GE8320",
        };

        static IEnumerable<TestCaseData> Phones()
        {
            TestCaseData A(string name, int level, Func<ModelPhone> phone, double atLeast, int changes) =>
                new TestCaseData(name, phone, level, atLeast, changes).SetName("AMatchOfTenMinutes: " + name);

            yield return A("a strong phone, HIGH", HIGH, () => Strong(60.0, 60.0), 59.9, 0);
            yield return A("a strong phone, EXTREME", EXTREME, () => Strong(60.0, 60.0), 59.9, 0);
            yield return A("a cheap chip, MEDIUM, the processor needs two refreshes", MEDIUM, () => Cheap(20.1), 29.9, 0);
            yield return A("a cheap chip, HIGH, the processor needs two refreshes", HIGH, () => Cheap(20.1), 29.8, 1);
            yield return A("a cheap chip, EXTREME, the processor needs two refreshes", EXTREME, () => Cheap(20.1), 29.8, 1);
            yield return A("a cheap chip, MEDIUM, a quicker processor", MEDIUM, () => Cheap(13.8), 58.5, 3);
            yield return A("a cheap chip, HIGH, a quicker processor", HIGH, () => Cheap(13.8), 29.8, 1);
            yield return A("one core of a middle chip, LOW", LOW, () => OneCore(20.1), 29.9, 0);
            yield return A("one core of a middle chip, MEDIUM", MEDIUM, () => OneCore(20.1), 29.5, 2);
            yield return A("small and old, tells nothing of its chip, LOW", LOW, () => Old(27.0, 36.0), 27.0, 2);
            yield return A("small and old, a size is of no help, LOW", LOW, () => Old(13.8, 24.0), 29.5, 2);
            yield return A("90 Hz, 60 asked for, MEDIUM", MEDIUM, () => At90(60.0), 44.9, 0);
            yield return A("90 Hz, 60 asked for, HIGH", HIGH, () => At90(60.0), 44.0, 2);
            yield return A("90 Hz, 90 asked for, MEDIUM", MEDIUM, () => At90(90.0), 88.0, 2);
            yield return A("120 Hz, 120 asked for, HIGH", HIGH, () => Strong(120.0, 120.0), 118.0, 2);
        }

        /// Whole matches: an even beat, and at the most so many changes of the size in all fights together; the level stays.
        [TestCaseSource(nameof(Phones))]
        public void AMatchOfTenMinutes(string name, Func<ModelPhone> make, int level, double atLeast, int changes)
        {
            using (ModelPhone phone = make())
            {
                phone.Name = name;
                ModelPhone.Seen seen = Play(phone, level, TEN_MINUTES, Rounds);
                Assert.That(seen.Rate, Is.GreaterThan(atLeast), "pictures a second");
                Assert.That(seen.LateShare, Is.LessThan(0.05), "95 of 100 on their beat");
                Assert.That(seen.SizesInAll, Is.LessThanOrEqualTo(changes), "changes of the size in fights");
                Assert.That(seen.Levels, Is.EqualTo(new[] { level }));
            }
        }

        /// A screen of 120 Hz on a phone that is hot from the eighth minute on: it takes the next beat, evenly, and asks for no try-outs: at
        /// the most one smaller picture in each fight that the heat rises through (it takes a minute) and one after.
        [TestCase(120.0, 2)]
        [TestCase(60.0, 3)]
        public void APhoneThatGetsHotTakesTheNextBeat(double asked, int changes)
        {
            for (int run = 0; run < RUNS; run++)
                using (ModelPhone phone = Strong(120.0, asked))
                {
                    phone.Name = "hot after eight minutes, " + asked + " asked for, run " + run;
                    phone.Run = run;
                    phone.HotAt = 480.0;
                    phone.HotBy = 1.7;
                    if (asked < 100.0)                   // (hot, its processor has a tenth of the two refreshes to spare)
                        (phone.Main, phone.Chip) = (8.0, new[] { 5.0, 8.0, 13.0, 16.0 });
                    ModelPhone.Seen seen = Play(phone, HIGH, 720.0, Rounds);
                    Assert.That(seen.Rates[0], Is.EqualTo(asked).Within(0.5));
                    Assert.That(seen.Rates.Last(), Is.GreaterThan(54.0), "hot: 60, run " + run);
                    Assert.That(seen.SizesInAll, Is.LessThanOrEqualTo(changes), "run " + run);
                    Assert.That(seen.Levels, Is.EqualTo(new[] { HIGH }));
                }
        }

        // ---------------------------------------------------------------- between two fights

        /// A match that begins slowly (a phone that still loads) is not held at that: the faster beat comes some seconds into the second
        /// fight.
        [Test]
        public void ASlowFirstFightDoesNotSetTheBeatForTheMatch()
        {
            using (var phone = new ModelPhone
            {
                Name = "slow in the first fight, 20 ms", Chip = new[] { 20.0, 20.0, 20.0, 20.0 }, SlowFor = 90.0, SlowBy = 1.5, Side = 1080, Noise = 0.03,
            })
            {
                ModelPhone.Seen seen = Play(phone, MEDIUM, TEN_MINUTES, Rounds);
                Assert.That(seen.Rates[0], Is.EqualTo(30.0).Within(1.0));
                Assert.That(seen.Rates[1], Is.GreaterThan(50.0));
                Assert.That(seen.Rates.Skip(2).Min(), Is.GreaterThan(57.0));
                Assert.That(seen.SizesInAll, Is.LessThanOrEqualTo(3));
            }
        }

        /// ... and the bigger picture comes between two fights, in one step.
        [Test]
        public void TheFullPictureComesBackBetweenTwoFights()
        {
            using (var phone = new ModelPhone
            {
                Name = "slow in the first fight, 12 ms", Chip = new[] { 12.0, 12.0, 12.0, 12.0 }, SlowFor = 90.0, SlowBy = 1.6, Side = 1080, Noise = 0.03,
            })
            {
                ModelPhone.Seen seen = Play(phone, MEDIUM, TEN_MINUTES, Rounds);
                Assert.That(seen.Rates[0], Is.GreaterThan(50.0));
                Assert.That(seen.Rates.Skip(1).Min(), Is.GreaterThan(59.0));
                Assert.That((seen.SizesInFights[0], seen.SizesInAll, seen.SizesBetween, seen.LastSize), Is.EqualTo((1, 1, 1, 1.0)));
            }
        }

        /// Cheap fights and dear ones in turn: a picture that got bigger after a cheap one and was too much for the next stays small for the
        /// rest of the match. It does not go up and down with every round.
        [Test]
        public void APictureThatWasTooBigOnceStaysSmall()
        {
            for (int run = 0; run < RUNS; run++)
                using (var phone = new ModelPhone
                {
                    Name = "cheap and dear fights in turn, run " + run, Run = run, Chip = new[] { 16.0, 16.0, 16.0, 16.0 }, FightsCost = new[] { 1.25, 0.75 },
                    SlowFor = 0.0, Side = 1080, Noise = 0.03,
                })
                {
                    ModelPhone.Seen seen = Play(phone, MEDIUM, 1200.0, Rounds);
                    Assert.That(seen.Bigger, Is.EqualTo(1), "bigger once in twenty minutes, run " + run);
                    // (smaller again in the third fight; one step more in a later dear one is all there may come)
                    Assert.That(seen.SizesInFights[2], Is.EqualTo(1), "taken back in the next dear fight, run " + run);
                    Assert.That(seen.SizesInFights.Skip(3).Sum(), Is.LessThanOrEqualTo(1), "... and for good, run " + run);
                    Assert.That(seen.LastSize, Is.LessThan(0.8));
                    Assert.That(seen.Rate, Is.GreaterThan(57.0));
                }
        }

        // ---------------------------------------------------------------- what the frame timers do not tell, or tell wrong

        /// Held at 30 from outside the game for a while: nothing changes, and the pictures come at 60 again afterwards.
        [Test]
        public void APhoneThatIsHeldFromOutsideChangesNothing()
        {
            using (var phone = new ModelPhone { Name = "held at 30 for two minutes", Main = 9.0, Held = 30.0, HeldFrom = 40.0, HeldTo = 160.0 })
            {
                phone.Chip = new[] { 6.0, 9.0, 12.0, 14.0 };
                ModelPhone.Seen seen = Play(phone, MEDIUM, 300.0, Rounds);
                Assert.That(seen.Events, Is.Empty);
                Assert.That(seen.Rates.Last(), Is.EqualTo(60.0).Within(0.5));
            }
        }

        /// A chip that clocks itself down while the pictures wait tells more ms than it needs. It may cost one try-out: small, and back.
        [TestCase(20.0, 0.0)]
        [TestCase(14.0, 30.0)]
        [TestCase(28.0, 0.0)]
        public void AChipThatClocksItselfDownIsAskedOnceAtTheMost(double chip, double held)
        {
            using (var phone = new ModelPhone
            {
                Name = "clocks itself down, " + chip + " ms" + (held > 0.0 ? ", held at 30" : ""), ClocksItselfDown = true, Held = held, Side = 1080,
                Chip = new[] { chip, chip, chip, chip },
            })
            {
                ModelPhone.Seen seen = Play(phone, MEDIUM, TEN_MINUTES, Rounds);
                Assert.That(seen.SizesInAll, Is.LessThanOrEqualTo(2));
                Assert.That(seen.Rates.Min(), Is.GreaterThan(29.0));
                Assert.That(seen.Rates.Last() > 57.0 || seen.LastSize > 0.9, Is.True, "a small picture only where it gives 60");
                Assert.That(seen.Levels, Is.EqualTo(new[] { MEDIUM }));
            }
        }

        /// A driver that tells too little of the chip: the size that should do does not. That beat is given up between two fights, tried once
        /// more in the next match, and then no more.
        [Test]
        public void ABeatThatDoesNotComeIsTriedInTwoMatchesAndNoMore()
        {
            for (int run = 0; run < RUNS; run++)
                using (var phone = new ModelPhone
                {
                    Name = "tells two thirds, run " + run, Run = run, Told = 0.67, Chip = new[] { 27.0, 27.0, 27.0, 27.0 }, SlowFor = 0.0, Noise = 0.03, Side = 1080,
                })
                    for (int match = 1; match <= 4; match++)
                    {
                        ModelPhone.Seen seen = Play(phone, MEDIUM, 420.0, Rounds);
                        string at = "run " + run + ", match " + match;
                        Assert.That(seen.Bigger, Is.EqualTo(match <= 2 ? 1 : 0), at + ": small for a fight or two, and back once");
                        Assert.That(seen.SizesInFights.Skip(2).Sum(), Is.EqualTo(0), at + ": the third fight and all after it are left alone");
                        if (match > 2)
                            Assert.That(seen.Events, Is.Empty, at + ": not tried again");
                        Assert.That(seen.LastSize, Is.EqualTo(1.0), at);
                        Assert.That(seen.Rates.Min(), Is.GreaterThan(29.0), at);
                    }
        }

        /// A driver that tells nothing of the chip: the smallest size at once, kept where the pictures come a beat faster and made bigger
        /// between two fights as far as that goes; else back to the full one.
        [TestCase(20.0, 57.0, true)]
        [TestCase(30.0, 29.5, false)]
        public void ASizeIsTriedOnceWhereTheChipTellsNothing(double chip, double atLeast, bool helps)
        {
            using (var phone = new ModelPhone
            {
                Name = "tells nothing, " + chip + " ms", Told = 0.0, Side = 1080, Chip = new[] { chip, chip, chip, chip }, SlowFor = 0.0, Noise = 0.03,
            })
            {
                ModelPhone.Seen seen = Play(phone, MEDIUM, TEN_MINUTES, Rounds);
                Assert.That(seen.Rates.Last(), Is.GreaterThan(atLeast));
                Assert.That(seen.LastSize, helps ? Is.LessThan(0.9) : Is.EqualTo(1.0).Within(1e-9));
                Assert.That(seen.SizesInAll, Is.LessThanOrEqualTo(3));
                Assert.That(seen.SizesInFights.Skip(3).Sum(), Is.EqualTo(0), "no more try-outs later");
            }
        }

        /// A phone that lets its screen run at another rate in the middle of a match: beats are counted anew, and a picture that is small for
        /// 60 a second stays so. (120 to 60, 60 to 120, and to 90, where 60 asked for are 45: there the full one does.)
        [TestCase(120.0, 60.0, 57.0, 0.85)]
        [TestCase(60.0, 120.0, 57.0, 0.85)]
        [TestCase(60.0, 90.0, 44.0, 1.0)]
        public void TheScreensRateMayChangeInTheMiddleOfAMatch(double hz, double then, double atLeast, double size)
        {
            using (var phone = new ModelPhone
            {
                Name = hz + " Hz, then " + then, Hz = hz, HzFrom = 150.0, HzThen = then, Chip = new[] { 17.0, 17.0, 17.0, 17.0 }, SlowFor = 0.0, Noise = 0.03,
                Side = 1080,
            })
            {
                ModelPhone.Seen seen = Play(phone, MEDIUM, TEN_MINUTES, Rounds);
                Assert.That(seen.Rates.Skip(2).Min(), Is.GreaterThan(atLeast));
                Assert.That(seen.LastSize, Is.EqualTo(size).Within(0.101));
                Assert.That(seen.SizesInAll, Is.LessThanOrEqualTo(3));
            }
        }

        // ---------------------------------------------------------------- the level

        /// Fewer than an even 30 even with the plan carried out: the level goes down in the break, with its line, once, and to one that the
        /// phone holds. Where the processor is the slow part it stays: a lower one would come as slowly.
        [TestCase(HIGH, 10.0, 90.0, MEDIUM)]
        [TestCase(HIGH, 10.0, 52.0, MEDIUM)]
        [TestCase(HIGH, 41.5, 90.0, MEDIUM)]
        [TestCase(HIGH, 41.5, 60.0, HIGH)]
        [TestCase(HIGH, 41.5, 20.0, HIGH)]
        public void ALevelThatGivesNoEven30GoesDownInTheBreak(int level, double main, double chip, int then)
        {
            using (var phone = new ModelPhone
            {
                Name = "HIGH at " + chip + " ms, processor " + main, Main = main, Chip = new[] { chip * 0.4, chip * 0.6, chip, chip }, MemoryMb = 5600,
                Gpu = "Mali-G57 MC2", Side = 1080,
            })
            {
                ModelPhone.Seen seen = Play(phone, level, TEN_MINUTES, Rounds);
                Assert.That(seen.Levels.Last(), Is.EqualTo(then));
                Assert.That(seen.Said, Is.EqualTo(then == level ? new string[0] : new[]
                {
                    "GRAPHICS GO DOWN TO " + GameState.GRAPHICS_NAMES[then] + " | " + GameState.GRAPHICS_NAMES[level] + " IS TOO SLOW ON THIS PHONE",
                }));
                Assert.That(seen.Events.Where(e => e.Contains(" -> MEDIUM")).All(e => e.Contains("break after")), Is.True, "in the break");
            }
        }

        /// Against the target dummy there is no break: the level goes down while the pause menu is open. Without a pause, or where an
        /// even 30 comes, it stays.
        [TestCase(90.0, 100.0, true)]
        [TestCase(90.0, 20.0, false)]                    // (too early: ten slow seconds first)
        [TestCase(90.0, 0.0, false)]
        [TestCase(28.0, 100.0, false)]
        public void AgainstTheTargetDummyTheLevelGoesDownInAPause(double chip, double pausedAt, bool down)
        {
            using (var phone = new ModelPhone
            {
                Name = "the target dummy, HIGH at " + chip + " ms, a pause at " + pausedAt + " s", Chip = new[] { 14.0, 25.0, chip, chip }, MemoryMb = 5600,
                Gpu = "Mali-G57 MC2", Side = 1080, PausedAt = pausedAt,
            })
            {
                ModelPhone.Seen seen = Play(phone, HIGH, 240.0);
                Assert.That(seen.Levels, Is.EqualTo(down ? new[] { HIGH, MEDIUM } : new[] { HIGH }));
                Assert.That(seen.Events.Where(e => e.Contains(" -> MEDIUM")).All(e => e.Contains("paused, ")), Is.True);
                Assert.That(seen.SizesInAll, Is.LessThanOrEqualTo(3), "a fight of four minutes");
            }
        }

        // ---------------------------------------------------------------- the next match, and a level changed in the middle of one

        /// The next match at the same level begins at the size the last one ended with, before its first fight; another level, or another
        /// screen, at its own.
        [Test]
        public void TheNextMatchBeginsWhereTheLastOneEnded()
        {
            using (ModelPhone phone = Cheap(13.8))
            {
                phone.Name = "two matches";
                ModelPhone.Seen first = Play(phone, MEDIUM, 300.0, Rounds), second = Play(phone, MEDIUM, 300.0, Rounds);
                Assert.That(first.SizesInFights[0], Is.GreaterThan(0));
                Assert.That(second.SizesInAll, Is.LessThanOrEqualTo(1), "nothing to find out again");
                Assert.That(second.Rates[0], Is.GreaterThan(first.Rates[0]));
                Assert.That(second.Events[0], Does.Contain("pick after 0"), "before the first fight");
                ModelPhone.Seen low = Play(phone, LOW, 120.0, Rounds);
                Assert.That(low.Events, Is.Empty, "LOW is another level");
                phone.Side = 1080;
                Assert.That(Play(phone, MEDIUM, 17.0, Rounds).Events, Is.Empty, "another screen");
            }
        }

        // ---------------------------------------------------------------- AUTO's measurement

        /// AUTO goes by the work: a picture of 17 ms is shown for 33, and so is one of 30. A slow processor takes no level down (it is as
        /// slow at every level), and where nobody tells the chip's time a level goes for a beat too many, one at a time.
        [TestCase(MEDIUM, 33.3, 9.0, 17.0, MEDIUM)]      // an even 30 with 17 ms of work: the governor makes 60 of it
        [TestCase(MEDIUM, 33.3, 9.0, 29.0, MEDIUM)]
        [TestCase(MEDIUM, 50.0, 9.0, 31.0, LOW)]
        [TestCase(MEDIUM, 33.3, 22.0, 10.0, MEDIUM)]     // the processor alone is slow
        [TestCase(HIGH, 33.3, 22.0, 10.0, HIGH)]
        [TestCase(HIGH, 33.3, 22.0, 29.0, HIGH)]         // ... and the chip has as long as it
        [TestCase(HIGH, 50.0, 40.0, 40.0, HIGH)]
        [TestCase(HIGH, 16.7, 9.0, 14.0, HIGH)]
        [TestCase(HIGH, 33.3, 9.0, 18.0, HIGH)]          // 60 at 0.8 of its size
        [TestCase(HIGH, 33.3, 9.0, 21.0, MEDIUM)]        // MEDIUM gives more
        [TestCase(HIGH, 66.7, 9.0, 50.0, LOW)]
        [TestCase(MEDIUM, 16.7, 9.0, 7.0, HIGH)]
        [TestCase(MEDIUM, 16.7, 14.0, 7.0, HIGH)]        // (the processor has no more to do at HIGH)
        [TestCase(MEDIUM, 16.7, 9.0, 8.0, MEDIUM)]
        [TestCase(LOW, 16.7, 9.0, 5.0, MEDIUM)]
        [TestCase(LOW, 66.7, 9.0, 60.0, LOW)]
        // the chip's time is not told
        [TestCase(HIGH, 33.3, 9.0, 0.0, MEDIUM)]
        [TestCase(HIGH, 50.0, 9.0, 0.0, LOW)]
        [TestCase(HIGH, 33.3, 22.0, 0.0, HIGH)]          // the processor explains it
        [TestCase(HIGH, 33.3, 0.0, 0.0, MEDIUM)]
        [TestCase(MEDIUM, 16.7, 9.0, 0.0, MEDIUM)]       // no level up
        public void AutoGoesByTheWorkAndNotByHowLongAPictureIsShown(int level, double shown, double main, double chip, int picked)
        {
            List<float> frames = Enumerable.Repeat((float)shown, 90).ToList();
            const double t60 = 1000.0 / 60.0;
            Assert.That(PerfGovernor.RefineByWork(level, frames, main, chip, t60, t60), Is.EqualTo(picked));
            Assert.That(PerfGovernor.RefineByWork(level, frames, main, chip, t60, t60, false), Is.EqualTo(Math.Min(picked, level)), "the second one");
            Assert.That(PerfGovernor.RefineByWork(level, frames, main, chip, t60, t60, true, true), Is.EqualTo(level), "held from outside");
            Assert.That(PerfGovernor.RefineByWork(level, frames, main, chip, t60, t60, true, false, level), Is.LessThanOrEqualTo(level), "no more than it holds");
            Assert.That(PerfGovernor.RefineByWork(level, frames.GetRange(0, 3), main, chip, t60, t60), Is.EqualTo(level), "too few pictures");
        }

        /// 60 asked for on a screen of 90 Hz are 45, and in time.
        [TestCase(MEDIUM, 90, 60, 22.2, 12.0, MEDIUM)]
        [TestCase(MEDIUM, 90, 60, 22.2, 9.0, HIGH)]
        [TestCase(HIGH, 90, 60, 22.2, 19.0, HIGH)]
        [TestCase(HIGH, 90, 60, 33.3, 27.0, MEDIUM)]
        [TestCase(MEDIUM, 60, 30, 33.3, 14.0, HIGH)]
        [TestCase(HIGH, 60, 30, 33.3, 35.0, HIGH)]
        public void AutoCountsTheScreensRefreshes(int level, int hz, int asked, double shown, double chip, int picked) =>
            Assert.That(PerfGovernor.RefineByWork(level, Enumerable.Repeat((float)shown, 90).ToList(), 9.0, chip, 1000.0 / Math.Min(hz, asked), 1000.0 / hz),
                Is.EqualTo(picked));

        // ---------------------------------------------------------------- the log, and no garbage

        /// Each new size is one line in a test build's log, with what it goes by.
        [Test]
        public void ANewSizeIsALineInTheLog()
        {
            var lines = new List<string>();
            void Hear(string text, string stack, LogType type)
            {
                if (text.StartsWith("WolfArena: the 3D resolution", StringComparison.Ordinal))
                    lines.Add(text);
            }
            Application.logMessageReceived += Hear;
            try
            {
                using (var phone = new ModelPhone { Name = "20 ms", Chip = new[] { 20.0, 20.0, 20.0, 20.0 }, SlowFor = 0.0, Noise = 0.0, Side = 1080 })
                    Play(phone, MEDIUM, 30.0, Rounds);
            }
            finally
            {
                Application.logMessageReceived -= Hear;
            }
            Assert.That(lines, Is.EqualTo(new[]
            {
                "WolfArena: the 3D resolution goes from 67 to 47 %, for 60 pictures a second: median frame 33.3 ms, busy 20.0 ms, target 16.7 ms, "
                    + "the graphics chip 20.0 ms",
            }));
        }

        /// The frames of a match leave no garbage, late ones and the looks at their windows too.
        [Test]
        public void AMatchLeavesNoGarbage()
        {
            using (var phone = new ModelPhone { Name = "no garbage", Chip = new[] { 27.0, 27.0, 27.0, 27.0 } })
            {
                Play(phone, MEDIUM, 60.0, Rounds);
                PerfGovernor g = phone.Governor;
                QuietFrame.AllocatesNothing(() =>
                {
                    for (int i = 0; i < 300; i++)
                        g.Process(i % 60 < 30 ? 1.0 / 30.0 : 1.0 / 15.0, 1, 60, 60.0);
                }, "300 frames of a fight");
            }
        }
    }
}
