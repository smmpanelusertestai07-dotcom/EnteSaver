using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// What the page GUNS and the gun pick say of a gun in words, held against its numbers (GunFacts): a word that claims
    /// something is true of the table as it is now, whoever changes it. The page's places on narrow and wide screens, the way the
    /// gun turns, and the five bars' drawing are here too.
    /// </summary>
    public class GunWordsTests
    {
        static List<string> Guns => Weapons.GunIds();

        [TestCaseSource(nameof(Guns))]
        public void EveryGunHasItsWords(string id)
        {
            string brief = GunWords.Short(id), advice = GunWords.Advice(id);
            Assert.That(brief, Is.Not.Empty);
            Assert.That(brief.Split(' ').Length, Is.LessThanOrEqualTo(5), "five words at most: " + brief);
            Assert.That(advice, Is.Not.Empty);
            Assert.That(advice.Length, Is.LessThanOrEqualTo(60), "one line: " + advice);
            foreach (string s in new[] { brief, advice })
            {
                Assert.That(s, Is.EqualTo(s.ToUpperInvariant()), "capitals");
                Assert.That(s.Any(char.IsDigit), Is.False, "numbers are the table's, never typed: " + s);
                foreach (WeaponDef d in Guns.Select(g => Weapons.DEFS[g]))
                    Assert.That(s, Does.Not.Contain(d.Name), "names are the table's");
            }
            Assert.That(Guns.Count(g => GunWords.Short(g) == brief), Is.EqualTo(1), "no two guns say the same");
        }

        [TestCaseSource(nameof(Guns))]
        public void WhatTheySayIsTrue(string id)
        {
            string said = GunWords.Short(id) + " | " + GunWords.Advice(id);
            GunFacts f = GunFacts.For(id);
            GunFacts[] all = Guns.Select(GunFacts.For).ToArray();
            void Holds(string word, bool so)
            {
                if (said.Contains(word))
                    Assert.That(so, Is.True, id + " says " + word);
            }
            Holds("UP CLOSE", f.WeakAt(1));
            Holds("VERY CLOSE", f.WeakAt(1));
            Holds("CORNER", f.WeakAt(1));
            Holds("NEAR THE ENEMY", f.WeakAt(1));
            Holds("IT IS WEAK", f.WeakAt(1));
            Holds("FAR", f.WeakAt(1) == said.Contains("WEAK"));
            Holds("EVERY DISTANCE", !f.WeakAt(1) && !f.WeakAt(2));
            Holds("STEADY", f.Steady >= 0.75 * GunFacts.STEADY_SHOTS);
            Holds("LITTLE KICK", f.Steady >= 0.75 * GunFacts.STEADY_SHOTS);
            Holds("STAYS WHERE YOU AIM", f.Steady >= 0.75 * GunFacts.STEADY_SHOTS);
            Holds("HOLD STILL", f.Steady >= 0.75 * GunFacts.STEADY_SHOTS);
            Holds("LIGHT", all.Where(g => g != f && g.Def.Class == f.Def.Class).All(g => g.Def.Move < f.Def.Move));
            Holds("CLIMBS", f.Def.Auto && f.Steady < GunFacts.For("ar").Steady);
            Holds("BURST", f.Def.Auto);
            Holds("TRIGGER DOWN", f.Def.Auto);
            Holds("TAP", !f.Def.Auto);
            Holds("HARD HITS", f.Hits[0] < GunFacts.For("ar").Hits[0]);
            Holds("FEWER HITS", f.Hits[0] < GunFacts.For("ar").Hits[0]);
            Holds("BIG HIT", all.Where(g => g.Def.Class == f.Def.Class).All(g => g.Damage[0] <= f.Damage[0]));
            Holds("FIRE FAST", all.Where(g => g.Def.Auto).All(g => g.Def.Interval >= f.Def.Interval));
            Holds("TWO", f.Hits[0] == 2 && f.Def.Mag >= 2);
            Holds("HEAD SHOT ENDS", f.HeadHits == 1);
            Holds("SCOPE", f.Def.Class == "SNIPER");
            Holds("QUICK SCOPE", f.Seconds[0] < GunFacts.For("sniper").Seconds[0]);
            Holds("SLOW RELOAD", all.All(g => g.Def.Reload <= f.Def.Reload));
            Holds("RELOAD BEHIND COVER", all.All(g => g.Def.Reload <= f.Def.Reload));
            Holds("QUICK SHOTS", f.Def.Interval < GunFacts.For("pistol").Def.Interval);
            Holds("WAIT BETWEEN SHOTS", !f.Def.Auto && f.Steady < 0.5 * GunFacts.STEADY_SHOTS);
            Holds("EVERYONE CARRIES IT", id == Weapons.SIDEARM);
            Holds("DOORS", f.Scatters);
        }

        [Test]
        public void EveryGunStandsInOneClass()
        {
            var seen = new List<string>();
            for (int k = 0; k < GunWords.CLASSES.Count; k++)
            {
                List<string> guns = GunWords.GunsOf(k);
                Assert.That(guns.Count, Is.InRange(1, 4), GunWords.CLASSES[k].word);
                foreach (string id in guns)
                {
                    Assert.That(Weapons.DEFS[id].Class, Is.EqualTo(GunWords.CLASSES[k].of));
                    Assert.That(GunWords.ClassOf(id), Is.EqualTo(k));
                }
                seen.AddRange(guns);
            }
            Assert.That(seen, Is.EquivalentTo(Guns), "none is missing");
        }

        // ------------------------------------------------------------------ the places

        // (inside the cutouts: 1280 is the narrowest canvas, 1600 most phones', 1767 a very long one's)
        [TestCase(1280f, 720f)]
        [TestCase(1360f, 720f)]
        [TestCase(1520f, 720f)]
        [TestCase(1600f, 720f)]
        [TestCase(1607f, 720f)]
        [TestCase(1767f, 720f)]
        [TestCase(1280f, 960f)]
        public void NothingLiesOnAnything(float w, float h)
        {
            GunsLayout at = GunsLayout.For(w, h);
            var page = new Rect(0f, 0f, w, h);
            var places = new List<(string name, Rect r)>
            {
                ("name", at.Name), ("advice", at.Advice), ("window", at.Window), ("bars", at.Bars), ("facts", at.Facts), ("mine", at.Mine), ("try", at.Try),
            };
            for (int k = 0; k < GunWords.CLASSES.Count; k++)
                places.Add(("tab " + k, GunsLayout.Tab(k)));
            for (int k = 0; k < 4; k++)
                places.Add(("card " + k, GunsLayout.Card(k)));
            for (int i = 0; i < places.Count; i++)
            {
                (string name, Rect r) = places[i];
                Assert.That(r.width > 0f && r.height > 0f, name + " has a size: " + r);
                Assert.That(r.xMin >= page.xMin && r.yMin >= page.yMin && r.xMax <= page.xMax && r.yMax <= page.yMax, name + " is on the page: " + r);
                for (int k = i + 1; k < places.Count; k++)
                    Assert.That(r.Overlaps(places[k].r), Is.False, name + " lies on " + places[k].name + ": " + r + " " + places[k].r);
            }
            Assert.That(at.Window.width, Is.GreaterThanOrEqualTo(440f), "the gun is the biggest thing");
            Assert.That(at.Window.height, Is.GreaterThanOrEqualTo(230f));
            Assert.That(at.Facts.height, Is.GreaterThanOrEqualTo(GunFactsDraw.TABLE_H + GunFactsDraw.LINE_LEAST), "the table and the line fit");
            Assert.That(at.Bars.width / at.Columns, Is.GreaterThanOrEqualTo(320f), "a bar's words, line and number have room");
            Assert.That(at.Try.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN));
            Assert.That(at.Mine.width, Is.InRange(GunsLayout.MINE_LEAST, GunsLayout.MINE_W), "its words have room");
            Assert.That(at.Try.width, Is.GreaterThanOrEqualTo(GunsLayout.TRY_LEAST));
            Assert.That((at.Mine.xMin, at.Try.xMax), Is.EqualTo((at.Facts.xMin, at.Facts.xMax)), "the two buttons stand under the facts, edge on edge");
        }

        // ------------------------------------------------------------------ the turn

        [Test]
        public void ItTurnsTwentyDegreesASecondOnTheWhole()
        {
            var turn = new GunTurn();
            turn.Start();
            double all = 0.0, was = turn.Yaw;
            double slow = double.MaxValue, fast = 0.0;
            for (int k = 0; k < 60 * 18; k++)
            {
                turn.Step(1.0 / 60.0);
                double d = turn.Yaw - was;
                d += d < -180.0 ? 360.0 : 0.0;
                was = turn.Yaw;
                all += d;
                slow = Math.Min(slow, d * 60.0);
                fast = Math.Max(fast, d * 60.0);
            }
            Assert.That(all, Is.EqualTo(360.0).Within(3.0), "one turn in 18 s");
            Assert.That(slow, Is.GreaterThan(8.0), "it never stands still");
            Assert.That(fast, Is.LessThan(40.0), "nor spins");
            Assert.That(GunTurn.SpeedAt(0.0), Is.LessThan(GunTurn.SpeedAt(90.0)), "slower past its side, where there is most to see");
        }

        [Test]
        public void AFingerTurnsItAndItRestsAfterwards()
        {
            var turn = new GunTurn();
            turn.Start();
            double was = turn.Yaw;
            turn.Drag(10.0, 0.0);
            Assert.That(turn.Yaw, Is.EqualTo(was), "no finger, no drag");
            turn.Press();
            turn.Step(1.0);
            Assert.That(turn.Yaw, Is.EqualTo(was), "held: it does not turn by itself");
            turn.Drag(40.0, 500.0);
            Assert.That(turn.Yaw, Is.EqualTo((was + 40.0) % 360.0).Within(1e-9), "1 : 1");
            Assert.That(turn.Tip, Is.EqualTo(GunTurn.TIP_MOST), "tipped no further than one can still read it");
            turn.Release();
            was = turn.Yaw;
            for (int k = 0; k < 29; k++)
                turn.Step(0.1);
            Assert.That(turn.Yaw, Is.EqualTo(was), "it rests");
            for (int k = 0; k < 20; k++)
                turn.Step(0.1);
            Assert.That(turn.Yaw, Is.Not.EqualTo(was), "and turns again after " + GunTurn.REST_S + " s");
            Assert.That(turn.Tip, Is.LessThan(GunTurn.TIP_MOST), "upright again, slowly");
        }

        [Test]
        public void ATapLooksCloserAtTheTappedPlaceAndAnotherStepsBack()
        {
            var turn = new GunTurn();
            turn.Start();
            Assert.That(turn.Zoom, Is.EqualTo(1.0));
            turn.Tap(new Vector2(0.3f, -0.1f));
            for (int k = 0; k < 16; k++)
                turn.Step(1.0 / 60.0);
            Assert.That(turn.Zoom, Is.EqualTo(GunTurn.CLOSER).Within(1e-9), "there in a quarter of a second");
            // the tapped place of the picture is still under the finger: look + place / zoom = place
            Assert.That(turn.Look.x + 0.3f / (float)turn.Zoom, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(turn.Look.y - 0.1f / (float)turn.Zoom, Is.EqualTo(-0.1f).Within(1e-5f));
            turn.Tap(Vector2.zero);
            for (int k = 0; k < 16; k++)
                turn.Step(1.0 / 60.0);
            Assert.That(turn.Zoom, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(turn.Look, Is.EqualTo(Vector2.zero));
        }

        // ------------------------------------------------------------------ the bars

        static List<string> Texts(RecordingCanvas ci) => ci.Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"]).ToList();

        [TestCaseSource(nameof(Guns))]
        public void TheBarsSayTheQuestionsAndTheRealNumbers(string id)
        {
            GunFacts f = GunFacts.For(id);
            foreach (int columns in new[] { 1, 2 })
            {
                var ci = new RecordingCanvas();
                var r = new Rect(10f, 20f, 700f, GunBars.Height(columns, 34f));
                GunBars.Draw(ci, r, f, columns, 34f, 18);
                List<string> texts = Texts(ci);
                for (int k = 0; k < GunFacts.BARS.Count; k++)
                {
                    Assert.That(texts[k * 2], Is.EqualTo(GunFacts.BARS[k]));
                    Assert.That(texts[k * 2 + 1], Is.EqualTo(f.Value(k)));
                    Rect row = GunBars.Row(r, k, columns, 34f);
                    Assert.That(row.yMax, Is.LessThanOrEqualTo(r.yMax + 0.01f));
                    Assert.That(row.xMax, Is.LessThanOrEqualTo(r.xMax + 0.01f));
                }
                List<Rect> rects = ci.Calls.Where(c => c.Op == "draw_rect").Select(c => (Rect)c["rect"]).ToList();
                Assert.That(rects.Count, Is.EqualTo(2 * GunFacts.BARS.Count), "a groove and a bar each");
                for (int k = 0; k < GunFacts.BARS.Count; k++)
                    Assert.That(rects[k * 2 + 1].width / rects[k * 2].width, Is.EqualTo(f.Fill(k)).Within(1e-4f), GunFacts.BARS[k]);
            }
        }

        [TestCaseSource(nameof(Guns))]
        public void TheFactsPanelSaysWhatTheFightDoes(string id)
        {
            GunFacts f = GunFacts.For(id);
            var ci = new RecordingCanvas();
            GunFactsDraw.Draw(ci, new Rect(0f, 0f, 433f, 540f), f);
            List<string> texts = Texts(ci);
            Assert.That(texts, Does.Contain(GunFactsDraw.TITLE));
            Assert.That(texts.Contains(GunFactsDraw.PELLETS), Is.EqualTo(f.Def.Pellets > 1), "only a gun with pellets says so");
            Assert.That(texts, Is.SupersetOf(new[] { "10 M", "25 M", "40 M", "DAMAGE", "HITS", "SECONDS", "HEAD AT 10 M", f.LastFact, f.LastFactValue }));
            int hits = texts.IndexOf("HITS");
            Assert.That(texts.Skip(hits + 1).Take(3), Is.EqualTo(f.Hits.Select(h => UiKit.IntText(h))));
            foreach (CanvasCall c in ci.Calls.Where(c => c.Op == "draw_string"))
                Assert.That((int)c["font_size"], Is.GreaterThanOrEqualTo(15), "nothing too small to read: " + c["text"]);
        }
    }
}
