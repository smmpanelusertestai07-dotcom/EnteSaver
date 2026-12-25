// EditMode tests of the hints at the buttons (HUD.Tips.cs) in a player's first matches: they wait behind the gun page, the chat
// and the score board and while the player is out, a menu does not end them, each goes once its button was used, all of them with
// the round's end; and on every shape of a phone's screen each stands beside its own button and covers nothing else.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudTipsTests
    {
        static readonly Vector2 Wide = new Vector2(1280f, 720f);
        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);
        static readonly string[] First = { "joystick", "fire_r", "wall", "medkit" }, Later = { "jump", "scope", "medkit" };

        UiFonts fonts;
        HudFight fight;
        FightSide side;

        HUD Hud => side.Hud;

        [OneTimeSetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [OneTimeTearDown]
        public void FreeFonts() => fonts.Dispose();

        [TearDown]
        public void EndTheMatch()
        {
            fight?.Dispose();
            fight = null;
        }

        void Begin(bool squad = false, int round = 1)
        {
            fight = new HudFight(fonts, squad, 1);
            side = fight.Sides[0];
            side.Arena.PhaseNow = 0;
            side.Arena.RoundNow = round;
            Hud.Size = Wide;
            Hud.TipsTime = HudTips.SECONDS;
            Wait(0.1);
        }

        void Wait(double seconds)
        {
            for (; seconds > 1e-6; seconds -= 0.05)
            {
                Hud.PollTouches(Space);
                Hud.Process((float)Math.Min(seconds, 0.05));
                Hud.Size = Wide;                          // (its frame takes the screen's)
            }
        }

        /// The HUD's whole picture now, measured with the game's own letters.
        RecordingCanvas Picture()
        {
            var ci = new RecordingCanvas(HudRedrawTests.Canvases(Hud).Find(c => c.name == "Hud Over").Metrics) { Size = Hud.Size };
            Hud.DrawOn(ci);
            return ci;
        }

        /// The words of the hints on the glass now.
        List<string> Shown()
        {
            RecordingCanvas ci = Picture();
            var words = HUD.TIPS.SelectMany(t => new[] { t.Line, t.Line2 }).Where(t => t != "").ToList();
            return ci.Calls.Where(c => c.Op == "draw_string" && ((Color)c["modulate"]).a > 0.2f).Select(c => (string)c["text"]).Where(words.Contains).ToList();
        }

        Vector2 CenterOf(string id)
        {
            GVec2 c = HudLayout.Center((GDict)Hud.Layout[id], new GVec2(Hud.Size.x, Hud.Size.y));
            return new Vector2(c.x, c.y);
        }

        // ------------------------------------------------------------------ when they are there

        [Test]
        public void TheyWaitWhileTheGunPageIsOpen()
        {
            Begin();
            side.Player.Picking = true;
            Hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 14f, _ => { });
            Wait(0.1);
            float left = Hud.TipsTime;
            Assert.That(Shown(), Is.Empty, "under the page nobody reads them");
            Wait(13.0);
            Assert.That(Hud.PickOpen, Is.True);
            Assert.That(Hud.TipsTime, Is.EqualTo(left), "and none of their time runs");
            Hud.CloseWeaponPick();
            Wait(0.3);
            Assert.That(Hud.PickOpen, Is.False);
            Assert.That(Shown(), Is.EquivalentTo(new[] { "MOVE", "HOLD TO FIRE", "DRAG TO AIM", "TAP: SHIELD WALL" }));
            Wait(HudTips.SECONDS - 2.0);
            Assert.That(Shown(), Is.Not.Empty, "for twelve seconds of play");
            Wait(2.0);
            Assert.That(Shown(), Is.Empty);
        }

        [Test]
        public void AMenuAChatAndTheScoresOnlyHideThem()
        {
            Begin();
            float left = Hud.TipsTime;
            Hud.ReleaseAll();                             // (what the pause menu, the chat and the map page ask of the HUD first)
            Assert.That(Hud.TipsTime, Is.EqualTo(left));
            Hud.SetProcessInput(false);
            Wait(3.0);
            Assert.That(Shown(), Is.Empty, "the chat is open");
            Hud.SetProcessInput(true);
            Hud.Panels.OpenBoard();
            Wait(3.0);
            Assert.That(Shown(), Is.Empty, "the score board is open");
            Hud.Panels.CloseBoard();
            side.Player.AliveNow = false;
            Wait(3.0);
            Assert.That(Shown(), Is.Empty, "out of the round");
            Assert.That(Hud.TipsTime, Is.EqualTo(left).Within(0.001f));
            side.Player.AliveNow = true;
            Wait(0.1);
            Assert.That(Shown(), Has.Count.EqualTo(4), "and there again");
        }

        [Test]
        public void TheRoundsEndEndsThem()
        {
            Begin();
            Hud.MatchOver = true;
            Assert.That(Hud.TipsTime, Is.Zero);
            Hud.MatchOver = false;
            Wait(0.1);
            Assert.That(Shown(), Is.Empty);
        }

        [Test]
        public void EachGoesOnceItsButtonWasUsed()
        {
            Begin();
            Vector2 stick = CenterOf("joystick");
            side.Fingers.Down(1, Space.ToScreen(stick));
            Wait(0.05);
            side.Fingers.Move(1, Space.ToScreen(stick + new Vector2(0f, -60f)));
            Wait(0.3);
            Assert.That(Shown(), Does.Contain("MOVE"), "a short push may be by chance");
            Wait(0.6);
            Assert.That(Shown(), Is.EquivalentTo(new[] { "HOLD TO FIRE", "DRAG TO AIM", "TAP: SHIELD WALL" }), "half a second of walking");
            side.Fingers.Up(1);
            side.Fingers.Down(2, Space.ToScreen(CenterOf("wall")));
            Wait(0.05);
            side.Fingers.Up(2);
            Wait(0.4);
            Assert.That(Shown(), Is.EquivalentTo(new[] { "HOLD TO FIRE", "DRAG TO AIM" }), "one tap is all there is to the wall");
            side.Fingers.Down(3, Space.ToScreen(CenterOf("fire_r")));
            Wait(1.0);
            Assert.That(Shown(), Is.Empty);
        }

        [Test]
        public void TheSecondRoundNamesTwoMoreButKeepsQuietAboutWhatHeKnows()
        {
            Begin();
            side.Fingers.Down(1, Space.ToScreen(CenterOf("jump")));
            Wait(0.1);
            side.Fingers.Up(1);
            Wait(0.5);
            Assert.That(Shown(), Has.Count.EqualTo(4), "the first round's own");
            Hud.MatchOver = true;
            Hud.MatchOver = false;
            side.Arena.RoundNow = 2;
            Hud.TipsTime = HudTips.SECONDS;
            Wait(0.1);
            Assert.That(Shown(), Is.EqualTo(new[] { "TAP: SCOPE" }), "he has jumped already");
            side.Player.CurrentNow = HudKit.FISTS;
            Wait(0.1);
            Assert.That(Shown(), Is.Empty, "with the fists out there is no SCOPE");
        }

        /// The med kit's comes when it would help, in any round of such a match and after the others' twelve seconds too.
        [Test]
        public void TheMedkitsHintComesWhenHeIsHurtAndGoesWithItsUse([Values(1, 2, 5)] int round)
        {
            Begin(false, Math.Min(round, 2));
            side.Arena.RoundNow = round;
            Wait(HudTips.SECONDS + 1.0);
            Assert.That(Shown(), Is.Empty);
            float full = side.Player.HpNow;
            side.Player.HpNow = full * 0.6f;
            Wait(0.6);
            Assert.That(Shown(), Is.Empty, "not for a scratch");
            side.Player.HpNow = full * 0.4f;
            Wait(0.6);
            Assert.That(Shown(), Is.EqualTo(new[] { "TAP: MEDKIT" }));
            side.Player.MedkitsNow = 0;
            Wait(0.1);
            Assert.That(Shown(), Is.Empty, "no kit left");
            side.Player.MedkitsNow = 2;
            Wait(0.6);
            Assert.That(Shown(), Is.EqualTo(new[] { "TAP: MEDKIT" }));
            side.Player.HpNow = full;
            Wait(0.1);
            Assert.That(Shown(), Is.Empty, "whole again");
            side.Player.HpNow = full * 0.4f;
            Wait(0.6);
            side.Fingers.Down(1, Space.ToScreen(CenterOf("medkit")));
            Wait(0.1);
            side.Fingers.Up(1);
            side.Player.HealingNow = false;
            Wait(0.5);
            Assert.That(Shown(), Is.Empty, "he knows it now");
            side.Player.HpNow = full * 0.2f;
            Wait(3.0);
            Assert.That(Shown(), Is.Empty);
        }

        [Test]
        public void TheMedkitsHintIsReadForTwelveSecondsAtMost_AndNotAtAllInALaterMatch()
        {
            Begin();
            side.Player.HpNow *= 0.3f;
            Wait(HudTips.SECONDS - 1.5);
            Assert.That(Shown(), Does.Contain("TAP: MEDKIT"));
            Wait(2.0);
            Assert.That(Shown(), Is.Empty);
            fight.Dispose();

            fight = new HudFight(fonts, false, 1);
            side = fight.Sides[0];
            side.Arena.PhaseNow = 1;
            Hud.Size = Wide;
            side.Player.HpNow *= 0.3f;
            Wait(2.0);
            Assert.That(Shown(), Is.Empty, "a match without hints (HudTips.Due) has none for the med kit");
        }

        [Test]
        public void AProfilesFirstTwoMatchesShowThemInTheirFirstTwoRounds()
        {
            Assert.That(HudTips.SECONDS, Is.EqualTo(12f));
            foreach ((long round, long matches, bool due) in new[] { (1L, 0L, true), (2L, 0L, true), (3L, 0L, false), (1L, 1L, true), (2L, 1L, true), (1L, 2L, false), (0L, 0L, false) })
                Assert.That(HudTips.Due(round, matches), Is.EqualTo(due), "round " + round + ", matches " + matches);
        }

        // ------------------------------------------------------------------ where they stand

        static bool Meet(Rect a, Vector2 c, double r) =>
            Vector2.Distance(c, new Vector2(Mathf.Clamp(c.x, a.x, a.xMax), Mathf.Clamp(c.y, a.y, a.yMax))) < r;

        [Test]
        public void EachStandsBesideItsButtonAndCoversNothingElse([Values(false, true)] bool squad, [Values(1, 2)] int round, [Values(false, true)] bool online)
        {
            Begin(squad, round);
            side.Player.HpNow *= 0.4f;                         // (he is hurt: the med kit's hint too)
            if (!online)
                Hud.NetLink = null;
            var wrong = new List<string>();
            foreach (Vector2 shape in new[] { new Vector2(2142f, 960f), new Vector2(1600f, 720f), new Vector2(1280f, 720f), new Vector2(1680f, 720f), new Vector2(1707f, 960f) })
            {
                Hud.Size = shape;
                Shown();                                       // (a picture on this shape)
                var vs = new GVec2(shape.x, shape.y);
                double u = HudLayout.Unit(vs);
                foreach (string id in round == 1 ? First : Later)
                {
                    Rect r = Hud.TipPlate(id);
                    string where = shape.x + " x " + shape.y + ", " + id + " " + r + ": ";
                    if (r.width <= 0f)
                    {
                        wrong.Add(where + "no hint");
                        continue;
                    }
                    if (r.x < 0f || r.y < 0f || r.xMax > shape.x || r.yMax > shape.y)
                        wrong.Add(where + "leaves the screen");
                    GVec2 own = HudLayout.Center((GDict)Hud.Layout[id], vs);
                    if (!Meet(r, new Vector2(own.x, own.y), HudLayout.Radius((GDict)Hud.Layout[id], vs) + 0.05 * u))
                        wrong.Add(where + "far from its button");
                    foreach (string other in HudLayout.ORDER)
                    {
                        var w = (GDict)Hud.Layout[other];
                        GVec2 c = HudLayout.Center(w, vs);
                        string kind = HudLayout.Kind(other);
                        if ((kind == "button" && HUD.ButtonEnabled(other, side.Game) || kind == "joy") && Meet(r, new Vector2(c.x, c.y), HudLayout.Radius(w, vs)))
                            wrong.Add(where + "covers " + other);
                    }
                    var panel = (GDict)Hud.Layout["weapons"];
                    var boxes = new List<GRect2> { HudLayout.WeaponMain(panel, vs), HudLayout.MinimapRect((GDict)Hud.Layout["minimap"], vs) };
                    boxes.AddRange(HudLayout.WeaponSlots(panel, vs));
                    foreach (GRect2 b in boxes)
                        if (r.Overlaps(new Rect(b.position.x, b.position.y, b.size.x, b.size.y)))
                            wrong.Add(where + "covers a panel at " + b);
                    foreach (HudNet.NetButton b in Hud.Net.ButtonCenters())
                        if (Meet(r, b.C, Hud.Net.Radius(b.Id)))
                            wrong.Add(where + "covers " + b.Id);
                    foreach (string other in round == 1 ? First : Later)
                        if (other != id && r.Overlaps(Hud.TipPlate(other)))
                            wrong.Add(where + "covers the hint of " + other);
                    if (r.Overlaps(Hud.ScoreRect()) || Meet(r, shape * 0.5f, 0.1 * u))
                        wrong.Add(where + "covers the score or the crosshair");
                }
            }
            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }

        /// Letters of 28 pixels on a screen 960 high: read at arm's length.
        [Test]
        public void TheLettersAreLargeEnough()
        {
            Begin();
            Hud.Size = new Vector2(2142f, 960f);
            RecordingCanvas ci = Picture();
            CanvasCall move = ci.Calls.Find(c => c.Op == "draw_string" && (string)c["text"] == "MOVE");
            Assert.That((int)move["font_size"], Is.GreaterThanOrEqualTo(28));
            Assert.That((Color)move["modulate"], Is.EqualTo(UiKit.TEXT));
        }

        /// A player's own layout: the plate finds another place; where every place is taken there is none, and never one on a button.
        [Test]
        public void AMovedButtonTakesItsHintAlong()
        {
            Begin();
            Shown();
            Rect before = Hud.TipPlate("wall");
            side.Game.HudLayout = new GDict
            {
                ["_v"] = HudLayout.VERSION,
                ["wall"] = new GDict { ["x"] = 0.45, ["y"] = 0.8, ["s"] = 0.106, ["o"] = 0.85, ["a"] = "l" },
            };
            Hud.ReloadLayout();
            Wait(0.1);
            Shown();
            Rect after = Hud.TipPlate("wall");
            Assert.That(after.center.x, Is.LessThan(before.center.x - 100f));
            GVec2 at = HudLayout.Center((GDict)Hud.Layout["wall"], new GVec2(Wide.x, Wide.y));
            Assert.That(Meet(after, new Vector2(at.x, at.y), HudLayout.Radius((GDict)Hud.Layout["wall"], new GVec2(Wide.x, Wide.y))), Is.False);
        }
    }
}
