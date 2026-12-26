// sp-lineup lane, tests only: LineupRules, the group's line-up on the lobby stage as lobby.gd and lobby_plate.gd decide
// it: who stands beside the hero and where (Others, MemberSlots: joining, leaving, a member who goes offline, one to four
// players), the camera's frame for the row, the drag zone, the plates' sizes and places (FitRow, LineupAt, Clamp,
// Resolve: the mode card and the voice pill kept clear), the voice pill beside the hero's plate, the name's cut, the
// TRANS_BACK scale tweens, a member's idle started at a place of its own (CharacterClips.Seek), and no allocation in
// what runs every frame (Allocations).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class LineupRulesTests
    {
        static readonly GVec2 PILL = new GVec2(112f, 44f);     // VoiceButtons.PILL (voice_buttons.gd)
        static readonly GVec2 TALK = new GVec2(84f, 44f);      // VoiceButtons.TALK
        const double FOV = 38.0;                                // lobby.gd CAM_FOV

        static GDict Member(string id, string name, bool me = false, bool leader = false, string bundle = "default") =>
            new GDict { { "id", id }, { "name", name }, { "bundle", bundle }, { "leader", leader }, { "me", me }, { "team", 0L }, { "slot", 0L } };

        static List<object> Group(params GDict[] members) => new List<object>(members);

        static string Hex(GColor c) => FormattableString.Invariant(
            $"{(int)Math.Round(c.r * 255.0):X2}{(int)Math.Round(c.g * 255.0):X2}{(int)Math.Round(c.b * 255.0):X2}");

        /// The four members' colours are the game's own (Tools/ported_from/look.txt, THE FOUR MEMBERS), the same in the lobby and in
        /// the match: the hero stands in the first, the others in the next three.
        [Test]
        public void TheFourMembersHaveOurFourColours()
        {
            Assert.That(LineupRules.MATE_COLORS.Select(Hex).ToArray(), Is.EqualTo(new[] { "F2F6F5", "A8D92A", "3F8CFF", "118877" }), "white, lime, blue, dark teal");
            Assert.That(LineupRules.MATE_COLORS.All(c => c.a == 1f), Is.True, "solid");
            Assert.That(LineupRules.HERO_RING, Is.EqualTo(LineupRules.MATE_COLORS[0]));
            Assert.That(LineupRules.MEMBER_COLORS.ToArray(), Is.EqualTo(LineupRules.MATE_COLORS.Skip(1).ToArray()), "one for each spot beside him");
            Assert.That(LineupRules.MEMBER_COLORS, Has.Count.EqualTo(LineupRules.SPOTS));
            Assert.That(Hex(LineupRules.CROWN), Is.EqualTo("FFFFFF"), "the leader's crown: white, no teal and no gold");
        }

        [Test]
        public void TheConstantsAreLobbyGds()
        {
            Assert.That(LineupRules.LINEUP_TOP, Is.EqualTo(0.1f));
            Assert.That(LineupRules.MEMBER_SCALE, Is.EqualTo(0.97f));
            Assert.That(LineupRules.MEMBER_SPOTS, Has.Count.EqualTo(3));
            Assert.That(LineupRules.MEMBER_SPOTS[0], Is.EqualTo(new GVec3(1.05f, 0.1f, -0.75f)), "the first member on the hero's right");
            Assert.That(LineupRules.MEMBER_SPOTS[1], Is.EqualTo(new GVec3(-1.17f, 0.1f, -0.75f)), "the second on his left");
            Assert.That(LineupRules.MEMBER_SPOTS[2], Is.EqualTo(new GVec3(2.27f, 0.1f, -1.2f)), "the third further right and back");
            Assert.That(LineupRules.MEMBER_YAWS[0], Is.EqualTo((float)(Math.PI - 0.14)));
            Assert.That(LineupRules.MEMBER_YAWS[1], Is.EqualTo((float)(Math.PI + 0.3)));
            Assert.That(LineupRules.MEMBER_YAWS[2], Is.EqualTo((float)(Math.PI - 0.36)));
            Assert.That(new[] { LineupRules.PLATFORM_R, LineupRules.PLATFORM_R_MEMBER }, Is.EqualTo(new[] { 0.54f, 0.5f }));
            Assert.That(new[] { LineupRules.HERO_X, LineupRules.HERO_X_GROUP }, Is.EqualTo(new[] { 0.5f, 0.42f }));
            Assert.That(new[] { LineupRules.CAM_GROUP_DIST, LineupRules.CAM_GROUP_Y, LineupRules.CAM_GROUP_LOOK_Y, LineupRules.CAM_GROUP_ASPECT },
                Is.EqualTo(new[] { 3.9f, 0.96f, 0.84f, 2f }));
            Assert.That(LineupRules.KEY_ANGLE, Is.EqualTo(new[] { 28f, 38f }));
            Assert.That(LineupRules.FILL_POS[1], Is.EqualTo(new GVec3(0.5f, 1.6f, 2.9f)));
            Assert.That(LineupRules.FILL_RANGE, Is.EqualTo(new[] { 6f, 7.5f }));
            Assert.That(new[] { LineupRules.MEMBER_LIGHT_ENERGY, LineupRules.MEMBER_LIGHT_ANGLE, LineupRules.MEMBER_LIGHT_RANGE },
                Is.EqualTo(new[] { 12f, 40f, 4f }));
            // lobby_plate.gd
            Assert.That(LineupRules.SIZE, Is.EqualTo(new GVec2(172f, 30f)));
            Assert.That(LineupRules.HERO_RISE, Is.EqualTo(41f));
            Assert.That(LineupRules.ROW, Is.EqualTo(new GVec2(206f, 32f)));
            Assert.That(LineupRules.ROW_HERO, Is.EqualTo(new GVec2(232f, 36f)));
            Assert.That(new[] { LineupRules.LIFT, LineupRules.LEAVE_W, LineupRules.MIC_W, LineupRules.PILL_GAP },
                Is.EqualTo(new[] { 0.12f, 30f, 30f, 6f }));
            Assert.That(LineupRules.LINEUP_FRONT, Is.EqualTo(0.55));
        }

        [Test]
        public void TheOthersAreTheGroupWithoutThisPlayer()
        {
            var info = new Dictionary<string, GDict>(StringComparer.Ordinal);
            List<string> others = LineupRules.Others(Group(Member("L", "LEADER", leader: true), Member("ME", "ME", me: true),
                Member("", "NOBODY"), Member("B", "BRAVO")), info);
            Assert.That(others, Is.EqualTo(new[] { "L", "B" }), "this player and an empty id stand nowhere; the list's order");
            Assert.That(info.Keys, Is.EquivalentTo(new[] { "L", "B" }));
            Assert.That(GV.Str(info["B"].Get("name")), Is.EqualTo("BRAVO"));
            Assert.That(LineupRules.Others(null), Is.Empty);
            Assert.That(LineupRules.Others(Group(Member("ME", "ME", me: true))), Is.Empty, "alone in a group: no line-up");
        }

        [Test]
        public void OneToFourPlayersStandInTheRow()
        {
            for (int n = 1; n <= 4; n++)
            {
                var list = new List<object> { Member("ME", "ME", me: true) };
                for (int k = 1; k < n; k++)
                    list.Add(Member("P" + k, "PLAYER " + k));
                List<string> others = LineupRules.Others(list);
                Dictionary<string, int> slots = LineupRules.MemberSlots(null, others);
                Assert.That(others, Has.Count.EqualTo(n - 1), n + " players: the others beside the hero");
                Assert.That(slots.Values, Is.EquivalentTo(Range(n - 1)), n + " players: the first spots, one each");
            }
            // (a group is four at most; a fifth in the roster would still find no spot)
            var five = new List<object> { Member("ME", "ME", me: true) };
            for (int k = 1; k <= 4; k++)
                five.Add(Member("P" + k, "P"));
            Assert.That(LineupRules.Others(five), Is.EqualTo(new[] { "P1", "P2", "P3" }));
        }

        static int[] Range(int n)
        {
            var a = new int[n];
            for (int i = 0; i < n; i++)
                a[i] = i;
            return a;
        }

        [Test]
        public void AMemberKeepsHisSpotWhileOthersJoinAndLeave()
        {
            var slots = LineupRules.MemberSlots(null, new[] { "A", "B" });
            Assert.That(slots["A"], Is.EqualTo(0));
            Assert.That(slots["B"], Is.EqualTo(1));
            // A leaves (or goes offline: the roster drops him): B stays on his spot, the hero's right stays free
            slots = LineupRules.MemberSlots(slots, new[] { "B" });
            Assert.That(slots, Has.Count.EqualTo(1));
            Assert.That(slots["B"], Is.EqualTo(1));
            // C joins: the first free spot (the right), D the next free one
            slots = LineupRules.MemberSlots(slots, new[] { "B", "C" });
            Assert.That(slots["C"], Is.EqualTo(0));
            slots = LineupRules.MemberSlots(slots, new[] { "D", "B", "C" });
            Assert.That(slots["B"], Is.EqualTo(1));
            Assert.That(slots["C"], Is.EqualTo(0));
            Assert.That(slots["D"], Is.EqualTo(2), "kept spots first, then the first free one in the list's order");
            // A comes back online: no spot is free while three stand
            slots = LineupRules.MemberSlots(slots, new[] { "A", "B", "C", "D" });
            Assert.That(slots.ContainsKey("A"), Is.False);
            // a spot past the row (an old value) is not kept
            var old = new Dictionary<string, int>(StringComparer.Ordinal) { { "X", 5 } };
            Assert.That(LineupRules.MemberSlots(old, new[] { "X" })["X"], Is.EqualTo(0));
        }

        [Test]
        public void TheHeroStandsLeftOfTheMiddleInTheRow()
        {
            Assert.That(LineupRules.HeroX(false), Is.EqualTo(0.5f));
            Assert.That(LineupRules.HeroX(true), Is.EqualTo(0.42f));
        }

        [Test]
        public void TheCameraStepsBackForTheRow()
        {
            double aspect = 16.0 / 9.0;
            double d = 3.9f * Math.Max(1.0, 2.0 / aspect);
            double gx = -(0.42f - 0.5) * 2.0 * Math.Tan(GMath.DegToRad(19.0)) * aspect * d;
            var (pos, look) = LineupRules.GroupView(aspect, FOV);
            Assert.That(pos.z, Is.EqualTo((float)d), "16:9 is narrower than CAM_GROUP_ASPECT: the camera steps back");
            Assert.That(pos.x, Is.EqualTo((float)gx));
            Assert.That(pos.x, Is.GreaterThan(0f), "the hero left of the middle: the camera right of him");
            Assert.That(pos.y, Is.EqualTo(0.96f));
            Assert.That(look, Is.EqualTo(new GVec3((float)gx, 0.84f, 0f)));
            var (wide, _) = LineupRules.GroupView(2.4, FOV);
            Assert.That(wide.z, Is.EqualTo(3.9f), "wider than 2:1: CAM_GROUP_DIST");
            Assert.That(LineupRules.CamX(0.5, 3.18, aspect, FOV), Is.EqualTo(0.0), "HERO_X: the camera on the hero");
        }

        [Test]
        public void TheDragZoneNarrowsInTheRow()
        {
            const float W = 1280f, H = 720f;
            // alone: hero_x 0.5, 0.28 .. 0.66 across, 0.1 .. 0.86 down
            Assert.That(LineupRules.InDragZone(0.3f * W, 0.5f * H, W, H, false, false), Is.True);
            Assert.That(LineupRules.InDragZone(0.27f * W, 0.5f * H, W, H, false, false), Is.False);
            Assert.That(LineupRules.InDragZone(0.5f * W, 0.85f * H, W, H, false, false), Is.True);
            // the row: hero_x 0.42, 0.32 .. 0.51 across, 0.1 .. 0.8 down (clear of the members and the plates)
            Assert.That(LineupRules.InDragZone(0.42f * W, 0.5f * H, W, H, true, true), Is.True);
            Assert.That(LineupRules.InDragZone(0.33f * W, 0.5f * H, W, H, true, true), Is.True);
            Assert.That(LineupRules.InDragZone(0.31f * W, 0.5f * H, W, H, true, true), Is.False, "the member on his left");
            Assert.That(LineupRules.InDragZone(0.52f * W, 0.5f * H, W, H, true, true), Is.False, "the member on his right");
            Assert.That(LineupRules.InDragZone(0.42f * W, 0.81f * H, W, H, true, true), Is.False, "the plates' row");
            Assert.That(LineupRules.InDragZone(0.42f * W, 0.09f * H, W, H, true, true), Is.False, "the top bar");
        }

        [Test]
        public void APlateIsAsWideAsItsName()
        {
            // the player's own in the row: 3 + 30 + 9 + name + 8 + the leave glyph 30 + 4
            Assert.That(LineupRules.FitRow(true, 50.0, true, false), Is.EqualTo(new GVec2(134f, 36f)));
            // a member's with the mic: 3 + 26 + 9 + name + 8 + 30 + 4
            Assert.That(LineupRules.FitRow(false, 60.4, false, true), Is.EqualTo(new GVec2(141f, 32f)), "140.4: ceil");
            Assert.That(LineupRules.FitRow(false, 10.0, false, false), Is.EqualTo(new GVec2(120f, 32f)), "at least 120");
            Assert.That(LineupRules.FitRow(false, 400.0, false, true), Is.EqualTo(new GVec2(206f, 32f)), "at most ROW");
            Assert.That(LineupRules.FitRow(true, 400.0, true, false), Is.EqualTo(new GVec2(232f, 36f)), "at most ROW_HERO");
            // alone: 3 + 24 + 6 + the flag + name + glyph or 8 + 6
            Assert.That(LineupRules.FitSolo(false, 40.0, false), Is.EqualTo(new GVec2(96f, 30f)), "at least 96");
            Assert.That(LineupRules.FitSolo(true, 80.0, true), Is.EqualTo(new GVec2(169f, 30f)));
            Assert.That(LineupRules.FitSolo(true, 90.0, true), Is.EqualTo(new GVec2(172f, 30f)), "at most SIZE");
            Assert.That(LineupRules.LeaveRect(new GVec2(140f, 36f)), Is.EqualTo(new GRect2(110f, 0f, 30f, 36f)));
        }

        [Test]
        public void ThePlateSitsOnItsPlatformsFrontRim()
        {
            var feet = new GVec2(640f, 500f);
            var rim = new GVec2(642f, 540f);
            var size = new GVec2(150f, 32f);
            // a member's: centred under the feet, 0.55 of the way to the rim
            Assert.That(LineupRules.LineupAt(feet, rim, size, false, PILL.x), Is.EqualTo(new GVec2(565f, 506f)));
            // the player's own: half the pill and its gap further left
            Assert.That(LineupRules.LineupAt(feet, rim, new GVec2(140f, 36f), true, PILL.x), Is.EqualTo(new GVec2(511f, 504f)));
            // alone: the middle on the lifted point, the hero's HERO_RISE higher
            Assert.That(LineupRules.SoloAt(new GVec2(640f, 400f), new GVec2(120f, 30f), false), Is.EqualTo(new GVec2(580f, 385f)));
            Assert.That(LineupRules.SoloAt(new GVec2(640f, 400f), new GVec2(120f, 30f), true), Is.EqualTo(new GVec2(580f, 344f)));
        }

        [Test]
        public void APlateStaysOnTheScreenClearOfTheBars()
        {
            var vs = new GVec2(1280f, 720f);
            var sz = new GVec2(140f, 32f);
            GVec2 at = LineupRules.Clamp(new GVec2(600.5f, 300.5f), sz, vs, true, out bool on);
            Assert.That(on, Is.True);
            Assert.That(at, Is.EqualTo(new GVec2(601f, 301f)), "whole pixels, halves away from zero (Godot's round)");
            at = LineupRules.Clamp(new GVec2(-60f, 700f), sz, vs, true, out on);
            Assert.That(on, Is.True, "its middle still on the screen");
            Assert.That(at, Is.EqualTo(new GVec2(8f, 720f - 92f - 32f)), "8 px from the side, over the bottom bar");
            LineupRules.Clamp(new GVec2(-71f, 300f), sz, vs, true, out on);
            Assert.That(on, Is.False, "its middle off the screen: hidden");
            LineupRules.Clamp(new GVec2(1280f - 70f, 300f), sz, vs, true, out on);
            Assert.That(on, Is.False);
            at = LineupRules.Clamp(new GVec2(400f, 700f), sz, vs, false, out _);
            Assert.That(at.y, Is.EqualTo(720f - 92f - 32f - 50f), "alone the voice pill goes under the plate");
            at = LineupRules.Clamp(new GVec2(400f, 10f), sz, vs, true, out _);
            Assert.That(at.y, Is.EqualTo(80f), "under the top bar");
        }

        [Test]
        public void RectsIntersectAsGodotsDo()
        {
            var a = new GRect2(0f, 0f, 10f, 10f);
            Assert.That(LineupRules.Intersects(a, new GRect2(5f, 5f, 10f, 10f)), Is.True);
            Assert.That(LineupRules.Intersects(a, new GRect2(10f, 0f, 10f, 10f)), Is.False, "touching edges do not");
            Assert.That(LineupRules.Intersects(a, new GRect2(0f, 10f, 10f, 10f)), Is.False);
            Assert.That(LineupRules.Intersects(a, new GRect2(-10f, -10f, 10f, 10f)), Is.False);
            Assert.That(LineupRules.Intersects(a, new GRect2(2f, 2f, 2f, 2f)), Is.True, "inside");
        }

        [Test]
        public void APlateMovesUpClearOfWhatIsTaken()
        {
            var taken = new GRect2[8];
            // the mode card (grown 4) over the plate's place: the plate goes 4 px over it
            taken[0] = new GRect2(846f, 546f, 426f, 80f);
            GRect2 r = LineupRules.Resolve(new GRect2(900f, 600f, 140f, 32f), taken, 1);
            Assert.That(r.position, Is.EqualTo(new GVec2(900f, 546f - 32f - 4f)));
            // nothing in its way: it stays
            Assert.That(LineupRules.Resolve(new GRect2(100f, 600f, 140f, 32f), taken, 1).position, Is.EqualTo(new GVec2(100f, 600f)));
            // a chain: moved over one, it lands on the next and moves again (the passes go on while one hits)
            taken[1] = new GRect2(880f, 480f, 140f, 32f);
            r = LineupRules.Resolve(new GRect2(900f, 600f, 140f, 32f), taken, 2);
            Assert.That(r.position.y, Is.EqualTo(480f - 32f - 4f));
            // in one pass when the rects come lowest first
            for (int i = 0; i < 6; i++)
                taken[i] = new GRect2(900f, 600f - 36f * i, 140f, 32f);
            Assert.That(LineupRules.Resolve(new GRect2(900f, 600f, 140f, 32f), taken, 6).position.y, Is.EqualTo(384f));
            // at most 4 passes: highest first, each pass moves it one step, and it may still overlap after the fourth
            for (int i = 0; i < 6; i++)
                taken[i] = new GRect2(900f, 600f - 36f * (5 - i), 140f, 32f);
            Assert.That(LineupRules.Resolve(new GRect2(900f, 600f, 140f, 32f), taken, 6).position.y, Is.EqualTo(456f));
        }

        [Test]
        public void TheVoicePillStandsBesideTheHerosPlate()
        {
            var hero = new GRect2(500f, 520f, 140f, 36f);
            Assert.That(LineupRules.PillBeside(hero, PILL), Is.EqualTo(new GVec2(646f, 516f)));
            Assert.That(LineupRules.PillBeside(new GRect2(500.4f, 520f, 141f, 37f), PILL), Is.EqualTo(new GVec2(647f, 517f)), "rounded");
            // what a member's plate keeps clear of: the pill (and TALK beside it) grown 2
            Assert.That(LineupRules.PillTaken(hero, PILL, TALK, false), Is.EqualTo(new GRect2(644f, 514f, 116f, 48f)));
            Assert.That(LineupRules.PillTaken(hero, PILL, TALK, true), Is.EqualTo(new GRect2(644f, 514f, 206f, 48f)));
            // alone: over the chat strip, flush with its left edge, SOLO_PILL_GAP over it
            Assert.That(LineupRules.SoloPillSpot(new GVec2(12f, 584f), PILL), Is.EqualTo(new GVec2(12f, 516f)));
        }

        [Test]
        public void ALongNameEndsInAnEllipsis()
        {
            Func<string, double> w = t => GStr.Length(t) * 10.0;
            Assert.That(LineupRules.Ellipsis("WOLF", 40.0, w), Is.EqualTo("WOLF"), "it fits");
            Assert.That(LineupRules.Ellipsis("WOLFPACK", 40.0, w), Is.EqualTo("WOL\u2026"), "cut to fit, then one more for the ellipsis");
            Assert.That(LineupRules.Ellipsis("WOLFPACK", 5.0, w), Is.EqualTo("W\u2026"), "one letter at least");
            Assert.That(LineupRules.Ellipsis("", 5.0, w), Is.EqualTo(""));
            Assert.That(LineupRules.Ellipsis("\U0001F43A\U0001F43AAB", 20.0, w), Is.EqualTo("\U0001F43A\u2026"), "letters are code points");
        }

        [Test]
        public void TheScaleTweensEaseLikeGodotsBack()
        {
            Assert.That(LineupRules.BackOut(0f), Is.EqualTo(0f).Within(1e-6f));
            Assert.That(LineupRules.BackOut(1f), Is.EqualTo(1f));
            Assert.That(LineupRules.BackOut(0.7f), Is.GreaterThan(1f), "out: a little past the end, then back");
            Assert.That(LineupRules.BackIn(0f), Is.EqualTo(0f));
            Assert.That(LineupRules.BackIn(1f), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(LineupRules.BackIn(0.3f), Is.LessThan(0f), "in: a little before the start first");
            var t = new LineupTween();
            t.Start(LineupRules.GONE_SCALE, LineupRules.MEMBER_SCALE, LineupRules.MEMBER_IN_S, false);
            float v = 0f;
            int frames = 0;
            while (t.Running)
            {
                v = t.Step(1.0 / 60.0);
                frames++;
            }
            Assert.That(v, Is.EqualTo(0.97f));
            Assert.That(frames, Is.EqualTo(18), "0.3 s at 60 FPS");
            t.Start(0.97f, LineupRules.GONE_SCALE, LineupRules.MEMBER_OUT_S, true);
            float first = t.Step(0.05);
            Assert.That(first, Is.GreaterThan(0.97f), "in: it swells a little before it shrinks");
            Assert.That(t.Step(1.0), Is.EqualTo(0.01f));
            Assert.That(t.Running, Is.False);
        }

        [Test]
        public void MemberLightsStandOutsideTheirSpots()
        {
            Assert.That(LineupRules.MemberLightAt(0), Is.EqualTo(new GVec3(1.05f + 1.1f, 1.35f, -0.75f - 0.75f)));
            Assert.That(LineupRules.MemberLightAt(1), Is.EqualTo(new GVec3(-1.17f - 1.1f, 1.35f, -0.75f - 0.75f)), "mirrored on the left");
            Assert.That(LineupRules.MemberLightAim(2), Is.EqualTo(new GVec3(2.27f, 1f, -1.2f)));
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void PlacingThePlatesAllocatesNothing()
        {
            var taken = new GRect2[8];
            taken[0] = new GRect2(846f, 546f, 426f, 80f);
            var vs = new GVec2(1280f, 720f);
            var tween = new LineupTween();
            float sink = 0f;
            Allocations.AssertNone("LineupRules: 600 frames of plate places, overlaps and tweens", () =>
            {
                for (int i = 0; i < 600; i++)
                {
                    GVec2 at = LineupRules.LineupAt(new GVec2(640f + i % 7, 500f), new GVec2(640f, 540f), LineupRules.ROW, false, 112f);
                    at = LineupRules.Clamp(at, LineupRules.ROW, vs, true, out bool on);
                    GRect2 r = LineupRules.Resolve(new GRect2(at, LineupRules.ROW), taken, 1);
                    taken[1] = LineupRules.PillTaken(r, PILL, TALK, on);
                    GVec2 p = LineupRules.PillBeside(r, PILL);
                    if (!tween.Running)
                        tween.Start(0.01f, 0.97f, 0.3, i % 2 == 0);
                    sink += tween.Step(1.0 / 60.0) + p.x;
                    sink += LineupRules.InDragZone(p.x, p.y, vs.x, vs.y, true, true) ? 1f : 0f;
                }
            });
            Assert.That(sink, Is.Not.NaN);
        }

        /// <summary>lobby.gd _add_member: a member's idle starts at a place of its own (AnimationPlayer.seek): Seek moves
        /// the clip that plays, kept within the clip; nothing while none plays.</summary>
        [Test]
        public void SeekStartsTheClipThatPlaysAtAPlaceOfItsOwn()
        {
            var c = new CharacterClips();
            c.Seek(1.5);
            Assert.That(c.Current, Is.EqualTo(-1), "nothing plays: nothing to move");
            c.Play(CharacterClips.LobbyIdle, 0.0);
            c.Seek(1.5);
            c.Process(0.0);
            Assert.That(c.Time(CharacterClips.LobbyIdle), Is.EqualTo(1.5).Within(1e-9), "from 1.5 s on");
            c.Process(0.25);
            Assert.That(c.Time(CharacterClips.LobbyIdle), Is.EqualTo(1.75).Within(1e-9), "and on from there");
            c.Seek(-3.0);
            c.Process(0.0);
            Assert.That(c.Time(CharacterClips.LobbyIdle), Is.EqualTo(0.0).Within(1e-9), "not before the start");
            c.Stop();
            c.Seek(2.0);
            Assert.That(c.Current, Is.EqualTo(-1), "stopped: still nothing plays");
        }
    }
}
