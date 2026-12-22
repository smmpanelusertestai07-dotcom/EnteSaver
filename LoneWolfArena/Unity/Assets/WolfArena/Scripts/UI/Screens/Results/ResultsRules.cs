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
        /// <summary>The 1 vs 1 table's columns (value labels: ValueName(column)).</summary>
        public static readonly string[] COLUMNS = { "K/D/A", "DAMAGE", "HEADSHOTS", "ACCURACY", "TIME", "HP LEFT" };
        public static readonly string[] TEAM_COLUMNS = { "K/D/A", "DAMAGE", "KNOCKS", "REVIVES", "HS", "ACC" };
        public const float NAME_W = 250f;
        public const float MEDAL_SCALE = 0.62f;
        public const int INVITE_DELAY_MS = 700;
        public const int AWAIT_MS = 12000;
        public const int GUEST_GRACE_MS = 2500;
        public const int REMATCH_GREY_MS = 5000;

        /// <summary>SlotPanel.TEAM_NAMES: a custom room's two sides.</summary>
        public static readonly string[] TEAM_NAMES = { "BLUE", "ORANGE" };

        public static readonly string[] SIDE_NAMES =
        {
            "IRON WOLVES", "RED FANGS", "STORM RIDERS", "MIDNIGHT FOXES", "STEEL JACKALS", "ASH RAVENS",
            "GHOST PACK", "EMBER CLAWS", "FROST HOUNDS", "RUST VIPERS", "THUNDER MAWS", "SILENT TALONS", "CINDER BEARS",
            "NEON LYNX", "GRIM COYOTES", "SAND HAWKS", "VOLT SHARKS", "DUSK PANTHERS", "CRIMSON OWLS", "JADE SCORPIONS",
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
        public const float TITLE_FADE = 118f, TITLE_TOP = 16f, TITLE_BASE = 72f;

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

        /// <summary>honour(result): the tag under the XP, "" for an INVALID match.</summary>
        public static string Honour(GDict r)
        {
            if (GV.Truthy(r.Get("invalid", false))) return "";
            bool alive = GV.Int(r.Get("hp_left", 0L)) > 0;
            if (GV.Int(r.Get("headshots", 0L)) >= 2) return "SHARPSHOOTER";
            if (GV.Int(r.Get("taken", 999L)) < 50 && alive) return "UNTOUCHABLE";
            if (GV.Truthy(r.Get("won", false)) && alive && GV.Int(r.Get("hp_left", 0L)) < 30) return "CLUTCH";
            return "FIGHTER";
        }

        public static string HonourNote(string tag)
        {
            switch (tag)
            {
                case "SHARPSHOOTER": return "2+ HEADSHOTS";
                case "UNTOUCHABLE": return "UNDER 50 DAMAGE TAKEN";
                case "CLUTCH": return "WON UNDER 30 HP";
                default: return "STOOD YOUR GROUND";
            }
        }

        public static string HonourIcon(string tag)
        {
            switch (tag)
            {
                case "SHARPSHOOTER": return "v_headshot";
                case "UNTOUCHABLE": return "v_helmet";
                case "CLUTCH": return "v_medkit";
                default: return "v_fist";
            }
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

        /// <summary>room_sides(team, team_match, swap): a custom room's match names its sides BLUE and ORANGE.</summary>
        public static string[] RoomSides(long team, GDict teamMatch, bool swap)
        {
            if ((teamMatch == null || teamMatch.IsEmpty()) && (team == 0 || team == 1))
                return new[] { TEAM_NAMES[team], TEAM_NAMES[1 - team] };
            return SidesFor(TEAM_NAMES, teamMatch, swap);
        }

        public static string Kda(long kills, long deaths, long assists) => kills + "/" + deaths + "/" + assists;

        /// <summary>value_name(column): "K/D/A" -> Value_KDA, "HP LEFT" -> Value_HP_LEFT.</summary>
        public static string ValueName(string column) => "Value_" + column.Replace("/", "").Replace(" ", "_");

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
