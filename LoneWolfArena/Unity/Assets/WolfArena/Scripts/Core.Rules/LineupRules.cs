// sp-lineup lane: the group's line-up on the lobby stage without an engine. Ported from the Godot game's
// scripts/lobby.gd (the line-up's constants, member_slots, show_group_members' choice of the others, _main_view's
// frame for the row, hero_x, _in_drag_zone, _place_plates, _solo_pill_spot; chat_strip_width is LobbyChatRules') and
// scripts/lobby_plate.gd (its sizes, fit_size, lineup_at, place's clamps, _draw_name's cut), plus Godot's TRANS_BACK
// easing (scene/animation/easing_equations.h back::in, back::out) for the line-up's scale tweens. The views are Unity's
// (App/Scenes/LobbyStage.Lineup.cs: the 3D row; UI/Screens/Lobby/Lobby.Lineup.cs and LobbyPlate.cs: the name plates);
// what they place and how they move is decided here, so the dotnet tests check it number for number
// (LineupRulesTests). Nothing here allocates per frame (Resolve, LineupTween.Step: the tests measure it).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// <summary>
    /// lobby.gd's line-up: "while the player is in a group, the group's other players stand beside the hero, each on a
    /// round platform of its own in its colour (MEMBER_SPOTS, MEMBER_COLORS), with a name plate on the platform's front
    /// rim". Constants in Godot's space (metres, radians, the camera's frame), what the plates measure and where they go.
    /// </summary>
    public static class LineupRules
    {
        // ---------------------------------------------------------------- the stage (lobby.gd)

        /// <summary>LINEUP_TOP: the round platforms' height (the hero steps down onto his from PODIUM_TOP).</summary>
        public const float LINEUP_TOP = 0.1f;

        /// <summary>MEMBER_SCALE: a member's model a little smaller than the hero's.</summary>
        public const float MEMBER_SCALE = 0.97f;

        /// <summary>MEMBER_SPOTS.size(): at most three others beside the hero (a group of four).</summary>
        public const int SPOTS = 3;

        static readonly GVec3[] memberSpots =
        {
            new GVec3(1.05f, LINEUP_TOP, -0.75f), new GVec3(-1.17f, LINEUP_TOP, -0.75f), new GVec3(2.27f, LINEUP_TOP, -1.2f),
        };

        /// <summary>MEMBER_SPOTS: where the others stand (Godot's space): the first on the hero's right, the second on
        /// his left, the third further right and back.</summary>
        public static readonly ReadOnlyCollection<GVec3> MEMBER_SPOTS = Array.AsReadOnly(memberSpots);

        /// <summary>MEMBER_YAWS: their turn (rotation.y, Godot radians): nearly square to the camera, each a little
        /// towards the hero.</summary>
        public static readonly ReadOnlyCollection<float> MEMBER_YAWS =
            Array.AsReadOnly(new[] { (float)(Math.PI - 0.14), (float)(Math.PI + 0.3), (float)(Math.PI - 0.36) });

        /// <summary>The four colours a team's members are told apart by, in the match (HudTeam: the number boxes, the names over their
        /// heads, the dots on the minimap) and in the lobby: white, lime, blue, dark teal. Ours, not lobby.gd's and hud_team.gd's
        /// (Tools/ported_from/look.txt, THE FOUR MEMBERS): none of them is a reward's gold or a danger's red.</summary>
        public static readonly ReadOnlyCollection<GColor> MATE_COLORS = Array.AsReadOnly(new[]
        {
            new GColor(0.949f, 0.965f, 0.961f), new GColor(0.659f, 0.851f, 0.165f), new GColor(0.247f, 0.549f, 1f),
            new GColor(0.067f, 0.533f, 0.467f),
        });

        /// <summary>HERO_RING: the hero's platform's ring, the first of them.</summary>
        public static readonly GColor HERO_RING = MATE_COLORS[0];

        /// <summary>MEMBER_COLORS: each spot's colour (its platform's ring, its light, its plate's underline), the other
        /// three.</summary>
        public static readonly ReadOnlyCollection<GColor> MEMBER_COLORS =
            Array.AsReadOnly(new[] { MATE_COLORS[1], MATE_COLORS[2], MATE_COLORS[3] });

        /// <summary>PLATFORM_R: the hero's round platform (radius, m); PLATFORM_R_MEMBER: a member's.</summary>
        public const float PLATFORM_R = 0.54f;
        public const float PLATFORM_R_MEMBER = 0.5f;

        /// <summary>HERO_X: where the hero stands on the screen alone (a share of its width); HERO_X_GROUP: in the
        /// line-up, a little left of the middle so the row fits.</summary>
        public const float HERO_X = 0.5f;
        public const float HERO_X_GROUP = 0.42f;

        /// <summary>CAM_GROUP_DIST, CAM_GROUP_Y, CAM_GROUP_LOOK_Y: the line-up's frame, "further back, a little higher,
        /// looking a little down, so the whole row and its plates stand clear of the bars"; CAM_GROUP_ASPECT: "a screen
        /// narrower than CAM_GROUP_ASPECT sees less to the sides: the camera steps back".</summary>
        public const float CAM_GROUP_DIST = 3.9f;
        public const float CAM_GROUP_Y = 0.96f;
        public const float CAM_GROUP_LOOK_Y = 0.84f;
        public const float CAM_GROUP_ASPECT = 2f;

        /// <summary>KEY_ANGLE [alone, line-up]: the key light's spot_angle (degrees, half the cone) "takes the whole row".</summary>
        public static readonly ReadOnlyCollection<float> KEY_ANGLE = Array.AsReadOnly(new[] { 28f, 38f });

        /// <summary>FILL_POS and FILL_RANGE [alone, line-up]: the fill light moves to light the row.</summary>
        public static readonly ReadOnlyCollection<GVec3> FILL_POS =
            Array.AsReadOnly(new[] { new GVec3(-1.6f, 1.5f, 2.6f), new GVec3(0.5f, 1.6f, 2.9f) });
        public static readonly ReadOnlyCollection<float> FILL_RANGE = Array.AsReadOnly(new[] { 6f, 7.5f });

        /// <summary>MEMBER_LIGHT: each member's own spot light: [offset from his spot (x mirrored on the left), energy,
        /// spot_angle (degrees), spot_range]; "on while his place is taken, from MEDIUM up".</summary>
        public static readonly GVec3 MEMBER_LIGHT_OFFSET = new GVec3(1.1f, 1.35f, -0.75f);
        public const float MEMBER_LIGHT_ENERGY = 12f;
        public const float MEMBER_LIGHT_ANGLE = 40f;
        public const float MEMBER_LIGHT_RANGE = 4f;

        /// <summary>_add_member's scale-in (0.3 s), _drop_member's scale-out (0.2 s), from and to 0.01 (TRANS_BACK).</summary>
        public const double MEMBER_IN_S = 0.3;
        public const double MEMBER_OUT_S = 0.2;
        public const float GONE_SCALE = 0.01f;

        /// <summary>_sync_lineup's platform scale-in (0.28 s) and scale-out (0.2 s) across (x and z; y stays 1).</summary>
        public const double PLATFORM_IN_S = 0.28;
        public const double PLATFORM_OUT_S = 0.2;

        /// <summary>A member light's place (Godot's space) for `slot`: his spot plus MEMBER_LIGHT's offset, x mirrored
        /// on the left side; it looks at (spot.x, 1, spot.z) (_build_member_lights).</summary>
        public static GVec3 MemberLightAt(int slot)
        {
            GVec3 sp = memberSpots[slot];
            float side = sp.x < 0f ? -1f : 1f;
            return new GVec3(sp.x + MEMBER_LIGHT_OFFSET.x * side, MEMBER_LIGHT_OFFSET.y, sp.z + MEMBER_LIGHT_OFFSET.z);
        }

        /// <summary>The point a member light looks at: (spot.x, 1, spot.z).</summary>
        public static GVec3 MemberLightAim(int slot) => new GVec3(memberSpots[slot].x, 1f, memberSpots[slot].z);

        /// <summary>
        /// show_group_members' others: the group's players (Cloud.group_members: leader first) without this player
        /// ("me") and without an empty id, at most SPOTS of them, in the list's order. Their rows go in `info` by id.
        /// Made on a group change, never per frame.
        /// </summary>
        public static List<string> Others(IReadOnlyList<object> members, Dictionary<string, GDict> info = null)
        {
            var others = new List<string>(SPOTS);
            if (members == null)
                return others;
            for (int i = 0; i < members.Count; i++)
            {
                if (!(members[i] is GDict m))
                    continue;
                string id = GV.Str(m.Get("id", ""));
                if (GV.Truthy(m.Get("me", false)) || id.Length == 0 || others.Count >= SPOTS)
                    continue;
                others.Add(id);
                if (info != null)
                    info[id] = m;
            }
            return others;
        }

        /// <summary>
        /// member_slots(old, ids): "A member keeps the spot he has (a spot under MEMBER_SPOTS.size()); a new one takes the
        /// first free spot", in `ids`' order. Ids past the spots get none.
        /// </summary>
        public static Dictionary<string, int> MemberSlots(IReadOnlyDictionary<string, int> old, IReadOnlyList<string> ids)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            if (ids == null)
                return result;
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i];
                if (old != null && old.TryGetValue(id, out int s) && s < SPOTS)
                    result[id] = s;
            }
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i];
                if (result.ContainsKey(id))
                    continue;
                for (int k = 0; k < SPOTS; k++)
                {
                    if (!result.ContainsValue(k))
                    {
                        result[id] = k;
                        break;
                    }
                }
            }
            return result;
        }

        /// <summary>hero_x(): "Where the hero stands on the screen: HERO_X alone, HERO_X_GROUP in the line-up" (`members`:
        /// any member stands beside him).</summary>
        public static float HeroX(bool members) => members ? HERO_X_GROUP : HERO_X;

        /// <summary>_cam_x(frac, dist): "Camera x that puts the character (at x = 0) at `frac` of the screen width on this
        /// aspect" for a vertical field of view `fovDeg`.</summary>
        public static double CamX(double frac, double dist, double aspect, double fovDeg) =>
            -(frac - 0.5) * 2.0 * Math.Tan(GMath.DegToRad(fovDeg * 0.5)) * aspect * dist;

        /// <summary>_main_view while members stand beside the hero (Godot's space): d = CAM_GROUP_DIST x max(1,
        /// CAM_GROUP_ASPECT / aspect), x = _cam_x(HERO_X_GROUP, d): the camera at (x, CAM_GROUP_Y, d) looking at (x,
        /// CAM_GROUP_LOOK_Y, 0).</summary>
        public static (GVec3 pos, GVec3 look) GroupView(double aspect, double fovDeg)
        {
            double d = CAM_GROUP_DIST * Math.Max(1.0, CAM_GROUP_ASPECT / aspect);
            float gx = (float)CamX(HERO_X_GROUP, d, aspect, fovDeg);
            return (new GVec3(gx, CAM_GROUP_Y, (float)d), new GVec3(gx, CAM_GROUP_LOOK_Y, 0f));
        }

        /// <summary>
        /// _in_drag_zone(p) with WARDROBE closed (its own zone is WardrobeRules.InDragZone): in the line-up a narrow band
        /// round the hero (hero_x - 0.1 to + 0.09, y 0.1 to 0.8: clear of the members and the plates' row), alone
        /// round him (hero_x - 0.22 to + 0.16, y 0.1 to 0.86). `p` in pixels of a `vs` canvas, y down.
        /// </summary>
        public static bool InDragZone(float px, float py, float vsx, float vsy, bool lineupOn, bool members)
        {
            float x = px / Math.Max(vsx, 1f);
            float y = py / Math.Max(vsy, 1f);
            float hx = HeroX(members);
            if (lineupOn)
                return x > hx - 0.1f && x < hx + 0.09f && y > 0.1f && y < 0.8f;
            return x > hx - 0.22f && x < hx + 0.16f && y > 0.1f && y < 0.86f;
        }

        // ---------------------------------------------------------------- the name plates (lobby_plate.gd)

        /// <summary>SIZE: the plate alone (widest).</summary>
        public static readonly GVec2 SIZE = new GVec2(172f, 30f);

        /// <summary>LIFT: "the point unprojected: this high over the anchor (model units)".</summary>
        public const float LIFT = 0.12f;

        /// <summary>HERO_RISE: "the hero's plate: half the voice pill + a gap + half a plate higher".</summary>
        public const float HERO_RISE = 22f + 4f + 15f;

        /// <summary>LEAVE_W: the leave glyph's width at the plate's right end.</summary>
        public const float LEAVE_W = 30f;

        /// <summary>ROW, ROW_HERO: "The line-up's plates: height and widest width (a member's; the player's own a little
        /// larger)".</summary>
        public static readonly GVec2 ROW = new GVec2(206f, 32f);
        public static readonly GVec2 ROW_HERO = new GVec2(232f, 36f);

        /// <summary>MIC_W: the mic's end; LINEUP_FRONT: "where between the feet (0) and the platform's front rim (1) the
        /// plate's middle sits"; PILL_GAP: "the gap to the voice pill beside the player's own".</summary>
        public const float MIC_W = 30f;
        public const double LINEUP_FRONT = 0.55;
        public const float PILL_GAP = 6f;

        /// <summary>CROWN: the group leader's crown on his line-up plate, the look's light teal (UI's Palette.AccentLine; lobby_plate.gd's
        /// was gold, which is kept for rewards).</summary>
        public static readonly GColor CROWN = new GColor(0.247f, 0.878f, 0.773f);

        /// <summary>The leave glyph's touch: leave_rect().grow(6) (_gui_input).</summary>
        public const float LEAVE_GROW = 6f;

        /// <summary>
        /// fit_size(true): the line-up's plate for a name `nameW` px wide (heavy, 20 px on the player's own, 18 on a
        /// member's): 3 + the status box + 9 + the name + 8 + the leave glyph (`canLeave`) or the mic (`mic`: a member's)
        /// or 4, + 4, at least 120 and at most the row's width; the row's height.
        /// </summary>
        public static GVec2 FitRow(bool hero, double nameW, bool canLeave, bool mic)
        {
            GVec2 box = hero ? ROW_HERO : ROW;
            double w = 3.0 + (box.y - 6.0) + 9.0 + nameW + 8.0 + (canLeave ? LEAVE_W : (mic ? MIC_W : 4.0)) + 4.0;
            return new GVec2((float)GMath.Clampf(Math.Ceiling(w), 120.0, box.x), box.y);
        }

        /// <summary>fit_size(false): the plate alone: 3 + the level square + 6 + the leader's flag (20) + the name (18 px
        /// heavy) + the leave glyph or 8, + 6, from 96 to SIZE.x wide.</summary>
        public static GVec2 FitSolo(bool leader, double nameW, bool canLeave)
        {
            double w2 = 3.0 + (SIZE.y - 6.0) + 6.0 + (leader ? 20.0 : 0.0) + nameW + (canLeave ? LEAVE_W : 8.0) + 6.0;
            return new GVec2((float)GMath.Clampf(Math.Ceiling(w2), 96.0, SIZE.x), SIZE.y);
        }

        /// <summary>leave_rect(): "The leave glyph's place on the plate (local coordinates)".</summary>
        public static GRect2 LeaveRect(GVec2 size) => new GRect2(size.x - LEAVE_W, 0f, LEAVE_W, size.y);

        /// <summary>
        /// lineup_at: "where a plate of size `sz` goes for a character standing at `feet` on a platform of radius `r` (its
        /// top-left on screen): centred under the feet, LINEUP_FRONT of the way to the platform's front rim; the player's
        /// own (`own`) half the voice pill and its gap further left, so the two sit side by side under the hero." `feet`
        /// and `rim` are the screen points of the feet and of the feet + (0, 0, r); `pillW`: the voice pill's width.
        /// </summary>
        public static GVec2 LineupAt(GVec2 feet, GVec2 rim, GVec2 sz, bool own, float pillW)
        {
            var c = new GVec2(feet.x, (float)GMath.Lerp(feet.y, rim.y, LINEUP_FRONT));
            if (own)
                c.x -= (pillW + PILL_GAP) * 0.5f;
            return c - sz * 0.5f;
        }

        /// <summary>place(): the plate alone wants its middle on the point over its anchor (`lifted`), the hero's own
        /// HERO_RISE higher.</summary>
        public static GVec2 SoloAt(GVec2 lifted, GVec2 sz, bool hero)
        {
            GVec2 at = lifted - sz * 0.5f;
            if (hero)
                at.y -= HERO_RISE;
            return at;
        }

        /// <summary>
        /// place()'s end: the plate shows while its middle is on the screen across (`on`), kept 8 px from the sides and
        /// between 80 px from the top and the bottom bar (92 px; alone 50 more: "alone the voice pill goes under the
        /// plate; in the line-up it stands beside it"), on whole pixels.
        /// </summary>
        public static GVec2 Clamp(GVec2 at, GVec2 sz, GVec2 vs, bool lineup, out bool on)
        {
            on = at.x > -sz.x * 0.5f && at.x < vs.x - sz.x * 0.5f;
            at.x = (float)GMath.Clampf(at.x, 8.0, vs.x - sz.x - 8.0);
            at.y = (float)GMath.Clampf(at.y, 80.0, vs.y - 92.0 - sz.y - (lineup ? 0.0 : 50.0));
            return at.Round();
        }

        /// <summary>Godot's Rect2.intersects(b) (include_borders false): the two overlap with some area; touching edges do
        /// not.</summary>
        public static bool Intersects(GRect2 a, GRect2 b)
        {
            if (a.position.x >= b.position.x + b.size.x)
                return false;
            if (a.position.x + a.size.x <= b.position.x)
                return false;
            if (a.position.y >= b.position.y + b.size.y)
                return false;
            if (a.position.y + a.size.y <= b.position.y)
                return false;
            return true;
        }

        /// <summary>
        /// _place_plates' step for one plate (`r`, the plates taken nearest the camera first): "a plate that would overlap
        /// one already placed or the mode card moves up just clear of it" (4 px over it), up to 4 passes over `taken`'s
        /// first `count` rects. Returns the plate's place. Allocates nothing.
        /// </summary>
        public static GRect2 Resolve(GRect2 r, GRect2[] taken, int count)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                bool hit = false;
                for (int i = 0; i < count; i++)
                {
                    GRect2 t = taken[i];
                    if (Intersects(t, r))
                    {
                        r.position.y = t.position.y - r.size.y - 4f;
                        hit = true;
                    }
                }
                if (!hit)
                    break;
            }
            return r;
        }

        /// <summary>
        /// The rect the voice pill and TALK take beside the hero's plate placed at `plate` in the line-up (`talkShown`:
        /// TALK beside the pill), grown 2 px: what a member's plate keeps clear of.
        /// </summary>
        public static GRect2 PillTaken(GRect2 plate, GVec2 pill, GVec2 talk, bool talkShown)
        {
            float w = pill.x + (talkShown ? 6f + talk.x : 0f);
            return new GRect2(plate.position.x + plate.size.x + PILL_GAP, plate.position.y + (plate.size.y - pill.y) * 0.5f,
                w, pill.y).Grow(2f);
        }

        /// <summary>_pill_at in the line-up: "beside the hero's plate", its top-left on whole pixels.</summary>
        public static GVec2 PillBeside(GRect2 heroPlate, GVec2 pill) =>
            new GVec2(heroPlate.position.x + heroPlate.size.x + PILL_GAP,
                heroPlate.position.y + (heroPlate.size.y - pill.y) * 0.5f).Round();

        /// <summary>SOLO_PILL_GAP: "Alone, the gap between the voice pill and the chat strip under it (room for the pill's
        /// note)".</summary>
        public const float SOLO_PILL_GAP = 24f;

        /// <summary>_solo_pill_spot: "the voice pill stands at the left over the chat strip, flush with its left edge"
        /// (`strip`: the chat strip's top-left), on whole pixels.</summary>
        public static GVec2 SoloPillSpot(GVec2 strip, GVec2 pill) =>
            (strip - new GVec2(0f, SOLO_PILL_GAP + pill.y)).Round();

        /// <summary>
        /// _draw_name's cut: the name as it fits `room` px (`width` measures a text): letters come off its end while it is
        /// wider (down to one), then one more goes for an ellipsis ("…"). Letters are Godot's (code points). Made when the
        /// plate's name or size changes, never per frame.
        /// </summary>
        public static string Ellipsis(string name, double room, Func<string, double> width)
        {
            string t = name ?? "";
            while (GStr.Length(t) > 1 && width(t) > room)
                t = GStr.Left(t, GStr.Length(t) - 1);
            if (!string.Equals(t, name, StringComparison.Ordinal))
                t = GStr.Left(t, Math.Max(GStr.Length(t) - 1, 1)) + "\u2026";
            return t;
        }

        // ---------------------------------------------------------------- the scale tweens (TRANS_BACK)

        /// <summary>Godot's back easing's overshoot (s).</summary>
        public const float BACK_S = 1.70158f;

        /// <summary>back::in at `t` of 0..1 (0 to 1, first a little below 0).</summary>
        public static float BackIn(float t) => t * t * ((BACK_S + 1f) * t - BACK_S);

        /// <summary>back::out at `t` of 0..1 (0 to 1, a little past 1 near the end).</summary>
        public static float BackOut(float t)
        {
            t -= 1f;
            return t * t * ((BACK_S + 1f) * t + BACK_S) + 1f;
        }
    }

    /// <summary>
    /// One of the line-up's scale tweens (lobby.gd create_tween().tween_property(node, "scale", to, length)
    /// .set_trans(TRANS_BACK) with EASE_OUT or EASE_IN): from `From` to `To` over `Length` seconds. Step gives the value
    /// each frame; Running is false once it got there. A plain value: no allocation.
    /// </summary>
    public struct LineupTween
    {
        public float From, To;
        public double Length, Elapsed;
        public bool EaseIn, Running;

        /// <summary>Starts from `from` (the value now) to `to`.</summary>
        public void Start(float from, float to, double length, bool easeIn)
        {
            From = from;
            To = to;
            Length = length;
            Elapsed = 0.0;
            EaseIn = easeIn;
            Running = true;
        }

        /// <summary>The value after `delta` more seconds (the end value once there: Running false).</summary>
        public float Step(double delta)
        {
            if (!Running)
                return To;
            Elapsed += delta;
            if (Elapsed >= Length - 1e-9 || Length <= 0.0)       // (frames' sums of 1/60 s land a hair short)
            {
                Running = false;
                return To;
            }
            float k = (float)(Elapsed / Length);
            float e = EaseIn ? LineupRules.BackIn(k) : LineupRules.BackOut(k);
            return From + (To - From) * e;
        }
    }
}
