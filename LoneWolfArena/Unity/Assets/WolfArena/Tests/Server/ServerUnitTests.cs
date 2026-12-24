using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// tests/server_unit.gd (pin 19eeff1): one [Test] per Godot test function, the same name, each check with its
    /// Godot message. This file: the parts of ServerApi's base (STEP 1b); ServerUnitTests.Queue.cs: the request
    /// machine's (STEP 1c). _signing's static checks are Wa1Tests', _base_path's ServerSigningTests.BasePath; the
    /// rest of the functions come with the later steps (Tools/ported_from/server.txt lists them).
    /// </summary>
    [Category("Golden")]
    public partial class ServerUnitTests
    {
        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static List<object> List(params object[] items) => new List<object>(items);

        static bool Same(object a, object b) => GV.Equal(a, b);

        /// _texts: err_text, coins_text, the ledger's rows (clean_ledger, ledger_word), the built-in packs (pack_text,
        /// ids, priced_right). (Its LobbyCoins checks: STEP 4.) "accounts" has words of its own here (ServerApi.NoAccount.cs).
        [Test]
        public void Texts()
        {
            Golden.NeedMath();
            Assert.That(ServerApi.ErrText("coins") == "NOT ENOUGH COINS" && ServerApi.ErrText("busy") == "YOU ARE ALREADY IN A PAID CHALLENGE"
                && ServerApi.ErrText("full") == "ROOM FULL" && ServerApi.ErrText("unpaid") == "SOME PLAYERS HAVE NOT PAID"
                && ServerApi.ErrText("state") == "THIS CHALLENGE IS CLOSED" && ServerApi.ErrText("slow") == "TOO MANY REQUESTS, TRY LATER"
                && ServerApi.ErrText("accounts") == ServerApi.CROWDED_TEXT && ServerApi.ErrText("invited") == "ALREADY INVITED"
                && ServerApi.ErrText("soon") == "PAYMENT COMING SOON" && ServerApi.ErrText("whatever") == "SERVER NOT REACHABLE" && ServerApi.ErrText("") == ""
                && ServerApi.ErrText("code") == "CODE NOT FOUND" && ServerApi.ErrText("self") == "THIS IS YOUR OWN CODE"
                && ServerApi.ErrText("closed") == "COINS MOVED TO ANOTHER PHONE", "server: every error code in words (design/SERVER.txt)");
            foreach (string e in new[] { "bad", "big", "route", "method", "server", "none", "host", "player" })
                Assert.That(ServerApi.ErrText(e), Is.EqualTo(ServerApi.NO_ANSWER), "server: the other codes: SERVER NOT REACHABLE (" + e + ")");
            Assert.That(ServerApi.MATCH_MAX_MS == 30 * 60000 && ServerApi.OPEN_MAX_MS <= ServerApi.MATCH_MAX_MS, "server: a paid room holds a fee 30 minutes at most");
            Assert.That(ServerApi.CoinsText(-1) == "--" && ServerApi.CoinsText(0) == "0" && ServerApi.CoinsText(1250) == "1250", "server: the coin pill's text");
            Assert.That(ServerApi.LedgerWord("prize") == "PRIZE" && ServerApi.LedgerWord("odd") == "ODD"
                && Same(ServerApi.CleanLedger(List(Dict("d", 5L, "kind", "daily", "at", 3L, "bal", 9L), Dict("x", 1L), "no")),
                    List(Dict("d", 5L, "kind", "daily", "ref", "", "at", 3L, "bal", 9L))),
                "server: the ledger's rows cleaned and named");
            var texts = new List<string>();
            var ids = new List<string>();
            foreach (object p in ServerApi.PacksValue())
            {
                texts.Add(ServerApi.PackText((GDict)p));
                ids.Add(GV.Str(((GDict)p)["id"]));
            }
            Assert.That(texts, Is.EqualTo(new[] { "10 COINS ₹10", "50 COINS ₹50", "100 COINS ₹100", "500 COINS ₹500" }),
                "server: BUY COINS shows the 10, 50, 100 and 500 packs with their prices");
            Assert.That(ids, Is.EqualTo(new[] { "p10", "p50", "p100", "p500" }),
                "server: the built-in packs have the server's new ids (1.12.0 and 1.13.0's c10 ... c1000 are never sold again)");
            bool sameRate = true;
            foreach (var p in ServerApi.PACKS)
                sameRate &= (double)p.inr == (double)p.coins * ServerApi.DIAMOND_INR;
            Assert.That(ServerApi.DIAMOND_INR == 1 && sameRate && ServerApi.PricedRight(ServerApi.PacksValue()),
                "server: the built-in packs sell a coin for what a diamond pays out (1 coin = 1 diamond = ₹1)");
            Assert.That(!ServerApi.PricedRight(List(Dict("coins", 10L, "inr", 10.0), Dict("coins", 100L, "inr", 10.0)))
                && !ServerApi.PricedRight(List(Dict("coins", 1000L, "inr", 999.5)))
                && ServerApi.PricedRight(List(Dict("coins", 120L, "inr", 150.0))) && !ServerApi.PricedRight(List(Dict("coins", 0L, "inr", 5L)))
                && !ServerApi.PricedRight(List(Dict("coins", 5L))) && !ServerApi.PricedRight(List("x")),
                "server: a pack that sells a coin for less than a diamond pays out is not priced right");
            Assert.That(ServerApi.PackText(Dict("coins", 50L, "inr", 4.5)) == "50 COINS ₹4.50" && ServerApi.PackText(Dict("coins", 20L, "inr", "2.00")) == "20 COINS ₹2",
                "server: a pack's price with paise (the server's packs)");
        }

        /// _packs_match_server: the built-in packs (what BUY COINS shows until GET /v1/status answers) are the
        /// server's own default (server/src/config.js PACKS): the same ids, coins and prices, so the first BUY of a
        /// run never names a pack the server does not sell, nor shows a price it does not charge.
        [Test, Category("NotOnThePhone")]   // (it reads the server's code)
        public void PacksMatchServer()
        {
            string js = ServerConfigJs();
            if (js == null)
                Assert.Ignore("LoneWolfArena/server/src/config.js is neither above this folder nor named by " + ServerCode.EnvName
                    + " (a Unity slot mirrors only the Unity project): dotnet runs this");
            int at = js.IndexOf("export const PACKS", System.StringComparison.Ordinal);
            string block = at >= 0 ? js.Substring(at) : "";
            int end = block.IndexOf("]);", System.StringComparison.Ordinal);
            block = end >= 0 ? block.Substring(0, end) : block;
            var server = new List<string>();
            foreach (Match m in Regex.Matches(block, "id:\\s*'([a-z0-9_-]+)',\\s*coins:\\s*(\\d+),\\s*inr:\\s*'(\\d+(?:\\.\\d+)?)'"))
            {
                double inr = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                server.Add(m.Groups[1].Value + " " + m.Groups[2].Value + " " + inr.ToString("R", CultureInfo.InvariantCulture));
            }
            var game = new List<string>();
            foreach (var p in ServerApi.PACKS)
                game.Add(p.id + " " + p.coins.ToString(CultureInfo.InvariantCulture) + " " + ((double)p.inr).ToString("R", CultureInfo.InvariantCulture));
            Assert.That(server, Is.Not.Empty);
            Assert.That(game, Is.EqualTo(server), "server: the built-in packs are the server's default packs (server/src/config.js)");
        }

        /// _cfg_clean: GET /v1/status's cfg cleaned key by key (types, ranges, list sizes; the defaults else).
        [Test]
        public void CfgClean()
        {
            Golden.NeedMath();
            GDict d = ServerApi.DefaultCfg();
            Assert.That(Same(ServerApi.CleanCfg(null), d) && Same(ServerApi.CleanCfg("x"), d) && Same(ServerApi.CleanCfg(new GDict()), d)
                && Same(ServerApi.CleanCfg(List(1L)), d), "cfg: nothing (an old server) or not a Dictionary: the built-in defaults");
            Assert.That(Same(d["fees"], List(5L, 10L, 20L, 30L, 40L, 50L)) && Same(d["packs"], ServerApi.PacksValue()) && Same(d["withdraw_amounts"], List(100L))
                && Same(d["features"], Dict("buy", true, "paid", true, "withdraw", true, "gift", true, "direct_strangers", true)) && GV.Str(d["notice"]) == "" && GV.Str(d["maintenance"]) == ""
                && GV.Int(d["min_version_code"]) == 0 && GV.Str(d["update_url"]) == "" && GV.Int(d["signup_bonus"]) == 10 && Same(d["gift_amounts"], List(1L, 5L, 10L))
                && GV.Int(d["gift_daily_max"]) == 50 && GV.Int(d["max_accounts"]) == 100 && GV.Int(d["chat_keep_h"]) == 24,
                "cfg: the defaults (withdraw 100 only, a welcome bonus of 10, gifts of 1, 5, 10 up to 50 a day, everything on)");
            GDict good = Dict("fees", List(50L, 10L, 10L, 25L), "packs", List(Dict("id", "p_1", "coins", 120L, "inr", "12.50"), Dict("id", "big-2", "coins", 1000L, "inr", 99L)),
                "withdraw_amounts", List(200L, 100L), "features", Dict("buy", false, "gift", false), "notice", "  Double prizes\ttonight!\n  ",
                "maintenance", "", "min_version_code", 31L, "update_url", "https://wa-dl.wolfarena.workers.dev/wolf-arena", "chat_keep_h", 48L, "max_accounts", 250L,
                "signup_bonus", 0L, "gift_amounts", List(5L, 1L), "gift_daily_max", 20L, "something_new", Dict("a", 1L));
            GDict c = ServerApi.CleanCfg(good);
            Assert.That(Same(c["fees"], List(10L, 25L, 50L)) && Same(c["withdraw_amounts"], List(100L, 200L)) && Same(c["gift_amounts"], List(1L, 5L)),
                "cfg: number lists kept once each, in rising order");
            Assert.That(Same(c["packs"], List(Dict("id", "p_1", "coins", 120L, "inr", 12.5), Dict("id", "big-2", "coins", 1000L, "inr", 99.0))),
                "cfg: the packs taken, the price a number");
            Assert.That(Same(c["features"], Dict("buy", false, "paid", true, "withdraw", true, "gift", false, "direct_strangers", true)), "cfg: a part not said stays on");
            Assert.That(GV.Str(c["notice"]) == "Double prizes tonight!" && GV.Int(c["min_version_code"]) == 31 && GV.Str(c["update_url"]) == "https://wa-dl.wolfarena.workers.dev/wolf-arena"
                && GV.Int(c["chat_keep_h"]) == 48 && GV.Int(c["max_accounts"]) == 250 && GV.Int(c["signup_bonus"]) == 0 && GV.Int(c["gift_daily_max"]) == 20
                && !c.Has("something_new") && c.Keys().Count == d.Keys().Count, "cfg: texts on one line, numbers in range kept, keys this build does not know left out");
            GDict bad = Dict("fees", List(5L, "10"), "packs", List(Dict("id", "UPPER", "coins", 10L, "inr", 1L)), "withdraw_amounts", List(0L),
                "features", Dict("buy", "no", "paid", 0L), "notice", 42L, "maintenance", List("x"), "min_version_code", "31", "update_url", "http://example.com",
                "chat_keep_h", 0L, "max_accounts", -1L, "signup_bonus", 2.5, "gift_amounts", List(1L, 2L, 3L, 4L, 5L, 6L, 7L, 8L, 9L), "gift_daily_max", 1e12);
            Assert.That(Same(ServerApi.CleanCfg(bad), d), "cfg: a wrong type, a number out of range or a list too long: that key's default");
            // The game's own switch in cfg.features: a free match's direct path with players who are not friends
            // (Cloud.direct_peer_ok in the Godot game). Only false switches it off; not said, or not a bool: on.
            System.Func<GDict, bool> strangers = f => GV.Truthy(((GDict)ServerApi.CleanCfg(Dict("features", f))["features"])["direct_strangers"]);
            Assert.That(!strangers(Dict("direct_strangers", false)) && strangers(Dict("direct_strangers", true)) && strangers(Dict("direct_strangers", "false"))
                && strangers(Dict("direct_strangers", 0L)) && strangers(Dict("buy", false)),
                "cfg: features.direct_strangers: false switches it off; true, not said or not a bool: on");
            var sw = new ServerApi(null, new TestClock(), null, null, null);
            Assert.That(sw.DirectStrangers(), "cfg: the direct path with players who are not friends is on by default (no settings yet)");
            sw.SetCfg(ServerApi.CleanCfg(Dict("features", Dict("direct_strangers", false, "buy", true))));
            Assert.That(!sw.DirectStrangers() && sw.Feature("buy") && sw.ClosedWhy("buy") == "", "cfg: switched off by the server, nothing else changes");
            sw.SetCfg(ServerApi.CleanCfg(new GDict()));
            Assert.That(sw.DirectStrangers(), "cfg: a server that does not say it: on (as before 1.14.1)");
            Assert.That(Same(ServerApi.CleanAmounts(List(1L, 2.0, 3L), 10, 8), List(1L, 2L, 3L)) && ServerApi.CleanAmounts(List(1L, 2.5), 10, 8).Count == 0
                && ServerApi.CleanAmounts(List(11L), 10, 8).Count == 0 && ServerApi.CleanAmounts(List(), 10, 8).Count == 0 && ServerApi.CleanAmounts(null, 10, 8).Count == 0
                && ServerApi.CleanAmounts(List(1L, null), 10, 8).Count == 0 && ServerApi.CleanAmounts(List(true), 10, 8).Count == 0,
                "cfg: a list of whole numbers in range, else none");
            System.Func<string, object, GDict> pk = (k, v) => { GDict p = Dict("id", "a", "coins", 10L, "inr", 1L); p[k] = v; return p; };
            GDict pack = Dict("id", "a", "coins", 10L, "inr", 1L);
            Assert.That(ServerApi.CleanPacks(List(pack, pack)).Count == 0 && ServerApi.CleanPacks(List(pk("id", new string('x', (int)ServerApi.PACK_ID_MAX + 1)))).Count == 0
                && ServerApi.CleanPacks(List(pk("coins", 0L))).Count == 0 && ServerApi.CleanPacks(List(pk("inr", "abc"))).Count == 0
                && ServerApi.CleanPacks(List(pk("inr", 0.5))).Count == 0 && ServerApi.CleanPacks(List(pk("id", "a b"))).Count == 0
                && ServerApi.CleanPacks(List("a")).Count == 0 && ServerApi.CleanPacks(List(pack)).Count == 1
                && ServerApi.CleanPacks(List(pack, pk("id", "b"), pk("id", "c"), pk("id", "d"), pk("id", "e"), pk("id", "f"), pk("id", "g"), pk("id", "h"), pk("id", "i"))).Count == 0,
                "cfg: a pack list with any broken pack, or more than PACKS_MAX, is not taken");
            string longText = new string('N', (int)ServerApi.CFG_TEXT_MAX + 40);
            Assert.That(ServerApi.CleanText(longText, ServerApi.CFG_TEXT_MAX).Length == ServerApi.CFG_TEXT_MAX && ServerApi.CleanText("a\u0001b c", 20) == "a b c"
                && ServerApi.CleanText(null, 20) == "", "cfg: a text kept printable, on one line, at most CFG_TEXT_MAX");
            string dl = "https://" + ServerApi.UPDATE_HOSTS[0];
            string host = dl.Substring(8);
            Assert.That(ServerApi.UPDATE_HOSTS, Is.EqualTo(new[] { "wa-dl.wolfarena.workers.dev" }), "cfg: the update link's one host is the game's download site");
            var wrong = new List<string>();
            foreach (string u in new[] { dl + "/TOKEN_-9/WolfArena-1.14.1.apk", dl + "/", dl, dl + "?v=32", dl + "#new", dl + "/x?a=1" })
            {
                if (ServerApi.CleanUrl(u) != u)
                    wrong.Add(u);
            }
            Assert.That(wrong, Is.Empty, "cfg: the update link on the download site is kept as sent");
            foreach (string u in new[] { "https://example.com/x?a=1", "http://example.com", "javascript:alert(1)", "https://a@example.com", "https://localhost/x",
                "https://example.com/a b", "https://" + new string('x', 400) + ".com", "http://" + host + "/", dl + ".example.com/", "https://x" + host + "/",
                "https://example.com/" + host, "https://example.com?" + host, dl + ":8443/x", dl + ":443/", "https://me@" + host + "/",
                dl + "@example.com/", dl + "\\@example.com/", GStr.ToUpper(dl) + "/", "https://" + GStr.ToUpper(host) + "/", dl + "./", dl + "/a b",
                dl + "/\"x\"", dl + "/\u00e9", dl + "/" + new string('x', 400), "https://", "https:///x", "", " " + dl + "/" })
            {
                if (ServerApi.CleanUrl(u) != "")
                    wrong.Add(u);
            }
            Assert.That(wrong.Count == 0 && ServerApi.CleanUrl(5L) == "" && ServerApi.CleanUrl(null) == "", Is.True,
                "cfg: any other update link is dropped: another host, a look-alike, a port, a user name, odd characters (" + string.Join(", ", wrong) + ")");
            Assert.That(ServerApi.CleanInt(31.0, 0, 100, -1) == 31 && ServerApi.CleanInt(31.5, 0, 100, -1) == -1 && ServerApi.CleanInt("31", 0, 100, -1) == -1
                && ServerApi.CleanInt(101L, 0, 100, -1) == -1 && ServerApi.CleanInt(true, 0, 100, -1) == -1, "cfg: a whole number in range, else the default");
        }

        /// _cfg_priced: withdrawals closed while a pack sells a coin for less than a diamond pays out (withdraw_priced),
        /// open again once every coin is sold for at least that; a maintenance says its own text first.
        [Test]
        public void CfgPriced()
        {
            Golden.NeedMath();
            var api = new ServerApi(null, new TestClock(), null, null, null);
            Assert.That(api.WithdrawPriced() && api.ClosedWhy("withdraw") == "", "cfg: the built-in packs: withdrawals open");
            int changed = 0;
            api.ConfigChanged += () => changed++;
            api.SetCfg(ServerApi.CleanCfg(Dict("packs", List(Dict("id", "p10", "coins", 10L, "inr", 1L), Dict("id", "p100", "coins", 100L, "inr", 10L)))));
            Assert.That(!api.WithdrawPriced() && api.Feature("withdraw") && api.ClosedWhy("withdraw") == ServerApi.OFF_TEXT["withdraw"]
                && api.ClosedWhy("buy") == "" && api.ClosedWhy("paid") == "" && changed == 1,
                "cfg: 10 coins for ₹1 while a diamond pays ₹1: withdrawals closed (switched off), buying and paid rooms still open");
            api.SetCfg(ServerApi.CleanCfg(Dict("packs", List(Dict("id", "p10", "coins", 10L, "inr", 10L), Dict("id", "p120", "coins", 120L, "inr", 150L)))));
            Assert.That(api.WithdrawPriced() && api.ClosedWhy("withdraw") == "" && changed == 2, "cfg: every coin sold for at least ₹1: withdrawals open again");
            api.SetCfg(ServerApi.CleanCfg(Dict("maintenance", "Back soon", "packs", List(Dict("id", "p10", "coins", 10L, "inr", 1L)))));
            Assert.That(api.ClosedWhy("withdraw") == "Back soon", "cfg: a maintenance still says its own text first");
        }

        /// _version: UPDATE NEEDED against the version this build stands for (InstalledCode: Godot's VERSION_CODE until a
        /// release of this game is in BuildInfo's table), and the server's account limit in SERVER IS FULL.
        /// (VERSION_CODE against export_presets.cfg: ServerConstsTests, through BuildInfo, core's copy of it.)
        [Test]
        public void Version()
        {
            Golden.NeedMath();
            var api = new ServerApi(null, new TestClock(), null, null, null);
            long mine = api.InstalledCode;
            Assert.That(!api.UpdateNeeded() && api.UpdateUrl() == "", "cfg: no minimum version: no update needed");
            api.SetCfg(ServerApi.CleanCfg(Dict("min_version_code", mine)));
            Assert.That(!api.UpdateNeeded(), "cfg: this very version: no update needed");
            api.SetCfg(ServerApi.CleanCfg(Dict("min_version_code", mine + 1, "update_url", "https://wa-dl.wolfarena.workers.dev/get")));
            Assert.That(api.UpdateNeeded() && api.UpdateUrl() == "https://wa-dl.wolfarena.workers.dev/get", "cfg: a newer one asked: UPDATE NEEDED, with its link");
            api.SetCfg(ServerApi.CleanCfg(Dict("min_version_code", mine + 1, "update_url", "https://example.com/get")));
            Assert.That(api.UpdateNeeded() && api.UpdateUrl() == "", "cfg: a link to another site: UPDATE NEEDED without a link");
            api.SetCfg(ServerApi.CleanCfg(Dict("max_accounts", 250L)));
            Assert.That(api.FullText().Contains("250 PLAYERS MAX") && api.FullText().Contains("ASKS AGAIN THE NEXT TIME IT STARTS") && !api.FullText().Contains("OWNER")
                && GStr.Format(ServerApi.SERVER_FULL_FMT, ServerApi.MAX_ACCOUNTS) == ServerApi.SERVER_FULL_TEXT, "cfg: SERVER IS FULL says the server's own limit");
        }

        /// LoneWolfArena/server/src/config.js: above the test's folder (dotnet: the worktree), else LW_SERVER_CODE's (a
        /// Unity slot: ServerCode) [sp-release]; null when neither has it.
        static string ServerConfigJs()
        {
            string tree = ServerCode.Tree();
            string path = tree == null ? null : Path.Combine(tree, "server", "src", "config.js");
            return path != null && File.Exists(path) ? File.ReadAllText(path) : null;
        }
    }
}
