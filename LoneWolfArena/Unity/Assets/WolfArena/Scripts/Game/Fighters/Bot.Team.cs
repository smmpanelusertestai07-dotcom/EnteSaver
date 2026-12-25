// Brain lane: scripts/bot.gd's team errands on main (b2353d6; the file's last commit 3508844), DUO / SQUAD: _team_errand
// (revive a knocked teammate nearby; keep near a human teammate) and _crawl (knocked: toward the nearest teammate still
// up), over the team arena's IBotTeam (BotTeam.cs: the squad lane's team arena implements it). Godot space, the arena's
// own.
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;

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
        /// _team_errand(delta, may_follow): a knocked player whom it is to help up comes first (HelpUp; the game's own). Then,
        /// with no enemy in sight or shooting for REVIVE_QUIET_S, a knocked bot of its team within REVIVE_SEEK_M that nobody else revives: walked to, then revived (the team arena's start_revive) from
        /// within REVIVE_RANGE - 0.3 m on the floor and REVIVE_RANGE in 3-D (bot.gd b5f1a20c, lane sp-body:
        /// FighterBodies.NearEnoughToRevive; a mate lying up a slope holds the bot off with its legs farther than that in
        /// 3-D); else (`mayFollow`, and it does not go its own way as a round starts: OwnWay) its first human teammate up kept near: past
        /// FOLLOW_M it walks to its own place beside him (Beside) until it is there or within 4 m of him. True when it moved the bot
        /// (or stood it still to revive).
        /// </summary>
        public bool RunTeamErrand(double delta, bool mayFollow)
        {
            FighterBase he = HelpsNow();
            if (he != null)
            {
                HelpUp(he, delta);
                return true;
            }
            if (Now() - LastSeenTime > BotRules.REVIVE_QUIET_S && Now() - LastAttackedTime > BotRules.REVIVE_QUIET_S)
            {
                FighterBase down = null;
                double downD = BotRules.REVIVE_SEEK_M;
                for (int i = 0; i < Allies.Count; i++)
                {
                    FighterBase a = Allies[i];
                    if (a == null || a is Player || !a.IsAlive || !KnockedOf(a))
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
            if (!mayFollow || wayLeft > 0.0)
                return false;
            for (int i = 0; i < Allies.Count; i++)
            {
                FighterBase a = Allies[i];
                // a human's fighter: the player (TODO(duelnet): or a RemoteFighter, a human on another phone)
                if (a == null || !a.IsAlive || KnockedOf(a) || !(a is Player))
                    continue;
                double d = motion.Position.DistanceTo(Pos(a));
                if (d > BotRules.FOLLOW_M || (following && d > FOLLOW_NEAR_M && motion.Position.DistanceTo(beside) > THERE_BESIDE_M))
                {
                    besideT = following ? besideT - delta : 0.0;
                    following = true;
                    if (besideT <= 0.0)
                    {
                        besideT = BESIDE_S;
                        beside = Beside(a);
                    }
                    GVec3 goal = beside;
                    MoveTo(goal, delta);
                    FacePoint(goal + (goal - motion.Position) + GVec3.UP * 1.4f, delta, 0.5);
                    return true;
                }
                break;
            }
            following = false;
            return false;
        }

        // --- a knocked player (the game's own: BotRules.HUMAN_QUIET_S and what follows it) ---------------------------------

        double helpWallAt = double.NegativeInfinity;    // when it last thought of a wall beside him

        /// <summary>It could help a knocked player of its team up now: up itself, with nothing else in its hands, and nobody in its sight or
        /// at its throat for HUMAN_QUIET_S.</summary>
        public bool CanHelp => motion.Alive && !motion.Knocked && !motion.Frozen && !motion.Reviving && !motion.Healing && !Throwing
            && (State == BotRules.S.SEARCH || State == BotRules.S.CHASE)
            && Now() - LastSeenTime > BotRules.HUMAN_QUIET_S && Now() - LastAttackedTime > BotRules.HUMAN_QUIET_S;

        /// <summary>The knocked player whom it is to help up, it and nobody else (IBotTeam.HelperOf); null: none.</summary>
        public FighterBase HelpsNow()
        {
            if (TeamArena == null || (State != BotRules.S.SEARCH && State != BotRules.S.CHASE))
                return null;
            for (int i = 0; i < Allies.Count; i++)
            {
                FighterBase a = Allies[i];
                if (a is Player && a != null && a.IsAlive && KnockedOf(a) && TeamArena.HelperOf(a) == this)
                    return a;
            }
            return null;
        }

        // One tick of it: to him; near enough it may set up a wall toward the enemy it knows of, then it kneels down to him.
        void HelpUp(FighterBase down, double delta)
        {
            GVec3 at = Pos(down);
            if (!FighterBodies.NearEnoughToRevive(motion.Position, at))
            {
                MoveTo(at, delta);
                FacePoint(at + GVec3.UP * 1.2f, delta, 0.6);
                return;
            }
            motion.MoveDir = GVec2.ZERO;
            motion.Sprinting = false;
            if (Now() - helpWallAt > BotRules.HELP_WALL_REST_S && Shields > 0 && P.Shield > 0.0 && HasInfo
                && Now() - LastSeenTime < BotRules.HELP_WALL_S)
            {
                helpWallAt = Now();
                if (rng.Randf() < BotRules.HELP_WALL[(int)Difficulty])
                    DeployShield(W(LastSeenPos) - transform.position, 2f);
            }
            FacePoint(at + GVec3.UP * 0.3f, delta, 0.8);
            TeamArena?.StartRevive(this, down);
        }

        static readonly List<GVec3> wayThere = new List<GVec3>(32);

        /// <summary>How far (m) it has to walk to `p` (Godot space): along the mesh, straight while there is none; infinite where no way
        /// leads there.</summary>
        public double WayTo(GVec3 p)
        {
            if (!NavReady)
                return Flat(motion.Position, p);
            wayThere.Clear();
            QueryPath(motion.Position, p, wayThere);
            int n = wayThere.Count;
            if (n == 0 || Flat(wayThere[n - 1], p) > TeamRules.REVIVE_RANGE)
                return double.PositiveInfinity;
            double m = Flat(motion.Position, wayThere[0]);
            for (int i = 1; i < n; i++)
                m += wayThere[i - 1].DistanceTo(wayThere[i]);
            return m;
        }

        // Where each of a team walks beside its human teammate, by its place in the team (right and behind him as he looks, m): to his
        // left, to his right, or well behind him; and the Godot game's place, where a wall leaves no room for that.
        static readonly GVec3[] BESIDE = { new GVec3(0f, 0f, 6f), new GVec3(-3.5f, 0f, 1f), new GVec3(3.5f, 0f, 1f), new GVec3(0f, 0f, 6f) };
        static readonly GVec3 BESIDE_ELSE = new GVec3(1.2f, 0f, 3f);
        // How often it looks where that is (s), how near to it is there (m), and how far off the mesh it may be (m).
        const double BESIDE_S = 0.25, THERE_BESIDE_M = 1.5, BESIDE_OFF_M = 0.8;
        GVec3 beside;
        double besideT;

        /// <summary>Its place beside its human teammate `a` now: its own, else the one across from it, else close behind him; on the
        /// mesh, with no wall between him and it.</summary>
        public GVec3 Beside(FighterBase a)
        {
            GVec3 at = Pos(a);
            double yaw = MotionOf(a).AimYaw;
            int slot = TeamArena != null ? TeamArena.SlotOf(this) : 0;
            if (BrainArena() == null)
                return at + BotSteer.RotY(yaw, BESIDE[slot & 3]);
            for (int i = 0; i < 2; i++)
            {
                GVec3 p = BESIDE[slot & 3];
                if (i == 1)
                    p = p.x != 0f ? new GVec3(-p.x, p.y, p.z) : new GVec3(BESIDE_ELSE.x, 0f, p.z * 0.7f);
                GVec3 want = at + BotSteer.RotY(yaw, p), on = NavPoint(want);
                if (Flat(on, want) < BESIDE_OFF_M && !SightBlocked(W(at + GVec3.UP), W(on + GVec3.UP)))
                    return on;
            }
            return NavPoint(at + BotSteer.RotY(yaw, new GVec3(slot % 2 == 0 ? BESIDE_ELSE.x : -BESIDE_ELSE.x, 0f, BESIDE_ELSE.z)));
        }

        double wayLeft;                 // s it still goes its own way into the hall (0 or less: it does not)
        bool wayTaken;                  // it had one this round

        /// <summary>It goes into the hall by its own way, as a round starts: it follows nobody meanwhile.</summary>
        public bool OnItsWay => wayLeft > 0.0;

        // reset_for_round
        void ResetWay()
        {
            wayLeft = 0.0;
            wayTaken = false;
        }

        // Its own way into the hall: one of the map's ways (MapData.Ways), another one than its mates' as far as there are enough of
        // them, and every round the next one. INF: it has no mates, the map has no ways, or it had its way this round.
        GVec3 OwnWay(Arena a)
        {
            MapData map = GameMaps.DataOf(a.Map);
            if (wayTaken || map == null || map.Ways.Length == 0 || TeamArena == null || Allies.Count == 0)
                return GVec3.INF;
            wayTaken = true;
            wayLeft = BotRules.WAY_S;
            IReadOnlyList<FighterBase> team = TeamArena.Members(TeamArena.TeamOf(this));
            int place = 0;
            for (int i = 0; i < team.Count; i++)
                if (team[i] == this)
                    place = i;
            return NavPoint(map.Ways[(place + a.RoundIndex) % map.Ways.Length]);
        }

        // How much farther (m) the enemy `e` counts to it: CROWD_M when CROWD of its mates have him in sight already.
        double Crowded(FighterBase e)
        {
            int on = 0;
            for (int i = 0; i < Allies.Count; i++)
                if (Allies[i] is Bot b && b != null && b.Target == e && b.SeeTarget && b.IsAlive && !KnockedOf(b))
                    on++;
            return on >= BotRules.CROWD ? BotRules.CROWD_M : 0.0;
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
