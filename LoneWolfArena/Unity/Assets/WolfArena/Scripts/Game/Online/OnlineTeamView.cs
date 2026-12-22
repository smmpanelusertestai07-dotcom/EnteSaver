// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineTeamView.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The online match's team layer, OnlineArenaView's other half: the HUD's ITeamArenaView (team_arena.gd's read API and its
// REVIVE / STOP / NEXT calls, as hud_team.gd uses them) over MatchView, the spectating that goes with it (player.gd die,
// spectating_now and its eliminated view, team_arena.gd spectate_next and _update_spectate), and the ROSTER's marks
// (team_arena_net.gd _on_member_left's LEFT; _on_peer_away's AWAY is OnlineFighterView.Away, the HUD's RECONNECTING...).
// THE TEAM, on the room's word:
//   TeamSize, MyTeam     WELCOME's mode (DUO 2, SQUAD 4, a BR's largest group 4, the 1 vs 1 1) and team; before the
//                        WELCOME the mode the lobby asked for (ModeId: game.gd's team_match), as Godot's team_size is known
//                        before the match, so the HUD bound at the start gets its team layer
//   Members(t)           the ROSTER's fighters of team t in slot order (the player too, and a player who left)
//   TeamLeader(t)        the lobby group's leader on the player's team, as team_leader flags the group's leader, who hosts
//                        there (GroupLeader: the Cloud's group; on its seat by the id the talk heard on it, PlayerIdOf, else
//                        by its name on the ROSTER); null, no flag, for a team without one: players the server put
//                        together, and the other team (team_leader's own all-human rule: no leader this phone knows)
//   StatusOf(f)          "left" (the ROSTER's left), "out", "knocked", "up"
//   ReviveCandidate(f)   in the FIGHT, the knocked teammate nearest `f` within REVIVE_RANGE that no other teammate revives
//   ReviveProgress(t)    the player's revive of t, or a teammate's of the knocked player: YOUR STATE's revive time left
//                        over REVIVE_S; another teammate's revive of t: the room sends only that teammate's REVIVING bit,
//                        so its time since the bit rose over REVIVE_S (whom it revives: its nearest knocked teammate
//                        within REVIVE_CANCEL_M, the room's own candidate rule); -1 when nobody revives t
//   StartRevive(f, t)    the player only (runs_here), at team_arena.gd start_revive's checks: REVIVE held
//                        (MatchControls.SetReviving: the item away, FIRE let go, the sight and the sprint ended) until STOP
//                        (CancelRevive), until the room's revive ends (done, or the room stopped it: moving, FIRE), or
//                        until the room has not taken it after REVIVE_ASK_S; the room revives its own candidate, the one
//                        ReviveCandidate names
// SPECTATING (player.gd die / spectating_now / _process, team_arena.gd _update_spectate / spectate_next): out of the round,
//   whom the camera follows is the one who took the player out, once SPECTATE_WAIT_S of the fall went by; in a team
//   match the nearest teammate still up instead (NEXT: the next of them), else the one who did it while it is alive. The
//   camera (player.gd _process, not alive): down at the own body (0.6 m up, the pitch easing to -38 deg, the arm easing out
//   to 4.5 m), or at the watched one's eyes behind its shoulder (the arm CAM_DIST), its aim's yaw and 0.6 of its pitch
//   (clamped to -25..15 deg) less 6 deg, cut to it at once and followed smoothly; PlayerCamera's rig without its sweeps, as
//   the online scene's own camera, which this places over (LateUpdate after the scene's). A new round's PREP clears it
//   all (reset_for_round).
// THE ROSTER'S MARKS (team_arena_net.gd _on_member_left): a player who LEFT (the room's left flag, new in this ROSTER): in a
//   team match before the END, "<NAME> LEFT" in the centre (2 s, white, 64) and, its fighter still in the round, out with
//   the team feed's LEFT line (team_arena.gd _feed "left"; fighter.gd die: no elimination burst for one who left); out every
//   round after (OnlineFighterView.MarkUp). The first ROSTER of a view (a phone that joins or rejoins) marks who already
//   left without a word (_put_gone_down). The 1 vs 1's leaver ends the match (the room's RESULT: OnlineArenaView.TellEnded).
// Not here: stand_in_id and its referee (all-human phones decided an away host's fighter on a stand-in): the room decides
// every fighter, away or not, so there is no stand-in to show.
// Allocates nothing per frame: the team lists are made again on a ROSTER only.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    public sealed partial class OnlineArenaView : ITeamArenaView
    {
        /// fighter.gd KNOCK_HP, REVIVE_S, REVIVE_RANGE and team_arena.gd REVIVE_CANCEL_M (the room's FIGHTER and TEAM rules).
        public const float KNOCK_HP = 100f;
        public const float REVIVE_S = 5f;
        public const float REVIVE_RANGE = 2f;
        public const float REVIVE_CANCEL_M = 2.5f;
        /// player.gd die: the camera stays on the own fall this long before it goes to whom it follows.
        public const float SPECTATE_WAIT_S = 1f;
        /// A REVIVE the room has not taken this long after it was asked is let go (MatchControls' ask wait).
        public const float REVIVE_ASK_S = 1f;
        /// player.gd _process: the camera's arm over the own body while out (watching someone: PlayerCamera.CAM_DIST).
        public const float DEAD_VIEW_DIST = 4.5f;

        const double Deg = Math.PI / 180.0;
        static readonly IReadOnlyList<IFighterView> NoMembers = Array.Empty<IFighterView>();

        readonly Dictionary<int, List<IFighterView>> teamMembers = new Dictionary<int, List<IFighterView>>();
        readonly List<OnlineFighterView> upMates = new List<OnlineFighterView>();
        readonly bool[] leftSeen = new bool[Ids];
        readonly bool[] revivingSeen = new bool[Ids];
        readonly double[] revivingFrom = new double[Ids];
        MatchView rosterOf;                 // the view whose first ROSTER was taken (later ones are news)

        bool reviveAsked, reviveTaken;      // StartRevive's REVIVE held; the room took it
        double reviveAskedAt;

        OnlineFighterView spectating, spectateKiller;
        float spectateWait;

        // the eliminated view: whom it watched last, its rig, its turn (Godot radians)
        bool deadView;
        IFighterView watchedLast;
        double camY;
        Vector3 rig;
        float camYaw, camPitch, camArm;

        // ------------------------------------------------------------------ ITeamArenaView: reads

        public int TeamSize
        {
            get
            {
                MatchView v = View;
                if (v != null && v.HasWelcome)
                    return v.Mode == MatchMode.Solo ? 1 : v.Mode == MatchMode.Duo ? 2 : 4;
                return ModeId == "squad" ? 4 : ModeId == "duo" ? 2 : 0;
            }
        }

        public int MyTeam => View != null && View.HasWelcome ? View.Team : 0;

        public IReadOnlyList<IFighterView> Members(int team) =>
            teamMembers.TryGetValue(team, out List<IFighterView> list) ? list : NoMembers;

        public IFighterView TeamLeader(int team)
        {
            if (!TeamMode || team != MyTeam)
                return null;
            // looked up with each ROSTER, and once a second while nobody is found (an id heard later)
            float now = Time.unscaledTime;
            if (leaderRoster != RosterVersion || (leader == null && now >= leaderNext))
            {
                leaderRoster = RosterVersion;
                leaderNext = now + 1f;
                leader = FindLeader();
            }
            return leader;
        }

        OnlineFighterView leader;
        int leaderRoster = -1;
        float leaderNext;

        /// The leader of the group this phone is in: its id, its name and whether it is this phone's player (all empty: in
        /// no group). The Cloud's; tests put their own.
        public Func<(string id, string name, bool me)> GroupLeader = CloudLeader;

        static (string id, string name, bool me) CloudLeader()
        {
            if (!Services.TryGet(out Cloud c) || c == null || !c.InGroup())
                return default;
            string id = GV.Str(c.Group.Get("leader", ""));
            if (id.Length == 0 || c.IsGroupLeader())
                return (id, "", id.Length > 0);
            if (c.Group.Get("members") is List<object> members)
            {
                foreach (object o in members)
                {
                    if (o is GDict m && GV.Str(m.Get("id", "")) == id)
                        return (id, GV.Str(m.Get("name", "")), false);
                }
            }
            return (id, "", false);
        }

        OnlineFighterView FindLeader()
        {
            (string id, string name, bool me) = GroupLeader != null ? GroupLeader() : default;
            if (me)
                return player;
            if (string.IsNullOrEmpty(id))
                return null;
            OnlineFighterView named = null;
            int sameName = 0;
            IReadOnlyList<IFighterView> mates = Members(MyTeam);
            for (int i = 0; i < mates.Count; i++)
            {
                if (!(mates[i] is OnlineFighterView o) || o.IsPlayer)
                    continue;
                if (PlayerIdOf != null && string.Equals(PlayerIdOf(o.Slot), id, StringComparison.Ordinal))
                    return o;
                if (!string.IsNullOrEmpty(name) && string.Equals(o.DisplayName, name, StringComparison.Ordinal))
                {
                    named = o;
                    sameName++;
                }
            }
            return sameName == 1 ? named : null;
        }

        public string StatusOf(IFighterView f)
        {
            var o = f as OnlineFighterView;
            if (o != null && o.Left)
                return "left";
            if (f == null || !f.Alive)
                return "out";
            return o != null && o.Knocked ? "knocked" : "up";
        }

        public IFighterView ReviveCandidate(IFighterView f)
        {
            var me = f as OnlineFighterView;
            if (me == null || !me.Alive || me.Knocked || !Fighting)
                return null;
            return NearestKnockedMate(me, REVIVE_RANGE, true);
        }

        public float ReviveProgress(IFighterView target)
        {
            var t = target as OnlineFighterView;
            MatchView v = View;
            if (t == null || !t.Alive || !t.Knocked || v == null)
                return -1f;
            if (v.HasMe && v.Me.ReviveS > 0.0 && v.Me.Partner != MatchProtocol.None
                && ((t.IsPlayer && v.Me.Knocked) || (!v.Me.Knocked && v.Me.Partner == t.Slot)))
                return Mathf.Clamp01(1f - (float)(v.Me.ReviveS / REVIVE_S));
            OnlineFighterView by = RevivedBy(t);
            if (by == null || by.IsPlayer)
                return -1f;
            return Mathf.Clamp01((float)((RoomTick() - revivingFrom[by.Slot]) / TickHz() / REVIVE_S));
        }

        public IFighterView Spectated() => SpectatingNow();

        // ------------------------------------------------------------------ ITeamArenaView: the HUD's buttons

        public bool StartRevive(IFighterView f, IFighterView target)
        {
            var me = f as OnlineFighterView;
            var t = target as OnlineFighterView;
            if (me == null || t == null || !me.IsPlayer || Controls == null || !Fighting)
                return false;
            if (!me.Alive || me.Knocked || !t.Alive || !t.Knocked || !Mates(me, t))
                return false;
            if (me.Reviving == t)
                return true;
            OnlineFighterView by = RevivedBy(t);
            if (me.Reviving != null || (by != null && by != me))
                return false;
            if (Vector3.Distance(me.Position, t.Position) > REVIVE_RANGE)
                return false;
            Controls.SetReviving(true);
            reviveAsked = true;
            reviveTaken = false;
            reviveAskedAt = RoomTick();
            Mark("revive started");
            return true;
        }

        public void CancelRevive(IFighterView f)
        {
            if (f == null || f != player)
                return;
            StopRevive();
        }

        public void SpectateNext()
        {
            if (player == null || player.Alive)
                return;
            UpMates();
            if (upMates.Count == 0)
                return;
            int i = spectating != null ? upMates.IndexOf(spectating) : -1;
            spectating = upMates[(i + 1) % upMates.Count];
        }

        // ------------------------------------------------------------------ spectating

        /// player.gd spectating_now(): whom the camera follows now (null: the player's own view).
        public IFighterView SpectatingNow()
        {
            if (player == null || player.Alive || spectating == null || !spectating.Alive || spectateWait > 0f)
                return null;
            return spectating;
        }

        // player.gd die (and team_arena.gd _apply_out's _spectate_killer): the camera goes to whoever did it, after a moment
        void PlayerOut(OnlineFighterView by)
        {
            spectating = by != null && by != player ? by : null;
            spectateKiller = spectating;
            spectateWait = SPECTATE_WAIT_S;
        }

        // reset_for_round: nobody watched, the own view
        void ResetSpectate()
        {
            spectating = null;
            spectateKiller = null;
            spectateWait = 0f;
            StopRevive();
        }

        // team_arena.gd _update_spectate: out, the nearest teammate still up; nobody up, the one who did it while alive
        void UpdateSpectate()
        {
            if (player == null || player.Alive || !TeamMode)
                return;
            OnlineFighterView cur = spectating;
            if (cur != null && cur.Alive && !cur.Knocked && IsAlly(cur))
                return;
            UpMates();
            OnlineFighterView best = null;
            float bestD = float.PositiveInfinity;
            for (int i = 0; i < upMates.Count; i++)
            {
                float d = Vector3.Distance(upMates[i].Position, player.Position);
                if (d < bestD)
                {
                    best = upMates[i];
                    bestD = d;
                }
            }
            if (best != null)
                spectating = best;
            else if (cur == null || !cur.Alive)
                spectating = spectateKiller != null && spectateKiller.Alive ? spectateKiller : null;
        }

        // team_arena.gd _up_mates: the player's teammates still up
        void UpMates()
        {
            upMates.Clear();
            for (int i = 0; i < fighters.Count; i++)
            {
                var f = (OnlineFighterView)fighters[i];
                if (f != player && f.Alive && !f.Knocked && IsAlly(f) && TeamMode)
                    upMates.Add(f);
            }
        }

        // player.gd _process's camera while not alive (see the file's head), over the scene's own placing
        void LateUpdate()
        {
            Camera cam = Controls != null ? Controls.ViewCamera : null;
            if (cam == null || player == null || player.Alive || Session == null || !HasRound)
            {
                deadView = false;
                return;
            }
            PlaceDeadView(cam, Time.deltaTime);
        }

        /// The eliminated player's view for `delta` seconds (LateUpdate's; the tests may call it).
        public void PlaceDeadView(Camera cam, float delta)
        {
            if (!deadView)
            {
                deadView = true;
                watchedLast = null;
                camY = player.EyeHeight + 0.02;
                rig = player.Position + Vector3.up * (float)camY;
                camYaw = (float)Session.Wish.Yaw;
                camPitch = (float)Session.Wish.Pitch;
                camArm = PlayerCamera.CAM_DIST;
            }
            var watch = SpectatingNow() as OnlineFighterView;
            double targetY = watch != null ? watch.EyeHeight + 0.02 : 0.6;
            bool cut = watch != null && watch != watchedLast;
            watchedLast = watch;
            camY = cut ? targetY : camY + (targetY - camY) * (1.0 - Math.Exp(-10.0 * delta));
            if (watch != null)
            {
                Vector3 to = watch.Position + Vector3.up * (float)camY;
                rig = cut ? to : Vector3.LerpUnclamped(rig, to, (float)(1.0 - Math.Exp(-8.0 * delta)));
            }
            else
                rig = player.Position + Vector3.up * (float)camY;
            float wantYaw = camYaw, wantPitch = (float)(-38.0 * Deg);
            float k = (float)(1.0 - Math.Exp(-2.5 * delta));
            if (watch != null)
            {
                wantYaw = watch.AimYawGodot;
                wantPitch = (float)(GMath.Clampf(watch.AimPitchGodot * 0.6, -25.0 * Deg, 15.0 * Deg) - 6.0 * Deg);
                k = cut ? 1f : (float)(1.0 - Math.Exp(-6.0 * delta));
            }
            camYaw = Mathf.LerpAngle(camYaw * Mathf.Rad2Deg, wantYaw * Mathf.Rad2Deg, k) * Mathf.Deg2Rad;
            camPitch = Mathf.LerpUnclamped(camPitch, wantPitch, k);
            float arm = watch != null ? PlayerCamera.CAM_DIST : DEAD_VIEW_DIST;
            camArm = cut ? arm : Mathf.LerpUnclamped(camArm, arm, (float)(1.0 - Math.Exp(-12.0 * delta)));
            Quaternion view = PlayerCamera.ViewRotation(camYaw, camPitch);
            cam.transform.SetPositionAndRotation(PlayerCamera.CameraPosition(rig, view, camArm), view);
        }

        // ------------------------------------------------------------------ each frame (Step), the ROSTER (RebuildFighters)

        // who revives whom, the REVIVE held, the spectating's turn
        void StepTeam(float delta)
        {
            MatchView v = View;
            if (v == null || !v.HasWelcome)
                return;
            double tick = RoomTick();
            for (int i = 0; i < fighters.Count; i++)
            {
                var f = (OnlineFighterView)fighters[i];
                IFighterView target = null;
                bool on = f.IsPlayer
                    ? v.HasMe && v.Me.ReviveS > 0.0 && !v.Me.Knocked && v.Me.Partner != MatchProtocol.None     // (YOUR STATE)
                    : f.RevivingNow;
                if (on && TeamMode)
                {
                    if (!revivingSeen[f.Slot])
                    {
                        revivingSeen[f.Slot] = true;
                        revivingFrom[f.Slot] = tick;
                    }
                    target = f.IsPlayer ? FighterAt(v.Me.Partner) : NearestKnockedMate(f, REVIVE_CANCEL_M, false);
                }
                else
                    revivingSeen[f.Slot] = false;
                f.PutReviving(target);
            }
            HoldRevive(v, tick);
            spectateWait = Mathf.Max(spectateWait - delta, 0f);
            UpdateSpectate();
        }

        // StartRevive's REVIVE: let go once the room's revive ended, or when the room never took it
        void HoldRevive(MatchView v, double tick)
        {
            if (!reviveAsked)
                return;
            if (Controls == null || !Controls.ReviveHeld)
            {
                reviveAsked = reviveTaken = false;      // (FIRE let it go)
                return;
            }
            if (v.HasMe && v.Me.ReviveS > 0.0 && !v.Me.Knocked)
            {
                reviveTaken = true;
                return;
            }
            if (reviveTaken || tick - reviveAskedAt >= REVIVE_ASK_S * TickHz() || !Fighting || player == null || !player.Alive
                || player.Knocked)
                StopRevive();
        }

        void StopRevive()
        {
            if (reviveAsked || (Controls != null && Controls.ReviveHeld))
                Controls?.SetReviving(false);
            reviveAsked = reviveTaken = false;
        }

        // the team lists again, and the ROSTER's news (RebuildFighters)
        void RosterTeams()
        {
            foreach (List<IFighterView> list in teamMembers.Values)
                list.Clear();
            MatchView v = View;
            if (v == null || !v.HasWelcome)
                return;
            for (int s = 0; s < Ids; s++)
            {
                if (s == MatchProtocol.None || (s != v.Slot && !v.TryGetPlayer(s, out _)))
                    continue;
                int team = v.TeamOf(s);
                if (team < 0)
                    continue;
                if (!teamMembers.TryGetValue(team, out List<IFighterView> list))
                    teamMembers[team] = list = new List<IFighterView>(4);
                list.Add(FighterAt(s));
            }
            if (v.RosterCount == 0)
                return;
            bool quiet = !ReferenceEquals(v, rosterOf);
            if (quiet)
            {
                rosterOf = v;
                Array.Clear(leftSeen, 0, Ids);
            }
            for (int i = 0; i < v.RosterCount; i++)
            {
                ref readonly MatchRosterPlayer p = ref v.Player(i);
                if ((p.Flags & RosterFlags.Left) == 0 || leftSeen[p.Slot])
                    continue;
                leftSeen[p.Slot] = true;
                MemberLeft(FighterAt(p.Slot), quiet);
            }
        }

        // team_arena_net.gd _on_member_left, with the room as the referee (referee_leave: out with the feed's LEFT)
        void MemberLeft(OnlineFighterView f, bool quiet)
        {
            if (f == null || f.IsPlayer)
                return;
            bool loud = !quiet && TeamMode && !(HasRound && (View.Phase == MatchPhase.End || View.Phase == MatchPhase.Void));
            if (f.Alive)
            {
                f.MarkOut();
                if (loud)
                {
                    TeamFeed(null, f, "left", false, "", MatchProtocol.None);
                    Mark(GStr.Format("out: slot %d", (long)f.Slot));
                }
            }
            if (loud)
                Hud?.ShowCenter(f.DisplayName + " LEFT", 2f, Color.white, 64);
        }

        // ------------------------------------------------------------------ helpers

        bool Fighting => HasRound && View.Phase == MatchPhase.Fight;

        double TickHz()
        {
            MatchClient c = Client;
            return c != null && c.Clock.TickHz > 0 ? c.Clock.TickHz : MatchProtocol.TickHz;
        }

        static bool Mates(OnlineFighterView a, OnlineFighterView b) => a.Team >= 0 && a.Team == b.Team;

        // the knocked teammate of `f` nearest it within `reach` (`free`: not one another teammate revives)
        OnlineFighterView NearestKnockedMate(OnlineFighterView f, float reach, bool free)
        {
            OnlineFighterView best = null;
            float bestD = reach;
            for (int i = 0; i < fighters.Count; i++)
            {
                var o = (OnlineFighterView)fighters[i];
                if (o == f || !o.Alive || !o.Knocked || !Mates(f, o))
                    continue;
                if (free)
                {
                    OnlineFighterView by = RevivedBy(o);
                    if (by != null && by != f)
                        continue;
                }
                float d = Vector3.Distance(f.Position, o.Position);
                if (d <= bestD)
                {
                    best = o;
                    bestD = d;
                }
            }
            return best;
        }

        // fighter.gd revived_by: the teammate reviving `t` now (null: nobody)
        OnlineFighterView RevivedBy(OnlineFighterView t)
        {
            for (int i = 0; i < fighters.Count; i++)
            {
                var o = (OnlineFighterView)fighters[i];
                if (o != t && o.Reviving == t)
                    return o;
            }
            return null;
        }
    }

    // [sp-voice, Unity only] The team list's speaking indicators (HudTeam): whose voice each fighter is (ITeamVoiceIds).
    public sealed partial class OnlineArenaView : ITeamVoiceIds
    {
        /// ITeamVoiceIds: the player id the match's talk room heard on `f`'s seat (PlayerIdOf: OnlineTalk.IdOf, the ids the
        /// HUD's SessionRoster carries and the voice's frames come from, not filtered as KnownIdOf: a voice id needs no
        /// friend request); "" for this phone's own fighter (the HUD's HudNetRules.ME), a seat not heard yet, a fighter that
        /// is not an online one, or no talk (PlayerIdOf unset). A stored string: nothing allocates.
        public string VoiceIdOf(IFighterView f)
        {
            var o = f as OnlineFighterView;
            if (o == null || PlayerIdOf == null || o.IsPlayer)
                return "";
            return PlayerIdOf(o.Slot) ?? "";
        }
    }
}
