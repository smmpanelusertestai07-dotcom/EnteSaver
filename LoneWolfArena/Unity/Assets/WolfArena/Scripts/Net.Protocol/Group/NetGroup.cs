// Social lane: Assets/WolfArena/Scripts/Net.Protocol/Group/NetGroup.cs, assembly WolfArena.Net.Protocol (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/net_group.gd (Tools/ported_from/social.txt), every function
// under the mirror names (PLAN 2.9): a group's and a custom room's slot rules (per_team, places, cap, arrange,
// first_free, move, take_empty, room_side, plan), the rosters as the lobby, "groster" and "gstart" carry them
// (match_roster, pack_members, members_from, pack_roster, roster_from) and the matchmaking rule of "gseek"
// (pick_units, unit_from).
// What net_group.gd reads of the rest of the game: Game.is_player_id is Cloud.is_id_text on a String, which the data
// lane ported as SaveTables.IsIdText; CharacterModel.bundle_info(id).id is SaveTables.BundleInfoId (the data lane's
// copy of the hero lane's table: CATCH-UP hero); Game.clean_name goes through NetGroup.Link (ILink) until the data
// lane's GameState.CleanName lands (CATCH-UP data).
// THE MATCH SERVER (owner, 5 Dec 22:40 IST): online matches move to a server referee, whose matchmaker forms the
// matches. The lobby side here stays (who is in the group or room, its sides and places, the leader's roster, START's
// plan). Only the phone-to-phone match start reads pick_units, unit_from ("gseek" / "gmatch"), pack_roster and
// roster_from ("gstart", the session file's roster): they are ported with the file, golden-checked, as the reference
// of the rule a group keeps to (it plays whole, on one team), and nothing in the Unity game calls them until the
// social lane's seam to the match server (STEP 3) says what replaces them.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Net.Protocol
{
    // net_group.gd's header, as the Godot game has it:
    // The slot rules of a lobby GROUP (Cloud's group protocol, design/GROUPS.txt) as plain data, so
    // Cloud, the lobby and the unit tests share them. A member is {"id", "name", "bundle", "team",
    // "slot"}: team 0 is BLUE, 1 ORANGE; slot is the roster slot of the match the group would start
    // (team 0 holds slots 0..per-1, team 1 per..2 x per-1, per = per_team(size)). A slot nobody holds
    // stays empty: an all-human match never fills it with a bot, so teams may be uneven (1 VS 2,
    // 1 VS 3). The leader may arrange the sides (Cloud.set_group_team); until then arrange() gives the
    // default sides. The same structure (a host, a size, members in slots) serves the CUSTOM ROOM with
    // slots (room true below): a room is a group whose players joined by its code and password, with
    // SOLO 1, DUO 2, SQUAD 4 places a team (places), numbered like the match's roster slots (team 0
    // from 0, team 1 from per_team(size)), and a player takes an empty place (take_empty).

    /// scripts/net_group.gd (class_name NetGroup, statics only). GDScript ints are long here (PLAN 2.9). A member
    /// is a GDict with Godot's keys; a members list, a roster and what comes off the wire are List&lt;object&gt; (a
    /// Godot Array), so Cloud and the lobby pages hand them over as Godot's do. Members made in code hold ints
    /// (long); off the wire every number is a float (double): each rule reads both, as int() does in Godot.
    public static class NetGroup
    {
        public const long MAX = 4;                  // players in a group (Cloud.GROUP_MAX)

        /// What net_group.gd reads of the Game autoload that its owner has not filled yet: game.gd's clean_name
        /// (data: GameState.CleanName, the profile half). The App gives NetGroup one that calls it (NetGroup.Link),
        /// the tests their own. CATCH-UP data: once GameState.CleanName lands, NetGroup calls it and this goes.
        public interface ILink
        {
            /// Game.clean_name(t) (game.gd; data: GameState.CleanName).
            string CleanName(string t);
        }

        /// The ILink NetGroup reads (Godot's Game is one for the whole app, as this is). Set by the App once
        /// GameState exists, by each test for its own run; null: a call that needs it throws.
        public static ILink Link { get; set; }

        static ILink L => Link ?? throw new InvalidOperationException("NetGroup.Link is not set: the App sets it once GameState exists");

        /// Players a team may have in a match of this size: SQUAD 4, DUO (and a group without a team size
        /// yet, SOLO) 2.
        public static long PerTeam(long size) => size == 4 ? 4 : 2;

        /// The places a team has: a group's per_team(size); a CUSTOM ROOM's (room) SOLO 1, DUO 2, SQUAD 4.
        /// Team t's places are the slots t * per_team(size) .. + places - 1 either way.
        public static long Places(long size, bool room = false) => room ? (size == 4 ? 4 : (size == 2 ? 2 : 1)) : PerTeam(size);

        /// The most players a group (MAX) or a room (both teams full) holds.
        public static long Cap(long size, bool room = false) => room ? 2 * Places(size, true) : MAX;

        /// Gives every member a team and a slot. Default (manual false), as GROUPS.txt: DUO up to two
        /// players all BLUE (a search finds the other team), three 2 VS 1, four 2 VS 2 (the leader and the
        /// first to join BLUE); SQUAD everyone BLUE. manual: the leader's own sides stay; a member without a
        /// valid place (new, or the size changed under it) takes the first free slot, BLUE first.
        public static void Arrange(List<object> members, long size, bool manual, bool room = false)
        {
            long per = PerTeam(size);
            long n = Places(size, room);
            var taken = new HashSet<long>();
            for (int i = 0; i < members.Count; i++)
            {
                var m = (GDict)members[i];
                long t = GV.Int(m.Get("team", -1L));
                long s = GV.Int(m.Get("slot", -1L));
                if (!manual)
                {
                    m["team"] = per == 2 && members.Count >= 3 && i >= 2 ? 1L : 0L;
                    m["slot"] = -1L;
                }
                else if (IsSide(t) && s >= t * per && s < t * per + n && !taken.Contains(s))
                    taken.Add(s);
                else
                {
                    m["team"] = room && IsSide(t) ? t : -1L;     // (a room's newcomer keeps the side it was given)
                    m["slot"] = -1L;
                }
            }
            foreach (object o in members)
            {
                var m = (GDict)o;
                if (GV.Int(m["slot"]) >= 0)
                    continue;
                long team = GV.Int(m["team"]);
                long want = IsSide(team) ? team : 0;
                for (int k = 0; k < 2; k++)                      // for t in [want, 1 - want]
                {
                    long t = k == 0 ? want : 1 - want;
                    long s = FirstFree(taken, t, per, n);
                    if (s >= 0)
                    {
                        m["team"] = t;
                        m["slot"] = s;
                        taken.Add(s);
                        break;
                    }
                }
            }
        }

        /// The first slot of `team` that `taken` (the slots held) does not hold, among its `n` places (-1: per
        /// of them); -1 when all are held.
        public static long FirstFree(ICollection<long> taken, long team, long per, long n = -1)
        {
            long end = team * per + (n < 0 ? per : n);
            for (long s = team * per; s < end; s++)
            {
                if (!taken.Contains(s))
                    return s;
            }
            return -1;
        }

        /// The leader moves member `id` to `team` (0 / 1) and `slot` (-1: the first free one of that team).
        /// A slot held by another member swaps the two. False when the move cannot be (no such member, a
        /// slot outside that team, a full team).
        public static bool Move(List<object> members, string id, long team, long slot, long size)
        {
            long per = PerTeam(size);
            if (!IsSide(team))
                return false;
            GDict who = null;
            var taken = new HashSet<long>();
            foreach (object o in members)
            {
                var m = (GDict)o;
                if (GV.Str(m["id"]) == id)
                    who = m;                                     // (the last member with that id, as Godot's loop)
                else
                    taken.Add(GV.Int(m["slot"]));
            }
            if (who == null)
                return false;
            if (slot < 0)
                slot = GV.Int(who["team"]) == team ? GV.Int(who["slot"]) : FirstFree(taken, team, per);
            if (slot < team * per || slot >= (team + 1) * per)
                return false;
            foreach (object o in members)
            {
                var m = (GDict)o;
                // `m != who`: Godot 4 compares two Dictionaries by their contents (GV.Equal), not by which one they
                // are (a member with who's very contents already holds who's team and slot: nothing to swap).
                if (!GV.Equal(m, who) && GV.Int(m["slot"]) == slot)
                {
                    m["team"] = who["team"];
                    m["slot"] = who["slot"];
                }
            }
            who["team"] = team;
            who["slot"] = slot;
            return true;
        }

        /// A CUSTOM ROOM's player `id` takes the empty place `slot` (a roster slot of `team`, 0 / 1). False
        /// when there is no such player, the place is not one of that team's (places(size, true)) or someone
        /// holds it: a room's player never pushes another out.
        public static bool TakeEmpty(List<object> members, string id, long team, long slot, long size)
        {
            long per = PerTeam(size);
            if (!IsSide(team) || slot < team * per || slot >= team * per + Places(size, true))
                return false;
            GDict who = null;
            foreach (object o in members)
            {
                var m = (GDict)o;
                if (GV.Int(m.Get("slot", -1L)) == slot)
                    return false;
                if (GV.Str(m["id"]) == id)
                    who = m;
            }
            if (who == null)
                return false;
            who["team"] = team;
            who["slot"] = slot;
            return true;
        }

        /// Which team a player who comes into a room joins: the one with fewer players (BLUE on a tie).
        public static long RoomSide(List<object> members)
        {
            long blue = 0, orange = 0;
            foreach (object o in members)
            {
                var m = (GDict)o;
                long t = GV.Int(m.Get("team", -1L));
                if (t == 0)
                    blue++;
                else if (t == 1)
                    orange++;
            }
            return blue <= orange ? 0 : 1;
        }

        /// What the leader's START does with these sides: "match" (both teams have a player: the group plays
        /// among itself at once, uneven allowed), "search" (one side only: a search finds the other team),
        /// else the notice why not.
        public static string Plan(List<object> members, long size)
        {
            long per = PerTeam(size);
            long blue = 0, orange = 0;
            foreach (object o in members)
            {
                var m = (GDict)o;
                if (Math.Min(Math.Max(GV.Int(m.Get("team", 0L)), 0L), 1L) == 0)       // clampi(int(team), 0, 1)
                    blue++;
                else
                    orange++;
            }
            if (blue > per || orange > per)
                return GStr.Format("A TEAM HAS MORE THAN %d PLAYERS", per);
            if (blue >= 1 && orange >= 1)
                return "match";
            return "search";
        }

        /// The match's roster from the members: [{"slot", "id", "name", "bundle", "team"}] in slot order.
        public static List<object> MatchRoster(List<object> members)
        {
            var output = new List<object>(members.Count);
            foreach (object o in members)
            {
                var m = (GDict)o;
                output.Add(new GDict
                {
                    { "slot", GV.Int(m["slot"]) }, { "id", GV.Str(m["id"]) }, { "name", GV.Str(m["name"]) }, { "bundle", GV.Str(m["bundle"]) },
                    { "team", GV.Int(m["team"]) },
                });
            }
            SortBySlot(output);
            return output;
        }

        /// Members as "groster" carries them: [[id, name, bundle, team, slot], ...] in join order.
        public static List<object> PackMembers(List<object> members)
        {
            var output = new List<object>(members.Count);
            foreach (object o in members)
            {
                var m = (GDict)o;
                output.Add(new List<object> { GV.Str(m["id"]), GV.Str(m["name"]), GV.Str(m["bundle"]), GV.Int(m["team"]), GV.Int(m["slot"]) });
            }
            return output;
        }

        /// A leader's "groster" members off the wire (untrusted, though only a key holder could send it):
        /// at most cap(size, room), the leader first, ids real and unique, teams 0 / 1 with slots in their
        /// range (a room's: its places) and unique, names cleaned, outfits known. [] when anything is off.
        public static List<object> MembersFrom(object v, string leader, long size, bool room = false)
        {
            if (!(v is List<object> list) || list.Count == 0 || list.Count > Cap(size, room))
                return new List<object>();
            long per = PerTeam(size);
            long n = Places(size, room);
            var output = new List<object>(list.Count);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var used = new HashSet<long>();
            foreach (object e in list)
            {
                if (!(e is List<object> a) || a.Count != 5)
                    return new List<object>();
                if (!(a[0] is string) || !(a[1] is string) || !(a[2] is string) || !Whole(a[3]) || !Whole(a[4]))
                    return new List<object>();
                string id = (string)a[0];
                long t = GV.Int(a[3]);
                long s = GV.Int(a[4]);
                if (!SaveTables.IsIdText(id) || ids.Contains(id) || !IsSide(t) || s < t * per || s >= t * per + n || used.Contains(s))
                    return new List<object>();
                ids.Add(id);
                used.Add(s);
                output.Add(new GDict { { "id", id }, { "name", Name(a[1]) }, { "bundle", Bundle(a[2]) }, { "team", t }, { "slot", s } });
            }
            return GV.Str(((GDict)output[0])["id"]) == leader ? output : new List<object>();
        }

        /// A match roster as "gstart" carries it: [[slot, id, name, bundle, team], ...].
        public static List<object> PackRoster(List<object> roster)
        {
            var output = new List<object>(roster.Count);
            foreach (object o in roster)
            {
                var e = (GDict)o;
                output.Add(new List<object> { GV.Int(e["slot"]), GV.Str(e["id"]), GV.Str(e["name"]), GV.Str(e["bundle"]), GV.Int(e["team"]) });
            }
            return output;
        }

        /// A "gstart" roster off the wire: 2..2 x per players, each team 1..per, slots in their team's
        /// range and unique, ids real and unique. [] when anything is off.
        public static List<object> RosterFrom(object v, long size)
        {
            long per = PerTeam(size);
            if ((size != 2 && size != 4) || !(v is List<object> list) || list.Count < 2 || list.Count > 2 * per)
                return new List<object>();
            var output = new List<object>(list.Count);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var used = new HashSet<long>();
            long blue = 0, orange = 0;
            foreach (object e in list)
            {
                if (!(e is List<object> a) || a.Count != 5)
                    return new List<object>();
                if (!Whole(a[0]) || !(a[1] is string) || !(a[2] is string) || !(a[3] is string) || !Whole(a[4]))
                    return new List<object>();
                long s = GV.Int(a[0]);
                string id = (string)a[1];
                long t = GV.Int(a[4]);
                if (!SaveTables.IsIdText(id) || ids.Contains(id) || !IsSide(t) || s < t * per || s >= (t + 1) * per || used.Contains(s))
                    return new List<object>();
                ids.Add(id);
                used.Add(s);
                if (t == 0)
                    blue++;
                else
                    orange++;
                output.Add(new GDict { { "slot", s }, { "id", id }, { "name", Name(a[2]) }, { "bundle", Bundle(a[3]) }, { "team", t } });
            }
            if (blue < 1 || orange < 1)
                return new List<object>();
            SortBySlot(output);
            return output;
        }

        /// net_group.gd _whole: a finite whole number (an int, or a float without a fraction), the only kind a
        /// team or a slot off the wire may be. Cloud reads it too (a room's "gslot").
        internal static bool Whole(object v)
        {
            if (!GV.IsNum(v))                 // (`v is int or v is float`: a bool is neither)
                return false;
            double f = GV.Float(v);
            return !double.IsNaN(f) && !double.IsInfinity(f) && f == Math.Floor(f);
        }

        /// net_group.gd _name: a player's name off the wire as every phone shows it (Game.clean_name of its first
        /// 64 characters), PLAYER when nothing of it is left.
        internal static string Name(object v)
        {
            string who = L.CleanName(GStr.Left(GV.Str(v), 64));
            return who != "" ? who : "PLAYER";
        }

        /// net_group.gd _bundle: an outfit off the wire as this game knows it (CharacterModel.bundle_info of its
        /// first 32 characters: an unknown one is the first outfit's, "default"; a look only a newer game has keeps
        /// its id). CATCH-UP hero: the outfits are the hero lane's (SaveTables.BUNDLE_INFO_IDS keeps their ids).
        internal static string Bundle(object v) => SaveTables.BundleInfoId(GStr.Left(GV.Str(v), 32));

        /// MATCHMAKING ("gseek"): which searching units make one match. `units` [{"n": players}, ...] with
        /// the deciding host's own unit first; each unit is a group (or a solo) kept whole on one team.
        /// Returns [[unit index, team], ...] whose players fill both teams exactly (per = per_team(size)
        /// each), the host's unit always in it on BLUE; [] when the units seen cannot fill a match yet.
        public static List<object> PickUnits(List<object> units, long size)
        {
            long per = PerTeam(size);
            var picked = new List<object>();
            if (units.Count == 0 || UnitSize(units[0]) < 1 || UnitSize(units[0]) > per)
                return new List<object>();
            picked.Add(new List<object> { 0L, 0L });
            long[] fill = { GV.Int(((GDict)units[0])["n"]), 0 };
            List<object> first = units.Count > 9 ? units.GetRange(0, 9) : units;     // units.slice(0, 9)
            return Fit(first, per, 1, fill, picked) ? picked : new List<object>();
        }

        // net_group.gd _fit: every way of putting units i.. on the two teams, BLUE first, until both are full.
        static bool Fit(List<object> units, long per, int i, long[] fill, List<object> picked)
        {
            if (fill[0] == per && fill[1] == per)
                return true;
            if (i >= units.Count)
                return false;
            long n = UnitSize(units[i]);
            if (n >= 1)
            {
                for (int t = 0; t < 2; t++)
                {
                    if (fill[t] + n <= per)
                    {
                        fill[t] += n;
                        picked.Add(new List<object> { (long)i, (long)t });
                        if (Fit(units, per, i + 1, fill, picked))
                            return true;
                        fill[t] -= n;
                        picked.RemoveAt(picked.Count - 1);
                    }
                }
            }
            return Fit(units, per, i + 1, fill, picked);
        }

        // int(unit.get("n", 0))
        static long UnitSize(object unit) => GV.Int(((GDict)unit).Get("n", 0L));

        /// A searching unit's members as "gseek" carries them ([[id, name, bundle], ...], its leader
        /// first): 1..per players, ids real and unique, the first `leader`. [] when anything is off.
        public static List<object> UnitFrom(object v, string leader, long size)
        {
            if (!(v is List<object> list) || list.Count == 0 || list.Count > PerTeam(size))
                return new List<object>();
            var output = new List<object>(list.Count);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object e in list)
            {
                if (!(e is List<object> a) || a.Count != 3)
                    return new List<object>();
                if (!(a[0] is string) || !(a[1] is string) || !(a[2] is string))
                    return new List<object>();
                string id = (string)a[0];
                if (!SaveTables.IsIdText(id) || ids.Contains(id))
                    return new List<object>();
                ids.Add(id);
                output.Add(new GDict { { "id", id }, { "name", Name(a[1]) }, { "bundle", Bundle(a[2]) } });
            }
            return GV.Str(((GDict)output[0])["id"]) == leader ? output : new List<object>();
        }

        // `x in [0, 1]` for an int.
        static bool IsSide(long t) => t == 0 || t == 1;

        // out.sort_custom(func(a, b): return int(a.slot) < int(b.slot)). Godot's SortArray sorts up to 16 elements
        // (INTROSORT_THRESHOLD) by insertion only, which keeps elements of the same slot in their order; this is
        // that insertion sort (C#'s List.Sort would not keep them). A roster or a room never has more than 8.
        static void SortBySlot(List<object> rows)
        {
            for (int i = 1; i < rows.Count; i++)
            {
                object row = rows[i];
                long slot = GV.Int(((GDict)row)["slot"]);
                int j = i;
                while (j > 0 && slot < GV.Int(((GDict)rows[j - 1])["slot"]))
                {
                    rows[j] = rows[j - 1];
                    j--;
                }
                rows[j] = row;
            }
        }
    }
}
