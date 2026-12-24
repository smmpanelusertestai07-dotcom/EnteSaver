// sp-e2e lane, tests only: Assets/WolfArena/Tests/App/LobbyOnlineE2eTests.Team.cs (PlayMode, WolfArena.App.Tests).
// F10, LONE WOLF DUO and SQUAD from the lobby on THE LOCAL MATCH STACK (LobbyOnlineE2eTests.cs's head: the app's Lobby and
// TeamArenaNet scenes, App's Pump, a phone key made for the run), here with the HUD lane's own match HUD (HUD.Create:
// its team layer HudTeam, THE TEAM LIST, REVIVE, SPECTATING, is read). The room's other seats are taken by more phones
// beside the app (E2ePhone: each its own account, its own DUO / SQUAD search and the game's MatchClient on its seat):
// 4 sockets in the DUO, 8 in the SQUAD. The damage comes from the stack's POST /local/hurt (local_match.mjs: combat.js
// takeDamage, the room's own rules decide), so the knocks, the revives and the wipes need no aim:
// - DUO. Round 1: the teammate knocked (its row KNOCKED, its bleed-out bar going down), it crawls to the player (its own
//   stick on the room), REVIVE shows and the player's REVIVE (the HUD's tap: ITeamArenaView.StartRevive) stands it up
//   after REVIVE_S with REVIVE_HP; the player knocked (its knock HP going down: BLEEDING OUT), the teammate walks over and
//   holds REVIVE (BEING REVIVED: YOUR STATE's revive), the player up with REVIVE_HP; the player knocked and finished: out,
//   SPECTATING the teammate still up; the other side wiped (the first knocked, the second out: the wipe takes the first
//   too): the round the player's side's. Round 2: the teammate knocked and left to bleed out (the room's DOWN by
//   bleeding), the other side wiped. Rounds 3 and 4: the other side wiped at once: TEAM_ROUNDS_TO_WIN 4, the room's
//   RESULT (rounds, won), the results, HISTORY's DUO won, the player's revive counted, the host's report (the winner, the
//   reason ROUNDS, no action). PLAY AGAIN: the Lobby scene again, whose own START searches for another DUO at once
//   (NetarenaAgain); the three phones search again: everyone in one new room and its match starts; then everyone leaves.
// - SQUAD: eight phones in one room, two sides of four; THE TEAM LIST's four rows; the player knocked and finished while
//   its three teammates are up: SPECTATING the nearest of them, NEXT goes round the three; the other side leaves:
//   OPPONENT LEFT, the RESULT a forfeit won, the results, HISTORY's SQUAD.
// The stack runs beside the run, as for the other tests of this class:
//   node Goldens/Match/local_match.mjs 47896 0
//   LW_SERVER_URL=http://127.0.0.1:47896 uwrun test <worktree> playmode WolfArena.App.Tests.LobbyOnlineE2eTests
// Ignored when nothing listens there. Nothing here talks to anything but 127.0.0.1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;
using WolfArena.UI;
using WolfArena.UI.Hud;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public partial class LobbyOnlineE2eTests
    {
        /// More than the room's REVIVE_S (5 s): a revive's wait.
        const float ReviveWaitS = 12f;
        /// More than BLEED_S (30 s): a bleed-out's wait.
        const float BleedWaitS = 45f;
        /// Damage that takes any fighter's HP or knock HP at once.
        const double AllHp = 999;

        // the DUO / SQUAD of `size` on the mode card and START: the lobby's team search, then `size * 2 - 1` more phones'
        // searches of the same kind; everyone seated in one room, the lobby's seat played by the TeamArenaNet scene
        IEnumerator TeamFromTheLobby(int size, Action<TeamArenaNetEntry> found)
        {
            game.Mode = "lonewolf";             // (LONE WOLF DUO / SQUAD on the mode card: START's team_search)
            game.TeamSize = size;
            game.Duel = false;
            NetarenaHooks.NewHud = ArenaEntry.MatchHud;     // (the HUD lane's match HUD: its team layer is checked)
            flow.GotoLobby();
            Lobby lobby = null;
            yield return TheLobby(null, l => lobby = l);
            Assert.That(lobby.Dialogs.Modal, Is.Null, "nothing over the lobby");
            lobby.StartButton.EmitPressed();
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no notice: the search runs");
            Assert.That(Lobby.SearchKind(), Is.EqualTo("group"), "a DUO / SQUAD search");
            TeamSearch team = MatchmakeHooks.Online.Team;
            Assert.That(team, Is.Not.Null, "START's LONE WOLF " + (size == 2 ? "DUO" : "SQUAD") + ": the team search");
            MatchSearch mine = team.Search;
            yield return Until(() => mine.State != MatchSearchState.Asking && mine.Asks >= 1,
                () => "the match server's first answer (" + mine.State + ", err '" + mine.Err + "')");
            Assert.That(mine.State, Is.EqualTo(MatchSearchState.Waiting), "nobody else yet: the search waits (" + mine.Err + ")");

            int n = size * 2 - 1;
            for (int i = 0; i < n; i++)
            {
                string f = PlatformTestKit.NewFolder();
                phoneFolders.Add(f);
                var p = new E2ePhone(f, net);
                phones.Add(p);
                p.TeamMatch(size);
            }
            yield return Until(() => lobby.Match != null && phones.TrueForAll(p => p.Seat != null),
                () => "everyone seated (this phone's search " + mine.State + " '" + mine.Err + "'; the others' " + Searching() + ")");
            MatchSeat seat = mine.Seat;
            Assert.That(seat, Is.Not.Null, "this phone's seat");
            Assert.That(seat.Mode, Is.EqualTo(size == 2 ? (int)MatchMode.Duo : (int)MatchMode.Squad));
            int mates = 0;
            foreach (E2ePhone p in phones)
            {
                Assert.That(p.Seat.Room, Is.EqualTo(seat.Room), "one room");
                Assert.That(p.Seat.Slot, Is.Not.EqualTo(seat.Slot), "a seat each");
                if (p.Seat.Team == seat.Team)
                    mates++;
            }
            Assert.That(mates, Is.EqualTo(size - 1), "two sides of " + size.ToString(CultureInfo.InvariantCulture));
            Assert.That(GV.Int(game.TeamMatch.Get("size", 0L)), Is.EqualTo((long)size), "game.gd's team_match");

            TeamArenaNetEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && entry.Match != null,
                () => "the match card goes on to the online match's scene (" + string.Join(", ", flow.Calls) + ")");
            Assert.That(entry.Match.Search, Is.SameAs(mine), "the seat the lobby's search found");
            found(entry);
        }

        string Searching()
        {
            var parts = new List<string>();
            foreach (E2ePhone p in phones)
                parts.Add(p.Search.State + (p.Search.Err.Length != 0 ? " '" + p.Search.Err + "'" : ""));
            return string.Join(", ", parts);
        }

        // the room's match started (everyone READY), then the FIGHT of round `round`
        IEnumerator TheFight(OnlineMatch match, int round)
        {
            MatchClient me = null;
            yield return Until(() => (me = match.Session.Client) != null && me.View.HasRound && me.Own.Has
                    && me.View.Phase == MatchPhase.Fight && me.View.Round.Round == round,
                () => "round " + round.ToString(CultureInfo.InvariantCulture) + "'s fight (" + match.State + ", phase "
                    + (me != null ? me.View.Phase.ToString() : "-") + ", round " + (me != null && me.View.HasRound ? me.View.Round.Round : 0) + ")");
        }

        // POST /local/hurt, its answer
        IEnumerator Hurt(string room, int slot, int by, Action<GDict> told)
        {
            E2e.Call c = E2e.Hurt(http, room, slot, AllHp, by);
            yield return Until(() => c.Done, () => "POST /local/hurt answers");
            told(E2e.Parse(c, "/local/hurt slot " + slot.ToString(CultureInfo.InvariantCulture)));
        }

        // the side of `foes` wiped: the first knocked (the second still up), the second out, which takes the first too
        IEnumerator Wipe(string room, IList<E2ePhone> foes, int by)
        {
            for (int i = 0; i < foes.Count; i++)
            {
                GDict r = null;
                yield return Hurt(room, foes[i].Seat.Slot, by, x => r = x);
                bool last = i == foes.Count - 1;
                Assert.That(r.Get("knocked"), Is.EqualTo(!last), "knocked while a teammate is up, else out: " + GodotJson.Stringify(r));
                Assert.That(r.Get("alive"), Is.EqualTo(!last));
            }
        }

        static HudTeam.Row RowOf(HudTeam team, IFighterView f)
        {
            foreach (HudTeam.Row r in team.TeamRows())
                if (ReferenceEquals(r.Fighter, f))
                    return r;
            return null;
        }

        // the phones of the player's side (`mine`) and of the other
        void Sides(int myTeam, List<E2ePhone> mine, List<E2ePhone> theirs)
        {
            foreach (E2ePhone p in phones)
                (p.Seat.Team == myTeam ? mine : theirs).Add(p);
        }

        // ------------------------------------------------------------------ DUO: knock, bleed, revive, spectate, rounds, PLAY AGAIN

        [UnityTest]
        [Timeout(420000)]
        public IEnumerator ADuoFromTheLobbyKnocksRevivesSpectatesWinsItsRoundsAndPlaysAgain()
        {
            E2e.TheStack();
            TheApp();
            TeamArenaNetEntry entry = null;
            yield return TeamFromTheLobby(2, e => entry = e);
            OnlineMatch match = entry.Match;
            var arena = match.GetComponent<OnlineArenaView>();
            var end = match.GetComponent<OnlineEnd>();
            var screens = match.GetComponent<OnlineScreens>();
            Assert.That(arena, Is.Not.Null);
            Assert.That(match.Mode, Is.EqualTo((int)MatchMode.Duo));
            yield return TheFight(match, 1);
            MatchClient client = match.Session.Client;
            MatchView v = client.View;
            string room = match.Search.Seat.Room;
            int me = v.Slot, myTeam = v.Team;
            var mates = new List<E2ePhone>();
            var foes = new List<E2ePhone>();
            Sides(myTeam, mates, foes);
            Assert.That(mates, Has.Count.EqualTo(1));
            Assert.That(foes, Has.Count.EqualTo(2));
            E2ePhone mate = mates[0];
            int mateSlot = mate.Seat.Slot;
            int foeSlot = foes[0].Seat.Slot;
            var downs = new List<MatchDown>();
            MatchHandler<MatchDown> onDown = (in MatchDown e) => downs.Add(e);
            v.Down += onDown;
            try
            {
                // the team layer: THE TEAM LIST of two, both up
                var hudView = arena.Hud as HUD;
                Assert.That(hudView, Is.Not.Null, "the HUD lane's match HUD on the online match");
                HudTeam team = hudView.Team;
                Assert.That(team, Is.Not.Null, "DUO's team layer (HudTeam.Wanted)");
                Assert.That(arena.TeamSize, Is.EqualTo(2));
                IFighterView player = arena.Player;
                OnlineFighterView mateView = arena.FighterAt(mateSlot);
                yield return Until(() => team.TeamRows().Count == 2 && RowOf(team, mateView) != null,
                    () => "THE TEAM LIST: the player and its teammate (" + team.TeamRows().Count + " rows)");
                Assert.That(RowOf(team, player).Me, Is.True);
                Assert.That(RowOf(team, mateView).Status, Is.EqualTo("up"));
                Assert.That(team.ReviveTarget(), Is.Null, "no REVIVE: nobody knocked");

                // a. the teammate knocked: KNOCKED on its row, its bleed-out bar going down
                GDict r = null;
                yield return Hurt(room, mateSlot, foeSlot, x => r = x);
                Assert.That(r.Get("knocked"), Is.EqualTo(true), "the room knocks the teammate (the player still up): " + GodotJson.Stringify(r));
                yield return Until(() => arena.StatusOf(mateView) == "knocked", () => "the teammate knocked on this phone");
                Assert.That(RowOf(team, mateView).Status, Is.EqualTo("knocked"), "THE TEAM LIST's KNOCKED");
                yield return For(0.5f);
                double bleedBefore = RowOf(team, mateView).Bleed;
                Assert.That(bleedBefore, Is.GreaterThan(0.5).And.LessThanOrEqualTo(1.0), "the bleed-out bar");
                yield return For(1.5f);
                Assert.That(RowOf(team, mateView).Bleed, Is.LessThan(bleedBefore), "it bleeds (BLEED_S)");

                // b. it crawls to the player: REVIVE shows; the player's REVIVE stands it up with REVIVE_HP
                yield return Until(() => mate.TowardSlot(me, 1.0), () => "the knocked teammate crawls to the player");
                yield return Until(() => ReferenceEquals(team.ReviveTarget(), mateView),
                    () => "REVIVE beside FIRE (the teammate " + Vector3.Distance(player.Position, mateView.Position).ToString("0.00", CultureInfo.InvariantCulture) + " m away)");
                Assert.That(arena.StartRevive(player, team.ReviveTarget()), Is.True, "the HUD's REVIVE: team_arena.gd start_revive");
                yield return Until(() => arena.ReviveProgress(mateView) > 0.05f || arena.StatusOf(mateView) == "up",
                    () => "the room takes the revive (progress " + arena.ReviveProgress(mateView) + ")");
                yield return Until(() => arena.StatusOf(mateView) == "up", () => "REVIVED after REVIVE_S", ReviveWaitS);
                Assert.That(mateView.Hp, Is.EqualTo(50f).Within(1f), "REVIVE_HP");
                Assert.That(RowOf(team, mateView).Status, Is.EqualTo("up"));
                Assert.That(player.Alive, Is.True);

                // c. the player knocked: BLEEDING OUT; the teammate walks over and holds REVIVE: BEING REVIVED, then up
                yield return Hurt(room, me, foeSlot, x => r = x);
                Assert.That(r.Get("knocked"), Is.EqualTo(true), "the player knocked: its teammate is up");
                yield return Until(() => arena.StatusOf(player) == "knocked", () => "the player knocked on this phone");
                var knocked = (ITeamFighterView)player;
                yield return For(0.5f);
                float knockHp = knocked.KnockHp;
                Assert.That(knockHp, Is.GreaterThan(50f).And.LessThanOrEqualTo(OnlineArenaView.KNOCK_HP), "YOUR STATE's knock HP");
                Assert.That(team.ReviveTarget(), Is.Null, "a knocked player revives nobody");
                yield return For(1.5f);
                Assert.That(knocked.KnockHp, Is.LessThan(knockHp), "BLEEDING OUT");
                yield return Until(() => mate.TowardSlot(me, 1.0), () => "the teammate walks to the player");
                mate.HoldRevive(true);
                yield return Until(() => arena.ReviveProgress(player) > 0.05f || arena.StatusOf(player) == "up",
                    () => "BEING REVIVED (YOUR STATE's revive: " + v.Me.ReviveS.ToString("0.00", CultureInfo.InvariantCulture) + " s)");
                yield return Until(() => arena.StatusOf(player) == "up", () => "the player REVIVED", ReviveWaitS);
                mate.HoldRevive(false);
                Assert.That(player.Hp, Is.EqualTo(50f).Within(1f), "REVIVE_HP");
                Assert.That(RowOf(team, player).Status, Is.EqualTo("up"));

                // d. the player knocked and finished: out, SPECTATING its teammate (still up)
                yield return Hurt(room, me, foeSlot, x => r = x);
                Assert.That(r.Get("knocked"), Is.EqualTo(true));
                yield return Hurt(room, me, foeSlot, x => r = x);
                Assert.That(r.Get("alive"), Is.EqualTo(false), "finished: out of the round");
                yield return Until(() => arena.StatusOf(player) == "out", () => "the player out on this phone");
                yield return Until(() => ReferenceEquals(arena.SpectatingNow(), mateView),
                    () => "SPECTATING the teammate still up (" + (arena.SpectatingNow()?.DisplayName ?? "nobody") + ")");
                Assert.That(team.Spectated(), Is.SameAs(mateView), "the HUD's SPECTATING <NAME>");
                Assert.That(RowOf(team, player).Status, Is.EqualTo("out"), "THE TEAM LIST's OUT");

                // e. the other side wiped: round 1 the player's side's
                yield return Wipe(room, foes, mateSlot);
                yield return Until(() => v.Score(myTeam) == 1, () => "round 1 won (" + v.Phase + ")");
                Assert.That(v.Score(1 - myTeam), Is.EqualTo(0));

                // f. round 2: the teammate knocked and left to bleed out (a DOWN by bleeding), the other side wiped
                yield return TheFight(match, 2);
                Assert.That(arena.StatusOf(player), Is.EqualTo("up"), "everyone in again with a new round");
                Assert.That(arena.SpectatingNow(), Is.Null, "the own view again");
                downs.Clear();
                yield return Hurt(room, mateSlot, foeSlot, x => r = x);
                Assert.That(r.Get("knocked"), Is.EqualTo(true));
                yield return Until(() => arena.StatusOf(mateView) == "out", () => "the teammate bleeds out (BLEED_S)", BleedWaitS);
                MatchDown bled = downs.Find(d => d.Victim == mateSlot && (d.Flags & DownFlags.Out) != 0);
                Assert.That(bled.Flags & DownFlags.Out, Is.Not.EqualTo(0), "its DOWN: out");
                Assert.That(bled.Weapon, Is.EqualTo(MatchProtocol.DownByBleeding), "out by bleeding");
                Assert.That(arena.StatusOf(player), Is.EqualTo("up"), "the player stands alone for the side");
                yield return Wipe(room, foes, me);
                yield return Until(() => v.Score(myTeam) == 2, () => "round 2 won");

                // g. rounds 3 and 4: the other side wiped at once; TEAM_ROUNDS_TO_WIN 4: the room's RESULT
                for (int round = 3; round <= 4; round++)
                {
                    yield return TheFight(match, round);
                    yield return Wipe(room, foes, me);
                    int won = round;
                    yield return Until(() => v.Score(myTeam) == won || v.HasEnded, () => "round " + won + " won");
                }
                yield return Until(() => v.HasEnded, () => "the room's RESULT (" + match.State + ")");
                Assert.That(v.End.Reason, Is.EqualTo(ResultReason.RoundsWon));
                Assert.That(v.End.Won, Is.True);
                Assert.That(v.End.Winner, Is.EqualTo(myTeam));
                yield return Until(() => end.Kind != OnlineEndKind.None, () => "the end known");
                Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result));
                yield return Until(() => screens.ResultsView != null, () => "the results after results_delay");
                ResultsScreen results = screens.ResultsView;
                Assert.That(History().Count, Is.EqualTo(1), "_record_decided");
                var h = (GDict)History()[0];
                Assert.That(h.Get("result"), Is.EqualTo("won"));
                Assert.That(h.Get("mode"), Is.EqualTo("duo"));
                Assert.That(h.Get("size"), Is.EqualTo(2L));
                Assert.That(GV.Int(arena.MatchResult(true, 0, 0).Get("revives", 0L)), Is.EqualTo(1L), "the player's revive of its teammate");

                // the host's report: the player's side won on rounds; no action against anybody
                GDict row = null, report = null;
                float reportBy = Time.realtimeSinceStartup + WaitS;
                while (true)
                {
                    E2e.Call asked = E2e.Ask(http, "GET", "/local/report");
                    yield return Until(() => asked.Done, () => "GET /local/report answers");
                    report = E2e.Parse(asked, "/local/report");
                    if ((row = E2e.ReportOf(report, room)) != null)
                        break;
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(reportBy), "the host reports the room: " + GodotJson.Stringify(report));
                    yield return For(0.5f);
                }
                Assert.That(GV.Int(row.Get("winner", -1L)), Is.EqualTo((long)myTeam), "this phone's side won");
                Assert.That(GV.Int(row.Get("reason", -1L)), Is.EqualTo((long)ResultReason.RoundsWon), "RESULT_REASON.ROUNDS");
                Assert.That((List<object>)report.Get("actions"), Is.Empty, "no ban, no kick for cheating: " + GodotJson.Stringify(report));

                // h. PLAY AGAIN: the lobby again, its own START for another DUO at once; the three phones search again: one new room
                Assert.That(results.PlayAgainButton, Is.Not.Null, "PLAY AGAIN on a new ticket");
                results.PlayAgainButton.EmitPressed();
                Assert.That(results.Find("MatchLoading"), Is.Null, "no match card: nobody is found yet");
                Lobby home = null;
                yield return TheLobby(null, l => home = l);
                Assert.That(flow.Calls, Is.EqualTo(new[] { "lobby", "arena", "lobby" }), "never the match's scene without a match");
                yield return Until(() => Lobby.SearchKind().Length != 0, () => "the lobby's START goes by itself");
                Assert.That(Lobby.SearchKind(), Is.EqualTo("group"), "the same kind");
                Assert.That(home.Dialogs.Modal, Is.Null, "nothing over the lobby");
                MatchSearch search = MatchmakeHooks.Online.Team.Search;
                yield return Until(() => search.State == MatchSearchState.Waiting, () => "the next match's search asks (" + search.State + ", err '" + search.Err + "')");
                foreach (E2ePhone p in phones)
                {
                    p.NextMatch();
                    p.TeamMatch(2);
                }
                yield return Until(() => search.Seat != null && phones.TrueForAll(p => p.Seat != null),
                    () => "everyone seated again (" + search.State + " '" + search.Err + "'; the others' " + Searching() + ")");
                string again = search.Seat.Room;
                Assert.That(again, Is.Not.EqualTo(room), "a new room");
                foreach (E2ePhone p in phones)
                    Assert.That(p.Seat.Room, Is.EqualTo(again), "one room again");
                TeamArenaNetEntry next = null;
                yield return Until(() => (next = Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && next.Match != null,
                    () => "the match card over the lobby goes on to the next match (" + string.Join(", ", flow.Calls) + ")");
                Assert.That(next.Match.Search, Is.SameAs(search), "the seat the lobby's search found");
                Assert.That(next.Match.Mode, Is.EqualTo((int)MatchMode.Duo));
                MatchClient nextClient = null;
                yield return Until(() => (nextClient = next.Match.Session.Client) != null && nextClient.View.HasRound
                        && nextClient.View.Phase != MatchPhase.Lobby,
                    () => "the next match starts (" + next.Match.State + ")");
                Assert.That(History().Count, Is.EqualTo(1), "nothing recorded yet");
                flow.Loads = false;
                next.Match.Leave();
                foreach (E2ePhone p in phones)
                    p.LeaveMatch();
                yield return For(0.5f);
            }
            finally
            {
                v.Down -= onDown;
            }
        }

        // ------------------------------------------------------------------ SQUAD: four a side, SPECTATING and NEXT, a forfeit

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator ASquadFromTheLobbySpectatesItsThreeTeammatesAndWinsWhenTheOtherSideLeaves()
        {
            E2e.TheStack();
            TheApp();
            TeamArenaNetEntry entry = null;
            yield return TeamFromTheLobby(4, e => entry = e);
            OnlineMatch match = entry.Match;
            var arena = match.GetComponent<OnlineArenaView>();
            var end = match.GetComponent<OnlineEnd>();
            var screens = match.GetComponent<OnlineScreens>();
            Assert.That(match.Mode, Is.EqualTo((int)MatchMode.Squad));
            yield return TheFight(match, 1);
            MatchView v = match.Session.Client.View;
            string room = match.Search.Seat.Room;
            int me = v.Slot, myTeam = v.Team;
            var mates = new List<E2ePhone>();
            var foes = new List<E2ePhone>();
            Sides(myTeam, mates, foes);
            Assert.That(mates, Has.Count.EqualTo(3));
            Assert.That(foes, Has.Count.EqualTo(4));

            var hudView = arena.Hud as HUD;
            Assert.That(hudView, Is.Not.Null);
            HudTeam team = hudView.Team;
            Assert.That(team, Is.Not.Null, "SQUAD's team layer");
            Assert.That(arena.TeamSize, Is.EqualTo(4));
            yield return Until(() => team.TeamRows().Count == 4, () => "THE TEAM LIST of four (" + team.TeamRows().Count + ")");
            var mateViews = new List<IFighterView>();
            foreach (E2ePhone p in mates)
            {
                OnlineFighterView f = arena.FighterAt(p.Seat.Slot);
                Assert.That(RowOf(team, f), Is.Not.Null, "a row for each teammate");
                mateViews.Add(f);
            }
            Assert.That(arena.Members(myTeam), Has.Count.EqualTo(4));

            // the player knocked and finished: SPECTATING the nearest teammate up, NEXT goes round the three
            GDict r = null;
            yield return Hurt(room, me, foes[0].Seat.Slot, x => r = x);
            Assert.That(r.Get("knocked"), Is.EqualTo(true));
            yield return Hurt(room, me, foes[0].Seat.Slot, x => r = x);
            Assert.That(r.Get("alive"), Is.EqualTo(false));
            IFighterView player = arena.Player;
            yield return Until(() => arena.StatusOf(player) == "out", () => "the player out");
            yield return Until(() => arena.SpectatingNow() != null && mateViews.Contains(arena.SpectatingNow()),
                () => "SPECTATING a teammate (" + (arena.SpectatingNow()?.DisplayName ?? "nobody") + ")");
            var seen = new List<IFighterView> { arena.SpectatingNow() };
            for (int i = 0; i < 3; i++)
            {
                arena.SpectateNext();
                IFighterView now = arena.SpectatingNow();
                Assert.That(mateViews, Has.Member(now), "NEXT: a teammate still up");
                Assert.That(team.Spectated(), Is.SameAs(now), "the HUD's SPECTATING <NAME>");
                if (!seen.Contains(now))
                    seen.Add(now);
            }
            Assert.That(seen, Has.Count.EqualTo(3), "NEXT goes round the three teammates up");
            Assert.That(arena.SpectatingNow(), Is.SameAs(seen[0]), "and back to the first");

            // the other side leaves: the RESULT a forfeit won, the results
            foreach (E2ePhone p in foes)
                p.LeaveMatch();
            yield return Until(() => v.HasEnded, () => "the room's RESULT once the other side left (" + match.State + ")");
            Assert.That(v.End.Reason, Is.EqualTo(ResultReason.OtherSideLeft));
            Assert.That(v.End.Won, Is.True);
            yield return Until(() => end.Kind != OnlineEndKind.None, () => "the end known");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result));
            yield return Until(() => screens.ResultsView != null, () => "the results after results_delay");
            Assert.That(History().Count, Is.EqualTo(1));
            var h = (GDict)History()[0];
            Assert.That(h.Get("result"), Is.EqualTo("won"));
            Assert.That(h.Get("mode"), Is.EqualTo("squad"));
            Assert.That(h.Get("size"), Is.EqualTo(4L));
            Assert.That(h.Get("left_by_them"), Is.EqualTo(true), "HISTORY: VICTORY, OPPONENT LEFT");
            flow.Loads = false;
            foreach (E2ePhone p in mates)
                p.LeaveMatch();
            match.Leave();
            yield return For(0.5f);
        }
    }
}
