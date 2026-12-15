// Squad lane (unity/squad STEP 2): scripts/team_arena.gd on main (46a80e5) as the team arena's revives and spectating:
// revive_candidate, start_revive, cancel_revive, revive_progress, spectate_next, spectated, _update_revives, _end_revive,
// _up_mates and _update_spectate (Arena.Team.cs holds the rest of STEP 2). A revive that runs its REVIVE_S ends here; the
// referee's stand-up that follows (_report_revive -> _apply_revive) is STEP 3's (Arena.TeamRounds.cs).
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    public sealed partial class Arena
    {
        readonly List<FighterBase> upMates = new List<FighterBase>(4);         // _up_mates' list (no list a tick)

        /// <summary>
        /// revive_candidate(f): a KNOCKED teammate within REVIVE_RANGE of `f` (who is UP, in the fight) that nobody else
        /// revives, nearest first (at the same distance the later one in the roster); null when none.
        /// </summary>
        public FighterBase ReviveCandidate(FighterBase f)
        {
            if (f == null || !f.IsAlive || f.Knocked || Phase != ArenaPhase.Fight)
                return null;
            FighterBase best = null;
            float bestD = (float)TeamRules.REVIVE_RANGE;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                FighterBase o = teamFighters[i];
                if (o != f && o.IsAlive && o.Knocked && f.AllyOf(o) && (o.RevivedBy == null || o.RevivedBy == f))
                {
                    float d = Distance(f, o);
                    if (d <= bestD)
                    {
                        best = o;
                        bestD = d;
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// start_revive(f, target): the HUD's REVIVE (and a bot's): `f`, UP and run on this phone, starts reviving its
        /// KNOCKED teammate `target` within REVIVE_RANGE (REVIVE_S standing still next to it): true when it does (or
        /// already did); false in any other phase, when either one cannot, when `f` revives another or another revives
        /// `target`, or when it is too far. The reviver's heal, sight, sprint and stick stop (the player also puts the
        /// item in hand away and lets go of FIRE), the target's revived_by is `f`, the kneel plays; the "revive started"
        /// mark.
        /// </summary>
        public bool StartRevive(FighterBase f, FighterBase target)
        {
            if (f == null || target == null || Phase != ArenaPhase.Fight || !RunsHere(f))
                return false;
            if (!f.IsAlive || f.Knocked || !target.IsAlive || !target.Knocked || !f.AllyOf(target))
                return false;
            if (f.Reviving == target)
                return true;
            if (f.Reviving != null || (target.RevivedBy != null && target.RevivedBy != f))
                return false;
            if (Distance(f, target) > TeamRules.REVIVE_RANGE)
                return false;
            f.BeginRevive(target);
            Mark("revive started");
            Announce("rvs", new List<object> { (long)f.Slot, (long)target.Slot });
            return true;
        }

        /// <summary>
        /// cancel_revive(f): `f`'s revive stops (the player's FIRE, its move, the distance, either one going down); the
        /// target bleeds again. Nothing when `f` revives nobody.
        /// </summary>
        public void CancelRevive(FighterBase f)
        {
            if (f == null || ReferenceEquals(f.Reviving, null))
                return;
            EndRevive(f);
            if (RunsHere(f))
                Announce("rvx", new List<object> { (long)f.Slot });
        }

        /// <summary>
        /// revive_progress(target): how far a revive of `target` has come, 0..1 while a teammate revives it, -1 when nobody
        /// does (the knocked player's own BEING REVIVED bar, the teammates panel).
        /// </summary>
        public double ReviveProgress(FighterBase target)
        {
            if (target == null || target.RevivedBy == null)
                return -1.0;
            FighterBase r = target.RevivedBy;
            if (r.Reviving != target)
                return -1.0;
            return GMath.Clampf(r.ReviveT / TeamRules.REVIVE_S, 0.0, 1.0);
        }

        /// <summary>
        /// spectate_next(): out of the round, the camera goes to the next teammate still UP (the HUD's NEXT): the one after
        /// the followed one in slot order (the first when the followed one is none of them). Nothing while the player is
        /// alive or when no teammate is UP.
        /// </summary>
        public void SpectateNext()
        {
            if (Player == null || Player.IsAlive)
                return;
            List<FighterBase> ups = UpMates();
            if (ups.Count == 0)
                return;
            int i = ups.IndexOf(Player.Spectating);
            Player.Spectating = ups[(i + 1) % ups.Count];
        }

        /// <summary>spectated(): whom the camera follows while the player is out (null: the player's own view).</summary>
        public FighterBase Spectated() => Player != null ? Player.SpectatingNow() : null;

        // _update_revives: the revives by fighters that run here, each tick of the fight: stopped (cancel_revive) when the
        // reviver is down or out, the target gone, up or out, the reviver's stick pushed past 0.2, the two farther apart
        // than REVIVE_CANCEL_M or the player's FIRE held (a reviver cannot shoot: Fighter.perform_shot); else it counts on
        // and ends at REVIVE_S (the referee's stand-up: _report_revive, STEP 3's).
        void UpdateRevives(double delta)
        {
            for (int i = 0; i < teamFighters.Count; i++)
            {
                FighterBase f = teamFighters[i];
                if (ReferenceEquals(f.Reviving, null) || !RunsHere(f))
                    continue;
                FighterBase t = f.Reviving;
                bool stop = !f.IsAlive || f.Knocked || t == null || !t.IsAlive || !t.Knocked
                    || f.MoveDirLength > 0.2f || Distance(f, t) > TeamRules.REVIVE_CANCEL_M;
                if (f is Player p && p.Firing)
                    stop = true;
                if (stop)
                {
                    CancelRevive(f);
                    continue;
                }
                f.ReviveT += delta;
                if (f.ReviveT >= TeamRules.REVIVE_S)
                {
                    EndRevive(f);
                    ReportRevive(f, t);
                }
            }
        }

        // _end_revive(f): the revive over (done or stopped): FighterBase.EndRevive (nobody revived, the target's
        // revived_by cleared when it was `f`, the kneel ends unless a heal plays)
        static void EndRevive(FighterBase f) => f.EndRevive();

        // _up_mates(): the player's teammates still UP (alive, not knocked), in slot order (one list, refilled each call)
        List<FighterBase> UpMates()
        {
            upMates.Clear();
            IReadOnlyList<FighterBase> mates = Members(MyTeam);
            for (int i = 0; i < mates.Count; i++)
            {
                FighterBase f = mates[i];
                if (f != Player && f.IsAlive && !f.Knocked)
                    upMates.Add(f);
            }
            return upMates;
        }

        // _update_spectate: out, the camera stays on a teammate still UP; else it follows the nearest teammate UP, else
        // (nobody UP), once the followed one is gone, the one who took the player out while that one lives (none: the
        // player's own view)
        void UpdateSpectate()
        {
            if (Player == null || Player.IsAlive)
                return;
            FighterBase cur = Player.Spectating;
            if (cur != null && cur.IsAlive && !cur.Knocked && Player.AllyOf(cur))
                return;
            FighterBase best = null;
            float bestD = float.PositiveInfinity;
            List<FighterBase> ups = UpMates();
            for (int i = 0; i < ups.Count; i++)
            {
                float d = Distance(ups[i], Player);
                if (d < bestD)
                {
                    best = ups[i];
                    bestD = d;
                }
            }
            if (best != null)
                Player.Spectating = best;
            else if (cur == null || !cur.IsAlive)
                Player.Spectating = SpectateKiller != null && SpectateKiller.IsAlive ? SpectateKiller : null;
        }

        // a.global_position.distance_to(b.global_position): the movement's places (Godot space; the distance is the same)
        static float Distance(FighterBase a, FighterBase b) => a.GodotPosition.DistanceTo(b.GodotPosition);
    }
}
