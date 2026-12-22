using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// STEP 2c against Godot's own answers (Goldens/Server/rooms.json, made by make_rooms.gd from scripts/server_api.gd
    /// at the pin with Godot 4.7.2): /v1/t/open's CARDs as clean_card takes them (its keys in their order too), the
    /// challenge pages as details_page reads them (and their keys' order), PAID CUSTOM's lists (paid_rooms for every
    /// team size), paid_card, card_by_tid, time_left, pool, card_rules, card_for and paid_tag on a client's list, and
    /// fetch_open, fetch_code and fetch_challenge against answers (each request's method, path and signature, what
    /// `done` got, the open list after it, how often open_changed came). Godot stops with a script error on some
    /// inputs (rooms.json leaves them out; ServerUnitTests.Rooms.cs: left out here, said once).
    /// </summary>
    [Category("Golden")]
    public class ServerRoomsGoldenTests
    {
        const string GOLDEN = "rooms.json";
        const string TestServer = "http://127.0.0.1:47841";

        static List<object> Cases(string key) => Golden.List(GOLDEN, key);

        static GameState Names() => new GameState(new MemoryFiles(), new TestClock(), null, new TestLog());

        static ServerApi Api(GameState game, FakeHttp http = null, TestLog log = null) =>
            new ServerApi(http ?? new FakeHttp(), new TestClock(), new MemoryFiles(), game, log ?? new TestLog())
            {
                Cloud = new TestCloud(), OrdersChecked = true, CfgT = 1.0e9, InTree = false, ShownForTests = () => false,
            };

        /// A golden value as the game holds it (an object a GDict, an array a List; a whole number stays a long, as
        /// the Godot script's own literals were ints).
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

        static List<object> Keys(GDict d) => d.Keys().ConvertAll(k => (object)k);

        [Test]
        public void ConstantsAreGodots()
        {
            var c = Golden.Obj(Golden.Load(GOLDEN)["consts"]);
            Assert.That(Golden.Long(c["OPEN_MAX_MS"]), Is.EqualTo(ServerApi.OPEN_MAX_MS), "OPEN_MAX_MS");
            Assert.That(Golden.Long(c["OPEN_FRESH_MS"]), Is.EqualTo(ServerApi.OPEN_FRESH_MS), "OPEN_FRESH_MS");
            Assert.That(Golden.Long(c["FEE_MAX"]), Is.EqualTo(ServerApi.FEE_MAX), "FEE_MAX");
            Assert.That(Golden.Long(c["RULES_MAX"]), Is.EqualTo(ServerApi.RULES_MAX), "RULES_MAX");
            Assert.That(Golden.Long(c["MAX_PLACES"]), Is.EqualTo(ServerApi.MAX_PLACES), "MAX_PLACES");
            Assert.That(Golden.Long(c["POT_MAX"]), Is.EqualTo(ServerApi.POT_MAX), "POT_MAX");
            Assert.That(c["PAGE_STATES"], Is.EqualTo(new List<object>(ServerApi.PAGE_STATES)), "PAGE_STATES");
            Assert.That(c["PLACE_STATES"], Is.EqualTo(new List<object>(ServerApi.PLACE_STATES)), "PLACE_STATES");
        }

        // ------------------------------------------------------------------ the CARDs

        [Test]
        public void CleanCardIsGodotsForEveryCard()
        {
            GameState names = Names();
            Golden.NeedCards(names);
            ServerApi api = Api(names);
            List<object> cases = Cases("clean_card");
            Assert.That(cases.Count, Is.GreaterThanOrEqualTo(100), "rooms.json's clean_card cases");
            foreach (object o in cases)
            {
                var c = Golden.Obj(o);
                string input = Golden.Str(c["in"]);
                GDict got = api.CleanCard(Golden.Input(input, (bool)c["ints"]), out bool odd);
                Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(c["out"])), "clean_card(" + input + ")");
                Assert.That(Keys(got), Is.EqualTo(c["keys"]), "clean_card's keys in Godot's order: " + input);
                Assert.That(odd, Is.False, "a card Godot reads is not odd: " + input);
            }
        }

        [Test]
        public void DetailsPageIsGodotsForEveryPage()
        {
            GameState names = Names();
            Golden.NeedMath();
            Golden.NeedNames(names);
            ServerApi api = Api(names);
            foreach (object o in Cases("details_page"))
            {
                var c = Golden.Obj(o);
                string input = Golden.Str(c["in"]);
                GDict got = api.DetailsPage((GDict)Golden.Input(input, false));
                Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(c["out"])), "details_page(" + input + ")");
                Assert.That(Keys(got), Is.EqualTo(c["keys"]), "details_page's keys in Godot's order: " + input);
            }
        }

        /// paid_rooms for every team size (0: all, 3: none such) in Godot's order, card for card. Past 16 cards Godot
        /// sorts with an introsort, which leaves two cards its comparison holds equal (one fullness, one time: "ties")
        /// in an order of its own: rooms.json has such a list, and GV.SortCustom (Godot's sort) gives its order; an
        /// insertion sort (stable) does not.
        [Test]
        public void PaidRoomsIsGodotsForEveryList()
        {
            int lists = 0, introsorted = 0;
            foreach (object o in Cases("paid_rooms"))
            {
                var c = Golden.Obj(o);
                string input = Golden.Str(c["in"]);
                var list = (List<object>)Golden.Input(input, (bool)c["ints"]);
                var bySize = Golden.Obj(c["by_size"]);
                foreach (KeyValuePair<string, object> e in bySize)
                {
                    long size = long.Parse(e.Key, System.Globalization.CultureInfo.InvariantCulture);
                    var want = (List<object>)e.Value;
                    List<object> got = ServerApi.PaidRooms(list, size);
                    var tids = got.ConvertAll(x => (object)GV.Str(((GDict)x)["tid"]));
                    if (want.Count > 16 && (bool)c["ties"] && !InInputOrder(list, want))
                        introsorted++;
                    Assert.That(tids, Is.EqualTo(want), "paid_rooms(" + input + ", " + size + ")");
                }
                lists++;
            }
            Assert.That(lists >= 9 && introsorted == 1, Is.True,
                "rooms.json's paid_rooms: 9 lists, one past 16 with ties whose equal cards Godot's introsort moves (" + lists + ", " + introsorted + ")");
        }

        /// Whether the cards of `tids` that paid_rooms' comparison holds equal (one fullness, one time) are in the order
        /// they came in `list` (what a stable sort would give).
        static bool InInputOrder(List<object> list, List<object> tids)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is GDict d)
                    index[GV.Str(d["tid"])] = i;
            }
            var last = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (object t in tids)
            {
                var d = (GDict)list[index[(string)t]];
                bool full = GV.Int(d.Get("paid", 0L)) >= GV.Int(d.Get("total", 2L));
                string key = (full ? "full/" : "free/") + GV.Str(GV.Int(d.Get("created", 0L)));
                int at = index[(string)t];
                if (last.TryGetValue(key, out int before) && before > at)
                    return false;
                last[key] = at;
            }
            return true;
        }

        [Test]
        public void PaidCardIsGodotsForEveryRoomIdAndHost()
        {
            foreach (object o in Cases("paid_card"))
            {
                var c = Golden.Obj(o);
                string list = Golden.Str(c["list"]), code = Golden.Str(c["code"]), host = Golden.Str(c["host"]);
                GDict got = ServerApi.PaidCard((List<object>)Golden.Input(list, true), code, host);
                Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(c["out"])), "paid_card(" + list + ", \"" + code + "\", \"" + host + "\")");
            }
        }

        [Test]
        public void CardByTidIsGodots()
        {
            foreach (object o in Cases("card_by_tid"))
            {
                var c = Golden.Obj(o);
                string list = Golden.Str(c["list"]), tid = Golden.Str(c["tid"]);
                GDict got = ServerApi.CardByTid((List<object>)Golden.Input(list, true), tid);
                Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(c["out"])), "card_by_tid(" + list + ", \"" + tid + "\")");
            }
        }

        [Test]
        public void TimeLeftIsGodotsForEveryCardAndTime()
        {
            int n = 0;
            foreach (object o in Cases("time_left"))
            {
                var c = Golden.Obj(o);
                string card = Golden.Str(c["card"]);
                var input = (GDict)Golden.Input(card, (bool)c["ints"]);
                var nows = (List<object>)c["now"];
                var want = (List<object>)c["out"];
                for (int i = 0; i < nows.Count; i++)
                {
                    Assert.That(ServerApi.TimeLeft(input, Golden.Long(nows[i])), Is.EqualTo(Golden.Long(want[i])), "time_left(" + card + ", " + nows[i] + ")");
                    n++;
                }
            }
            Assert.That(n, Is.GreaterThanOrEqualTo(150), "rooms.json's time_left cases");
        }

        [Test]
        public void PoolIsGodots()
        {
            foreach (object o in Cases("pool"))
            {
                var c = Golden.Obj(o);
                Assert.That(ServerApi.Pool(Golden.Long(c["fee"]), Golden.Long(c["size"])), Is.EqualTo(Golden.Long(c["out"])), "pool(" + c["fee"] + ", " + c["size"] + ")");
            }
        }

        [Test]
        public void CardRulesIsGodots()
        {
            List<object> cases = Cases("card_rules");
            Assert.That(Golden.Str(((GDict)Golden.Input(Golden.Str(Golden.Obj(cases[0])["card"]), false))["rules"]), Is.EqualTo(Golden.HP100_RULES),
                "Golden.HP100_RULES is RoomRules.text(classic(1, \"X\") with hp 100) as Godot writes it");
            GDict hp100 = RoomRules.Classic(1, "X");
            hp100["hp"] = 100L;
            Assert.That(RoomRules.Text(hp100), Is.EqualTo(Golden.HP100_RULES), "RoomRules.Text(Classic(1, \"X\") with hp 100) is Godot's text");
            Golden.NeedRoomRules();
            foreach (object o in cases)
            {
                var c = Golden.Obj(o);
                string card = Golden.Str(c["card"]);
                Assert.That(Golden.Out(ServerApi.CardRules((GDict)Golden.Input(card, false))), Is.EqualTo(Golden.Str(c["out"])), "card_rules(" + card + ")");
            }
        }

        [Test]
        public void CardForAndPaidTagAreGodots()
        {
            var section = Golden.Obj(Golden.Load(GOLDEN)["card_for"]);
            ServerApi api = Api(null);
            api.OpenList = (List<object>)Golden.Input(Golden.Str(section["open_list"]), true);
            foreach (object o in (List<object>)section["cases"])
            {
                var c = Golden.Obj(o);
                string code = Golden.Str(c["code"]), host = Golden.Str(c["host"]);
                Assert.That(Golden.Out(api.CardFor(code, host)), Is.EqualTo(Golden.Str(c["card_for"])), "card_for(\"" + code + "\", \"" + host + "\")");
                Assert.That(api.PaidTag(code, host), Is.EqualTo(Golden.Str(c["paid_tag"])), "paid_tag(\"" + code + "\", \"" + host + "\")");
            }
        }

        // ------------------------------------------------------------------ the calls

        /// fetch_open, fetch_code and fetch_challenge against Godot's answers, call by call: the requests sent (the
        /// method, the path from /v1 on with its query, signed or not), what `done` got, the open list after the call
        /// and how often open_changed had come.
        [Test]
        public void FetchCallsAreGodots()
        {
            GameState names = Names();
            Golden.NeedCards(names);
            using var env = new ServerUrlEnv(TestServer);
            int scenarios = 0;
            foreach (object o in Cases("fetch"))
            {
                var sc = Golden.Obj(o);
                string name = Golden.Str(sc["name"]);
                var http = new FakeHttp();
                ServerApi api = Api(names, http);
                int changed = 0;
                api.OpenChanged += () => changed++;
                int step = 0;
                foreach (object co in (List<object>)sc["calls"])
                {
                    var c = Golden.Obj(co);
                    string fn = Golden.Str(c["fn"]);
                    string at = name + " #" + step++ + " " + fn;
                    if (c["answer"] is List<object> answer)
                        http.Answer((int)Golden.Long(answer[0]), Golden.Str(answer[1]));
                    var got = new List<object>();
                    int sentBefore = http.Sent.Count;
                    switch (fn)
                    {
                        case "fetch_open":
                            api.FetchOpen((bool)c["arg"]);
                            break;
                        case "fetch_code":
                            api.FetchCode(Golden.Str(c["arg"]), (ok, list) => got.Add(new List<object> { ok, list }));
                            break;
                        case "fetch_challenge":
                            api.FetchChallenge(Golden.Str(c["arg"]), (ok, page) => got.Add(new List<object> { ok, page }));
                            break;
                        default:
                            Assert.Fail(at + ": a call rooms.json should not have");
                            break;
                    }
                    var sent = new List<object>();
                    for (int i = sentBefore; i < http.Sent.Count; i++)
                    {
                        HttpReq r = http.Sent[i];
                        sent.Add(new List<object> { r.Method, FakeHttp.PathOf(r), FakeHttp.Headers(r).ContainsKey("X-WA-Sig") });
                    }
                    Assert.That(sent, Is.EqualTo(c["sent"]), at + ": the requests sent");
                    Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(c["done"])), at + ": what done got");
                    Assert.That(Golden.Out(api.OpenList), Is.EqualTo(Golden.Str(c["open_list"])), at + ": the open list after it");
                    Assert.That(changed, Is.EqualTo((int)Golden.Long(c["open_changed"])), at + ": open_changed so far");
                }
                scenarios++;
            }
            Assert.That(scenarios, Is.EqualTo(20), "rooms.json's fetch scenarios");
        }
    }
}
