// TODO(brain): the squad lane's stand-in for the members of the brain lane's Bot.Brain.cs (ulane/brain e1dd966) that the
// team arena sets as team_arena.gd _spawn_fighters does (configure, enemies and allies through JoinTeam,
// perceive_timer, _retarget_t) or calls as its on_gunshot / on_footstep do (hear), not on this lane's base yet: the
// same names and shapes, keeping what they are given. Nothing reads them here: the bots stand still until the brain
// merges. Delete this file (and its .meta) when ulane/brain merges: Bot.Brain.cs declares the same members.
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Game
{
    public sealed partial class Bot
    {
        /// <summary>bot.gd target: the fighter it fights (the 1 vs 1's player; DUO / SQUAD: _retarget's pick).</summary>
        public FighterBase Target { get; set; }

        /// <summary>difficulty: 0 EASY, 1 NORMAL, 2 HARD (configure).</summary>
        public long Difficulty { get; private set; } = 1;

        /// <summary>perceive_timer: s to the next look (the team arena staggers its bots' looks).</summary>
        public double PerceiveTimer { get; set; }

        /// <summary>
        /// enemies, allies: DUO / SQUAD, the other team's fighters and this bot's teammates (JoinTeam); empty in the 1 vs 1,
        /// where `target` stays the one opponent.
        /// </summary>
        public List<FighterBase> Enemies { get; } = new List<FighterBase>();
        public List<FighterBase> Allies { get; } = new List<FighterBase>();

        /// <summary>_retarget_t: s to the next _retarget (the team arena staggers it).</summary>
        public double RetargetT { get; set; }

        /// <summary>The team arena it asks about knocked teammates and revives (team_arena.gd); null in the 1 vs 1.</summary>
        public IBotTeam TeamArena { get; private set; }

        /// <summary>configure(diff, enemy): the level (`diff` held to 0 EASY .. 2 HARD) and the enemy it fights.</summary>
        public void Configure(long diff, FighterBase enemy)
        {
            Difficulty = BotRules.Difficulty(diff);
            Target = enemy;
        }

        /// <summary>
        /// team_arena.gd _spawn_fighters for a bot: the team arena it asks about knocked teammates and revives, its enemies
        /// (members of the other team) and its allies (its own team's but itself); null: the 1 vs 1 (none).
        /// </summary>
        public void JoinTeam(IBotTeam team)
        {
            TeamArena = team;
            Enemies.Clear();
            Allies.Clear();
            if (team == null)
                return;
            int t = team.TeamOf(this);
            IReadOnlyList<FighterBase> foes = team.Members(1 - t);
            for (int i = 0; i < foes.Count; i++)
                Enemies.Add(foes[i]);
            IReadOnlyList<FighterBase> mates = team.Members(t);
            for (int i = 0; i < mates.Count; i++)
                if (mates[i] != this)
                    Allies.Add(mates[i]);
        }

        /// <summary>
        /// hear(pos, loudness): a shot (loudness 1) or a step (0.35) heard at `pos` (Godot space, the arena's own): the
        /// brain turns to it. Nothing here until the brain merges.
        /// </summary>
        public void Hear(GVec3 pos, double loudness)
        {
        }
    }
}
