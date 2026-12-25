using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// STEP 2b against Godot's own answers (Goldens/Server/shop.json, made by make_shop.gd from scripts/server_api.gd
    /// at the pin with Godot 4.7.2): WITHDRAW's UPI ID (clean_upi), BUY COINS' order (clean_order), the orders kept on
    /// this phone (clean_orders; kept_orders over the files Godot read; the bytes keep_order and mark_order leave, step
    /// by step), the fees (fees, fee_choices, create_fees, pick_fee), pack_of, and TRANSACTIONS (clean_reason,
    /// no_wd_state, cut_words, tx_words, clean_tx_order, clean_withdrawal, tx_items with tx_filter, tx_parts and
    /// tx_reason on each result, tx_status, tx_reason), each case as Godot gave it; and the orders' file Godot wrote
    /// (files.json "orders", Goldens/Server/files/server_last_order.json): written here byte for byte the same, and
    /// read back as Godot reads it.
    /// </summary>
    [Category("Golden")]
    public class ServerShopGoldenTests
    {
        const string GOLDEN = "shop.json";

        static List<object> Cases(string key) => Golden.List(GOLDEN, key);

        static Dictionary<string, object> Section(string key) => Golden.Obj(Golden.Load(GOLDEN)[key]);

        static ServerApi Api(MemoryFiles files, TestClock clock = null, TestLog log = null) =>
            new ServerApi(null, clock ?? new TestClock(), files, null, log ?? new TestLog()) { Cloud = new GoldenCloud(), OrdersChecked = true };

        [SetUp]
        [TearDown]
        public void ForgetQuarantines() => CarryOver.ResetForTests();     // (CarryOver.Lines: this run's, static)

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

        // ------------------------------------------------------------------ WITHDRAW's UPI ID

        [Test]
        public void CleanUpiIsGodotsForEveryTypedId()
        {
            foreach (object c in Cases("clean_upi"))
            {
                var o = Golden.Obj(c);
                string typed = Golden.Str(o["in"]);
                Assert.That(ServerApi.CleanUpi(typed), Is.EqualTo(Golden.Str(o["out"])), "clean_upi(" + Golden.Out(typed) + ")");
            }
        }

        // ------------------------------------------------------------------ BUY COINS: an order

        /// Every case is one Godot reads without a script error, so none is left out as odd here.
        [Test]
        public void CleanOrderIsGodotsForEveryAnswer()
        {
            Golden.NeedMath();                       // (clampi)
            foreach (object c in Cases("clean_order"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                long ticks = Golden.Long(o["ticks"]);
                GDict got = ServerApi.CleanOrder((GDict)Golden.Input(input, false), ticks, out bool odd);
                Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(o["out"])), "clean_order(" + input + ", " + ticks + ")");
                Assert.That(odd, Is.False, "clean_order(" + input + "): Godot reads it, so it is not left out as odd");
            }
        }

        // ------------------------------------------------------------------ the orders kept on this phone

        [Test]
        public void CleanOrdersIsGodotsForEveryList()
        {
            foreach (object c in Cases("clean_orders"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                long now = Golden.Long(o["now"]);
                List<object> got = ServerApi.CleanOrders(Golden.Input(input, false), now, out int odd);
                Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(o["out"])), "clean_orders(" + input + ", " + now + ")");
                Assert.That(odd, Is.EqualTo(0), "clean_orders(" + input + "): Godot reads every order, so none is left out as odd");
            }
        }

        /// A golden case's file and .bak ("main" / "bak": UTF-8 text, its "<TODAY>" today's date; "main_hex": bytes) put
        /// at `path`.
        static void Put(MemoryFiles files, string path, Dictionary<string, object> c, string today)
        {
            foreach (var pair in new[] { ("main", path), ("bak", path + ".bak") })
            {
                if (c.TryGetValue(pair.Item1 + "_hex", out object hex))
                    files.Files[pair.Item2] = GStr.HexDecode(Golden.Str(hex));
                else if (c.TryGetValue(pair.Item1, out object text))
                    files.Put(pair.Item2, Golden.Str(text).Replace("<TODAY>", today));
            }
        }

        /// A case's files (for the messages): its "main", "main_hex" and "bak" as the golden has them.
        static string Describe(Dictionary<string, object> c)
        {
            var parts = new List<string>();
            foreach (string key in new[] { "main", "main_hex", "bak" })
            {
                if (c.TryGetValue(key, out object v))
                    parts.Add(key + " " + Golden.Out(v));
            }
            return parts.Count > 0 ? string.Join(", ", parts) : "no file";
        }

        /// kept_orders over the files Godot read (its own v2 file at the edges of a day and of the clock's 10 minutes
        /// ahead, 1.12's single order of today and of another day, odd types, a later version's file, a file that is
        /// not JSON next to a good .bak, a byte order mark, no file): each clock's answer Godot's. (What this build
        /// does more with a later version's file or one it cannot read: ServerShopCarryOverTests.)
        [Test]
        public void KeptOrdersReadsEveryFileAsGodot()
        {
            Dictionary<string, object> section = Section("kept_orders");
            string today = Golden.Str(section["today"]);
            const string path = "user://shop_golden_kept.json";
            foreach (object c in (List<object>)section["cases"])
            {
                var o = Golden.Obj(c);
                var files = new MemoryFiles();
                Put(files, path, o, today);
                ServerApi api = Api(files);
                api.OrderPath = path;
                api.TodayForTests = () => today;
                var nows = (List<object>)o["now"];
                var want = (List<object>)o["kept_orders"];
                Assert.That(want.Count, Is.EqualTo(nows.Count));
                for (int i = 0; i < nows.Count; i++)
                {
                    long now = Golden.Long(nows[i]);
                    Assert.That(Golden.Out(api.KeptOrders(now)), Is.EqualTo(Golden.Str(want[i])), "kept_orders(" + now + ") of " + Describe(o));
                }
            }
        }

        /// keep_order and mark_order over a run of orders (12 kept: the newest ORDERS_MAX stay; one kept again; states
        /// marked, the same twice, an unknown order, a state the server never sends; texts JSON escapes): after each
        /// step the file's bytes, its .bak (the bytes an earlier step left), no .tmp, and what last_order and
        /// open_orders say, as Godot's; drop_order leaves none of the three.
        [Test]
        public void KeepOrderAndMarkOrderWriteGodotsBytes()
        {
            Dictionary<string, object> section = Section("keep_order");
            string path = Golden.Str(section["path"]);
            var steps = (List<object>)section["steps"];
            var files = new MemoryFiles();
            var clock = new TestClock();
            ServerApi api = Api(files, clock);
            api.OrderPath = path;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = Golden.Obj(steps[i]);
                string what;
                if (Golden.Str(s["op"]) == "keep")
                {
                    var order = (GDict)Godot(s["order"]);
                    clock.UnixMs = Golden.Long(s["at"]);     // (Cloud.unix_ms() when Godot kept it)
                    api.KeepOrder(order);
                    what = "keep_order(" + Golden.Out(order) + ")";
                }
                else
                {
                    api.MarkOrder(Golden.Str(s["oid"]), Golden.Str(s["state"]));
                    what = "mark_order(" + Golden.Out(s["oid"]) + ", " + Golden.Out(s["state"]) + ")";
                }
                string step = "step " + i + ", " + what;
                Assert.That(files.Text(path), Is.EqualTo(s["text"] == null ? null : Golden.Str(s["text"])), "the file after " + step);
                long bak = Golden.Long(s["bak"]);
                Assert.That(files.Text(path + ".bak"), Is.EqualTo(bak < 0 ? null : Golden.Str(Golden.Obj(steps[(int)bak])["text"])),
                    "its .bak after " + step + " (the bytes of step " + bak + ")");
                Assert.That(files.Exists(path + ".tmp"), Is.EqualTo((bool)s["tmp"]), "a .tmp after " + step);
                Assert.That(Golden.Out(api.LastOrder()), Is.EqualTo(Golden.Str(s["last_order"])), "last_order after " + step);
                Assert.That(Golden.Out(api.OpenOrders()), Is.EqualTo(Golden.Str(s["open_orders"])), "open_orders after " + step);
            }
            api.DropOrder();
            Assert.That(files.Exists(path) || files.Exists(path + ".bak") || files.Exists(path + ".tmp"), Is.False, "drop_order leaves none of the three");
            Assert.That(CarryOver.Lines(), Is.Empty, "nothing quarantined");
        }

        static byte[] GodotFile(string name) => File.ReadAllBytes(Path.Combine(Golden.Root(), "Server", "files", name));

        /// files.json "orders": the two BUY COINS orders Godot kept (clean_order's, at the clock it took each), then the
        /// first one paid: the same bytes, the file before as .bak.
        [Test]
        public void TheOrdersFileIsWrittenAsGodotWroteIt()
        {
            var orders = Golden.Obj(Golden.Load("files.json")["orders"]);
            string path = Golden.Str(orders["path"]);
            Assert.That(path, Is.EqualTo(ServerApi.ORDER_PATH));
            var files = new MemoryFiles();
            var clock = new TestClock();
            ServerApi api = Api(files, clock);
            var cleaned = (List<object>)orders["clean_order"];
            var ats = (List<object>)orders["keep_order_at"];
            Assert.That(cleaned.Count, Is.EqualTo(ats.Count));
            for (int i = 0; i < cleaned.Count; i++)
            {
                clock.UnixMs = Golden.Long(ats[i]);
                api.KeepOrder((GDict)Godot(cleaned[i]));
            }
            var mark = (List<object>)orders["mark_order"];
            api.MarkOrder(Golden.Str(mark[0]), Golden.Str(mark[1]));
            Assert.That(files.Files[path], Is.EqualTo(GodotFile("server_last_order.json")), "server_last_order.json as Godot wrote it");
            Assert.That(files.Files[path + ".bak"], Is.EqualTo(GodotFile("server_last_order.json.bak")), "server_last_order.json.bak as Godot wrote it");
            Assert.That(files.Exists(path + ".tmp"), Is.False, "no .tmp left");
        }

        /// /v1/buy's two answers of files.json cleaned as Godot cleaned them (clean_order at the ticks 0).
        [Test]
        public void TheOrdersFilesAnswersAreCleanedAsGodotCleanedThem()
        {
            Golden.NeedMath();                       // (clampi)
            var orders = Golden.Obj(Golden.Load("files.json")["orders"]);
            var answers = (List<object>)orders["answers"];
            var cleaned = (List<object>)orders["clean_order"];
            Assert.That(answers.Count, Is.EqualTo(cleaned.Count));
            for (int i = 0; i < answers.Count; i++)
            {
                string answer = Golden.Str(answers[i]);
                Assert.That(Golden.Out(ServerApi.CleanOrder((GDict)Golden.Input(answer, false), 0)), Is.EqualTo(Golden.Out(Godot(cleaned[i]))),
                    "clean_order(" + answer + ", 0)");
            }
        }

        /// Godot's file read here as the Godot game reads it: the file first (newest first), its .bak when the file is
        /// gone; past ORDERS_AGE_MS none.
        [Test]
        public void GodotsOrdersFileIsReadAsGodotReadsIt()
        {
            var files = new MemoryFiles();
            foreach (string name in new[] { "server_last_order.json", "server_last_order.json.bak" })
                files.Files["user://" + name] = GodotFile(name);
            var clock = new TestClock { UnixMs = Golden.OrderAt(1) + 60000 };
            ServerApi api = Api(files, clock);
            List<object> kept = api.KeptOrders();
            Assert.That(kept.Count == 2 && GV.Str(((GDict)kept[0])["oid"]) == "WA76543210FEDCBA9876543210" && GV.Str(((GDict)kept[1])["state"]) == "paid", Is.True,
                "the file's two orders, newest first, the first one paid: " + Golden.Out(kept));
            Assert.That(api.OpenOrders().Count == 1 && GV.Str(api.LastOrder()["oid"]) == "WA76543210FEDCBA9876543210", Is.True, "one still open, the newest last");
            files.Files.Remove(ServerApi.ORDER_PATH);
            Assert.That(api.OpenOrders().Count, Is.EqualTo(2), "no file: its .bak (both pending)");
            clock.UnixMs = Golden.OrderAt(0) + ServerApi.ORDERS_AGE_MS + 1;
            Assert.That(Golden.Out(api.KeptOrders()), Is.EqualTo("[{\"at\":" + Golden.OrderAt(1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"coins\":50,\"inr\":\"50.50\",\"oid\":\"WA76543210FEDCBA9876543210\",\"pack\":\"p50\",\"state\":\"pending\"}]"),
                "a day later: the older order gone");
            Assert.That(CarryOver.Lines(), Is.Empty, "nothing quarantined");
        }

        // ------------------------------------------------------------------ the fees and the packs

        static void CheckFees(ServerApi api, Dictionary<string, object> row)
        {
            string cfg = Golden.Str(row["cfg"]);
            Assert.That(Golden.Out(api.Fees()), Is.EqualTo(Golden.Str(row["fees"])), "fees() with " + cfg);
            Assert.That(Golden.Out(api.FeeChoices()), Is.EqualTo(Golden.Str(row["fee_choices"])), "fee_choices() with " + cfg);
            Assert.That(Golden.Out(api.CreateFees(true)), Is.EqualTo(Golden.Str(row["create_fees_paid"])), "create_fees(true) with " + cfg);
            Assert.That(Golden.Out(api.CreateFees(false)), Is.EqualTo(Golden.Str(row["create_fees_free"])), "create_fees(false) with " + cfg);
            foreach (object p in (List<object>)row["pick_fee"])
            {
                var pick = (List<object>)p;
                Assert.That(api.PickFee(Golden.Long(pick[0])), Is.EqualTo(Golden.Long(pick[1])), "pick_fee(" + Golden.Long(pick[0]) + ") with " + cfg);
            }
        }

        /// The fee functions over each settings state's fees as set_cfg took them (Godot's fees(): clean_cfg's, which
        /// FeesFollowTheServersSettingsAsGodot checks too).
        [Test]
        public void FeesAreGodotsInEverySettingsState()
        {
            foreach (object c in Cases("fees"))
            {
                var row = Golden.Obj(c);
                ServerApi api = Api(new MemoryFiles());
                GDict cfg = ServerApi.DefaultCfg();
                cfg["fees"] = Golden.Input(Golden.Str(row["fees"]), true);
                api.SetCfg(cfg);
                CheckFees(api, row);
            }
        }

        /// The same from the server's settings themselves (clean_cfg, then set_cfg), and a settings Dictionary with no
        /// fees at all (set_cfg takes what it is given).
        [Test]
        public void FeesFollowTheServersSettingsAsGodot()
        {
            Golden.NeedMath();                       // (clean_cfg: clean_int, clean_packs)
            foreach (object c in Cases("fees"))
            {
                var row = Golden.Obj(c);
                string text = Golden.Str(row["cfg"]);
                ServerApi api = Api(new MemoryFiles());
                GDict cfg;
                if (text == "empty")
                {
                    cfg = ServerApi.DefaultCfg();    // (make_shop.gd: default_cfg() with its fees [])
                    cfg["fees"] = new List<object>();
                }
                else
                    cfg = ServerApi.CleanCfg(Golden.Input(text, false));
                api.SetCfg(cfg);
                CheckFees(api, row);
            }
        }

        static void CheckPacks(ServerApi api, Dictionary<string, object> row)
        {
            foreach (object p in (List<object>)row["pack_of"])
            {
                var ask = (List<object>)p;
                string id = Golden.Str(ask[0]);
                Assert.That(Golden.Out(api.PackOf(id)), Is.EqualTo(Golden.Str(ask[1])), "pack_of(" + Golden.Out(id) + ") with " + Golden.Str(row["cfg"]));
            }
        }

        /// pack_of with the built-in packs (the settings before GET /v1/status answers: default_cfg, which clean_cfg
        /// gives for "{}").
        [Test]
        public void PackOfIsGodotsWithTheBuiltInPacks()
        {
            var row = Golden.Obj(Cases("pack_of")[0]);
            Assert.That(Golden.Str(row["cfg"]), Is.EqualTo("{}"));
            ServerApi api = Api(new MemoryFiles());
            api.SetCfg(ServerApi.DefaultCfg());
            CheckPacks(api, row);
        }

        [Test]
        public void PackOfIsGodotsInEverySettingsState()
        {
            Golden.NeedMath();                       // (clean_cfg: clean_packs)
            foreach (object c in Cases("pack_of"))
            {
                var row = Golden.Obj(c);
                ServerApi api = Api(new MemoryFiles());
                api.SetCfg(ServerApi.CleanCfg(Golden.Input(Golden.Str(row["cfg"]), false)));
                CheckPacks(api, row);
            }
        }

        // ------------------------------------------------------------------ TRANSACTIONS' helpers

        [Test]
        public void CleanReasonIsGodotsForEveryText()
        {
            foreach (object c in Cases("clean_reason"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                Assert.That(ServerApi.CleanReason(Golden.Input(input, false)), Is.EqualTo(Golden.Str(o["out"])), "clean_reason(" + input + ")");
            }
        }

        [Test]
        public void NoWdStateIsGodotsForEveryReason()
        {
            foreach (object c in Cases("no_wd_state"))
            {
                var o = Golden.Obj(c);
                string r = Golden.Str(o["in"]);
                Assert.That(ServerApi.NoWdState(r), Is.EqualTo(Golden.Str(o["out"])), "no_wd_state(" + Golden.Out(r) + ")");
            }
        }

        [Test]
        public void CutWordsIsGodotsForEveryTextAndLength()
        {
            foreach (object c in Cases("cut_words"))
            {
                var o = Golden.Obj(c);
                string t = Golden.Str(o["in"]);
                long most = Golden.Long(o["most"]);
                Assert.That(ServerApi.CutWords(t, most), Is.EqualTo(Golden.Str(o["out"])), "cut_words(" + Golden.Out(t) + ", " + most + ")");
            }
        }

        [Test]
        public void TxWordsIsGodotsForEveryReason()
        {
            foreach (object c in Cases("tx_words"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                bool withdrawal = (bool)o["withdrawal"];
                Assert.That(ServerApi.TxWords(Golden.Input(input, false), withdrawal), Is.EqualTo(Golden.Str(o["out"])), "tx_words(" + input + ", " + withdrawal + ")");
            }
        }

        [Test]
        public void CleanTxOrderIsGodotsForEveryOrder()
        {
            Golden.NeedMath();                       // (inr_text)
            foreach (object c in Cases("clean_tx_order"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                Assert.That(Golden.Out(ServerApi.CleanTxOrder(Golden.Input(input, false))), Is.EqualTo(Golden.Str(o["out"])), "clean_tx_order(" + input + ")");
            }
        }

        [Test]
        public void CleanWithdrawalIsGodotsForEveryWithdrawal()
        {
            foreach (object c in Cases("clean_withdrawal"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                Assert.That(Golden.Out(ServerApi.CleanWithdrawal(Golden.Input(input, false))), Is.EqualTo(Golden.Str(o["out"])), "clean_withdrawal(" + input + ")");
            }
        }

        // ------------------------------------------------------------------ TRANSACTIONS: tx_items and its chips

        /// tx_items over /v1/tx's rows and orders (floats, as the answer reaches fetch_tx) and the orders kept here
        /// (ints): ui3_unit.gd's four lists, odd rows (no d, numbers as text, w past d, the same time twice, INT64_MIN),
        /// only local orders, lists that are not lists, nothing, and two pages past 16 items (Godot's sort_custom is an
        /// introsort there: of the account's "bonus" and "start" rows, which share one time and come bonus first, one
        /// page lists start first, the other bonus first); then on each result tx_filter for every chip (and an unknown
        /// one), tx_parts and tx_reason for every item: all Godot's.
        [Test]
        public void TxItemsIsGodotsWithEveryChip()
        {
            Golden.NeedMath();                       // (inr_text, clampi)
            int startFirst = 0, bonusFirst = 0;     // (the pages past 16 items that hold both rows of one time)
            foreach (object c in Cases("tx_items"))
            {
                var o = Golden.Obj(c);
                string rows = Golden.Str(o["rows"]), orders = Golden.Str(o["orders"]), local = Golden.Str(o["local"]);
                string what = "tx_items(" + rows + ", " + orders + ", " + local + ")";
                List<object> items = ServerApi.TxItems(Golden.Input(rows, false), Golden.Input(orders, false), (List<object>)Golden.Input(local, true));
                Assert.That(Golden.Out(items), Is.EqualTo(Golden.Str(o["out"])), what);
                foreach (KeyValuePair<string, object> f in Golden.Obj(o["tx_filter"]))
                {
                    List<object> shown = ServerApi.TxFilter(items, f.Key);
                    if (f.Key == "added")
                        shown.RemoveAll(v => ((GDict)v).Get("kind") is "start" or "daily");      // (under ALL alone in Godot: TX_FILTERS)
                    Assert.That(Golden.Out(shown), Is.EqualTo(Golden.Str(f.Value)), "tx_filter(\"" + f.Key + "\") of " + what);
                }
                var parts = new List<object>();
                var reasons = (List<object>)o["tx_reason"];
                Assert.That(reasons.Count, Is.EqualTo(items.Count), what);
                for (int i = 0; i < items.Count; i++)
                {
                    parts.Add(ServerApi.TxParts((GDict)items[i]));
                    Assert.That(ServerApi.TxReason((GDict)items[i]), Is.EqualTo(Golden.Str(reasons[i])), "tx_reason of item " + i + " of " + what);
                }
                Assert.That(Golden.Out(parts), Is.EqualTo(Golden.Str(o["tx_parts"])), "tx_parts of " + what);
                int start = KindAt(items, "start"), bonus = KindAt(items, "bonus");
                if (items.Count > 16 && start >= 0 && bonus >= 0)
                {
                    if (start < bonus)
                        startFirst++;
                    else
                        bonusFirst++;
                }
            }
            Assert.That(startFirst >= 1 && bonusFirst >= 1, Is.True,
                "shop.json holds a page past 16 items where Godot's introsort lists the welcome coins before the bonus of the same time, and one where it does not (make_shop.gd's long pages; "
                + startFirst + " and " + bonusFirst + ")");
        }

        /// Where the first TRANSACTIONS item of `kind` is in `items` (-1: none).
        static int KindAt(List<object> items, string kind) => items.FindIndex(e => e is GDict d && GV.Str(d.Get("kind", "")) == kind);

        [Test]
        public void TxStatusIsGodotsForEveryState()
        {
            foreach (object c in Cases("tx_status"))
            {
                var o = Golden.Obj(c);
                Assert.That(ServerApi.TxStatus(Golden.Str(o["in"])), Is.EqualTo(Golden.Str(o["out"])), "tx_status(\"" + Golden.Str(o["in"]) + "\")");
            }
        }

        [Test]
        public void TxReasonIsGodotsForEveryRow()
        {
            foreach (object c in Cases("tx_reason"))
            {
                var o = Golden.Obj(c);
                string input = Golden.Str(o["in"]);
                Assert.That(ServerApi.TxReason((GDict)Golden.Input(input, false)), Is.EqualTo(Golden.Str(o["out"])), "tx_reason(" + input + ")");
            }
        }
    }
}
