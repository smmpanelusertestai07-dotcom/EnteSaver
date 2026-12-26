// Squad lane (unity/squad STEP 1): the numbers and the pure rules of DUO (2 vs 2) and SQUAD (4 vs 4), engine-free:
// scripts/team_arena.gd's constants, spawn_spot, team_rounds_to_win, offline_match, link_match and link_roster, and
// scripts/fighter.gd's knock numbers (KNOCK_HP, BLEED_S, KNOCK_SPEED, REVIVE_S, REVIVE_HP, REVIVE_RANGE) with the bleed's
// step. The fighters' knock, revive and friendly fire are FighterBase.Team.cs's; the arena's (the referee, the revives,
// the spectating of a teammate) come with STEP 2. Golden: Goldens/Team/team.json (make_team.gd); tests:
// Tests/Core.Rules/Combat/TeamRulesTests.cs.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>
    /// team_arena.gd: "DUO (2 vs 2) and SQUAD (4 vs 4) on CARGO CAGE, first to TEAM_ROUNDS_TO_WIN rounds ... Team 0
    /// spawns in alcove A, team 1 in alcove B; on every phone the player's team is BLUE, the other ORANGE." And
    /// fighter.gd's team modes: "a fighter whose HP runs out is KNOCKED at once (prone, crawling at KNOCK_SPEED, no gun
    /// or items) with KNOCK_HP that runs out over BLEED_S, until a teammate revives it (REVIVE_S next to it, within
    /// REVIVE_RANGE: back up with REVIVE_HP) or it is finished. Team -1 (the 1 vs 1) never knocks."
    /// </summary>
    public static class TeamRules
    {
        // fighter.gd's (FighterRules and FighterMotion keep them; the same numbers under team_arena.gd's names)
        public const double KNOCK_HP = FighterRules.KNOCK_HP;
        public const double BLEED_S = FighterRules.BLEED_S;
        public const double KNOCK_SPEED = FighterMotion.KNOCK_SPEED;
        public const double REVIVE_S = FighterRules.REVIVE_S;
        public const double REVIVE_HP = FighterRules.REVIVE_HP;
        public const double REVIVE_RANGE = FighterRules.REVIVE_RANGE;

        /// <summary>First to this many rounds (test runs: LW_ROUNDS_TO_WIN, TeamRoundsToWin).</summary>
        public const int TEAM_ROUNDS_TO_WIN = 4;

        /// <summary>The prep of every team round (every fighter picks its own gun in it).</summary>
        public const double TEAM_PREP_S = 10.0;

        /// <summary>A revive stops when the two are farther apart than this (m).</summary>
        public const double REVIVE_CANCEL_M = 2.5;

        /// <summary>m beside the alcove's middle line (members 0 / 1 of a team).</summary>
        public const double SPAWN_SIDE = 1.2;

        /// <summary>m deeper into the alcove (members 2 / 3).</summary>
        public const double SPAWN_BACK = 2.0;

        public const string ENEMY_TEAM_NAME = "ORANGE TEAM";

        /// <summary>
        /// arena.gd DEATH_SETTLE_S: a round is decided this long after the first team went down, so two teams wiped that
        /// close together make a draw (team_arena.gd _physics_process; the online 1 vs 1 settles two deaths with it too).
        /// </summary>
        public const double DEATH_SETTLE_S = 0.35;

        /// <summary>The most fighters a team match has: two SQUADs of 4 (offline_match, link_match and link_roster keep to it).</summary>
        public const int MAX_FIGHTERS = 8;

        /// <summary>
        /// At LOW and MEDIUM the other fighters farther than SHADOW_CUT_M from the camera cast no shadow, checked
        /// SHADOW_CUT_S apart (SQUAD costs about twice the 1 vs 1's draw calls).
        /// </summary>
        public const double SHADOW_CUT_M = 15.0;
        public const double SHADOW_CUT_S = 0.25;

        /// <summary>
        /// The outfits of a linked match's bots (link_match), in their order: both phones pick from this list with the
        /// same seed, so the bots look the same on both. The looks for bots that are pieces of character.glb (Looks): a new
        /// look has a body of its own, so an older game's list stays the same as this one's.
        /// </summary>
        public static readonly IReadOnlyList<string> BOT_OUTFITS = Array.AsReadOnly(Looks.ForBots(false));

        /// <summary>
        /// fighter.gd _physics_process's bleed: a knocked fighter nobody revives (and not frozen) loses KNOCK_HP over
        /// BLEED_S: max(knock_hp - KNOCK_HP / BLEED_S x delta, 0).
        /// </summary>
        public static double Bleed(double knockHp, double delta) => Math.Max(knockHp - KNOCK_HP / BLEED_S * delta, 0.0);

        /// <summary>
        /// spawn_spot(base, yaw, index): where team member `index` (0..3, by slot) stands in its alcove: `base` is the
        /// map's spawn point and `yaw` its facing (into the hall), Godot space; two beside the middle line, two more
        /// deeper in: base + Basis(UP, yaw) x (SPAWN_SIDE x (-1 even, +1 odd), 0, SPAWN_BACK x (index / 2)).
        /// </summary>
        public static GVec3 SpawnSpot(GVec3 basePoint, double yaw, int index)
        {
            double side = SPAWN_SIDE * (index % 2 == 0 ? -1.0 : 1.0);
            double back = SPAWN_BACK * (double)(index / 2);
            GVec3 local = new GVec3((float)side, 0f, (float)back);
            return basePoint + local.Rotated(new GVec3(0f, 1f, 0f), (float)yaw);
        }

        /// <summary>
        /// team_rounds_to_win(): TEAM_ROUNDS_TO_WIN, or in a test run (not a release build) the environment's
        /// LW_ROUNDS_TO_WIN when set (int(): Godot's to_int, at least 1). `envValue` is that variable's text (null or
        /// "": unset); `releaseBuild` is OS.has_feature("template").
        /// </summary>
        public static int TeamRoundsToWin(string envValue, bool releaseBuild)
        {
            if (!releaseBuild && !string.IsNullOrEmpty(envValue))
                return (int)Math.Max(GStr.ToInt(envValue), 1L);
            return TEAM_ROUNDS_TO_WIN;
        }

        /// <summary>
        /// offline_match(players_a_team, mode_id, diff): a team match on this phone only, as Game.team_match (TRAINING
        /// GROUND DUO / SQUAD, or a team search that found nobody): the player in slot 0 (`myName`, `myBundle`: the
        /// profile's), bots in every other slot (team 0 = slots 0..n-1), each at level `diff` (0..2); a bot's empty name
        /// and outfit are the arena's to pick.
        /// </summary>
        public static GDict OfflineMatch(int playersATeam, string modeId, int diff, string myName, string myBundle)
        {
            var roster = new List<object>();
            for (int i = 0; i < playersATeam * 2; i++)
            {
                bool me = i == 0;
                var e = new GDict();
                e.Add("slot", (long)i);
                e.Add("id", "");
                e.Add("name", me ? myName ?? "" : "");
                e.Add("bundle", me ? myBundle ?? "" : "");
                e.Add("team", i < playersATeam ? 0L : 1L);
                e.Add("bot", !me);
                e.Add("diff", (long)Math.Min(Math.Max(diff, 0), 2));
                roster.Add(e);
            }
            var m = new GDict();
            m.Add("size", (long)playersATeam);
            m.Add("online", false);
            m.Add("coop", false);
            m.Add("mode_id", modeId ?? "");
            m.Add("my_slot", 0L);
            m.Add("host", true);
            m.Add("roster", roster);
            return m;
        }

        /// <summary>
        /// link_match(size, coop, host, guest, am_host, seed_value, diff): a team match between two phones (a TEAM
        /// INVITE: coop, both players on team 0 against bots; a team QUICK MATCH: each player with bot teammates against
        /// the other), as Game.team_match. Both phones build the same roster from the same inputs (`host` / `guest`:
        /// {"id", "name", "bundle"}), so slots, teams, bot names (`botNames`: Arena.BOT_NAMES) and outfits agree without
        /// being sent. The host is slot 0; the guest slot 1 (coop) or `size` (vs).
        /// </summary>
        public static GDict LinkMatch(int size, bool coop, GDict host, GDict guest, bool amHost, long seedValue,
            IReadOnlyList<string> botNames, int diff = 1)
        {
            if (botNames == null || botNames.Count == 0)
                throw new ArgumentException("WolfArena: link_match needs the bots' names", nameof(botNames));
            var rng = new Pcg32 { Seed = unchecked((ulong)seedValue) };
            int guestSlot = coop ? 1 : size;
            var roster = new List<object>();
            for (int i = 0; i < size * 2; i++)
            {
                GDict human = i == 0 ? host : i == guestSlot ? guest : null;
                bool isHuman = human != null && !human.IsEmpty();
                string botName = "BOT " + botNames[(int)(rng.Randi() % (uint)botNames.Count)];
                string botOutfit = BOT_OUTFITS[(int)(rng.Randi() % (uint)BOT_OUTFITS.Count)];
                var e = new GDict();
                e.Add("slot", (long)i);
                e.Add("id", isHuman ? GV.Str(human.Get("id", "")) : "");
                e.Add("team", i < size ? 0L : 1L);
                e.Add("bot", !isHuman);
                e.Add("name", isHuman ? GV.Str(human.Get("name", "PLAYER")) : botName);
                e.Add("bundle", isHuman ? GV.Str(human.Get("bundle", "default")) : botOutfit);
                e.Add("diff", (long)Math.Min(Math.Max(diff, 0), 2));
                roster.Add(e);
            }
            var m = new GDict();
            m.Add("size", (long)size);
            m.Add("online", true);
            m.Add("coop", coop);
            m.Add("mode_id", size == 2 ? "duo" : "squad");
            m.Add("my_slot", amHost ? 0L : (long)guestSlot);
            m.Add("host", amHost);
            m.Add("roster", roster);
            return m;
        }

        /// <summary>
        /// link_roster(size, in_roster, my_id, host_id, seed_value): an all-human match (a GROUP's own match) as
        /// Game.team_match: every slot a real player, no bot slots. `inRoster` is [{"slot", "id", "name", "bundle",
        /// "team"}]; teams may be uneven (1..size players each). The slots are numbered again 0..n-1 in roster order
        /// (BLUE first), the same on every phone. `hostId` referees. An empty GDict for anything that cannot be played (a
        /// size other than 2 / 4, a team empty or over size, an id twice, this phone not in it).
        /// </summary>
        public static GDict LinkRoster(int size, IReadOnlyList<object> inRoster, string myId, string hostId, long seedValue)
        {
            if (size != 2 && size != 4)
                return new GDict();
            var entries = new List<GDict>();
            foreach (object e in inRoster ?? Array.Empty<object>())
            {
                if (!(e is GDict d))
                    return new GDict();
                entries.Add(d);
            }
            // [team, slot] < [team, slot]: the arrays compare element by element
            GV.SortCustom(entries, (a, b) =>
            {
                long ta = GV.Int(a.Get("team", 0L)), tb = GV.Int(b.Get("team", 0L));
                return ta != tb ? ta < tb : GV.Int(a.Get("slot", 0L)) < GV.Int(b.Get("slot", 0L));
            });
            var roster = new List<object>();
            long count0 = 0, count1 = 0;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int mine = -1;
            foreach (GDict e in entries)
            {
                long t = GV.Int(e.Get("team", -1L));
                string id = GV.Str(e.Get("id", ""));
                if ((t != 0 && t != 1) || id.Length == 0 || ids.Contains(id))
                    return new GDict();
                ids.Add(id);
                if (t == 0)
                    count0++;
                else
                    count1++;
                if (string.Equals(id, myId, StringComparison.Ordinal))
                    mine = roster.Count;
                var r = new GDict();
                r.Add("slot", (long)roster.Count);
                r.Add("id", id);
                r.Add("team", t);
                r.Add("bot", false);
                r.Add("name", GV.Str(e.Get("name", "PLAYER")));
                r.Add("bundle", GV.Str(e.Get("bundle", "default")));
                r.Add("diff", 1L);
                roster.Add(r);
            }
            if (mine < 0 || hostId == null || !ids.Contains(hostId) || count0 < 1 || count1 < 1 || count0 > size || count1 > size)
                return new GDict();
            var m = new GDict();
            m.Add("size", (long)size);
            m.Add("online", true);
            m.Add("coop", false);
            m.Add("multi", true);
            m.Add("mode_id", size == 2 ? "duo" : "squad");
            m.Add("my_slot", (long)mine);
            m.Add("host", string.Equals(myId, hostId, StringComparison.Ordinal));
            m.Add("host_id", hostId);
            m.Add("seed", seedValue);
            m.Add("roster", roster);
            return m;
        }
    }
}
