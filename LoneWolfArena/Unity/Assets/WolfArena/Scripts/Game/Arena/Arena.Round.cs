using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Game
{
    /// <summary>
    /// The round's flow of arena.gd (offline; the online lanes' parts stay theirs): the fight's time-out and eliminations
    /// (_timeout, _on_fighter_died, _note_eliminated_by), the round's end (_end_round: the score, the break or the
    /// match's end, the HUD's bands), the break and the next round (_next_round), the match's end (_conclude,
    /// _show_match_end), the results (results_delay, _show_results, _record_decided, _final_result, _match_result,
    /// record_left, scoreboard_rows) and the pause (open_pause, close_pause, the app's pause and Android back).
    /// </summary>
    public sealed partial class Arena
    {
        /// <summary>arena.gd BREAK_TIME: RoundRules.BREAK_S.</summary>
        public const double BREAK_TIME = RoundRules.BREAK_S;

        /// <summary>The wait for the other phone's final numbers after RESULTS_DELAY_S (online).</summary>
        public const double FINAL_WAIT_S = 3.0;

        /// <summary>The most a match's end waits for the other phone's word before it shows the results (online).</summary>
        public const double RESULTS_DELAY_S = 5.5;

        /// <summary>Seconds from the match's end to its results when it is void (the integrity check).</summary>
        public const double RESULTS_DELAY_VOID_S = 3.2;

        double endT;                    // _end_t
        double breakT;                  // _break_t
        readonly RoundSounds sounds = new RoundSounds();
        bool resultsOpen;               // _results_open: the results are up
        bool resultShown;               // _result_shown: the result is in (counts as shown)
        bool invalid;                   // _invalid: the integrity check voided the match
        bool draw;                      // _draw
        IFighterView winner;            // _winner
        int deaths;                     // _deaths: times the player went down
        int downsPlayer, downsBot;      // _downs
        float savedScale = 1f;          // Time.timeScale before the pause
        readonly Dictionary<IFighterView, string> downCause = new Dictionary<IFighterView, string>();
        readonly Dictionary<string, object> noValues = new Dictionary<string, object>();
        IMatchCombat combat = new DefaultCombat();

        /// <summary>The fighters' HP, stats and gun as the round's end reads them (the combat lane sets its own).</summary>
        public IMatchCombat Combat
        {
            get => combat;
            set => combat = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>The results and the pause menu the UI draws over the match (null: none).</summary>
        public IMatchScreens Screens { get; set; }

        /// <summary>The online match's rematch calls (null offline: the match's session counts as gone). Set by the online arena.</summary>
        public IMatchRematch Rematch { get; set; }

        /// <summary>result: the decided match as the results screen and Game.record_match read it ({} until it is decided).</summary>
        public GDict Result { get; private set; } = new GDict();

        /// <summary>The match is over (phase END): whether it was a draw.</summary>
        public bool Draw => draw;

        /// <summary>_winner: who won the match (null for a draw or before its end).</summary>
        public IFighterView Winner => winner;

        /// <summary>_deaths: how many times the player went down.</summary>
        public int Deaths => deaths;

        /// <summary>_results_open: the results screen is up.</summary>
        public bool ResultsOpen => resultsOpen;

        /// <summary>_result_shown: the match's result is in the profile (or counted as shown).</summary>
        public bool ResultShown => resultShown;

        /// <summary>The integrity check voided this match: nothing is recorded and the results come sooner.</summary>
        public bool Invalid
        {
            get => invalid;
            set => invalid = value;
        }

        /// <summary>get_tree().paused: the pause menu is open and the match stands still.</summary>
        public bool Paused { get; private set; }

        /// <summary>The seconds since the match's end (phase END).</summary>
        public double EndTime => endT;

        /// <summary>The seconds since the round was decided (phase BREAK).</summary>
        public double BreakTime => breakT;

        static bool Valid(IFighterView f) => f != null && !(f is UnityEngine.Object o && o == null);

        bool IsPlayer(IFighterView f) => ReferenceEquals(f, Player);

        // ---------------------------------------------------------------- the phases END and BREAK

        // Phase.END: the results open results_delay() s after the match's end (the time scale goes back to 1 after a second).
        void TickEnd(double delta)
        {
            endT += delta / Math.Max(Time.timeScale, 0.01);
            if (endT > 1.0 && Time.timeScale < 1f)
                Time.timeScale = 1f;
            if (NetHoldsResults())
                return;                         // online: called off (the lobby), or the other phone's "fin" to wait for
            if (endT > ResultsDelay() && !resultsOpen)
                ShowResults();
        }

        // Phase.BREAK: after BREAK_TIME the next round begins.
        void TickBreak(double delta)
        {
            breakT += delta / Math.Max(Time.timeScale, 0.01);
            if (breakT > 1.0 && Time.timeScale < 1f)
                Time.timeScale = 1f;
            if (NetHoldsBreak())
                return;                         // online the host starts the next round; the guest alone after 8 s more
            if (breakT >= BREAK_TIME)
                NextRound();
        }

        /// <summary>results_delay(): seconds from the match's end (phase END) to its results.</summary>
        public double ResultsDelay() =>
            invalid ? RESULTS_DELAY_VOID_S : RoundRules.ResultsAt(Hud != null && Hud.ResultWon());

        // ---------------------------------------------------------------- the round's end

        /// <summary>
        /// _timeout(my_hp, their_hp): the fight's clock ran out; the higher HP wins the round (HP within half a point: a
        /// draw). Without the HPs given, the fighters' own (IMatchCombat.Hp).
        /// </summary>
        public void Timeout(double myHp = -1.0, double theirHp = -1.0)
        {
            if (Phase != ArenaPhase.Fight)
                return;
            if (NetTimeout())
                return;                         // online the host decides it with the round's deaths (_net_decide)
            if (myHp < 0.0)
            {
                myHp = combat.Hp(Player);
                theirHp = combat.Hp(Bot);
            }
            IFighterView won = null;
            if (Math.Abs(myHp - theirHp) >= 0.5)
                won = myHp > theirHp ? (IFighterView)Player : Bot;
            Mark("time up");
            EndRound(won, false, true);
        }

        /// <summary>
        /// _on_fighter_died(victim, killer, headshot): a fighter went down (the combat lane calls it). The marks, the
        /// counts, why it went out (death_cause), ELIMINATED BY's numbers when the player did, the kill feed's line, then the
        /// round is decided for the other one (a killer's win, or the survivor's when nobody killed).
        /// </summary>
        public void OnFighterDied(IFighterView victim, IFighterView killer, bool headshot)
        {
            bool mine = IsPlayer(victim);
            Mark(mine ? "player eliminated" : "bot eliminated");
            if (mine)
            {
                deaths++;
                downsPlayer++;
            }
            else
            {
                downsBot++;
            }
            string cause = DeathCause(victim, killer);
            downCause[victim] = cause;
            if (mine)
                NoteEliminatedBy(cause, killer);
            NetDied(victim, cause, headshot);   // online: this phone's player's death to the other phone ("died")
            switch (cause)
            {
                case "left":
                    Hud?.AddKillFeed(victim.DisplayName, "", "", "", false, false, "LEFT");
                    break;
                case "zone":
                case "fall":
                    Hud?.AddKillFeed(victim.DisplayName, "", "", "", false, false, "ELIMINATED");     // (nobody's kill)
                    break;
                case "self":
                    Hud?.AddKillFeed(victim.DisplayName, victim.DisplayName, "FRAG", "item_grenade", false, false);
                    break;
                default:
                    bool frag = cause == "frag";
                    Hud?.AddKillFeed(killer.DisplayName, victim.DisplayName, frag ? "FRAG" : combat.WeaponName(killer),
                        frag ? "item_grenade" : combat.WeaponIcon(killer), headshot, IsPlayer(killer));
                    break;
            }
            if (Phase == ArenaPhase.End || Phase == ArenaPhase.Break)
                return;
            if (!(Valid(killer) && !ReferenceEquals(killer, victim)))
                killer = null;
            if (NetDeath(victim, killer, headshot))
                return;                         // online the host decides the round a moment later; the guest waits
            if (LessonDied(victim, killer, headshot))
                return;                         // the led first round goes on (Arena.Lesson.cs)
            IFighterView won = killer ?? (ReferenceEquals(victim, Bot) ? (IFighterView)Player : Bot);
            EndRound(won, headshot, false, killer);
        }

        /// <summary>death_cause(victim, killer): what took a fighter out (ArenaRules.DeathCause).</summary>
        public string DeathCause(IFighterView victim, IFighterView killer) =>
            ArenaRules.DeathCause(combat.LastHitCause(victim), ReferenceEquals(killer, victim), !Valid(killer));

        // _note_eliminated_by: the ELIMINATED BY card's numbers when the player went down.
        void NoteEliminatedBy(string cause, IFighterView killer)
        {
            IFighterView by = Valid(killer) && !IsPlayer(killer) ? killer : Bot;
            string gunId = cause == "gun" ? combat.WeaponId(by) : "";
            EliminatedBy = new GDict
            {
                { "cause", cause },
                { "name", by.DisplayName },
                { "gun", cause == "frag" ? "FRAG" : combat.WeaponName(by) },
                { "gun_id", gunId },
                { "damage", GMath.Roundi(combat.RoundTaken(Player, by)) },
                { "hp", (long)GMath.Roundi(by.Hp) },             // (this phone counts the match: it knows what he has left)
            };
        }

        // _freeze_all: the HUD's controls let go, nobody moves or fires.
        void FreezeAll()
        {
            if (TeamFreezeAll()) return;                // DUO / SQUAD: every fighter (Arena.TeamRounds.cs)
            if (Hud != null)
            {
                Hud.MatchOver = true;
                Hud.ReleaseAll();
            }
            Player.Frozen = true;
            Bot.Frozen = true;
            combat.SetRoundOver(Player, true);       // f.round_over = true: no shot, no damage after the decision
            combat.SetRoundOver(Bot, true);
        }

        /// <summary>
        /// _end_round(winner, headshot, timed_out, killer): a round is decided (an elimination, or the time-out: winner null
        /// is a draw). The score goes up; the match is over once ArenaRules.MatchOverAfter says so (or against the dummy);
        /// otherwise a break follows. The HUD shows the break's bands or the match's end, the kill's banner and the sting.
        /// </summary>
        public void EndRound(IFighterView won, bool headshot = false, bool timedOut = false, IFighterView killer = null)
        {
            ClosePause();
            if (won != null && !netSynced && !forfeit)      // (the host's word brings its score; a forfeit keeps the real one)
            {
                if (IsPlayer(won))
                    ScorePlayer++;
                else
                    ScoreBot++;
            }
            int mine = ScorePlayer, theirs = ScoreBot;
            NetRoundEnded(mine, theirs);        // online: the settling over, the session file's note
            bool decided = Practice || forfeit || ArenaRules.MatchOverAfter(RoundIndex, mine, theirs, RoundsToWin);
            string line = GStr.Format("%d  -  %d", (long)mine, (long)theirs);
            FreezeAll();
            if (decided)
            {
                Conclude();
            }
            else
            {
                Phase = ArenaPhase.Break;
                breakT = 0.0;
                Mark("round over");
            }
            if (!decided)
            {
                Hud?.ShowBreak(won == null ? "DRAW" : (IsPlayer(won) ? "ROUND WON" : "ROUND LOST"), mine, theirs,
                    won == null ? 0 : (IsPlayer(won) ? 1 : -1), RoundIndex + 1, MapName, RoundSub(RoundIndex + 1));
            }
            else if (timedOut)
            {
                Hud?.ShowResult("TIME UP", (won == null ? "DRAW" : "HIGHER HP WINS: " + won.DisplayName) + "    " + line, 0f);
            }
            else if (won != null && !IsPlayer(won) && !Player.Alive)
            {
                Hud?.ShowResult("DEFEAT", "ELIMINATED " + HowDown(Player, killer) + "    " + line);
            }
            else
            {
                ShowMatchEnd();
            }
            // The kill plays at normal speed: the kill feed line, the small badge and the tag over the body, then the break.
            if (!timedOut)
            {
                if (IsPlayer(killer) && IsPlayer(won))
                {
                    Hud?.KillBanner(Bot.DisplayName, headshot);
                }
                else if (IsPlayer(won) && !Bot.Alive)
                {
                    // Nobody's kill (the zone, a fall, their own frag): no elimination badge, a line that says what took them out
                    string cause = downCause.TryGetValue(Bot, out string c) ? c : DeathCause(Bot, killer);
                    if (cause == "zone" || cause == "fall" || cause == "self")
                        Hud?.OutBanner(Bot.DisplayName, cause);
                }
            }
            IFighterView heard = decided ? winner : won;
            sounds.RoundOver(heard == null ? 0 : IsPlayer(heard) ? 1 : -1, decided, !decided && RoundSub(RoundIndex + 1) != "", !timedOut);
            CountBotRound(IsPlayer(won));
            keptPick.Write();                   // (both stand still now)
        }

        /// <summary>_how_down(victim, killer): how the player went down, for the ELIMINATED line.</summary>
        public string HowDown(IFighterView victim, IFighterView killer)
        {
            string cause = downCause.TryGetValue(victim, out string c) ? c : DeathCause(victim, killer);
            switch (cause)
            {
                case "gun":
                case "frag":
                    return "by " + (Valid(killer) ? killer.DisplayName : Bot.DisplayName);
                case "fall":
                    return "in a fall";
                case "self":
                    return "by your own frag";
            }
            return "in the flood";
        }

        // _conclude: the match is over (phase END): the most rounds won wins, level is a DRAW.
        void Conclude()
        {
            Phase = ArenaPhase.End;
            endT = 0.0;
            draw = ScorePlayer == ScoreBot;
            winner = draw ? null : (ScorePlayer > ScoreBot ? (IFighterView)Player : Bot);
            NetForfeitWin();                    // online: the other phone left: the match is this one's
            Mark("match over: " + (draw ? "draw" : (IsPlayer(winner) ? "won" : "lost")));
            if (IsPlayer(winner))
                combat.PlayVictory(Player);
        }

        // _show_match_end: VICTORY!, DEFEAT or DRAW with the rounds on the result band.
        void ShowMatchEnd()
        {
            string line = GStr.Format("%d  -  %d", (long)ScorePlayer, (long)ScoreBot);
            if (draw)
                Hud?.ShowResult("DRAW", line);
            else if (IsPlayer(winner))
                Hud?.ShowResult("VICTORY!", line);
            else
                Hud?.ShowResult("DEFEAT", line);
        }

        // _next_round: both back at their spawns with full HP, items and ammo (stats carry over), the shields away.
        void NextRound()
        {
            RoundIndex++;
            NetRound();                         // online the host starts it on both phones ("round")
            Time.timeScale = 1f;
            if (Hud != null)
                Hud.MatchOver = false;
            foreach (var wall in GetComponentsInChildren<ShieldWall>())
                Destroy(wall.gameObject);
            foreach (var frag in GetComponentsInChildren<Grenade>())
                Effects.Free(frag.gameObject);  // (_next_round: c is ShieldWall or c is Grenade: a frag still out too)
            Player.ResetForRound(Map.SpawnA, Map.SpawnAYaw);
            Bot.ResetForRound(Map.SpawnB, Map.SpawnBYaw);
            if (!Online)
                Bot.SetLevel(BotLevel(), FirstBot());
            NetSpawnSwap();                     // online the guest starts at the other end
            combat.SetRoundOver(Player, false);
            combat.SetRoundOver(Bot, false);
            for (int i = 0; i < outside.Length; i++)
                outside[i] = 0.0;
            Mark(GStr.Format("round %d", (long)RoundIndex));
            StartPrep();
        }

        // ---------------------------------------------------------------- results

        /// <summary>
        /// scoreboard_rows(): rows for the in-match scoreboard and the results: you first, then the opponent
        /// ({name, me, alive, hp, hp_max, kills, damage, headshots, accuracy, rounds, weapon, deaths}).
        /// </summary>
        public IReadOnlyList<GDict> ScoreboardRows()
        {
            if (IsTeamArena) return TeamScoreboardRows();       // DUO / SQUAD: Arena.TeamRounds.cs
            var rows = new List<GDict>(2);
            for (int i = 0; i < 2; i++)
            {
                IFighterView f = i == 0 ? (IFighterView)Player : Bot;
                MatchStats st = combat.Stats(f);
                if (i == 1)
                    st = NetTheirStats(st);     // online, the match over: the other phone's own numbers ("fin")
                rows.Add(new GDict
                {
                    { "name", f.DisplayName },
                    { "me", i == 0 },
                    { "alive", f.Alive },
                    { "hp", ShownHp(f) },
                    { "hp_max", (double)combat.HpMax(f) },
                    { "kills", (long)st.Kills },
                    { "damage", GMath.Roundi(st.Damage) },
                    { "headshots", (long)st.Headshots },
                    { "accuracy", GMath.Roundi(st.Accuracy) },
                    { "rounds", (long)(i == 0 ? ScorePlayer : ScoreBot) },
                    { "weapon", combat.GunName(f) },
                    { "deaths", (long)(i == 0 ? downsPlayer : downsBot) },
                });
            }
            return rows;
        }

        /// <summary>_shown_hp(f): a fighter's HP as the results show it, 0 once down (the online guest: the host's numbers).</summary>
        long ShownHp(IFighterView f) => NetShownHp(f, out long hp) ? hp : (f.Alive ? GMath.Roundi(combat.Hp(f)) : 0L);

        /// <summary>watched_player_id(f): the player id a friend request can go to: none offline (a bot, your own player).</summary>
        public string WatchedPlayerId(IFighterView f) => "";

        // _show_results: the results over the match (the result goes into the profile first).
        void ShowResults()
        {
            ClosePause();
            Time.timeScale = 1f;
            resultsOpen = true;
            if (Player != null)
                Player.EndEmote();              // (a dance he won with goes on until here)
            RecordDecided();
            Screens?.ShowResults(Result, this);
            Mark("results shown");
        }

        /// <summary>
        /// _record_decided: the decided match goes into the profile once (Game.record_match): when the results open, or
        /// sooner when the app is sent to the background during the wait before them, so a match decided there is never
        /// lost, nor recorded as LEFT on the next launch.
        /// </summary>
        public void RecordDecided()
        {
            if (resultShown)
                return;
            Result = FinalResult();
            if (!invalid && Counted && Services.TryGet<GameState>(out var game))        // (counted when its first fight began)
                game.RecordMatch(Result);
            NetRecorded();                      // online: the session file goes with it (Session.MatchRecorded)
        }

        // _final_result: the decided match's result (phase END); from here on it counts as shown.
        GDict FinalResult()
        {
            if (IsTeamArena) return TeamFinalResult();          // DUO / SQUAD: Arena.TeamRounds.cs
            long hpLeft = ShownHp(Player);
            resultShown = true;
            bool won = IsPlayer(winner) && !draw && !invalid;
            MatchStats st = combat.Stats(Player);
            long xp = 0;
            if (!invalid && Counted)
            {
                // capped: one opponent, at most one kill per round
                xp = 40 + (won ? 120 : 0) + Math.Min(st.Kills, 2 * GameState.ROUNDS_TO_WIN - 1) * 30
                    + Math.Min((long)(st.Damage / 4.0), 250L) + Math.Min(st.Headshots, 25L) * 8;
            }
            return MatchResult(won, xp, hpLeft);
        }

        // _match_result: the match as the results screen and Game.record_match read it (ResultsScreen.setup).
        GDict MatchResult(bool won, long xp, long hpLeft)
        {
            if (IsTeamArena && !teamSuper) return TeamMatchResult(won, xp, hpLeft);    // DUO / SQUAD: Arena.TeamRounds.cs
            MatchStats st = combat.Stats(Player);
            long level = Math.Max(0L, Math.Min(BotLevel(), (long)GameState.DIFFICULTY_NAMES.Count - 1));
            return NetResult(new GDict          // (online: the host's time, ONLINE / LOCAL, the opponent's id, a forfeit)
            {
                { "won", won }, { "draw", draw }, { "invalid", invalid }, { "kills", (long)st.Kills },
                { "damage", GMath.Roundi(st.Damage) }, { "headshots", (long)st.Headshots }, { "accuracy", st.Accuracy },
                { "time", MatchTime }, { "xp", xp }, { "enemy", Bot.DisplayName }, { "mode", ModeName }, { "mode_id", Mode },
                { "map", MapName }, { "weapon", combat.GunName(Player) }, { "score_player", (long)ScorePlayer },
                { "score_bot", (long)ScoreBot }, { "hp_left", hpLeft }, { "difficulty", GameState.DIFFICULTY_NAMES[(int)level] },
                { "taken", (long)st.Taken }, { "shots", (long)st.Shots }, { "hits", (long)st.Hits },
                { "deaths", (long)deaths }, { "enemy_id", "" }, { "local", false }, { "opponent_left", false },
            });
        }

        /// <summary>
        /// record_left() (the pause menu's QUIT MATCH): a counted match before its results goes into the profile now as LEFT, a
        /// defeat, with what was played so far (rounds, kills, damage, time; no XP). A match already decided keeps its own
        /// result. Not the target dummy (never counted), a voided match or one whose result is in.
        /// </summary>
        public void RecordLeft()
        {
            if (!Counted || resultShown || invalid)
                return;
            NetRecorded();                      // online: the session file goes with the result recorded here
            bool haveGame = Services.TryGet<GameState>(out var game);
            if (Phase == ArenaPhase.End)
            {
                Result = FinalResult();
                if (!invalid && haveGame)
                    game.RecordMatch(Result);
                return;
            }
            resultShown = true;
            GDict r = MatchResult(false, 0L, GMath.Roundi(combat.Hp(Player)));
            r["left"] = true;
            if (haveGame)
                game.RecordMatch(r);
            Mark("match left");
        }

        // ---------------------------------------------------------------- pause

        /// <summary>
        /// open_pause(): the pause menu, once (the match stands still while it is open). Not at the match's end, nor while one
        /// is open; the HUD's controls let go first.
        /// </summary>
        public void OpenPause()
        {
            if (Phase == ArenaPhase.End || Paused || Screens == null || Screens.PauseOpen)
                return;
            Hud?.ReleaseAll();
            if (NetPauseOpen())
                return;                         // online the match runs on: the menu is an overlay (no Paused, no timeScale 0)
            Paused = true;
            savedScale = Time.timeScale;
            Time.timeScale = 0f;
            Mark("pause opened");
            Screens.OpenPause(this, OnPauseClosed);
        }

        void OnPauseClosed()
        {
            if (Paused)
            {
                Paused = false;
                Time.timeScale = savedScale > 0f ? savedScale : 1f;
            }
            Mark("pause closed");
            Hud?.ReloadLayout();
        }

        /// <summary>close_pause(): closes an open pause menu (the end of a round or of the match closes it).</summary>
        public void ClosePause() => Screens?.ClosePause();

        /// <summary>NOTIFICATION_WM_GO_BACK_REQUEST: Android back opens the pause menu (an open one takes it itself).</summary>
        public void GoBack()
        {
            if (Screens != null && (Screens.PauseOpen || resultsOpen))
                Screens.Back();
            else if (Lesson)
                LessonBack?.Invoke();
            else if (Phase != ArenaPhase.End)
                OpenPause();
        }

        /// <summary>NOTIFICATION_APPLICATION_PAUSED: a decided match is recorded before the app may go; a fight pauses.</summary>
        public void AppPaused()
        {
            keptPick.Write();
            Screens?.AppPaused();
            if (Phase == ArenaPhase.End && !resultsOpen && NetRecordsAsAppGoes())   // (not a match called off)
                RecordDecided();
            else if (Phase == ArenaPhase.Fight && !Paused)
                NetFightPaused();               // offline the pause menu; online the match runs on (the controls let go)
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
                GoBack();
        }

        /// <summary>QUIT MATCH: nobody moves or fires while the lobby loads, and no clock runs on (no fight begins, no round).</summary>
        public void HoldForLeave()
        {
            FreezeAll();
            standsStill = true;
            sounds.Drop();
            LessonIsOver();
        }

        bool standsStill;               // StandStill, HoldForLeave: no tick of this match any more

        /// <summary>
        /// This match is over where it stands (new in Unity: the search behind a warm-up found the real one): an open pause menu
        /// closes, the controls let go, nobody moves, the clock and every timer stop until the scene goes, and no page of the
        /// match opens any more (the pause menu, the results). Nothing is recorded.
        /// </summary>
        public void StandStill()
        {
            if (standsStill)
                return;
            standsStill = true;
            ClosePause();
            Screens = null;
            Hud?.ReleaseAll();
            FreezeAll();
            Paused = true;
            Time.timeScale = 0f;
        }

        // NOTIFICATION_WM_CLOSE_REQUEST: a decided match is recorded before the app closes.
        void OnApplicationQuit()
        {
            keptPick.Write();
            if (Phase == ArenaPhase.End && !resultsOpen && NetRecordsAsAppGoes())   // (not a match called off)
                RecordDecided();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && Application.isPlaying)
                AppPaused();
        }
    }
}
