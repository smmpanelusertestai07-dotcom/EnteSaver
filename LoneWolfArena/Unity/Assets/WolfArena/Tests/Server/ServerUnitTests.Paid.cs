using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// The Godot tests of PAID CUSTOM's rooms, part 2 (STEP 2d), one [Test] each, the same name, each check with its
    /// Godot message, on ServerUnitTests.Queue.cs's fixture: tests/server_unit.gd's _roster, _win_team, _outcome,
    /// _follow_paid and _invites (pin 19eeff1), their checks of this step's functions; their other checks are other
    /// lanes' (ResultsScreen.paid_team, SettingsPanel and the settings' migration: the ui and data lanes';
    /// Tools/ported_from/server.txt). This step's checks of _calls, _paid_room, _wallets and ui3's _paid_details are in
    /// ServerUnitTests.Rooms.cs and .Account.cs, with those functions' other checks. A check that needs a part of
    /// another lane (GMath, GameState.CleanName, IsBlocked, RoomRules) has its probe (Golden.Need*) right before it,
    /// which fails on an answer Godot does not give. Then this port's own checks (not in Godot's tests, whose client is
    /// in no tree): the timers of leave_then and _read_outcome in the app's frame loop, a played challenge forgotten
    /// by its lobby's scene, the values Godot stops on, the result behind IPaidResult, and the frame's code
    /// allocating nothing. ResultResend is server_unit.gd's _result_resend, which came after the pin (Godot's fix of
    /// the same bug, in the same commit).
    /// </summary>
    public partial class ServerUnitTests
    {
        /// _roster's room: three seated players, one off the two sides, one without an id.
        static List<object> RosterMembers() => List(Dict("id", "h", "name", "HOST", "team", 0L, "slot", 0L),
            Dict("id", "p2", "name", "TWO", "team", 1L, "slot", 2L), Dict("id", "p1", "name", "ONE", "team", 0L, "slot", 1L),
            Dict("id", "x", "name", "OUT", "team", -1L, "slot", 5L), Dict("id", "", "team", 1L, "slot", 3L));

        /// The lines a results screen got (on_line), as one text.
        static string Lines(List<string> lines) => string.Join(" | ", lines);

        /// G1, the paid guard (not at the pin): the pin's checks that report, beat or show a started challenge's result
        /// play the match of its own room, which MatchStarting binds (PaidBound; the G1 tests bind it as the game does).
        static void ItsRoomsMatch(ServerApi api) => api.PaidBound = true;

        /// _roster: START's roster (roster_from: the seated players in their places' order, at most `size` a side),
        /// "unpaid"'s names, this player's side (team_of); start_challenge sends the roster, "unpaid" starts nothing,
        /// START taken: the challenge is this match's.
        [Test]
        public void Roster()
        {
            using var env = new ServerUrlEnv(TestServer);
            List<object> members = RosterMembers();
            Assert.That(Same(ServerApi.RosterFrom(members, 2), List(Dict("id", "h", "team", 0L), Dict("id", "p1", "team", 0L), Dict("id", "p2", "team", 1L))),
                Is.True, "server: START's roster: the seated players in their places' order with their sides");
            Assert.That(Same(ServerApi.RosterFrom(members, 1), List(Dict("id", "h", "team", 0L), Dict("id", "p2", "team", 1L))), Is.True,
                "server: at most `size` a side");
            Assert.That(ServerApi.UnpaidNames(List("p2", "zz"), members) == "TWO, PLAYER" && ServerApi.UnpaidNames(null, members) == "", Is.True,
                "server: \"unpaid\" names the players");
            Assert.That(ServerApi.TeamOf(members, "p2") == 1 && ServerApi.TeamOf(members, "x") == -1 && ServerApi.TeamOf(members, "nobody") == -1, Is.True,
                "server: this player's side in the room");
            ServerApi api = Api();
            api.Paid = Dict("tid", "t9", "role", "host", "fee", 10L, "code", "111111", "size", 2L, "started", false);
            var got = new List<object>();
            http.Answer(409, Dict("ok", false, "err", "unpaid", "ids", List("p2")));
            api.StartChallenge(ServerApi.RosterFrom(members, 2), r => got.Add(List(r.Ok, r.Err, r.Data.Get("ids"))));
            object body = http.Sent.Count > 0 ? GodotJson.ParseString(http.Sent[0].Body) : null;
            var sentRoster = new List<string>();
            if (body is GDict b && b.Get("roster") is List<object> roster)
            {
                foreach (object r in roster)
                    sentRoster.Add(GV.Str(((GDict)r)["id"]) + ":" + GV.Str(GV.Int(((GDict)r)["team"])));
            }
            Assert.That(PathOf(http.Sent[0]).EndsWith("/v1/t/t9/start", StringComparison.Ordinal) && string.Join(",", sentRoster) == "h:0,p1:0,p2:1"
                && Same(got, List(List(false, "unpaid", List("p2")))) && !(bool)api.Paid["started"], Is.True,
                "server: START sends the roster; \"unpaid\" comes with the ids, nothing starts");
            got.Clear();
            http.Answer(200, Dict("ok", true, "pot", 30L));
            api.StartChallenge(List(Dict("id", "h", "team", 0L), Dict("id", "p2", "team", 1L)), r => got.Add(List(r.Ok, r.Err)));
            Assert.That(Same(got, List(List(true, ""))) && (bool)api.Paid["started"] && api.PaidResult.ResultDue(api.Paid), Is.True,
                "server: START taken: the challenge is this match's");
            // G1, the paid guard (not at the pin): started is not bound; the match of its room is, once it starts
            Assert.That(!api.ResultDue() && api.PaidStartedUnbound(), Is.True, "G1: START taken, its match not started yet: no result due");
            cloud.RoomTid = "t9";
            api.MatchStarting(cloud);
            Assert.That(api.ResultDue() && api.PaidBound && !api.PaidStartedUnbound(), Is.True, "G1: its room's match starts: bound, its result due");
        }

        /// [sp-coins] The paid rooms across apps (not in Godot: Tools/ported_from/unity_only.txt): a paid room's create and join
        /// carry the app ("app": "unity", ServerApi.APP; Godot's carry none). The server's no to a room of the other app (409
        /// "other_app", under "err" as http.js fail() writes every refusal, or under "error") is Err OTHER_APP with its words,
        /// and nothing is kept; any other refusal is as before ("error" alone, or another code under it: no answer, "net").
        [Test]
        public void PaidRoomsCarryTheAppAndTheOtherAppsNoIsSaid()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            int changed = 0;
            api.PaidChanged += () => changed++;
            var got = new List<ServerReply>();
            Assert.That(ServerApi.APP == "unity" && ServerApi.OTHER_APP == "other_app", Is.True, "the field's value and the refusal's code");
            Assert.That(ServerApi.ErrText(ServerApi.OTHER_APP), Is.EqualTo(ServerApi.OTHER_APP_TEXT), "said in the game's words");
            GDict info = Dict("code", "777777", "name", "DUEL", "size", 1L, "fee", 30L, "rules", "", "public", true, "pw", false);
            foreach (object refusal in new object[] { Dict("ok", false, "err", "other_app"), Dict("error", "other_app") })
            {
                http.Sent.Clear();
                http.Answer(409, refusal);
                api.CreateChallenge(info, r => got.Add(r));
                Assert.That(http.Sent[0].Body, Is.EqualTo("{\"app\":\"unity\",\"code\":\"777777\",\"fee\":30,\"name\":\"DUEL\",\"public\":true,\"pw\":false,\"rules\":\"\",\"size\":1}"),
                    "the create's body: Godot's and the app");
                ServerReply c = got[got.Count - 1];
                Assert.That(!c.Ok && c.Err == ServerApi.OTHER_APP && c.Code == 409 && api.Paid.IsEmpty() && changed == 0, Is.True,
                    "the create refused for the app (" + GodotJson.Stringify(refusal) + "): " + c.Err);
            }
            GDict card = Dict("tid", "t5", "fee", 20L, "code", "555555", "host", "h", "size", 1L, "name", "DUEL");
            foreach (object refusal in new object[] { Dict("ok", false, "err", "other_app"), Dict("error", "other_app") })
            {
                http.Sent.Clear();
                http.Answer(409, refusal);
                api.JoinChallenge(card, r => got.Add(r));
                Assert.That(PathOf(http.Sent[0]).EndsWith("/v1/t/t5/join", StringComparison.Ordinal) && http.Sent[0].Body == "{\"app\":\"unity\"}", Is.True,
                    "the join's body: the app (Godot's {})");
                ServerReply j = got[got.Count - 1];
                Assert.That(!j.Ok && j.Err == ServerApi.OTHER_APP && j.Code == 409 && api.Paid.IsEmpty() && changed == 0, Is.True,
                    "the join refused for the app (" + GodotJson.Stringify(refusal) + "): " + j.Err);
            }
            var others = new List<object[]>
            {
                new object[] { 409, Dict("ok", false, "err", "full"), "full" },
                new object[] { 409, Dict("error", "other"), "net" },
                new object[] { 403, Dict("error", "other_app"), "net" },
            };
            foreach (object[] o in others)
            {
                http.Answer((int)o[0], o[1]);
                api.JoinChallenge(card, r => got.Add(r));
                ServerReply j = got[got.Count - 1];
                Assert.That(!j.Ok && j.Err == (string)o[2] && api.Paid.IsEmpty(), Is.True,
                    "another no (" + o[0] + " " + GodotJson.Stringify(o[1]) + ") is as before: " + j.Err);
            }
            http.Answer(200, Dict("ok", true, "coins", 80L));
            api.JoinChallenge(card, r => got.Add(r));
            Assert.That(got[got.Count - 1].Ok && GV.Str(api.Paid.Get("tid", "")) == "t5" && changed == 1, Is.True, "a join taken: the challenge is this phone's");
        }

        /// _win_team, its checks of win_team (ResultsScreen.paid_team: the ui lane's).
        [Test]
        public void WinTeam()
        {
            Assert.That(ServerApi.WinTeam(true, false, false, 0) == 0 && ServerApi.WinTeam(false, false, false, 0) == 1
                && ServerApi.WinTeam(true, false, false, 1) == 1 && ServerApi.WinTeam(false, false, false, 1) == 0, Is.True,
                "server: the side that won as this screen shows it (BLUE 0, ORANGE 1)");
            Assert.That(ServerApi.WinTeam(false, true, false, 0) == -1 && ServerApi.WinTeam(true, false, true, 1) == -1
                && ServerApi.WinTeam(true, false, false, -1) == -1, Is.True, "server: a draw, INVALID or no side: -1");
        }

        /// _outcome: the outcome line (outcome_line, page_line), report_result's /result, its lines (WAITING at once,
        /// the prize once settled, then this player's own prize), one report a match, LATER_LINE after the reads.
        [Test]
        public void Outcome()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            string me = cloud.MyId;
            GDict won = Dict("win_team", 1L, "prize_each", 40L, "winners", List(me, "q"));
            GDict lost = Dict("win_team", 0L, "prize_each", 40L, "winners", List("q"));
            Assert.That(ServerApi.OutcomeLine("done", won, "", me, 20) == "+40 DIAMONDS WON" && ServerApi.OutcomeLine("done", lost, "", me, 20) == "ENTRY LOST"
                && ServerApi.OutcomeLine("done", lost, "won", me, 20) == "+40 DIAMONDS WON" && ServerApi.OutcomeLine("done", won, "lost", "z", 20) == "ENTRY LOST",
                Is.True, "server: +N DIAMONDS WON (a prize goes to the WINNING wallet) / ENTRY LOST");
            Assert.That(ServerApi.OutcomeLine("refunded", new GDict(), "", me, 20) == "ENTRY FEE 20 REFUNDED"
                && ServerApi.OutcomeLine("done", Dict("win_team", -1L, "prize_each", 0L, "winners", List()), "", me, 20) == "ENTRY FEE 20 REFUNDED"
                && ServerApi.OutcomeLine("started", new GDict(), "refunded", me, 10) == "ENTRY FEE 10 REFUNDED", Is.True, "server: ENTRY FEE N REFUNDED");
            Assert.That(ServerApi.OutcomeLine("done", won, "won", me, 20, 41) == "+41 DIAMONDS WON" && ServerApi.OutcomeLine("done", won, "", me, 20, 0) == "+40 DIAMONDS WON",
                Is.True, "server: the prize this player won (me.prize: a share's leftover coins too)");
            GDict page = Dict("t", Dict("state", "done", "outcome", won), "players", List(), "me", Dict("st", "won", "team", 1L, "prize", 41L));
            Assert.That(ServerApi.PageLine(page, me, 20) == "+41 DIAMONDS WON"
                && ServerApi.PageLine(Dict("t", Dict("state", "started", "outcome", null), "me", null), me, 20) == ServerApi.WAITING_LINE
                && ServerApi.PageLine(Dict("t", Dict("state", "started"), "me", Dict("st", "refunded", "prize", 0L)), me, 20) == "ENTRY FEE 20 REFUNDED", Is.True,
                "server: GET /v1/t/<tid>'s line (left out of the roster at START: the fee back)");
            Assert.That(ServerApi.OutcomeLine("started", new GDict(), "paid", me, 20) == ServerApi.WAITING_LINE
                && ServerApi.OutcomeLine("", new GDict(), "", me, 20) == ServerApi.WAITING_LINE && ServerApi.WAITING_LINE == "WAITING FOR THE RESULT...", Is.True,
                "server: WAITING FOR THE RESULT... while it is not decided");
            api.Paid = Dict("tid", "t5", "fee", 20L, "role", "player", "code", "1", "started", true, "team", 1L);
            ItsRoomsMatch(api);
            var lines = new List<string>();
            http.Answer(200, Dict("ok", true, "settled", true, "outcome", won, "coins", 240L));
            api.ReportResult(1, false, x => lines.Add(x));
            object body = http.Sent.Count > 0 ? GodotJson.ParseString(http.Sent[0].Body) : null;
            Assert.That(PathOf(http.Sent[0]).EndsWith("/v1/t/t5/result", StringComparison.Ordinal) && body is GDict b && GV.Int(b["win_team"]) == 1
                && b.Get("cheat") is bool cheat && !cheat, Is.True, "server: /result carries the side that won and cheat");
            Assert.That(Lines(lines) == ServerApi.WAITING_LINE + " | +40 DIAMONDS WON" && api.Coins == 240 && !api.ResultDue(), Is.True,
                "server: the outcome line: WAITING at once, the prize once settled");
            Assert.That(http.Sent.Count == 2 && PathOf(http.Sent[1]).EndsWith("/v1/t/t5", StringComparison.Ordinal) && http.Sent[1].Method == "GET", Is.True,
                "server: a prize won: the challenge read once for this player's own prize");
            api.ReportResult(0, false, x => lines.Add(x));
            Assert.That(http.Sent.Count == 2 && lines.Count == 2, Is.True, "server: one report a match");
            lines.Clear();
            http.Sent.Clear();
            api.Paid = Dict("tid", "t6", "fee", 20L, "role", "player", "code", "1", "started", true, "team", 0L);
            ItsRoomsMatch(api);
            http.Answer(200, Dict("ok", true, "settled", true, "outcome", won, "coins", 240L));
            http.Answer(200, Merged(page, "ok", true));
            api.ReportResult(0, false, x => lines.Add(x));
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | +40 DIAMONDS WON | +41 DIAMONDS WON"),
                "server: then the line with this player's own prize (" + Lines(lines) + ")");
            lines.Clear();
            PhoneVotes.ReadOutcome(api, "t5", 20, me, 0, x => lines.Add(x));
            Assert.That(Lines(lines) == ServerApi.LATER_LINE && ServerApi.LATER_LINE.Contains("COINS PAGE"), Is.True,
                "server: the reads done, the line says the COINS page will show it");
        }

        /// _result_resend (not at the pin: Godot's fix of the same bug, in the same commit): a /result with no answer is
        /// sent again (RESULT_RESEND_S, then when the app comes back to the foreground), the same vote, one at a time,
        /// until a 200 or a refusal a re-send cannot change; the results' lines those of the first try.
        [Test]
        public void ResultResend()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            IReadOnlyList<double> gaps = PhoneVotes.RESULT_RESEND_S;
            long Gap(int i) => (long)(gaps[i] * 1000.0);
            api.Paid = Dict("tid", "r1", "fee", 20L, "role", "player", "code", "1", "started", true, "team", 1L);
            ItsRoomsMatch(api);
            var lines = new List<string>();
            api.ReportResult(1, false, x => lines.Add(x));
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]).EndsWith("/v1/t/r1/result", StringComparison.Ordinal) && !api.ResultDue()
                && Lines(lines) == ServerApi.WAITING_LINE + " | " + ServerApi.LATER_LINE, Is.True,
                "resend: the first /result has no answer: the results' lines as ever (" + Lines(lines) + ")");
            ServerApi.ResultVote r1 = api.ResultOut.TryGetValue("r1", out ServerApi.ResultVote kept) ? kept : null;
            Assert.That(r1 != null && r1.Tries == 1 && r1.At > clock.TicksMs, Is.True, "resend: the vote is kept, its next try RESULT_RESEND_S[0] later");
            api.ResendResults(clock.TicksMs + Gap(0) - 1000);
            Assert.That(http.Sent.Count, Is.EqualTo(1), "resend: not before its time");
            http.Answer(500, Dict("ok", false, "err", "server"));
            api.ResendResults(clock.TicksMs + Gap(0) + 1000);
            Assert.That(http.Sent.Count == 2 && PathOf(http.Sent[1]).EndsWith("/v1/t/r1/result", StringComparison.Ordinal) && http.Sent[1].Body == http.Sent[0].Body,
                Is.True, "resend: the same vote again once its time came (" + (http.Sent.Count > 1 ? http.Sent[1].Body : "") + ")");
            Assert.That(r1.Tries == 2 && r1.At > clock.TicksMs + Gap(0), Is.True, "resend: a 5xx: kept, the next try further off (RESULT_RESEND_S[1])");
            r1.At = 0;
            http.Answer(200, Dict("ok", true, "settled", false, "coins", 180L, "win_coins", 0L));
            api.Process(0.0);
            Assert.That(http.Sent.Count == 3 && !api.ResultOut.ContainsKey("r1") && api.Coins == 180 && lines.Count == 2, Is.True,
                "resend: _process sends it when its time comes; the server has it (200): no vote kept, its coins taken, no new line");
            api.ResendResults(clock.TicksMs + 3600 * 1000);
            api.FocusChanged(true);
            api.ResendResults(clock.TicksMs + 3600 * 1000);
            Assert.That(http.Sent.Count, Is.EqualTo(3), "resend: once the server has it, nothing more (later, or when the app comes back)");
            http.Sent.Clear();
            api.Paid = Dict("tid", "r2", "fee", 20L, "role", "host", "code", "2", "started", true, "team", 0L);
            ItsRoomsMatch(api);
            api.ReportResult(0, false, _ => { });
            for (int i = 0; i < gaps.Count; i++)
                api.ResendResults(clock.TicksMs + Gap(i) + 1000);
            api.ResendResults(clock.TicksMs + 3600 * 1000);
            Assert.That(http.Sent.Count == 1 + gaps.Count && api.ResultOut.TryGetValue("r2", out ServerApi.ResultVote r2) && r2.At == -1, Is.True,
                "resend: no answer to " + (1 + gaps.Count) + " tries: none more while the app stays (" + http.Sent.Count + " sent)");
            http.Answer(403, Dict("ok", false, "err", "player"));
            api.FocusChanged(true);
            api.ResendResults(clock.TicksMs);
            Assert.That(http.Sent.Count == 2 + gaps.Count && !api.ResultOut.ContainsKey("r2"), Is.True,
                "resend: the app back in the foreground: once more at once; a refusal no re-send changes (403 player) ends it");
            api.FocusChanged(true);
            api.ResendResults(clock.TicksMs + 3600 * 1000);
            Assert.That(http.Sent.Count, Is.EqualTo(2 + gaps.Count), "resend: ... and nothing after it");
            http.Sent.Clear();
            http.Hold = true;
            api.Paid = Dict("tid", "r3", "fee", 20L, "role", "player", "code", "3", "started", true, "team", 1L);
            ItsRoomsMatch(api);
            api.ReportResult(1, false, _ => { });
            api.FocusChanged(true);
            api.ResendResults(clock.TicksMs + 3600 * 1000);
            Assert.That(http.Sent.Count == 1 && http.Held.Count == 1, Is.True, "resend: one /result out at a time (a slow answer: none more meanwhile)");
            http.Answer(200, Dict("ok", true, "settled", false, "coins", 240L, "win_coins", 40L));
            http.Release();
            api.ResendResults(clock.TicksMs + 3600 * 1000);
            Assert.That(http.Sent.Count == 1 && api.ResultOut.Count == 0 && api.Coins == 240 && api.WinCoins == 40, Is.True,
                "resend: its answer a 200: done, its wallets taken");
            api.Paid = Dict("tid", "r4", "fee", 20L, "role", "player", "code", "4", "started", true, "team", 1L);
            ItsRoomsMatch(api);
            api.ReportResult(1, false, _ => { });
            Assert.That(api.ResultOut.ContainsKey("r4"), Is.True, "resend: a vote kept ..");
            api.Forget();
            api.ResendResults(clock.TicksMs + 3600 * 1000);
            Assert.That(api.ResultOut.Count == 0 && http.Sent.Count == 2, Is.True, "resend: .. DELETE MY DATA drops it (its key is gone)");
            http.Sent.Clear();
            api.Paid = Dict("tid", "r5", "fee", 20L, "role", "player", "code", "5", "started", true, "team", 1L);
            ItsRoomsMatch(api);
            api.ReportResult(1, false, _ => { });
            http.Hold = true;
            api.ResendResults(clock.TicksMs + Gap(0) + 1000);
            api.ResendResults(clock.TicksMs + 3600 * 1000);
            api.Process(0.0);
            Assert.That(http.Sent.Count == 2 && http.Held.Count == 1 && api.Queued == 0 && api.ResultOut.TryGetValue("r5", out ServerApi.ResultVote r5) && r5.Out,
                Is.True, "resend: a re-send out (a slow answer): none more meanwhile, however late (" + http.Sent.Count + " sent, " + api.Queued + " queued)");
            http.Answer(200, Dict("ok", true, "settled", false, "coins", 260L, "win_coins", 40L));
            http.Release();
            Assert.That(http.Sent.Count == 2 && api.ResultOut.Count == 0 && api.Coins == 260 && api.WinCoins == 40, Is.True,
                "resend: .. its answer a 200: done, its wallets taken, nothing sent after it (" + http.Sent.Count + " sent)");
        }

        /// The players on this phone's side of its paid challenge, this one too (PaidMates: the prize banner's share, not in Godot):
        /// from the room's seats until its START, then from the roster the host's START sent; none for another challenge.
        [Test]
        public void ThePlayersOfThisPhonesSideAreCounted()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            Assert.That(api.PaidMates, Is.EqualTo(0), "no challenge");
            cloud.RoomTid = "t7";
            api.Paid = Dict("tid", "t7", "role", "host", "code", "111111", "fee", 10L, "size", 2L, "started", false);
            GDict Member(string id, long team, long slot) => Dict("id", id, "team", team, "slot", slot);
            cloud.Group = Dict("members", List(Member(cloud.MyId, 0, 0)));
            api.FollowPaid();
            Assert.That(api.PaidMates, Is.EqualTo(0), "nobody to play against yet");
            cloud.Group = Dict("members", List(Member(cloud.MyId, 0, 0), Member("b", 1, 0), Member("c", 1, 1)));
            api.FollowPaid();
            Assert.That(api.PaidMates == 1 && GV.Int(api.Paid.Get("players", 0L)) == 3, Is.True, "alone against two");
            Assert.That(PrizeBannerRules.Numbers(api.Paid, api.PaidMates).Prize, Is.EqualTo(30));
            var members = List(Member(cloud.MyId, 1, 0), Member("b", 0, 0), Member("c", 1, 1), Member("d", 1, 2));
            cloud.Group = Dict("members", members);
            api.FollowPaid();
            Assert.That(api.PaidMates, Is.EqualTo(2), "on the other side now, whose third player has no place in a room of two a team");
            http.Answer(200, Dict("ok", true, "coins", 0L));
            api.StartChallenge(ServerApi.RosterFrom(members, 2));
            Assert.That(ServerApi.Flag(api.Paid, "started") && api.PaidMates == 2, Is.True, "as START sent it");
            Assert.That(PrizeBannerRules.Numbers(api.Paid, api.PaidMates).Prize, Is.EqualTo(15));
            cloud.Group = new GDict();
            api.FollowPaid();
            Assert.That(api.PaidMates, Is.EqualTo(2), "the room closes for its match: the prize stays");
            api.Paid = Dict("tid", "t8", "role", "player", "code", "222222", "fee", 10L, "size", 2L, "started", false);
            Assert.That(api.PaidMates, Is.EqualTo(0), "another challenge");
        }

        /// _follow_paid: before its START the paid challenge follows its room (follow_paid: /cancel or /leave once the
        /// room is gone; a player's side kept), the START that came keeps it (match_starting), the window's close calls
        /// it off, QUIT without one quits at once, paid_alive.
        [Test]
        public void FollowPaid()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            cloud.RoomTid = "t7";
            api.Paid = Dict("tid", "t7", "role", "host", "code", "111111", "fee", 10L, "size", 1L, "started", false);
            http.Answer(200, Dict("ok", true, "coins", 300L));
            api.FollowPaid();
            Assert.That(http.Sent.Count == 0 && !api.Paid.IsEmpty(), Is.True, "server: the host's paid room still open: nothing sent");
            cloud.RoomTid = "";
            api.FollowPaid();
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]).EndsWith("/v1/t/t7/cancel", StringComparison.Ordinal) && api.Paid.IsEmpty() && api.Coins == 300,
                Is.True, "server: the room closed before START: /cancel (every fee back)");
            http.Sent.Clear();
            cloud.JoinCode = "222222";               // (cloud._join = {"code": "222222"})
            cloud.JoinState = "in";
            cloud.Group = Dict("members", List(Dict("id", cloud.MyId, "team", 1L, "slot", 2L)));
            api.Paid = Dict("tid", "t8", "role", "player", "code", "222222", "fee", 10L, "size", 2L, "started", false);
            api.FollowPaid();
            Assert.That(http.Sent.Count == 0 && GV.Int(api.Paid.Get("team", -1L)) == 1, Is.True, "server: a player in the room: nothing sent, its side kept");
            cloud.JoinState = "wrong";
            http.Answer(200, Dict("ok", true, "coins", 310L));
            api.FollowPaid();
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]).EndsWith("/v1/t/t8/leave", StringComparison.Ordinal) && api.Paid.IsEmpty(), Is.True,
                "server: a join that ended: /leave (the fee back)");
            http.Sent.Clear();
            cloud.JoinCode = "333333";               // (cloud._join = {"code": "333333", "started": true})
            cloud.StartedCode = "333333";
            cloud.JoinState = "";
            api.Paid = Dict("tid", "t3", "role", "player", "code", "333333", "fee", 10L, "size", 1L, "started", false);
            api.FollowPaid();
            Assert.That(http.Sent.Count == 0 && !api.Paid.IsEmpty(), Is.True, "server: the room's START came (its host closed the room for the match): kept");
            api.MatchStarting(cloud);
            Assert.That(GV.Truthy(api.Paid.Get("started", false)), Is.True, "server: the match starts: the challenge is this match's");
            cloud.JoinCode = "";                     // (cloud._join = {})
            cloud.StartedCode = "";
            cloud.Group = new GDict();
            cloud.RoomTid = "t4";
            api.Paid = Dict("tid", "t4", "role", "host", "code", "444444", "fee", 5L, "size", 1L, "started", false);
            http.Answer(200, Dict("ok", true, "coins", 1L));
            api.CloseRequested();                    // (notification(NOTIFICATION_WM_CLOSE_REQUEST))
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]).EndsWith("/v1/t/t4/cancel", StringComparison.Ordinal), Is.True,
                "server: the window closes before START: /cancel");
            cloud.RoomTid = "";
            int quit = 0;
            api.Paid = new GDict();
            api.LeaveThen(() => quit++);
            Assert.That(quit, Is.EqualTo(1), "server: QUIT without a paid room quits at once");
            Assert.That(ServerApi.PaidAlive(Dict("role", "host", "tid", "a"), "a", "", "") && !ServerApi.PaidAlive(Dict("role", "host", "tid", "a"), "b", "", "")
                && ServerApi.PaidAlive(Dict("role", "player", "code", "1"), "", "1", "asking") && !ServerApi.PaidAlive(Dict("role", "player", "code", "1"), "", "2", "in")
                && !ServerApi.PaidAlive(new GDict(), "a", "1", "in"), Is.True,
                "server: a paid challenge follows its room (host: the tid; player: the ID and the join)");
        }

        /// _invites: when an invite may show (invite_shows), the invites taken once each (take_invites), the next one
        /// to show (next_invite: none while busy, a blocked host's and this phone's own dropped, off when muted). (Its
        /// checks of Game's settings, their migration and SettingsPanel: the data and ui lanes'.)
        [Test]
        public void Invites()
        {
            ServerApi api = RoomsApi();
            long now = clock.UnixMs;
            GDict card = Dict("tid", "t1", "host", "h1", "invited", now - 1000);
            Assert.That(ServerApi.InviteShows(card, "me", false, true, false, now), Is.True, "server: an invite shows");
            Assert.That(!ServerApi.InviteShows(card, "me", false, false, false, now), Is.True, "server: muted: no invite");
            Assert.That(!ServerApi.InviteShows(card, "me", true, true, false, now), Is.True, "server: a blocked host's: no invite");
            Assert.That(!ServerApi.InviteShows(card, "me", false, true, true, now), Is.True, "server: in a room, group, search or match: no invite");
            Assert.That(!ServerApi.InviteShows(card, "h1", false, true, false, now), Is.True, "server: never this phone's own");
            Assert.That(!ServerApi.InviteShows(Merged(card, "invited", now - ServerApi.INVITE_TTL_MS - 1), "me", false, true, false, now)
                && ServerApi.InviteShows(Merged(card, "invited", 0L), "me", false, true, false, now), Is.True, "server: an invite older than INVITE_TTL_MS: none");
            Golden.NeedCards(names);                 // (take_invites: clean_card)
            string hostOk = new string('c', 32);
            string hostBlocked = new string('d', 32);
            GDict raw = Dict("tid", "i1", "host", hostOk, "host_name", "CARL", "name", "ROOM", "code", "121212", "fee", 10L, "size", 1L, "invited", now);
            api.TakeInvites(List(raw, raw, Merged(raw, "tid", "i2", "host", hostBlocked), Merged(raw, "tid", "i3", "host", cloud.MyId), Merged(raw, "tid", "i4", "fee", 0L)));
            Assert.That(api.Invites.Count, Is.EqualTo(3), "server: invites taken once each, well-formed only");
            api.TakeInvites(List(raw));
            Assert.That(api.Invites.Count, Is.EqualTo(3), "server: an invite shown before never comes back");
            Golden.NeedBlocked(names);               // (next_invite: Game.is_blocked)
            names.Settings["paid_invites"] = true;
            names.Profile["blocked"] = List(Dict("id", hostBlocked, "name", "DAN", "t", 0L));
            GDict got = api.NextInvite(true);
            Assert.That(got.IsEmpty() && api.Invites.Count == 1 && GV.Str(((GDict)api.Invites[0])["tid"]) == "i1", Is.True,
                "server: busy: none shows; a blocked host's and this phone's own are dropped");
            got = api.NextInvite(false);
            Assert.That(GV.Str(got.Get("tid", "")) == "i1" && api.Invites.Count == 0, Is.True, "server: free: the invite shows, one at a time");
            api.TakeInvites(List(Merged(raw, "tid", "i5")));
            names.Settings["paid_invites"] = false;
            got = api.NextInvite(false);
            Assert.That(got.IsEmpty() && api.Invites.Count == 0, Is.True, "server: PAID CHALLENGE INVITES off (MUTE): none shows");
        }

        // ------------------------------------------------------------------ this port's own

        /// leave_then in the app's frame loop (Godot's tests' client is in no tree, where its timer cannot be made):
        /// the challenge is called off first, QUIT comes when /leave is answered or QUIT_WAIT_S later, whichever is
        /// first, and only once.
        [Test]
        public void LeaveThenWaitsForTheCallOffAtMostQuitWait()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.Paid = Dict("tid", "t2", "role", "player", "code", "2", "fee", 5L, "size", 1L, "started", false);
            http.Hold = true;                        // (a slow network: /leave not answered yet)
            int quit = 0;
            api.LeaveThen(() => quit++);
            Assert.That(quit == 0 && http.Sent.Count == 1 && PathOf(http.Sent[0]).EndsWith("/v1/t/t2/leave", StringComparison.Ordinal) && api.Paid.IsEmpty(), Is.True,
                "leave_then: the challenge called off first (/leave), QUIT waits for it");
            for (int i = 0; i < 3; i++)
                api.Process(0.5);                    // (a timer counts a frame's time at its end: the next Process; 1.0 s here)
            Assert.That(quit, Is.EqualTo(0), "leave_then: 1.0 s later, no answer yet: still waiting");
            api.Process(0.5);
            Assert.That(quit, Is.EqualTo(1), "leave_then: QUIT_WAIT_S later: QUIT without the answer");
            http.Answer(200, Dict("ok", true, "coins", 5L));
            http.Release();
            Assert.That(quit == 1 && api.Coins == 5, Is.True, "leave_then: the answer after it: its coins taken, no second QUIT");
            api.Paid = Dict("tid", "t3", "role", "host", "code", "3", "fee", 5L, "size", 1L, "started", false);
            http.Answer(200, Dict("ok", true, "coins", 10L));
            api.LeaveThen(() => quit++);
            Assert.That(quit == 2 && PathOf(http.Sent[1]).EndsWith("/v1/t/t3/cancel", StringComparison.Ordinal), Is.True,
                "leave_then: /cancel answered at once: QUIT at once");
            for (int i = 0; i < 4; i++)
                api.Process(1.0);
            Assert.That(quit, Is.EqualTo(2), "leave_then: and its timer later: no second QUIT");
        }

        /// _read_outcome in the app's frame loop: a result not decided at /result is read again RESULT_GAP_S apart, at
        /// most RESULT_TRIES times, the line once the server decided it, else LATER_LINE after the last read.
        [Test]
        public void ReadOutcomeReadsAgainInTheFrameLoop()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.InTree = true;
            string me = cloud.MyId;
            GDict open = Dict("ok", true, "t", Dict("state", "started"), "me", Dict("st", "in", "prize", 0L));
            api.Paid = Dict("tid", "t5", "fee", 20L, "role", "player", "code", "1", "started", true, "team", 1L);
            ItsRoomsMatch(api);
            http.Answer(200, Dict("ok", true, "settled", false, "coins", 200L));
            for (int i = 0; i < ServerApi.RESULT_TRIES; i++)
                http.Answer(200, open);
            var lines = new List<string>();
            api.ReportResult(1, false, x => lines.Add(x));
            Assert.That(Lines(lines) == ServerApi.WAITING_LINE && http.Sent.Count == 1, Is.True, "read_outcome: WAITING at once; not decided at /result");
            for (int i = 0; i < 5; i++)
                api.Process(1.0);
            Assert.That(http.Sent.Count, Is.EqualTo(1), "read_outcome: nothing read before RESULT_GAP_S");
            api.Process(1.0);
            Assert.That(http.Sent.Count == 2 && http.Sent[1].Method == "GET" && PathOf(http.Sent[1]).EndsWith("/v1/t/t5", StringComparison.Ordinal), Is.True,
                "read_outcome: GET /v1/t/<tid> RESULT_GAP_S later");
            for (int i = 0; i < 100; i++)
                api.Process(1.0);
            Assert.That(http.Sent.Count == 1 + ServerApi.RESULT_TRIES && Lines(lines) == ServerApi.WAITING_LINE + " | " + ServerApi.LATER_LINE, Is.True,
                "read_outcome: RESULT_TRIES reads, then LATER_LINE (" + Lines(lines) + ")");
            lines.Clear();
            http.Clear();
            api.Paid = Dict("tid", "t6", "fee", 20L, "role", "player", "code", "1", "started", true, "team", 0L);
            ItsRoomsMatch(api);
            http.Answer(200, Dict("ok", true, "settled", false, "coins", 200L));
            http.Answer(200, open);
            http.Answer(200, Dict("ok", true, "t", Dict("state", "done", "outcome", Dict("win_team", 1L, "prize_each", 40L, "winners", List("q"))),
                "me", Dict("st", "lost", "prize", 0L)));
            api.ReportResult(0, false, x => lines.Add(x));
            for (int i = 0; i < 100; i++)
                api.Process(1.0);
            Assert.That(http.Sent.Count == 3 && Lines(lines) == ServerApi.WAITING_LINE + " | ENTRY LOST", Is.True,
                "read_outcome: the line once a read says it, no read after it (" + Lines(lines) + ")");
        }

        /// _forget_played by the scene (Godot: current_scene's instance id; here CurrentSceneId, which App sets): a
        /// started challenge is kept while the lobby it started in still shows and through its match, forgotten when a
        /// lobby shows again after it.
        [Test]
        public void PlayedChallengeForgottenWhenALobbyShowsAgain()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.InTree = true;
            long scene = 41;
            bool lobby = true;
            api.CurrentSceneId = () => scene;
            api.ShownForTests = () => lobby;
            int changed = 0;
            api.PaidChanged += () => changed++;
            cloud.RoomTid = "t9";
            api.Paid = Dict("tid", "t9", "role", "host", "code", "9", "fee", 5L, "size", 1L, "started", false);
            api.MatchStarting(cloud);
            Assert.That(GV.Truthy(api.Paid.Get("started", false)) && GV.Int(api.Paid["lobby"]) == 41 && api.BeatT == ServerApi.BEAT_S && changed == 1, Is.True,
                "forget_played: started in the lobby's scene (its id kept), the beats from BEAT_S on");
            api.FollowPaid();
            Assert.That(!api.Paid.IsEmpty(), Is.True, "forget_played: that lobby still on screen (the match on its way): kept");
            lobby = false;
            scene = 42;
            api.FollowPaid();
            Assert.That(!api.Paid.IsEmpty() && api.ResultDue(), Is.True, "forget_played: the match's scene: kept (its result is due)");
            lobby = true;
            scene = 43;
            api.FollowPaid();
            Assert.That(api.Paid.IsEmpty() && changed == 2, Is.True, "forget_played: a lobby again after the match: forgotten, paid_changed");
            api.InTree = false;
            cloud.RoomTid = "t8";
            api.Paid = Dict("tid", "t8", "role", "host", "code", "8", "fee", 5L, "size", 1L, "started", false);
            api.MatchStarting(cloud);
            Assert.That(GV.Int(api.Paid["lobby"]), Is.EqualTo(0L), "forget_played: a client in no tree keeps lobby 0 (Godot's)");
        }

        /// The values Godot stops on with a script error (String() of a non-text, int() of null, a list or a
        /// dictionary): here the item is unreadable and left out, or its default is read, and the log says so once
        /// (Tools/ported_from/server.txt: "Godot bug, not ported").
        [Test]
        public void ValuesGodotStopsOn()
        {
            using var env = new ServerUrlEnv(TestServer);
            List<object> members = List(Dict("id", 5L, "team", 0L, "slot", 0L), Dict("id", "a", "team", null, "slot", 1L), Dict("id", "b", "team", 0L, "slot", List()),
                Dict("id", "c", "team", 1L, "slot", 3L, "name", 7L), Dict("id", "c", "team", 0L, "slot", 2L, "name", "SEE"), Dict("id", "d", "team", Dict(), "slot", 4L));
            Assert.That(Same(ServerApi.RosterFrom(members, 2), List(Dict("id", "c", "team", 0L), Dict("id", "c", "team", 1L))), Is.True,
                "odd: a member whose id, side or place cannot be read is not seated");
            Assert.That(ServerApi.TeamOf(members, "a") == -1 && ServerApi.TeamOf(members, "c") == 1 && ServerApi.TeamOf(members, "d") == -1, Is.True,
                "odd: team_of skips a member whose side cannot be read");
            Assert.That(ServerApi.UnpaidNames(List("c", 5L, "a"), members), Is.EqualTo("SEE, PLAYER"), "odd: unpaid_names: an id that is not a text is left out, a name that is not one is not read");
            Assert.That(!ServerApi.PaidAlive(Dict("role", 1L, "tid", "a"), "a", "", "") && !ServerApi.PaidAlive(Dict("role", "host", "tid", 5L), "5", "", "")
                && !ServerApi.PaidAlive(Dict("role", "player", "code", 1L), "", "1", "in"), Is.True, "odd: paid_alive: a value that is not a text is no match");
            Assert.That(!ServerApi.BeatEnds(true, Dict("state", 5L), "") && !ServerApi.BeatEnds(true, null, ""), Is.True,
                "odd: a /beat answer whose state is not a text: the beats go on (its default, \"started\")");
            Assert.That(ServerApi.OutcomeLine("done", Dict("win_team", null, "prize_each", 40L, "winners", List("me")), "", "me", 20) == "+40 DIAMONDS WON"
                && ServerApi.OutcomeLine("done", Dict("win_team", 1L, "prize_each", List(), "winners", List("me")), "", "me", 20) == "+0 DIAMONDS WON"
                && ServerApi.PageLine(Dict("t", Dict("state", 5L), "me", Dict("st", List(), "prize", Dict())), "me", 20) == ServerApi.WAITING_LINE, Is.True,
                "odd: outcome_line and page_line: a side that cannot be read is no refund, a number that cannot be read its default, a text \"\"");
            Assert.That(!ServerApi.InviteShows(Dict("host", "h", "invited", null), "me", false, true, false, 5) && !ServerApi.InviteShows(Dict("host", 5L), "me", false, true, false, 5),
                Is.True, "odd: an invite whose host or time cannot be read never shows");
            ServerApi api = Api();
            http.Answer(200, Dict("ok", true, "coins", 5L));
            api.JoinChallenge(Dict("tid", "t1", "fee", List(), "code", 5L, "host", "h", "size", null, "name", "N"));
            Assert.That(GV.Str(api.Paid["code"]) == "" && GV.Int(api.Paid["fee"]) == 0 && GV.Int(api.Paid["size"]) == 1
                && log.Lines.FindAll(l => l.Contains("join_challenge")).Count == 1, Is.True, "odd: a joined card's value that cannot be read: its default, said once");
            http.Answer(200, Dict("ok", true, "coins", 5L));
            api.JoinChallenge(Dict("tid", "t1", "fee", List()));
            Assert.That(log.Lines.FindAll(l => l.Contains("join_challenge")).Count, Is.EqualTo(1), "odd: ... once only");
            api.Paid = new GDict();
            api.Cloud = cloud;
            cloud.RoomTid = "t7";
            cloud.Group = Dict("members", "x");
            api.Paid = Dict("tid", "t7", "role", "host", "code", "7", "fee", 5L, "size", 1L, "started", false);
            api.FollowPaid();
            api.FollowPaid();
            Assert.That(!api.Paid.Has("team") && !api.Paid.Has("players") && http.Sent.Count == 2
                && log.Lines.FindAll(l => l.Contains("members")).Count == 1, Is.True, "odd: a room's members that are not a list: none seated, said once");
            http.Answer(200, Dict("ok", true, "settled", "yes", "outcome", Dict("win_team", 0L, "prize_each", 9L, "winners", List(cloud.MyId)), "coins", 9L));
            api.Paid = Dict("tid", "t5", "fee", 20L, "role", "player", "code", "1", "started", true, "team", 0L);
            ItsRoomsMatch(api);
            var lines = new List<string>();
            api.ReportResult(0, false, x => lines.Add(x));
            Assert.That(Lines(lines) == ServerApi.WAITING_LINE + " | " + ServerApi.LATER_LINE && api.Coins == 9 && api.WinCoins == 0
                && log.Lines.FindAll(l => l.Contains("settled")).Count == 1, Is.True,
                "odd: a /result \"settled\" that is not a bool or a number: not settled (its coins not a prize), said once (" + Lines(lines) + ")");
        }

        /// The invite cards Godot stops on (clean_card's: STEP 2c) are left out of the invites, said once.
        [Test]
        public void InviteCardsGodotStopsOn()
        {
            ServerApi api = RoomsApi();
            Golden.NeedCards(names);
            int changed = 0;
            api.InvitesChanged += () => changed++;
            api.TakeInvites(List(Dict("tid", "i1", "host", "h", "code", "1", "fee", 5L, "size", 1L, "invited", Dict()), Dict("tid", "i2", "host", "h", "code", "1", "fee", 5L, "size", List())));
            api.TakeInvites(List(Dict("tid", "i3", "host", "h", "code", "1", "fee", 5L, "size", 1L, "paid", null)));
            Assert.That(api.Invites.Count == 0 && changed == 0 && log.Lines.FindAll(l => l.Contains("invite")).Count == 1, Is.True,
                "odd: an invite card Godot stops on: left out, said once");
            api.TakeInvites(List(Dict("tid", "i1", "host", "h", "code", "1", "fee", 5L, "size", 1L, "invited", 0L)));
            Assert.That(api.Invites.Count == 1 && changed == 1, Is.True, "odd: the card well-formed later is taken (an odd one is not marked shown)");
        }

        /// The result path is the IPaidResult's (REFEREE: a match server may decide it instead of the phones' votes):
        /// ServerApi's result_due and report_result ask it, nothing else.
        [Test]
        public void ResultGoesThroughIPaidResult()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            Assert.That(api.PaidResult, Is.InstanceOf<PhoneVotes>(), "result: Godot's way (the phones' votes) by default");
            var referee = new FakeReferee();
            api.PaidResult = referee;
            api.Paid = Dict("tid", "t5", "fee", 20L, "role", "player", "code", "1", "started", true, "team", 1L);
            ItsRoomsMatch(api);
            referee.Due = false;
            Assert.That(api.ResultDue(), Is.False, "result: result_due is the IPaidResult's");
            referee.Due = true;
            var lines = new List<string>();
            api.ReportResult(1, true, x => lines.Add(x));
            Assert.That(api.ResultDue() && referee.Reports == "1 True" && http.Sent.Count == 0 && Lines(lines) == "REFEREE LINE", Is.True,
                "result: report_result is the IPaidResult's: nothing of Godot's vote is sent");
            Assert.Throws<ArgumentNullException>(() => api.PaidResult = null, "result: an IPaidResult always");
        }

        /// An IPaidResult that decides nothing (ResultGoesThroughIPaidResult).
        sealed class FakeReferee : IPaidResult
        {
            public bool Due;
            public string Reports = "";
            public bool ResultDue(GDict paid) => Due;

            public void ReportResult(ServerApi api, long win, bool cheat, Action<string> onLine)
            {
                Reports += win.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + (cheat ? "True" : "False");
                onLine("REFEREE LINE");
            }
        }

        // ------------------------------------------------------------------ G1, the paid guard (not at the pin)

        /// The POSTs of /v1/t/<tid>/`what` sent so far.
        int Posts(string tid, string what)
        {
            int n = 0;
            foreach (HttpReq r in http.Sent)
            {
                if (r.Method == "POST" && PathOf(r).EndsWith("/v1/t/" + tid + "/" + what, StringComparison.Ordinal))
                    n++;
            }
            return n;
        }

        /// G1's host: challenge `tid` of its room (a 1 vs 1: the host and p2 seated), its /start answered ok with the
        /// seated players (the room page's roster).
        ServerApi StartedHost(string tid)
        {
            ServerApi api = Api();
            cloud.RoomTid = tid;
            cloud.Group = Dict("members", List(Dict("id", "h", "team", 0L, "slot", 0L), Dict("id", "p2", "team", 1L, "slot", 2L)));
            api.Paid = Dict("tid", tid, "role", "host", "fee", 10L, "code", "111111", "size", 1L, "started", false, "team", 0L);
            http.Answer(200, Dict("ok", true, "pot", 20L));
            api.StartChallenge(ServerApi.RosterFrom((List<object>)cloud.Group["members"], 1));
            http.Clear();
            return api;
        }

        /// A paid challenge started (its /start answered) whose room match never started: no TRAINING while it is this phone's
        /// (LocalMatchWhy); its room gone it is let go, and a TRAINING match then is not its match: no /beat, no /result, nothing due.
        [Test]
        public void G1_TrainingAfterAStartedChallengeIsNotItsMatch()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = StartedHost("t9");
            Assert.That(ServerApi.Flag(api.Paid, "started") && !api.PaidBound && api.PaidStartedUnbound() && !api.ResultDue(), Is.True,
                "G1: START taken, no match bound: nothing due yet");
            cloud.RoomTid = "";                                  // (the room's start failed and it closed: the lobby)
            Assert.That(api.LocalMatchWhy(), Is.EqualTo(ServerApi.PAID_WAIT_TEXT), "G1: started and not over: no other match starts");
            api.Process(ServerApi.BEAT_S + 1.0);                 // (the TRAINING match runs, off the lobby)
            api.Process(ServerApi.BEAT_S + 1.0);
            var lines = new List<string>();
            api.ReportResult(0, false, x => lines.Add(x));       // (its results screen)
            Assert.That(http.Sent.Count == 0 && lines.Count == 0 && !api.ResultDue(), Is.True, "G1: TRAINING beats and reports nothing of the challenge");
            Assert.That(api.Paid.IsEmpty(), Is.True, "G1: a challenge whose room is gone without its match is let go (Godot's _forget_unplayed): the server gives the fees back");
            Assert.That(api.LocalMatchWhy(), Is.EqualTo(""), "G1: let go: any match may start");
        }

        /// The relay match of the challenge's own room: bound at its start, beats, exactly one /result; reported: unbound.
        [Test]
        public void G1_TheRoomsOwnMatchBeatsAndReportsOnce()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            cloud.RoomTid = "t9";
            api.Paid = Dict("tid", "t9", "role", "host", "fee", 10L, "code", "111111", "size", 1L, "started", false, "team", 0L);
            api.MatchStarting(cloud);
            Assert.That(api.PaidBound && api.PaidMatchNow() && api.ResultDue() && !api.PaidStartedUnbound(), Is.True, "G1: its room's match: bound, its result due");
            Assert.That(api.LocalMatchWhy(), Is.EqualTo(ServerApi.PAID_WAIT_TEXT), "G1: its match is on: no other one");
            api.Process(ServerApi.BEAT_S + 0.5);
            Assert.That(Posts("t9", "beat"), Is.EqualTo(1), "G1: its match beats");
            http.Answer(200, Dict("ok", true, "settled", true, "outcome", Dict("win_team", -1L, "refund", true)));
            api.ReportResult(0, false, null);
            api.ReportResult(0, false, null);
            Assert.That(Posts("t9", "result"), Is.EqualTo(1), "G1: one /result");
            Assert.That(!api.PaidBound && !api.ResultDue() && api.LocalMatchWhy() == "", Is.True, "G1: reported: unbound, nothing more due or said");
        }

        /// A match of another room (or none of a room) while the challenge is started: never bound, nothing reported.
        [Test]
        public void G1_AnotherRoomsMatchIsNeverBound()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = StartedHost("t9");
            cloud.RoomTid = "";
            cloud.JoinCode = "999999";                           // (this phone joined another room, whose match starts)
            cloud.JoinState = "in";
            cloud.StartedCode = "999999";
            api.MatchStarting(cloud);
            Assert.That(!api.PaidBound && !api.ResultDue() && api.PaidStartedUnbound(), Is.True, "G1: another room's match: not the challenge's");
            api.Process(ServerApi.BEAT_S + 1.0);
            api.ReportResult(1, false, null);
            Assert.That(http.Sent.Count, Is.EqualTo(0), "G1: no /beat, no /result for it");
            cloud.JoinCode = "";
            cloud.JoinState = "";
            cloud.StartedCode = "";
            cloud.RoomTid = "t2";                                // (a room of its own with another challenge's tid)
            api.MatchStarting(cloud);
            Assert.That(api.PaidBound, Is.False, "G1: a room hosted under another tid: not bound either");
        }

        /// The host's /start answered, its room start refused, START again: RoomPaid is none once started, RoomPaidAgain the
        /// challenge (RoomsFlow.Start sends /start again), and the match that then starts is bound, the challenge not marked
        /// started a second time.
        [Test]
        public void G1_StartAgainBindsTheMatchThatThenStarts()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = StartedHost("t9");
            int changed = 0;
            api.PaidChanged += () => changed++;
            long startedMs = GV.Int(api.Paid["started_ms"]);
            clock.TicksMs += 5000;
            Assert.That(api.RoomPaid(cloud).IsEmpty() && api.PaidStartedUnbound() && !api.RoomPaidAgain(cloud).IsEmpty(), Is.True, "G1: started, no match yet: START sends /start again");
            api.MatchStarting(cloud);
            Assert.That(api.PaidBound && api.ResultDue() && changed == 0 && GV.Int(api.Paid["started_ms"]) == startedMs && http.Sent.Count == 0, Is.True,
                "G1: its match starts: bound, started_ms kept (the beats' MATCH_MAX_MS counts from the first START)");
        }

        /// The referee's match (G1 C1: not Cloud.InSession()): bound while joined, still bound once the ticket client left
        /// the room; one GET, no POST; reported: unbound, no notice.
        [Test]
        public void G1_TheRefereesMatchStaysBoundAfterTheRoomIsLeft()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.PaidResult = new RefereeResult();
            RefereeMatchStarts(api, "t5");
            Assert.That(!cloud.InSession() && cloud.JoiningCode() == "" && api.PaidMatchNow() && api.ResultDue(), Is.True,
                "G1: no relay session, the room left: still the challenge's match");
            api.Process(1.0);
            Assert.That(api.PaidMatchNow(), Is.True, "G1: the frames after it keep it bound (FollowPaid unbinds nothing)");
            http.Clear();
            http.Answer(200, Dict("ok", true, "t", Dict("state", "refunded", "outcome", Dict("win_team", -1L)), "me", Dict("st", "refunded", "prize", 0L)));
            api.ReportResult(0, false, null);
            int gets = 0, posts = 0;
            foreach (HttpReq r in http.Sent)
            {
                if (r.Method == "GET")
                    gets++;
                else
                    posts++;
            }
            Assert.That(gets == 1 && posts == 0, Is.True, "G1: the referee reads once and votes never");
            Assert.That(!api.PaidBound && !api.ResultDue() && api.LocalMatchWhy() == "", Is.True, "G1: reported: unbound, any match may start");
        }

        /// The match bound to the challenge is over or never came (RoomsHooks.EndMatch, Lobby.Ready: UnbindPaid): no more
        /// /beat, no result; a LAN match (LocalMatch) is never the challenge's.
        [Test]
        public void G1_UnboundOrLocalMatchesBeatAndReportNothing()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            cloud.RoomTid = "t9";
            api.Paid = Dict("tid", "t9", "role", "host", "fee", 10L, "code", "111111", "size", 1L, "started", false, "team", 0L);
            api.MatchStarting(cloud);
            api.UnbindPaid();
            api.Process(ServerApi.BEAT_S + 1.0);
            api.ReportResult(0, false, null);
            Assert.That(http.Sent.Count == 0 && !api.ResultDue() && api.PaidStartedUnbound(), Is.True, "G1: unbound: no /beat, no /result");
            bool lan = true;
            api.LocalMatch = () => lan;
            api.MatchStarting(cloud);
            Assert.That(api.PaidBound && !api.PaidMatchNow() && !api.ResultDue(), Is.True, "G1: a LAN match on now: never the paid one");
            api.Process(ServerApi.BEAT_S + 1.0);
            api.ReportResult(0, false, null);
            Assert.That(http.Sent.Count, Is.EqualTo(0), "G1: a LAN match beats and reports nothing");
            lan = false;
            Assert.That(api.PaidMatchNow() && api.ResultDue(), Is.True, "G1: the LAN match over, the room's match bound: due again");
        }

        /// local_match_why (Godot's tests/paid_guard_unit.gd): a match against bots starts only while no paid challenge holds this
        /// phone; said every time it is asked. Another challenge has no match bound to it.
        [Test]
        public void G1_NoBotMatchWhileAPaidRoomHoldsThePhone()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            Assert.That(api.LocalMatchWhy(), Is.EqualTo(""), "no paid challenge: any match may start");
            api.Paid = Dict("tid", "t9", "role", "player", "code", "111111", "fee", 10L, "size", 1L, "started", false);
            Assert.That(api.LocalMatchWhy(), Is.EqualTo("YOU ARE IN A PAID ROOM: LEAVE IT FIRST."), "seated in a paid room before its START");
            api.Paid["started"] = true;
            Assert.That(api.LocalMatchWhy(), Is.EqualTo("YOUR PAID MATCH HAS NOT STARTED: TAP START IN THE ROOM AGAIN, OR LEAVE THE ROOM. "
                + "IF NOBODY PLAYS IT, EVERY ENTRY FEE COMES BACK BY ITSELF."), "its START went, its result due: the paid match comes first");
            Assert.That(api.LocalMatchWhy(), Is.EqualTo(ServerApi.PAID_WAIT_TEXT), "asked again: said again");
            api.Paid["reported"] = true;
            Assert.That(api.LocalMatchWhy(), Is.EqualTo(""), "its result sent: any match may start");
            Assert.That(ServerApi.PAID_MATCH_TITLE, Is.EqualTo("PAID MATCH"));
            api.PaidBound = true;
            api.Paid = Dict("tid", "t10", "role", "player", "code", "222222", "fee", 10L, "size", 1L, "started", true);
            Assert.That(api.PaidBound, Is.False, "another challenge: no match is bound to it");
            Assert.That(api.LocalMatchWhy(), Is.EqualTo(ServerApi.PAID_WAIT_TEXT));
        }

