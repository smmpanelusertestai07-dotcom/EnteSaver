// search lane, tests only: Assets/WolfArena/Tests/UI.Hud/WarmUpLineHudTests.cs (EditMode, WolfArena.UI.Hud.Tests).
// UI/Screens/Search/WarmUpLine.cs beside the HUD it stands on: the score strip it keeps clear of is the HUD's own, and nothing the HUD
// draws in a match against the bot comes into its place under the strip: the strip with its drops and clock, the zone's warning, the
// kill feed, a hit's numbers, the round's banner, the two plates of a break, the gun page, the scoreboard. On 16:9, 20:9, 21:9 and a
// tablet, with the camera cutout on either side. The HUD draws on a RecordingCanvas (HudInfoTests).
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class WarmUpLineHudTests
    {
        static readonly Vector2[] CANVASES = { new Vector2(1280f, 720f), new Vector2(1600f, 720f), new Vector2(1680f, 720f), new Vector2(1280f, 960f) };

        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.55f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.95f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        sealed class ArenaThatWarns : FakeArena, IArenaView
        {
            public string Warning = "";
            string IArenaView.ZoneWarning => Warning;
        }

        HUD hud;
        FakeControls player;
        ArenaThatWarns arena;
        System.Func<long> framesBefore;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            framesBefore = HUD.PhysicsFrames;
            HUD.PhysicsFrames = () => 100;
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = CANVASES[0];
            hud.Game = new GameState(new NoFiles(), null, null, null);
            hud.ReloadLayout();
            player = new FakeControls();
            arena = new ArenaThatWarns { RoundsToWinNow = GameState.ROUNDS_TO_WIN };
            hud.Bind(player, arena);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            HUD.PhysicsFrames = framesBefore;
            HudLayout.Inset = GVec2.ZERO;
        }

        static Rect Line(Vector2 vs) => WarmUpLine.PlaceFor(vs, HudLayout.Current(null));

        /// Where a recorded call draws (an empty rect: a call that draws nothing by itself).
        static Rect Bounds(CanvasCall c, HalfEm m)
        {
            if (c.Has("rect"))
                return (Rect)c["rect"];
            if (c.Op == "draw_string" || c.Op == "draw_string_outline")
            {
                var at = (Vector2)c["pos"];                          // (the baseline's left end)
                int fs = (int)c["font_size"];
                float w = m.StringWidth((string)c["font"], (string)c["text"], fs);
                return Rect.MinMaxRect(at.x, at.y - m.Ascent("", fs), at.x + w, at.y + m.Descent("", fs));
            }
            if (c.Has("radius"))
            {
                Vector2 o = (Vector2)c[c.Has("center") ? "center" : "position"];
                float r = (float)c["radius"];
                return new Rect(o.x - r, o.y - r, r * 2f, r * 2f);
            }
            Vector2[] ps = c.Has("points") ? (Vector2[])c["points"] : c.Has("from") ? new[] { (Vector2)c["from"], (Vector2)c["to"] } : null;
            if (ps == null || ps.Length == 0)
                return default;
            Vector2 lo = ps[0], hi = ps[0];
            foreach (Vector2 p in ps)
            {
                lo = Vector2.Min(lo, p);
                hi = Vector2.Max(hi, p);
            }
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        /// What the HUD draws now in `line` (a shade or a vignette over the whole screen is under everything: not counted).
        List<string> In(Rect line, Vector2 vs)
        {
            var m = new HalfEm();
            var canvas = new RecordingCanvas(m) { Size = vs };
            hud.DrawOn(canvas);
            var found = new List<string>();
            foreach (CanvasCall c in canvas.Calls)
            {
                if (c.Op.StartsWith("draw_set_transform", System.StringComparison.Ordinal))
                    continue;
                Rect r = Bounds(c, m);
                if (r.width >= vs.x * 0.9f && r.height >= vs.y * 0.9f)
                    continue;
                if (r.width > 0f && r.height > 0f && r.Overlaps(line))
                    found.Add(c.ToString());
            }
            return found;
        }

        [Test]
        public void TheStripItKeepsClearOfIsTheHuds()
        {
            foreach (Vector2 vs in CANVASES)
            {
                Rect hudStrip = HUD.ScoreStrip(vs, HudLayout.Unit(new GVec2(vs.x, vs.y))), line = WarmUpLine.Strip(vs);
                Assert.That(line.x, Is.EqualTo(hudStrip.x).Within(0.01f), vs.ToString());
                Assert.That(line.y, Is.EqualTo(hudStrip.y).Within(0.01f), vs.ToString());
                Assert.That(line.width, Is.EqualTo(hudStrip.width).Within(0.01f), vs.ToString());
                Assert.That(line.height, Is.EqualTo(hudStrip.height).Within(0.01f), vs.ToString());
            }
        }

        [Test]
        public void NothingOfAFightComesIntoItsPlace()
        {
            foreach (Vector2 vs in CANVASES)
                foreach (float cutout in new[] { 0f, 58f })
                {
                    HudLayout.Inset = new GVec2(cutout, 0f);
                    hud.Size = vs;
                    hud.ReloadLayout();
                    Rect line = Line(vs);
                    string at = vs + " cutout " + cutout + ": ";
                    arena.PhaseNow = 1;
                    arena.StageLeftNow = 42f;
                    arena.ScorePlayerNow = 2;
                    arena.ScoreBotNow = 1;
                    arena.Warning = "";
                    Assert.That(In(line, vs), Is.Empty, at + "a fight");
                    arena.Warning = "FLOOD IN 7s";
                    Assert.That(In(line, vs), Is.Empty, at + "the zone's warning");
                    var bot = new FakeFighter();
                    player.Hit(bot, 60f, true, new Vector3(0f, 1.6f, 5f), true);
                    hud.AddKillFeed("NEO WOLF 7", "BOT VIPER", "M4A1", "", true, true);
                    hud.KillBanner("BOT VIPER", true);
                    hud.Process(0.1f);
                    hud.Process((float)HUD.PLATE_IN_S);                 // (the warning's plate has slid to its place by now)
                    Assert.That(In(line, vs), Is.Empty, at + "a kill");
                    hud.Process(6f);
                }
        }

        [Test]
        public void NothingBetweenTwoRoundsComesIntoItsPlace()
        {
            foreach (Vector2 vs in CANVASES)
            {
                hud.Size = vs;
                hud.ReloadLayout();
                Rect line = Line(vs);
                arena.PhaseNow = 2;
                hud.ShowBreak("VICTORY", 2, 1, 1, 4, "CARGO CAGE");
                for (int i = 0; i < 60; i++)
                {
                    hud.Process(0.1f);
                    Assert.That(In(line, vs), Is.Empty, vs + ": the break after " + GV.Str((i + 1) * 0.1));
                }
                arena.PhaseNow = 0;
                arena.PrepLeftNow = 12f;
                hud.ShowRoundBanner(4, "CARGO CAGE");
                for (int i = 0; i < 40; i++)
                {
                    hud.Process(0.1f);
                    Assert.That(In(line, vs), Is.Empty, vs + ": the round's banner after " + GV.Str((i + 1) * 0.1));
                }
            }
        }

        [Test]
        public void TheGunPageAndTheScoreboardStandUnderIt()
        {
            foreach (Vector2 vs in CANVASES)
            {
                hud.Size = vs;
                hud.ReloadLayout();
                Rect line = Line(vs);
                arena.PhaseNow = 0;
                hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 15f, _ => { });
                Assert.That(hud.Panels.PickOpen, Is.True);
                Assert.That(hud.Panels.PickRect().Overlaps(line), Is.False, vs + ": the gun page " + hud.Panels.PickRect());
                hud.CloseWeaponPick();
                Assert.That(hud.Panels.BoardRect().Overlaps(line), Is.False, vs + ": the scoreboard " + hud.Panels.BoardRect());
            }
        }
    }
}
