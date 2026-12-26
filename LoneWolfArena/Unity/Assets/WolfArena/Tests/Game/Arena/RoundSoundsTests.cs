// The sounds of a match's big moments (RoundSounds): which one, how loud and when, and that the files are what they should be.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.Game.Tests
{
    public class RoundSoundsTests
    {
        const double Dt = 1.0 / 60.0;

        sealed class Heard : IAudio
        {
            public readonly List<string> All = new List<string>(64);
            public double Now;
            public bool Quiet;

            public void Play(string soundName, double volumeDb, double pitch)
            {
                if (!Quiet)
                    All.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2:0.0}", soundName, volumeDb, Now));
            }
            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb, double pitch, double maxDistance) { }
            public void PlayMusic(string soundName, double volumeDb) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb) { }
            public void StopAmbience() { }
        }

        Heard heard;
        RoundSounds sounds;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Services.Register<IAudio>(heard = new Heard());
            sounds = new RoundSounds();
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        string[] Over(double seconds)
        {
            for (double end = heard.Now + seconds; heard.Now < end - 1e-9;)
            {
                heard.Now += Dt;
                sounds.Tick(Dt);
            }
            string[] all = heard.All.ToArray();
            heard.All.Clear();
            return all;
        }

        [Test]
        public void ARoundHasItsOwnSoundAndTheMatchTheSting()
        {
            sounds.RoundOver(1, false, false);
            Assert.That(heard.All, Is.Empty, "the last kill is heard first");
            Assert.That(Over(6.0), Is.EqualTo(new[] { "round_won -2.5 0.5" }));
            sounds.RoundOver(-1, false, false);
            Assert.That(Over(6.0).Single(), Does.StartWith("round_lost -2.5 "));
            sounds.RoundOver(0, false, false);
            Assert.That(Over(6.0).Single(), Does.StartWith("round_lost -6 "), "a draw: softer");

            foreach ((int won, bool word, string what, double after) in new[]
            {
                (1, true, "victory_sting 0", RoundRules.VICTORY_WORD_AT - RoundSounds.STING_CHORD), (1, false, "victory_sting 0", 0.0),
                (-1, true, "defeat_sting 0", RoundSounds.DEFEAT_AFTER), (-1, false, "defeat_sting 0", RoundSounds.DEFEAT_AFTER), (0, false, "round_lost -6", 0.0),
            })
            {
                heard.Now = 0.0;
                sounds.RoundOver(won, true, false, word);
                if (after > 0.0)
                    Assert.That(heard.All, Is.Empty, what);
                string one = Over(6.0).Single();                             // (alone: the round that decides the match has no sound of its own)
                Assert.That(one, Does.StartWith(what + " "));
                Assert.That(double.Parse(one.Substring(one.LastIndexOf(' ')), CultureInfo.InvariantCulture), Is.EqualTo(after).Within(0.08), what);
            }
        }

        /// The chord of the win's sting falls on the golden word: STING_CHORD is where the file has it.
        [Test]
        public void TheStingsChordFallsOnTheGoldenWord()
        {
            AudioClip clip = Resources.Load<AudioClip>(Audio.DIR + "victory_sting");
            clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            Assert.That(clip.GetData(data, 0), Is.True);
            int n = clip.frequency * clip.channels / 50, at = 0;           // (20 ms)
            double before = 0.0, best = 0.0;
            for (int i = 0; i + n <= data.Length; i += n)
            {
                double sum = 1e-9;
                for (int k = 0; k < n; k++)
                    sum += data[i + k] * (double)data[i + k];
                if (i > 15 * n && sum / before > best)                       // (after its first notes)
                {
                    best = sum / before;
                    at = i / n;
                }
                before = sum;
            }
            Assert.That(at * 0.02, Is.EqualTo(RoundSounds.STING_CHORD).Within(0.05));
            Assert.That(RoundRules.VICTORY_WORD_AT - RoundSounds.STING_CHORD, Is.InRange(0.0, RoundRules.RESULTS_WIN_AT - clip.length * 0.8), "it rings out over the word");
        }

        [Test]
        public void GoingDownAndGettingUpAreHeard()
        {
            sounds.Down(true);
            Assert.That(Over(0.05).Single(), Does.StartWith("down_self -2 "), "at once");
            sounds.Down(false);
            sounds.Down(false);
            Assert.That(Over(0.9).Single(), Does.StartWith("mate_down -5 "), "two of his team at once: one call");
            sounds.Down(false);
            Assert.That(Over(0.2), Is.Empty, "within the same second: none");
            sounds.Down(false);
            Assert.That(Over(0.05).Single(), Does.StartWith("mate_down -5 "));
            sounds.Down(true);
            Assert.That(Over(0.05).Single(), Does.StartWith("down_self "), "his own is never left out");
            sounds.Revived();
            Assert.That(Over(0.05).Single(), Does.StartWith("revived -4 "));
        }

        /// A drop each second of the last five that the warning over the fight names, and none twice.
        [Test]
        public void TheFloodsLastFiveSecondsAreHeard()
        {
            for (int round = 0; round < 2; round++)
            {
                heard.Now = 0.0;
                for (double left = 12.0; left > -2.0; left -= Dt)
                {
                    heard.Now += Dt;
                    sounds.Flood(left > 0.0 && left < 10.0, left);
                }
                Assert.That(heard.All, Is.EqualTo(new[] { "flood_tick -10 7.0", "flood_tick -10 8.0", "flood_tick -10 9.0", "flood_tick -10 10.0", "flood_tick -10 11.0" }));
                heard.All.Clear();
            }
            sounds.Flood(false, 3.0);
            Assert.That(heard.All, Is.Empty, "where nothing is written, nothing ticks");
        }

        [Test]
        public void WhatStillWaitsIsNotHeardByWhoLeaves()
        {
            sounds.RoundOver(1, true, false);
            Over(1.0);
            sounds.Drop();
            Assert.That(Over(6.0), Is.Empty);
        }

        [Test]
        public void TheMatchPointIsHeardAsTheBandSaysIt()
        {
            sounds.RoundOver(1, false, true);
            Assert.That(Over(RoundRules.BREAK_BAND_AT - 0.1), Is.EqualTo(new[] { "round_won -2.5 0.5" }));
            Assert.That(Over(0.2), Is.EqualTo(new[] { string.Format(CultureInfo.InvariantCulture, "match_point -3 {0:0.0}", RoundRules.BREAK_BAND_AT) }));
            Assert.That(Over(3.0), Is.Empty);
        }

        [Test]
        public void TheSecondAndTheThirdOfARoundAreHeardWithTheirBadge()
        {
            string[] One(int round)
            {
                sounds.Kill(round);
                Assert.That(heard.All, Is.Empty, "the kill's own sound first");
                return Over(1.0).Select(s => s.Substring(0, s.LastIndexOf(' '))).ToArray();
            }
            Assert.That(One(1), Is.Empty, "the first: its own sound alone (HUD.ConfirmKill)");
            Assert.That(One(1), Is.EqualTo(new[] { "kill_2 -2.5" }));
            Assert.That(One(1), Is.EqualTo(new[] { "kill_3 -2.5" }));
            Assert.That(One(1), Is.EqualTo(new[] { "kill_3 -2.5" }), "a fourth: its badge says TRIPLE too");
            Assert.That(One(2), Is.Empty, "a new round counts from one");
            Assert.That(One(2), Is.EqualTo(new[] { "kill_2 -2.5" }));
            sounds.Knock();
            Assert.That(Over(0.1).Single(), Does.StartWith("knock -3 "), "at once");
        }

        [Test]
        public void WithTheBadgesOffAKillSoundsAsTheFirst()
        {
            var game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            Services.Register(game);
            game.Settings["kill_badges"] = false;
            for (int i = 0; i < 4; i++)
                sounds.Kill(1);
            Assert.That(Over(2.0), Is.Empty);
        }

        [Test]
        public void AFrameMakesNothing()
        {
            heard.Quiet = true;
            sounds.Down(true);
            sounds.Down(false);
            sounds.Revived();
            sounds.Flood(true, 4.5);
            sounds.Kill(1);
            sounds.Tick(Dt);
            sounds.RoundOver(1, false, true);
            Over(6.0);
            Assert.That(() =>
            {
                sounds.Kill(2);
                sounds.Kill(2);
                sounds.RoundOver(1, false, true);
                sounds.Down(true);
                sounds.Down(false);
                sounds.Revived();
                for (int i = 0; i < 400; i++)
                {
                    sounds.Tick(Dt);
                    sounds.Flood(true, 5.0 - i * Dt);
                }
            }, Is.Not.AllocatingGCMemory());
        }

        /// How long they are, and that none is louder than a kill's own sound by more than the ear forgives: the loudest 50 ms of each as it
        /// is played. The menus' tap is about as loud as their other two.
        [Test]
        public void TheFilesAreShortAndEvenlyLoud()
        {
            double kill = Loudest("kill_confirm", 0.0);
            foreach ((string name, double db, float most, double under) in new[]
            {
                ("kill_2", -2.5, 0.9f, 4.0), ("kill_3", -2.5, 1.1f, 4.0), ("knock", -3.0, 0.35f, 4.0), ("round_won", -2.5, 1.2f, 4.0),
                ("round_lost", -2.5, 1.2f, 4.0), ("match_point", -3.0, 0.8f, 4.0), ("down_self", -2.0, 0.9f, 4.0), ("revived", -4.0, 0.7f, 4.0),
                // (and the small ones: a mate's call, the counter, the flood's drop, the softest)
                ("mate_down", -5.0, 0.45f, 7.0), ("shop_buy", -4.0, 0.38f, 7.0), ("shop_no", -6.0, 0.18f, 9.0), ("flood_tick", -10.0, 0.12f, 12.0),
            })
            {
                AudioClip clip = Resources.Load<AudioClip>(Audio.DIR + name);
                Assert.That(clip, Is.Not.Null, name);
                Assert.That((clip.channels, clip.frequency), Is.EqualTo((1, 44100)), name);
                Assert.That(clip.length, Is.EqualTo(most).Within(0.01f), name);
                Assert.That(Loudest(name, db), Is.InRange(kill - under, kill + 4.0), name + ": beside a kill's own sound (" + kill.ToString("0.0", CultureInfo.InvariantCulture) + " dB)");
            }
            double tap = Loudest("ui_click", -4.0);
            Assert.That(tap, Is.EqualTo(Loudest("ui_select", -6.0)).Within(6.0), "a tap and a pick");
            Assert.That(tap, Is.EqualTo(Loudest("ui_back", -4.0)).Within(6.0), "a tap and a way back");
            Assert.That(Resources.Load<AudioClip>(Audio.DIR + "ui_click").length, Is.EqualTo(0.07f).Within(0.005f));
        }

        // the loudest 50 ms, dB, played at `db`
        static double Loudest(string name, double db)
        {
            AudioClip clip = Resources.Load<AudioClip>(Audio.DIR + name);
            Assert.That(clip, Is.Not.Null, name);
            clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            Assert.That(clip.GetData(data, 0), Is.True, name);
            int n = 44100 / 20;
            double sum = 0.0, best = 0.0;
            for (int i = 0; i < data.Length; i++)
            {
                sum += data[i] * (double)data[i];
                if (i >= n)
                    sum -= data[i - n] * (double)data[i - n];
                best = Math.Max(best, sum);
            }
            return 10.0 * Math.Log10(best / n) + db;
        }
    }
}
