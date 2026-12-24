// HUD's match-flow drawing (hud.gd main: _draw_prep, _draw_spectating, _draw_eliminated_by, death_card_rect, _fit_fs,
// _draw_round_banner, _draw_round_band, _draw_break, _draw_match_result, _draw_victory_word, _draw_victory_top,
// _draw_result_band, _draw_break_score, split_band_rect, _draw_split_score, _draw_sparks, _their_name,
// _draw_kill_banner, _draw_knock_banner, _draw_out_banner, _draw_center_text, _draw_tips, _draw_team_matchup,
// team_matchup_lines). DUO / SQUAD's SPECTATING card is the team layer's (HudTeam).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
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
        readonly TextPart[] roundParts = new TextPart[2];
        readonly TextPart[] areaParts = new TextPart[2];
        readonly TextPart[] elimParts = new TextPart[2];
        readonly TextPart[] dmgParts = new TextPart[2];
        readonly Vector2[] diamond = new Vector2[5];
        readonly Upper specName = new Upper(), mineName = new Upper(), theirName = new Upper(), elimName = new Upper();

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

        /// Prep phase with the pick panel closed: PREPARE + big red countdown.
        void DrawPrep(ICanvas2D ci, Vector2 vs, double u)
        {
            if (arena == null || editorMode || arena.Phase != 0 || panels.PickOpen)
                return;
            double left = Math.Max(arena.PrepLeft, 0.0);
            int n = (int)Math.Ceiling(left);
            if (n <= 0)
                return;
            double frac = left - Math.Floor(left);
            double pop = 1.0 + 0.3 * GMath.Clampf((frac - 0.8) / 0.2, 0.0, 1.0);
            double cx = vs.x * 0.5;
            HudDraw.Text(ci, "PREPARE", P(cx, vs.y * 0.215), (int)(0.042 * u), new Color(1f, 1f, 1f, 0.95f), 1, 4, "bold");
            HudDraw.TextPopped(ci, Num(n), P(cx, vs.y * 0.315), (int)(0.15 * u), pop, new Color(1.0f, 0.2f, 0.16f), 1, 6, "title");
            IFighterView b = arena.Bot;
            if (HasTeam)
            {
                DrawTeamMatchup(ci, vs, u);
            }
            else if (player != null && b != null)
            {
                // The match-up on a dark plate: readable over the bright, red-tinted alcove.
                matchup[0] = new TextPart(PlayerName(), new Color(0.62f, 0.86f, 1.0f));
                matchup[1] = new TextPart("   VS   ", new Color(1f, 1f, 1f, 0.85f));
                matchup[2] = new TextPart(b.DisplayName ?? "", new Color(1.0f, 0.72f, 0.52f));
                int mfs = (int)(0.032 * u);
                double mw = HudDraw.PartsWidth(ci, matchup, mfs);
                double my = vs.y * 0.415;
                HudDraw.Plate(ci, Rc(cx - mw * 0.5 - 0.09 * u, my - 0.032 * u, mw + 0.18 * u, 0.064 * u), 0.62);
                HudDraw.TextParts(ci, matchup, P(cx, my), mfs, 1, 3, "bold");
            }
            string note = arena.PickNote ?? "";
            if (note != "")
                HudDraw.Text(ci, note, P(cx, vs.y * 0.49), (int)(0.03 * u), new Color(1.0f, 0.86f, 0.35f), 1, 3, "bold");
        }

        // team_matchup_lines' parts, made again when a member or a name changes (MatchupSame)
        readonly List<IFighterView> matchupFighters = new List<IFighterView>(10);
        readonly List<string> matchupNames = new List<string>(10);
        readonly TextPart[] matchupBlue = new TextPart[2], matchupOrange = new TextPart[2];
        readonly TextPart[] matchupOne = new TextPart[5], matchupTwo = new TextPart[3];
        static readonly TextPart VsOne = new TextPart("   VS   ", new Color(1f, 1f, 1f, 0.85f));
        static readonly TextPart VsTwo = new TextPart("VS   ", new Color(1f, 1f, 1f, 0.85f));

        /// DUO / SQUAD prep: "BLUE: A, B  VS  ORANGE: C, D" on a dark plate (two lines when one would not fit the
        /// screen).
        void DrawTeamMatchup(ICanvas2D ci, Vector2 vs, double u)
        {
            if (!MatchupSame())
                BuildMatchup();
            int mfs = (int)(0.03 * u);
            double room = vs.x * 0.92;
            double cx = vs.x * 0.5;
            double my = vs.y * 0.415;
            double mw = HudDraw.PartsWidth(ci, matchupOne, mfs);
            if (mw <= room)
            {
                HudDraw.Plate(ci, Rc(cx - mw * 0.5 - 0.06 * u, my - 0.03 * u, mw + 0.12 * u, 0.06 * u), 0.62);
                HudDraw.TextParts(ci, matchupOne, P(cx, my), mfs, 1, 3, "bold");
                return;
            }
            double w = Math.Max(HudDraw.PartsWidth(ci, matchupBlue, mfs), HudDraw.PartsWidth(ci, matchupTwo, mfs));
            if (w > room)
            {
                mfs = Math.Max(10, (int)(mfs * room / w));
                w = room;
            }
            HudDraw.Plate(ci, Rc(cx - w * 0.5 - 0.05 * u, my - 0.035 * u, w + 0.1 * u, 0.1 * u), 0.62);
            HudDraw.TextParts(ci, matchupBlue, P(cx, my - 0.005 * u), mfs, 1, 3, "bold");
            HudDraw.TextParts(ci, matchupTwo, P(cx, my + 0.04 * u), mfs, 1, 3, "bold");
        }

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
                line[0] = new TextPart(side == 0 ? "BLUE: " : "ORANGE: ", side == 0 ? HudDraw.BLUE : HudDraw.ORANGE);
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

        /// Eliminated and following the killer's view: SPECTATING and their name at the bottom right (the controls are
        /// hidden then; the kill feed keeps the bottom centre), with a small row of what this player still carried when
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
            string nm = specName.Of(who.DisplayName);
            int fs = (int)(0.03 * u);
            int lfs = (int)(0.022 * u);
            GDict kit = player.KitAtDeath;
            string friend = SpectateFriendState(who);
            double w = Math.Max(Math.Max(HudDraw.TextWidth(ci, nm, fs, "bold"), HudDraw.TextWidth(ci, "SPECTATING", lfs, "bold")) + 0.12 * u,
                !kit.IsEmpty() || friend != "" ? 0.36 * u : 0.0);
            double h = 0.085 * u + (!kit.IsEmpty() ? 0.05 * u : 0.0) + (friend != "" ? 0.075 * u : 0.0);
            Vector2 c = P(vs.x - w * 0.5 - 0.06 * u, vs.y * 0.8);
            double top = Math.Min(c.y - 0.04 * u, vs.y - 0.02 * u - h);
            HudDraw.Plate(ci, Rc(c.x - w * 0.5, top, w, h), 0.7);
            HudDraw.Text(ci, "SPECTATING", P(c.x, top + 0.025 * u), lfs, HudDraw.YELLOW, 1, 2, "bold");
            HudDraw.Text(ci, nm, P(c.x, top + 0.062 * u), fs, Color.white, 1, 2, "bold");
            double y = top + 0.085 * u;
            if (!kit.IsEmpty())
            {
                // [wall] n   [frag] n   [medkit] n, centred under the name
                double step = 0.1 * u;
                double x0 = c.x - step * (KitIcons.Length - 1) * 0.5;
                double iy = y + 0.024 * u;
                for (int i = 0; i < KitIcons.Length; i++)
                {
                    double ix = x0 + step * i;
                    int n = (int)GV.Int(kit.Get(KitKeys[i], 0L));
                    Color col = n > 0 ? new Color(1f, 1f, 1f, 0.92f) : new Color(1f, 1f, 1f, 0.35f);
                    HudDraw.Icon(ci, HudDraw.Tex(KitIcons[i]), P(ix - 0.018 * u, iy), P(0.034 * u, 0.034 * u), col);
                    HudDraw.Text(ci, TimesText(n), P(ix + 0.004 * u, iy), (int)(0.02 * u), col, 0, 2, "bold");
                }
                y += 0.05 * u;
            }
            if (friend != "")
            {
                Rect br = Rc(c.x - w * 0.5 + 0.03 * u, y + 0.008 * u, w - 0.06 * u, 0.06 * u);
                bool on = friend == "add";
                ci.DrawRect(br, on ? A(UiKit.ACCENT, 0.95) : new Color(0.3f, 0.3f, 0.32f, 0.75f));
                string caption = friend == "add" ? "ADD FRIEND" : friend == "sent" ? "REQUEST SENT" : friend == "friends" ? "FRIENDS" : "";
                HudDraw.Text(ci, caption, br.center, (int)(0.024 * u), on ? UiKit.INK : new Color(1f, 1f, 1f, 0.6f), 1, 0, "bold");
                if (on)
                    specFriendRect = br;
            }
        }

        /// The 1 vs 1 player is out of the round: a small card at the bottom left while it spectates: "ELIMINATED BY
        /// <NAME>" over a row with the killer's name, the gun (its silhouette and name) and the damage that player dealt
        /// this one this round; the zone, a fall or the player's own frag read "ELIMINATED BY THE ZONE" / "... A FALL"
        /// / "... YOUR OWN FRAG".
        void DrawEliminatedBy(ICanvas2D ci, Vector2 vs, double u)
        {
            if (HasTeam || arena == null || player == null || player.Alive || arena.Phase < 2)
                return;
            GDict e = arena.EliminatedBy;
            if (e == null || e.IsEmpty())
                return;
            string cause = GV.Str(e.Get("cause", ""));
            string byName = elimName.Of(GV.Str(e.Get("name", "")));
            string what;
            string line;
            switch (cause)
            {
                case "zone": what = "THE ZONE"; line = "OUTSIDE THE SAFE ZONE TOO LONG"; break;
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
            HudDraw.Plate(ci, r, 0.78);
            ci.DrawRect(Rc(r.x, r.y, 0.008 * u, r.height), HudDraw.RED);
            double tx = r.x + 0.03 * u * k;
            double ty = r.y + 0.035 * u;
            elimParts[0] = new TextPart("ELIMINATED BY ", new Color(0.78f, 0.8f, 0.84f));
            elimParts[1] = new TextPart(what, new Color(1.0f, 0.5f, 0.45f));
            HudDraw.TextParts(ci, elimParts, P(tx, ty), fs, 0, 2, "bold");
            ci.DrawLine(P(tx, ty + 0.025 * u), P(r.xMax - 0.03 * u * k, ty + 0.025 * u), new Color(1f, 1f, 1f, 0.14f), 1f);
            double ry = r.y + h * 0.68;
            if (cause == "gun" || cause == "frag")
            {
                int nfs = (int)(0.028 * u * k);
                double nw = Math.Min(HudDraw.TextWidth(ci, byName, nfs, "bold"), 0.17 * u * k);
                HudDraw.Text(ci, byName, P(tx, ry), FitFs(ci, byName, nfs, 0.17 * u * k), Color.white, 0, 2, "bold");
                double gx = tx + nw + 0.03 * u * k;
                Texture2D t = cause == "frag" ? HudDraw.Tex("item_grenade") : HudDraw.WeaponTex(HudKit.Def(GV.Str(e.Get("gun_id", ""))));
                HudDraw.Icon(ci, t, P(gx + 0.04 * u * k, ry), P(0.08 * u * k, 0.04 * u * k), new Color(1f, 1f, 1f, 0.92f));
                HudDraw.Text(ci, GV.Str(e.Get("gun", "")), P(gx + 0.09 * u * k, ry), (int)(0.022 * u * k), new Color(0.78f, 0.8f, 0.84f), 0, 2, "semi");
                dmgParts[0] = new TextPart("DMG ", new Color(0.78f, 0.8f, 0.84f));
                dmgParts[1] = new TextPart(Num((int)GV.Int(e.Get("damage", 0L))), HudDraw.YELLOW);
                HudDraw.TextParts(ci, dmgParts, P(r.xMax - 0.03 * u * k, ry), nfs, 2, 2, "bold");
            }
            else if (line != "")
            {
                HudDraw.Text(ci, line, P(tx, ry), FitFs(ci, line, (int)(0.022 * u * k), r.width - 0.05 * u * k), new Color(0.78f, 0.8f, 0.84f), 0, 2, "semi");
            }
        }

        /// The ELIMINATED BY card's rectangle: bottom left, at most 0.56u wide and ending at least 0.01u before the HP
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

        /// "ROUND n / AREA: name" (or the sub-line: MATCH POINT! / FINAL ROUND) on a band fading from blue (left) to
        /// orange (right), `age` s after it came and `left` s before it goes (it slides in and fades out).
        void DrawRoundBand(ICanvas2D ci, Vector2 vs, double u, int roundN, string area, string sub, double age, double left)
        {
            double a = GMath.Clampf(age / 0.18, 0.0, 1.0) * GMath.Clampf(left / 0.4, 0.0, 1.0);
            double slide = (1.0 - GMath.Ease(GMath.Clampf(age / 0.28, 0.0, 1.0), 0.35)) * vs.x * 0.12;
            double h = 0.13 * u;
            double y0 = vs.y * 0.3;
            double w = Math.Min(vs.x * 0.66, 1.3 * u);
            double x0 = (vs.x - w) * 0.5 - slide;
            double xm = x0 + w * 0.5;
            double sk = h * 0.18;
            Color blue = A(HudDraw.BLUE, 0.88 * a);
            Color orange = A(HudDraw.ORANGE, 0.88 * a);
            double fade = w * 0.22;
            Quad(ci, P(x0, y0), P(x0 + fade, y0), P(x0 + fade, y0 + h), P(x0, y0 + h), A(blue, 0.0), blue, blue, A(blue, 0.0));
            quad[0] = P(x0 + fade, y0);
            quad[1] = P(xm + sk, y0);
            quad[2] = P(xm - sk, y0 + h);
            quad[3] = P(x0 + fade, y0 + h);
            ci.DrawColoredPolygon(quad, blue);
            quad[0] = P(xm + sk, y0);
            quad[1] = P(x0 + w - fade, y0);
            quad[2] = P(x0 + w - fade, y0 + h);
            quad[3] = P(xm - sk, y0 + h);
            ci.DrawColoredPolygon(quad, orange);
            Quad(ci, P(x0 + w - fade, y0), P(x0 + w, y0), P(x0 + w, y0 + h), P(x0 + w - fade, y0 + h), orange, A(orange, 0.0),
                A(orange, 0.0), orange);
            ci.DrawLine(P(x0 + fade, y0), P(x0 + w - fade, y0), new Color(1f, 1f, 1f, (float)(0.25 * a)), 1.5f);
            ci.DrawLine(P(x0 + fade, y0 + h), P(x0 + w - fade, y0 + h), new Color(1f, 1f, 1f, (float)(0.25 * a)), 1.5f);
            Vector2 tc = P(xm, y0 + h * 0.4);
            roundParts[0] = new TextPart("ROUND ", Color.white);
            roundParts[1] = new TextPart(Num(roundN), HudDraw.YELLOW);
            HudDraw.TextParts(ci, roundParts, tc, (int)(0.078 * u), 1, 3, "bold", a);
            if (!string.IsNullOrEmpty(sub))
            {
                HudDraw.Text(ci, sub, P(xm, y0 + h * 0.8), (int)(0.032 * u), A(HudDraw.YELLOW, a), 1, 2, "bold");
            }
            else
            {
                areaParts[0] = new TextPart("AREA: ", new Color(1f, 1f, 1f, 0.95f));
                areaParts[1] = new TextPart(area ?? "", HudDraw.YELLOW);
                HudDraw.TextParts(ci, areaParts, P(xm, y0 + h * 0.8), (int)(0.03 * u), 1, 2, "bold", a);
            }
        }

        /// The break between rounds, step by step (show_break): the result band near the top, the dimmed screen with
        /// the score plates, the next round's band.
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
            DrawSplitScore(ci, vs, u, cy + 0.17 * u, a, mine, theirs, 0, -1.0);
        }

        /// VICTORY (yellow) / DEFEAT (grey) / DRAW, TIME UP (white) on a dark band at y 0.15 that fades at both ends,
        /// `sub` ("ROUND n", or the match's end line) under the word; it fades in, no pop.
        void DrawResultBand(ICanvas2D ci, Vector2 vs, double u, string title, string sub, double age, double left)
        {
            double a = GMath.Clampf(age / 0.25, 0.0, 1.0) * GMath.Clampf(left / 0.35, 0.0, 1.0);
            Color col = title.StartsWith("VICTORY", StringComparison.Ordinal) ? HudDraw.YELLOW
                : title == "DEFEAT" ? new Color(0.8f, 0.82f, 0.85f) : Color.white;
            double cy = vs.y * 0.15;
            double h = 0.12 * u;
            double w = Math.Min(vs.x * 0.7, 1.4 * u);
            double x0 = (vs.x - w) * 0.5;
            double fade = w * 0.3;
            var bg = new Color(0.03f, 0.04f, 0.06f, (float)(0.72 * a));
            double y0 = cy - h * 0.5;
            Quad(ci, P(x0, y0), P(x0 + fade, y0), P(x0 + fade, y0 + h), P(x0, y0 + h), A(bg, 0.0), bg, bg, A(bg, 0.0));
            ci.DrawRect(Rc(x0 + fade, y0, w - fade * 2.0, h), bg);
            Quad(ci, P(x0 + w - fade, y0), P(x0 + w, y0), P(x0 + w, y0 + h), P(x0 + w - fade, y0 + h), bg, A(bg, 0.0), A(bg, 0.0), bg);
            Color line = A(col, 0.55 * a);
            ci.DrawLine(P(x0 + fade * 0.5, y0), P(x0 + w - fade * 0.5, y0), line, 1.5f);
            ci.DrawLine(P(x0 + fade * 0.5, y0 + h), P(x0 + w - fade * 0.5, y0 + h), line, 1.5f);
            HudDraw.Text(ci, title, P(vs.x * 0.5, cy - h * 0.1), (int)(0.075 * u), A(col, a), 1, 4, "title");
            if (!string.IsNullOrEmpty(sub))
                HudDraw.Text(ci, sub, P(vs.x * 0.5, cy + h * 0.34), FitFs(ci, sub, (int)(0.024 * u), w * 0.6),
                    new Color(1f, 1f, 1f, (float)(0.8 * a)), 1, 2, "bold");
        }

        /// The break's score step, like the reference: the screen dimmed near black, one wide split band with both
        /// numbers by our centre glyph, the names at its ends and the round's result over it; the number that changed
        /// flashes with a burst of sparks at the tick (RoundRules.BREAK_TICK_AT).
        void DrawBreakScore(ICanvas2D ci, Vector2 vs, double u, double age, double left)
        {
            double a = GMath.Clampf(age / 0.3, 0.0, 1.0) * GMath.Clampf(left / 0.3, 0.0, 1.0);
            ci.DrawRect(new Rect(Vector2.zero, vs), new Color(0f, 0f, 0f, (float)(0.92 * a)));
            double tick = breakState.Age - RoundRules.BREAK_TICK_AT;
            int flashSide = tick < 0.0 ? 0 : breakState.Won;
            DrawSplitScore(ci, vs, u, vs.y * 0.5, a, BreakScore(true), BreakScore(false), flashSide, tick);
            string title = breakState.Title ?? "";
            HudDraw.Text(ci, title, P(vs.x * 0.5, vs.y * 0.5 - 0.15 * u), (int)(0.05 * u),
                A(title.StartsWith("VICTORY", StringComparison.Ordinal) ? HudDraw.YELLOW : new Color(0.86f, 0.88f, 0.9f), a), 1, 3, "heavy");
        }

        /// The split score band centred at height `cy` (x 0.12-0.93 of the width).
        public static Rect SplitBandRect(Vector2 vs, double u, double cy)
        {
            double h = 0.14 * u;
            return Rc(vs.x * 0.12, cy - h * 0.5, vs.x * 0.81, h);
        }

        /// The split score band: blue (yours) | orange (theirs), the numbers by the centre glyph, the names at the ends.
        /// `flashSide` 1: your number flashes and sparks (-1 theirs, 0 none), `tick` s after the change.
        void DrawSplitScore(ICanvas2D ci, Vector2 vs, double u, double cy, double a, int mine, int theirs, int flashSide, double tick)
        {
            Rect r = SplitBandRect(vs, u, cy);
            double cx = vs.x * 0.5;
            double fade = r.width * 0.12;
            Color blue = A(HudDraw.BLUE, 0.92 * a);
            Color orange = A(HudDraw.ORANGE, 0.92 * a);
            Quad(ci, r.position, P(r.x + fade, r.y), P(r.x + fade, r.yMax), P(r.x, r.yMax), A(blue, 0.0), blue, blue, A(blue, 0.0));
            ci.DrawRect(Rc(r.x + fade, r.y, cx - r.x - fade, r.height), blue);
            ci.DrawRect(Rc(cx, r.y, r.xMax - fade - cx, r.height), orange);
            Quad(ci, P(r.xMax - fade, r.y), P(r.xMax, r.y), P(r.xMax, r.yMax), P(r.xMax - fade, r.yMax), orange, A(orange, 0.0),
                A(orange, 0.0), orange);
            ci.DrawRect(Rc(r.x + fade, r.y, r.width - fade * 2.0, r.height * 0.4), new Color(1f, 1f, 1f, (float)(0.1 * a)));
            // Our centre glyph: a dark diamond with a white rim and three claw marks.
            double g = r.height * 0.62;
            diamond[0] = P(cx, cy - g);
            diamond[1] = P(cx + g * 0.8, cy);
            diamond[2] = P(cx, cy + g);
            diamond[3] = P(cx - g * 0.8, cy);
            for (int i = 0; i < 4; i++)
                quad[i] = diamond[i];
            ci.DrawColoredPolygon(quad, new Color(0.06f, 0.07f, 0.09f, (float)(0.95 * a)));
            diamond[4] = diamond[0];
            ci.DrawPolyline(diamond, new Color(1f, 1f, 1f, (float)(0.85 * a)), (float)Math.Max(2.0, 0.004 * u), true);
            for (int k = 0; k < 3; k++)
            {
                double dx = (k - 1) * g * 0.22;
                ci.DrawLine(P(cx + dx + g * 0.1, cy - g * 0.38), P(cx + dx - g * 0.1, cy + g * 0.38), new Color(1f, 1f, 1f, (float)(0.9 * a)),
                    (float)Math.Max(2.0, 0.005 * u), true);
            }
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
                HudDraw.Text(ci, nm, P(nx, cy), FitFs(ci, nm, (int)(0.028 * u), r.width * 0.22), new Color(1f, 1f, 1f, (float)(0.95 * a)),
                    mineSide ? 0 : 2, 3, "bold");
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

        /// Elimination badge (our own emblem) with HEADSHOT / ELIMINATED and the victim's name plate.
        void DrawKillBanner(ICanvas2D ci, Vector2 vs, double u)
        {
            double t = killBanner.T;
            string step = BreakStep();
            if (t <= 0.0 || (step != "" && step != "beat") || ResultTitle() != "")
                return;                    // (the result band takes over from the badge)
            double age = KILL_BANNER_TIME - t;
            double a = GMath.Clampf(age / 0.12, 0.0, 1.0) * GMath.Clampf(t / 0.35, 0.0, 1.0);
            double pop = 1.0;
            Vector2 c = P(vs.x * 0.5, vs.y * 0.17);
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
            // Small and still (no glow, no pulse, no pop): a headshot kill only tints the badge red and puts the head
            // target on it.
            double bs = 0.12 * u;
            bool head = killBanner.Head;
            if (killBanner.Beaten)
            {
                DrawBeatenBanner(ci, P(c.x, c.y + bs * 0.5 + 0.022 * u), u, a);
                return;
            }
            HudDraw.Icon(ci, HudDraw.Tex("badge_elim"), c, P(bs, bs), head ? new Color(1.0f, 0.62f, 0.55f, (float)a) : new Color(1f, 1f, 1f, (float)a));
            if (head)
            {
                HudDraw.Disk(ci, c, bs * 0.17, new Color(0.55f, 0.05f, 0.03f, (float)(0.9 * a)));
                HudDraw.Icon(ci, HudDraw.Tex("v_headshot"), c, P(bs * 0.27, bs * 0.27), new Color(1.0f, 0.86f, 0.8f, (float)a));
            }
            // One dark plate under the badge holds both lines (HEADSHOT / ELIMINATED, then the name of the man beaten), so
            // they stay readable over a bright hall or the character's raised arms.
            string label = !string.IsNullOrEmpty(killBanner.Word) ? killBanner.Word : head ? "HEADSHOT" : "ELIMINATED";
            int lfs = (int)(0.03 * u);
            string nm = killBanner.NameUpper ?? "";
            int fs = (int)(0.026 * u);
            double ty = c.y + bs * 0.5 + 0.022 * u;
            double pw = Math.Max(HudDraw.TextWidth(ci, label, lfs, "bold"), HudDraw.TextWidth(ci, nm, fs, "bold")) + 0.2 * u;
            HudDraw.Plate(ci, Rc(c.x - pw * 0.5, ty - 0.024 * u, pw, 0.09 * u), 0.72 * a);
            HudDraw.Text(ci, label, P(c.x, ty), lfs, A(head ? HudDraw.FEED_HEAD : Color.white, a), 1, 3, "bold");
            double lineY = ty + 0.026 * u;
            ci.DrawRect(Rc(c.x - pw * 0.3, lineY, pw * 0.6, Math.Max(1.5, 0.003 * u)), A(HudDraw.KILL_RED, a));
            HudDraw.Text(ci, nm, P(c.x, lineY + 0.025 * u), fs, new Color(1f, 1f, 1f, (float)a), 1, 2, "bold");
        }

        /// The player is out of a DUO / SQUAD's round: the badge's plate without its emblem (that one is for a man beaten),
        /// ELIMINATED BY in the feed's red over who did it.
        void DrawBeatenBanner(ICanvas2D ci, Vector2 at, double u, double a)
        {
            string nm = killBanner.NameUpper ?? "";
            int lfs = (int)(0.026 * u), fs = (int)(0.03 * u);
            double pw = Math.Max(HudDraw.TextWidth(ci, killBanner.Word, lfs, "bold"), HudDraw.TextWidth(ci, nm, fs, "bold")) + 0.14 * u;
            HudDraw.Plate(ci, Rc(at.x - pw * 0.5, at.y - 0.024 * u, pw, 0.09 * u), 0.72 * a);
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
            double pw = Math.Max(HudDraw.TextWidth(ci, nm, fs, "bold"), HudDraw.TextWidth(ci, "KNOCKED", lfs, "bold")) + 0.14 * u;
            HudDraw.Plate(ci, Rc(c.x - pw * 0.5, ty - 0.026 * u, pw, 0.088 * u), 0.66 * a);
            HudDraw.Text(ci, "KNOCKED", P(c.x, ty), lfs, A(red, a), 1, 3, "bold");
            HudDraw.Text(ci, nm, P(c.x, ty + 0.037 * u), fs, new Color(1f, 1f, 1f, (float)a), 1, 2, "bold");
        }

        /// out_banner's plate: a small disk with what took them out (the zone's blue for the zone) and one line,
        /// "<NAME>" over "CAUGHT IN THE ZONE" (OUT_LINES), smaller and calmer than a kill's badge.
        void DrawOutBanner(ICanvas2D ci, Vector2 c, double u, double a, string cause)
        {
            Color tint = cause == "zone" ? new Color(0.45f, 0.72f, 1.0f) : new Color(0.86f, 0.86f, 0.88f);
            double r = 0.042 * u;
            HudDraw.Disk(ci, c, r, new Color(0.04f, 0.06f, 0.1f, (float)(0.72 * a)));
            HudDraw.Ring(ci, c, r, A(tint, 0.9 * a), Math.Max(2.0, 0.005 * u));
            HudDraw.Icon(ci, HudDraw.Tex(OUT_ICONS.TryGetValue(cause, out string icon) ? icon : "v_zone"), c, P(r * 1.15, r * 1.15), A(tint, a));
            string line = OUT_LINES.TryGetValue(cause, out string l) ? l : "";
            string nm = killBanner.NameUpper ?? "";
            int fs = (int)(0.03 * u);
            int lfs = (int)(0.026 * u);
            double ty = c.y + r + 0.03 * u;
            double pw = Math.Max(HudDraw.TextWidth(ci, nm, fs, "bold"), HudDraw.TextWidth(ci, line, lfs, "bold")) + 0.14 * u;
            HudDraw.Plate(ci, Rc(c.x - pw * 0.5, ty - 0.024 * u, pw, 0.082 * u), 0.66 * a);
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
            double y = vs.y * (killBanner.T > 0.0 ? 0.47 : 0.36);
            if (roundBanner.T > 0.0)
                y = vs.y * 0.55;
            int fsize = (int)(center.Size * u / 720.0);
            Color col = center.Col;
            HudDraw.Text(ci, center.TextUpper, P(vs.x * 0.5, y), fsize, A(col, col.a * a), 1, Math.Max(4, fsize / 12), "title");
            // Sub-lines in capitals like the rest of the HUD; a line that only repeats the name already on the
            // elimination badge ("<NAME> ELIMINATED") is left out.
            string sub = center.SubUpper ?? "";
            string victim = killBanner.NameUpper ?? "";
            if (killBanner.T > 0.0 && victim != "" && sub.IndexOf(victim, StringComparison.Ordinal) >= 0)
                sub = "";
            if (sub != "")
                HudDraw.Text(ci, sub, P(vs.x * 0.5, y + fsize * 0.62), (int)(0.04 * u), new Color(1f, 1f, 1f, (float)a), 1, 4, "bold");
        }

        void DrawTips(ICanvas2D ci, Vector2 vs, double u)
        {
            if (tipsTime <= 0.0 || panels.PickOpen || matchOver)
                return;
            double a = GMath.Clampf(tipsTime, 0.0, 1.0);
            GVec2 g = Vs;
            for (int i = 0; i < TIPS.GetLength(0); i++)
            {
                if (!(layout.Get(TIPS[i, 0]) is GDict w))
                    continue;
                GVec2 c = HudLayout.Center(w, g);
                double r = HudLayout.Radius(w, g);
                Vector2 at = P(c.x, c.y + r + 0.022 * u);
                if (at.y > vs.y - 0.02 * u)
                    at = P(c.x, c.y - (r + 0.022 * u));
                HudDraw.Text(ci, TIPS[i, 1], at, (int)(0.02 * u), A(HudDraw.YELLOW, a), 1, 3, "bold");
            }
        }
    }
}