#if !UNITY_5_3_OR_NEWER
        /// The paid challenge's code that runs every frame (Process: follow_paid, _forget_played, _beat; the lobby's
        /// room_paid, next_invite and the prize banner's result_due) allocates nothing once it has nothing new to do
        /// (PLAN 2.9). (dotnet only: Unity's Mono counts a thread's allocations otherwise.)
        [Test]
        public void FrameCodeAllocatesNothing()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = RoomsApi();
            cloud.JoinCode = "222222";
            cloud.JoinState = "in";
            cloud.Group = Dict("members", List(Dict("id", cloud.MyId, "team", 1L, "slot", 2L), Dict("id", "h", "team", 0L, "slot", 0L)));
            api.Paid = Dict("tid", "t8", "role", "player", "code", "222222", "fee", 10L, "size", 2L, "started", false);
            void Frame()
            {
                api.Process(0.016);
                api.RoomPaid(cloud);
                api.ResultDue();
            }
            for (int i = 0; i < 50; i++)
                Frame();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                Frame();
            long lobbyBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            cloud.StartedCode = "222222";
            api.MatchStarting(cloud);
            for (int i = 0; i < 50; i++)
                Frame();
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                Frame();
            long matchBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(lobbyBytes == 0 && matchBytes == 0 && !api.Paid.IsEmpty() && api.ResultDue() && http.Sent.Count == 0, Is.True,
                "frame: follow_paid, room_paid, _beat and result_due allocate nothing (" + GV.Str(lobbyBytes) + ", " + GV.Str(matchBytes) + " bytes)");
            api.ReportResult(1, false, null);        // (no answer: its vote kept for its next try, ResultOut)
            for (int i = 0; i < 50; i++)
                Frame();
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                Frame();
            long keptBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(keptBytes == 0 && api.ResultOut.Count == 1 && http.Sent.Count == 1, Is.True,
                "frame: a paid result kept until its next try (ResendResults) allocates nothing (" + GV.Str(keptBytes) + " bytes)");
            Golden.NeedCards(names);
            Golden.NeedBlocked(names);
            api.TakeInvites(List(Dict("tid", "i1", "host", "h", "host_name", "H", "name", "R", "code", "1", "fee", 5L, "size", 1L, "invited", clock.UnixMs)));
            for (int i = 0; i < 50; i++)
            {
                api.NextInvite(true);
                names.IsBlocked("h");
            }
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                api.NextInvite(true);
            long inviteBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                names.IsBlocked("h");                // (Game.is_blocked, next_invite's call of it for its one card: the data lane's)
            long blockedBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(inviteBytes - blockedBytes == 0 && api.Invites.Count == 1, Is.True,
                "frame: next_invite while busy allocates nothing but what GameState.IsBlocked does (" + GV.Str(inviteBytes) + " - " + GV.Str(blockedBytes) + " bytes)");
        }
#endif
    }
}
