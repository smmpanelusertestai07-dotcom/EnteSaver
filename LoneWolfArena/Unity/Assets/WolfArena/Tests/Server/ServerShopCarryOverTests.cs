using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// PLAN 2.5's carry-over rules on the BUY COINS orders kept on this phone (user://server_last_order.json): a file
    /// (or .bak) that does not read as a JSON object is quarantined once and read-only in the migration window; PLAN
    /// 2.5c's version gate: a file of a newer layout ("v" above 2) is quarantined (a copy) and read-only, migration
    /// window or not. The integrator's D2 (10 Dec): a NEW order (BUY COINS: the player may pay it at UPI after a
    /// restart) must survive a restart, so over a file that could not be read it is written to the file in place once
    /// every file of the hold that could not be read has a copy with exactly its bytes (the file never moved to .bak,
    /// the .bak and the copies left as they were); from then on the file is written as Godot writes it. A state the
    /// server said, ServerApi.Forget, an order over a newer version's file, or one without such a copy go on in memory
    /// for this run (said once in the log), and the next run reads the file again (and names the copy made before: one
    /// copy per content). Once DELETE MY DATA's erase has removed the file and its .bak, the hold goes and the new
    /// account's orders are written as Godot writes them. A later version's keys are written back; 1.12's single
    /// order's keys are not (the integrator's D3: the list replaces them). An order Godot stops on (a value of a type
    /// its int() or String() cannot take) is left out, not quarantined, and the log says so once.
    /// </summary>
    [Category("Golden")]
    public class ServerShopCarryOverTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string ORD = ServerApi.ORDER_PATH;
        const string OID_A = "WA00000000000000000000000A";
        const string OID_B = "WA00000000000000000000000B";
        const string OID_C = "WA00000000000000000000000C";

        [SetUp]
        [TearDown]
        public void ForgetQuarantines() => CarryOver.ResetForTests();     // (CarryOver.Lines: this run's, static)

        static ServerApi Api(MemoryFiles files, TestLog log, TestClock clock, IHttp http = null) =>
            new ServerApi(http, clock, files, null, log) { Cloud = new GoldenCloud(), OrdersChecked = true, InTree = false };

        static string Num(long v) => v.ToString(CultureInfo.InvariantCulture);

        static string Order(string oid, long at, string state = "pending") =>
            "{\"oid\": \"" + oid + "\", \"coins\": 10, \"inr\": \"10.00\", \"pack\": \"p10\", \"at\": " + Num(at) + ", \"state\": \"" + state + "\"}";

        static string V2(params string[] orders) => "{\"v\": 2, \"orders\": [" + string.Join(", ", orders) + "]}";

        static GDict NewOrder(string oid) => new GDict { ["oid"] = oid, ["coins"] = 50L, ["inr"] = "50.00", ["pack"] = "p50" };

        /// An order of the orders' file as Godot's JSON.stringify(data, "\t") writes it (keys sorted, two tabs in;
        /// NewOrdersOverAnUnreadableFileAreWrittenAsGodotWritesThem holds it to Godot's own file).
        static string OrderJson(string oid, long coins, string inr, string pack, long at, string state) =>
            "\t\t{\n\t\t\t\"at\": " + Num(at) + ",\n\t\t\t\"coins\": " + Num(coins) + ",\n\t\t\t\"inr\": \"" + inr + "\",\n\t\t\t\"oid\": \"" + oid
            + "\",\n\t\t\t\"pack\": \"" + pack + "\",\n\t\t\t\"state\": \"" + state + "\"\n\t\t}";

        /// The orders' file as Godot's _write_orders writes it: {"orders": [...], "v": 2}.
        static string FileJson(params string[] orders) => "{\n\t\"orders\": [\n" + string.Join(",\n", orders) + "\n\t],\n\t\"v\": 2\n}";

        /// The kept orders' ids, newest first ("A B" for [WA..A, WA..B]: the last letter of each).
        static string Ids(List<object> orders)
        {
            var ids = new List<string>();
            foreach (object o in orders)
            {
                string oid = GV.Str(((GDict)o)["oid"]);
                ids.Add(oid.Substring(oid.Length - 1));
            }
            return string.Join(" ", ids);
        }

        static int Count(List<string> lines, string start) => lines.FindAll(l => l.StartsWith(start, System.StringComparison.Ordinal)).Count;

        static string Said(TestLog log) => string.Join(" | ", log.Lines);

        /// A file that does not read, with no new order this run: a state the server said and DELETE MY DATA's drop go
        /// on in memory, the files stay as they were, and the next run reads the file again.
        [Test]
        public void AnUnreadableOrdersFileIsQuarantinedOnceAndKeptAsItWas()
        {
            var files = new MemoryFiles();
            var clock = new TestClock();
            long now = clock.UnixMs;
            files.Put(ORD, "{\"v\": 2, \"orders\": [");
            files.Put(ORD + ".bak", V2(Order(OID_A, now - 1000)));
            var log = new TestLog();
            ServerApi api = Api(files, log, clock);
            Assert.That(Ids(api.KeptOrders()), Is.EqualTo("A"), "the .bak's order, as Godot's read_json reads it");
            List<string> copies = files.Quarantined(ORD);
            Assert.That(copies.Count == 1 && files.Text(copies[0]) == "{\"v\": 2, \"orders\": [", Is.True, "a copy of the file that does not read, byte for byte");
            Assert.That(Count(log.Lines, "[LoneWolf] unreadable server_last_order.json is not JSON"), Is.EqualTo(1), Said(log));
            SortedDictionary<string, byte[]> kept = files.Snapshot();
            api.MarkOrder(OID_A, "paid");
            api.MarkOrder(OID_A, "paid");
            Assert.That(Ids(api.KeptOrders()) == "A" && api.OpenOrders().Count == 0, Is.True, "this run keeps the state the server said");
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "the files are as they were (no new order: no D2)");
            Assert.That(Count(log.Lines, "[LoneWolf] server_last_order.json not saved: it is read-only in this version"), Is.EqualTo(1), "said once: " + Said(log));
            api.Forget();
            Assert.That(api.KeptOrders().Count == 0 && api.LastOrder().IsEmpty(), Is.True, "DELETE MY DATA: gone for this run");
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "... and the files are still as they were");
            Assert.That(Count(log.Lines, "[LoneWolf] server_last_order.json not deleted: it is read-only in this version"), Is.EqualTo(1), Said(log));
            // (ServerApi.Forget alone: in the game DELETE MY DATA's erase follows it, below, and nothing comes back)
            var nextLog = new TestLog();
            ServerApi next = Api(files, nextLog, clock);
            Assert.That(Ids(next.KeptOrders()) == "A" && Ids(next.OpenOrders()) == "A", Is.True, "the next run reads it again: the .bak's order, open");
            Assert.That(Count(nextLog.Lines, "[LoneWolf] unreadable server_last_order.json is not JSON"), Is.EqualTo(1), "... and quarantines it again: " + Said(nextLog));
            Assert.That(files.Quarantined(ORD), Is.EqualTo(copies), "... with the copy made before (CarryOver: one copy per content), no second one");
            Assert.That(nextLog.Lines.Contains("WARNING: [CarryOver] server_last_order.json is kept as it was; its copy: " + SaveFiles.Name(copies[0]) + " (made before)"), Is.True,
                "the next run's log names that copy: " + Said(nextLog));
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "the file, its .bak and the copy never changed, and nothing was added");
        }

        // ------------------------------------------------------------------ D2: a new order survives a restart

        /// The integrator's D2: a BUY COINS order made over a file that could not be read must survive a restart (the
        /// player pays it at UPI, often after the game was closed). The file has a copy with exactly its bytes, so the
        /// new list (the new order and the .bak's) is written to the file in place, through a checked .tmp that takes
        /// the file's name in one rename: never the file to .bak, the .bak and the copy left as they were. The file is
        /// then the game's again (a state the server said is written as Godot writes it), and the next run finds the
        /// order open: CHECK LAST PAYMENT asks the server for it, its coins come once, and a third run asks nothing.
        [Test]
        public void ANewOrderIsWrittenOverAnUnreadableOrdersFileAndSurvivesARestart()
        {
            using var env = new ServerUrlEnv(TestServer);
            var files = new MemoryFiles();
            var clock = new TestClock();
            long now = clock.UnixMs;
            files.Put(ORD, "{\"v\": 2, \"orders\": [");
            string bak = V2(Order(OID_A, now - 1000));
            files.Put(ORD + ".bak", bak);
            var log = new TestLog();
            ServerApi api = Api(files, log, clock);
            Assert.That(Ids(api.KeptOrders()), Is.EqualTo("A"), "the .bak's order");
            List<string> copies = files.Quarantined(ORD);
            Assert.That(copies.Count, Is.EqualTo(1), "the file that does not read is copied");
            byte[] copied = files.Files[copies[0]];
            files.Ops.Clear();
            api.KeepOrder(NewOrder(OID_B));
            string first = FileJson(OrderJson(OID_B, 50, "50.00", "p50", now, "pending"), OrderJson(OID_A, 10, "10.00", "p10", now - 1000, "pending"));
            Assert.That(files.Text(ORD), Is.EqualTo(first), "the new order and the .bak's written to the file, as Godot's _write_orders writes them");
            Assert.That(files.Text(ORD + ".bak"), Is.EqualTo(bak), "the .bak is left as it was: the file that could not be read never went there");
            Assert.That(files.Quarantined(ORD), Is.EqualTo(copies), "no second copy");
            Assert.That(files.Files[copies[0]], Is.EqualTo(copied), "the copy is byte for byte what could not be read");
            Assert.That(files.Ops, Is.EqualTo(new[] { "write " + ORD + ".tmp", "rename " + ORD + ".tmp " + ORD }),
                "a checked .tmp, then one rename over the file (never the file to .bak)");
            Assert.That(log.Lines.Contains("[LoneWolf] server_last_order.json saved; what could not be read stays in " + SaveFiles.Name(copies[0])
                + "; the .bak is left as it was"), Is.True, Said(log));
            api.MarkOrder(OID_A, "paid");
            Assert.That(files.Text(ORD + ".bak") == first && Ids(api.OpenOrders()) == "B", Is.True,
                "the file is the game's again: the state the server said written as Godot writes it (the file before it: its .bak)");
            Assert.That(Count(log.Lines, "[LoneWolf] server_last_order.json not "), Is.EqualTo(0), "nothing refused: " + Said(log));
            CarryOver.ResetForTests();                               // (the restart: a new run's lines)
            var http = new FakeHttp();
            var nextLog = new TestLog();
            ServerApi next = Api(files, nextLog, clock, http);
            Assert.That(Ids(next.KeptOrders()) == "B A" && Ids(next.OpenOrders()) == "B", Is.True, "the next run finds the new order, open");
            var added = new List<long>();
            next.CoinsAdded += added.Add;
            http.Answer(200, new GDict { ["ok"] = true, ["state"] = "paid" });
            var done = new List<long>();
            next.CheckOrders(done.Add);
            List<HttpReq> asked = http.Sent.FindAll(r => FakeHttp.PathOf(r).StartsWith("/v1/buy/", System.StringComparison.Ordinal));
            Assert.That(asked.Count == 1 && FakeHttp.PathOf(asked[0]) == "/v1/buy/" + OID_B, Is.True, "CHECK LAST PAYMENT asks the server for it");
            Assert.That(string.Join(",", added) == "50" && string.Join(",", done) == "1" && next.OpenOrders().Count == 0, Is.True,
                "paid: its coins come once (+50 COINS ADDED) and it is kept as paid");
            Assert.That(nextLog.Lines.Count == 0 && CarryOver.Lines().Count == 0, Is.True, "nothing quarantined, nothing said: " + Said(nextLog));
            Assert.That(files.Files[copies[0]], Is.EqualTo(copied), "the copy is still byte for byte what could not be read");
            ServerApi third = Api(files, new TestLog(), clock);
            Assert.That(Ids(third.KeptOrders()) == "B A" && third.OpenOrders().Count == 0, Is.True, "a third run: both finished, nothing to ask");
        }

        /// D2 writes a new order only over a file that could not be read and has a copy with exactly its bytes: without
        /// one (here gone since), or when the hold is a newer version's (a .bak of "v": 3 beside the file that does not
        /// read: PLAN 2.5c, never written with a lower version), the order goes on in memory for this run and the files
        /// stay as they were.
        [Test]
        public void ANewOrderIsKeptInMemoryWithoutACheckedCopyOrOverANewerFile()
        {
            var files = new MemoryFiles();
            var clock = new TestClock();
            long now = clock.UnixMs;
            files.Put(ORD, "{\"v\": 2, \"orders\": [");
            files.Put(ORD + ".bak", V2(Order(OID_A, now - 1000)));
            var log = new TestLog();
            ServerApi api = Api(files, log, clock);
            Assert.That(Ids(api.KeptOrders()), Is.EqualTo("A"));
            files.Put(files.Quarantined(ORD)[0], null);
            SortedDictionary<string, byte[]> kept = files.Snapshot();
            api.KeepOrder(NewOrder(OID_B));
            Assert.That(Ids(api.KeptOrders()), Is.EqualTo("B A"), "the copy gone: kept in memory");
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "the files as they were");
            Assert.That(log.Lines.Contains("[LoneWolf] server_last_order.json not saved: no copy of server_last_order.json with its exact bytes was found (kept for this run only)"),
                Is.True, Said(log));
            CarryOver.ResetForTests();
            var newer = new MemoryFiles();
            newer.Put(ORD, "{\"v\": 2, \"orders\": [");
            newer.Put(ORD + ".bak", "{\"v\": 3, \"orders\": [" + Order(OID_A, now - 1000) + "]}");
            var newerLog = new TestLog();
            ServerApi api3 = Api(newer, newerLog, clock);
            Assert.That(Ids(api3.KeptOrders()), Is.EqualTo("A"), "the newer .bak's order, as Godot reads it");
            Assert.That(newer.Quarantined(ORD).Count == 1 && newer.Quarantined(ORD + ".bak").Count == 1, Is.True, "both quarantined: " + Said(newerLog));
            SortedDictionary<string, byte[]> keptNewer = newer.Snapshot();
            api3.KeepOrder(NewOrder(OID_B));
            Assert.That(Ids(api3.KeptOrders()), Is.EqualTo("B A"), "a newer version's hold: kept in memory");
            Assert.That(newer.Snapshot(), Is.EqualTo(keptNewer), "the files as they were");
            Assert.That(Count(newerLog.Lines, "[LoneWolf] server_last_order.json not saved: it is read-only in this version"), Is.EqualTo(1), Said(newerLog));
        }

        /// The bytes D2 writes are Godot's: Godot's BUY COINS orders (files.json) made over a file that could not read
        /// (the first one written in place, the next ones as write_json writes them) leave the file and its .bak exactly
        /// as Godot's keep_order and mark_order left them (files/server_last_order.json and its .bak), beside the copy.
        [Test]
        public void NewOrdersOverAnUnreadableFileAreWrittenAsGodotWritesThem()
        {
            Assert.That(FileJson(OrderJson("WA76543210FEDCBA9876543210", 50, "50.50", "p50", Golden.OrderAt(1), "pending"),
                OrderJson("WA0123456789ABCDEF01234567", 10, "10.00", "p10", Golden.OrderAt(0), "paid")), Is.EqualTo(Golden.Text("files/server_last_order.json")),
                "this test's own writing of an orders file is Godot's");
            var files = new MemoryFiles();
            var clock = new TestClock();
            files.Put(ORD, "{");
            var log = new TestLog();
            ServerApi api = Api(files, log, clock);
            KeepGodotsOrders(api, clock);
            List<string> copies = files.Quarantined(ORD);
            Assert.That(copies.Count == 1 && files.Text(copies[0]) == "{", Is.True, "the copy of what could not be read");
            Assert.That(files.Files[ORD], Is.EqualTo(Golden.Bytes("files/server_last_order.json")), "server_last_order.json as Godot wrote it");
            Assert.That(files.Files[ORD + ".bak"], Is.EqualTo(Golden.Bytes("files/server_last_order.json.bak")), "its .bak as Godot wrote it");
            Assert.That(files.Files.Count, Is.EqualTo(3), "nothing else: " + string.Join(", ", files.Files.Keys));
            Assert.That(log.Lines.Contains("[LoneWolf] server_last_order.json saved; what could not be read stays in " + SaveFiles.Name(copies[0])
                + "; the .bak is left as it was"), Is.True, Said(log));
        }

        /// PLAN 2.5c: a later layout's file ("v": 3) is read as Godot reads it, but never written with this build's
        /// "v": 2: quarantined (a copy, the log's line, CarryOver.Lines) and read-only for the run, a new order too.
        [Test]
        public void AnOrdersFileOfANewerVersionIsReadOnly()
        {
            var files = new MemoryFiles();
            var clock = new TestClock();
            long now = clock.UnixMs;
            string newer = "{\"v\": 3, \"orders\": [" + Order(OID_A, now - 1000) + "], \"later\": {\"by\": \"a later version\"}}";
            files.Put(ORD, newer);
            var log = new TestLog();
            ServerApi api = Api(files, log, clock);
            Assert.That(Ids(api.KeptOrders()), Is.EqualTo("A"), "its orders read as Godot reads them");
            List<string> copies = files.Quarantined(ORD);
            Assert.That(copies.Count == 1 && files.Text(copies[0]) == newer, Is.True, "a copy of it, byte for byte");
            Assert.That(CarryOver.Lines(), Is.EqualTo(new[] { "server_last_order.json: v 3 is newer than this game's 2" }), "CarryOver.Lines has it for the UI's notice");
            Assert.That(Count(log.Lines, "[LoneWolf] unreadable server_last_order.json v 3 is newer than this game's 2"), Is.EqualTo(1), Said(log));
            SortedDictionary<string, byte[]> kept = files.Snapshot();
            api.KeepOrder(NewOrder(OID_B));
            api.MarkOrder(OID_A, "expired");
            Assert.That(Ids(api.KeptOrders()) == "B A" && Ids(api.OpenOrders()) == "B", Is.True, "this run keeps the new order and the state in memory");
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "never written: the file and no .bak");
            Assert.That(Count(log.Lines, "[LoneWolf] server_last_order.json not saved: it is read-only in this version"), Is.EqualTo(1), Said(log));
            api.DropOrder();
            Assert.That(api.KeptOrders().Count == 0 && files.Text(ORD) == newer, Is.True, "drop_order: gone for this run, the file kept");
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "... and nothing else changed");
            var nextLog = new TestLog();
            ServerApi next = Api(files, nextLog, clock);
            Assert.That(Ids(next.KeptOrders()), Is.EqualTo("A"), "the next run reads it again");
            Assert.That(Count(nextLog.Lines, "[LoneWolf] unreadable server_last_order.json v 3 is newer than this game's 2"), Is.EqualTo(1), "... read-only again: " + Said(nextLog));
            Assert.That(files.Quarantined(ORD), Is.EqualTo(copies), "... with the copy made before (CarryOver: one copy per content), no second one");
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "nothing changed, nothing added");
        }

        // ------------------------------------------------------------------ DELETE MY DATA (settings_account.gd run_delete)

        /// files.json "orders": the new account's two BUY COINS orders (clean_order's, at the clock Godot took each),
        /// then the first paid, as Godot kept them.
        static void KeepGodotsOrders(ServerApi api, TestClock clock)
        {
            var orders = Golden.Obj(Golden.Load("files.json")["orders"]);
            var cleaned = (List<object>)orders["clean_order"];
            var ats = (List<object>)orders["keep_order_at"];
            for (int i = 0; i < cleaned.Count; i++)
            {
                clock.UnixMs = Golden.Long(ats[i]);
                api.KeepOrder((GDict)Godot(cleaned[i]));
            }
            var mark = (List<object>)orders["mark_order"];
            api.MarkOrder(Golden.Str(mark[0]), Golden.Str(mark[1]));
        }

        /// A golden's value as Godot holds it: a whole number an int (long), every other value as it is.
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
                return list.ConvertAll(Godot);
            return v;
        }

        /// The orders' file Godot wrote after KeepGodotsOrders, and its .bak (Goldens/Server/files/).
        static void AssertGodotsOrders(MemoryFiles files, string what)
        {
            Assert.That(files.Files[ORD], Is.EqualTo(Golden.Bytes("files/server_last_order.json")), "server_last_order.json as Godot wrote it " + what);
            Assert.That(files.Files[ORD + ".bak"], Is.EqualTo(Golden.Bytes("files/server_last_order.json.bak")), "its .bak as Godot wrote it " + what);
            Assert.That(files.Files.Count, Is.EqualTo(2), "nothing else: " + string.Join(", ", files.Files.Keys));
        }

        /// DELETE MY DATA as Godot's run_delete makes it: ServerApi.Forget (its drop_order), then erase_files and
        /// CarryOver.EraseCopies (MemoryFiles.EraseAsDeleteMyData). An orders file this build could not read is kept
        /// by Forget (read-only); once the erase has removed it, its .bak and its copy, the new account's orders are
        /// written as Godot's keep_order and mark_order write them (files/server_last_order.json and its .bak, byte
        /// for byte) and the next run finds them, never the deleted account's: Godot's drop_order and erase_files
        /// leave no file either, and its keep_order writes the new ones.
        [Test]
        public void DeleteMyDataLetsAnUnreadableOrdersFileGoAndTheNewAccountsOrdersAreKept()
        {
            var files = new MemoryFiles();
            var clock = new TestClock();
            files.Put(ORD, "{\"v\": 2, \"orders\": [");
            files.Put(ORD + ".bak", V2(Order(OID_A, clock.UnixMs - 1000)));
            var log = new TestLog();
            ServerApi api = Api(files, log, clock);
            Assert.That(Ids(api.KeptOrders()), Is.EqualTo("A"), "the deleted account's order: the .bak's");
            api.MarkOrder(OID_A, "expired");
            api.Forget();
            SortedDictionary<string, byte[]> kept = files.Snapshot();
            Assert.That(kept.Count == 3 && files.Quarantined(ORD).Count == 1, Is.True, "Forget keeps the file, its .bak and the copy");
            Assert.That(api.KeptOrders(), Is.Empty, "gone for this run");
            Assert.That(files.EraseAsDeleteMyData(), Is.EqualTo(3), "erase_files: the file and its .bak; EraseCopies: its copy");
            Assert.That(files.Files.Count == 0 && CarryOver.Lines().Count == 0, Is.True, "nothing of the deleted account is left");
            KeepGodotsOrders(api, clock);
            AssertGodotsOrders(files, "for the new account");
            Assert.That(Count(log.Lines, "[LoneWolf] server_last_order.json and its .bak are gone: no longer read-only"), Is.EqualTo(1), Said(log));
            Assert.That(Count(log.Lines, "[LoneWolf] server_last_order.json not saved"), Is.EqualTo(1), "only while the file was there: " + Said(log));
            var nextLog = new TestLog();
            ServerApi next = Api(files, nextLog, clock);
            List<object> orders = next.KeptOrders();
            Assert.That(Ids(orders) == "0 7" && Ids(next.OpenOrders()) == "0", Is.True,
                "the next run finds the new account's two orders, newest first, the older one paid (" + GodotJson.Stringify(orders) + ")");
            Assert.That(CarryOver.Lines().Count == 0 && nextLog.Lines.Count == 0, Is.True, "nothing quarantined, nothing said: " + Said(nextLog));
        }

        /// The same for an orders file of a newer layout ("v": 3: read-only whatever the window): gone with DELETE
        /// MY DATA's erase, the hold goes, and this build writes the new account's orders with its own "v": 2.
        [Test]
        public void DeleteMyDataLetsANewerOrdersFileGoAndTheNewAccountsOrdersAreKept()
        {
            var files = new MemoryFiles();
            var clock = new TestClock();
            string newer = "{\"v\": 3, \"orders\": [" + Order(OID_A, clock.UnixMs - 1000) + "], \"later\": {\"by\": \"a later version\"}}";
            files.Put(ORD, newer);
            var log = new TestLog();
            ServerApi api = Api(files, log, clock);
            api.KeepOrder(NewOrder(OID_B));
            Assert.That(files.Text(ORD) == newer && files.Files.Count == 2, Is.True, "read-only: the file and its copy, untouched");
            api.Forget();
            Assert.That(files.Text(ORD), Is.EqualTo(newer), "Forget keeps it");
            Assert.That(files.EraseAsDeleteMyData(), Is.EqualTo(2), "erase_files: the file; EraseCopies: its copy");
            KeepGodotsOrders(api, clock);
            AssertGodotsOrders(files, "for the new account (\"v\": 2, nothing of the later version's file)");
            Assert.That(Count(log.Lines, "[LoneWolf] server_last_order.json and its .bak are gone: no longer read-only"), Is.EqualTo(1), Said(log));
            ServerApi next = Api(files, new TestLog(), clock);
            Assert.That(Ids(next.KeptOrders()) == "0 7" && CarryOver.Lines().Count == 0, Is.True, "the next run reads them, nothing quarantined");
        }

        /// Only a version above this build's is gated: a whole part of 2 or less is written (2.5 is 2), a version that is
        /// not a number is 1 (as GameState's settings_version); a number past a long's range is newer.
        [Test]
        public void OnlyANewerVersionIsGated()
        {
            long now = new TestClock().UnixMs;
            foreach (string v in new[] { "2.5", "\"9\"", "-5", "1", "null", "true" })
            {
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                files.Put(ORD, "{\"v\": " + v + ", \"orders\": [" + Order(OID_A, now - 1000) + "]}");
                ServerApi api = Api(files, new TestLog(), new TestClock());
                api.KeepOrder(NewOrder(OID_B));
                var written = GodotJson.ParseString(files.Text(ORD)) as GDict;
                Assert.That(written != null && GV.Equal(written["v"], 2.0) && Ids(api.KeptOrders()) == "B A" && CarryOver.Lines().Count == 0, Is.True,
                    "\"v\": " + v + ": written, as \"v\": 2 (" + files.Text(ORD) + ")");
            }
            foreach (string v in new[] { "3", "2.5e1", "1e20", "1e999" })
            {
                CarryOver.ResetForTests();
                var files = new MemoryFiles();
                string text = "{\"v\": " + v + ", \"orders\": [" + Order(OID_A, now - 1000) + "]}";
                files.Put(ORD, text);
                ServerApi api = Api(files, new TestLog(), new TestClock());
                api.KeepOrder(NewOrder(OID_B));
                Assert.That(files.Text(ORD) == text && !files.Exists(ORD + ".bak") && CarryOver.Lines().Count == 1 && Ids(api.KeptOrders()) == "B A", Is.True,
                    "\"v\": " + v + ": read-only (" + string.Join(" | ", CarryOver.Lines()) + ")");
            }
        }

        /// PLAN 2.5c: the keys a later version wrote are written back with the orders (as Godot's JSON reads them: a
        /// number is a float).
        [Test]
        public void KeysOfALaterVersionAreWrittenBack()
        {
            var files = new MemoryFiles();
            var clock = new TestClock();
            files.Put(ORD, "{\"v\": 2, \"orders\": [], \"later\": {\"by\": \"a later version\", \"n\": 3}}");
            ServerApi api = Api(files, new TestLog(), clock);
            api.KeepOrder(NewOrder(OID_A));
            string at = Num(clock.UnixMs);
            Assert.That(files.Text(ORD), Is.EqualTo("{\n\t\"later\": {\n\t\t\"by\": \"a later version\",\n\t\t\"n\": 3.0\n\t},\n\t\"orders\": [\n\t\t{\n\t\t\t\"at\": " + at
                + ",\n\t\t\t\"coins\": 50,\n\t\t\t\"inr\": \"50.00\",\n\t\t\t\"oid\": \"" + OID_A + "\",\n\t\t\t\"pack\": \"p50\",\n\t\t\t\"state\": \"pending\"\n\t\t}\n\t],\n\t\"v\": 2\n}"),
                "the order with the later version's key");
            Assert.That(CarryOver.Lines(), Is.Empty, "nothing quarantined");
        }

        /// The integrator's D3 (10 Dec): 1.12's single-order keys (oid, coins, inr, pack, day) are dropped once the file
        /// is converted to the list, as Godot's write_json writes the whole file: today's order moves into the list (at
        /// the clock of the read that moves it: keep_order's own kept_orders(now_ms), so the new order's time), another
        /// day's is not kept (kept_orders reads only today's), and either way none of the five keys stays at the top of
        /// the file, while a later version's key does (PLAN 2.5c); the 1.12 file is the .bak (write_json's). Over a
        /// file that could not be read (D2), a 1.12 .bak's order moves in the same way, and that .bak is left as it was.
        [Test]
        public void The112SingleOrdersKeysAreDroppedOnceConverted()
        {
            foreach (string day in new[] { "2026-12-09", "2026-12-08" })
            {
                CarryOver.ResetForTests();
                bool today = day == "2026-12-09";
                var files = new MemoryFiles();
                var clock = new TestClock();
                string single = "{\"oid\": \"" + OID_B + "\", \"coins\": 100, \"inr\": \"100.00\", \"pack\": \"p100\", \"day\": \"" + day
                    + "\", \"later\": {\"by\": \"a later version\"}}";
                files.Put(ORD, single);
                ServerApi api = Api(files, new TestLog(), clock);
                api.TodayForTests = () => "2026-12-09";
                Assert.That(Ids(api.KeptOrders()), Is.EqualTo(today ? "B" : ""), day + ": 1.12's order counts only when it is today's");
                clock.UnixMs += 5;
                long movedAt = clock.UnixMs;
                api.KeepOrder(NewOrder(OID_A));
                var written = (GDict)GodotJson.ParseString(files.Text(ORD));
                Assert.That(string.Join(",", written.Keys()), Is.EqualTo("later,orders,v"), day + ": the five keys gone, the later version's kept (" + files.Text(ORD) + ")");
                List<object> kept = api.KeptOrders();
                Assert.That(Ids(kept), Is.EqualTo(today ? "A B" : "A"), day);
                if (today)
                {
                    var b = (GDict)kept[1];
                    Assert.That(GV.Int(b["coins"]) == 100 && GV.Str(b["inr"]) == "100.00" && GV.Str(b["pack"]) == "p100" && GV.Int(b["at"]) == movedAt
                        && GV.Str(b["state"]) == "pending", Is.True, day + ": 1.12's order in the list: " + GodotJson.Stringify(b));
                }
                Assert.That(files.Text(ORD + ".bak"), Is.EqualTo(single), day + ": the 1.12 file is the .bak (write_json's)");
                ServerApi next = Api(files, new TestLog(), clock);
                Assert.That(Ids(next.KeptOrders()), Is.EqualTo(today ? "A B" : "A"), day + ": the next run reads the list");
                Assert.That(CarryOver.Lines(), Is.Empty, day + ": nothing quarantined");
            }
            CarryOver.ResetForTests();
            var held = new MemoryFiles();
            var heldClock = new TestClock();
            string bak = "{\"oid\": \"" + OID_B + "\", \"coins\": 100, \"inr\": \"100.00\", \"pack\": \"p100\", \"day\": \"2026-12-09\"}";
            held.Put(ORD, "{\"oid\": ");
            held.Put(ORD + ".bak", bak);
            ServerApi heldApi = Api(held, new TestLog(), heldClock);
            heldApi.TodayForTests = () => "2026-12-09";
            Assert.That(Ids(heldApi.KeptOrders()), Is.EqualTo("B"), "the 1.12 .bak's order of today");
            heldClock.UnixMs += 5;
            heldApi.KeepOrder(NewOrder(OID_A));
            var heldWritten = (GDict)GodotJson.ParseString(held.Text(ORD));
            Assert.That(string.Join(",", heldWritten.Keys()) == "orders,v" && Ids(heldApi.KeptOrders()) == "A B", Is.True,
                "D2: the list written to the file, none of the five keys (" + held.Text(ORD) + ")");
            Assert.That(held.Text(ORD + ".bak") == bak && held.Text(held.Quarantined(ORD)[0]) == "{\"oid\": ", Is.True, "the 1.12 .bak and the copy left as they were");
        }

        /// An order Godot stops on with a script error (coins int() cannot take; 1.12's "day" that String() cannot take)
        /// is left out as any other bad order, the rest read; the log says so once. Not quarantined: the file reads.
        [Test]
        public void AnOrderGodotStopsOnIsLeftOutAndSaidOnce()
        {
            var files = new MemoryFiles();
            var clock = new TestClock();
            long now = clock.UnixMs;
            files.Put(ORD, "{\"v\": 2, \"orders\": [{\"oid\": \"" + OID_A + "\", \"at\": " + Num(now) + ", \"coins\": null}, " + Order(OID_B, now - 5)
                + ", {\"oid\": \"" + OID_C + "\", \"at\": " + Num(now - 6) + ", \"coins\": [1]}]}");
            var log = new TestLog();
            ServerApi api = Api(files, log, clock);
            Assert.That(Ids(api.KeptOrders()) == "B" && Ids(api.OpenOrders()) == "B", Is.True, "the readable order only");
            Assert.That(Count(log.Lines, "[LoneWolf] server: server_last_order.json had 2 order(s) with a value of a type the game does not read: left out (CleanOrders)"),
                Is.EqualTo(1), Said(log));
            api.LastOrder();
            Assert.That(log.Lines.Count, Is.EqualTo(1), "said once: " + Said(log));
            Assert.That(CarryOver.Lines().Count == 0 && files.Quarantined(ORD).Count == 0, Is.True, "not quarantined");
            var old = new MemoryFiles();
            old.Put(ORD, "{\"oid\": \"" + OID_A + "\", \"coins\": 100, \"inr\": \"100.00\", \"pack\": \"p100\", \"day\": 5}");
            var log112 = new TestLog();
            ServerApi api112 = Api(old, log112, clock);
            Assert.That(api112.KeptOrders().Count == 0 && Count(log112.Lines, "[LoneWolf] server: server_last_order.json had 1 order(s)") == 1, Is.True,
                "1.12's order with a day that is not a text: left out, said: " + string.Join(" | ", log112.Lines));
        }
    }
}
