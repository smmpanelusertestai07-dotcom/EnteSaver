// Assembly WolfArena.Server (engine-free). The numbers and words of the PAID CUSTOM match's PRIZE BANNER, the seats of the
// slot panel and the look of a player banner, ported from scripts/prize_banner.gd, slot_panel.gd and player_banner.gd: what
// a test can hold without an engine, so the UI's drawings (UI/Screens/Rooms) only draw it.
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server
{
    /// <summary>A paid challenge's banner numbers (PrizeBanner.numbers).</summary>
    public readonly struct PrizeInfo
    {
        public readonly long Fee, Pot, Share;
        /// <summary>A team game (size > 1): each winner gets a share ("PRIZE 40 EACH"); not when this player is alone on his side.</summary>
        public readonly bool Team;

        public PrizeInfo(long fee, long pot, long share, bool team)
        {
            Fee = fee;
            Pot = pot;
            Share = share;
            Team = team;
        }

        /// <summary>The number the banner counts up to: the share of a team game, else the whole pot.</summary>
        public long Prize => Team ? Share : Pot;
    }

    /// <summary>prize_banner.gd's numbers, texts and clocks.</summary>
    public static class PrizeBannerRules
    {
        public const float W = 360f;
        public const float H = 46f;
        public const float TOP_GAP = 8f;                // under the score bar
        public const double COUNT_S = 1.6;
        public const double GLINT_S = 3.5;
        public const double SHINE_S = 5.0;
        public const double SHINE_LEN = 1.1;
        public const double BURST_S = 1.4;
        public const int BURST_N = 14;

        /// <summary>
        /// The banner's numbers of a paid challenge (ServerApi.Paid): fee, pot (fee x the roster's players; 2 x size when
        /// not known), share (each winner's: pot / the winners), team (size > 1). The winners are the players of the side that wins
        /// (server/src/settle.js payout): `mates`, those on this phone's side (ServerApi.PaidMates), whose win the banner tells its
        /// player about. Godot takes half the roster, which is right for even sides only; so does this while the side is not known
        /// (0). Not as Godot: Tools/ported_from/gap_money.txt THE PRIZE OF UNEVEN SIDES.
        /// </summary>
        public static PrizeInfo Numbers(GDict p, long mates = 0)
        {
            long fee = ServerApi.IntAt(p, "fee", 0);
            long perSide = Math.Max(ServerApi.IntAt(p, "size", 1), 1);
            long players = ServerApi.IntAt(p, "players", 0);
            if (players < 2)
                players = 2 * perSide;
            long pot = fee * players;
            bool known = mates >= 1 && mates < players;
            return new PrizeInfo(fee, pot, pot / (known ? mates : Math.Max(players / 2, 1)), perSide > 1 && !(known && mates == 1));
        }

        /// <summary>The prize text: "PRIZE 80", a team game's "PRIZE 40 EACH" (shown: the number so far), in DIAMONDS.</summary>
        public static string PrizeText(PrizeInfo n, long shown) => "PRIZE " + PrizeAmount(n, shown);

        /// <summary>The amount the banner draws after our gem: "80", a team game's "40 EACH".</summary>
        public static string PrizeAmount(PrizeInfo n, long shown) => shown.ToString(CultureInfo.InvariantCulture) + (n.Team ? " EACH" : "");

        /// <summary>"ENTRY 20": the fee (in COINS), as the banner draws it.</summary>
        public static string EntryText(PrizeInfo n) => "ENTRY " + n.Fee.ToString(CultureInfo.InvariantCulture);

        /// <summary>The number shown `t` seconds after the match started: 0 counting up to `to` over COUNT_S (eased).</summary>
        public static long Counted(long to, double t)
        {
            double k = Math.Min(Math.Max(t / COUNT_S, 0.0), 1.0);
            return GMath.Roundi(to * (1.0 - Math.Pow(1.0 - k, 3.0)));
        }

        /// <summary>Whether the banner shows: a paid challenge whose result is due with a fee (visible = on and info and fee &gt; 0).</summary>
        public static bool Shows(bool resultDue, bool force, PrizeInfo n) => (resultDue || force) && n.Fee > 0;

        /// <summary>Whether a glint cycle of `cycle` s is in its first 0.8 s at `tMs` (offset `phase` s).</summary>
        public static bool Glinting(long tMs, double cycle, double phase = 0.0) => GlintAt(tMs, cycle, phase) < 0.8;

        /// <summary>The glint time of a cycle at `tMs` (seconds into it), as the trophy takes it.</summary>
        public static double GlintAt(long tMs, double cycle, double phase = 0.0) => Fmod(tMs / 1000.0 + phase, cycle);

        /// <summary>GDScript's fmod (the sign of the dividend).</summary>
        public static double Fmod(double a, double b) => GMath.Fmod(a, b);
    }

    /// <summary>slot_panel.gd's rules: who sits where.</summary>
    public static class SlotSeats
    {
        public static readonly string[] TEAM_NAMES = { "BLUE", "ORANGE" };
        public const float SLOT_W = 300f;

        /// <summary>Who sits where: "&lt;team&gt;_&lt;slot&gt;" to the entry (SlotPanel.seat_map).</summary>
        public static Dictionary<string, GDict> SeatMap(IEnumerable<GDict> entries)
        {
            var map = new Dictionary<string, GDict>();
            foreach (GDict e in entries)
                map[Key(GV.Int(e.Get("team", 0L)), GV.Int(e.Get("slot", 0L)))] = e;
            return map;
        }

        public static string Key(long team, long slot) => team.ToString(CultureInfo.InvariantCulture) + "_" + slot.ToString(CultureInfo.InvariantCulture);

        /// <summary>The players a team for a team size: SOLO 1, DUO 2, SQUAD 4 (a 2-, 4- or 8-place panel).</summary>
        public static int PlacesFor(long teamSize) => teamSize >= 4 ? 4 : (teamSize == 2 ? 2 : 1);

        /// <summary>A tap on a place's decision (SlotPanel._on_slot): what the panel does.</summary>
        public enum Tap { None, Pick, Move, TakeEmpty, PlayerTapped }

        /// <summary>
        /// The tap decision of _on_slot. editable (the leader): with a player picked the place they go to (Move, unless it is
        /// the place they are on), else the player on the place is picked (an empty place: nothing). takeEmpty: an empty
        /// place is taken. seats: another player's place says player_tapped (your own: nothing).
        /// </summary>
        public static Tap OnSlot(bool editable, bool takeEmpty, bool seats, string picked, GDict entry, GDict pickedEntry, long team, long slot)
        {
            bool empty = entry == null || entry.IsEmpty();
            if (editable)
            {
                if (picked != "")
                    return pickedEntry != null && GV.Int(pickedEntry.Get("team", -1L)) == team && GV.Int(pickedEntry.Get("slot", -1L)) == slot ? Tap.None : Tap.Move;
                return empty ? Tap.None : Tap.Pick;
            }
            if (takeEmpty && empty)
                return Tap.TakeEmpty;
            if (seats && !empty && !GV.Truthy(entry.Get("me", false)))
                return Tap.PlayerTapped;
            return Tap.None;
        }
    }

    /// <summary>player_banner.gd's look: what a banner draws of a player's info.</summary>
    public readonly struct BannerLook
    {
        public readonly string Name, Banner, Avatar;
        /// <summary>0 (unknown: no level shown) or 1..CARD_LEVEL_MAX.</summary>
        public readonly long Level;
        /// <summary>0..1 to the next level, -1 when no xp was given.</summary>
        public readonly double Progress;

        public const long CARD_LEVEL_MAX = 999;     // Cloud.CARD_LEVEL_MAX (the room card's levels; a test holds them equal)

        BannerLook(string name, string banner, string avatar, long level, double progress)
        {
            Name = name;
            Banner = banner;
            Avatar = avatar;
            Level = level;
            Progress = progress;
        }

        /// <summary>
        /// PlayerBanner.look: a known banner and picture (else the defaults), the name cleaned ("PLAYER" when empty), the level
        /// 0 or 1..CARD_LEVEL_MAX, and the progress to the next level. `clean` is Game.clean_name, `avatarIds` Game.avatar_ids().
        /// </summary>
        public static BannerLook Of(GDict i, Func<string, string> clean, ICollection<string> avatarIds)
        {
            string banner = i.Get("banner") is string b ? b : "";
            string avatar = i.Get("avatar") is string a ? a : "";
            long level = 0;
            double progress = -1.0;
            object xp = i.Get("xp");
            if (xp is long || xp is int || xp is double)
            {
                long x = GV.Int(xp);
                level = 1 + x / GameState.XP_PER_LEVEL;
                progress = (double)(x % GameState.XP_PER_LEVEL) / GameState.XP_PER_LEVEL;
            }
            object lv = i.Get("level");
            if (lv is long || lv is int || lv is double)
                level = GV.Int(lv);
            string who = i.Get("name") is string n ? clean(n) : "";
            return new BannerLook(who != "" ? who : "PLAYER",
                GameState.BANNERS.Contains(banner) ? banner : GV.Str(GameState.DEFAULT_PROFILE["banner"]),
                avatarIds.Contains(avatar) ? avatar : GV.Str(GameState.DEFAULT_PROFILE["avatar"]),
                GMath.Clampi(level, 0, CARD_LEVEL_MAX), progress);
        }

        /// <summary>
        /// PlayerBanner.from_member: a room's player (Cloud.group_members: "lk" [picture, banner, level] as their phone said
        /// it; [] from a phone before 1.12) as banner info for their seat.
        /// </summary>
        public static GDict FromMember(GDict m)
        {
            var lk = m.Get("lk") as List<object> ?? new List<object>();
            var info = new GDict { ["name"] = GV.Str(m.Get("name", "")), ["id"] = GV.Str(m.Get("id", "")),
                ["me"] = GV.Truthy(m.Get("me", false)), ["host"] = GV.Truthy(m.Get("leader", false)), ["style"] = "seat" };
            if (lk.Count == 3)
            {
                info["avatar"] = lk[0];
                info["banner"] = lk[1];
                info["level"] = lk[2];
            }
            return info;
        }
    }
}
