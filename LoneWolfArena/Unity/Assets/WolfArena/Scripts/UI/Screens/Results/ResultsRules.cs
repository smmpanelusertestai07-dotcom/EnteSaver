using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/results_screen.gd's static helpers and constants (what the results screen writes and decides, apart from
    /// its drawing): the table columns, the side names, the taglines, the honour tag, the title palette, the sides of a
    /// match, the rows' number formats, the paid challenge's outcome line, who the other player of an online team match
    /// is and when the results offer PLAY AGAIN TOGETHER / REMATCH.
    /// </summary>
    public static class ResultsRules
    {
        /// <summary>The 1 vs 1 table's columns (value labels: ValueName(column)). Nobody counts assists, so there is no A.</summary>
        public static readonly string[] COLUMNS = { "K / D", "DAMAGE", "HEADSHOTS", "ACCURACY", "TIME", "HP LEFT" };
        /// <summary>A team's: what every row has a number for (how well the others aimed nobody tells a phone).</summary>
        public static readonly string[] TEAM_COLUMNS = { "K / D", "DAMAGE", "KNOCKS", "REVIVES", "HEADSHOTS" };
        public const float NAME_W = 250f;
        public const float MEDAL_SCALE = 0.62f;
        public const int INVITE_DELAY_MS = 700;
        public const int AWAIT_MS = 12000;
        public const int GUEST_GRACE_MS = 2500;
        public const int REMATCH_GREY_MS = 5000;

        /// <summary>No name says a colour: a side is blue on its own phones and orange on the other's.</summary>
        public static readonly string[] SIDE_NAMES =
        {
            "IRON WOLVES", "RIVER FANGS", "STORM RIDERS", "MIDNIGHT FOXES", "STEEL JACKALS", "ASH RAVENS",
            "GHOST PACK", "EMBER CLAWS", "FROST HOUNDS", "RUST VIPERS", "THUNDER MAWS", "SILENT TALONS", "CINDER BEARS",
            "NEON LYNX", "GRIM COYOTES", "SAND HAWKS", "VOLT SHARKS", "DUSK PANTHERS", "NIGHT OWLS", "STONE SCORPIONS",
        };

        public static readonly IReadOnlyDictionary<string, string[]> TAGLINES = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "victory", new[] { "THE ARENA IS YOURS", "LAST ONE STANDING", "CLEAN WORK, WOLF", "THE PACK FOLLOWS YOU" } },
            { "defeat", new[] { "SHAKE IT OFF AND HUNT AGAIN", "THIS ONE GOT AWAY", "EVERY WOLF FALLS ONCE", "THE NEXT ROUND IS YOURS" } },
            { "draw", new[] { "NEITHER SIDE BACKED DOWN", "DEAD EVEN", "A STANDOFF TO REMEMBER" } },
            { "invalid", new[] { "THIS MATCH DOES NOT COUNT" } },
        };

        public const string INVALID_NOTE = "INTEGRITY CHECK FAILED  -  THIS MATCH DOES NOT COUNT";

        /// <summary>result.kind: invalid, draw, victory or defeat.</summary>
        public static string KindOf(GDict r) =>
            GV.Truthy(r.Get("invalid", false)) ? "invalid" : GV.Truthy(r.Get("draw", false)) ? "draw" : GV.Truthy(r.Get("won", false)) ? "victory" : "defeat";

        public static string TitleText(string kind)
        {
            switch (kind)
            {
                case "victory": return "VICTORY";
                case "defeat": return "DEFEAT";
                case "draw": return "DRAW";
                default: return "INVALID";
            }
        }

        /// <summary>The title's fade (gradient_text_material's height), and where its 80 px letters are in its 96 px line: the capitals'
        /// top edge and the baseline.</summary>
        public const float TITLE_FADE = 118f, TITLE_TOP = 20.7f, TITLE_BASE = 75.5f;

        /// <summary>_palette: [title top, title bottom, medal light, medal dark].</summary>
        public static Color[] Palette(string kind)
        {
            switch (kind)
            {
                case "victory":
                    return new[] { new Color(1f, 0.97f, 0.8f), new Color(1f, 0.70f, 0.08f), new Color(1f, 0.84f, 0.32f), new Color(0.78f, 0.48f, 0.02f) };
                case "defeat":
                    return new[] { new Color(0.86f, 0.86f, 0.88f), new Color(0.52f, 0.53f, 0.56f), new Color(0.66f, 0.67f, 0.70f), new Color(0.33f, 0.34f, 0.37f) };
                case "draw":
                    return new[] { new Color(1f, 1f, 1f), new Color(0.78f, 0.84f, 0.92f), new Color(0.86f, 0.9f, 0.96f), new Color(0.45f, 0.52f, 0.62f) };
                default:
                    return new[] { new Color(1f, 0.62f, 0.55f), new Color(0.86f, 0.18f, 0.14f), new Color(0.95f, 0.4f, 0.32f), new Color(0.55f, 0.1f, 0.08f) };
            }
        }

        /// <summary>From how much damage on a match has a badge for it, and how many knocks and revives.</summary>
        public const long HEAVY_FIRE = 500, HARD_HITTER = 3, LIFELINE = 2;

        static long Num(GDict r, string key, long none = 0L) => GV.Int(r.Get(key, none));

        static bool Is(GDict r, string key) => GV.Truthy(r.Get(key, false));

        /// <summary>The rounds of a match that was played to its end: false where somebody left or it was called off, and for a match of
        /// one round, whose score says nothing.</summary>
        static bool PlayedOut(GDict r, out long own, out long their)
        {
            own = Num(r, "score_player");
            their = Num(r, "score_bot");
            return !Is(r, "invalid") && !Is(r, "opponent_left") && !Is(r, "left") && !Is(r, "ended") && Math.Max(own, their) > 1;
        }

        /// <summary>honour(result): the badge over the XP, the first that fits what the player did; "" where nothing does (and for an
        /// INVALID match): a badge everybody gets says nothing.</summary>
        public static string Honour(GDict r)
        {
            if (Is(r, "invalid")) return "";
            bool won = Is(r, "won"), full = PlayedOut(r, out long own, out long their);
            long hp = Num(r, "hp_left"), damage = Num(r, "damage");
            if (won && full && their == 0) return "CLEAN SWEEP";
            if (Num(r, "headshots") >= 2) return "SHARPSHOOTER";
            // (whoever's opponent left before a shot fell was not hard to hit)
            if (Num(r, "taken", 999L) < 50 && hp > 0 && !(Is(r, "opponent_left") && damage == 0)) return "UNTOUCHABLE";
            if (won && hp > 0 && hp < 30) return "CLUTCH";
            if (Num(r, "revives") >= LIFELINE) return "LIFELINE";
            if (Num(r, "knocks") >= HARD_HITTER) return "HARD HITTER";
            if (!won && full && their == own + 1) return "TO THE WIRE";
            return damage >= HEAVY_FIRE ? "HEAVY FIRE" : "";
        }

        /// <summary>What the badge is for, with the match's own number.</summary>
        public static string HonourNote(string tag, GDict r)
        {
            switch (tag)
            {
                case "CLEAN SWEEP": return Num(r, "score_player") + " - 0";
                case "SHARPSHOOTER": return Num(r, "headshots") + " HEADSHOTS";
                case "UNTOUCHABLE": return Num(r, "taken") + " DAMAGE TAKEN";
                case "CLUTCH": return "WON WITH " + Num(r, "hp_left") + " HP";
                case "LIFELINE": return Num(r, "revives") + " REVIVES";
                case "HARD HITTER": return Num(r, "knocks") + " KNOCKS";
                case "TO THE WIRE": return "LOST " + Num(r, "score_player") + " - " + Num(r, "score_bot");
                case "HEAVY FIRE": return Num(r, "damage") + " DAMAGE";
                default: return "";
            }
        }

        public static string HonourIcon(string tag)
        {
            switch (tag)
            {
                case "CLEAN SWEEP": return "v_trophy";
                case "SHARPSHOOTER": return "v_headshot";
                case "UNTOUCHABLE": return "v_helmet";
                case "CLUTCH": return "v_medkit";
                case "LIFELINE": return "v_team_duo";
                case "TO THE WIRE": return "v_timer";
                case "HEAVY FIRE": return "v_fire";
                default: return "v_fist";
            }
        }

        /// <summary>The best player of the player's own side (`ally`) or of the other: the row with the most points, 100 a kill, 40 a knock
        /// and a revive, one for 4 damage; of two as good the lower slot. -1: nobody there did anything, or he left.</summary>
        public static int BestOf(IReadOnlyList<GDict> rows, bool ally)
        {
            int best = -1;
            long most = 0L, slot = 0L;
            for (int i = 0; i < rows.Count; i++)
            {
                GDict d = rows[i];
                if (GV.Truthy(d.Get("ally", d.Get("me", false))) != ally || GV.Str(d.Get("status", "")) == "left") continue;
                // (in quarters of a point: the damage's share is not cut)
                long points = 400L * Num(d, "kills") + 160L * (Num(d, "knocks") + Num(d, "revives")) + Num(d, "damage"), at = Num(d, "slot", i);
                if (points < most || points == 0L || (best >= 0 && points == most && at >= slot)) continue;
                best = i;
                most = points;
                slot = at;
            }
            return best;
        }

        /// <summary>side_names(seed): two different SIDE_NAMES, always the same pair for the same number.</summary>
        public static string[] SideNames(long seed)
        {
            var rng = new Pcg32((ulong)seed);
            long a = rng.RandiRange(0, SIDE_NAMES.Length - 1);
            long b = (a + rng.RandiRange(1, SIDE_NAMES.Length - 1)) % SIDE_NAMES.Length;
            return new[] { SIDE_NAMES[a], SIDE_NAMES[b] };
        }

        /// <summary>tagline(kind, seed): the line under the title.</summary>
        public static string Tagline(string kind, long seed)
        {
            var lines = TAGLINES.TryGetValue(kind, out var l) ? l : TAGLINES["draw"];
            return lines[(int)(Math.Abs(seed) % lines.Length)];
        }

        /// <summary>The line under the title: what the rounds say of a close match or a clean one, else tagline's.</summary>
        public static string TaglineOf(GDict r, string kind, long seed)
        {
            if (PlayedOut(r, out long own, out long their))
            {
                if (kind == "defeat" && their == own + 1) return "ONE ROUND AWAY";
                if (kind == "victory" && own == their + 1) return "WON ON THE LAST ROUND";
                if (kind == "victory" && their == 0) return "NOT ONE ROUND GIVEN";
            }
            return Tagline(kind, seed);
        }

        /// <summary>After a lost match: what was better than in the last one of the same kind (`history`: the profile's, this match first
        /// when it is recorded), "" when nothing was.</summary>
        public static string BetterThanLast(GDict r, System.Collections.IList history, bool recorded)
        {
            string mode = GV.Str(r.Get("mode_id", GameState.DEFAULT_MODE));
            long size = GV.Truthy(r.Get("team", false)) ? Num(r, "team_size") : 0L;
            for (int i = recorded ? 1 : 0; history != null && i < history.Count; i++)
            {
                if (!(history[i] is GDict last) || GV.Str(last.Get("mode", "")) != mode || Num(last, "size") != size) continue;
                string way = GV.Str(last.Get("result", ""));
                if (way != "won" && way != "lost" && way != "draw") continue;
                return Better("ROUND", Num(last, "score"), Num(r, "score_player")) ?? Better("KILL", Num(last, "kills"), Num(r, "kills"))
                    ?? Better("HEADSHOT", Num(last, "headshots"), Num(r, "headshots")) ?? Better("", Num(last, "damage"), Num(r, "damage")) ?? "";
            }
            return "";
        }

        static string Better(string what, long last, long now) => now <= last ? null
            : what == "" ? GStr.Format("LAST TIME %d DAMAGE, NOW %d", last, now)
            : GStr.Format("LAST TIME %d %s, NOW %d", last, last == 1 ? what : what + "S", now);

        /// <summary>sides_for(pair, team_match, swap): [this player's side name, the other side's].</summary>
        public static string[] SidesFor(string[] pair, GDict teamMatch, bool swap)
        {
            if (teamMatch != null && !teamMatch.IsEmpty())
            {
                int myTeam = 0;
                long slot = GV.Int(teamMatch.Get("my_slot", 0L));
                if (teamMatch.Get("roster") is List<object> roster)
                    foreach (var o in roster)
                        if (o is GDict e && GV.Int(e.Get("slot", -1L)) == slot)
                            myTeam = (int)Math.Max(0L, Math.Min(1L, GV.Int(e.Get("team", 0L))));
                return new[] { pair[myTeam], pair[1 - myTeam] };
            }
            return swap ? new[] { pair[1], pair[0] } : new[] { pair[0], pair[1] };
        }

        /// <summary>sides_for on the match server, where the seat says the player's team in every mode: [the name of side `side`, the
        /// other's] of the match's `pair`.</summary>
        public static string[] OwnFirst(string[] pair, int side) => new[] { pair[side], pair[1 - side] };

        /// <summary>The value under K / D.</summary>
        public static string Kd(GDict row) => Num(row, "kills") + " / " + Num(row, "deaths");

        /// <summary>value_name(column): "K / D" -> Value_KD, "HP LEFT" -> Value_HP_LEFT.</summary>
        public static string ValueName(string column) => "Value_" + column.Replace(" / ", "").Replace(" ", "_");

        /// <summary>_fmt: "time" as m:ss, else the rounded number ("%d" or "%d%%").</summary>
        public static string Fmt(double x, string fmt)
        {
            if (fmt == "time")
            {
                long s = (long)x;
                return (s / 60) + ":" + (s % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
            }
            string n = GMath.Roundi(x).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return fmt == "%d%%" ? n + "%" : n;
        }

        /// <summary>The ACCURACY of a scoreboard row that is not the player's own: "-" where nobody told this phone (no key: the match
        /// server's RESULT has nobody's shots).</summary>
        public static string Accuracy(GDict row) => row.Has("accuracy") ? Fmt(GV.Float(row["accuracy"]), "%d%%") : "-";

        /// <summary>won_line(text): a prize won ("+80 DIAMONDS WON").</summary>
        public static bool WonLine(string text) => text != null && text.StartsWith("+", StringComparison.Ordinal) && text.EndsWith(" WON", StringComparison.Ordinal);

        /// <summary>paid_team(team_match, kept): this player's side for a paid challenge's report.</summary>
        public static long PaidTeam(GDict teamMatch, long kept)
        {
            long slot = teamMatch == null ? -1L : GV.Int(teamMatch.Get("my_slot", -1L));
            if (teamMatch != null && teamMatch.Get("roster") is List<object> roster)
                foreach (var o in roster)
                    if (o is GDict e && GV.Int(e.Get("slot", -2L)) == slot)
                        return Math.Max(0L, Math.Min(1L, GV.Int(e.Get("team", 0L))));
            return kept;
        }

        /// <summary>other_player(tm): {"id", "name"} of the roster's human who is not this player, null for none.</summary>
        public static GDict OtherPlayer(GDict tm, GameState game)
        {
            if (tm == null || !(tm.Get("roster") is List<object> roster) || !GV.Truthy(tm.Get("online", false)))
                return null;
            foreach (var o in roster)
            {
                if (o is GDict e && !GV.Truthy(e.Get("bot", true)) && GV.Int(e.Get("slot", -1L)) != GV.Int(tm.Get("my_slot", 0L))
                    && game != null && game.IsPlayerId(e.Get("id")))
                    return new GDict { { "id", GV.Str(e.Get("id")) }, { "name", GV.Str(e.Get("name", "PLAYER")) } };
            }
            return null;
        }

        /// <summary>team_again_offered(r, tm): whether an online team match's results offer PLAY AGAIN TOGETHER / REMATCH.</summary>
        public static bool TeamAgainOffered(GDict r, GDict tm, GameState game)
        {
            if (GV.Truthy(tm.Get("multi", false))) return false;
            return OtherPlayer(tm, game) != null && AllStayed(r);
        }

        /// <summary>team_again_offered's test of the result: no forfeit, nobody LEFT, a match that did not end by itself and that counts.</summary>
        public static bool AllStayed(GDict r)
        {
            if (GV.Truthy(r.Get("opponent_left", false)) || GV.Truthy(r.Get("ended", false)) || GV.Truthy(r.Get("left", false))
                || GV.Truthy(r.Get("invalid", false)))
                return false;
            if (r.Get("rows") is List<object> rows)
                foreach (var o in rows)
                    if (o is GDict row && GV.Str(row.Get("status", "")) == "left")
                        return false;
            return true;
        }

        /// <summary>is_rematch_invite(inv, peer_id, wanted_team): an invite from the old opponent with the team wanted.</summary>
        public static bool IsRematchInvite(GDict inv, string peerId, GDict wantedTeam)
        {
            if (inv == null || string.IsNullOrEmpty(peerId) || GV.Str(inv.Get("id", "")) != peerId) return false;
            var team = inv.Get("team", new GDict()) as GDict;
            if (team == null) return false;
            wantedTeam ??= new GDict();
            return GV.Equal(team, wantedTeam);
        }

        /// <summary>_seed: Game.session's match_seed("sides") while Game.online, the same on both phones of a match over a session (a match
        /// without internet); null for none. A match on the match server has its own: IServerRematch.MatchSeed.</summary>
        public static long? SessionSeed(GameState game) =>
            game != null && game.Online && Arena.GameSession != null ? Arena.GameSession.MatchSeed("sides") : (long?)null;

        /// <summary>The seed a match's side names and tagline come from when there is no online session's: one made from the result.</summary>
        public static long SeedOf(GDict r)
        {
            string s = GV.Str(r.Get("mode_id", "")) + "|" + GV.Str(r.Get("enemy", "")) + "|" + GV.Int(r.Get("score_player", 0L)) + "|"
                + GV.Int(r.Get("score_bot", 0L)) + "|" + GV.Int(r.Get("damage", 0L)) + "|" + GMath.Roundi(GV.Float(r.Get("time", 0.0)) * 100.0);
            return GStr.Hash(s);
        }
    }
}
