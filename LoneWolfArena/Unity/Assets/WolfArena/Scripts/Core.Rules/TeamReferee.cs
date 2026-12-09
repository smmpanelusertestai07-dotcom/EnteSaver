// Foundation lane: Assets/WolfArena/Scripts/Core.Rules/TeamReferee.cs, assembly WolfArena.Core.Rules (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/team_referee.gd (its last commit there: ed20d82).
// Goldens/Rules/team_referee.json (Goldens/Rules/make_rules.gd: the game's own code run by Godot 4.7.2, driven
// through random rounds of every roster shape) holds what Godot answers and the state after every step;
// TeamRefereeGoldenTests replays each step, TeamRefereeTests holds tests/team_rules_unit.gd's referee checks.
using System;
using System.Collections;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Core.Rules
{
    /// The rules of a DUO / SQUAD round with no scene (the offline arena and the online host run this one; the
    /// unit tests drive it): every slot is UP, KNOCKED or OUT. A fighter whose HP runs out while a teammate is
    /// still UP is KNOCKED, else OUT, and its KNOCKED teammates go OUT with it (the team is wiped). A KNOCKED
    /// fighter finished off (hits, the zone, bleeding out) is OUT; the kill goes to the finisher when it is an
    /// enemy, else to the one who knocked it. A revive needs the target KNOCKED and the reviver UP on the same
    /// team. A team with nobody UP loses the round. Slots are the roster's (Game.team_match); -1 as a killer
    /// means nobody (the zone, a fall).
    ///
    /// Godot's types: a slot, a team and a status are GDScript ints (long here). Godot keeps a dictionary's keys
    /// in the order they came: `Slots` is `team`'s order (Setup's), the order every loop over the roster takes
    /// (the decisions of a wipe, the HP sums of a time-out). Status, Knocker, KnockCause and Left are the
    /// dictionaries team_arena_net.gd's resumed host writes directly; like Godot's, they keep the slots of an
    /// earlier Setup and may hold slots the roster does not have.
    public sealed class TeamReferee
    {
        const string FILE = "res://scripts/team_referee.gd";

        public const long UP = 0;
        public const long KNOCKED = 1;
        public const long OUT = 2;

        /// One decision of Down, Leave or Wipe: Godot's [kind, slot, killer, headshot, cause].
        public readonly struct Decision : IEquatable<Decision>
        {
            /// Kind: "ko" knocked, "el" out (eliminated).
            public const string KO = "ko";
            public const string EL = "el";

            public readonly string Kind;
            public readonly long Slot;
            /// Whose kill it is (-1 nobody).
            public readonly long Killer;
            public readonly bool Headshot;
            /// What did it ("gun", "frag", "zone", "bleed", "left", ...).
            public readonly string Cause;

            public Decision(string kind, long slot, long killer, bool headshot, string cause)
            {
                Kind = kind;
                Slot = slot;
                Killer = killer;
                Headshot = headshot;
                Cause = cause;
            }

            public bool Equals(Decision o) => string.Equals(Kind, o.Kind, StringComparison.Ordinal) && Slot == o.Slot
                && Killer == o.Killer && Headshot == o.Headshot && string.Equals(Cause, o.Cause, StringComparison.Ordinal);

            public override bool Equals(object obj) => obj is Decision o && Equals(o);

            public override int GetHashCode() => unchecked((int)Slot * 31 + (int)Killer) ^ (Headshot ? 1 : 0);

            /// str(decision), Godot's text: ["ko", 1, 4, true, "gun"].
            public override string ToString() => GV.Str(new List<object> { Kind, Slot, Killer, Headshot, Cause });
        }

        readonly List<long> slots = new List<long>();
        readonly Dictionary<long, long> team = new Dictionary<long, long>();

        public TeamReferee()
        {
            Slots = slots.AsReadOnly();
            Team = new TeamView(this);
        }

        /// team's slots in Godot's order: Setup's.
        public IReadOnlyList<long> Slots { get; }
        /// team: slot -> 0 / 1 (Setup's; read-only between Setups), enumerated in Godot's order (Slots').
        public IReadOnlyDictionary<long, long> Team { get; }
        /// status: slot -> UP / KNOCKED / OUT.
        public Dictionary<long, long> Status { get; } = new Dictionary<long, long>();
        /// knocker: slot -> the slot that knocked it (-1).
        public Dictionary<long, long> Knocker { get; } = new Dictionary<long, long>();
        /// left: the slots that left the match (OUT every round).
        public HashSet<long> Left { get; } = new HashSet<long>();
        /// knock_cause: slot -> what knocked it ("gun", "frag", "zone", ...).
        public Dictionary<long, string> KnockCause { get; } = new Dictionary<long, string>();

        /// setup(slot_teams): the roster, in its order (a slot given twice keeps its first place and its last
        /// team, as Godot's dictionary would have it), then everyone UP.
        public void Setup(IEnumerable<KeyValuePair<long, long>> slotTeams)
        {
            if (slotTeams == null)
                throw new ArgumentNullException(nameof(slotTeams));
            // slot_teams.duplicate() first: Setup(Team) keeps the roster
            var given = new List<KeyValuePair<long, long>>(slotTeams);
            slots.Clear();
            team.Clear();
            foreach (KeyValuePair<long, long> kv in given)
            {
                if (!team.ContainsKey(kv.Key))
                    slots.Add(kv.Key);
                team[kv.Key] = kv.Value;
            }
            ResetRound();
        }

        /// Everyone UP again (but those who left).
        public void ResetRound()
        {
            foreach (long s in slots)
            {
                Status[s] = Left.Contains(s) ? OUT : UP;
                Knocker[s] = -1;
                KnockCause[s] = "";
            }
        }

        /// A fighter went down: its HP ran out (finished false) or, KNOCKED, its knock HP did (finished true).
        /// Returns the decisions in order: "ko" (knocked) or "el" (out); none when nothing changes (already OUT).
        /// (`finished` is Godot's unused _finished: the status decides.)
        public List<Decision> Down(long slot, long killer, bool headshot, string cause, bool finished)
        {
            var decisions = new List<Decision>();
            if (!team.ContainsKey(slot))
                return decisions;
            long st = StatusOf(slot);
            if (st == OUT)
                return decisions;
            if (st == KNOCKED)
            {
                // Finished off (or bled out): the kill is the finisher's when an enemy did it, else the knocker's
                // (the zone, a fall or bleeding out after their knock).
                long by = killer >= 0 && team.ContainsKey(killer) && team[killer] != team[slot] ? killer : KnockerOf(slot);
                Status[slot] = OUT;
                decisions.Add(new Decision(Decision.EL, slot, by, headshot && by == killer, cause));
                return decisions;
            }
            if (TeammateUp(slot))
            {
                Status[slot] = KNOCKED;
                Knocker[slot] = killer != slot ? killer : -1;
                KnockCause[slot] = cause;
                decisions.Add(new Decision(Decision.KO, slot, killer, headshot, cause));
                return decisions;
            }
            Status[slot] = OUT;
            decisions.Add(new Decision(Decision.EL, slot, killer, headshot, cause));
            decisions.AddRange(Wipe(team[slot]));
            return decisions;
        }

        /// A finished revive: true when it stands (the target is UP again).
        public bool Revive(long reviver, long target)
        {
            if (reviver == target || !team.ContainsKey(reviver) || !team.ContainsKey(target) || team[reviver] != team[target])
                return false;
            if (StatusOf(target) != KNOCKED || StatusOf(reviver) != UP)
                return false;
            Status[target] = UP;
            Knocker[target] = -1;
            KnockCause[target] = "";
            return true;
        }

        /// A member left the match: OUT now and every round after; the decisions as Down returns them.
        public List<Decision> Leave(long slot)
        {
            var decisions = new List<Decision>();
            if (!team.ContainsKey(slot) || Left.Contains(slot))
                return decisions;
            Left.Add(slot);
            if (StatusOf(slot) == OUT)
                return decisions;
            Status[slot] = OUT;
            decisions.Add(new Decision(Decision.EL, slot, -1, false, "left"));
            if (UpCount(team[slot]) == 0)
                decisions.AddRange(Wipe(team[slot]));
            return decisions;
        }

        public long UpCount(long t)
        {
            long n = 0;
            foreach (long s in slots)
            {
                if (team[s] == t && StatusOf(s) == UP)
                    n++;
            }
            return n;
        }

        /// The round as it stands: 0 or 1 won (the other team has nobody UP), 2 both down (a draw), -1 on.
        public long Winner()
        {
            long up0 = UpCount(0);
            long up1 = UpCount(1);
            if (up0 == 0 && up1 == 0)
                return 2;
            if (up1 == 0)
                return 0;
            if (up0 == 0)
                return 1;
            return -1;
        }

        /// At the time-out: the team whose UP fighters have more HP in all (hp: slot -> HP); -1 a draw. KNOCKED
        /// and OUT fighters count 0. Godot adds each team's HP into a two-item array indexed by the team: a team
        /// -1 or -2 counts from its end (as team 1 or 0), any other team past 1 is Godot's "Out of bounds get
        /// index" error, after which timeout_winner gives 0.
        public long TimeoutWinner(IReadOnlyDictionary<long, double> hp)
        {
            if (hp == null)
                throw new ArgumentNullException(nameof(hp));
            var sum = new double[2];
            foreach (long s in slots)
            {
                if (StatusOf(s) == UP && hp.TryGetValue(s, out double h))
                {
                    long t = team[s];
                    long i = t < 0 ? t + 2 : t;
                    if (i < 0 || i > 1)
                    {
                        ScriptError.Report("Out of bounds get index '" + GV.Str(t) + "' (on base: 'Array')",
                            "TeamReferee.timeout_winner", FILE, "112");
                        return 0;
                    }
                    sum[i] += GMath.Maxf(h, 0.0);
                }
            }
            if (GMath.Absf(sum[0] - sum[1]) < 0.5)
                return -1;
            return sum[0] > sum[1] ? 0 : 1;
        }

        bool TeammateUp(long slot)
        {
            foreach (long s in slots)
            {
                if (s != slot && team[s] == team[slot] && StatusOf(s) == UP)
                    return true;
            }
            return false;
        }

        /// _wipe(t): the team has nobody UP: its KNOCKED members go OUT (each the kill of the one who knocked it).
        /// Public: team_arena_net.gd's resumed host calls it (Godot has no private).
        public List<Decision> Wipe(long t)
        {
            var decisions = new List<Decision>();
            foreach (long s in slots)
            {
                if (team[s] == t && StatusOf(s) == KNOCKED)
                {
                    Status[s] = OUT;
                    decisions.Add(new Decision(Decision.EL, s, KnockerOf(s), false,
                        KnockCause.TryGetValue(s, out string cause) ? cause : "gun"));
                }
            }
            return decisions;
        }

        /// int(status.get(slot, OUT))
        long StatusOf(long slot) => Status.TryGetValue(slot, out long st) ? st : OUT;

        /// int(knocker.get(slot, -1))
        long KnockerOf(long slot) => Knocker.TryGetValue(slot, out long k) ? k : -1;

        /// Team: the roster as Godot's `team` dictionary has it, read-only, in Setup's order.
        sealed class TeamView : IReadOnlyDictionary<long, long>
        {
            readonly TeamReferee owner;

            public TeamView(TeamReferee owner)
            {
                this.owner = owner;
            }

            public long this[long slot] => owner.team[slot];

            public IEnumerable<long> Keys => owner.Slots;

            public IEnumerable<long> Values
            {
                get
                {
                    foreach (long s in owner.slots)
                        yield return owner.team[s];
                }
            }

            public int Count => owner.slots.Count;

            public bool ContainsKey(long slot) => owner.team.ContainsKey(slot);

            public bool TryGetValue(long slot, out long t) => owner.team.TryGetValue(slot, out t);

            public IEnumerator<KeyValuePair<long, long>> GetEnumerator()
            {
                foreach (long s in owner.slots)
                    yield return new KeyValuePair<long, long>(s, owner.team[s]);
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
