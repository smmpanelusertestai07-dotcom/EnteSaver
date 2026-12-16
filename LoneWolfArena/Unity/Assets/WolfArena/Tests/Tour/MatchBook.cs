// The qa lane (STEP 4): tests/match_lab.gd (pin 0f78631), MATCH LAB's numbers, engine-free: what the player's shots did
// by press family (_fam: shots, hits, head hits, presses with a head hit; the shots that only hit a knocked enemy apart),
// the time to kill (the player's first hit on an enemy to its going down: "s" over the enemy's life, "fight" from the
// first hit of the last fight, hits at most FIGHT_GAP_S apart, "hp0" the HP it had when that fight began), the time to be
// killed (the same from the damage the player took), the rounds, and a match's row (the JSON line match_lab_report.py
// reads: its values the types GDScript gives them, ints as long and floats as double, so GodotJson writes the same
// numbers). The fighters are keys by reference (Godot's Object keys); the run (MatchLab.cs) hands each signal's values in,
// the HP read only where Godot reads it. Engine-free: MatchBookTests.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public sealed class MatchBook
    {
        /// <summary>A fighter as a dictionary key: the object itself (Unity's objects compare by their instance).</summary>
        sealed class ByReference : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);

            public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }

        static readonly ByReference Same = new ByReference();

        /// <summary>A family's row's counts, in their order.</summary>
        public static readonly string[] FAM_KEYS = { "presses", "shots", "hits", "heads", "head1", "down_shots" };

        /// <summary>_fam: family -> {"presses", "shots", "hits", "heads", "head1", "down_shots"} (in the order first used).</summary>
        public readonly GDict Fam = new GDict();

        /// <summary>_family: the press now (its shots go to its row; "" before the first: "none").</summary>
        public string Family = "";

        public long PressHeads;
        public long PressShots;
        double shotHead;
        double shotBody;
        bool shotDown;
        readonly Dictionary<object, long> firstHit = new Dictionary<object, long>(Same);     // enemy -> the player's first hit (this life)
        readonly Dictionary<object, long> fightHit = new Dictionary<object, long>(Same);     // ... its first hit in this fight
        readonly Dictionary<object, long> lastHit = new Dictionary<object, long>(Same);      // ... its last hit
        readonly Dictionary<object, KeyValuePair<long, double>> shotHp =
            new Dictionary<object, KeyValuePair<long, double>>(Same);                         // ... [tick, its HP before the first hit of that tick]
        readonly Dictionary<object, double> fightHp = new Dictionary<object, double>(Same);    // ... its HP when the last fight began
        readonly Dictionary<object, long> downedAt = new Dictionary<object, long>(Same);     // fighter -> the tick it went down

        /// <summary>_hurt_since: the tick of the first damage the player took (this life); -1 none.</summary>
        public long HurtSince = -1;

        /// <summary>_hurt_last: the tick of the last damage it took.</summary>
        public long HurtLast = MatchLabRules.LONG_AGO;

        /// <summary>_hurt_fight: the tick of the first damage it took in this fight.</summary>
        public long HurtFight = -1;

        /// <summary>_hurt_hp: the player's HP when that fight began.</summary>
        public double HurtHp = MatchLabRules.MAX_HP;

        public readonly List<object> Ttk = new List<object>();
        public readonly List<object> Ttd = new List<object>();
        public readonly List<object> Rounds = new List<object>();

        /// <summary>_round_t0: the tick the round's fight began.</summary>
        public long RoundT0;

        /// <summary>_round_score: [the player's side's rounds, the other side's] as the fight began.</summary>
        public long[] RoundScore = { 0, 0 };

        /// <summary>_reset_numbers' numbers (a match's start; the shot in flight and the press's counts carry over, as Godot's).</summary>
        public void Reset()
        {
            Family = "";
            Fam.Clear();
            firstHit.Clear();
            fightHit.Clear();
            lastHit.Clear();
            shotHp.Clear();
            fightHp.Clear();
            downedAt.Clear();
            HurtSince = -1;
            HurtLast = MatchLabRules.LONG_AGO;
            HurtFight = -1;
            HurtHp = MatchLabRules.MAX_HP;
            Ttk.Clear();
            Ttd.Clear();
            Rounds.Clear();
        }

        /// <summary>_on_phase into FIGHT: the round's clock and score, the hits and the downs of the last one forgotten.</summary>
        public void RoundBegins(long tick, long[] score)
        {
            RoundT0 = tick;
            RoundScore = score;
            firstHit.Clear();
            fightHit.Clear();
            lastHit.Clear();
            downedAt.Clear();
            HurtSince = -1;
        }

        /// <summary>_on_phase out of FIGHT: the round's entry (its number, length, who won it, the player's gun, the enemies'
        /// guns, whether the player was up at the end).</summary>
        public void RoundEnds(long round, long tick, long[] score, string gun, List<object> foes, bool alive)
        {
            Rounds.Add(new GDict
            {
                { "round", round },
                { "s", GMath.Snapped((tick - RoundT0) * MatchLabRules.TICK, 0.1) },
                { "won", MatchLabRules.RoundWon(score, RoundScore) },
                { "gun", gun },
                { "foes", foes },
                { "alive", alive },
            });
        }

        /// <summary>_fam_row: the family's row, made when first used ("" counts as "none").</summary>
        public GDict FamRow(string fam)
        {
            string key = fam != "" ? fam : "none";
            if (!Fam.Has(key))
            {
                var row = new GDict();
                foreach (string k in FAM_KEYS)
                    row[k] = 0L;
                Fam[key] = row;
            }
            return (GDict)Fam[key];
        }

        static void Add(GDict row, string key, long n) => row[key] = GV.Int(row[key]) + n;

        /// <summary>_start_press's numbers: the family, no shot and no head hit yet.</summary>
        public void PressStarted(string family)
        {
            Family = family;
            PressHeads = 0;
            PressShots = 0;
        }

        /// <summary>_end_press's numbers: one press more of its family, and one with a head hit when it had one.</summary>
        public void PressEnded()
        {
            GDict r = FamRow(Family);
            Add(r, "presses", 1);
            Add(r, "head1", PressHeads > 0 ? 1 : 0);
        }

        /// <summary>
        /// _on_hit: the player hit `target` (an enemy). A knocked one not knocked by this very tick's shot: a finishing
        /// shot, apart. Else the shot's damage (head or body) and the fight's start (a hit more than FIGHT_GAP_S after the
        /// last one: its HP as the tick began, else `hp()` + amount: its HP read now).
        /// </summary>
        public void OnHit(long tick, object target, bool knocked, double amount, bool headshot, Func<double> hp)
        {
            if (knocked && Get(downedAt, target, -1) != tick)
            {
                shotDown = true;
                return;
            }
            if (headshot)
                shotHead += amount;
            else
                shotBody += amount;
            if (!firstHit.ContainsKey(target))
                firstHit[target] = tick;
            if ((tick - Get(lastHit, target, MatchLabRules.LONG_AGO)) * MatchLabRules.TICK > MatchLabRules.FIGHT_GAP_S)
            {
                fightHit[target] = tick;
                KeyValuePair<long, double> before = shotHp.TryGetValue(target, out KeyValuePair<long, double> b)
                    ? b
                    : new KeyValuePair<long, double>(-1, MatchLabRules.MAX_HP);
                fightHp[target] = before.Key == tick ? before.Value : hp() + amount;
            }
            lastHit[target] = tick;
        }

        /// <summary>_on_foe_hurt: an enemy's damage as it lands (its HP already lowered): from the player and the enemy up,
        /// its HP before the player's first hit of this tick (`hp()` + amount).</summary>
        public void OnFoeHurt(long tick, object f, bool byPlayer, Func<bool> knocked, double amount, Func<double> hp)
        {
            if (byPlayer && !knocked() && (shotHp.TryGetValue(f, out KeyValuePair<long, double> s) ? s.Key : -1) != tick)
                shotHp[f] = new KeyValuePair<long, double>(tick, hp() + amount);
        }

        /// <summary>_on_fired: a shot left the player's gun (a shotgun's shell: all its pellets): it hit, hit the head, or
        /// only hit a knocked enemy.</summary>
        public void OnFired()
        {
            GDict r = FamRow(Family);
            PressShots += 1;
            if (shotHead > 0.0 || shotBody > 0.0 || !shotDown)
            {
                Add(r, "shots", 1);
                Add(r, "hits", shotHead > 0.0 || shotBody > 0.0 ? 1 : 0);
                if (shotHead > 0.0)
                {
                    Add(r, "heads", 1);
                    PressHeads += 1;
                }
            }
            else
            {
                Add(r, "down_shots", 1);
            }
            shotHead = 0.0;
            shotBody = 0.0;
            shotDown = false;
        }

        /// <summary>
        /// _on_foe_down: an enemy went down (knocked or out). Downed by the player after its first hit: a time to kill
        /// (`gun`: the player's weapon's id, `distance` to it, `knock`: it is knocked), read only then. (The shot that downs
        /// it reports its hit after this: a fight it starts lasts no time.)
        /// </summary>
        public void OnFoeDown(long tick, object victim, bool byPlayer, bool headshot, Func<string> gun, Func<double> distance,
            Func<bool> knock)
        {
            downedAt[victim] = tick;
            if (byPlayer && firstHit.TryGetValue(victim, out long first))
            {
                bool newFight = (tick - Get(lastHit, victim, MatchLabRules.LONG_AGO)) * MatchLabRules.TICK > MatchLabRules.FIGHT_GAP_S;
                long fight = newFight ? tick : Get(fightHit, victim, tick);
                KeyValuePair<long, double> shot = shotHp.TryGetValue(victim, out KeyValuePair<long, double> s)
                    ? s
                    : new KeyValuePair<long, double>(-1, -1.0);
                double hp0 = newFight
                    ? (shot.Key == tick ? shot.Value : -1.0)
                    : (fightHp.TryGetValue(victim, out double h) ? h : -1.0);
                Ttk.Add(new GDict
                {
                    { "s", GMath.Snapped((tick - first) * MatchLabRules.TICK, 0.001) },
                    { "fight", GMath.Snapped((tick - fight) * MatchLabRules.TICK, 0.001) },
                    { "hp0", GMath.Roundf(hp0) },
                    { "gun", gun() },
                    { "head", headshot },
                    { "d", GMath.Snapped(distance(), 0.1) },
                    { "knock", knock() },
                });
            }
            firstHit.Remove(victim);
            fightHit.Remove(victim);
            fightHp.Remove(victim);
        }

        /// <summary>An enemy revived: its life starts again (its first hit forgotten).</summary>
        public void OnFoeRevived(object victim) => firstHit.Remove(victim);

        /// <summary>
        /// _on_hurt: the player took damage. Counted (true) when it is some and from another fighter, the player up (DUO,
        /// SQUAD: the hits that finish a knocked player are not: its going down was, at the knock): a fight's start
        /// (`hp()`: its HP now) and the first damage of this life. The caller logs the hit when it is counted.
        /// </summary>
        public bool OnHurt(long tick, double amount, bool fromAnother, bool knocked, Func<double> hp)
        {
            if (!(amount > 0.0 && fromAnother && !knocked))
                return false;
            if ((tick - HurtLast) * MatchLabRules.TICK > MatchLabRules.FIGHT_GAP_S)
            {
                HurtFight = tick;
                HurtHp = hp() + amount;
            }
            HurtLast = tick;
            if (HurtSince < 0)
                HurtSince = tick;
            return true;
        }

        /// <summary>_on_player_down: the player went down (knocked or out) at another fighter's hands after taking damage:
        /// a time to be killed (`gun`: the killer's weapon's id).</summary>
        public void OnPlayerDown(long tick, bool byAnother, bool headshot, Func<string> gun)
        {
            if (HurtSince >= 0 && byAnother)
            {
                bool newFight = (tick - HurtLast) * MatchLabRules.TICK > MatchLabRules.FIGHT_GAP_S || HurtFight < 0;
                long fight = newFight ? tick : HurtFight;
                Ttd.Add(new GDict
                {
                    { "s", GMath.Snapped((tick - HurtSince) * MatchLabRules.TICK, 0.001) },
                    { "fight", GMath.Snapped((tick - fight) * MatchLabRules.TICK, 0.001) },
                    { "hp0", newFight ? -1.0 : GMath.Roundf(HurtHp) },
                    { "gun", gun() },
                    { "head", headshot },
                });
            }
            HurtSince = -1;
        }

        /// <summary>The player revived: its life starts again.</summary>
        public void OnPlayerRevived() => HurtSince = -1;

        static long Get(Dictionary<object, long> d, object key, long fallback) => d.TryGetValue(key, out long v) ? v : fallback;

        // ------------------------------------------------------------------ the row

        /// <summary>A side's bots' numbers: {"shots", "hits", "heads": ints, "damage": a float}.</summary>
        public static GDict Side() => new GDict { { "shots", 0L }, { "hits", 0L }, { "heads", 0L }, { "damage", 0.0 } };

        /// <summary>A fighter's stats into its side.</summary>
        public static void AddTo(GDict side, long shots, long hits, long heads, double damage)
        {
            Add(side, "shots", shots);
            Add(side, "hits", hits);
            Add(side, "heads", heads);
            side["damage"] = GV.Float(side["damage"]) + damage;
        }

        /// <summary>The player's stats in the row (the damage, taken and healed rounded to ints).</summary>
        public static GDict PlayerRow(long shots, long hits, long heads, double damage, long kills, long knocks, long revives, double taken,
            double healed) => new GDict
        {
            { "shots", shots },
            { "hits", hits },
            { "heads", heads },
            { "damage", GMath.Roundi(damage) },
            { "kills", kills },
            { "knocks", knocks },
            { "revives", revives },
            { "taken", GMath.Roundi(taken) },
            { "healed", GMath.Roundi(healed) },
        };

        /// <summary>The families' rows summed.</summary>
        public GDict All()
        {
            var all = new GDict();
            foreach (string k in FAM_KEYS)
                all[k] = 0L;
            foreach (KeyValuePair<string, object> fam in Fam)
                foreach (string k in FAM_KEYS)
                    Add(all, k, GV.Int(((GDict)fam.Value)[k]));
            return all;
        }

        /// <summary>_row: match `index`'s row (`score`: the sides' rounds; `player`: PlayerRow; `allies`, `enemies`: Side
        /// rows of the other fighters).</summary>
        public GDict Row(string mode, long level, string gun, long index, bool ended, double gameS, double wallS, long[] score,
            GDict player, GDict allies, GDict enemies) => new GDict
        {
            { "mode", mode },
            { "level", level },
            { "gun", gun },
            { "match", index },
            { "ended", ended },
            { "won", score[0] > score[1] },
            { "score", new List<object> { score[0], score[1] } },
            { "rounds", GV.Deep(Rounds) },
            { "game_s", GMath.Snapped(gameS, 0.1) },
            { "wall_s", GMath.Snapped(wallS, 0.1) },
            { "speed", GMath.Snapped(gameS / GMath.Maxf(wallS, 0.001), 0.01) },
            { "player", player },
            { "all", All() },
            { "fam", Fam.Duplicate(true) },
            { "ttk", GV.Deep(Ttk) },
            { "ttd", GV.Deep(Ttd) },
            { "allies", allies },
            { "enemies", enemies },
        };
    }
}
