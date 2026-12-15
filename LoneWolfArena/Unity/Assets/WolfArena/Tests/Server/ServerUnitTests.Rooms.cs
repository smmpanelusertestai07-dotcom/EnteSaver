using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// The Godot tests of PAID CUSTOM's rooms, part 1 (STEP 2c), one [Test] each, the same name, each check with its
    /// Godot message, on ServerUnitTests.Queue.cs's fixture with a GameState (Game.clean_name: the CARDs' host names,
    /// a page's player names): tests/server_unit.gd's _paid_rows and _calls, tests/ui3_unit.gd's _paid_list,
    /// _paid_details and _view_details (pin 19eeff1), their checks of STEP 2c's functions and of STEP 2d's they hold
    /// (_calls' create_challenge, beat_ends and _beat, _paid_details' start_challenge); their other checks are other
    /// steps' and lanes' (RoomList, RoomPage, RoomDetails: STEP 4; PrizeBanner: the hud lane's;
    /// Tools/ported_from/server.txt). A check that needs a part of another lane (GMath, GameState.CleanName,
    /// RoomRules) has its probe (Golden.Need*) right before it, which fails on an answer Godot does not give. Then this
    /// port's own checks (not in Godot's tests): fetch_open's freshness, fetch_challenge's answers that need no page, a
    /// CARD Godot stops on, a client without a GameState, the order of the cards paid_rooms holds equal (Godot's).
    /// </summary>
    public partial class ServerUnitTests
    {
        GameState names;

        /// The fixture's client (Api) with a GameState for Game.clean_name (`names`: its files and clock its own).
        ServerApi RoomsApi()
        {
            names = new GameState(new MemoryFiles(), new TestClock(), null, new TestLog());
            return Api(game: names);
        }

        /// d.merged(over, true): a copy with these keys set (kept where they were, the new ones after).
        static GDict Merged(GDict d, params object[] kv)
        {
            GDict copy = d.Duplicate();
            for (int i = 0; i < kv.Length; i += 2)
                copy[(string)kv[i]] = kv[i + 1];
            return copy;
        }

        /// The cards' tids, as a list (str() of it: Godot's text of an Array).
        static List<object> Tids(List<object> cards) => cards.ConvertAll(c => (object)GV.Str(((GDict)c)["tid"]));

        /// _paid_rows, its 2c checks: a CARD taken cleaned or dropped, a fee not offered now, a row PAID by its room ID
        /// and host, a typed ID, the pool, paid_tag. (RoomList.row and shown: STEP 4; of its last check, the paid_tag
        /// part.)
        [Test]
        public void PaidRows()
        {
            ServerApi api = RoomsApi();
            Golden.NeedCards(names);
            string hostA = new string('a', 32);
            string hostB = new string('b', 32);
            GDict raw = Dict("tid", "t1", "host", hostA, "host_name", "anna", "name", "the pit", "code", "123456", "fee", 20L, "size", 2L,
                "paid", 1L, "total", 4L, "pw", false, "rules", "", "created", 1L, "invited", 0L);
            GDict cardA = api.CleanCard(raw);
            GDict other = raw.Duplicate();
            other["tid"] = "t2";
            other["host"] = hostB;
            GDict cardB = api.CleanCard(other);
            Assert.That(GV.Str(cardA.Get("tid", "")) == "t1" && GV.Int(cardA.Get("fee", 0L)) == 20 && GV.Str(cardA.Get("host_name", "")) == "ANNA", Is.True,
                "server: a CARD is taken cleaned");
            Assert.That(api.CleanCard(Merged(raw, "fee", 0L)).IsEmpty() && api.CleanCard(Merged(raw, "fee", -5L)).IsEmpty()
                && api.CleanCard(Merged(raw, "fee", ServerApi.FEE_MAX + 1)).IsEmpty() && api.CleanCard(Merged(raw, "fee", "20")).IsEmpty()
                && api.CleanCard(Merged(raw, "fee", 2.5)).IsEmpty() && api.CleanCard(Merged(raw, "size", 3L)).IsEmpty()
                && api.CleanCard(Merged(raw, "tid", "")).IsEmpty() && api.CleanCard("x").IsEmpty(), Is.True,
                "server: a CARD with no fee (or not a whole number in range), a size off the list or no tid is dropped");
            Assert.That(GV.Int(api.CleanCard(Merged(raw, "fee", 7L)).Get("fee", 0L)), Is.EqualTo(7L),
                "server: a CARD's fee need not be one offered now (a room made before the owner changed the fees)");
            Assert.That(GV.Str(ServerApi.PaidCard(List(cardA, cardB), "123456", hostA).Get("tid", "")) == "t1"
                && GV.Str(ServerApi.PaidCard(List(cardA, cardB), "123456", hostB).Get("tid", "")) == "t2"
                && ServerApi.PaidCard(List(cardA), "123456", hostB).IsEmpty() && ServerApi.PaidCard(List(cardA), "654321", hostA).IsEmpty(), Is.True,
                "server: a row is PAID by its room ID and its host, never another host's room with the same ID");
            Assert.That(ServerApi.PaidCard(List(cardA, cardB), "123456", "").IsEmpty()
                && GV.Str(ServerApi.PaidCard(List(cardA), "123456", "").Get("tid", "")) == "t1", Is.True,
                "server: a typed ID: the one challenge with it (two: neither)");
            Assert.That(ServerApi.Pool(20, 2) == 80 && ServerApi.Pool(5, 1) == 10 && ServerApi.Pool(50, 4) == 400, Is.True,
                "server: the pool is the fee x every place");
            api.OpenList = List(cardA);              // (Godot's Server.open_list = [card_a])
            Assert.That(api.PaidTag("123456", hostA) == "|P20" && api.PaidTag("123456", hostB) == "", Is.True,
                "server: a PAID row is drawn again when the server's list marks it (paid_tag; RoomList.shown: STEP 4)");
        }

        /// _calls: a room's ID asked at the server (fetch_code: its challenges, also in the list's marks; the fee then
        /// known before the join; no answer: the join goes on), /t/create's body and the room this phone then hosts
        /// (create_challenge), hello's pk and the canonical PEM, when the beats end (beat_ends) and /beat every BEAT_S
        /// while started (_beat).
        [Test]
        public void Calls()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = RoomsApi();
            Golden.NeedCards(names);
            string host = new string('e', 32);
            GDict raw = Dict("tid", "c1", "host", host, "host_name", "EVA", "name", "R", "code", "555555", "fee", 30L, "size", 1L, "paid", 1L, "invited", 0L);
            api.OpenList = List(api.CleanCard(Merged(raw, "tid", "c0", "code", "999999")), api.CleanCard(Merged(raw, "tid", "old")));
            var got = new List<string>();
            http.Answer(200, Dict("ok", true, "list", List(raw, Merged(raw, "tid", "c2", "code", "111111"), Dict("tid", 5L))));
            api.FetchCode("555555", (ok, list) => got.Add(GV.Str(List(ok, (long)list.Count))));
            List<object> tids = Tids(api.OpenList);
            Assert.That(http.Sent.Count > 0 && PathOf(http.Sent[0]).EndsWith("/v1/t/open?code=555555", StringComparison.Ordinal)
                && got.Count == 1 && got[0] == "[true, 1]" && Same(tids, List("c0", "c1")), Is.True,
                "server: a room's ID asked at the server: its challenges, also in the list's marks (" + GV.Str(tids) + ")");
            Assert.That(GV.Str(ServerApi.PaidCard(api.OpenList, "555555", host).Get("tid", "")), Is.EqualTo("c1"), "server: then the fee is asked before the join");
            got.Clear();
            http.Answers.Clear();
            api.FetchCode("555555", (ok, list) => got.Add(GV.Str(List(ok, (long)list.Count))));
            Assert.That(got.Count == 1 && got[0] == "[false, 0]" && api.OpenList.Count == 2, Is.True, "server: no answer: the join goes on as before");
            http.Sent.Clear();
            http.Answer(200, Dict("ok", true, "tid", "abcdef0123456789", "coins", 170L));
            api.CreateChallenge(Dict("code", "777777", "name", "  ", "size", 2L, "fee", 30L, "rules", new string('x', (int)ServerApi.RULES_MAX + 1), "public", true, "pw", false));
            object body = http.Sent.Count > 0 ? GodotJson.ParseString(http.Sent[0].Body) : null;
            Assert.That(body is GDict b && GV.Str(b["name"]) == "ROOM" && GV.Str(b["rules"]) == "" && GV.Int(b["fee"]) == 30 && GV.Int(b["size"]) == 2
                && GV.Str(b["code"]) == "777777", Is.True, "server: /t/create's body: a name always (1 to 24 characters), rules only within 300");
            Assert.That(GV.Str(api.Paid.Get("tid", "")) == "abcdef0123456789" && GV.Str(api.Paid.Get("role", "")) == "host" && api.Coins == 170, Is.True,
                "server: created: this phone hosts it");
            GDict hb = ServerApi.HelloBody(cloud, null);      // (Godot's reads Game.profile's name: these checks are its ver and pk)
            Assert.That(GStr.Length(GV.Str(hb["ver"])) <= ServerApi.VER_MAX && GV.Str(hb["pk"]) == cloud.PublicKeyPem()
                && GStr.Left(GStr.Sha256Text(cloud.PublicKeyPem()), 32) == cloud.MyId, Is.True, "server: hello's pk is the text the id is the hash of");
            string pem = cloud.PublicKeyPem();
            string[] lines = pem.Split('\n');                // (Godot's split("\n"): the "" after the last LF too)
            bool b64Ok = lines.Length >= 3 && lines[lines.Length - 1] == "";
            for (int i = 1; i < lines.Length - 2; i++)
                b64Ok = b64Ok && lines[i].Length <= 64 && (lines[i].Length == 64 || i == lines.Length - 3);
            Assert.That(pem.StartsWith("-----BEGIN PUBLIC KEY-----\n", StringComparison.Ordinal) && pem.EndsWith("-----END PUBLIC KEY-----\n", StringComparison.Ordinal)
                && GStr.Length(pem) <= 600 && b64Ok && pem.IndexOf('\r') < 0, Is.True,
                "server: the pk is the canonical PEM (lines of 64, LF, a last LF, at most 600 characters)");
            Assert.That(ServerApi.BeatEnds(true, Dict("ok", true, "state", "done"), "") && !ServerApi.BeatEnds(true, Dict("ok", true, "state", "started"), "")
                && ServerApi.BeatEnds(false, new GDict(), "state") && ServerApi.BeatEnds(false, new GDict(), "player") && !ServerApi.BeatEnds(false, new GDict(), "net")
                && !ServerApi.BeatEnds(false, new GDict(), "slow"), Is.True, "server: the beats end once the challenge is no longer started");
            http.Sent.Clear();
            api.Paid = Dict("tid", "b1", "role", "player", "code", "1", "fee", 5L, "started", true, "started_ms", clock.TicksMs);
            ItsRoomsMatch(api);
            http.Answer(200, Dict("ok", true, "state", "started"));
            http.Answer(200, Dict("ok", true, "state", "refunded"));
            api.BeatT = 0.0;
            api.Beat(0.1);
            api.Beat(ServerApi.BEAT_S);
            api.Beat(ServerApi.BEAT_S);
            Assert.That(http.Sent.Count == 2 && PathOf(http.Sent[0]).EndsWith("/v1/t/b1/beat", StringComparison.Ordinal) && GV.Truthy(api.Paid.Get("beat_over", false)),
                Is.True, "server: /beat every BEAT_S while started, none once it is not");
        }

        /// ui3 _paid_list: PAID CUSTOM's order (free places first, newest first) and a team size's tab (paid_rooms), a
        /// card's time (clean_card). (Its PrizeBanner check: the hud lane's.)
        [Test]
        public void PaidList()
        {
            ServerApi api = RoomsApi();
            GDict a = Dict("tid", "a", "size", 1L, "paid", 2L, "total", 2L, "created", 30L);
            GDict b = Dict("tid", "b", "size", 2L, "paid", 1L, "total", 4L, "created", 10L);
            GDict c = Dict("tid", "c", "size", 1L, "paid", 1L, "total", 2L, "created", 20L);
            Assert.That(Same(Tids(ServerApi.PaidRooms(List(a, b, c))), List("c", "b", "a")) && ServerApi.PaidRooms(List(a, b, c), 1).Count == 2, Is.True,
                "paid custom: free places first, newest first; a team size's tab");
            Golden.NeedCards(names);
            Assert.That(GV.Int(api.CleanCard(Dict("tid", "t", "host", "h", "code", "1", "fee", 5L, "size", 1L, "created", 7L))["created"]), Is.EqualTo(7L),
                "paid custom: a card keeps its time");
        }

        /// ui3 _paid_details: the time left before an open challenge closes (time_left), CLOSES IN m:ss (left_text), the
        /// fee taken at START (start_challenge: its coins from the answer; 402 "coins": the room stays), its rules decoded
        /// (card_rules). START's checks come before the rules' here: they need no RoomRules (Golden.NeedRoomRules).
        /// (RoomList.rules_line and fit_words, RoomPage.start_coins_text: STEP 4.)
        [Test]
        public void PaidDetails()
        {
            using var env = new ServerUrlEnv(TestServer);
            long made = 1_000_000;
            GDict c = Dict("tid", "t", "code", "424242", "fee", 10L, "size", 1L, "created", made, "rules", Golden.HP100_RULES);
            Assert.That(ServerApi.TimeLeft(c, made + 60_000) == ServerApi.OPEN_MAX_MS - 60_000 && ServerApi.TimeLeft(c, made + ServerApi.OPEN_MAX_MS + 5) == 0
                && ServerApi.TimeLeft(new GDict(), made) == -1, Is.True, "paid card: the time left before it closes");
            Assert.That(ServerApi.LeftText(754_000) == "CLOSES IN 12:34" && ServerApi.LeftText(-1) == "", Is.True, "paid card: CLOSES IN m:ss");
            ServerApi api = Api();
            api.SetCoins(50);
            api.Paid = Dict("tid", "T1", "started", true);
            http.Answer(200, Dict("ok", true, "pot", 20L, "coins", 40L));
            http.Answer(402, Dict("ok", false, "err", "coins"));
            var got = new List<string>();
            api.StartChallenge(List("a", "b"), Into(got));
            Assert.That(PathOf(http.Sent[0]).EndsWith("/v1/t/T1/start", StringComparison.Ordinal) && api.Coins == 40, Is.True,
                "paid start: the fee is taken at START, coins from the answer");
            api.StartChallenge(List("a", "b"), Into(got));
            Assert.That(string.Join(", ", got) == "ok , no coins" && api.Coins == 40, Is.True, "paid start: 402 coins, the room stays");
            Golden.NeedRoomRules();
            Assert.That(GV.Int(ServerApi.CardRules(c).Get("hp", 0L)) == 100 && ServerApi.CardRules(Dict("rules", "free text")).IsEmpty(), Is.True,
                "paid card: the rules decoded");
        }

        /// ui3 _view_details, its 2c checks: a challenge page as VIEW DETAILS reads it (details_page: the players
        /// holding a place, the host first; an unknown state; a broken answer; at most a SQUAD room's names; the pot),
        /// card_by_tid, fetch_challenge (signed, its page read; 404 "none" a room gone; no answer). (RoomDetails: STEP 4.)
        [Test]
        public void ViewDetails()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = RoomsApi();
            Golden.NeedNames(names);
            GDict page = api.DetailsPage(Dict("t", Dict("state", "open", "deadline", 5000L, "host", "H"), "players", List(
                Dict("id", "A", "name", "alpha", "st", "paid"), Dict("id", "H", "name", "Host One", "st", "paid"), Dict("id", "B", "name", "", "st", "paid"),
                Dict("id", "C", "name", "GONE", "st", "refunded"), Dict("id", "D", "name", "LEFTY", "st", "left"), "junk", Dict("id", "E", "name", "X", "st", 5L),
                Dict("id", "F", "name", "WINNER", "st", "won"))));
            Assert.That(GV.Str(page["state"]) == "open" && GV.Int(page["deadline"]) == 5000 && GV.Int(page["paid"]) == 4 && (bool)page["host_in"]
                && Same(page["names"], List("HOST ONE", "ALPHA", "PLAYER", "WINNER")), Is.True,
                "details page: the players holding a place, the host first, names cleaned");
            page = api.DetailsPage(Dict("t", Dict("state", "weird", "deadline", -5L, "host", "H")));
            Assert.That(GV.Str(page["state"]) == "" && GV.Int(page["deadline"]) == 0 && GV.Int(page["paid"]) == -1 && ((List<object>)page["names"]).Count == 0
                && !(bool)page["host_in"], Is.True, "details page: an unknown state, a bad deadline, no players listed");
            page = api.DetailsPage(Dict("t", "x", "players", "y"));
            Assert.That(GV.Str(page["state"]) == "" && GV.Int(page["paid"]) == -1, Is.True, "details page: a broken answer reads as nothing known");
            var many = new List<object>();
            for (long i = 0; i < 10; i++)
                many.Add(Dict("id", GV.Str(i), "name", GStr.Format("P%d", i), "st", "in"));
            page = api.DetailsPage(Dict("t", Dict("state", "started", "deadline", 9L), "players", many));
            Assert.That(GV.Int(page["paid"]) == 10 && ((List<object>)page["names"]).Count == ServerApi.MAX_PLACES && !(bool)page["host_in"], Is.True,
                "details page: at most a SQUAD room's names");
            Golden.NeedMath();                       // (the pot: clampi)
            Assert.That(Pot(api, Dict("state", "started", "pot", 60L)) == 60 && Pot(api, Dict("state", "open", "pot", 0L)) == 0
                && Pot(api, Dict("state", "open")) == -1 && Pot(api, Dict("pot", "9")) == -1 && Pot(api, Dict("pot", -4L)) == 0
                && Pot(api, Dict("pot", 1.0e15)) == ServerApi.POT_MAX, Is.True, "details page: the pot the server fixed at START (an older server's page: -1)");
            Assert.That(GV.Str(ServerApi.CardByTid(List(Dict("tid", "a"), "junk", Dict("tid", "b", "code", "2")), "b").Get("code", "")) == "2"
                && ServerApi.CardByTid(List(Dict("tid", "")), "").IsEmpty() && ServerApi.CardByTid(List(), "a").IsEmpty(), Is.True,
                "card_by_tid: the card of a challenge in the list");
            http.Answer(200, Dict("ok", true, "t", Dict("tid", "0123456789abcdef", "state", "open", "deadline", 99L, "host", "H"),
                "players", List(Dict("id", "H", "name", "hosty", "st", "paid")), "me", null));
            http.Answer(404, Dict("ok", false, "err", "none"));
            var got = new List<KeyValuePair<bool, GDict>>();
            Action<bool, GDict> keep = (ok, d) => got.Add(new KeyValuePair<bool, GDict>(ok, d));
            api.FetchChallenge("0123456789abcdef", keep);
            Assert.That(http.Sent.Count == 1 && http.Sent[0].Method == "GET" && PathOf(http.Sent[0]).EndsWith("/v1/t/0123456789abcdef", StringComparison.Ordinal)
                && http.Sent[0].Headers.Length >= 3 && got.Count == 1 && got[0].Key && GV.Str(got[0].Value["state"]) == "open"
                && Same(got[0].Value["names"], List("HOSTY")) && (bool)got[0].Value["host_in"], Is.True,
                "fetch_challenge: GET /v1/t/<tid>, signed, its page read");
            api.FetchChallenge("0123456789abcdef", keep);
            Assert.That(got.Count == 2 && got[1].Key && GV.Str(got[1].Value["state"]) == "gone", Is.True, "fetch_challenge: 404 none is a room gone");
            api.FetchChallenge("0123456789abcdef", keep);
            Assert.That(got.Count == 3 && !got[2].Key && got[2].Value.IsEmpty(), Is.True, "fetch_challenge: no answer is nothing known");
        }

        static long Pot(ServerApi api, GDict t) => GV.Int(api.DetailsPage(Dict("t", t))["pot"]);

        // ------------------------------------------------------------------ not in Godot's tests

        /// fetch_open asks again only when its list is older than OPEN_FRESH_MS, counted from the ask (a list asked for
        /// and refused, or not answered, is not asked for again sooner either), or on REFRESH (force); a list that came
        /// is OpenList (a new list), with open_changed; a refusal or no answer keeps the list it had.
        [Test]
        public void FetchOpenAsksAgainWhenStaleOrForced()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = RoomsApi();
            int changed = 0;
            api.OpenChanged += () => changed++;
            List<object> was = api.OpenList;
            http.Answer(200, Dict("ok", true, "list", List()));
            api.FetchOpen();
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]) == "/v1/t/open" && FakeHttp.Headers(http.Sent[0]).ContainsKey("X-WA-Sig")
                && changed == 1 && api.OpenList.Count == 0 && !ReferenceEquals(api.OpenList, was) && api.OpenMs == clock.TicksMs, Is.True,
                "fetch_open: GET /v1/t/open, signed; its list taken, open_changed");
            clock.TicksMs += ServerApi.OPEN_FRESH_MS - 1;
            api.FetchOpen();
            Assert.That(http.Sent.Count, Is.EqualTo(1), "fetch_open: a list younger than OPEN_FRESH_MS is not asked for again");
            http.Answer(200, Dict("ok", true, "list", List()));
            api.FetchOpen(true);
            Assert.That(http.Sent.Count == 2 && changed == 2, Is.True, "fetch_open: REFRESH asks whatever the list's age");
            clock.TicksMs += ServerApi.OPEN_FRESH_MS;
            List<object> kept = api.OpenList;
            api.FetchOpen();
            Assert.That(http.Sent.Count == 3 && changed == 2 && ReferenceEquals(api.OpenList, kept), Is.True,
                "fetch_open: OPEN_FRESH_MS after, asked again; no answer keeps the list");
            clock.TicksMs += 1;
            api.FetchOpen();
            Assert.That(http.Sent.Count, Is.EqualTo(3), "fetch_open: a list asked for and not answered is not asked for again before OPEN_FRESH_MS from the ask");
            clock.TicksMs += ServerApi.OPEN_FRESH_MS;
            http.Answer(500, Dict("ok", false, "err", "server"));
            api.FetchOpen();
            Assert.That(http.Sent.Count == 4 && changed == 2 && ReferenceEquals(api.OpenList, kept), Is.True, "fetch_open: a refusal keeps the list");
            http.Answer(200, Dict("ok", true, "list", "not a list"));
            api.FetchOpen(true);
            Assert.That(http.Sent.Count == 5 && changed == 3 && api.OpenList.Count == 0 && !ReferenceEquals(api.OpenList, kept), Is.True,
                "fetch_open: an answer whose list is not a list lists nothing (a new list, open_changed)");
        }

        /// fetch_challenge's answers that need no page read: 404 "none" (or any refusal "none") is a room gone (its
        /// page: {state gone, deadline 0, paid -1, names [], host_in false, pot -1}, in this order), any other
        /// refusal or no answer nothing known; a sheet closed meanwhile (done null) gets no call; the tid in the path
        /// URI-encoded.
        [Test]
        public void FetchChallengeGoneOrNothingKnown()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = RoomsApi();
            var got = new List<string>();
            Action<bool, GDict> keep = (ok, d) => got.Add((ok ? "ok " : "no ") + string.Join(",", d.Keys()) + " " + GodotJson.Stringify(d));
            http.Answer(404, Dict("ok", false, "err", "none"));
            http.Answer(200, Dict("ok", false, "err", "none"));
            http.Answer(404, Dict("ok", false, "err", "route"));
            http.Answer(500, "<html>");
            api.FetchChallenge("a b/c?d#é", keep);
            api.FetchChallenge("t2", keep);
            api.FetchChallenge("t3", keep);
            api.FetchChallenge("t4", keep);
            api.FetchChallenge("t5", keep);
            const string gone = "ok state,deadline,paid,names,host_in,pot {\"deadline\":0,\"host_in\":false,\"names\":[],\"paid\":-1,\"pot\":-1,\"state\":\"gone\"}";
            Assert.That(got, Is.EqualTo(new[] { gone, gone, "no  {}", "no  {}", "no  {}" }), "fetch_challenge: gone, gone, then nothing known three times");
            Assert.That(PathOf(http.Sent[0]), Is.EqualTo("/v1/t/a%20b%2Fc%3Fd%23%C3%A9"), "fetch_challenge: the tid URI-encoded in the path");
            http.Answer(404, Dict("ok", false, "err", "none"));
            Assert.DoesNotThrow(() => api.FetchChallenge("t6", null), "fetch_challenge: a sheet closed meanwhile: no call");
            Assert.That(http.Sent.Count == 6 && api.Queued == 0 && !api.Busy, Is.True, "fetch_challenge: asked all the same, the queue goes on");
        }

        /// A CARD Godot stops on with a script error (a host_name or name that is not a text, a size, paid or invited
        /// int() cannot take, a "pw" that is neither a bool nor null; the server always sends texts, numbers and a
        /// bool there) is left out of the list and the log says so once a run; the well-formed cards of that answer
        /// stay. A card that is only not well-formed (no tid, a fee or size off the list) is dropped as in Godot,
        /// with no line.
        [Test]
        public void ACardGodotStopsOnIsLeftOutAndSaidOnce()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = RoomsApi();
            Golden.NeedCards(names);
            GDict good = Dict("tid", "t1", "host", "h", "host_name", "anna", "name", "pit", "code", "123456", "fee", 20L, "size", 2L, "paid", 1L, "pw", false);
            var odd = List(Merged(good, "tid", "o1", "size", null), Merged(good, "tid", "o2", "host_name", 5L), Merged(good, "tid", "o3", "name", List()),
                Merged(good, "tid", "o4", "paid", Dict()), Merged(good, "tid", "o5", "invited", null), Merged(good, "tid", "o6", "pw", "yes"),
                Merged(good, "tid", "o7", "pw", 1L));
            var dropped = List(Merged(good, "tid", ""), Merged(good, "tid", "d2", "fee", 0L), Merged(good, "tid", "d3", "size", 3L, "paid", null), "junk");
            var all = new List<object> { good };
            all.AddRange(odd);
            all.AddRange(dropped);
            http.Answer(200, Dict("ok", true, "list", all));
            api.FetchOpen(true);
            Assert.That(Same(Tids(api.OpenList), List("t1")), Is.True, "the well-formed card stays (" + GV.Str(Tids(api.OpenList)) + ")");
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] server: /v1/t/open listed 7 card(s) with a value of a type the game does not read: left out (CleanCard)" }),
                "the cards Godot stops on: one line");
            foreach (object c in odd)
            {
                Assert.That(api.CleanCard(c, out bool isOdd).IsEmpty() && isOdd, Is.True, "odd: " + GodotJson.Stringify(c));
            }
            foreach (object c in dropped)
            {
                Assert.That(api.CleanCard(c, out bool isOdd).IsEmpty() && !isOdd, Is.True, "dropped as in Godot: " + GodotJson.Stringify(c));
            }
            http.Answer(200, Dict("ok", true, "list", List(Merged(good, "tid", "o8", "size", List()))));
            var got = new List<string>();
            api.FetchCode("123456", (ok, list) => got.Add(GV.Str(List(ok, (long)list.Count))));
            Assert.That(log.Lines.Count == 1 && got.Count == 1 && got[0] == "[true, 0]" && api.OpenList.Count == 0, Is.True,
                "said once a run; fetch_code leaves it out too (the room's ID: none left in the list)");
        }

        /// A client made without a GameState (none: Game.clean_name cannot run) reads a page without names, and says
        /// what it lacks when a page has one, rather than naming a player otherwise.
        [Test]
        public void APageWithNamesNeedsAGameState()
        {
            ServerApi api = Api();
            GDict page = api.DetailsPage(Dict("t", Dict("state", "open", "deadline", 7L), "players", List(Dict("id", "A", "st", "paid"), Dict("id", "B", "name", 5L, "st", "in"))));
            Assert.That(GodotJson.Stringify(page), Is.EqualTo("{\"deadline\":7,\"host_in\":false,\"names\":[\"PLAYER\",\"PLAYER\"],\"paid\":2,\"pot\":-1,\"state\":\"open\"}"),
                "a page whose players have no name: PLAYER each");
            var e = Assert.Throws<InvalidOperationException>(() => api.DetailsPage(Dict("players", List(Dict("id", "A", "name", "anna", "st", "paid")))));
            Assert.That(e.Message, Does.Contain("GameState"), "a name to clean without a GameState");
            Assert.That(GodotJson.Stringify(api.DetailsPage(null)), Is.EqualTo("{\"deadline\":0,\"host_in\":false,\"names\":[],\"paid\":-1,\"pot\":-1,\"state\":\"\"}"),
                "no page at all: nothing known");
        }

        /// The cards paid_rooms' comparison holds equal (one fullness, one time) keep the order they came in up to 16
        /// cards (Godot's sort is an insertion sort there); past 16 Godot's introsort orders them its own way, and so
        /// does GV.SortCustom (its port). Both orders below are Godot 4.7.2's own answers for these lists
        /// (scripts/server_api.gd at the pin); rooms.json's "ties" list pins another one. A list item that is not a
        /// card is left out (Godot stops there: its filter takes Dictionaries).
        [Test]
        public void PaidRoomsOrdersEqualCardsAsGodotDoes()
        {
            Assert.That(Tids(ServerApi.PaidRooms(EqualCards(16))),
                Is.EqualTo(Words("t00 t02 t04 t06 t08 t10 t12 t14 t01 t03 t05 t07 t09 t11 t13 t15")),
                "16 cards: free places first; equal cards in the order they came");
            Assert.That(Tids(ServerApi.PaidRooms(EqualCards(20))),
                Is.EqualTo(Words("t18 t16 t14 t12 t10 t08 t06 t04 t02 t00 t07 t05 t09 t11 t03 t13 t15 t01 t17 t19")),
                "20 cards: free places first; equal cards in the order Godot's introsort gives");
            Assert.That(ServerApi.PaidRooms(null).Count == 0 && ServerApi.PaidRooms(List(Dict("tid", "x", "size", "2")), 2).Count == 1, Is.True,
                "no list: none; a size int() takes (\"2\")");
        }

        /// `count` cards of one size and one time, every other one full (t00 free, t01 full, ...), then an item that
        /// is not a card.
        static List<object> EqualCards(long count)
        {
            var list = new List<object>();
            for (long i = 0; i < count; i++)
                list.Add(Dict("tid", GStr.Format("t%02d", i), "size", 1L, "paid", i % 2, "total", 1L, "created", 5L));
            list.Add("junk");
            return list;
        }

        static List<object> Words(string text) => new List<object>(text.Split(' '));
    }
}
