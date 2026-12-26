// EditMode tests of the match's HUD on canvases that are painted only when their drawing changed (hud lane). The one danger of
// that is a change nobody notices: a number or a button that stands still. So sixty seconds of a fight (HudFight) are played on
// two HUDs at once, one drawn anew in every picture as it always was, one painted only where it says that something changed, and
// after every single picture what is on the glass of each canvas (its triangles, colours and texts, as handed to UI Toolkit) must
// be the same to the bit. What UI Toolkit does by itself is played as it was measured: a new element is painted, a hidden one is
// not and keeps what it was asked for.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudRedrawTests
    {
        UiFonts fonts;

        [OneTimeSetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [OneTimeTearDown]
        public void FreeFonts() => fonts.Dispose();

        /// Every canvas of the HUD that is on the glass, in the order they are drawn: a hidden element's are left out.
        internal static List<Canvas2D> Canvases(HUD hud)
        {
            var list = new List<Canvas2D>();
            Collect(hud.GetComponentInChildren<UIDocument>().rootVisualElement, list);
            return list;
        }

        static void Collect(VisualElement e, List<Canvas2D> into)
        {
            if (e.style.display == DisplayStyle.None)
                return;
            if (e is Canvas2D c)
                into.Add(c);
            foreach (VisualElement child in e.hierarchy.Children())
                Collect(child, into);
        }

        /// What UI Toolkit does with a canvas it paints: the size and the scale of the panel (no layout runs in these tests: the
        /// size by hand), then its drawing.
        static void Paint(Canvas2D c, HUD hud)
        {
            c.Size = c.parent.name == "Minimap" ? hud.Minimap.Size : hud.Size;
            c.PixelsPerPoint = c.scaledPixelsPerPoint;
            c.Rebuild();
        }

        /// Every canvas that is due, or new, is painted.
        internal static List<Canvas2D> PaintWhatIsDue(HUD hud)
        {
            List<Canvas2D> due = Canvases(hud).Where(c => c.RepaintDue || c.Paints == 0).ToList();
            foreach (Canvas2D c in due)
                Paint(c, hud);
            return due;
        }

        static bool SamePicture(Texture a, Texture b) =>
            ReferenceEquals(a, b) || (a != null && b != null && a.name == b.name && a.width == b.width && a.height == b.height);

        /// "" when both canvases show the same, else the first thing that differs.
        static string Difference(CanvasGeometry a, CanvasGeometry b)
        {
            if (a.Commands.Count != b.Commands.Count || a.VertexCount != b.VertexCount || a.IndexCount != b.IndexCount || a.Texts.Count != b.Texts.Count)
                return "commands " + b.Commands.Count + " for " + a.Commands.Count + ", points " + b.VertexCount + " for " + a.VertexCount +
                    ", texts " + b.Texts.Count + " for " + a.Texts.Count;
            for (int i = 0; i < a.Texts.Count; i++)
            {
                TextRun x = a.Texts[i], y = b.Texts[i];
                if (x.Text != y.Text || x.FontKind != y.FontKind || x.FontSize != y.FontSize || x.OutlineSize != y.OutlineSize || !x.Color.Equals(y.Color)
                    || !x.Position.Equals(y.Position) || !x.Width.Equals(y.Width) || x.Align != y.Align || !x.Transform.X.Equals(y.Transform.X)
                    || !x.Transform.Y.Equals(y.Transform.Y) || !x.Transform.Origin.Equals(y.Transform.Origin))
                    return "text \"" + y.Text + "\" for \"" + x.Text + "\"";
            }
            for (int i = 0; i < a.Commands.Count; i++)
            {
                CanvasCommand x = a.Commands[i], y = b.Commands[i];
                if (x.Kind != y.Kind || !SamePicture(x.Texture, y.Texture) || x.VertexStart != y.VertexStart || x.VertexCount != y.VertexCount
                    || x.IndexStart != y.IndexStart || x.IndexCount != y.IndexCount || x.Text != y.Text)
                    return "command " + i;
            }
            for (int i = 0; i < a.VertexCount; i++)
                if (!a.Positions[i].Equals(b.Positions[i]) || !a.Colors[i].Equals(b.Colors[i]) || !a.Uvs[i].Equals(b.Uvs[i]))
                    return "point " + i + " at " + b.Positions[i] + " for " + a.Positions[i];
            for (int i = 0; i < a.IndexCount; i++)
                if (a.Indices[i] != b.Indices[i])
                    return "corner " + i;
            return "";
        }

        [Test]
        public void EveryPictureOfAFightIsTheSameWhereOnlyWhatChangedIsPainted([Values(false, true)] bool squad)
        {
            var paints = new Dictionary<string, int>(StringComparer.Ordinal);
            int shown = 0;
            using (var fight = new HudFight(fonts, squad, 2))
            {
                fight.Play(() =>
                {
                    HUD old = fight.Sides[0].Hud, quiet = fight.Sides[1].Hud;
                    List<Canvas2D> always = Canvases(old), changed = Canvases(quiet);
                    string when = "at " + fight.T.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s: ";
                    Assert.That(changed.Count, Is.EqualTo(always.Count), when + "the same canvases");
                    for (int i = 0; i < always.Count; i++)
                    {
                        Canvas2D a = always[i], b = changed[i];
                        a.OnlyWhenChanged = false;
                        Paint(a, old);
                        if (b.RepaintDue || b.Paints == 0)
                        {
                            Paint(b, quiet);
                            paints.TryGetValue(b.name, out int n);
                            paints[b.name] = n + 1;
                        }
                        string diff = Difference(a.Geometry, b.Geometry);
                        if (diff != "")
                            Assert.Fail(when + "\"" + b.name + "\" stands still: " + diff);
                    }
                    if (always.Count > 0)
                        shown++;
                });
            }
            foreach (KeyValuePair<string, int> c in paints.OrderByDescending(c => c.Value))
                TestContext.Out.WriteLine((c.Key == "" ? "(small ones)" : c.Key) + ": painted in " + c.Value + " of " + shown + " pictures");
            Assert.That(shown, Is.GreaterThan(HudFight.PICTURES - 30));
        }

        /// The canvases the HUD's three drawings stand on, in their order: the HUD's own pieces, the team's, the net's.
        static List<Canvas2D> Pieces(HUD hud, string of)
            => Canvases(hud).Where(c => c.name.StartsWith(of, StringComparison.Ordinal)).ToList();

        /// "" when `pieces` one over the other show what `whole` draws, else the first call that differs.
        static string Whole(CanvasSum sum, HUD hud, Action<ICanvas2D> whole, List<Canvas2D> pieces)
        {
            sum.Begin(hud.Size, 1f, 0);
            whole(sum);
            ulong wanted = sum.Value;
            sum.Begin(hud.Size, 1f, 0);
            foreach (Canvas2D c in pieces)
                c.DrawTo(sum);
            if (sum.Value == wanted)
                return "";
            RecordingCanvas one = new RecordingCanvas(pieces[0].Metrics) { Size = hud.Size }, many = new RecordingCanvas(pieces[0].Metrics) { Size = hud.Size };
            whole(one);
            foreach (Canvas2D c in pieces)
                c.DrawTo(many);
            for (int i = 0; i < one.Calls.Count && i < many.Calls.Count; i++)
                if (one.Calls[i].ToString() != many.Calls[i].ToString())
                    return "call " + i + ": " + many.Calls[i] + " for " + one.Calls[i];
            return many.Calls.Count + " calls for " + one.Calls.Count;
        }

        [Test]
        public void ThePiecesOneOverTheOtherAreTheWholeDrawingAndNoneComesOrGoes([Values(false, true)] bool squad)
        {
            using (var fight = new HudFight(fonts, squad, 1))
            {
                HUD hud = fight.Sides[0].Hud;
                var sum = new CanvasSum(new FontMetrics(HudFonts.Of(fonts)));
                var first = new Dictionary<string, List<Canvas2D>>(StringComparer.Ordinal);
                void Check(string of, Action<ICanvas2D> whole)
                {
                    List<Canvas2D> pieces = Pieces(hud, of);
                    if (first.TryGetValue(of, out List<Canvas2D> before))
                        Assert.That(pieces, Is.EqualTo(before), "the same canvases all through the fight");
                    first[of] = pieces;
                    string diff = Whole(sum, hud, whole, pieces);
                    if (diff != "")
                        Assert.Fail("at " + fight.T.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s: " + of + ": " + diff);
                }
                fight.Play(() =>
                {
                    if (!hud.Visible)
                        return;
                    Check("Hud ", hud.DrawOn);
                    if (squad)
                        Check("Team", hud.Team.DrawOn);
                    Check("HudNet", hud.Net.DrawOn);
                });
                Assert.That(first["Hud "].Select(c => c.name).Take(3).Concat(first["Hud "].Select(c => c.name).Skip(17)),
                    Is.EqualTo(new[] { "Hud Aim", "Hud Gun", "Hud Stick", "Hud settings", "Hud Info", "Hud Over" }));
            }
        }

        [Test]
        public void OnlyWhatAFingerMovesOrARoundChangesIsPainted()
        {
            using (var fight = new HudFight(fonts, true, 1))
            {
                FightSide s = fight.Sides[0];
                List<string> Painted()
                {
                    s.Hud.PollTouches(fight.Space);
                    s.Hud.Process(0f);
                    return PaintWhatIsDue(s.Hud).Select(c => c.name).ToList();
                }
                fight.Play(() =>
                {
                    PaintWhatIsDue(s.Hud);
                    if (fight.Picture != 460)               // (after 15.3 s: nobody moves, no finger is down)
                        return;
                    s.Player.ReloadingNow = false;
                    s.Player.ReloadNow = 0f;
                    Painted();
                    Assert.That(Painted(), Is.Empty, "nothing changed");
                    GVec2 at = WolfArena.Save.HudLayout.Center((GDict)s.Hud.Layout["joystick"], new GVec2(s.Hud.Size.x, s.Hud.Size.y));
                    var stick = new Vector2(at.x, at.y);
                    s.Fingers.Down(3, fight.Space.ToScreen(stick));
                    Assert.That(Painted(), Is.EqualTo(new[] { "Hud Stick" }), "a finger on the stick");
                    for (int i = 1; i <= 3; i++)
                    {
                        s.Fingers.Move(3, fight.Space.ToScreen(stick + new Vector2(20f * i, -12f)));
                        Assert.That(Painted(), Is.EqualTo(new[] { "Hud Stick" }), "it moves");
                    }
                    s.Player.AmmoNow--;
                    s.Player.LastShot = UiTime.TicksMs / 1000.0;
                    Assert.That(Painted(), Is.EqualTo(new[] { "Hud Gun" }), "a round fired");
                    s.Player.SpreadNow += 1f;
                    Assert.That(Painted(), Is.EqualTo(new[] { "Hud Aim" }), "the crosshair opens");
                    s.Player.MedkitsNow--;
                    Assert.That(Painted(), Is.EqualTo(new[] { "Hud medkit" }), "a medkit less");
                    s.Fingers.Up(3);
                    Assert.That(Painted(), Is.EqualTo(new[] { "Hud Stick" }), "the finger lifts");
                });
            }
        }

        [Test]
        public void TheCrosshairIsPaintedWhileItOpensAndNotOnceMoreWhenItIsThere()
        {
            using (var fight = new HudFight(fonts, true, 1))
            {
                FightSide s = fight.Sides[0];
                List<string> Painted(float dt)
                {
                    s.Hud.PollTouches(fight.Space);
                    s.Hud.Process(dt);
                    return PaintWhatIsDue(s.Hud).Select(c => c.name).ToList();
                }
                fight.Play(() =>
                {
                    PaintWhatIsDue(s.Hud);
                    if (fight.Picture != 460)
                        return;
                    s.Player.ReloadingNow = s.Player.HealingNow = false;
                    const float DT = 1f / 60f;
                    for (int i = 0; i < 240; i++)           // (what the fight left on the screen fades)
                        Painted(DT);
                    Assert.That(Painted(DT), Has.No.Member("Hud Aim"), "nothing changed");
                    foreach (float by in new[] { 2f, -2f })
                    {
                        s.Player.SpreadNow += by;
                        int pictures = 0;
                        while (pictures < 60 && Painted(DT).Contains("Hud Aim"))
                            pictures++;
                        Assert.That(pictures, Is.InRange(5, 15), "it goes there in a few pictures, " + by);
                        for (int i = 0; i < 60; i++)
                            Assert.That(Painted(DT), Has.No.Member("Hud Aim"), "it rests, " + by);
                    }
                    s.Player.SpreadNow += 0.01f;
                    Assert.That(Painted(DT), Has.No.Member("Hud Aim"), "a tenth of a unit: nobody sees it");
                    s.Player.OnTargetNow = !s.Player.OnTargetNow;
                    Assert.That(Painted(0f), Is.EqualTo(new[] { "Hud Aim" }), "an enemy in it");
                    s.Player.Hit(new FakeFighter { At = new Vector3(0f, 0f, 6f) }, 30f, false, new Vector3(0f, 1f, 6f), false);
                    Assert.That(Painted(0f), Is.EqualTo(new[] { "Hud Aim" }), "a hit");
                    for (int i = 0; i < 120; i++)
                        Painted(DT);
                    Assert.That(Painted(DT), Has.No.Member("Hud Aim"), "its mark and its number are gone");
                });
            }
        }

        [Test]
        public void OutsideTheZoneTheWarningsSignBlinksAndTheCanvasRestsInBetween()
        {
            using (var fight = new HudFight(fonts, true, 1))
            {
                FightSide s = fight.Sides[0];
                int Painted(int pictures)
                {
                    int n = 0;
                    for (int i = 0; i < pictures; i++)
                    {
                        s.Hud.PollTouches(fight.Space);
                        s.Hud.Process(1f / 60f);
                        if (PaintWhatIsDue(s.Hud).Exists(c => c.name == "Hud Over"))
                            n++;
                    }
                    return n;
                }
                fight.Play(() =>
                {
                    PaintWhatIsDue(s.Hud);
                    if (fight.Picture != 460)
                        return;
                    Painted(240);                           // (what the fight left on the screen fades)
                    Assert.That(Painted(60), Is.Zero, "nothing changes");
                    s.Arena.ZoneRadiusNow = 30f;
                    s.Arena.InZoneNow = false;
                    Assert.That(Painted(1), Is.EqualTo(1), "the warning comes");
                    Painted((int)(HUD.PLATE_IN_S * 60.0) + 1);  // (its plate slides down)
                    Assert.That(Painted(120), Is.InRange(4, 8), "on and off in two seconds");
                });
            }
        }

        [Test]
        public void TheLayoutEditorsPreviewIsDrawnInOnePieceUnderItsMinimap()
        {
            using (var fight = new HudFight(fonts, true, 1))
            {
                HUD hud = fight.Sides[0].Hud;
                hud.EditorMode = true;
                hud.Process(0f);
                var sum = new CanvasSum(new FontMetrics(HudFonts.Of(fonts)));
                List<Canvas2D> all = Canvases(hud);
                Assert.That(Whole(sum, hud, hud.DrawOn, all.Where(c => c.name == "Hud").ToList()), Is.EqualTo(""));
                foreach (Canvas2D c in all.Where(c => c.name.StartsWith("Hud ", StringComparison.Ordinal)))
                {
                    var rec = new RecordingCanvas(c.Metrics) { Size = hud.Size };
                    c.DrawTo(rec);
                    Assert.That(rec.Calls, Is.Empty, c.name);
                }
            }
        }

        [Test]
        public void AHiddenHudIsNotAskedAndShowsWhatWentOnWhenItComesBack()
        {
            using (var fight = new HudFight(fonts, true, 1))
            {
                HUD hud = fight.Sides[0].Hud;
                int asked = 0;
                fight.Play(() =>
                {
                    PaintWhatIsDue(hud);
                    if (fight.Picture != 330)
                        return;
                    // (in the middle of the fight, on a frame of its own: hidden, rounds fired, shown)
                    List<Canvas2D> all = Canvases(hud);
                    foreach (Canvas2D c in all)
                        c.Draw += _ => asked++;
                    hud.Visible = false;
                    fight.Sides[0].Player.AmmoNow = 777;
                    asked = 0;
                    for (int i = 0; i < 3; i++)
                        hud.Process(0f);
                    Assert.That(asked, Is.EqualTo(0), "nobody sees it: nothing is worked out");
                    Assert.That(all.Any(c => c.RepaintDue), Is.False);
                    hud.Visible = true;
                    Assert.That(all.Any(c => c.RepaintDue), Is.True, "the rounds are other ones: painted in the picture that shows it again");
                    PaintWhatIsDue(hud);
                    Assert.That(all.SelectMany(c => c.Geometry.Texts).Any(t => t.Text == "777"), Is.True, "the rounds");
                });
            }
        }

        [Test]
        public void ComingBackFromAnotherAppPaintsEverythingOnce()
        {
            using (var fight = new HudFight(fonts, true, 1))
            {
                HUD hud = fight.Sides[0].Hud;
                hud.Process(0f);
                List<Canvas2D> all = PaintWhatIsDue(hud);
                hud.Process(0f);
                Assert.That(all.Any(c => c.RepaintDue), Is.False);
                hud.Repaint();
                Assert.That(all.All(c => c.RepaintDue), Is.True);
            }
        }
    }
}
