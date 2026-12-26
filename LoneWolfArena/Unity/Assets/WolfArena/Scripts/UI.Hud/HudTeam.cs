// HudTeam (hud lane): scripts/hud_team.gd (main), DUO / SQUAD on the match HUD. HUD.Bind makes it when the arena is a
// team arena with more than one player a team (Wanted); it draws on its own canvas between the minimap and the panels
// (Godot: the node moved under the panels) and is asked about a finger before the HUD (TouchRouter.AddFirst), never
// while the weapon pick or the scoreboard is open (they take the taps). It reads the team arena's API only
// (ITeamArenaView and ITeamFighterView: Scripts/Game/Contracts/HudTeamContracts.cs, the hud lane's contract for the
// team arena), so a stand-in arena drives it in the tests:
//  - the TEAM LIST under the minimap (the reference's place): a TEAM header, then a row per member in slot order (the
//    player too): a number box in the member's colour (SLOT_COLORS: 1 white, 2 lime, 3 blue, 4 dark teal), the name (the
//    player's light teal), the leader's flag (Leader) and a thin HP bar; KNOCKED: a red cross and the bleed-out bar (green
//    while a teammate revives them); OUT: grey; LEFT: grey with LEFT. No "+" rows: nobody can be invited into a
//    running match. It takes the first free place of: under the zone strip, right of the minimap, beside or under
//    HudNet's buttons (never on a button: PanelRect);
//  - ALLY SIGNS: over each standing teammate's head the name and under it the number in its colour with the metres; who is
//    out of view has the number and the metres at the screen's edge; enemies get no name tag (the reference shows none);
//  - KNOCKED-ALLY MARKERS: a raised hand over the water in a ring that runs out with the knock HP, with the seconds left, the
//    name, the number and the metres, pinned to the screen edge toward them when they are off screen or behind (EdgePoint).
//    No two of these signs lie on each other (Core.Rules TeamSigns);
//  - REVIVE beside FIRE while the arena has a revive candidate for the player (a tap: StartRevive; while reviving a
//    ring shows the progress and a second tap stops it: CancelRevive; moving or firing stops it too, the arena's
//    rule) and a REVIVING bar over the crosshair;
//  - the player's own KNOCKED overlay: BLEEDING OUT with the knock HP left, BEING REVIVED BY <NAME> with the progress;
//  - once out: SPECTATING <NAME> and NEXT (SpectateNext).
// Every touch target is at least UiKit.TOUCH_MIN (56) across. Per frame nothing is allocated: the names in capitals,
// the numbers and the bars' lines are made once and kept.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Net;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed class HudTeam : ITouchHandler
    {
        /// The members' colours by number, the lobby's (LineupRules.MATE_COLORS; ours, not hud_team.gd's): 1 white, 2 lime,
        /// 3 blue, 4 dark teal.
        public static readonly Color[] SLOT_COLORS = MakeSlots();
        /// A number on one of them.
        public static readonly Color SLOT_INK = new Color(0.02f, 0.035f, 0.04f);
        /// The leader's flag.
        public static readonly Color LEADER_FLAG = UiKit.ACCENT_LINE;
        public const double TAG_UP = 2.2;              // m over a standing teammate's feet: the tag
        public const double TAG_UP_KNOCKED = 0.9;      // ... over a knocked one: the marker
        public const double EDGE_MARGIN = 46.0;        // px a pinned marker keeps from the screen edge
        // (as tall as fits: two rows under the minimap end over SPRINT, four beside it over the bands of a round)
        public const double HEAD_H = 0.036;            // the TEAM header's height (screen heights)
        public const double ROW_H = 0.032;             // a member row's height
        const int NAME_FS_MIN = 8;                     // a long name is written smaller to fit, down to this size
        /// A knocked fighter's life, which runs out over BLEED_S: the rules' own numbers.
        public const double KNOCK_HP = TeamRules.KNOCK_HP;
        public const double BLEED_S = TeamRules.BLEED_S;
        /// The kind of the fingers it takes (the router's claim; Godot's _touch: index -> "revive" | "next").
        public const string KIND = "team";
        /// [sp-voice] The speaking indicators' frame takes at most this long (s; TalkVoice.Since's cap on the screens).
        public const double TALK_STEP_MAX = 0.1;

        static readonly double[] ReviveExtra = { 0.0, 0.6, 1.4 };
        static readonly double[] ReviveDeg = { -150.0, -165.0, -135.0, 180.0, -120.0, 165.0, -105.0, 150.0, -90.0 };
        static readonly double[] BarY = { 0.6, 0.53, 0.42, 0.66, 0.36 };
        /// The top of a knocked player's own bar (of the height): where his health line was, under the kill line.
        const double DOWN_Y = 0.852;
        /// Whom the player watches stands at the foot of the screen (its middle, of the height): his own buttons are away then, and the
        /// middle is the watched one's. Only where that is taken it goes up to one of the others.
        const double SPECTATE_Y = 0.915;
        static readonly double[] SpectateY = { 0.68, 0.63, 0.58, 0.53 };
        static readonly IReadOnlyList<IFighterView> NoMembers = Array.Empty<IFighterView>();
        static readonly string[] Metres = new string[1000];
        static readonly string[] Bleeds = new string[64];

        readonly HUD hud;
        readonly ITeamArenaView arena;
        Canvas2D canvas, list, over;                   // DrawHeads', and over it DrawList's and DrawOver's
        ICanvas2D measure;                             // what text widths are measured on: the canvas (a test's metrics)
        double time;
        double pressRevive, pressNext;                 // _pressed: seconds of press highlight
        readonly List<Row> pool = new List<Row>(4), rows = new List<Row>(4);
        readonly List<Rect> blocked = new List<Rect>(24), cands = new List<Rect>(32);
        readonly Dictionary<IFighterView, HUD.Upper> names = new Dictionary<IFighterView, HUD.Upper>();
        readonly Prefixed byName = new Prefixed("BY "), revivingName = new Prefixed("REVIVING ");
        readonly Vector2[] tri = new Vector2[3], flag = new Vector2[5];
        readonly TalkPulses talk = new TalkPulses();   // [sp-voice] the rows' speaking indicators (by player id)
        double talkTime = -1.0;                        // [sp-voice] `time` at the rows' last frame of them
        // [sp-voice] the players blocked on this phone, read once an id (BlockedHere)
        readonly Dictionary<string, bool> blockedIds = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// A row of the team list (team_rows' dictionary): its number, the member, the name (and in capitals), the player
        /// or not, the leader or not, "up" / "knocked" / "out" / "left", HP 0..1, the knock HP left 0..1 while knocked and
        /// the revive's progress 0..1 while revived (else -1).
        public sealed class Row
        {
            public int N;
            public IFighterView Fighter;
            public string Name = "", NameUpper = "";
            public bool Me, Leader;
            public string Status = "up";
            public double Hp, Bleed, Revive = -1.0;
            internal readonly CutText Cut = new CutText();   // the name as the list shows it where it is too wide
        }

        /// A text cut to a width, with an ellipsis at its end; made again only when the text, its size or the width changes.
        internal sealed class CutText
        {
            string src, dst = "";
            int size;
            double width;

            public string Of(HudTeam on, string s, int fontSize, double room)
            {
                if (ReferenceEquals(s, src) && fontSize == size && room == width)
                    return dst;
                src = s;
                size = fontSize;
                width = room;
                dst = s;
                for (int n = GStr.Length(s) - 1; n >= 0 && on.TextW(dst, fontSize) > room; n--)
                    dst = GStr.Left(s, n) + Canvas2D.ELLIPSIS;
                return dst;
            }
        }

        /// prefix + name in capitals, made again only when the name changes.
        sealed class Prefixed
        {
            readonly string prefix;
            string src, dst = "";

            public Prefixed(string prefix)
            {
                this.prefix = prefix;
            }

            public string Of(string s)
            {
                s ??= "";
                if (!ReferenceEquals(s, src))
                {
                    src = s;
                    dst = prefix + GStr.ToUpper(s);
                }
                return dst;
            }
        }

        /// attach(h, a): the layer of `h` for the team arena `a` (the HUD adds its element and its fingers).
        public HudTeam(HUD h, ITeamArenaView a)
        {
            hud = h;
            arena = a;
        }

        /// wanted(a): a HUD bound to `a` gets the team layer: a team arena with more than one player a team.
        public static bool Wanted(IArenaView a) => a is ITeamArenaView t && t.TeamSize > 1;

        /// Its element (an absolute full-screen canvas over the HUD and its minimap, under the panels) drawn with `fonts`: the
        /// tags over the heads move with the camera in every picture, the list and the rest hardly ever change: a canvas each.
        public VisualElement MakeElement(IUiFonts fonts)
        {
            canvas = Canvas2D.ForMatch(fonts, "Team", DrawHeads);
            canvas.Add(list = Canvas2D.ForMatch(fonts, "TeamList", DrawList));
            canvas.Add(over = Canvas2D.ForMatch(fonts, "TeamOver", DrawOver));
            measure = canvas;
            return canvas;
        }

        /// Its element (null until MakeElement).
        public VisualElement Element => canvas;

        /// What text widths are measured on without a canvas (the tests' metrics).
        public ICanvas2D Metrics
        {
            get => measure;
            set => measure = value;
        }

        public ITeamArenaView Arena => arena;

        Vector2 Size => hud.Size;

        // ------------------------------------------------------------------ the arena's read API

        /// player(): the player's fighter (null before the HUD has one).
        public IFighterView Player() => hud.Player?.Fighter;

        /// my_team()
        public int MyTeam() => arena.MyTeam;

        /// members(t): the fighters of team `t` in slot order.
        public IReadOnlyList<IFighterView> Members(int t) => arena.Members(t) ?? NoMembers;

        /// status(f): "up", "knocked", "out" or "left".
        public string Status(IFighterView f) => arena.StatusOf(f) ?? (f == null || !f.Alive ? "out" : Knocked(f) ? "knocked" : "up");

        /// badge(f): a teammate's number (1..team size, slot order; 0 for anyone else).
        public int Badge(IFighterView f)
        {
            IReadOnlyList<IFighterView> list = Members(MyTeam());
            for (int i = 0; i < list.Count; i++)
                if (list[i] == f)
                    return i + 1;
            return 0;
        }

        /// slot_color(n): the colour of member number `n` (1..4; grey for 0).
        public static Color SlotColor(int n) => n > 0 ? SLOT_COLORS[(n - 1) % SLOT_COLORS.Length] : HUD.OUT_GREY;

        /// The tone of it a name or a number is written in on the match's dark grounds: lighter, so that every one reads.
        public static Color SlotWord(int n) => UiColor.Lightened(SlotColor(n), 0.35f);

        static Color[] MakeSlots()
        {
            var colors = new Color[LineupRules.MATE_COLORS.Count];
            for (int i = 0; i < colors.Length; i++)
            {
                GColor c = LineupRules.MATE_COLORS[i];
                colors[i] = new Color(c.r, c.g, c.b);
            }
            return colors;
        }

        /// leader(): the player's team's leader (the flag in the list): the arena's team_leader() (null: no flag).
        public IFighterView Leader() => arena.TeamLeader(MyTeam());

        /// revive_progress(f): how far a revive of `f` has come (0..1), -1 when nobody revives them.
        public double ReviveProgress(IFighterView f) => arena.ReviveProgress(f);

        internal static bool Knocked(IFighterView f) => f is ITeamFighterView t && t.Knocked;

        internal static double KnockHp(IFighterView f) => f is ITeamFighterView t ? t.KnockHp : 0.0;

        /// fighter.reviving, null once that fighter is gone (is_instance_valid).
        static IFighterView RevivingOf(IFighterView f)
        {
            IFighterView r = f is ITeamFighterView t ? t.Reviving : null;
            return r is UnityEngine.Object o && o == null ? null : r;
        }

        /// team_rows(): the list's rows, the members of the player's team in slot order (made again each call; the rows
        /// are kept and reused).
        public IReadOnlyList<Row> TeamRows()
        {
            rows.Clear();
            IFighterView p = Player();
            IFighterView lead = Leader();
            IReadOnlyList<IFighterView> list = Members(MyTeam());
            for (int i = 0; i < list.Count; i++)
            {
                IFighterView f = list[i];
                if (f == null)
                    continue;
                if (pool.Count <= rows.Count)
                    pool.Add(new Row());
                Row r = pool[rows.Count];
                string st = Status(f);
                r.N = i + 1;
                r.Fighter = f;
                r.Name = f.DisplayName ?? "";
                r.NameUpper = NameOf(f);
                r.Me = f == p;
                r.Leader = f == lead;
                r.Status = st;
                r.Hp = st == "up" ? GMath.Clampf(HudFighters.Hp(f) / HudFighters.HpMax(f), 0.0, 1.0) : 0.0;
                r.Bleed = st == "knocked" ? GMath.Clampf(KnockHp(f) / KNOCK_HP, 0.0, 1.0) : 0.0;
                r.Revive = st == "knocked" ? ReviveProgress(f) : -1.0;
                rows.Add(r);
            }
            return rows;
        }

        /// revive_target(): the knocked teammate the REVIVE button would revive now (null: no button).
        public IFighterView ReviveTarget()
        {
            IFighterView p = Player();
            if (p == null || !p.Alive || Knocked(p) || hud.MatchOver)
                return null;
            return arena.ReviveCandidate(p);
        }

        /// reviving(): the teammate the player is reviving now (null: none).
        public IFighterView Reviving() => RevivingOf(Player());

        public bool ReviveShown() => ReviveTarget() != null || Reviving() != null;

        /// reviver_of(f): who is reviving `f` now (null: nobody).
        public IFighterView ReviverOf(IFighterView f)
        {
            IReadOnlyList<IFighterView> list = Members(f != null ? f.Team : MyTeam());
            for (int i = 0; i < list.Count; i++)
            {
                IFighterView m = list[i];
                if (m != null && m != f && RevivingOf(m) == f)
                    return m;
            }
            return null;
        }

        /// spectated(): whom the camera follows while the player is out: the arena's teammate, else the 1 vs 1's
        /// killer view (null: the player is not out, or nobody to follow yet).
        public IFighterView Spectated()
        {
            IFighterView p = Player();
            if (p == null || p.Alive)
                return null;
            IFighterView s = arena.Spectated();
            if (s != null)
                return s;
            return hud.Player.SpectatingNow();
        }

        // ------------------------------------------------------------------ geometry (static: the tests)

        /// edge_point(p, behind, vs, margin): a marker's place: `p` (the projected point) while it is on screen and in
        /// front, else pinned to the screen edge (keeping `margin`) in its direction from the centre (`edge` true); a
        /// point behind the camera projects mirrored, so its direction is turned round.
        public static Vector2 EdgePoint(Vector2 p, bool behind, Vector2 vs, double margin, out bool edge)
        {
            var mm = new Vector2((float)margin, (float)margin);
            var inner = new Rect(mm, Vector2.Max(vs - mm * 2f, Vector2.one));
            edge = false;
            if (!behind && inner.Contains(p))
                return p;
            edge = true;
            Vector2 c = vs * 0.5f;
            Vector2 d = p - c;
            if (behind)
            {
                d = -d;
                if (d.y < 0f && Math.Abs(d.y) > Math.Abs(d.x))
                    d.y = -d.y;          // straight behind: at the bottom edge (turn round), not the top
            }
            if (d.magnitude < 0.001f)
                d = new Vector2(0f, 1f);
            double k = Math.Min(inner.width * 0.5 / Math.Max(Math.Abs(d.x), 0.001), inner.height * 0.5 / Math.Max(Math.Abs(d.y), 0.001));
            return c + d * (float)k;
        }

        /// free_spot(cands, blocked): the first of `cands` that touches none of `blocked`; else the one that covers the
        /// least.
        public static Rect FreeSpot(IReadOnlyList<Rect> candidates, IReadOnlyList<Rect> blockedRects)
        {
            Rect best = candidates.Count > 0 ? candidates[0] : new Rect();
            double bestA = double.PositiveInfinity;
            for (int i = 0; i < candidates.Count; i++)
            {
                Rect r = candidates[i];
                double a = 0.0;
                for (int j = 0; j < blockedRects.Count; j++)
                    a += Overlap(r, blockedRects[j]);
                if (a <= 0.0)
                    return r;
                if (a < bestA)
                {
                    bestA = a;
                    best = r;
                }
            }
            return best;
        }

        /// r.intersection(b).get_area()
        static double Overlap(Rect a, Rect b)
        {
            double w = Math.Min(a.xMax, b.xMax) - Math.Max(a.xMin, b.xMin);
            double h = Math.Min(a.yMax, b.yMax) - Math.Max(a.yMin, b.yMin);
            return w > 0.0 && h > 0.0 ? w * h : 0.0;
        }

        // ------------------------------------------------------------------ places

        double U() => HudLayout.Unit(G(Size));

        /// blocked_rects(): the screen rects the team layer keeps clear of: every round button the HUD shows (at its
        /// touch size), the stick's home, the minimap with its strip, the weapon panel, the score bar, and HudNet's
        /// buttons, its ping chip and the strip right of the weapon panel at the top. Without `fight` only what is there out of the
        /// round: no stick, no gun and of the buttons the gear. The list is the layer's own, filled again each call.
        public IReadOnlyList<Rect> BlockedRects(bool fight = true)
        {
            blocked.Clear();
            if (hud.Layout.IsEmpty())
                return blocked;
            GVec2 vs = G(Size);
            for (int i = 0; i < HudLayout.ORDER.Count; i++)
            {
                string id = HudLayout.ORDER[i];
                GDict w = hud.Widget(id);
                switch (HudLayout.Kind(id))
                {
                    case "button":
                    {
                        if (id != "settings" && !(fight && hud.ButtonVisible(id)))
                            continue;
                        GVec2 c = HudLayout.Center(w, vs);
                        double r = HudLayout.TouchRadius(w, vs) * (id == "fire_r" ? 1.17 : 1.0);
                        blocked.Add(Rc(c.x - r, c.y - r, r * 2.0, r * 2.0));
                        break;
                    }
                    case "joy":
                    {
                        if (!fight)
                            continue;
                        GVec2 jc = HudLayout.Center(w, vs);
                        double jr = HudLayout.Radius(w, vs);
                        blocked.Add(Rc(jc.x - jr, jc.y - jr, jr * 2.0, jr * 2.0));
                        break;
                    }
                    case "square":
                    {
                        GRect2 mr = HudLayout.MinimapRect(w, vs);
                        double h = mr.size.y + mr.size.x * HudLayout.STRIP_H + 2.0;
                        if (hud.ShowFps)
                            h += 0.05 * U();
                        blocked.Add(Rc(mr.position.x, mr.position.y, mr.size.x, h));
                        break;
                    }
                }
            }
            Rect wp = WeaponRect();
            if (fight)
                blocked.Add(wp);
            blocked.Add(hud.ScoreRect());
            HudNet net = hud.Net;
            if (net != null)
            {
                WolfArena.Save.PingChip ping = net.PingBox();
                if (ping.Shown && net.PingShown())
                    blocked.Add(R(ping.Rect));     // the ping chip beside the gear (online)
                IReadOnlyList<HudNet.NetButton> cs = net.ButtonCenters();
                for (int i = 0; i < cs.Count; i++)
                    blocked.Add(new Rect(cs[i].C - new Vector2(HudNet.R, HudNet.R) * 1.15f, new Vector2(HudNet.R * 2.3f, HudNet.R * 2.3f + 22f)));
                double right = vs.x - HudLayout.Inset.y;
                blocked.Add(Rc(wp.xMax, 0.0, Math.Max(right - wp.xMax, 1.0), 96.0));
            }
            return blocked;
        }

        /// The weapon panel: its main slot merged with the three small ones.
        Rect WeaponRect()
        {
            GVec2 vs = G(Size);
            GDict w = hud.Widget("weapons");
            Rect wp = R(HudLayout.WeaponMain(w, vs));
            for (int i = 0; i < 3; i++)
                wp = Merge(wp, R(HudLayout.WeaponSlot(w, vs, i)));
            return wp;
        }

        /// panel_size(rows): the size of the team list with `n` members: as wide as the minimap over it (a little less,
        /// clear of SPRINT's touch area), the header and the rows.
        public Vector2 PanelSize(int n)
        {
            double u = U();
            double mw = !hud.Layout.IsEmpty() ? HudLayout.SizePx(hud.Widget("minimap"), G(Size)) : 0.27 * u;
            return new Vector2((float)Math.Max(mw * 0.88, 0.2 * u), (float)((HEAD_H + n * ROW_H + 0.004) * u));
        }

        /// panel_rect(): under the minimap first (the reference's place), lined up with its outer edge; else beside it, a little
        /// further away where the gear's or SPRINT's touch area reaches into that column.
        public Rect PanelRect()
        {
            Vector2 vs = Size;
            int n = Math.Max(Members(MyTeam()).Count, 1);
            Vector2 ps = PanelSize(n);
            Rect mr = R(HudLayout.MinimapRect(hud.Widget("minimap"), G(vs)));
            double stripEnd = mr.yMax + mr.width * HudLayout.STRIP_H + 4.0;
            if (hud.ShowFps)
                stripEnd += 0.05 * U();
            const double gap = 10.0;
            bool rightSide = mr.x < vs.x * 0.5;
            double xBeside = rightSide ? mr.xMax + gap : mr.x - gap - ps.x;
            BlockedRects();
            cands.Clear();
            cands.Add(new Rect(new Vector2(rightSide ? mr.x : mr.xMax - ps.x, (float)stripEnd), ps));
            cands.Add(new Rect(new Vector2((float)xBeside, mr.y), ps));
            HudNet net = hud.Net;
            if (net != null)
            {
                IReadOnlyList<HudNet.NetButton> cs = net.ButtonCenters();
                if (cs.Count > 0)
                {
                    var lo = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
                    var hi = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                    for (int i = 0; i < cs.Count; i++)
                    {
                        lo = Vector2.Min(lo, cs[i].C);
                        hi = Vector2.Max(hi, cs[i].C);
                    }
                    var nr = new Rect(lo - new Vector2(HudNet.R, HudNet.R) * 1.15f, hi - lo + new Vector2(HudNet.R * 2.3f, HudNet.R * 2.3f + 22f));
                    cands.Add(new Rect(new Vector2((float)(rightSide ? nr.xMax + gap : nr.x - gap - ps.x), mr.y), ps));
                    cands.Add(new Rect(new Vector2((float)xBeside, nr.yMax + 4f), ps));
                }
            }
            var clear = new Vector2((float)((rightSide ? 0.02 : -0.02) * U()), 0f);
            for (int i = 1, all = cands.Count; i < all; i++)
                cands.Add(new Rect(cands[i].position + clear, ps));
            return FreeSpot(cands, blocked);
        }

        /// revive_center(): the REVIVE button's centre: beside FIRE, on the first free spot round it (never on a button).
        public Vector2 ReviveCenter()
        {
            Vector2 vs = Size;
            GDict w = hud.Widget("fire_r");
            Vector2 fc = V(HudLayout.Center(w, G(vs)));
            double fr = HudLayout.Radius(w, G(vs)) * 1.17;
            double r = ReviveRadius();
            double u = U();
            BlockedRects();
            cands.Clear();
            for (int e = 0; e < ReviveExtra.Length; e++)
            {
                for (int k = 0; k < ReviveDeg.Length; k++)
                {
                    double a = GMath.DegToRad(ReviveDeg[k]);
                    Vector2 c = fc + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * (float)(fr + r * (1.25 + ReviveExtra[e]) + 6.0);
                    if (c.x < r || c.y < r || c.x > vs.x - r || c.y > vs.y - r)
                        continue;
                    cands.Add(Rc(c.x - r * 1.15, c.y - r * 1.15, r * 2.3, r * 2.3 + 0.03 * u));
                }
            }
            if (cands.Count == 0)
                return fc + new Vector2((float)(-fr - r * 1.3), (float)(-fr * 0.5));
            Rect spot = FreeSpot(cands, blocked);
            return spot.position + new Vector2((float)(r * 1.15), (float)(r * 1.15));
        }

        public double ReviveRadius() => Math.Max(0.05 * U(), UiKit.TOUCH_MIN * 0.5 + 4.0);

        /// spectate_rects(): SPECTATING <NAME> (plate) and NEXT (button; nothing wide where there is nobody else) side by side in the
        /// middle of the screen's foot, under the kill line; on a narrow screen beside the card of how the player fell.
        public void SpectateRects(out Rect plate, out Rect next)
        {
            Vector2 vs = Size;
            double u = U();
            IFighterView who = Spectated();
            string nm = who != null ? NameOf(who) : "PLAYER";
            double pw = Math.Max(TextW(nm, (int)(0.03 * u)), TextW("WATCHING", (int)(0.022 * u))) + 0.1 * u;
            double h = Math.Max(0.085 * u, UiKit.TOUCH_MIN);
            double gap = 0.02 * u, nw = NextShown() ? Math.Max(0.16 * u, UiKit.TOUCH_MIN * 2.0) : 0.0;
            double gw = nw > 0.0 ? pw + gap + nw : pw;
            BlockedRects(false);
            cands.Clear();
            cands.Add(Rc(vs.x * 0.5 - gw * 0.5, vs.y * SPECTATE_Y - h * 0.5, gw, h));
            if (measure != null)
            {
                Rect card = hud.FallCardRect(measure, vs, u, true);
                blocked.Add(card);
                cands.Add(Rc(Math.Min(card.xMax + gap, vs.x - gap - gw), vs.y * SPECTATE_Y - h * 0.5, gw, h));
            }
            for (int i = 0; i < SpectateY.Length; i++)
                cands.Add(Rc(vs.x * 0.5 - gw * 0.5, vs.y * SpectateY[i] - h * 0.5, gw, h));
            Rect g = FreeSpot(cands, blocked);
            plate = Rc(g.x, g.y, pw, h);
            next = Rc(g.x + gw - nw, g.y, nw, h);
        }

        /// NEXT, where it leads to somebody: another one of the team than the watched one stands.
        public bool NextShown()
        {
            IFighterView s = Spectated();
            if (s == null || s.Team != MyTeam() || hud.MatchOver)
                return false;
            IReadOnlyList<IFighterView> mates = Members(MyTeam());
            for (int i = 0; i < mates.Count; i++)
                if (mates[i] != null && mates[i] != s && Status(mates[i]) == "up")
                    return true;
            return false;
        }

        // ------------------------------------------------------------------ input

        // hud_team.gd _input's press: REVIVE or NEXT takes the finger (its drags and its lift then come here, unused).
        public bool TouchDown(int index, Vector2 position, ref TouchClaim claim)
        {
            if (hud.EditorMode || !hud.Visible || hud.Panels.Visible || !hud.IsProcessingInput() || hud.Net != null && hud.Net.Covered(position))
                return false;              // (the weapon pick, the scoreboard, the chat or the quick words over it take the taps)
            string id = ButtonAt(position);
            if (id == "")
                return false;
            claim.Kind = KIND;
            claim.Id = id;
            Press(id);
            return true;
        }

        public void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
        {
        }

        public void TouchUp(int index, bool canceled, TouchClaim claim)
        {
        }

        /// button_at(pos): "revive", "next" or "" under `pos`.
        public string ButtonAt(Vector2 pos)
        {
            if (ReviveShown() && Vector2.Distance(pos, ReviveCenter()) <= ReviveRadius() * 1.15)
                return "revive";
            if (NextShown())
            {
                SpectateRects(out _, out Rect next);
                if (Grow(next, 4f).Contains(pos))
                    return "next";
            }
            return "";
        }

        public void Press(string id)
        {
            if (id == "revive")
                pressRevive = HUD.PRESS_T;
            else
                pressNext = 0.16;
            HUD.Play("ui_click", -8.0);
            IFighterView p = Player();
            if (id == "revive")
            {
                if (Reviving() != null)
                {
                    arena.CancelRevive(p);
                }
                else
                {
                    IFighterView target = ReviveTarget();
                    if (target != null)
                    {
                        hud.ReleaseAll();          // standing still: the stick lets go
                        arena.StartRevive(p, target);
                    }
                }
            }
            else if (id == "next")
            {
                arena.SpectateNext();
            }
        }

        // ------------------------------------------------------------------ the frame

        /// _process: the clock of its pulses and the press highlights.
        public void Tick(double delta)
        {
            // (a drawing is asked for more than once in a picture and changes nothing: what the last one needed counts from here on)
            for (int k = 0; k < signN; k++)
                holds[signOf[k]].Took(signs[k].Row, time);
            signN = 0;
            time += delta;
            pressRevive = Math.Max(pressRevive - delta, 0.0);
            pressNext = Math.Max(pressNext - delta, 0.0);
        }

        /// Its canvases ask for a redraw (the HUD, in every frame: HUD.QueueRedraws).
        public void QueueRedraw()
        {
            canvas?.QueueRedraw();
            list?.QueueRedraw();
            over?.QueueRedraw();
        }

        public bool Pressed(string id) => (id == "revive" ? pressRevive : id == "next" ? pressNext : 0.0) > 0.0;

        // ------------------------------------------------------------------ drawing

        /// hud_team.gd _draw on `ci` (a test's RecordingCanvas): what its canvases show, one over the other.
        public void DrawOn(ICanvas2D ci)
        {
            DrawHeads(ci);
            DrawList(ci);
            DrawOver(ci);
        }

        /// The mates' signs alone (a test's canvas).
        public void DrawSignsOn(ICanvas2D ci) => DrawHeads(ci);

        bool Drawn(ICanvas2D ci)
        {
            measure = ci;
            return arena != null && !hud.Layout.IsEmpty() && !hud.EditorMode && Player() != null;
        }

        /// Over the teammates themselves: the tags of those who stand, the markers of the knocked ones.
        void DrawHeads(ICanvas2D ci)
        {
            if (!Drawn(ci) || hud.MatchOver)
                return;
            DrawSigns(ci, U());
        }

        void DrawList(ICanvas2D ci)
        {
            if (Drawn(ci) && hud.BreakStep() != "score")     // (the break's score has the screen for itself)
                DrawPanel(ci, U());
        }

        /// The player's own knock, REVIVE, SPECTATING.
        void DrawOver(ICanvas2D ci)
        {
            if (!Drawn(ci) || hud.MatchOver)
                return;
            Vector2 vs = Size;
            double u = U();
            DrawKnockedSelf(ci, vs, u);
            DrawReviving(ci, u);
            if (ReviveShown())
                DrawReviveButton(ci, u);
            DrawSpectating(ci, u);
        }

        /// A red cross (knocked).
        static void Cross(ICanvas2D ci, Vector2 c, double s, Color col)
        {
            double t = s * 0.34;
            ci.DrawRect(Rc(c.x - t * 0.5, c.y - s * 0.5, t, s), col);
            ci.DrawRect(Rc(c.x - s * 0.5, c.y - t * 0.5, s, t), col);
        }

        void DrawPanel(ICanvas2D ci, double u)
        {
            IReadOnlyList<Row> list = TeamRows();
            if (list.Count == 0)
                return;
            Rect pr = PanelRect();
            double hh = HEAD_H * u;
            double rh = ROW_H * u;
            // The header: a dark bar with a small flag and TEAM, a thin light teal line under it.
            Rect head = Rc(pr.x, pr.y, pr.width, hh);
            ci.DrawRect(head, A(HUD.PLATE_INK, HUD.PLATE));
            ci.DrawRect(Rc(head.x, head.yMax - 2.0, head.width, 2.0), A(HudDraw.YELLOW, 0.85));
            Flag(ci, P(head.x + 0.02 * u, head.center.y), 0.022 * u, Color.white);
            HudDraw.Text(ci, "TEAM", P(head.x + 0.042 * u, head.center.y), (int)(0.024 * u), Color.white, 0, 2, "bold");
            double y = head.yMax + 0.004 * u;
            int fs = (int)(0.02 * u);
            // [sp-voice, Unity only] the voice's frame for the rows' speaking indicators: the match's (the HUD's net
            // link's, as HudNet's; none in a match against bots); a teammate's voice id is the match's (ITeamVoiceIds: the
            // fighter views carry none); the frame's time at most TALK_STEP_MAX (a stall: the look goes on, no jump)
            IHudVoice voice = hud.NetLink?.Voice;
            var levels = voice as IVoiceLevels;
            var voiceIds = arena as ITeamVoiceIds;
            double talkDt = talkTime < 0.0 ? 0.0 : Math.Min(Math.Max(time - talkTime, 0.0), TALK_STEP_MAX);
            talkTime = time;
            bool calm = CalmMotion.Calm;
            for (int i = 0; i < list.Count; i++)
            {
                Row row = list[i];
                string st = row.Status;
                bool gone = st == "out" || st == "left";
                double cy = y + rh * 0.5;
                ci.DrawRect(Rc(pr.x, y, pr.width, rh - 2.0), A(HUD.PLATE_INK, HUD.PLATE));
                // The number box in the member's colour (grey once out).
                Rect box = Rc(pr.x + 0.004 * u, y + 0.003 * u, rh - 0.006 * u - 2.0, rh - 0.006 * u - 2.0);
                // [sp-voice] a member talking on voice: their number box and name buzz, sound rings round the box; a
                // teammate muted here (MUTE) or blocked: a small muted speaker on the box's corner, never the rings
                string talker = voice == null ? "" : row.Me ? HudNetRules.ME : VoiceIdOf(voiceIds, row.Fighter);
                bool mutedHere = talker != "" && !row.Me && ((levels != null && levels.MutedHere(talker)) || BlockedHere(talker));
                TalkPulse tp = null;
                if (voice != null && (row.Me || talker != ""))
                {
                    tp = talk.Step(talker, talkDt, levels, voice.Speaking(talker), row.Me && levels != null && levels.TalkHeld, mutedHere);
                    if (!tp.Active)
                        tp = null;
                }
                var buzz = Vector2.zero;
                if (tp != null)
                {
                    tp.Shake(calm, out double bx, out double by);
                    buzz = new Vector2((float)bx, (float)by);
                    TalkLook.Rings(ci, box.center, box.height * 0.5f, tp, calm, HudDraw.YELLOW);
                }
                Rect shown = new Rect(box.position + buzz, box.size);
                ci.DrawRect(shown, gone ? HUD.OUT_GREY : SlotColor(row.N));
                HudDraw.Text(ci, HUD.Num(row.N), shown.center + new Vector2(0f, 0.5f), (int)(box.height * 0.78), SLOT_INK, 1, 0, "number");
                if (mutedHere)
                    TalkLook.Muted(ci, new Vector2(box.xMax, box.yMin), box.height * 0.32f);
                double x = box.xMax + 0.008 * u;
                double flagW = row.Leader ? 0.026 * u : 0.0;
                double room = pr.xMax - x - 0.008 * u - flagW;
                Color nameCol = gone ? HUD.OUT_WORD : row.Me ? HudDraw.YELLOW : Color.white;
                string nm = row.NameUpper;
                string tag = st == "knocked" ? "KNOCKED" : st == "out" ? "OUT" : st == "left" ? "LEFT" : "";
                double tagW = tag != "" ? TextW(tag, (int)(fs * 0.85)) + 0.008 * u : 0.0;
                int nfs = fs;
                double nw = TextW(nm, nfs);
                if (nw > room - tagW)
                    nfs = Math.Max(NAME_FS_MIN, (int)(nfs * (room - tagW) / Math.Max(nw, 1.0)));
                if (nfs == NAME_FS_MIN)
                    nm = row.Cut.Of(this, nm, nfs, room - tagW);   // (Unity only: Godot's widest names go on under KNOCKED)
                HudDraw.Text(ci, nm, P(x, cy - rh * 0.12) + buzz, nfs, nameCol, 0, 2, "bold");
                if (tag != "")
                    HudDraw.Text(ci, tag, P(pr.xMax - 0.008 * u - flagW, cy - rh * 0.12), (int)(fs * 0.85),
                        st == "knocked" ? HUD.KNOCK_WORD : HUD.OUT_WORD, 2, 2, "bold");
                if (flagW > 0.0)
                    Flag(ci, P(pr.xMax - 0.008 * u - flagW * 0.5, cy), 0.02 * u, LEADER_FLAG);
                Rect bar = Rc(x, cy + rh * 0.24, room, Math.Max(2.0, 0.0045 * u));
                ci.DrawRect(bar, new Color(0f, 0f, 0f, 0.5f));
                if (st == "up")
                {
                    ci.DrawRect(Rc(bar.x, bar.y, bar.width * row.Hp, bar.height), row.Hp > 0.3 ? HudDraw.HP_WHITE : new Color(1.0f, 0.45f, 0.4f));
                }
                else if (st == "knocked")
                {
                    double rv = row.Revive;
                    if (rv >= 0.0)
                    {
                        ci.DrawRect(Rc(bar.x, bar.y, bar.width * rv, bar.height), HudDraw.HEAL_GREEN);
                    }
                    else
                    {
                        double pulse = 0.75 + 0.25 * Math.Sin(time * 7.0);
                        ci.DrawRect(Rc(bar.x, bar.y, bar.width * row.Bleed, bar.height), A(HUD.KNOCK_RED, pulse));
                    }
                    Cross(ci, box.max + new Vector2(-0.002f, -0.002f) * (float)u, 0.011 * u, rv >= 0.0 ? HudDraw.HEAL_GREEN : HUD.KNOCK_RED);
                }
                y += rh;
            }
        }

        /// A small flag (the leader's mark, the header's icon): a pole and a cloth with a notch, `s` px tall.
        void Flag(ICanvas2D ci, Vector2 c, double s, Color col)
        {
            double x0 = c.x - s * 0.38;
            double top = c.y - s * 0.5;
            ci.DrawRect(Rc(x0, top, Math.Max(1.5, s * 0.1), s), col);
            flag[0] = P(x0, top);
            flag[1] = P(x0 + s * 0.78, top);
            flag[2] = P(x0 + s * 0.6, top + s * 0.25);
            flag[3] = P(x0 + s * 0.78, top + s * 0.5);
            flag[4] = P(x0, top + s * 0.5);
            ci.DrawColoredPolygon(flag, col);
        }

        // The mates' signs, placed together so that none lies on another (Core.Rules TeamSigns): over a standing one his name, his
        // number and how far he is; on a knocked one the marker; at the screen's edge toward who is out of view.
        const int MOST = 8;
        const double TAG_BOX = 26.0 / 960.0, TAG_FS = 24.0 / 960.0, TAG_M_FS = 22.0 / 960.0, TAG_H = 0.031, TAG_PAD = 0.0055, TAG_TIP = 0.008;
        const double TAG_LIFT = 30.0 / 960.0, TAG_GAP = 8.0 / 960.0;
        /// How low a sign at the edge may stand (of the height): over the HP block.
        const double EDGE_LOW = 0.82;
        /// A knocked mate's ring, its line, the letters round it (of the unit).
        const double MARK_R = 28.0 / 960.0, MARK_LINE = 5.0 / 960.0, MARK_S_FS = 0.027, MARK_FS = 0.022, MARK_BOX = 0.0215;
        /// ... while he calls: how much it grows, how far the ring goes out.
        const double CALL_GROW = 0.2, CALL_WAVE = 34.0 / 960.0;

        readonly TeamSign[] signs = new TeamSign[MOST];
        readonly int[] signOf = new int[MOST], metres = { -1, -1, -1, -1, -1, -1, -1, -1 };
        readonly SignHold[] holds = new SignHold[MOST];
        readonly bool[] signEdge = new bool[MOST];
        readonly Vector2[] signAt = new Vector2[MOST];
        readonly SignBox[] taken = new SignBox[4];
        int signN;

        void PlaceSigns(ICanvas2D ci, double u)
        {
            signN = 0;
            IFighterView p = Player();
            Camera cam = hud.Player?.Camera;
            if (cam == null || !cam.isActiveAndEnabled)
                return;
            Vector2 vs = Size;
            bool names = hud.SettingOn("team_names", true);      // (HIDE: the marker of a knocked one stays: he needs help)
            GRect2 m = HudLayout.MinimapRect(hud.Widget("minimap"), G(vs));
            double grow = 0.008 * u;
            taken[0] = BoxOf(Rc(m.position.x, m.position.y, m.size.x, m.size.y + m.size.x * HudLayout.STRIP_H + 4.0), grow);
            taken[1] = BoxOf(PanelRect(), grow);
            taken[2] = BoxOf(HUD.ScoreStrip(vs, u), grow);
            taken[3] = BoxOf(WeaponRect(), grow);
            IFighterView watched = Spectated();
            IReadOnlyList<IFighterView> list = Members(MyTeam());
            Vector3 from = p.Alive ? p.Position : cam.transform.position;
            for (int i = 0; i < list.Count && i < MOST; i++)
            {
                IFighterView f = list[i];
                string st = f == null || f == p ? "" : Status(f);
                bool down = st == "knocked";
                if (!down && (st != "up" || f == watched || !names))      // (who is watched is named by SPECTATING)
                {
                    metres[i] = -1;
                    holds[i].Clear();
                    continue;
                }
                Vector3 w = f.Position + Vector3.up * (float)(down ? TAG_UP_KNOCKED : TAG_UP);
                Vector2 at = EdgePoint(HUD.Project(cam, w, vs.y), HUD.Behind(cam, w), vs, EDGE_MARGIN, out bool edge);
                if (edge)
                    at.y = Math.Min(at.y, (float)(vs.y * EDGE_LOW));
                double dist = Vector3.Distance(from, f.Position);
                metres[i] = TeamSigns.Metres(metres[i], dist);
                dist = holds[i].Metres(dist);
                var s = new TeamSign { X = at.x, Metres = dist, Row = holds[i].Row };
                if (down)
                {
                    s.Fixed = true;
                    s.W = MARK_R * 2.4 * u;
                    s.H = (MARK_R * 2.0 + 0.09) * u;
                    s.Foot = at.y + (MARK_R + 0.055) * u;
                }
                else
                {
                    double k = TeamSigns.Size(dist);
                    s.H = TAG_H * u * k;
                    s.W = (TAG_BOX + TAG_PAD * 3.0) * u * k + HudDraw.TextWidth(ci, MetresText(metres[i]), (int)(TAG_M_FS * u * k), "semi");
                    s.Named = !edge && dist >= TeamSigns.NEAR_M;
                    s.NameW = s.Named ? TextW(NameOf(f), (int)(TAG_FS * u * k)) : 0.0;
                    s.NameH = TAG_FS * u * k * 1.1;
                    s.Foot = edge ? at.y + s.H * 0.5 : at.y - TAG_TIP * u;
                    if (edge)
                        TeamSigns.SlideClear(ref s, taken, taken.Length, vs.y * EDGE_LOW);
                    else if (s.Plate.Touches(taken[0]) || s.Plate.Touches(taken[1]) || s.Plate.Touches(taken[2]) || s.Plate.Touches(taken[3]))
                        continue;                      // (he stands behind the map, the list, the score or the gun)
                }
                signs[signN] = s;
                signOf[signN] = i;
                signEdge[signN] = edge;
                signAt[signN] = at;
                signN++;
            }
            TeamSigns.Settle(signs, signN, TAG_LIFT * u, TAG_GAP * u);
        }

        static SignBox BoxOf(Rect r, double grow) => new SignBox(r.x - grow, r.y - grow, r.xMax + grow, r.yMax + grow);

        void DrawSigns(ICanvas2D ci, double u)
        {
            PlaceSigns(ci, u);
            IReadOnlyList<IFighterView> list = Members(MyTeam());
            for (int k = 0; k < signN; k++)
            {
                if (signs[k].Fixed)
                    DrawMarker(ci, u, list[signOf[k]], signOf[k], signAt[k], signEdge[k]);
                else
                    DrawTag(ci, u, signs[k], list[signOf[k]], signOf[k], signAt[k], signEdge[k]);
            }
        }

        /// A standing mate: over his head his name, under it a small dark plate with his number in its colour and the metres; at
        /// the screen's edge the plate alone, with a tip toward him.
        void DrawTag(ICanvas2D ci, double u, in TeamSign s, IFighterView f, int i, Vector2 at, bool edge)
        {
            SignBox all = s.All, b = s.Plate;
            if (hud.OnWords(Rc(all.X0, all.Y0, all.X1 - all.X0, all.Y1 - all.Y0)))
                return;                                // (the match's words are read first)
            Vector2 mid = Size * 0.5f;
            double k = TeamSigns.Size(s.Metres), a = edge ? 0.85 : TeamSigns.Fade(s.X - mid.x, (b.Y0 + b.Y1) * 0.5 - mid.y, u);
            Color slot = A(SlotColor(i + 1), a), ink = A(UiKit.INK, 0.7 * a);
            ci.DrawRect(Rc(b.X0, b.Y0, s.W, s.H), ink);
            double d = TAG_BOX * u * k, y = (b.Y0 + b.Y1) * 0.5, pad = TAG_PAD * u * k;
            Rect box = Rc(b.X0 + (s.H - d) * 0.5, y - d * 0.5, d, d);
            ci.DrawRect(box, slot);
            HudDraw.Text(ci, HUD.Num(i + 1), box.center, (int)(d * 0.8), A(SLOT_INK, a), 1, 0, "number");
            HudDraw.Text(ci, MetresText(metres[i]), P(box.xMax + pad, y), (int)(TAG_M_FS * u * k), A(UiKit.TEXT, a), 0, 1, "semi");
            Tip(ci, edge, at, s.X, edge ? y : b.Y1, u, slot, edge ? s.W * 0.5 : 0.0);
            if (s.Named)
                HudDraw.Text(ci, NameOf(f), P(s.X, b.Y0 - s.NameH * 0.5), (int)(TAG_FS * u * k), A(UiKit.TEXT, a), 1, 3, "bold");
        }

        /// A sign's small tip: down at who stands under it, at the screen's edge outwards.
        void Tip(ICanvas2D ci, bool edge, Vector2 at, double x, double y, double u, Color col, double half)
        {
            double h = TAG_TIP * u;
            if (!edge)
            {
                tri[0] = P(x - h * 0.8, y);
                tri[1] = P(x + h * 0.8, y);
                tri[2] = P(x, y + h);
            }
            else
            {
                Vector2 d = (at - Size * 0.5f).normalized;
                bool flat = Math.Abs(d.x) > Math.Abs(d.y);
                var way = flat ? new Vector2(Math.Sign(d.x), 0f) : new Vector2(0f, Math.Sign(d.y));
                Vector2 c = P(x, y) + way * (float)(flat ? half : TAG_H * u * 0.5);
                var o = new Vector2(way.y, -way.x);
                tri[0] = c + way * (float)(h * 1.2);
                tri[1] = c + o * (float)(h * 0.8);
                tri[2] = c - o * (float)(h * 0.8);
            }
            ci.DrawColoredPolygon(tri, col);
        }

        /// A knocked mate: a raised hand over the water in a ring that runs out with his life, over it the seconds he has left (the
        /// waves where he lies in the flood: it goes faster there than any number says), under it his name, his number and how far he
        /// is. While he is helped the ring is green and fills, the seconds are the help's, and the helper's number stands beside it.
        void DrawMarker(ICanvas2D ci, double u, IFighterView f, int i, Vector2 c, bool edge)
        {
            double r = MARK_R * u, line = MARK_LINE * u, rv = ReviveProgress(f);
            bool helped = rv >= 0.0;
            Color col = helped ? HudDraw.HEAL_GREEN : UiKit.DANGER;
            double life = GMath.Clampf(Math.Ceiling(KnockHp(f)) / TeamRules.KNOCK_HP, 0.0, 1.0);
            // (he calls: the sign grows at each beat, and a ring goes out from it)
            double beat = hud.Net != null ? hud.Net.CallBeat(i + 1) : -1.0, big = r;
            if (beat >= 0.0)
            {
                big = r * (1.0 + CALL_GROW * (1.0 - beat));
                HudDraw.Ring(ci, c, big + line + CALL_WAVE * u * beat, A(UiKit.ACCENT_LINE, 1.0 - beat), line);
            }
            HudDraw.Disk(ci, c, big + line, A(UiKit.INK, 0.75));
            HudDraw.Ring(ci, c, big, A(UiKit.TEXT, 0.2), line);
            HudDraw.Ring(ci, c, big, col, line, helped ? GMath.Clampf(rv, 0.0, 1.0) : life);
            Hand(ci, c, big, UiKit.TEXT, helped ? col : UiKit.ACCENT_LINE);
            int left = (int)GMath.Ceili(helped ? (1.0 - rv) * TeamRules.REVIVE_S : life * TeamRules.BLEED_S);
            if (!helped && hud.FloodAt(f.Position))
                HudDraw.Icon(ci, HudDraw.Tex("v_zone"), P(c.x, c.y - r - 0.022 * u), P(MARK_S_FS * 1.3 * u, MARK_S_FS * 1.3 * u), UiKit.TEXT);
            else
                HudDraw.Text(ci, HUD.Num(Math.Max(left, 0)), P(c.x, c.y - r - 0.019 * u), (int)(MARK_S_FS * u), helped ? col : UiKit.TEXT, 1, 3, "number");
            if (edge)
            {
                Vector2 d = (c - Size * 0.5f).normalized;
                var o = new Vector2(d.y, -d.x);           // Vector2.orthogonal()
                tri[0] = c + d * (float)(r * 1.75);
                tri[1] = c + d * (float)(r * 1.3) + o * (float)(r * 0.4);
                tri[2] = c + d * (float)(r * 1.3) - o * (float)(r * 0.4);
                ci.DrawColoredPolygon(tri, col);
            }
            double y = c.y + r + 0.016 * u;
            if (!edge)
            {
                HudDraw.Text(ci, NameOf(f), P(c.x, y), (int)(MARK_FS * u), UiKit.TEXT, 1, 3, "bold");
                y += 0.024 * u;
            }
            string far = MetresText(metres[i]);
            double wide = MARK_BOX * u + 0.005 * u + HudDraw.TextWidth(ci, far, (int)(MARK_FS * u), "semi");
            NumberBox(ci, i + 1, P(c.x - wide * 0.5 + MARK_BOX * 0.5 * u, y), MARK_BOX * u);
            HudDraw.Text(ci, far, P(c.x - wide * 0.5 + MARK_BOX * u + 0.005 * u, y), (int)(MARK_FS * u), UiKit.TEXT, 0, 3, "semi");
            if (!helped)
                return;
            IFighterView by = ReviverOf(f);
            if (by != null)
                NumberBox(ci, Badge(by), P(c.x + r * 1.2, c.y - r * 1.0), MARK_BOX * u);
        }

        /// Member `n`'s number on a box in his colour, `d` high, its middle at `c`.
        internal static void NumberBox(ICanvas2D ci, int n, Vector2 c, double d, double a = 1.0)
        {
            ci.DrawRect(Rc(c.x - d * 0.5 - 1.0, c.y - d * 0.5 - 1.0, d + 2.0, d + 2.0), new Color(0f, 0f, 0f, (float)(0.55 * a)));
            ci.DrawRect(Rc(c.x - d * 0.5, c.y - d * 0.5, d, d), A(SlotColor(n), a));
            HudDraw.Text(ci, HUD.Num(n), c, (int)(d * 0.8), A(SLOT_INK, a), 1, 0, "number");
        }

        /// The sign for a man who is down: a raised hand over a line of water, in a ring of radius `r`.
        internal void Hand(ICanvas2D ci, Vector2 c, double r, Color col, Color water)
        {
            ci.DrawLine(P(c.x, c.y + r * 0.34), P(c.x, c.y), col, (float)(r * 0.26), true);
            ci.DrawRect(Rc(c.x - r * 0.25, c.y - r * 0.2, r * 0.5, r * 0.32), col);
            for (int k = 0; k < 4; k++)
            {
                double x = c.x + r * (-0.195 + 0.13 * k), tall = k == 0 || k == 3 ? 0.5 : 0.62;
                ci.DrawLine(P(x, c.y - r * 0.15), P(x, c.y - r * tall), col, (float)(r * 0.1), true);
            }
            ci.DrawLine(P(c.x + r * 0.2, c.y + r * 0.02), P(c.x + r * 0.4, c.y - r * 0.2), col, (float)(r * 0.11), true);
            for (int k = 0; k < 5; k++)
                flag[k] = P(c.x + r * (-0.56 + 0.28 * k), c.y + r * (k % 2 == 0 ? 0.46 : 0.6));
            ci.DrawPolyline(flag, water, (float)(r * 0.11), true);
        }

        void DrawReviveButton(ICanvas2D ci, double u)
        {
            Vector2 c = ReviveCenter();
            double r = ReviveRadius();
            IFighterView rv = Reviving();
            bool on = rv != null;
            // (the HUD's button language: a charcoal disc without a bright rim; green while it revives)
            double press = HUD.PressLook(pressRevive);
            HudDraw.Ground(ci, c, r, A(HudDraw.BTN_BG, HUD.PLATE), 1.0, press);
            if (on)
                HudDraw.Ring(ci, c, r - 1.0, A(HudDraw.HEAL_GREEN, 0.95), 2.0);
            double s = r * 0.62;
            double t = s * 0.32;
            Color ink = HudDraw.Under(!on ? HudDraw.HEAL_GREEN : Color.white, press);
            ci.DrawRect(Rc(c.x - t * 0.5, c.y - s * 0.5 - r * 0.12, t, s), ink);
            ci.DrawRect(Rc(c.x - s * 0.5, c.y - t * 0.5 - r * 0.12, s, t), ink);
            HudDraw.Text(ci, on ? "STOP" : "REVIVE", c + new Vector2(0f, (float)(r * 0.52)), (int)(0.021 * u), HudDraw.Under(Color.white, press), 1,
                press < 0.5 ? 2 : 0, "bold");
            if (on)
            {
                HudDraw.Ring(ci, c, r + 4.0, new Color(0f, 0f, 0f, 0.5f), 6.0);
                HudDraw.Ring(ci, c, r + 4.0, HudDraw.HEAL_GREEN, 4.0, GMath.Clampf(ReviveProgress(rv), 0.0, 1.0));
            }
            else
            {
                IFighterView tg = ReviveTarget();
                if (tg != null)
                {
                    string nm = NameOf(tg);
                    int nfs = (int)(0.019 * u);
                    hud.WordPlate(ci, c.x, TextW(nm, nfs) * 0.5 + 0.004 * u, c.y + r + 0.009 * u, 0.026 * u, 0.01 * u, HUD.PLATE);
                    HudDraw.Text(ci, nm, c + new Vector2(0f, (float)(r + 0.022 * u)), nfs, HUD.BLUE_TEXT, 1, 3, "bold");
                }
            }
        }

        /// bar_rect(title): the plate of a progress bar (REVIVING, BLEEDING OUT, BEING REVIVED) titled `title`: centred,
        /// on the first height clear of the controls and of REVIVE. The knocked player's own is all he has of a life: it takes the
        /// health line's place at the foot of the screen, and lies neither on him nor on who comes.
        public Rect BarRect(string title)
        {
            Vector2 vs = Size;
            double u = U();
            double tw = Math.Max(TextW(title, (int)(0.032 * u)), 0.3 * u) + 0.06 * u;
            double h = 0.115 * u;
            bool revive = ReviveShown();
            Rect rr = default;
            if (revive)
            {
                Vector2 rc = ReviveCenter();
                double r = ReviveRadius() * 1.15;
                rr = Rc(rc.x - r, rc.y - r, r * 2.0, r * 2.0);
            }
            BlockedRects();
            if (revive)
                blocked.Add(rr);
            cands.Clear();
            IFighterView p = Player();
            if (p != null && p.Alive && Knocked(p))
                cands.Add(Rc(vs.x * 0.5 - tw * 0.5, vs.y * DOWN_Y, tw, h));
            for (int i = 0; i < BarY.Length; i++)
                cands.Add(Rc(vs.x * 0.5 - tw * 0.5, vs.y * BarY[i] - 0.05 * u, tw, h));
            return FreeSpot(cands, blocked);
        }

        /// A progress bar with a title over it, near the crosshair (BarRect).
        void Bar(ICanvas2D ci, double u, string title, Color titleCol, double frac, Color col, string sub = "")
        {
            Rect pr = BarRect(title);
            double w = 0.3 * u;
            Vector2 c = P(pr.center.x, pr.y + 0.05 * u);
            Rect bar = Rc(c.x - w * 0.5, c.y, w, Math.Max(6.0, 0.012 * u));
            hud.WordPlate(ci, pr.center.x, pr.width * 0.5 - 0.025 * u, pr.y, pr.height, 0.025 * u, HUD.PLATE);
            HudDraw.Text(ci, title, P(c.x, c.y - 0.022 * u), (int)(0.032 * u), titleCol, 1, 3, "bold");
            ci.DrawRect(Grow(bar, 1f), new Color(0f, 0f, 0f, 0.6f));
            ci.DrawRect(Rc(bar.x, bar.y, bar.width * GMath.Clampf(frac, 0.0, 1.0), bar.height), col);
            if (sub != "")
                HudDraw.Text(ci, sub, P(c.x, bar.yMax + 0.02 * u), (int)(0.022 * u), new Color(1f, 1f, 1f, 0.9f), 1, 2, "bold");
        }

        const double DOWN_BEAT_S = 1.0;                // the edge beats so long after the knock

        /// The player's own KNOCKED overlay: a red edge, BLEEDING OUT (knock HP left, seconds) or BEING REVIVED BY
        /// <NAME> with the revive's progress. In the flood it runs out several times as fast, and faster the longer he lies there: no
        /// seconds then, but why, and where to go.
        void DrawKnockedSelf(ICanvas2D ci, Vector2 vs, double u)
        {
            IFighterView p = Player();
            if (p == null || !p.Alive || !Knocked(p))
                return;
            // One soft edge, a tenth of the height deep: it beats once as he goes down, then it stands still and he sees the fight.
            double t = hud.DownFor, a = t < DOWN_BEAT_S ? 0.12 + 0.04 * Math.Sin(t * 4.0) : 0.08;
            hud.EdgeGlow(ci, vs, A(UiKit.DANGER, a), vs.y * 0.10);
            double rv = ReviveProgress(p);
            if (rv >= 0.0)
            {
                IFighterView who = ReviverOf(p);
                Bar(ci, u, "BEING REVIVED", HudDraw.HEAL_GREEN, rv, HudDraw.HEAL_GREEN, who != null ? byName.Of(who.DisplayName) : "");
            }
            else
            {
                double frac = GMath.Clampf(KnockHp(p) / KNOCK_HP, 0.0, 1.0);
                bool flood = hud.FloodAt(p.Position);
                Bar(ci, u, flood ? "THE FLOOD DRAINS YOU" : "BLEEDING OUT", HUD.KNOCK_WORD, frac, A(HUD.KNOCK_RED, 0.8 + 0.2 * Math.Sin(time * 7.0)),
                    flood ? "CRAWL TO DRY GROUND" : BleedText((int)GMath.Ceili(frac * BLEED_S)));
            }
        }

        /// The player reviving a teammate: REVIVING <NAME> with the progress.
        void DrawReviving(ICanvas2D ci, double u)
        {
            IFighterView rv = Reviving();
            if (rv == null)
                return;
            Bar(ci, u, revivingName.Of(rv.DisplayName), HudDraw.HEAL_GREEN, Math.Max(ReviveProgress(rv), 0.0), HudDraw.HEAL_GREEN, "STAY STILL");
        }

        void DrawSpectating(ICanvas2D ci, double u)
        {
            IFighterView who = Spectated();
            if (who == null)
                return;
            SpectateRects(out Rect plate, out Rect nr);
            hud.WordPlate(ci, plate.center.x, plate.width * 0.5 - 0.04 * u, plate.y, plate.height, 0.04 * u, HUD.PLATE);
            bool ally = who.Team == MyTeam() && who.Team >= 0;
            HudDraw.Text(ci, "WATCHING", P(plate.center.x, plate.y + plate.height * 0.3), (int)(0.022 * u), HudDraw.YELLOW, 1, 2, "bold");
            HudDraw.Text(ci, NameOf(who), P(plate.center.x, plate.y + plate.height * 0.68), (int)(0.03 * u),
                ally ? HUD.BLUE_TEXT : HUD.ORANGE_TEXT, 1, 2, "bold");
            if (!NextShown())
                return;
            ci.DrawRect(nr, A(pressNext > 0.0 ? UiColor.Lerp(HUD.PLATE_INK, Color.white, 0.14f) : HUD.PLATE_INK, HUD.PLATE));
            ci.DrawRect(nr, new Color(1f, 1f, 1f, 0.45f), false, 1.5f);
            HudDraw.Text(ci, "NEXT", nr.center + new Vector2((float)(-0.012 * u), 0f), (int)(0.03 * u), Color.white, 1, 2, "bold");
            double ax = nr.xMax - 0.03 * u;
            double ay = nr.center.y;
            tri[0] = P(ax - 0.008 * u, ay - 0.014 * u);
            tri[1] = P(ax + 0.008 * u, ay);
            tri[2] = P(ax - 0.008 * u, ay + 0.014 * u);
            ci.DrawColoredPolygon(tri, HudDraw.YELLOW);
        }

        // ------------------------------------------------------------------ helpers

        /// display_name.to_upper(), made once a fighter (again only when the name changes).
        string NameOf(IFighterView f)
        {
            if (f == null)
                return "";
            if (!names.TryGetValue(f, out HUD.Upper up))
            {
                up = new HUD.Upper();
                names[f] = up;
            }
            return up.Of(f.DisplayName);
        }

        /// [sp-voice] The voice's id of a teammate's row (not this phone's own): the arena's (ITeamVoiceIds: online, the
        /// player id the match heard on the seat), else the fighter's own PlayerId (a view that carries one); "" when
        /// neither knows it (a bot, a seat not heard yet).
        static string VoiceIdOf(ITeamVoiceIds ids, IFighterView f)
        {
            if (f == null)
                return "";
            string id = ids != null ? ids.VoiceIdOf(f) ?? "" : "";
            return id.Length > 0 ? id : f.PlayerId ?? "";
        }

        /// [sp-voice] A player blocked on this phone (game.gd is_blocked: their voice never plays, a muted speaker shows
        /// on their row), read once an id: nothing blocks a player during a match, and the read walks the profile's list.
        bool BlockedHere(string id)
        {
            if (!blockedIds.TryGetValue(id, out bool blocked))
            {
                GameState g = hud.Game;
                blocked = g != null && g.IsBlocked(id);
                blockedIds[id] = blocked;
            }
            return blocked;
        }

        /// HudDraw.text_width(t, size, "bold") on the canvas (half an em a letter before there is one).
        double TextW(string t, int size) =>
            measure != null ? HudDraw.TextWidth(measure, t, size, "bold") : 0.5 * size * (t ?? "").Length;

        /// "%d M" % n
        static string MetresText(int n)
        {
            if (n < 0 || n >= Metres.Length)
                return HUD.Num(n) + " M";
            return Metres[n] ??= HUD.Num(n) + " M";
        }

        /// "%d s  ·  CRAWL TO A TEAMMATE" % n
        static string BleedText(int n)
        {
            if (n < 0 || n >= Bleeds.Length)
                return HUD.Num(n) + " s  ·  CRAWL TO A TEAMMATE";
            return Bleeds[n] ??= HUD.Num(n) + " s  ·  CRAWL TO A TEAMMATE";
        }

        static GVec2 G(Vector2 v) => new GVec2(v.x, v.y);

        static Vector2 V(GVec2 g) => new Vector2(g.x, g.y);

        static Vector2 P(double x, double y) => new Vector2((float)x, (float)y);

        static Rect Rc(double x, double y, double w, double h) => new Rect((float)x, (float)y, (float)w, (float)h);

        static Rect R(GRect2 r) => new Rect(r.position.x, r.position.y, r.size.x, r.size.y);

        /// Rect2.grow(by)
        static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

        /// Rect2.merge(b)
        static Rect Merge(Rect a, Rect b) =>
            Rect.MinMaxRect(Math.Min(a.xMin, b.xMin), Math.Min(a.yMin, b.yMin), Math.Max(a.xMax, b.xMax), Math.Max(a.yMax, b.yMax));

        static Color A(Color c, double a) => new Color(c.r, c.g, c.b, (float)a);
    }
}
