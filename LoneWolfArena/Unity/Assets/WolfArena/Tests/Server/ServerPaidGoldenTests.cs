using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// STEP 2d against Godot's own answers (Goldens/Server/paid.json, made by make_paid.gd from scripts/server_api.gd
    /// at the pin with Godot 4.7.2): roster_from, unpaid_names, team_of, paid_alive, beat_ends, win_team, outcome_line,
    /// page_line and invite_shows on their inputs (odd ones too), and the paid challenge's calls scenario by scenario
    /// (create_challenge, join_challenge, start_challenge, invite_all, drop_paid, the window's close, leave_then,
    /// report_result, _beat, follow_paid, match_starting, room_paid, take_invites, next_invite): step by step what was
    /// set (paid, the coins, the server's active challenge, the room as ICloudLink gives it, the beat's timer, the
    /// invites' settings), the answers, the requests sent (method, path, signed or not, body), what done / on_line /
    /// quit got and what the call returned, and the client after it (paid, the coins, active_tid, result_due, the
    /// invites, _beat_t, the calls waiting, how often paid_changed, coins_changed and invites_changed came). The
    /// inputs Godot stops on with a script error are not in paid.json (ServerUnitTests.Paid.cs: here their item is
    /// unreadable, said once). Godot's client there is in no tree, as here (InTree false): _mark_started's lobby is 0,
    /// _read_outcome says LATER_LINE at once. G1, the paid guard, is not at the pin (Tools/ported_from/server.txt): a
    /// scenario's started challenge plays its own room's match (bound here as MatchStarting binds it), the pin's
    /// result_due is the IPaidResult's, and ResultDue() is that while the match is the challenge's (PaidMatchNow).
    /// </summary>
    [Category("Golden")]
    public class ServerPaidGoldenTests
    {
        const string GOLDEN = "paid.json";
        const string TestServer = "http://127.0.0.1:47841";

        static List<object> Cases(string key) => Golden.List(GOLDEN, key);

        /// The id of the goldens' TEST key (make_paid.gd's Cloud).
        static string Me => Golden.Str(Golden.Load(GOLDEN)["me"]);

        static GameState Names() => new GameState(new MemoryFiles(), new TestClock(), null, new TestLog());

        /// A golden value as the game holds it (an object a GDict, an array a List; a whole number stays a long, as the
        /// Godot script's own literals were ints, another number a double).
        static object Godot(object v)
        {
            if (v is Dictionary<string, object> d)
            {
                var g = new GDict();
                foreach (KeyValuePair<string, object> e in d)
                    g[e.Key] = Godot(e.Value);
                return g;
            }
            if (v is List<object> list)
            {
                var a = new List<object>(list.Count);
                foreach (object x in list)
                    a.Add(Godot(x));
                return a;
            }
            return v;
        }

        /// A golden number as a double (JSON.stringify writes a whole float "30.0": a double here; an int a long).
        static double Num(object v) => v is long l ? l : (double)v;

        [Test]
        public void ConstantsAreGodots()
        {
            var c = Golden.Obj(Golden.Load(GOLDEN)["consts"]);
            Assert.That(Num(c["BEAT_S"]), Is.EqualTo(ServerApi.BEAT_S), "BEAT_S");
            Assert.That(Golden.Long(c["MATCH_MAX_MS"]), Is.EqualTo(ServerApi.MATCH_MAX_MS), "MATCH_MAX_MS");
            Assert.That(Golden.Long(c["INVITE_TTL_MS"]), Is.EqualTo(ServerApi.INVITE_TTL_MS), "INVITE_TTL_MS");
            Assert.That(Golden.Long(c["RESULT_TRIES"]), Is.EqualTo(ServerApi.RESULT_TRIES), "RESULT_TRIES");
            Assert.That(Num(c["RESULT_GAP_S"]), Is.EqualTo(ServerApi.RESULT_GAP_S), "RESULT_GAP_S");
            Assert.That(Num(c["QUIT_WAIT_S"]), Is.EqualTo(ServerApi.QUIT_WAIT_S), "QUIT_WAIT_S");
            Assert.That(Golden.Long(c["RULES_MAX"]), Is.EqualTo(ServerApi.RULES_MAX), "RULES_MAX");
            Assert.That(c["WAITING_LINE"], Is.EqualTo(ServerApi.WAITING_LINE), "WAITING_LINE");
            Assert.That(c["LATER_LINE"], Is.EqualTo(ServerApi.LATER_LINE), "LATER_LINE");
            Assert.That(c["WON_FMT"], Is.EqualTo(ServerApi.WON_FMT), "WON_FMT");
            Assert.That(c["REFUND_FMT"], Is.EqualTo(ServerApi.REFUND_FMT), "REFUND_FMT");
        }

        /// The calls' paid challenges name this phone by the TEST key's id: the C# client signs with the same key.
        [Test]
        public void TheGoldensPhoneIsTheTestCloud()
        {
            Assert.That(new TestCloud().MyId, Is.EqualTo(Me), "paid.json's me is the id of the goldens' TEST key");
        }

        // ------------------------------------------------------------------ the static helpers

        [Test]
        public void RosterFromIsGodotsForEveryRoomAndSize()
        {
            int n = 0;
            foreach (object o in Cases("roster_from"))
            {
                var c = Golden.Obj(o);
                string members = Golden.Str(c["members"]);
                var input = (List<object>)Golden.Input(members, (bool)c["ints"]);
                foreach (KeyValuePair<string, object> e in Golden.Obj(c["by_size"]))
                {
                    long size = long.Parse(e.Key, CultureInfo.InvariantCulture);
                    Assert.That(Golden.Out(ServerApi.RosterFrom(input, size)), Is.EqualTo(Golden.Str(e.Value)),
                        "roster_from(" + members + ", " + e.Key + ") ints " + c["ints"]);
                    n++;
                }
            }
            Assert.That(n, Is.EqualTo(84), "paid.json's roster_from cases (7 rooms, ints or not, 6 sizes)");
        }

        [Test]
        public void UnpaidNamesIsGodots()
        {
            List<object> cases = Cases("unpaid_names");
            foreach (object o in cases)
            {
                var c = Golden.Obj(o);
                string ids = Golden.Str(c["ids"]), members = Golden.Str(c["members"]);
                Assert.That(ServerApi.UnpaidNames(Golden.Input(ids, true), (List<object>)Golden.Input(members, true)), Is.EqualTo(Golden.Str(c["out"])),
                    "unpaid_names(" + ids + ", " + members + ")");
            }
            Assert.That(cases.Count, Is.EqualTo(12), "paid.json's unpaid_names cases");
        }

        [Test]
        public void TeamOfIsGodotsForEveryId()
        {
            int n = 0;
            foreach (object o in Cases("team_of"))
            {
                var c = Golden.Obj(o);
                string members = Golden.Str(c["members"]);
                var input = (List<object>)Golden.Input(members, (bool)c["ints"]);
                foreach (KeyValuePair<string, object> e in Golden.Obj(c["out"]))
                {
                    Assert.That(ServerApi.TeamOf(input, e.Key), Is.EqualTo(Golden.Long(e.Value)), "team_of(" + members + ", \"" + e.Key + "\") ints " + c["ints"]);
                    n++;
                }
            }
            Assert.That(n, Is.EqualTo(120), "paid.json's team_of cases (4 rooms, ints or not, 15 ids)");
        }

        [Test]
        public void PaidAliveIsGodotsForEveryRoom()
        {
            int n = 0;
            foreach (object o in Cases("paid_alive"))
            {
                var c = Golden.Obj(o);
                string p = Golden.Str(c["p"]);
                var paid = (GDict)Golden.Input(p, true);
                var rooms = (List<object>)c["rooms"];
                var want = (List<object>)c["out"];
                for (int i = 0; i < rooms.Count; i++)
                {
                    var r = (List<object>)rooms[i];
                    Assert.That(ServerApi.PaidAlive(paid, Golden.Str(r[0]), Golden.Str(r[1]), Golden.Str(r[2])), Is.EqualTo((bool)want[i]),
                        "paid_alive(" + p + ", \"" + r[0] + "\", \"" + r[1] + "\", \"" + r[2] + "\")");
                    n++;
                }
            }
            Assert.That(n, Is.EqualTo(80), "paid.json's paid_alive cases (8 challenges, 10 rooms)");
        }

        [Test]
        public void BeatEndsIsGodots()
        {
            List<object> cases = Cases("beat_ends");
            foreach (object o in cases)
            {
                var c = Golden.Obj(o);
                string data = Golden.Str(c["data"]), err = Golden.Str(c["err"]);
                Assert.That(ServerApi.BeatEnds((bool)c["ok"], (GDict)Golden.Input(data, false), err), Is.EqualTo((bool)c["out"]),
                    "beat_ends(" + c["ok"] + ", " + data + ", \"" + err + "\")");
            }
            Assert.That(cases.Count, Is.EqualTo(16), "paid.json's beat_ends cases");
        }

        [Test]
        public void WinTeamIsGodotsForEveryCase()
        {
            List<object> cases = Cases("win_team");
            foreach (object o in cases)
            {
                var c = Golden.Obj(o);
                Assert.That(ServerApi.WinTeam((bool)c["won"], (bool)c["draw"], (bool)c["invalid"], Golden.Long(c["team"])), Is.EqualTo(Golden.Long(c["out"])),
                    "win_team(" + c["won"] + ", " + c["draw"] + ", " + c["invalid"] + ", " + c["team"] + ")");
            }
            Assert.That(cases.Count, Is.EqualTo(32), "paid.json's win_team cases (every won, draw, invalid and side)");
        }

        [Test]
        public void OutcomeLineIsGodots()
        {
            List<object> cases = Cases("outcome_line");
            foreach (object o in cases)
            {
                var c = Golden.Obj(o);
                string state = Golden.Str(c["state"]), outcome = Golden.Str(c["outcome"]), mySt = Golden.Str(c["my_st"]), me = Golden.Str(c["me"]);
                long fee = Golden.Long(c["fee"]), myPrize = Golden.Long(c["my_prize"]);
                Assert.That(ServerApi.OutcomeLine(state, (GDict)Golden.Input(outcome, (bool)c["ints"]), mySt, me, fee, myPrize), Is.EqualTo(Golden.Str(c["out"])),
                    "outcome_line(\"" + state + "\", " + outcome + ", \"" + mySt + "\", \"" + me + "\", " + fee + ", " + myPrize + ") ints " + c["ints"]);
            }
            Assert.That(cases.Count, Is.EqualTo(58), "paid.json's outcome_line cases (29, ints or not)");
        }

        [Test]
        public void PageLineIsGodots()
        {
            List<object> cases = Cases("page_line");
            foreach (object o in cases)
            {
                var c = Golden.Obj(o);
                string data = Golden.Str(c["data"]);
                long fee = Golden.Long(c["fee"]);
                Assert.That(ServerApi.PageLine((GDict)Golden.Input(data, false), Me, fee), Is.EqualTo(Golden.Str(c["out"])), "page_line(" + data + ", me, " + fee + ")");
            }
            Assert.That(cases.Count, Is.EqualTo(28), "paid.json's page_line cases (14 answers, 2 fees)");
        }

        [Test]
        public void InviteShowsIsGodotsForEveryCardAndFlags()
        {
            int n = 0;
            foreach (object o in Cases("invite_shows"))
            {
                var c = Golden.Obj(o);
                string card = Golden.Str(c["card"]), me = Golden.Str(c["me"]);
                var input = (GDict)Golden.Input(card, (bool)c["ints"]);
                long now = Golden.Long(c["now"]);
                var flags = (List<object>)c["flags"];
                var want = (List<object>)c["out"];
                for (int i = 0; i < flags.Count; i++)
                {
                    var f = (List<object>)flags[i];
                    Assert.That(ServerApi.InviteShows(input, me, (bool)f[0], (bool)f[1], (bool)f[2], now), Is.EqualTo((bool)want[i]),
                        "invite_shows(" + card + ", \"" + me + "\", " + f[0] + ", " + f[1] + ", " + f[2] + ", " + now + ") ints " + c["ints"]);
                    n++;
                }
            }
            Assert.That(n, Is.EqualTo(140), "paid.json's invite_shows cases (14 cards, ints or not, 5 flag sets)");
        }

        // ------------------------------------------------------------------ the calls

        static readonly string[] CreateScenarios = { "create", "create_names", "create_refused" };
        static readonly string[] LobbyScenarios = { "join", "start", "start_ui3", "start_none", "invite", "drop" };
        static readonly string[] ResultScenarios = { "report_won", "report_prize_unread", "report_lost", "report_refunded", "report_waiting", "report_odd" };
        static readonly string[] BeatScenarios = { "beat", "beat_ends_on_errors", "beat_none" };
        static readonly string[] FollowScenarios = { "follow_host", "follow_player", "follow_kept", "follow_session", "follow_seats" };
        static readonly string[] InviteScenarios = { "invites" };

        /// create_challenge (RoomRules.clean_name: the room's name).
        [Test]
        public void CreateCallsAreGodots()
        {
            Golden.NeedRoomNames();
            Run(Names(), CreateScenarios);
        }

        /// join_challenge, start_challenge, invite_all, drop_paid, the window's close, leave_then.
        [Test]
        public void LobbyCallsAreGodots() => Run(Names(), LobbyScenarios);

        /// report_result (the phones' votes: PhoneVotes, Godot's way).
        [Test]
        public void ResultCallsAreGodots() => Run(Names(), ResultScenarios);

        /// _beat.
        [Test]
        public void BeatCallsAreGodots() => Run(Names(), BeatScenarios);

        /// follow_paid, match_starting, room_paid, drop_paid.
        [Test]
        public void FollowCallsAreGodots() => Run(Names(), FollowScenarios);

        /// take_invites (clean_card: GMath, Game.clean_name, RoomRules) and next_invite (Game.settings, Game.is_blocked).
        [Test]
        public void InviteCallsAreGodots()
        {
            GameState names = Names();
            Golden.NeedCards(names);
            Golden.NeedBlocked(names);
            Run(names, InviteScenarios);
        }

        [Test]
        public void EveryCallScenarioIsRun()
        {
            var run = new List<object>();
            foreach (string[] group in new[] { CreateScenarios, LobbyScenarios, ResultScenarios, BeatScenarios, FollowScenarios, InviteScenarios })
                run.AddRange(group);
            var golden = Cases("calls").ConvertAll(o => (object)Golden.Str(Golden.Obj(o)["name"]));
            Assert.That(run, Is.EqualTo(golden), "the scenarios run here are paid.json's, in its order");
        }

        static void Run(GameState names, string[] scenarios)
        {
            using var env = new ServerUrlEnv(TestServer);
            foreach (string name in scenarios)
            {
                Dictionary<string, object> sc = null;
                foreach (object o in Cases("calls"))
                {
                    if (Golden.Str(Golden.Obj(o)["name"]) == name)
                        sc = Golden.Obj(o);
                }
                Assert.That(sc, Is.Not.Null, "paid.json has the scenario " + name);
                RunScenario(sc, names);
            }
        }

        /// One scenario on a fresh client, step by step, as make_paid.gd ran it.
        static void RunScenario(Dictionary<string, object> sc, GameState names)
        {
            string name = Golden.Str(sc["name"]);
            var http = new FakeHttp();
            var clock = new TestClock { UnixMs = Golden.Long(sc["now_ms"]) };
            var cloud = new TestCloud();
            var api = new ServerApi(http, clock, new MemoryFiles(), names, new TestLog())
            {
                Cloud = cloud, OrdersChecked = true, CfgT = 1.0e9, InTree = false, ShownForTests = () => false,
            };
            int paidN = 0, coinsN = 0, invitesN = 0;
            api.PaidChanged += () => paidN++;
            api.CoinsChanged += _ => coinsN++;
            api.InvitesChanged += () => invitesN++;
            int at = 0;
            foreach (object so in (List<object>)sc["steps"])
            {
                var step = Golden.Obj(so);
                string doing = Golden.Str(step["do"]);
                string where = name + " #" + at++ + " " + doing + (step.TryGetValue("fn", out object fn) ? " " + fn : "");
                switch (doing)
                {
                    case "paid":
                        var p = (GDict)Golden.Input(Golden.Str(step["value"]), true);
                        if (step.TryGetValue("started_ago_ms", out object ago))
                            p["started_ms"] = clock.TicksMs - Golden.Long(ago);
                        api.Paid = p;
                        // G1, the paid guard (not at the pin, which binds no match): a scenario that puts a started
                        // challenge in place plays the match of its own room, as MatchStarting binds it here
                        if (ServerApi.Flag(p, "started"))
                            api.PaidBound = true;
                        break;
                    case "coins":
                        api.SetCoins(Golden.Long(step["n"]), Golden.Long(step["win"]));
                        break;
                    case "active":
                        api.SetActive(Golden.Str(step["tid"]));
                        break;
                    case "cloud":
                        var room = Golden.Obj(step["cloud"]);
                        cloud.RoomTid = Golden.Str(room["room_tid"]);
                        cloud.JoinState = Golden.Str(room["join_state"]);
                        cloud.JoinCode = Golden.Str(room["joining_code"]);
                        cloud.StartedCode = Golden.Str(room["room_started_code"]);
                        cloud.Session = (bool)room["in_session"];
                        cloud.SessionMulti = (bool)room["session_multi"];
                        cloud.Group = (GDict)Godot(Golden.Json.Parse(Golden.Str(room["group"])));
                        break;
                    case "beat_t":
                        api.BeatT = Num(step["t"]);
                        break;
                    case "settings":
                        names.Settings["paid_invites"] = (bool)step["paid_invites"];
                        var blocked = new List<object>();
                        foreach (object id in (List<object>)step["blocked"])
                            blocked.Add(new GDict { ["id"] = id, ["name"] = "DAN", ["t"] = 0L });
                        names.Profile["blocked"] = blocked;
                        break;
                    case "call":
                        Call(api, cloud, http, step, where);
                        break;
                    default:
                        Assert.Fail(where + ": a step paid.json should not have");
                        break;
                }
                Assert.That(PaidText(api.Paid), Is.EqualTo(Golden.Str(step["paid"])), where + ": paid after it");
                Assert.That(api.Coins, Is.EqualTo(Golden.Long(step["coins"])), where + ": coins");
                Assert.That(api.WinCoins, Is.EqualTo(Golden.Long(step["win_coins"])), where + ": win_coins");
                Assert.That(api.ActiveTid, Is.EqualTo(Golden.Str(step["active"])), where + ": active_tid");
                // result_due() at the pin is the IPaidResult's; G1 (not at the pin) asks the bound match too: a challenge
                // started by /start (no match yet) is due only once MatchStarting binds its room's match
                Assert.That(api.PaidResult.ResultDue(api.Paid), Is.EqualTo((bool)step["result_due"]), where + ": result_due()");
                Assert.That(api.ResultDue(), Is.EqualTo((bool)step["result_due"] && api.PaidMatchNow()), where + ": ResultDue() (G1: and PaidMatchNow)");
                Assert.That(api.Invites.ConvertAll(c => (object)GV.Str(((GDict)c)["tid"])), Is.EqualTo(step["invites"]), where + ": the invites");
                Assert.That(api.BeatT, Is.EqualTo(Num(step["beat_t"])), where + ": _beat_t");
                Assert.That(api.Queued, Is.EqualTo(Golden.Long(step["queued"])), where + ": the calls waiting");
                var emits = Golden.Obj(step["emits"]);
                Assert.That(paidN, Is.EqualTo(Golden.Long(emits["paid"])), where + ": paid_changed so far");
                Assert.That(coinsN, Is.EqualTo(Golden.Long(emits["coins"])), where + ": coins_changed so far");
                Assert.That(invitesN, Is.EqualTo(Golden.Long(emits["invites"])), where + ": invites_changed so far");
            }
        }

        /// A "call" step: its answers queued, the call, then what it got and returned, the requests it sent ([method,
        /// the path from /v1 on, signed, the body's text]) and the answers it left.
        static void Call(ServerApi api, TestCloud cloud, FakeHttp http, Dictionary<string, object> step, string where)
        {
            foreach (object a in (List<object>)step["answers"])
            {
                var pair = (List<object>)a;
                http.Answer((int)Golden.Long(pair[0]), Golden.Str(pair[1]));
            }
            var got = new List<object>();
            System.Action<ServerReply> done = r => got.Add(new List<object> { r.Ok, r.Data, r.Err });
            object arg = step["arg"];
            switch (Golden.Str(step["fn"]))
            {
                case "create_challenge":
                    api.CreateChallenge((GDict)Golden.Input(Golden.Str(arg), true), done);
                    break;
                case "join_challenge":
                    api.JoinChallenge((GDict)Golden.Input(Golden.Str(arg), true), done);
                    break;
                case "start_challenge":
                    api.StartChallenge((List<object>)Golden.Input(Golden.Str(arg), true), done);
                    break;
                case "invite_all":
                    api.InviteAll(done);
                    break;
                case "drop_paid":
                    api.DropPaid(() => got.Add("done"));
                    break;
                case "close":
                    api.CloseRequested();
                    break;
                case "leave_then":
                    api.LeaveThen(() => got.Add("quit"));
                    break;
                case "report_result":
                    var args = (List<object>)arg;
                    api.ReportResult(Golden.Long(args[0]), (bool)args[1], x => got.Add(x));
                    break;
                case "_beat":
                    api.Beat(Num(arg));
                    break;
                case "follow_paid":
                    api.FollowPaid();
                    break;
                case "match_starting":
                    api.MatchStarting(cloud);
                    break;
                case "room_paid":
                    GDict p = api.RoomPaid(cloud);
                    Assert.That(Golden.Out(p), Is.EqualTo(Golden.Str(step["ret"])), where + ": what room_paid returned");
                    Assert.That(ReferenceEquals(p, api.Paid), Is.EqualTo((bool)step["ret_is_paid"]), where + ": room_paid returned paid itself");
                    break;
                case "take_invites":
                    api.TakeInvites(Golden.Input(Golden.Str(arg), true));
                    break;
                case "next_invite":
                    Assert.That(Golden.Out(api.NextInvite((bool)arg)), Is.EqualTo(Golden.Str(step["ret"])), where + ": what next_invite returned");
                    break;
                default:
                    Assert.Fail(where + ": a call paid.json should not have");
                    break;
            }
            Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(step["done"])), where + ": what done / on_line / quit got");
            var sent = http.Sent.ConvertAll(r => (object)new List<object> { r.Method, FakeHttp.PathOf(r), FakeHttp.Headers(r).ContainsKey("X-WA-Sig"), GodotBody(r, where) });
            Assert.That(sent, Is.EqualTo(step["sent"]), where + ": the requests sent");
            Assert.That(http.Answers.Count, Is.EqualTo(Golden.Long(step["answers_left"])), where + ": the answers left");
            http.Sent.Clear();
            http.Answers.Clear();
        }

        /// [sp-coins] The paid rooms across apps (not in Godot: Tools/ported_from/unity_only.txt): a paid room's create and join
        /// carry "app": "unity" (ServerApi.APP), Godot's none (a request without it is the Godot game's). The body Godot's client
        /// sends is the port's without it (JSON.stringify sorts the keys: "app" comes first); every other request as it is.
        static string GodotBody(HttpReq r, string where)
        {
            string body = r.Body ?? "";
            string path = FakeHttp.PathOf(r);
            const string App = "\"app\":\"unity\"";
            if (path.StartsWith("/v1/t/", System.StringComparison.Ordinal) && path.EndsWith("/join", System.StringComparison.Ordinal))
            {
                Assert.That(body, Is.EqualTo("{" + App + "}"), where + ": a paid room's join carries the app");
                return "{}";
            }
            if (path != "/v1/t/create")
                return body;
            Assert.That(body.StartsWith("{" + App + ",", System.StringComparison.Ordinal), Is.True, where + ": a paid room's create carries the app (" + body + ")");
            return "{" + body.Substring(App.Length + 2);
        }

        /// paid as make_paid.gd writes it: JSON.stringify, its started_ms (the ticks of the step) written "ticks".
        static string PaidText(GDict paid)
        {
            GDict p = paid.Duplicate(true);
            if (p.Get("started_ms") is long)
                p["started_ms"] = "ticks";
            return Golden.Out(p);
        }
    }
}
