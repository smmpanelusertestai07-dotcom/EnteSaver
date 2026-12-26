// Squad lane (unity/squad STEP 3): scripts/team_arena.gd on main (46a80e5; the file's last commit f706aaf) as the team
// arena's rounds, referee and results: _decide_round, _next_round, _sync_score, _end_team_round, _conclude, _reset_round,
// _on_team_died, _on_knocked, _on_knock_finished, referee_down, referee_revive, referee_leave, _feed, _match_result,
// _final_result, scoreboard_rows, the team's on_gunshot, on_footstep and is_enemy, and the offline seams _report_down,
// _report_revive, _apply_decision, _apply_knock, _apply_out and _apply_revive (is_referee, _referee_waits, runs_here and
// _fighter_for are Arena.Team.cs's; _net_tick and _announce stay offline nothing: Arena.Team.cs's partial methods with no
// body, team_arena_net.gd's phone-to-phone protocol being the online lanes'). The methods of Arena.Round.cs that
// team_arena.gd overrides (arena.gd's _freeze_all, _final_result, _match_result and scoreboard_rows) start with a
// one-line guard into here. The knocks, revives and deaths each fighter is credited with are counted here
// (FighterBase.Knocks / Revives / Deaths); its kills too (fighter.gd counts none in a team match: the referee does).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    public sealed partial class Arena
    {
        readonly int[] teamScore = new int[2];                  // team_score: rounds won by team 0 / 1
        readonly Dictionary<long, double> timeoutHp = new Dictionary<long, double>();      // _decide_round's hp
        int applying;                   // _applying: inside _apply_decision (the downs it causes are not reported)
        bool teamSuper;                 // TeamMatchResult reads the 1 vs 1's keys (super(...)): MatchResult's guard lets it
        string teamEnemyId = "";        // _enemy_id: the other team's human in a team QUICK MATCH (online only)

        /// <summary>team_score: rounds won by team 0 / 1 (ScorePlayer / ScoreBot mirror it: the player's team, the other).</summary>
        public IReadOnlyList<int> TeamScore => teamScore;

        /// <summary>rounds_to_win as a test run sets it (team_offline_check: arena.rounds_to_win = 2).</summary>
        public void SetRoundsToWin(int rounds) => RoundsToWin = rounds;

        /// <summary>The fight's clock run out (tests: the fight's next tick is its time-out).</summary>
        public void RunClockOutForTests() => TimeLeft = 0.0;

        // ---------------------------------------------------------------- the rounds

        // _decide_round(timed_out): the referee's word on the round, once a team is down and settled (DEATH_SETTLE_S) or at
        // the time-out: there the team with more HP among its fighters still UP wins (TeamReferee.TimeoutWinner; level: a
        // draw); a team down by then wins it the usual way. The winner's round on the score, the "time up" mark, then the
        // round's end for everyone ("rend": [round, winner team or -1, score 0, score 1, timed out]).
        partial void DecideRound(bool timedOut)
        {
            if (Phase != ArenaPhase.Fight)
                return;
            teamSettleT = -1.0;
            long w = Referee.Winner();
            if (w == -1)
            {
                if (!timedOut)
                    return;
                timeoutHp.Clear();
                for (int i = 0; i < teamFighters.Count; i++)
                {
                    FighterBase f = teamFighters[i];
                    timeoutHp[f.Slot] = f.IsAlive && !f.Knocked ? f.HpValue : 0.0;
                }
                w = Referee.TimeoutWinner(timeoutHp);
            }
            else
            {
                timedOut = false;
            }
            long winTeam = w == 0 || w == 1 ? w : -1;
            long score0 = teamScore[0], score1 = teamScore[1];
            if (winTeam == 0)
                score0++;
            else if (winTeam == 1)
                score1++;
            if (timedOut)
                Mark("time up");
            var data = new List<object> { (long)RoundIndex, winTeam, score0, score1, timedOut };
            Announce("rend", data);
            ApplyDecision("rend", data);
        }

        // _next_round: the break is over: the next round with the score as it stands ("round": [round, score 0, score 1];
        // the referee's to announce).
        partial void TeamNextRound()
        {
            var data = new List<object> { (long)(RoundIndex + 1), (long)teamScore[0], (long)teamScore[1] };
            if (IsReferee())
                Announce("round", data);
            ApplyDecision("round", data);
        }

        // _sync_score: `score` mirrors team_score (player: the player's team's rounds, bot: the other team's)
        void SyncScore()
        {
            ScorePlayer = teamScore[MyTeam];
            ScoreBot = teamScore[1 - MyTeam];
        }

        // _end_team_round(win_team, timed_out): a round is decided (win_team -1: a draw): the settle off, an open pause menu
        // closed, every revive over; the match is over once ArenaRules.MatchOverAfter says so (online also a forfeit: the
        // online lanes'), else a break follows; everyone frozen. The HUD shows the break's bands (VICTORY / DEFEAT / DRAW,
        // the score, the next round's band), or the match's end: TIME UP with which team had more HP, or VICTORY! / DEFEAT
        // / DRAW (_show_match_end). Then the sting at normal speed (no slow motion on the round's last elimination).
        void EndTeamRound(int winTeam, bool timedOut)
        {
            teamSettleT = -1.0;
            ClosePause();
            for (int i = 0; i < teamFighters.Count; i++)
            {
                if (!ReferenceEquals(teamFighters[i].Reviving, null))
                    EndRevive(teamFighters[i]);
            }
            ShopRoundOver(winTeam);
            int mine = teamScore[MyTeam];
            int theirs = teamScore[1 - MyTeam];
            bool decided = ArenaRules.MatchOverAfter(RoundIndex, mine, theirs, RoundsToWin);
            FreezeAll();
            if (decided)
            {
                TeamConclude();
            }
            else
            {
                Phase = ArenaPhase.Break;
                breakT = 0.0;
                Mark("round over");
            }
            if (!decided)
            {
                Hud?.ShowBreak(winTeam < 0 ? "DRAW" : (winTeam == MyTeam ? "ROUND WON" : "ROUND LOST"), mine, theirs,
                    winTeam < 0 ? 0 : (winTeam == MyTeam ? 1 : -1), RoundIndex + 1, MapName, RoundSub(RoundIndex + 1));
            }
            else if (timedOut)
            {
                Hud?.ShowResult("TIME UP", (winTeam < 0 ? "DRAW" : (winTeam == MyTeam ? "YOUR TEAM HAS MORE HP"
                    : "THE OTHER TEAM HAS MORE HP")) + GStr.Format("    %d  -  %d", (long)mine, (long)theirs), 0f);
            }
            else
            {
                ShowMatchEnd();
            }
            if (decided)
                sounds.RoundOver(draw ? 0 : IsPlayer(winner) ? 1 : -1, true, false, !timedOut);
            else
                sounds.RoundOver(winTeam < 0 ? 0 : winTeam == MyTeam ? 1 : -1, false, RoundSub(RoundIndex + 1) != "");
            CountBotRound(winTeam == MyTeam);
            keptPick.Write();                   // (everyone stands still now)
        }

        // _conclude (the team's): the match is over (phase END): the team with more rounds wins (Arena.Winner: the player,
        // or the 1 vs 1's bot, the first enemy, for the other team), level is a DRAW (online a forfeit decides: the online
        // lanes'). A winning player still UP plays the victory and holds the victory camera.
        void TeamConclude()
        {
            Phase = ArenaPhase.End;
            endT = 0.0;
            int mine = ScorePlayer, theirs = ScoreBot;
            draw = mine == theirs;
            winner = draw ? null : (mine > theirs ? (IFighterView)Player : Bot);
            Mark("match over: " + (draw ? "draw" : (IsPlayer(winner) ? "won" : "lost")));
            if (IsPlayer(winner) && Player.IsAlive && !Player.Knocked)
                combat.PlayVictory(Player);         // player.model.play_victory(); player.victory_cam = true
        }

        // _reset_round: a new round: normal speed, the HUD's controls back, the walls and frags left in the hall gone
        // (queue_free: the arena's own children), nobody outside the zone, everyone back in their alcove with full HP, items
        // and ammo (reset_for_round; a slot that left stays out), the "round N" mark, then the prep.
        void ResetRound()
        {
            Time.timeScale = 1f;
            if (Hud != null)
                Hud.MatchOver = false;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform c = transform.GetChild(i);
                if (c.TryGetComponent(out ShieldWall wall))
                    wall.QueueFree();
                else if (c.TryGetComponent(out Grenade frag))
                    FreeNow(frag.gameObject);
            }
            for (int i = 0; i < teamFighters.Count; i++)
            {
                FighterBase f = teamFighters[i];
                outside[i] = 0.0;                       // _outside[f] (Fighters' order)
                if (Referee.Left.Contains(f.Slot))
                    continue;
                PlaceFighter(f, SpawnFor(f), YawFor(f.Team));
                if (!Online && f is Bot b)
                    b.SetLevel(TeamBotLevel(b), b.Team != MyTeam && FirstBot());
            }
            Mark(GStr.Format("round %d", (long)RoundIndex));
            StartPrep();
        }

        // queue_free for a node with no QueueFree of its own (a frag): gone at the frame's end; the Editor outside play
        // mode has no frame's end (Object.Destroy refuses there): gone at once
        static void FreeNow(GameObject go)
        {
            if (Application.isPlaying)
                Destroy(go);
            else
                DestroyImmediate(go);
        }

        // _freeze_all (the team's: arena.gd's over every fighter, FreezeAll's guard): the HUD's controls let go, nobody
        // moves or fires, no shot and no damage after the decision (round_over)
        bool TeamFreezeAll()
        {
            if (!IsTeamArena)
                return false;
            if (Hud != null)
            {
                Hud.MatchOver = true;
                Hud.ReleaseAll();
            }
            for (int i = 0; i < teamFighters.Count; i++)
            {
                SetFrozen(teamFighters[i], true);
                combat.SetRoundOver((IFighterView)teamFighters[i], true);     // f.round_over = true (the combat seam's, as FreezeAll's)
            }
            return true;
        }

        // ---------------------------------------------------------------- downs and deaths (the fighters' signals)

        // _on_team_died(victim): its "deaths" counted (the player's _deaths too); whoever was reviving it stops
        partial void OnTeamDied(FighterBase victim, FighterBase killer, bool headshot)
        {
            victim.Deaths++;
            if (victim == Player)
                deaths++;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                if (teamFighters[i].Reviving == victim)
                    CancelRevive(teamFighters[i]);
            }
        }

        // _on_knocked (knocked_down: HP gone): a fighter that runs here went down by itself in the fight: the referee hears
        // it (why: death_cause). Not the downs a decision being applied causes.
        partial void OnKnocked(FighterBase victim, FighterBase killer, bool headshot)
        {
            if (applying > 0 || !RunsHere(victim) || Phase != ArenaPhase.Fight)
                return;
            ReportDown(victim, killer, headshot, DeathCause((IFighterView)victim, killer as IFighterView), false);
        }

        // _on_knock_finished (knock HP gone: finished off, the zone, bled out): the same, a bleed-out as "bleed"
        partial void OnKnockFinished(FighterBase victim, FighterBase killer, bool headshot)
        {
            if (applying > 0 || !RunsHere(victim) || Phase != ArenaPhase.Fight)
                return;
            string cause = victim.LastHitCause == "bleed" ? "bleed" : DeathCause((IFighterView)victim, killer as IFighterView);
            ReportDown(victim, killer, headshot, cause, true);
        }

        // ---------------------------------------------------------------- the referee (offline: this phone)

        /// <summary>
        /// referee_down(s, by, headshot, cause, finished): the referee's decisions on slot `s` going down (`by` the slot
        /// that did it, -1 nobody; finished: its knock HP gone), each announced and applied: KNOCKED while a teammate is
        /// UP, else out with every knocked teammate (the team wiped; the knocker credited when nobody finished it).
        /// </summary>
        public void RefereeDown(int s, int by, bool headshot, string cause, bool finished)
        {
            List<TeamReferee.Decision> decisions = Referee.Down(s, by, headshot, cause, finished);
            for (int i = 0; i < decisions.Count; i++)
                Decide(decisions[i]);
        }

        /// <summary>referee_revive(by, s): the referee's word on a finished revive of slot `s` by slot `by` ("rv" when it holds).</summary>
        public void RefereeRevive(int by, int s)
        {
            if (!Referee.Revive(by, s))
                return;
            var data = new List<object> { (long)s, (long)by };
            Announce("rv", data);
            ApplyDecision("rv", data);
        }

        /// <summary>referee_leave(s): slot `s` left the match (online: the other phone's player): out now and every round after.</summary>
        public void RefereeLeave(int s)
        {
            List<TeamReferee.Decision> decisions = Referee.Leave(s);
            for (int i = 0; i < decisions.Count; i++)
                Decide(decisions[i]);
        }

        // a referee's decision as _announce sends it and _apply_decision takes it: [slot, by slot, headshot, cause]
        void Decide(TeamReferee.Decision d)
        {
            var data = new List<object> { d.Slot, d.Killer, d.Headshot, d.Cause };
            Announce(d.Kind, data);
            ApplyDecision(d.Kind, data);
        }

        // _report_down(f, killer, headshot, cause, finished): a fighter that runs here went down by itself; offline (and the
        // host) the referee decides now (an online guest tells the host: the online lanes')
        void ReportDown(FighterBase f, FighterBase killer, bool headshot, string cause, bool finished)
        {
            if (IsReferee())
                RefereeDown(f.Slot, killer != null ? killer.Slot : -1, headshot, cause, finished);
        }

        // _report_revive(reviver, target): a revive by a fighter that runs here ran its REVIVE_S (UpdateRevives)
        partial void ReportRevive(FighterBase reviver, FighterBase target)
        {
            if (IsReferee())
                RefereeRevive(reviver.Slot, target.Slot);
        }

        /// <summary>
        /// _apply_decision(kind, data): applies a decision (the referee's own; online the host's: the online lanes'):
        /// "ko" [slot, by slot (-1: nobody), headshot, cause] knocked down, "el" [the same] out of the round, "rv" [slot,
        /// by slot] revived, "rend" [round, winner team (0 / 1, -1 a draw), score 0, score 1, timed out] the round's end
        /// (this round's fight only), "round" [round, score 0, score 1] the next round (a later one only), "pick" [slot,
        /// gun id, round] a fighter's gun this round. The downs it causes are not reported again.
        /// </summary>
        public void ApplyDecision(string kind, IReadOnlyList<object> data)
        {
            applying++;
            try
            {
                switch (kind)
                {
                    case "ko":
                        ApplyKnock(data);
                        break;
                    case "el":
                        ApplyOut(data);
                        break;
                    case "rv":
                        ApplyRevive(data);
                        break;
                    case "rend":
                        if (data.Count >= 5 && GV.Int(data[0]) == RoundIndex && Phase == ArenaPhase.Fight)
                        {
                            teamScore[0] = (int)GV.Int(data[2]);
                            teamScore[1] = (int)GV.Int(data[3]);
                            SyncScore();
                            EndTeamRound((int)GV.Int(data[1]), GV.Truthy(data[4]));
                        }
                        break;
                    case "round":
                        if (data.Count >= 3 && GV.Int(data[0]) > RoundIndex)
                        {
                            RoundIndex = (int)GV.Int(data[0]);
                            teamScore[0] = (int)GV.Int(data[1]);
                            teamScore[1] = (int)GV.Int(data[2]);
                            SyncScore();
                            ResetRound();
                        }
                        break;
                    case "pick":
                        if (data.Count >= 3 && GV.Int(data[2]) == RoundIndex)
                            SetPick(SlotFighter((int)GV.Int(data[0])), GV.Str(data[1]));
                        break;
                }
            }
            finally
            {
                applying--;
            }
        }

        // _apply_knock: a living fighter knocked (down already when it went down by itself), knocked_by its knocker, why it
        // went down; a knock of the other team's credited (stats "knocks"), the player's own with the KNOCKED banner; the
        // feed's KNOCKED line; the "knocked: slot N" mark
        void ApplyKnock(IReadOnlyList<object> data)
        {
            if (data.Count < 4)
                return;
            FighterBase f = SlotFighter((int)GV.Int(data[0]));
            FighterBase by = SlotFighter((int)GV.Int(data[1]));
            if (f == null || !f.IsAlive)
                return;
            bool hs = GV.Truthy(data[2]);
            string cause = GV.Str(data[3]);
            if (!f.Knocked)
                f.Knock(by, hs);
            f.KnockedBy = by;
            if (f is IFighterView fv)
                downCause[fv] = cause;
            if (f == Player)
            {
                fallDown = FallRow(by == f ? null : by, cause);
                CountFalls();
            }
            if (f.Team == MyTeam)
                sounds.Down(f == Player);
            if (by != null && by.Team != f.Team)
            {
                by.Knocks++;
                if (by == Player)
                {
                    Hud?.KnockBanner(NameOf(f));
                    sounds.Knock();
                }
            }
            Feed(by, f, cause, hs, "KNOCKED");
            Mark(GStr.Format("knocked: slot %d", (long)f.Slot));
        }

        // _apply_out: a living fighter out of the round (its own frag: nobody's), why (last_hit_cause too); the player's
        // killer is the one the camera follows when no teammate is UP; a kill of the other team credited (stats "kills"),
        // the player's own with the kill banner; the feed's line; the "out: slot N" mark
        void ApplyOut(IReadOnlyList<object> data)
        {
            if (data.Count < 4)
                return;
            FighterBase f = SlotFighter((int)GV.Int(data[0]));
            FighterBase by = SlotFighter((int)GV.Int(data[1]));
            if (f == null || !f.IsAlive)
                return;
            if (by == f)
                by = null;
            bool hs = GV.Truthy(data[2]);
            string cause = GV.Str(data[3]);
            if (f is IFighterView fv)
                downCause[fv] = cause;
            f.LastHitCause = cause;
            if (f == Player)
            {
                SpectateKiller = by;
                GDict fall = FallRow(by, cause);
                if (fallDown != null)
                    fall["knock"] = fallDown;
                EliminatedBy = fall;
            }
            f.Die(by, hs);
            if (by != null && by.Team != f.Team)
            {
                by.Stats.Kills++;
                shop?.Kill(by.Slot);
                if (by == Player)
                {
                    Hud?.KillBanner(NameOf(f), hs);
                    sounds.Kill(RoundIndex);
                }
            }
            Feed(by, f, cause, hs, "");
            Mark(GStr.Format("out: slot %d", (long)f.Slot));
        }

        // _apply_revive: a knocked fighter stands up with REVIVE_HP (its reviver's revive over), the reviver credited
        // (stats "revives"); the feed's REVIVED line; the "revived: slot N" mark
        void ApplyRevive(IReadOnlyList<object> data)
        {
            if (data.Count < 2)
                return;
            FighterBase f = SlotFighter((int)GV.Int(data[0]));
            FighterBase by = SlotFighter((int)GV.Int(data[1]));
            if (f == null || !f.IsAlive || !f.Knocked)
                return;
            if (by != null && by.Reviving == f)
                EndRevive(by);
            f.StandUp(TeamRules.REVIVE_HP, by);
            if (f == Player)
            {
                fallDown = null;
                CountFalls();
            }
            if (by != null)
                by.Revives++;
            if (f == Player || (by != null && by == Player))
                sounds.Revived();
            Feed(by, f, "", false, "REVIVED");
            Mark(GStr.Format("revived: slot %d", (long)f.Slot));
        }

        /// <summary>
        /// _feed(by, victim, cause, headshot, verb): the kill feed's team line (IHud.AddTeamFeed): LEFT for a fighter that
        /// left; "&lt;name&gt; BLED OUT" for a bleed-out with nobody to credit; the cause in capitals in the killer's place
        /// when nobody did it (THE ZONE: no gun); the victim's own frag; else the one who did it with its weapon in hand
        /// (FRAG for a frag), the headshot, and whether it was the player.
        /// </summary>
        public void Feed(FighterBase by, FighterBase victim, string cause, bool headshot, string verb)
        {
            if (Hud == null || victim == null)
                return;
            string name = NameOf(victim);
            bool ally = Ally(victim);
            if (cause == "left")
            {
                Hud.AddTeamFeed(name, ally, "", false, "", "", false, false, "LEFT");
            }
            else if (by == null && cause == "bleed")        // (no knocker to credit: "<name> BLED OUT")
            {
                Hud.AddTeamFeed(name, ally, "", false, "", "", false, false, "BLED OUT");
            }
            else if (by == null)
            {
                Hud.AddTeamFeed(GStr.ToUpper(cause), false, name, ally, "", "", false, false, verb);
            }
            else if (cause == "self" || by == victim)
            {
                Hud.AddTeamFeed(name, ally, name, ally, "FRAG", "item_grenade", false, false, verb);
            }
            else
            {
                bool frag = cause == "frag";
                WeaponState w = by.Weapon();
                Hud.AddTeamFeed(NameOf(by), Ally(by), name, ally, frag ? "FRAG" : w.Def.Name, frag ? "item_grenade" : w.Def.Icon,
                    headshot, by == Player, verb);
            }
            bool alone = cause == "left" || (by == null && cause == "bleed");      // (his own name stands first then)
            Hud.FeedFighters((alone ? victim : by) as IFighterView, alone ? null : victim as IFighterView);
        }

        static string NameOf(FighterBase f) => f is IFighterView v ? v.DisplayName : "";

        // The player's card of a team's round (EliminatedBy; "knock" is its first row): who took him down and who finished him,
        // with what, and the damage each did since the row before. Unity's own: the Godot game showed it in the 1 vs 1 alone.
        GDict fallDown;
        readonly Dictionary<IFighterView, double> fallCounted = new Dictionary<IFighterView, double>();

        GDict FallRow(FighterBase by, string cause)
        {
            var from = by as IFighterView;
            double damage = 0.0;
            if (from != null)
                damage = combat.RoundTaken(Player, from) - (fallCounted.TryGetValue(from, out double before) ? before : 0.0);
            bool gun = cause == "gun" && from != null;
            return new GDict
            {
                { "cause", cause }, { "name", NameOf(by) },
                { "gun", cause == "frag" ? "FRAG" : gun ? combat.WeaponName(from) : "" }, { "gun_id", gun ? combat.WeaponId(from) : "" },
                { "damage", GMath.Roundi(damage) },
            };
        }

        void CountFalls()
        {
            for (int i = 0; i < Fighters.Count; i++)
                fallCounted[Fighters[i]] = combat.RoundTaken(Player, Fighters[i]);
        }

        // a round begins: no card, nothing counted
        void ForgetFalls()
        {
            EliminatedBy = new GDict();
            fallDown = null;
            fallCounted.Clear();
        }

        // ---------------------------------------------------------------- results

        // _match_result (the team's, MatchResult's guard): the 1 vs 1's keys (super) plus the team's: "team", "team_size",
        // "rows" (scoreboard_rows), the player's "knocks" and "revives", the roster's "bots", "mode_id", and the other
        // team as the enemy (ORANGE TEAM; in an online team QUICK MATCH its human and their id: the online lanes')
        GDict TeamMatchResult(bool won, long xp, long hpLeft)
        {
            GDict r;
            teamSuper = true;
            try
            {
                r = MatchResult(won, xp, hpLeft);
            }
            finally
            {
                teamSuper = false;
            }
            long bots = 0;
            foreach (object o in roster)
            {
                if (o is GDict e && GV.Truthy(e.Get("bot", false)))
                    bots++;
            }
            List<GDict> rows = TeamScoreboardRows();
            var rowList = new List<object>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
                rowList.Add(rows[i]);
            r["team"] = true;
            r["team_size"] = (long)TeamSize;
            r["rows"] = rowList;
            r["knocks"] = (long)Player.Knocks;
            r["revives"] = (long)Player.Revives;
            r["bots"] = bots;
            r["mode_id"] = Mode;
            bool vs = Online && !GV.Truthy(TeamMatch.Get("coop", false)) && teamEnemyId != "";
            r["enemy"] = TeamRules.ENEMY_TEAM_NAME;
            r["enemy_id"] = vs ? teamEnemyId : "";
            if (vs)
            {
                for (int i = 0; i < teamFighters.Count; i++)
                {
                    FighterBase f = teamFighters[i];
                    if (f.Team != MyTeam && !GV.Truthy(RosterEntry(f.Slot).Get("bot", true)))
                        r["enemy"] = NameOf(f);
                }
            }
            return r;
        }

        // _final_result (the team's, FinalResult's guard): XP = 40 + 120 for a win + 30 a kill (at most 4 a round played) +
        // 15 a knock + 20 a revive + damage / 4 (at most 250) + 8 a headshot (at most 25); none for a voided or uncounted
        // match. From here on the result counts as shown.
        GDict TeamFinalResult()
        {
            long hpLeft = ShownHp(Player);
            resultShown = true;
            bool won = IsPlayer(winner) && !draw && !invalid;
            MatchStats st = combat.Stats(Player);
            long xp = 0;
            if (!invalid && Counted)
            {
                xp = 40 + (won ? 120 : 0) + Math.Min((long)st.Kills, 4L * RoundIndex) * 30 + Player.Knocks * 15L
                    + Player.Revives * 20L + Math.Min((long)(st.Damage / 4.0), 250L) + Math.Min((long)st.Headshots, 25L) * 8;
            }
            return TeamMatchResult(won, xp, hpLeft);
        }

        // scoreboard_rows (the team's, ScoreboardRows' guard): my team first (me first), then the other, in slot order; the
        // 1 vs 1's keys (but hp_max) plus "team", "ally", "slot", "status", "knocks", "revives" and "bot" (slot_stats:
        // what the other phone sent for a fighter it ran, once the match is over)
        List<GDict> TeamScoreboardRows()
        {
            var order = new List<FighterBase>(teamFighters.Count) { Player };
            IReadOnlyList<FighterBase> mine = Members(MyTeam);
            for (int i = 0; i < mine.Count; i++)
            {
                if (mine[i] != Player)
                    order.Add(mine[i]);
            }
            IReadOnlyList<FighterBase> theirs = Members(1 - MyTeam);
            for (int i = 0; i < theirs.Count; i++)
                order.Add(theirs[i]);
            var rows = new List<GDict>(order.Count);
            for (int i = 0; i < order.Count; i++)
            {
                FighterBase f = order[i];
                GDict st = SlotStats(f.Slot);
                long shots = GV.Int(st.Get("shots", 0L));
                double acc = shots == 0 ? 0.0 : GV.Float(st.Get("hits", 0L)) / shots * 100.0;
                rows.Add(new GDict(19)
                {
                    { "name", NameOf(f) },
                    { "me", f == Player },
                    { "alive", f.IsAlive },
                    { "hp", ShownHp((IFighterView)f) },
                    { "kills", GV.Int(st.Get("kills", 0L)) },
                    { "damage", GMath.Roundi(GV.Float(st.Get("damage", 0.0))) },
                    { "headshots", GV.Int(st.Get("headshots", 0L)) },
                    { "accuracy", GMath.Roundi(acc) },
                    { "rounds", (long)teamScore[f.Team] },
                    { "weapon", f.Gun().Def.Name },
                    { "team", (long)f.Team },
                    { "ally", f.Team == MyTeam },
                    { "slot", (long)f.Slot },
                    { "status", StatusOf(f) },
                    { "knocks", GV.Int(st.Get("knocks", 0L)) },
                    { "revives", GV.Int(st.Get("revives", 0L)) },
                    { "bot", GV.Truthy(RosterEntry(f.Slot).Get("bot", false)) },
                    { "deaths", GV.Int(st.Get("deaths", 0L)) },
                    { "bundle", f.Model != null ? f.Model.Bundle : "" },        // (what he wears: he stands on the results' page)
                });
            }
            return rows;
        }

        // ---------------------------------------------------------------- the senses (brain's Arena.Senses.cs takes these)

        // Arena.Senses.cs's OnGunshot, OnFootstep and IsEnemy start with these (a team match's); its SpawnFighters'
        // subscriptions are the 1 vs 1's only (TeamSpawnFighters replaces SpawnFighters): the team's fighters' Gunshot and
        // Footstep are wired in TeamSpawnFighters' roster loop.

        // fighter.gd perform_shot's arena.on_gunshot(self): every team fighter's shot (TeamSpawnFighters' wiring)
        void TeamGunshot(FighterBase shooter) => TeamOnGunshot(shooter);

        // fighter.gd _footsteps' arena.on_footstep(self): every team fighter's step (TeamSpawnFighters' wiring)
        void TeamFootstep(FighterBase f) => TeamOnFootstep(f);

        /// <summary>
        /// team_arena.gd on_gunshot(shooter): every bot of the other team that runs here hears it (loudness 1; the Godot game's
        /// heard their own mates too, and took them for the enemy); the HUD shows and marks a shot of the other team only (reveal
        /// 2.5 s; the minimap's mark where it fired). False (nothing done) outside a team arena: the 1 vs 1's own.
        /// </summary>
        public bool TeamOnGunshot(FighterBase shooter)
        {
            if (!IsTeamArena)
                return false;
            if (shooter == null)
                return true;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                if (teamFighters[i] is Bot b && b != shooter && !b.AllyOf(shooter) && RunsHere(b))
                    b.Hear(shooter.GodotPosition, 1.0);
            }
            if (!Ally(shooter) && Hud != null && shooter is IFighterView v)
            {
                Hud.Reveal(v, 2.5f);
                Hud.ShotHeard(v);
            }
            return true;
        }

        /// <summary>
        /// team_arena.gd on_footstep(f): every bot of the other team that runs here hears it (loudness 0.35); the HUD shows and
        /// marks a step of the other team only (reveal 1 s). False outside a team arena.
        /// </summary>
        public bool TeamOnFootstep(FighterBase f)
        {
            if (!IsTeamArena)
                return false;
            if (f == null)
                return true;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                if (teamFighters[i] is Bot b && b != f && !b.AllyOf(f) && RunsHere(b))
                    b.Hear(f.GodotPosition, 0.35);
            }
            if (!Ally(f) && Hud != null && f is IFighterView v)
            {
                Hud.Reveal(v, 1f);
                Hud.Footstep(v);
            }
            return true;
        }

        /// <summary>team_arena.gd is_enemy(f): the other team's fighters get the enemy outline (never a teammate).</summary>
        public bool TeamIsEnemy(FighterBase f) => Player != null && f != null && f.Team != Player.Team;
    }
}
