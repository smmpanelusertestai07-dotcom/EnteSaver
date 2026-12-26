// HUD's match-flow drawing (hud.gd main: _draw_prep, _draw_spectating, _draw_eliminated_by, death_card_rect, _fit_fs,
// _draw_round_banner, _draw_round_band, _draw_break, _draw_match_result, _draw_victory_word, _draw_victory_top,
// _draw_result_band, _draw_break_score, split_band_rect, _draw_split_score, _draw_sparks, _their_name,
// _draw_kill_banner, _draw_knock_banner, _draw_out_banner, _draw_center_text, _draw_team_matchup,
// team_matchup_lines). DUO / SQUAD's SPECTATING card is the team layer's (HudTeam). Where each stands, and the dark plate under
// its words, are the Unity game's own (Tools/ported_from/cross.txt, HudWordsTests).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        static readonly string[] RoundTexts = new string[100];
        static readonly string[] TimesTexts = new string[100];
        static readonly string[] KitIcons = { "v_wall", "item_grenade", "v_medkit" };
        static readonly string[] KitKeys = { "walls", "frags", "medkits" };
        readonly TextPart[] matchup = new TextPart[3];
        readonly TextPart[] elimParts = new TextPart[2];
        readonly TextPart[] dmgParts = new TextPart[2];
        readonly Vector2[] diamond = new Vector2[5];
        readonly Upper specName = new Upper(), mineName = new Upper(), theirName = new Upper(), elimName = new Upper(), knockName = new Upper();

        /// A name in capitals, made again only when the name changes (GStr.ToUpper: Godot's own tables).
        internal sealed class Upper
        {
            string src, dst = "";

            public string Of(string s)
            {
                s ??= "";
                if (!ReferenceEquals(s, src))
                {
                    src = s;
                    dst = GStr.ToUpper(s);
                }
                return dst;
            }
        }

        /// "ROUND %d" % n
        static string RoundText(int n)
        {
            if (n < 0 || n >= RoundTexts.Length)
                return "ROUND " + GV.Str(n);
            return RoundTexts[n] ??= "ROUND " + GV.Str(n);
        }

        /// "x%d" % n
        static string TimesText(int n)
        {
            if (n < 0 || n >= TimesTexts.Length)
                return "x" + GV.Str(n);
            return TimesTexts[n] ??= "x" + GV.Str(n);
        }

        string PlayerName() => player?.Fighter?.DisplayName ?? "";

        /// A dark plate that is whole under its words, `half` to each side of `cx`, and fades out over `fade` beyond them
        /// (HudDraw.Plate is dark in its middle only: a name's first and last letters stood on the hall). `fill`: a plate in a
        /// colour that says something by itself.
        internal void WordPlate(ICanvas2D ci, double cx, double half, double y, double h, double fade, double alpha, Color? fill = null)
        {
            Said(Rc(cx - half, y, half * 2.0, h));
            Color ink = A(fill ?? PLATE_INK, alpha), none = A(ink, 0.0);
            ci.DrawRect(Rc(cx - half, y, half * 2.0, h), ink);
            Quad(ci, P(cx - half - fade, y), P(cx - half, y), P(cx - half, y + h), P(cx - half - fade, y + h), none, ink, ink, none);
            Quad(ci, P(cx + half, y), P(cx + half + fade, y), P(cx + half + fade, y + h), P(cx + half, y + h), ink, none, none, ink);
        }

        /// The plate's ink and how much of the hall it holds back: as the score strip's (the world comes through as light, a
        /// thinner one is grey before a bright wall and its words are gone).
        public static readonly Color PLATE_INK = new Color(0.03f, 0.04f, 0.06f);
        public const double PLATE = 0.93;

        // Where the words over the middle stand (DrawOver): a mate's name over his head and "... RECONNECTING" give way to them.
        readonly Rect[] said = new Rect[12];
        int saidN;
        bool saying;

        void Said(Rect r)
        {
            if (saying && saidN < said.Length)
                said[saidN++] = r;
        }

        /// Whether `r` reaches into the words over the middle: a round's band, the prep, a kill's badge, the centre text.
        public bool OnWords(Rect r)
        {
            for (int i = 0; i < saidN; i++)
                if (said[i].Overlaps(r))
                    return true;
            return false;
        }

        /// The words before a round begin at PREP_TOP of the height (under the chat's three rows), a line each PREP_LINE of u;
        /// what they leave of the width at 16:9 is the voice's column with MUTE and the gun's panel.
        const double PREP_TOP = 0.14, PREP_LINE = 0.0335, PREP_SIDES = 0.98;

        /// The phase before a round with the pick panel closed, one block between the score strip and the crosshair: who
        /// against whom and the round's gun on one plate, then PREPARE and the seconds left. While an online match waits for its
        /// players there are no seconds yet: the arena's word alone (IArenaView.PickNote: WAITING FOR ...).
        void DrawPrep(ICanvas2D ci, Vector2 vs, double u)
        {
            if (arena == null || editorMode || arena.Phase != 0 || panels.PickOpen)
                return;
            double left = Math.Max(arena.PrepLeft, 0.0);
            int n = (int)Math.Ceiling(left);
            bool middle = center.T > 0.0 && !string.IsNullOrEmpty(center.Text);      // (one thing in the middle at a time)
            if (n <= 0)
            {
                if (!middle && !string.IsNullOrEmpty(arena.PickNote))
                    DrawPrepPlate(ci, vs, u, false);
                return;
            }
            double frac = left - Math.Floor(left);
            double pop = 1.0 + 0.3 * GMath.Clampf((frac - 0.8) / 0.2, 0.0, 1.0);
            double cx = vs.x * 0.5;
            double y = DrawPrepPlate(ci, vs, u) + 0.03 * u;
            if (middle)
                return;                    // (the strip's clock counts on)
            Said(Rc(cx - 0.1 * u, y - 0.02 * u, 0.2 * u, 0.155 * u));
            HudDraw.Text(ci, "PREPARE", P(cx, y), (int)(0.042 * u), new Color(1f, 1f, 1f, 0.95f), 1, 4, "bold");
            // (white: the start room's door stands red behind it)
            HudDraw.TextPopped(ci, Num(n), P(cx, y + 0.076 * u), (int)(0.13 * u), pop, Color.white, 1, 6, "title");
        }

        /// The plate of the prep: the names in one line (DUO / SQUAD in two where one is too long), under them the round's gun
        /// or who picks it (`names` false: that line alone). Gives its lower edge back.
        double DrawPrepPlate(ICanvas2D ci, Vector2 vs, double u, bool names = true)
        {
            double room = vs.x - PREP_SIDES * u;
            TextPart[] first = null, second = null;
            int fs = (int)(0.032 * u);
            IFighterView b = names ? arena.Bot : null;
            if (HasTeam && names)
            {
                if (!MatchupSame())
                    BuildMatchup();
                fs = (int)(0.03 * u);
                first = matchupOne;
                if (HudDraw.PartsWidth(ci, matchupOne, fs) > room)
                {
                    first = matchupBlue;
                    second = matchupTwo;
                }
            }
            else if (player != null && b != null)
            {
                matchup[0] = new TextPart(PlayerName(), BLUE_TEXT);
                matchup[1] = VsOne;
                matchup[2] = new TextPart(b.DisplayName ?? "", ORANGE_TEXT);
                first = matchup;
            }
            string note = arena.PickNote ?? "";
            double top = vs.y * PREP_TOP;
            Color pointCol = HudDraw.YELLOW;
            string point = names ? PointText(arena.ScorePlayer, arena.ScoreBot, out pointCol) : "";
            if (names && lastSubRound == arena.RoundIndex && lastSub == "FINAL ROUND")
                (point, pointCol) = (lastSub, HudDraw.YELLOW);
            int lines = (first != null ? 1 : 0) + (second != null ? 1 : 0) + (note != "" ? 1 : 0) + (point != "" ? 1 : 0);
            if (lines == 0)
                return top;
            double wide = first != null ? HudDraw.PartsWidth(ci, first, fs) : 0.0;
            if (second != null)
                wide = Math.Max(wide, HudDraw.PartsWidth(ci, second, fs));
            if (wide > room)
            {
                fs = Math.Max(10, (int)(fs * room / wide));
                wide = room;
            }
            int nfs = FitFs(ci, note, (int)(0.028 * u), room);
            wide = Math.Max(wide, HudDraw.TextWidth(ci, note, nfs, "bold"));
            int pfs = FitFs(ci, point, (int)(0.034 * u), Math.Min(room, POINT_W * u));
            wide = Math.Max(wide, HudDraw.TextWidth(ci, point, pfs, "bold"));
            double h = (PREP_LINE * lines + 0.013) * u;
            WordPlate(ci, vs.x * 0.5, wide * 0.5 + 0.014 * u, top, h, 0.025 * u, PLATE);
            Vector2 at = P(vs.x * 0.5, top + (PREP_LINE * 0.5 + 0.0065) * u);
            if (first != null)
                HudDraw.TextParts(ci, first, at, fs, 1, 2, "bold");
            if (second != null)
                HudDraw.TextParts(ci, second, at + P(0.0, PREP_LINE * u), fs, 1, 2, "bold");
            if (point != "")
                HudDraw.Text(ci, point, at + P(0.0, PREP_LINE * u * (lines - (note != "" ? 2 : 1))), pfs, pointCol, 1, 2, "bold");
            if (note != "")
                HudDraw.Text(ci, note, at + P(0.0, PREP_LINE * u * (lines - 1)), nfs, new Color(1.0f, 0.86f, 0.35f), 1, 2, "bold");
            return top + h;
        }

        // team_matchup_lines' parts, made again when a member or a name changes (MatchupSame)
        readonly List<IFighterView> matchupFighters = new List<IFighterView>(10);
        readonly List<string> matchupNames = new List<string>(10);
        readonly TextPart[] matchupBlue = new TextPart[2], matchupOrange = new TextPart[2];
        readonly TextPart[] matchupOne = new TextPart[5], matchupTwo = new TextPart[3];
        static readonly TextPart VsOne = new TextPart("   VS   ", new Color(1f, 1f, 1f, 0.85f));
        static readonly TextPart VsTwo = new TextPart("VS   ", new Color(1f, 1f, 1f, 0.85f));

        /// team_matchup_lines()[side]: the prep line's halves as text parts: "BLUE: " and the player's team's names
        /// (side 0), "ORANGE: " and the other team's (side 1).
        public IReadOnlyList<TextPart> TeamMatchupLine(int side)
        {
            if (team != null && !MatchupSame())
                BuildMatchup();
            return side == 0 ? matchupBlue : matchupOrange;
        }

        // Whether the members and their names are those the parts were made of (a null ends each side's list).
        bool MatchupSame()
        {
            int n = 0;
            for (int side = 0; side < 2; side++)
            {
                IReadOnlyList<IFighterView> list = team.Members(side == 0 ? team.MyTeam() : 1 - team.MyTeam());
                for (int i = 0; i <= list.Count; i++, n++)
                {
                    IFighterView f = i < list.Count ? list[i] : null;
                    if (n >= matchupFighters.Count || matchupFighters[n] != f || !ReferenceEquals(matchupNames[n], f?.DisplayName))
                        return false;
                }
            }
            return n == matchupFighters.Count;
        }

        void BuildMatchup()
        {
            matchupFighters.Clear();
            matchupNames.Clear();
            var names = new System.Text.StringBuilder();
            for (int side = 0; side < 2; side++)
            {
                IReadOnlyList<IFighterView> list = team.Members(side == 0 ? team.MyTeam() : 1 - team.MyTeam());
                names.Clear();
                for (int i = 0; i <= list.Count; i++)
                {
                    IFighterView f = i < list.Count ? list[i] : null;
                    matchupFighters.Add(f);
                    matchupNames.Add(f?.DisplayName);
                    if (f == null)
                        continue;
                    if (names.Length > 0)
                        names.Append(", ");
                    names.Append(GStr.ToUpper(f.DisplayName ?? ""));
                }
                TextPart[] line = side == 0 ? matchupBlue : matchupOrange;
                line[0] = new TextPart(side == 0 ? "BLUE: " : "ORANGE: ", side == 0 ? BLUE_TEXT : ORANGE_TEXT);
                line[1] = new TextPart(names.ToString(), side == 0 ? BLUE_TEXT : ORANGE_TEXT);
            }
            matchupOne[0] = matchupBlue[0];
            matchupOne[1] = matchupBlue[1];
            matchupOne[2] = VsOne;
            matchupOne[3] = matchupOrange[0];
            matchupOne[4] = matchupOrange[1];
            matchupTwo[0] = VsTwo;
            matchupTwo[1] = matchupOrange[0];
            matchupTwo[2] = matchupOrange[1];
        }

        /// Eliminated and following the killer's view: WATCHING and their name on one strip over the health line (Unity only; the Godot game
        /// says SPECTATING at the bottom right), and beside it, on the right, a small row of what this player still carried when
        /// eliminated (walls, frags, medkits) and, against a player online, ADD FRIEND (SpectateFriendState): the same
        /// friend request as the results', greyed as REQUEST SENT once sent and FRIENDS when they already are.
        void DrawSpectating(ICanvas2D ci, Vector2 vs, double u)
        {
            specFriendRect = default;
            if (HasTeam)
                return;
            IFighterView who = player?.SpectatingNow();
            if (who == null)
                return;
            Rect strip = WatchStrip(vs, u);
            DrawWatching(ci, strip, specName.Of(who.DisplayName), u);
            GDict kit = player.KitAtDeath;
            string friend = SpectateFriendState(who);
            double x = strip.xMax + 0.02 * u, y = strip.center.y;
            if (!kit.IsEmpty())
            {
                // [wall] n   [frag] n   [medkit] n, on a plate of their own
                double step = 0.1 * u, w = step * KitIcons.Length;
                ci.DrawRect(Rc(x, strip.y, w, strip.height), A(PLATE_INK, PLATE));
                for (int i = 0; i < KitIcons.Length; i++)
                {
                    double ix = x + step * (i + 0.5);
                    int n = (int)GV.Int(kit.Get(KitKeys[i], ZERO));
                    Color col = n > 0 ? new Color(1f, 1f, 1f, 0.92f) : new Color(1f, 1f, 1f, 0.75f);
                    HudDraw.Icon(ci, HudDraw.Tex(KitIcons[i]), P(ix - 0.018 * u, y), P(0.034 * u, 0.034 * u), col);
                    HudDraw.Text(ci, TimesText(n), P(ix + 0.004 * u, y), (int)(0.02 * u), col, 0, 2, "bold");
                }
                x += w + 0.02 * u;
            }
            if (friend != "")
            {
                Rect br = Rc(x, strip.center.y - 0.03 * u, 0.22 * u, 0.06 * u);
                bool on = friend == "add";
                ci.DrawRect(br, on ? A(UiKit.ACCENT, 0.95) : new Color(0.3f, 0.3f, 0.32f, 0.75f));
                string caption = friend == "add" ? "ADD FRIEND" : friend == "sent" ? "REQUEST SENT" : friend == "friends" ? "FRIENDS" : "";
                HudDraw.Text(ci, caption, br.center, (int)(0.024 * u), on ? UiKit.INK : new Color(1f, 1f, 1f, 0.8f), 1, 0, "bold");
                if (on)
                    specFriendRect = br;
            }
        }

        /// The 1 vs 1 player is out of the round: a small card at the bottom left while it spectates: "TAKEN DOWN BY
        /// <NAME>" over a row with the gun (its silhouette and name) and the damage that player dealt this one this round; the
        /// zone, a fall or the player's own frag read "TAKEN DOWN BY THE FLOOD" / "... A FALL" / "... YOUR OWN FRAG". HIS HP LEFT
        /// stands there where this phone counts the match itself (Arena.NoteEliminatedBy's "hp"); online it is not said.
        void DrawEliminatedBy(ICanvas2D ci, Vector2 vs, double u)
        {
            if (arena == null || player == null || player.Alive || arena.Phase < (HasTeam ? 1 : 2))
                return;
            GDict e = arena.EliminatedBy;
            if (e == null || e.IsEmpty())
                return;
            if (HasTeam)
            {
                DrawFallCard(ci, vs, u, e);
                return;
            }
            string cause = GV.Str(e.Get("cause", ""));
            string byName = elimName.Of(GV.Str(e.Get("name", "")));
            string what;
            string line;
            switch (cause)
            {
                case "zone": what = "THE FLOOD"; line = "TOO LONG IN THE WATER"; break;
                case "fall": what = "A FALL"; line = "A DROP FROM THE HIGH GROUND"; break;
                case "self": what = "YOUR OWN FRAG"; line = "STAY CLEAR OF YOUR OWN FRAG"; break;
                case "left": what = "LEAVING"; line = ""; break;
                default: what = byName; line = ""; break;
            }
            // The card ends 0.01u before the HP block's first armour icon on every screen shape (16:9: the block sits
            // right of the medkit), its contents scaled down to that width.
            Rect r = DeathCardRect(ci, vs, u);
            double k = GMath.Clampf(r.width / (0.56 * u), 0.6, 1.0);
            int fs = (int)(0.026 * u * k);
            double h = r.height;
            ci.DrawRect(r, A(PLATE_INK, PLATE));
            ci.DrawRect(Rc(r.x, r.y, r.width, TOP_LINE * u), A(UiKit.TEXT, 0.92));
            double tx = r.x + 0.03 * u * k, right = r.xMax - 0.03 * u * k;
            double ty = r.y + 0.035 * u;
            elimParts[0] = new TextPart("TAKEN DOWN BY ", new Color(0.78f, 0.8f, 0.84f));
            elimParts[1] = new TextPart(what, ORANGE_TEXT);
            double room = right - tx - (cause == "gun" || cause == "frag" ? DrawHpLeft(ci, e, P(right, ty), (int)(0.022 * u * k)) : 0.0);
            fs = Math.Max(9, (int)(fs * Math.Min(1.0, room / Math.Max(HudDraw.PartsWidth(ci, elimParts, fs), 1.0))));
            HudDraw.TextParts(ci, elimParts, P(tx, ty), fs, 0, 2, "bold");
            ci.DrawLine(P(tx, ty + 0.025 * u), P(r.xMax - 0.03 * u * k, ty + 0.025 * u), new Color(1f, 1f, 1f, 0.14f), 1f);
            double ry = r.y + h * 0.68;
            if (cause == "gun" || cause == "frag")
            {
                int nfs = (int)(0.024 * u * k);
                Texture2D t = cause == "frag" ? HudDraw.Tex("item_grenade") : HudDraw.WeaponTex(HudKit.Def(GV.Str(e.Get("gun_id", ""))));
                HudDraw.Icon(ci, t, P(tx + 0.05 * u * k, ry), P(0.1 * u * k, 0.05 * u * k), new Color(1f, 1f, 1f, 0.92f));
                HudDraw.Text(ci, GV.Str(e.Get("gun", "")), P(tx + 0.115 * u * k, ry), nfs, new Color(0.78f, 0.8f, 0.84f), 0, 2, "semi");
                dmgParts[0] = new TextPart("DAMAGE TAKEN ", new Color(0.78f, 0.8f, 0.84f));
                dmgParts[1] = new TextPart(Num((int)GV.Int(e.Get("damage", ZERO))), HudDraw.YELLOW);
                HudDraw.TextParts(ci, dmgParts, P(right, ry), nfs, 2, 2, "bold");
            }
            else if (line != "")
            {
                HudDraw.Text(ci, line, P(tx, ry), FitFs(ci, line, (int)(0.022 * u * k), r.width - 0.05 * u * k), new Color(0.78f, 0.8f, 0.84f), 0, 2, "semi");
            }
        }

        /// A row of the team's card, and what it leaves free over and under the rows (of u).
        const double FALL_ROW = 0.046, FALL_PAD = 0.0095;
        /// Its plate, darker than most: a red word is read on it before a pale floor.
        const double FALL_PLATE = 0.97;
        /// It comes from the left, FALL_SLIDE (of u) in FALL_SLIDE_S, and the row of who did it is lit red for FALL_LIT_S: the eye
        /// goes to it by itself.
        const double FALL_SLIDE = 40.0 / 960.0, FALL_SLIDE_S = 0.18, FALL_LIT = 0.35, FALL_LIT_S = 0.6;
        double fallAge;                                // s since the card came

        /// DUO / SQUAD: the player is out of the round: until the next one a small card at the bottom left tells how it came: who
        /// knocked him down and who finished him, each with the gun and the damage. One row where he went at once.
        void DrawFallCard(ICanvas2D ci, Vector2 vs, double u, GDict e)
        {
            var knock = e.Get("knock") as GDict;
            Rect r = FallCardRect(ci, vs, u, knock != null);
            r.x -= (float)((1.0 - GMath.Ease(GMath.Clampf(fallAge / FALL_SLIDE_S, 0.0, 1.0), 0.35)) * FALL_SLIDE * u);
            ci.DrawRect(r, A(PLATE_INK, FALL_PLATE));
            double lit = FALL_LIT * GMath.Clampf((FALL_LIT_S - fallAge) / 0.1, 0.0, 1.0);       // (the row that names who did it)
            if (lit > 0.0)
                ci.DrawRect(Rc(r.x, r.yMax - (FALL_ROW + FALL_PAD * 0.5) * u, r.width, FALL_ROW * u), A(UiKit.DANGER, lit));
            ci.DrawRect(Rc(r.x, r.y, r.width, TOP_LINE * u), A(UiKit.TEXT, 0.92));
            double y = r.y + (FALL_PAD + FALL_ROW * 0.5) * u;
            if (knock != null)
            {
                DrawFallRow(ci, r, y, u, "KNOCKED", UiKit.GOLD, knock, knockName);
                y += FALL_ROW * u;
            }
            DrawFallRow(ci, r, y, u, GV.Str(e.Get("cause", "")) == "bleed" ? "BLED OUT" : "FINISHED", UiKit.BAD, e, elimName);
        }

        /// Where that card stands: at the foot of the TAKEN DOWN BY card's place.
        public Rect FallCardRect(ICanvas2D ci, Vector2 vs, double u, bool two)
        {
            Rect r = DeathCardRect(ci, vs, u);
            double h = (FALL_PAD * 2.0 + FALL_ROW * (two ? 2.0 : 1.0)) * u;
            return Rc(r.x, r.yMax - h, r.width, h);
        }

        void DrawFallRow(ICanvas2D ci, Rect r, double y, double u, string how, Color col, GDict e, Upper name)
        {
            double k = GMath.Clampf(r.width / (0.56 * u), 0.6, 1.0);
            double x = r.x + 0.024 * u * k;
            int fs = (int)(0.026 * u * k), nfs = (int)(0.028 * u * k);
            HudDraw.Text(ci, how, P(x, y), fs, col, 0, 2, "bold");
            x += 0.138 * u * k;
            string cause = GV.Str(e.Get("cause", ""));
            bool shot = cause == "gun" || cause == "frag";
            string who = shot ? name.Of(GV.Str(e.Get("name", ""))) : FallCause(cause);
            double room = (shot ? 0.17 : 0.36) * u * k;
            HudDraw.Text(ci, who, P(x, y), FitFs(ci, who, nfs, room), Color.white, 0, 2, "bold");
            if (!shot)
                return;
            x += room + 0.045 * u * k;
            Texture2D t = cause == "frag" ? HudDraw.Tex("item_grenade") : HudDraw.WeaponTex(HudKit.Def(GV.Str(e.Get("gun_id", ""))));
            HudDraw.Icon(ci, t, P(x, y), P(0.08 * u * k, 0.036 * u * k), new Color(1f, 1f, 1f, 0.92f));
            int damage = (int)GV.Int(e.Get("damage", 0L));
            if (damage > 0)
                HudDraw.Text(ci, Num(damage), P(r.xMax - 0.02 * u * k, y), nfs, HudDraw.YELLOW, 2, 2, "number");
        }

        /// What took him down where nobody shot him.
        static string FallCause(string cause)
        {
            switch (cause)
            {
                case "zone": return "THE FLOOD";
                case "fall": return "A FALL";
                case "self": return "YOUR OWN FRAG";
                case "bleed": return "NO HELP IN TIME";
                default: return "";
            }
        }

        /// The TAKEN DOWN BY card's rectangle: bottom left, at most 0.56u wide and ending at least 0.01u before the HP
        /// block's first armour icon (the block may show the watched fighter's HP).
        public Rect DeathCardRect(ICanvas2D ci, Vector2 vs, double u)
        {
            double x = 0.03 * u;
            double right = Math.Min(x + 0.56 * u, HpGeometry(ci, vs, u).X0 - 0.01 * u);
            double h = 0.13 * u;
            return Rc(x, vs.y - h - 0.035 * u, Math.Max(right - x, 0.2 * u), h);
        }

        /// Font size for `t`: `px`, smaller when the text would be wider than `room`.
        static int FitFs(ICanvas2D ci, string t, int px, double room)
        {
            double w = HudDraw.TextWidth(ci, t, px, "bold");
            return Math.Max(9, (int)(px * Math.Min(1.0, room / Math.Max(w, 1.0))));
        }

        void DrawRoundBanner(ICanvas2D ci, Vector2 vs, double u)
        {
            double t = roundBanner.T;
            if (t <= 0.0)
                return;
            double age = ROUND_BANNER_TIME - t;
            DrawRoundBand(ci, vs, u, roundBanner.Round, roundBanner.Area, roundBanner.Sub, age, t);
        }

        /// The water's line under a plate (WordPlate's `half` and `fade`): long, still waves `deep` high, which hang from its lower
        /// edge `y`.
        void WavyEdge(ICanvas2D ci, double cx, double half, double fade, double y, double deep, Color col, double alpha)
        {
            double x0 = cx - half - fade, step = (half + fade) * 2.0 / WAVE_PARTS;
            Color was = A(col, 0.0);
            double low = 0.0;
            for (int i = 1; i <= WAVE_PARTS; i++)
            {
                double x = x0 + step * i;
                double foot = deep * (0.5 - 0.5 * Math.Cos(TAU * i / WAVE_PART));
                Color c = A(col, alpha * GMath.Clampf((half + fade - Math.Abs(x - cx)) / fade, 0.0, 1.0));
                Quad(ci, P(x - step, y), P(x, y), P(x, y + foot), P(x - step, y + low), was, c, c, was);
                (was, low) = (c, foot);
            }
        }

        const int WAVE_PARTS = 48, WAVE_PART = 6;          // (eight waves, six straight parts each)

        /// Where the round's band begins (of the height): under the score strip, over the chat's and the marker's buttons. It and
        /// the result's band are BAND_W wide: between the voice's column and the gun's panel at 16:9.
        const double ROUND_BAND_Y = 0.17, BAND_W = 0.97;

        /// A band in the two sides' colours, as the score strip has them: blue (yours) left of `cx`, orange right of it,
        /// `half` long to each side and fading out over its last `fade`.
        void SidesLine(ICanvas2D ci, double cx, double half, double fade, double y, double h, double a)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Color col = A(side < 0 ? HudDraw.BLUE : HudDraw.ORANGE, a), none = A(col, 0.0);
                double at = cx + side * (half - fade), end = cx + side * half;
                ci.DrawRect(Rc(Math.Min(cx, at), y, half - fade, h), col);
                Quad(ci, P(at, y), P(end, y), P(end, y + h), P(at, y + h), col, none, none, col);
            }
        }

        /// Whose match point the next round is, in words: "" for none, or where the arena's own word says it (FINAL ROUND, a point
        /// for both).
        string PointText(int ours, int theirs, out Color col)
        {
            ScorePlate.Point p = arena != null && !arena.Practice ? ScorePlate.MatchPoint(ours, theirs, arena.RoundsToWin) : ScorePlate.Point.None;
            col = p == ScorePlate.Point.Ours ? BLUE_TEXT : ORANGE_TEXT;
            if (p == ScorePlate.Point.Ours)
                return HasTeam ? "MATCH POINT: YOUR TEAM" : "MATCH POINT: YOU";
            if (p != ScorePlate.Point.Theirs)
                return "";
            if (HasTeam)
                return "MATCH POINT: THE OTHER TEAM";
            string name = TheirName();
            if (!ReferenceEquals(name, pointName))
            {
                pointName = name;
                pointTheirs = "MATCH POINT: " + GStr.ToUpper(name);
            }
            return pointTheirs;
        }

        string pointName, pointTheirs = "";
        const double POINT_FS = 44.0 / 960.0, POINT_W = 520.0 / 960.0;

        /// DUO / SQUAD: one man of a side is left, on a plate under the score strip (under the zone's warning while that stands):
        /// ALONE: 1 AGAINST n for ours, ONE LEFT for theirs.
        void DrawLastMan(ICanvas2D ci, Vector2 vs, double u)
        {
            if (lastT <= 0.0 || !HasTeam || arena == null || arena.Phase != 1 || killBanner.T > 0.0 || panels.PickOpen)
                return;
            double a = GMath.Clampf((ScorePlate.LAST_MAN_S - lastT) / 0.1, 0.0, 1.0) * GMath.Clampf(lastT / 0.25, 0.0, 1.0);
            bool alone = lastSaid == LastMan.Say.Alone;
            lastParts[0] = new TextPart(alone ? ScorePlate.ALONE : "", UiKit.TEXT);
            lastParts[1] = alone ? new TextPart(ScorePlate.AgainstText(theirMen.Standing), UiKit.BAD) : new TextPart(ScorePlate.ONE_LEFT, ORANGE_TEXT);
            int fs = (int)(0.042 * u);
            double wide = HudDraw.PartsWidth(ci, lastParts, fs), h = 0.056 * u;
            double top = PlatesFoot > 0.0 ? PlatesFoot + 0.01 * u : 0.105 * vs.y;
            WordPlate(ci, vs.x * 0.5, wide * 0.5 + 0.01 * u, top, h, 0.05 * u, PLATE * a);
            HudDraw.TextParts(ci, lastParts, P(vs.x * 0.5, top + h * 0.5), fs, 1, 2, "bold", a);
            Said(Rc(vs.x * 0.5 - wide * 0.5, top, wide, h));
        }

        readonly TextPart[] lastParts = new TextPart[2];

        /// "ROUND n / AREA: name" (or MATCH POINT / FINAL ROUND, on a small dark plate) on a band of the two sides' colours that
        /// meet under our sign, `age` s after it came and `left` s before it goes (it slides in and fades out).
        void DrawRoundBand(ICanvas2D ci, Vector2 vs, double u, int roundN, string area, string sub, double age, double left)
        {
            double a = GMath.Clampf(age / 0.18, 0.0, 1.0) * GMath.Clampf(left / 0.4, 0.0, 1.0);
            double slide = (1.0 - GMath.Ease(GMath.Clampf(age / BAND_SLIDE_S, 0.0, 1.0), 0.35)) * vs.x * 0.12;
            double h = 0.13 * u;
            double y0 = vs.y * ROUND_BAND_Y;
            double w = BAND_W * u;
            double x0 = (vs.x - w) * 0.5 - slide;
            double xm = x0 + w * 0.5;
            double fade = w * 0.22;
            Said(Rc(xm - w * 0.5 + fade, y0, w - fade * 2.0, h));
            SidesLine(ci, xm, w * 0.5, fade, y0, h, BAND_FULL * a);
            MiddleSign(ci, xm, y0 - BAND_SIGN * u * 0.2, BAND_SIGN * u, 0.0027 * u, 0.0027 * u, a);
            HudDraw.Text(ci, RoundText(roundN), P(xm, y0 + h * 0.4), (int)(0.078 * u), A(Color.white, a), 1, (int)(0.0125 * u), "bold", UiKit.INK);
            string under = !string.IsNullOrEmpty(sub) && arena != null
                ? PointText(breakState.On ? breakState.Mine : arena.ScorePlayer, breakState.On ? breakState.Theirs : arena.ScoreBot, out _) : "";
            int fs = under != "" ? FitFs(ci, under, (int)(POINT_FS * u), POINT_W * u) : (int)(0.0315 * u);
            if (under == "")
                under = !string.IsNullOrEmpty(sub) ? sub : AreaText(area);
            // (before a pale wall the colours let too much of it through for smaller letters)
            WordPlate(ci, xm, HudDraw.TextWidth(ci, under, fs, "bold") * 0.5 + 0.006 * u, y0 + h * 0.8 - fs * 0.5, fs, 0.014 * u, PLATE * a);
            HudDraw.Text(ci, under, P(xm, y0 + h * 0.8), fs, A(UiKit.TEXT, a), 1, 0, "bold");
        }

        string AreaText(string area)
        {
            if (!ReferenceEquals(area, areaOf))
                (areaOf, areaText) = (area, "AREA: " + area);
            return areaText;
        }

        string areaOf, areaText = "AREA: ";

        const double BAND_SLIDE_S = 0.18, BAND_FULL = 0.8, BAND_SIGN = 0.0235;

        /// The break between rounds, step by step (show_break): the result band near the top, the score there, the next round's
        /// band.
        void DrawBreak(ICanvas2D ci, Vector2 vs, double u)
        {
            string step = BreakStep();
            double age = step != "" ? breakState.Age : 0.0;
            switch (step)
            {
                case "result":
                    DrawResultBand(ci, vs, u, breakState.Title, RoundText(breakState.Round - 1), age - RoundRules.BREAK_RESULT_AT,
                        RoundRules.BREAK_SCORE_AT - age);
                    break;
                case "score":
                    DrawBreakScore(ci, vs, u, age - RoundRules.BREAK_SCORE_AT, RoundRules.BREAK_BAND_AT - age);
                    break;
                case "band":
                    DrawRoundBand(ci, vs, u, breakState.Round, breakState.Area, breakState.Sub, age - RoundRules.BREAK_BAND_AT,
                        RoundRules.BREAK_S - age + 0.3);
                    break;
            }
        }

        /// The match's end: the result band (show_result); a win then turns into a big glowing gold VICTORY! across
        /// the middle with sparks, and the band moves to the top with the split score band under it until the results
        /// cover it (RoundRules.MatchEndStep).
        void DrawMatchResult(ICanvas2D ci, Vector2 vs, double u)
        {
            if (ResultTitle() == "")
                return;
            double age = result.Age;
            string title = result.Title;
            string sub = result.SubUpper ?? "";
            double t = age + RoundRules.MATCH_BAND_AT;
            switch (RoundRules.MatchEndStep(t, ResultWon()))
            {
                case "band":
                case "results":
                    if (!ResultWon())
                        DrawResultBand(ci, vs, u, title, sub, age, 99.0);
                    else
                        DrawResultBand(ci, vs, u, title, sub, age, RoundRules.VICTORY_WORD_AT - t);
                    break;
                case "word":
                    DrawVictoryWord(ci, vs, u, t - RoundRules.VICTORY_WORD_AT);
                    break;
                case "top":
                    DrawVictoryTop(ci, vs, u, t - RoundRules.VICTORY_TOP_AT);
                    break;
            }
        }

        /// The big gold VICTORY! across the middle, `t` s into its VICTORY_WORD_S: it pops in, glows and throws sparks,
        /// then fades as the band takes the top.
        void DrawVictoryWord(ICanvas2D ci, Vector2 vs, double u, double t)
        {
            double a = GMath.Clampf(t / 0.15, 0.0, 1.0) * GMath.Clampf((RoundRules.VICTORY_WORD_S - t) / 0.25, 0.0, 1.0);
            Vector2 c = P(vs.x * 0.5, vs.y * 0.5);
            ci.DrawRect(new Rect(Vector2.zero, vs), new Color(0f, 0f, 0f, (float)(0.35 * a)));
            double pop = 1.0 + 0.25 * (1.0 - GMath.Clampf(t / 0.25, 0.0, 1.0));
            int fs = (int)(0.2 * u);
            var gold = new Color(1.0f, 0.8f, 0.22f);
            for (int i = 0; i < 3; i++)
            {
                double g = 1.0 - i * 0.3;
                HudDraw.TextPopped(ci, "VICTORY!", c, fs, pop, new Color(1.0f, 0.65f, 0.1f, (float)(0.12 * a * g)), 1, (int)(0.03 * u * (i + 1)),
                    "heavy", new Color(1.0f, 0.6f, 0.1f, 1.0f));
            }
            HudDraw.TextPopped(ci, "VICTORY!", c, fs, pop, A(gold, a), 1, 5, "heavy", new Color(0.35f, 0.18f, 0.0f, (float)(0.9 * a)));
            double shine = GMath.Clampf((t - 0.2) / 0.6, 0.0, 1.0);
            if (shine > 0.0 && shine < 1.0)
            {
                double h = fs * pop;
                double w = HudDraw.TextWidth(ci, "VICTORY!", fs, "heavy") * pop;
                double x = c.x - w * 0.5 + w * shine;
                ci.DrawLine(P(x - h * 0.25, c.y + h * 0.4), P(x + h * 0.25, c.y - h * 0.4), new Color(1f, 1f, 0.9f, (float)(0.55 * a)),
                    (float)(h * 0.08), true);
            }
            DrawSparks(ci, c + P(-0.3 * u, 0.0), t, 0.3 * u, gold, a);
            DrawSparks(ci, c + P(0.3 * u, 0.0), t - 0.15, 0.3 * u, gold, a);
            DrawSparks(ci, c, t - 0.4, 0.45 * u, new Color(1f, 0.95f, 0.7f), a);
        }

        /// After the big word: the VICTORY! band slid up to the top with the split score band under it.
        void DrawVictoryTop(ICanvas2D ci, Vector2 vs, double u, double t)
        {
            double k = GMath.Clampf(t / 0.35, 0.0, 1.0);
            double a = GMath.Clampf(t / 0.2, 0.0, 1.0);
            // (under the score bar, clear of the minimap and the weapon panel in the corners)
            double cy = GMath.Lerp(vs.y * 0.5, vs.y * 0.2, 1.0 - Math.Pow(1.0 - k, 3.0));
            HudDraw.Text(ci, "VICTORY!", P(vs.x * 0.5, cy), (int)(0.09 * u), new Color(1.0f, 0.8f, 0.22f, (float)a), 1, 4, "heavy",
                new Color(0.35f, 0.18f, 0.0f, (float)(0.9 * a)));
            int mine = arena != null ? arena.ScorePlayer : 0, theirs = arena != null ? arena.ScoreBot : 0;
            Rect r = SplitBandRect(vs, u, cy + 0.27 * u);           // (under QUICK CHAT and the marker)
            DrawSplitScore(ci, vs.x * 0.5, r, r.width * 0.12, u, a, mine, theirs, 0, -1.0);
        }

        /// How it ended, told by the band's own colour: won marigold, lost the old cream, a draw or the time up grey; at y 0.15,
        /// fading at both ends, with waves for a lower edge. `sub` ("ROUND n", or the match's end line) stands under the word; it
        /// fades in, no pop.
        void DrawResultBand(ICanvas2D ci, Vector2 vs, double u, string title, string sub, double age, double left)
        {
            double a = GMath.Clampf(age / 0.25, 0.0, 1.0) * GMath.Clampf(left / 0.35, 0.0, 1.0);
            (Color plate, Color words) = ResultColors(title);
            double cx = vs.x * 0.5, cy = vs.y * 0.15, h = 0.12 * u, w = BAND_W * u, fade = w * 0.2;
            WordPlate(ci, cx, w * 0.5 - fade, cy - h * 0.5, h, fade, plate.a * a, plate);
            WavyEdge(ci, cx, w * 0.5 - fade, fade, cy + h * 0.5, 0.00625 * u, plate, plate.a * a);
            int rim = words == UiKit.INK ? 0 : (int)(0.0065 * u);             // (light words on the grey: a dark edge helps them)
            HudDraw.Text(ci, title, P(cx, cy - h * 0.1), (int)(0.075 * u), A(words, a), 1, rim, "title", UiKit.INK);
            if (!string.IsNullOrEmpty(sub))
                HudDraw.Text(ci, sub, P(cx, cy + h * 0.34), FitFs(ci, sub, (int)(0.0265 * u), w * 0.6), A(words, a), 1, rim, "bold", UiKit.INK);
        }

        /// The result band's plate (with how solid it is) and the colour of the words on it, by its word.
        public static (Color plate, Color words) ResultColors(string title)
        {
            if (title.StartsWith("VICTORY", StringComparison.Ordinal) || title == "ROUND WON")
                return (A(UiKit.GOLD, 0.95), UiKit.INK);
            return title == "DEFEAT" || title == "ROUND LOST" ? (A(UiKit.AMBER, 0.90), UiKit.INK) : (LEVEL, UiKit.TEXT);
        }

        static readonly Color LEVEL = new Color32(0x6E, 0x78, 0x7C, 0xF2);

        /// How dark the hall is behind the break's score: a little, so that nobody waits before a black screen. Only while the
        /// graphics level goes down behind it (PerfGovernor.LowersInThisBreak) nearly black: a picture or two take long then.
        public static double BreakShade(bool levelGoesDown) => levelGoesDown ? 0.92 : 0.30;

        /// The break's score step, on a plate at the top, where the result stood: the round's result and under it one wide split
        /// band with both numbers by our centre glyph and the names at its ends; the number that changed flashes with a burst of
        /// sparks at the tick (RoundRules.BREAK_TICK_AT). (The Godot game drew it across the middle of a nearly black screen:
        /// Tools/ported_from/own_look.txt.)
        void DrawBreakScore(ICanvas2D ci, Vector2 vs, double u, double age, double left)
        {
            double a = GMath.Clampf(age / 0.2, 0.0, 1.0) * GMath.Clampf(left / 0.2, 0.0, 1.0);
            ci.DrawRect(new Rect(Vector2.zero, vs), new Color(0f, 0f, 0f, (float)(BreakShade(PerfGovernor.LowersInThisBreak) * a)));
            double tick = breakState.Age - RoundRules.BREAK_TICK_AT;
            int flashSide = tick < 0.0 ? 0 : breakState.Won;
            Rect r = BreakBandRect(vs, u);
            double cx = vs.x * 0.5, top = vs.y * 0.15 - 0.06 * u, fade = BREAK_FADE * u;
            WordPlate(ci, cx, r.width * 0.5 - fade, top, r.yMax + 0.016 * u - top, fade, PLATE * a);
            DrawSplitScore(ci, cx, r, fade, u, a, BreakScore(true), BreakScore(false), flashSide, tick);
            string title = breakState.Title ?? "";
            HudDraw.Text(ci, title, P(cx, vs.y * 0.15 - 0.026 * u), (int)(0.05 * u),
                A(breakState.Won > 0 ? HudDraw.YELLOW : new Color(0.86f, 0.88f, 0.9f), a), 1, 3, "heavy");
        }

        /// The break's split band: under the round's result, over QUICK CHAT and the marker. Its full part is as wide as CHAT and
        /// MUTE on the left and the gun's panel on the right leave room for; its ends fade out over BREAK_FADE.
        public static Rect BreakBandRect(Vector2 vs, double u)
        {
            double inset = Math.Max(HudLayout.Inset.x, HudLayout.Inset.y);
            double half = GMath.Clampf(vs.x * 0.5 - inset - 0.46 * u, 0.3 * u, 0.75 * u) + BREAK_FADE * u;
            return Rc(vs.x * 0.5 - half, vs.y * 0.15 + 0.022 * u, half * 2.0, 0.12 * u);
        }

        const double BREAK_FADE = 0.06;             // (of the screen's unit)

        /// The split score band centred at height `cy` (x 0.12-0.93 of the width).
        public static Rect SplitBandRect(Vector2 vs, double u, double cy)
        {
            double h = 0.14 * u;
            return Rc(vs.x * 0.12, cy - h * 0.5, vs.x * 0.81, h);
        }

        /// The split score band in `r`: blue (yours) | orange (theirs), the numbers by the centre glyph, the names at the ends,
        /// which fade in over `fade`.
        /// `flashSide` 1: your number flashes and sparks (-1 theirs, 0 none), `tick` s after the change.
        void DrawSplitScore(ICanvas2D ci, double cx, Rect r, double fade, double u, double a, int mine, int theirs, int flashSide,
            double tick)
        {
            double cy = r.center.y;
            // (a tenth deeper than the sides' own colours and nearly solid: the names on them are white)
            Color blue = A(HudDraw.BLUE * 0.9f, 0.97 * a);
            Color orange = A(HudDraw.ORANGE * 0.9f, 0.97 * a);
            Quad(ci, r.position, P(r.x + fade, r.y), P(r.x + fade, r.yMax), P(r.x, r.yMax), A(blue, 0.0), blue, blue, A(blue, 0.0));
            ci.DrawRect(Rc(r.x + fade, r.y, cx - r.x - fade, r.height), blue);
            ci.DrawRect(Rc(cx, r.y, r.xMax - fade - cx, r.height), orange);
            Quad(ci, P(r.xMax - fade, r.y), P(r.xMax, r.y), P(r.xMax, r.yMax), P(r.xMax - fade, r.yMax), orange, A(orange, 0.0),
                A(orange, 0.0), orange);
            ci.DrawRect(Rc(r.x + fade, r.y, r.width - fade * 2.0, r.height * 0.4), new Color(1f, 1f, 1f, (float)(0.1 * a)));
            double g = r.height * 0.62;
            MiddleSign(ci, cx, cy, g, 0.004 * u, 0.005 * u, a);
            for (int side = 0; side < 2; side++)
            {
                bool mineSide = side == 0;
                double sgn = mineSide ? -1.0 : 1.0;
                Vector2 nc = P(cx + sgn * (g * 0.8 + 0.07 * u), cy);
                bool lit = flashSide == (mineSide ? 1 : -1) && tick >= 0.0;
                double pop = 1.0 + (lit ? 0.35 * (1.0 - GMath.Clampf(tick / 0.35, 0.0, 1.0)) : 0.0);
                Color col = Color.white;
                if (lit && tick < 0.6)
                    col = UiColor.Lerp(Color.white, HudDraw.YELLOW, (float)(0.5 + 0.5 * Math.Sin(tick * 30.0)));
                HudDraw.TextPopped(ci, Num(mineSide ? mine : theirs), nc, (int)(0.11 * u), pop, A(col, a), 1, 4, "number");
                if (lit)
                    DrawSparks(ci, nc, tick, 0.12 * u, HudDraw.YELLOW, a);
                string nm = HasTeam ? (mineSide ? "YOUR TEAM" : "THE OTHER TEAM")
                    : mineSide ? mineName.Of(player != null ? PlayerName() : "YOU") : theirName.Of(TheirName());
                double nx = mineSide ? r.x + fade + 0.02 * u : r.xMax - fade - 0.02 * u;
                double room = Math.Abs(nc.x - nx) - 0.045 * u;              // (up to the number)
                HudDraw.Text(ci, nm, P(nx, cy), FitFs(ci, nm, (int)(0.028 * u), room), new Color(1f, 1f, 1f, (float)(0.95 * a)),
                    mineSide ? 0 : 2, 3, "bold");
            }
        }

        /// Our centre glyph, where the two sides' colours meet: a dark diamond, `g` high to each side, with a white rim and three
        /// marks (`rim` and `mark` wide).
        void MiddleSign(ICanvas2D ci, double cx, double cy, double g, double rim, double mark, double a)
        {
            diamond[0] = P(cx, cy - g);
            diamond[1] = P(cx + g * 0.8, cy);
            diamond[2] = P(cx, cy + g);
            diamond[3] = P(cx - g * 0.8, cy);
            for (int i = 0; i < 4; i++)
                quad[i] = diamond[i];
            ci.DrawColoredPolygon(quad, new Color(0.06f, 0.07f, 0.09f, (float)(0.95 * a)));
            diamond[4] = diamond[0];
            ci.DrawPolyline(diamond, new Color(1f, 1f, 1f, (float)(0.85 * a)), (float)Math.Max(2.0, rim), true);
            for (int k = 0; k < 3; k++)
            {
                double dx = (k - 1) * g * 0.22;
                ci.DrawLine(P(cx + dx + g * 0.1, cy - g * 0.38), P(cx + dx - g * 0.1, cy + g * 0.38), new Color(1f, 1f, 1f, (float)(0.9 * a)),
                    (float)Math.Max(2.0, mark), true);
            }
        }

        /// A burst of sparks from `c`, `t` s after it began (0.7 s): streaks flying out and fading.
        void DrawSparks(ICanvas2D ci, Vector2 c, double t, double reach, Color col, double a)
        {
            if (t < 0.0 || t > 0.7)
                return;
            double k = t / 0.7;
            for (int i = 0; i < 16; i++)
            {
                double ang = TAU * i / 16.0 + 0.37 * (i % 3);
                Vector2 d = P(Math.Cos(ang), Math.Sin(ang));
                double far = reach * (0.4 + 0.6 * (((i * 7) % 5) / 4.0));
                Vector2 p0 = c + d * (float)(far * Math.Pow(k, 0.6));
                Vector2 p1 = p0 + d * (float)(reach * 0.18 * (1.0 - k));
                ci.DrawLine(p0, p1, A(col, (1.0 - k) * a), (float)Math.Max(2.0, reach * 0.03), true);
            }
        }

        /// The 1 vs 1 opponent's name (the score plates).
        string TheirName()
        {
            IFighterView b = arena?.Bot;
            return b != null ? b.DisplayName ?? "" : "OPPONENT";
        }

        /// The badge's middle (of the height), and under the zone's warning while that one is there.
        const double BADGE_Y = 0.17, BADGE_Y_ZONE = 0.225;
        /// The centre text stands under QUICK CHAT and the marker and over the crosshair (its middle, of the height). Two lines
        /// need more than that gap while there is a crosshair: words too narrow to reach those buttons (CENTER_NARROW of u: the
        /// seconds of a phone that comes back) begin higher (CENTER_HIGH_Y), others are smaller (CENTER_SMALL of u).
        const double CENTER_Y = 0.435, CENTER_NARROW = 0.32, CENTER_HIGH_Y = 0.37, CENTER_SMALL_Y = 0.415, CENTER_SMALL = 0.061;

        /// Elimination badge (our own emblem) with HEADSHOT / ELIMINATED and the victim's name plate.
        void DrawKillBanner(ICanvas2D ci, Vector2 vs, double u)
        {
            double t = killBanner.T;
            string step = BreakStep();
            if (t <= 0.0 || (step != "" && step != "beat") || ResultTitle() != "")
                return;                    // (the result band takes over from the badge)
            double age = killBanner.Life - t;
            double a = BadgePop.Alpha(age, t), pop = BadgePop.Scale(age);
            bool head = killBanner.Head;
            double bs = 0.12 * u;
            if (BannerKind() == "kill")
                bs = (killBanner.Streak > 0 ? BADGE_STREAK : head ? BADGE_HEAD : BADGE) * u / 960.0;
            Vector2 c = P(vs.x * 0.5, PlatesFoot > 0.0 ? Math.Max(vs.y * BADGE_Y_ZONE, PlatesFoot + bs * 0.5) : vs.y * BADGE_Y);
            Said(Rc(c.x - bs * 0.5, c.y - bs * 0.5, bs, bs));      // (its emblem)
            if (killBanner.Knock)
            {
                DrawKnockBanner(ci, c, u, a, pop);
                return;
            }
            if (!string.IsNullOrEmpty(killBanner.Cause))
            {
                DrawOutBanner(ci, c, u, a, killBanner.Cause);
                return;
            }
            if (killBanner.Beaten)
            {
                DrawBeatenBanner(ci, P(c.x, c.y + bs * 0.5 + 0.022 * u), u, a);
                return;
            }
            // The emblem drops onto its place and gives once (BadgePop), then nothing on it moves. A headshot has the head target in
            // cream on a vermilion disc in its middle.
            double es = bs * pop, tp = HEAD_TARGET * u / 960.0 * pop;
            HudDraw.Icon(ci, HudDraw.Tex("badge_elim"), c, P(es, es), new Color(1f, 1f, 1f, (float)a));
            if (head)
            {
                HudDraw.Disk(ci, c, tp * 0.62, A(UiKit.DANGER, a));
                HudDraw.Icon(ci, HudDraw.Tex("v_headshot"), c, P(tp, tp), A(UiKit.TEXT, a));
            }
            // One dark plate under the badge holds both lines (HEADSHOT / ELIMINATED, then the name of the man beaten), so
            // they stay readable over a bright hall or the character's raised arms.
            string label = !string.IsNullOrEmpty(killBanner.Word) ? killBanner.Word : head ? "HEADSHOT" : "ELIMINATED";
            int lfs = (int)(0.03 * u);
            string nm = killBanner.NameUpper ?? "";
            int fs = (int)(0.026 * u);
            double ty = c.y + bs * 0.5 + 0.022 * u;
            double pw = Math.Max(HudDraw.TextWidth(ci, label, lfs, "bold"), HudDraw.TextWidth(ci, nm, fs, "bold")) + 0.03 * u;
            WordPlate(ci, c.x, pw * 0.5, ty - 0.024 * u, 0.09 * u, 0.04 * u, PLATE * a);
            HudDraw.Text(ci, label, P(c.x, ty), lfs, A(head ? HudDraw.FEED_HEAD : Color.white, a), 1, 3, "bold");
            double lineY = ty + 0.026 * u;
            ci.DrawRect(Rc(c.x - pw * 0.5, lineY, pw, Math.Max(1.5, 0.003 * u)), A(HudDraw.KILL_RED, a));
            HudDraw.Text(ci, nm, P(c.x, lineY + 0.025 * u), fs, new Color(1f, 1f, 1f, (float)a), 1, 2, "bold");
            if (killBanner.Streak > 0)
                DrawTally(ci, c.x, ty + 0.074 * u, u, killBanner.Streak, a);
        }

        /// The kill badge's size at rest (pixels of 960 a screen's height): a kill, a headshot, DOUBLE and TRIPLE; the head target.
        const double BADGE = 130.0, BADGE_HEAD = 140.0, BADGE_STREAK = 155.0, HEAD_TARGET = 60.0;

        /// DOUBLE and TRIPLE as a tally under the plate: two or three leaning strokes in marigold on ink.
        void DrawTally(ICanvas2D ci, double x, double top, double u, int n, double a)
        {
            double px = u / 960.0, high = 26.0 * px, lean = 5.0 * px, apart = 17.0 * px;
            Said(Rc(x - apart * n * 0.5, top, apart * n, high));
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    double at = x + (i - (n - 1) * 0.5) * apart;
                    ci.DrawLine(P(at - lean, top + high), P(at + lean, top), A(pass == 0 ? UiKit.INK : UiKit.GOLD, a), (float)((pass == 0 ? 11.0 : 6.0) * px), true);
                }
        }

        /// The player is out of a DUO / SQUAD's round: the badge's plate without its emblem (that one is for a man beaten),
        /// TAKEN DOWN BY in the feed's red over who did it.
        void DrawBeatenBanner(ICanvas2D ci, Vector2 at, double u, double a)
        {
            string nm = killBanner.NameUpper ?? "";
            int lfs = (int)(0.027 * u), fs = (int)(0.03 * u);
            double pw = Math.Max(HudDraw.TextWidth(ci, killBanner.Word, lfs, "bold"), HudDraw.TextWidth(ci, nm, fs, "bold")) + 0.03 * u;
            WordPlate(ci, at.x, pw * 0.5, at.y - 0.024 * u, 0.09 * u, 0.04 * u, PLATE * a);
            HudDraw.Text(ci, killBanner.Word, at, lfs, A(HudDraw.FEED_HEAD, a), 1, 2, "bold");
            HudDraw.Text(ci, nm, P(at.x, at.y + 0.039 * u), fs, new Color(1f, 1f, 1f, (float)a), 1, 2, "bold");
        }

        /// knock_banner's plate: a red cross in a ring over KNOCKED and the name (calmer than a kill's badge).
        void DrawKnockBanner(ICanvas2D ci, Vector2 c, double u, double a, double pop)
        {
            double r = 0.04 * u * GMath.Lerp(1.0, pop, 0.5);
            var red = new Color(1.0f, 0.5f, 0.3f);
            HudDraw.Disk(ci, c, r, new Color(0.1f, 0.03f, 0.02f, (float)(0.75 * a)));
            HudDraw.Ring(ci, c, r, A(red, 0.95 * a), Math.Max(2.0, 0.005 * u));
            double s = r * 1.1;
            double t = s * 0.32;
            ci.DrawRect(Rc(c.x - t * 0.5, c.y - s * 0.5, t, s), A(red, a));
            ci.DrawRect(Rc(c.x - s * 0.5, c.y - t * 0.5, s, t), A(red, a));
            string nm = killBanner.NameUpper ?? "";
            int fs = (int)(0.03 * u);
            int lfs = (int)(0.032 * u);
            double ty = c.y + r + 0.03 * u;
            double pw = Math.Max(HudDraw.TextWidth(ci, nm, fs, "bold"), HudDraw.TextWidth(ci, "KNOCKED", lfs, "bold")) + 0.03 * u;
            WordPlate(ci, c.x, pw * 0.5, ty - 0.026 * u, 0.088 * u, 0.04 * u, PLATE * a);
            HudDraw.Text(ci, "KNOCKED", P(c.x, ty), lfs, A(red, a), 1, 3, "bold");
            HudDraw.Text(ci, nm, P(c.x, ty + 0.037 * u), fs, new Color(1f, 1f, 1f, (float)a), 1, 2, "bold");
        }

        /// out_banner's plate: a small disk with what took them out (thin teal for the flood) and one line,
        /// "<NAME>" over "TAKEN BY THE FLOOD" (OUT_LINES), smaller and calmer than a kill's badge.
        void DrawOutBanner(ICanvas2D ci, Vector2 c, double u, double a, string cause)
        {
            Color tint = cause == "zone" ? UiKit.ACCENT_LINE : new Color(0.86f, 0.86f, 0.88f);
            double r = 0.042 * u;
            HudDraw.Disk(ci, c, r, new Color(0.04f, 0.06f, 0.1f, (float)(0.72 * a)));
            HudDraw.Ring(ci, c, r, A(tint, 0.9 * a), Math.Max(2.0, 0.005 * u));
            HudDraw.Icon(ci, HudDraw.Tex(OUT_ICONS.TryGetValue(cause, out string icon) ? icon : "v_zone"), c, P(r * 1.15, r * 1.15), A(tint, a));
            string line = OUT_LINES.TryGetValue(cause, out string l) ? l : "";
            string nm = killBanner.NameUpper ?? "";
            int fs = (int)(0.03 * u);
            int lfs = (int)(0.026 * u);
            double ty = c.y + r + 0.03 * u;
            double pw = Math.Max(HudDraw.TextWidth(ci, nm, fs, "bold"), HudDraw.TextWidth(ci, line, lfs, "bold")) + 0.03 * u;
            WordPlate(ci, c.x, pw * 0.5, ty - 0.024 * u, 0.082 * u, 0.04 * u, PLATE * a);
            HudDraw.Text(ci, nm, P(c.x, ty), fs, new Color(1f, 1f, 1f, (float)a), 1, 2, "bold");
            HudDraw.Text(ci, line, P(c.x, ty + 0.035 * u), lfs, A(tint, a), 1, 2, "bold");
        }

        void DrawCenterText(ICanvas2D ci, Vector2 vs, double u)
        {
            double t = center.T;
            if (t <= 0.0 || string.IsNullOrEmpty(center.Text) || panels.PickOpen)
                return;
            double dur = center.Dur;
            double a = GMath.Clampf(t / 0.3, 0.0, 1.0) * GMath.Clampf((dur - t) / 0.12 + 0.2, 0.0, 1.0);
            // Sub-lines in capitals like the rest of the HUD; a line that only repeats the name already on the
            // elimination badge ("<NAME> ELIMINATED") is left out.
            string sub = center.SubUpper ?? "";
            string victim = killBanner.NameUpper ?? "";
            if (killBanner.T > 0.0 && victim != "" && sub.IndexOf(victim, StringComparison.Ordinal) >= 0)
                sub = "";
            int fsize = (int)(center.Size * u / 720.0), sfs = (int)(0.04 * u);
            double wide = HudDraw.TextWidth(ci, center.TextUpper, fsize, "title"), y = vs.y * CENTER_Y, low = fsize * 0.62;
            if (sub != "" && !matchOver)
            {
                if (wide <= CENTER_NARROW * u && (killBanner.T <= 0.0 || PlatesFoot <= 0.0))
                {
                    y = vs.y * CENTER_HIGH_Y;
                }
                else
                {
                    fsize = Math.Min(fsize, (int)(CENTER_SMALL * u));
                    y = vs.y * CENTER_SMALL_Y;
                    low = 0.045 * u;
                }
            }
            Said(Rc(vs.x * 0.5 - wide * 0.5, y - fsize * 0.4, wide, fsize * 0.8 + (sub != "" ? low : 0.0)));
            Color col = center.Col;
            HudDraw.Text(ci, center.TextUpper, P(vs.x * 0.5, y), fsize, A(col, col.a * a), 1, Math.Max(4, fsize / 12), "title");
            if (sub != "")
                HudDraw.Text(ci, sub, P(vs.x * 0.5, y + low), sfs, new Color(1f, 1f, 1f, (float)a), 1, 4, "bold");
        }
    }
}
