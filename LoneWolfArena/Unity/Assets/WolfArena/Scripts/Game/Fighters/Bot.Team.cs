// Brain lane: scripts/bot.gd's team errands on main (b2353d6; the file's last commit 3508844), DUO / SQUAD: _team_errand
// (revive a knocked teammate nearby; keep near a human teammate) and _crawl (knocked: toward the nearest teammate still
// up), over the team arena's IBotTeam (BotTeam.cs: the squad lane's team arena implements it). Godot space, the arena's
// own.
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game
{
    public partial class Bot
    {
        /// <summary>m: _crawl stops this near the teammate it crawls to.</summary>
        public const double CRAWL_NEAR_M = 1.5;

        /// <summary>m: _team_errand keeps following a human teammate until this near (it starts past FOLLOW_M).</summary>
        public const double FOLLOW_NEAR_M = 4.0;

        bool following;                 // _following

        /// <summary>_following: it is on its way to its human teammate's side.</summary>
        public bool Following => following;

        /// <summary>
        /// _team_errand(delta, may_follow): with no enemy in sight or shooting for REVIVE_QUIET_S, a knocked teammate
        /// within REVIVE_SEEK_M that nobody else revives: walked to, then revived (the team arena's start_revive) from
        /// within REVIVE_RANGE - 0.3 m on the floor and REVIVE_RANGE in 3-D (bot.gd b5f1a20c, lane sp-body:
        /// FighterBodies.NearEnoughToRevive; a mate lying up a slope holds the bot off with its legs farther than that in
        /// 3-D); else (`mayFollow`) its first human teammate up kept near: past FOLLOW_M (or 4 m once on its way) it walks
        /// to a spot 3 m behind and 1.2 m to the side its slot gives. True when it moved the bot (or stood it still to
        /// revive).
        /// </summary>
        public bool RunTeamErrand(double delta, bool mayFollow)
        {
            if (Now() - LastSeenTime > BotRules.REVIVE_QUIET_S && Now() - LastAttackedTime > BotRules.REVIVE_QUIET_S)
            {
                FighterBase down = null;
                double downD = BotRules.REVIVE_SEEK_M;
                for (int i = 0; i < Allies.Count; i++)
                {
                    FighterBase a = Allies[i];
                    if (a == null || !a.IsAlive || !KnockedOf(a))
                        continue;
                    FighterBase by = TeamArena != null ? TeamArena.RevivedBy(a) : null;
                    if (by != null && by != this)
                        continue;
                    double d = motion.Position.DistanceTo(Pos(a));
                    if (d < downD)
                    {
                        down = a;
                        downD = d;
                    }
                }
                if (down != null)
                {
                    GVec3 at = Pos(down);
                    // near enough on the floor (its lying legs hold the bot off up to 1.62 m away there, 1.57 on the flat,
                    // and on a slope or stairs farther than that in 3-D), and within the revive's range (bot.gd b5f1a20c)
                    if (FighterBodies.NearEnoughToRevive(motion.Position, at))
                    {
                        motion.MoveDir = GVec2.ZERO;
                        motion.Sprinting = false;
                        FacePoint(at + GVec3.UP * 0.3f, delta, 0.8);
                        if (TeamArena != null)
                            TeamArena.StartRevive(this, down);
                    }
                    else
                    {
                        MoveTo(at, delta);
                        FacePoint(at + GVec3.UP * 1.2f, delta, 0.6);
                    }
                    return true;
                }
            }
            if (!mayFollow)
                return false;
            for (int i = 0; i < Allies.Count; i++)
            {
                FighterBase a = Allies[i];
                // a human's fighter: the player (TODO(duelnet): or a RemoteFighter, a human on another phone)
                if (a == null || !a.IsAlive || KnockedOf(a) || !(a is Player))
                    continue;
                double d = motion.Position.DistanceTo(Pos(a));
                if (d > BotRules.FOLLOW_M || (following && d > FOLLOW_NEAR_M))
                {
                    following = true;
                    int slot = TeamArena != null ? TeamArena.SlotOf(this) : 0;
                    GVec3 offset = new GVec3(slot % 2 == 0 ? 1.2f : -1.2f, 0f, 3.0f);
                    GVec3 behind = Pos(a) + BotSteer.RotY(MotionOf(a).AimYaw, offset);
                    GVec3 goal = BrainArena() != null ? NavPoint(behind) : behind;
                    MoveTo(goal, delta);
                    FacePoint(goal + (goal - motion.Position) + GVec3.UP * 1.4f, delta, 0.5);
                    return true;
                }
                break;
            }
            following = false;
            return false;
        }

        partial void TeamErrand(double delta, bool mayFollow, ref bool moved)
        {
            moved = RunTeamErrand(delta, mayFollow);
        }

        partial void Crawl(double delta)
        {
            RunCrawl(delta);
        }

        /// <summary>
        /// _crawl(delta): knocked, toward the nearest teammate still up (no gun, no items); still when there is none, it is
        /// within CRAWL_NEAR_M, or someone revives it. (_think runs it for a knocked bot; the knock is the squad lane's.)
        /// </summary>
        public void RunCrawl(double delta)
        {
            FighterBase best = null;
            double bestD = double.PositiveInfinity;
            for (int i = 0; i < Allies.Count; i++)
            {
                FighterBase a = Allies[i];
                if (a == null || !a.IsAlive || KnockedOf(a))
                    continue;
                double d = motion.Position.DistanceTo(Pos(a));
                if (d < bestD)
                {
                    best = a;
                    bestD = d;
                }
            }
            if (best == null || bestD < CRAWL_NEAR_M || (TeamArena != null && TeamArena.RevivedBy(this) != null))
            {
                motion.MoveDir = GVec2.ZERO;
                return;
            }
            GVec3 at = Pos(best);
            MoveTo(at, delta);
            FacePoint(at + GVec3.UP * 0.4f, delta, 0.5);
        }
    }
}
