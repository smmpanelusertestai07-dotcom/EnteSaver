using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// STEP 3b's own checks of DeviceRestore (scripts/device_restore.gd's run), beside the port of tests/restore_unit.gd
    /// (RestoreUnitTests; its phones' functions come with STEP 3c): the phone's id from the platform; judge; the gate
    /// of the live server (PLAN 2.6: nothing of the restore leaves this build but for a test server, and nothing waits
    /// for it); a reinstall that takes its copy back through a test server (the fake server of restore_unit.gd); no copy
    /// of a profile that is read-only (the data lane's rule 1); and the two files with PLAN 2.5's carry-over rules,
    /// read and written as Godot's own code reads and writes them (Goldens/Server/restore.json "files" and files/, made
    /// by make_restore.gd).
    /// </summary>
    [Category("Golden")]
    public class RestoreRunTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string ID = "3f9a6c1e2b7d4058";
        const string DEV_ID_1000 = "a7424931d4c359a75b23a2e8370919b87b0e77ef1cc5cabd67ea1fc74f22b711";
        const string STATE = "user://restore_unit_state.json";
        const string OWED = "user://restore_unit_forget.owed";
        const string GOLDEN = "restore.json";

        [SetUp]
        [TearDown]
        public void ForgetQuarantines() => CarryOver.ResetForTests();     // (CarryOver.Lines: this run's, static)

        /// <summary>
        /// One phone and the game's server (restore_unit.gd's api, rows and phones): the server and the clock stay, the
        /// user:// folder stays from run to run (Files: a new one is a reinstall), and each Run is the game started
        /// again: a ServerApi, the profile loaded (GameState with a Guard: not read-only), a Cloud with no key yet and
        /// its DeviceRestore on the phone's id (1000 rounds, no lobby needed, restore_unit.gd's own files).
        /// </summary>
        sealed class World
        {
            public readonly RestoreServer Server = new RestoreServer();
            public readonly TestClock Clock = new TestClock();
            public readonly TestLog Log = new TestLog();
            public MemoryFiles Files = new MemoryFiles();
            public ServerApi Api;
            public GameState Game;
            public TestPhone Phone;

            public DeviceRestore Run(string device = ID, bool loadProfile = true)
            {
                Api = new ServerApi(Server, Clock, Files, null, Log) { OrdersChecked = true };
                Phone = new TestPhone();
                Api.Cloud = Phone;
                Game = new GameState(Files, Clock, new Guard("0123456789abcdef", "", new List<string>(), Clock, Log), Log);
                if (loadProfile)
                    Game.LoadAll();
                return new DeviceRestore(Api, Game, Files, Clock, Log, null, device)
                {
                    StatePath = STATE, OwedPath = OWED, LobbyOnly = false, Rounds = 1000,
                };
            }

            /// The fields of the copy filed under ID's look-up id ({} none, or one that does not open).
            public GDict RowFields()
            {
                if (!Server.Rows.TryGetValue(DEV_ID_1000, out RestoreServer.Row row))
                    return new GDict();
                GDict opened = DeviceRestore.OpenBlob(row.Blob, DeviceRestore.Derive(ID, 1000));
                return GV.Str(opened["err"]) == "" ? (GDict)opened["fields"] : new GDict();
            }
        }

        static int Count(List<string> lines, string line)
        {
            int n = 0;
            foreach (string l in lines)
            {
                if (l == line)
                    n++;
            }
            return n;
        }

        static int Starting(List<string> lines, string start)
        {
            int n = 0;
            foreach (string l in lines)
            {
                if (l.StartsWith(start, StringComparison.Ordinal))
                    n++;
            }
            return n;
        }

        /// The time a kept forget was signed for (its X-WA-Ts header).
        static long TsOf(object copy)
        {
            foreach (object h in (List<object>)copy)
            {
                if (h is string s && s.StartsWith("X-WA-Ts: ", StringComparison.Ordinal))
                    return long.Parse(s.Substring(9), NumberStyles.None, CultureInfo.InvariantCulture);
            }
            return -1;
        }

        /// A golden value as the game's own: each object a GDict, each array a List (integer literals stay longs).
        static object Typed(object v)
        {
            if (v is Dictionary<string, object> d)
            {
                var g = new GDict();
                foreach (KeyValuePair<string, object> e in d)
                    g[e.Key] = Typed(e.Value);
                return g;
            }
            if (v is List<object> list)
            {
                var a = new List<object>(list.Count);
                foreach (object x in list)
                    a.Add(Typed(x));
                return a;
            }
            return v;
        }

        static Dictionary<string, object> Files() => Golden.Obj(Golden.Load(GOLDEN)["files"]);

        static Dictionary<string, object> Part(string name) => Golden.Obj(Files()[name]);

        // ------------------------------------------------------------------ the phone and judge

        [Test]
        public void ThePhonesIdIsItsAndroidId()
        {
            var log = new TestLog();
            var phone = new TestPlatform { UniqueId = " 3F9A6C1E2B7D4058\n" };
            Assert.That(DeviceRestore.PhoneId(phone), Is.EqualTo(ID), "the ANDROID_ID, its edges stripped, in lowercase");
            var on = new DeviceRestore(null, null, null, null, log, phone);
            Assert.That(on.Enabled() && on.Enabled() && on.Device == ID, Is.True, "on with this phone's id");
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] restore on" }), "said once");
            var off = new[]
            {
                new TestPlatform { UniqueId = ID, PerApp = false },                         // before Android 8: one id for every app
                new TestPlatform { UniqueId = ID, Model = "sdk_gphone64_arm64" },            // an emulator's model
                new TestPlatform { UniqueId = ID, ArchitectureName = "x86_64" },             // an x86 build: the CI emulator's
                new TestPlatform { UniqueId = "9774d56d682e549c" },                          // an id many phones share
                new TestPlatform { UniqueId = "" },
            };
            foreach (TestPlatform p in off)
            {
                var offLog = new TestLog();
                var r = new DeviceRestore(null, null, null, null, offLog, p);
                Assert.That(DeviceRestore.PhoneId(p) == "" && !r.Enabled() && r.Device == "", Is.True, "off: " + p.UniqueId + " " + p.Model + " " + p.ArchitectureName);
                Assert.That(offLog.Lines, Is.EqualTo(new[] { "[LoneWolf] restore off" }), "said on a phone");
            }
            var desktopLog = new TestLog();
            var desktop = new DeviceRestore(null, null, null, null, desktopLog, new TestPlatform { OsName = "Linux", UniqueId = ID });
            Assert.That(!desktop.Enabled() && desktopLog.Lines.Count == 0, Is.True, "off on a desktop, and nothing said");
            var given = new DeviceRestore(ID);
            Assert.That(given.Enabled(), Is.True, "a test's own id: on");
        }

        [Test]
        public void JudgeSaysWhatTheLookBeforeTheFirstSaveDoes()
        {
            string me = TestPhone.RandId();
            string other = TestPhone.RandId();
            GDict St(string was, long at = 0, string took = "", long tookAt = 0) =>
                new GDict { ["id"] = me, ["install"] = "mine", ["was"] = was, ["shared"] = false, ["at"] = at, ["sum"] = "", ["took"] = took, ["took_at"] = tookAt, ["keep_at"] = 0L };
            GDict Copy(string id, string install = "theirs", long at = 1000) => new GDict { ["id"] = id, ["install"] = install, ["at"] = at };
            Assert.That(DeviceRestore.Judge(Copy(me), St("none", 5), me), Is.EqualTo("save"), "this account's own copy");
            Assert.That(DeviceRestore.Judge(Copy(other, "i1", 1000), St("found", 0, "i1", 1000), me), Is.EqualTo("save"), "the copy this profile took, not saved since");
            Assert.That(DeviceRestore.Judge(Copy(other, "i1", 1001), St("found", 0, "i1", 1000), me), Is.EqualTo("shared"), "the copy this profile took, saved again since");
            Assert.That(DeviceRestore.Judge(Copy(other), St("net"), me), Is.EqualTo("take"), "a first look-up with no answer: this phone's account before the reinstall");
            Assert.That(DeviceRestore.Judge(Copy(other), St("error"), me), Is.EqualTo("take"), "a first look-up with an error: the same");
            Assert.That(DeviceRestore.Judge(Copy(other), St("none"), me), Is.EqualTo("shared"), "a copy where this phone saw none: another phone");
            Assert.That(DeviceRestore.Judge(Copy(other), St("net", 5), me), Is.EqualTo("shared"), "a copy after this key saved here: another phone");
            Assert.That(DeviceRestore.Judge(Copy(other), St("net", 0, "i9", 3), me), Is.EqualTo("shared"), "another copy than the one this profile took");
        }

        // ------------------------------------------------------------------ the live server (PLAN 2.6)

        [Test]
        public void NothingOfTheRestoreLeavesForTheLiveServer()
        {
            using var env = new ServerUrlEnv(ServerApi.BASE_URL);   // (a player build's server, the live one: named on purpose)
            var w = new World();
            DeviceRestore r = w.Run();
            Assert.That(w.Phone.Start(r, w.Game), Is.True, "the first run's key settles");
            Assert.That(r.Answer == "net" && !r.Busy() && !r.Restored && r.Keys == null && !r.Deriving, Is.True,
                "the look-up ends at once with nothing found (\"net\": the server was not asked), and no keys are made for it");
            Assert.That(Count(w.Log.Lines, DeviceRestore.LiveOffLine), Is.EqualTo(1), "the log says so");
            Assert.That(Starting(w.Log.Lines, "[LoneWolf] restore look-up"), Is.EqualTo(0), "no look-up was made: no seconds to say");
            GDict st = Golden.Input(w.Files.Text(STATE), false) as GDict;
            Assert.That(st != null && GV.Str(st["id"]) == w.Phone.MyId && GV.Str(st["was"]) == "net", Is.True,
                "the key's state keeps that its first look-up could not see what is filed (judge: \"take\" later, never \"shared\")");
            w.Api.HelloOk = true;
            w.Game.Profile["xp"] = 3000L;
            w.Phone.Lobby(r, 5);
            Assert.That(r.Keys == null && !r.Deriving, Is.True, "the lobby's ticks look at nothing: no keys are made");
            bool? told = null;
            string id = w.Phone.MyId;
            r.Forget(w.Phone, ok => told = ok);
            GDict owed = r.ReadOwed(OWED);
            var copies = (List<object>)owed["copies"];
            Assert.That(told == false && copies.Count == DeviceRestore.FORGET_COPIES && DeviceRestore.Signer(copies[0]) == id
                && Golden.Out(owed["gone"]) == Golden.Out(new List<object> { id }), Is.True,
                "DELETE MY DATA's forgets are signed and kept, as with no internet: the server was not told");
            r.SendOwed();
            w.Phone.Lobby(r, 3);
            Assert.That(w.Server.Sent.Count, Is.EqualTo(0), "nothing reached the server: no look-up, save or forget");
            Assert.That(Count(w.Log.Lines, DeviceRestore.LiveOffLine), Is.EqualTo(1), "said once");
            // The next run (the key went with DELETE MY DATA): a forget is owed, so no look-up, and the forget waits.
            DeviceRestore next = w.Run();
            Assert.That(w.Phone.Start(next, w.Game) && next.Answer == "owed" && w.Server.Sent.Count == 0, Is.True,
                "a run that owes a forget makes no look-up, and keeps the forget");
            // A build that may send (here a test server) sends what was kept, as it was signed.
            using var test = new ServerUrlEnv(TestServer);
            DeviceRestore later = w.Run();
            later.SendOwed();
            Assert.That(w.Server.Sent.Count == 1 && w.Server.Sent[0].Path == DeviceRestore.FORGET_PATH && w.Server.Sent[0].Id == id
                && w.Server.Sent[0].Ts == TsOf(copies[0]), Is.True,
                "the kept forget goes once the calls may leave, as it was signed (its signer, its time)");
            Assert.That(!w.Files.Files.ContainsKey(OWED) && later.GoneIds().Count == 1 && later.GoneIds()[0] == id, Is.True,
                "once the server deleted the copy no forget is kept (this run still never takes that account's copy)");
        }

        // ------------------------------------------------------------------ the run, through a test server

        /// [Unity only] A new player's ID waits for the first look-up (Cloud settles the new key after it), so the log says
        /// how long it took, its keys and the server's answer apart; the looks later in the run are not timed.
        [Test]
        public void TheLogSaysHowLongTheFirstLookUpTook()
        {
            using var env = new ServerUrlEnv(TestServer);
            var w = new World();
            w.Server.Hold = true;
            DeviceRestore r = w.Run();
            r.BeginLookup(w.Phone);
            w.Clock.TicksMs += 310;                                  // (the worker makes the keys meanwhile)
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (w.Server.Held.Count == 0 && waited.ElapsedMilliseconds < 30000)
            {
                System.Threading.Thread.Sleep(2);
                r.Tick(0.01, w.Phone);
            }
            Assert.That(w.Server.Held.Count == 1 && r.Busy(), Is.True, "the look-up waits for the server");
            Assert.That(Starting(w.Log.Lines, "[LoneWolf] restore look-up"), Is.EqualTo(0), "nothing said before it is over");
            w.Clock.TicksMs += 1250;
            w.Server.Release();
            Assert.That(!r.Busy() && r.Answer == "none", Is.True, "over: no copy there");
            Assert.That(Count(w.Log.Lines, "[LoneWolf] restore look-up over in 1.56 s (keys 0.31 s, the server 1.25 s): none"), Is.EqualTo(1),
                string.Join("\n", w.Log.Lines));

            w.Phone.MyId = TestPhone.RandId();
            r.Settled(w.Phone.MyId, r.TakeCopy());
            w.Server.Hold = false;
            w.Api.HelloOk = true;
            w.Phone.Lobby(r, 3);
            Assert.That(w.Server.Paths(DeviceRestore.FIND_PATH), Is.EqualTo(2), "the look before the first save");
            Assert.That(Starting(w.Log.Lines, "[LoneWolf] restore look-up"), Is.EqualTo(1), "only the look-up the player's ID waited for");
        }

        [Test]
        public void AReinstallTakesItsCopyBackThroughATestServer()
        {
            using var env = new ServerUrlEnv(TestServer);
            var w = new World();
            DeviceRestore a = w.Run();
            Assert.That(w.Phone.Start(a, w.Game) && a.Answer == "none" && w.Phone.HasIdentity() && !a.Restored, Is.True,
                "restore: a first run with no copy makes a new key as before");
            RestoreServer.Call first = w.Server.Sent[0];
            Assert.That(first.Path == DeviceRestore.FIND_PATH && first.Id == "" && GV.Str(first.Body.Get("dev", "")) == DEV_ID_1000 && first.Body.Count == 1, Is.True,
                "restore: the look-up is unsigned and carries only the look-up id");
            string id = w.Phone.MyId;
            w.Game.Profile.Merge(new GDict { ["name"] = "WOLFIE", ["xp"] = 2600L, ["wins"] = 3L, ["matches"] = 5L, ["kills"] = 9L, ["banner"] = "hive" }, true);
            w.Phone.Lobby(a);
            Assert.That(w.Server.Paths(DeviceRestore.SAVE_PATH), Is.EqualTo(0), "restore: no save before the server's hello answered");
            w.Api.HelloOk = true;
            w.Phone.Lobby(a);
            Assert.That(w.Server.Rows.TryGetValue(DEV_ID_1000, out RestoreServer.Row row) && row.Pid == id && w.Server.Paths(DeviceRestore.SAVE_PATH) == 1
                && GV.Str(w.RowFields().Get("id", "")) == id && GV.Int(w.RowFields().Get("xp", 0L)) == 2600, Is.True,
                "restore: saved after the hello, signed by the account, under the look-up id");
            Assert.That(GV.Int(a.State["at"]) == w.Clock.UnixMs && GV.Str(a.State["sum"]) == DeviceRestore.SumOf(w.RowFields()), Is.True,
                "the state keeps when the copy was saved and of what");
            w.Phone.Multi = true;
            w.Game.Profile["xp"] = 3000L;
            w.Clock.UnixMs += DeviceRestore.SAVE_GAP_MS + 1000;
            w.Phone.Lobby(a, 3);
            Assert.That(w.Server.Paths(DeviceRestore.SAVE_PATH), Is.EqualTo(1), "restore: never saved in a match");
            w.Phone.Multi = false;
            w.Phone.Lobby(a);
            Assert.That(w.Server.Paths(DeviceRestore.SAVE_PATH) == 2 && GV.Int(w.RowFields().Get("xp", 0L)) == 3000, Is.True,
                "a change SAVE_GAP_MS after the last save is saved");
            // A reinstall: the user folder goes (the key, the profile, the state); the copy stays on the server.
            w.Files = new MemoryFiles();
            DeviceRestore b = w.Run();
            Assert.That(w.Phone.Start(b, w.Game) && b.Answer == "found" && b.Restored && b.Notice && w.Phone.MyId != id && w.Phone.ProgressBacks == 1, Is.True,
                "a fresh install finds its copy: a new player ID, WELCOME BACK to say");
            IRestoreLink link = b;
            Assert.That(link is IRestoreNotice said && said.Notice, Is.True,
                "the login and the lobby read the notice through Cloud.Restore (Core's IRestoreNotice beside IRestoreLink)");
            Assert.That(GV.Str(w.Game.Profile["name"]) == "WOLFIE" && GV.Int(w.Game.Profile["xp"]) == 3000 && GV.Int(w.Game.Profile["wins"]) == 3
                && GV.Str(w.Game.Profile["banner"]) == "hive" && GV.Truthy(w.Game.Profile["guest_ok"]), Is.True,
                "the new profile has the copy's name, look and counts");
            Assert.That(Count(w.Log.Lines, "[LoneWolf] restore found"), Is.EqualTo(1), "the log's marker");
            Assert.That(GV.Str(b.State["took"]) == GV.Str(w.RowFields()["install"]) && GV.Int(b.State["took_at"]) == GV.Int(w.RowFields()["at"]), Is.True,
                "the state keeps which copy this profile took");
            w.Api.HelloOk = true;
            w.Phone.Lobby(b);
            Assert.That(w.Server.Rows[DEV_ID_1000].Pid == w.Phone.MyId && GV.Str(w.RowFields()["install"]) == GV.Str(b.State["install"])
                && GV.Int(w.RowFields()["xp"]) == 3000 && b.Checked, Is.True,
                "the new account looks first (the copy it took, not saved since: judge says save) and saves over it");
        }

        [Test]
        public void NoCopyOfAProfileThatIsReadOnly()
        {
            using var env = new ServerUrlEnv(TestServer);
            var w = new World();
            DeviceRestore r = w.Run(loadProfile: false);       // (GameState fails closed: read-only until it has read the profile)
            Assert.That(w.Game.ProfileReadOnly, Is.True);
            Assert.That(w.Phone.Start(r, w.Game) && r.Answer == "none", Is.True, "the first look-up still goes");
            w.Api.HelloOk = true;
            w.Phone.Lobby(r, 3);
            Assert.That(w.Server.Paths(DeviceRestore.FIND_PATH) == 1 && w.Server.Paths(DeviceRestore.SAVE_PATH) == 0 && w.Server.Rows.Count == 0, Is.True,
                "no look before a save, no save: a read-only profile is never filed (the data lane's rule 1)");
            w.Game.LoadAll();
            w.Phone.Lobby(r);
            Assert.That(w.Server.Paths(DeviceRestore.SAVE_PATH) == 1 && w.Server.Rows.Count == 1, Is.True, "once the profile may be saved, its copy is");
        }

        // ------------------------------------------------------------------ the files (PLAN 2.5), Godot's bytes

        [Test]
        [Category("Golden")]
        public void TheStateFileReadsAndWritesAsGodots()
        {
            Dictionary<string, object> part = Part("state");
            string id = Golden.Str(Files()["id"]);
            var files = new MemoryFiles();
            files.Files[DeviceRestore.STATE_PATH] = Golden.Bytes("files/restore_state.json");
            files.Files[DeviceRestore.STATE_PATH + ".bak"] = Golden.Bytes("files/restore_state.json.bak");
            var log = new TestLog();
            var r = new DeviceRestore(null, null, files, new TestClock(), log, null, ID);
            GDict st = r.StateFor(id);
            Assert.That(Golden.Out(st), Is.EqualTo(Golden.Out(Typed(part["read"]))), "_state_for of Godot's file");
            var into = new MemoryFiles();
            var w = new DeviceRestore(null, null, into, new TestClock(), log, null, ID) { State = st.Duplicate() };
            w.WriteState();
            Assert.That(into.Files[DeviceRestore.STATE_PATH], Is.EqualTo(Golden.Bytes("files/restore_state.json")), "written back: Godot's bytes");
            r.WriteState();
            Assert.That(files.Files[DeviceRestore.STATE_PATH], Is.EqualTo(Golden.Bytes("files/restore_state.json")), "over Godot's file: the same bytes");
            Assert.That(files.Files[DeviceRestore.STATE_PATH + ".bak"], Is.EqualTo(Golden.Bytes("files/restore_state.json")), "Godot's file is the .bak");
            // An earlier build's state (its keys "hold", "free_of", "keep", "from"), values of other kinds, a later key.
            Dictionary<string, object> old = Part("state_old");
            var oldFiles = new MemoryFiles();
            oldFiles.Files[STATE] = Golden.Bytes("files/restore_state_old.json");
            var o = new DeviceRestore(null, null, oldFiles, new TestClock(), log, null, ID) { StatePath = STATE };
            Assert.That(Golden.Out(o.StateFor(id)), Is.EqualTo(Golden.Out(Typed(old["read"]))), "_state_for of an earlier build's file");
            o.WriteState();
            var written = (GDict)Golden.Input(oldFiles.Text(STATE), false);
            Assert.That(written.Has("later") && GV.Str(written["later"]) == "kept", Is.True, "a key this build does not know is written back (PLAN 2.5)");
            foreach (string gone in new[] { "hold", "free_of", "keep", "from" })
                Assert.That(written.Has(gone), Is.False, "the earlier build's \"" + gone + "\" is left out, as Godot leaves it");
            Assert.That(GV.Str(written["was"]) == "" && GV.Int(written["at"]) == 1764990000000 && GV.Int(written["took_at"]) == 0, Is.True,
                "each value of the wrong kind is the fresh one, the times whole numbers");
        }

        [Test]
        [Category("Golden")]
        public void TheForgetsFileReadsAndWritesAsGodots()
        {
            var log = new TestLog();
            var files = new MemoryFiles();
            files.Files[DeviceRestore.OWED_PATH] = Golden.Bytes("files/restore_forget.owed");
            files.Files[DeviceRestore.OWED_PATH + ".bak"] = Golden.Bytes("files/restore_forget.owed.bak");
            foreach (string name in new[] { "restore_forget_old.owed", "restore_forget_mixed.owed", "restore_forget_other.owed" })
                files.Files["user://" + name] = Golden.Bytes("files/" + name);
            var r = new DeviceRestore(null, null, files, new TestClock(), log, null, ID);
            foreach (string part in new[] { "owed", "owed_old", "owed_mixed", "owed_other" })
            {
                Dictionary<string, object> p = Part(part);
                Assert.That(Golden.Out(r.ReadOwed(Golden.Str(p["path"]))), Is.EqualTo(Golden.Out(Typed(p["read"]))), "read_owed of " + Golden.Str(p["path"]));
            }
            Dictionary<string, object> owed = Part("owed");
            var read = (GDict)Typed(Golden.Obj(owed["read"]));
            var into = new MemoryFiles();
            var w = new DeviceRestore(null, null, into, new TestClock(), log, null, ID);
            w.WriteOwed((List<object>)read["copies"], (List<object>)read["gone"]);
            Assert.That(into.Files[DeviceRestore.OWED_PATH], Is.EqualTo(Golden.Bytes("files/restore_forget.owed")), "written: Godot's bytes");
            // The earlier build's single forget is written as copies: its "headers" is left out.
            var o = new DeviceRestore(null, null, files, new TestClock(), log, null, ID) { OwedPath = "user://restore_forget_old.owed" };
            GDict old = o.ReadOwed(o.OwedPath);
            o.WriteOwed((List<object>)old["copies"], (List<object>)old["gone"]);
            var written = (GDict)Golden.Input(files.Text(o.OwedPath), false);
            Assert.That(!written.Has("headers") && ((List<object>)written["copies"]).Count == 1 && GV.Str(written["path"]) == DeviceRestore.FORGET_PATH, Is.True,
                "the earlier build's forget is kept as a copy, without its old key");
            Assert.That(GoneOf(o), Is.EqualTo(new List<string> { Golden.Str(Files()["id"]) }), "gone_ids: the deleted account");
        }

        static List<string> GoneOf(DeviceRestore r) => r.GoneIds();

        // ------------------------------------------------------------------ the files (PLAN 2.5): unreadable

        [Test]
        public void AnUnreadableStateFileIsKeptAsItIs()
        {
            using var env = new ServerUrlEnv(ServerApi.BASE_URL);   // (the live server: nothing is sent, "net")
            var w = new World();
            w.Files.Put(STATE, "{\"id\": \"cut short");
            DeviceRestore r = w.Run();
            Assert.That(w.Phone.Start(r, w.Game), Is.True);
            Assert.That(w.Files.Text(STATE), Is.EqualTo("{\"id\": \"cut short"), "the file is left as it was (the migration window)");
            Assert.That(w.Files.Quarantined(STATE).Count == 1 && w.Files.Text(w.Files.Quarantined(STATE)[0]) == "{\"id\": \"cut short", Is.True,
                "a copy of it is kept (CarryOver.Quarantine)");
            Assert.That(Starting(w.Log.Lines, "[LoneWolf] unreadable restore_unit_state.json ") == 1
                && Starting(CarryOver.Lines(), "restore_unit_state.json: ") == 1, Is.True, "the log and GameState.Unreadable say so");
            Assert.That(Count(w.Log.Lines, "[LoneWolf] restore_unit_state.json not saved: it is read-only in this version (kept for this run only)"), Is.EqualTo(1),
                "what this run keeps is not written over it, and the log says so");
            Assert.That(GV.Str(r.StateFor(w.Phone.MyId)["was"]), Is.EqualTo("net"), "this run keeps the state in memory");
        }

        // ------------------------------------------------------------------ DELETE MY DATA on a phone with a wrong date

        const long HOUR = 3600 * 1000;

        /// <summary>
        /// A world whose server has a clock of its own, `hours` behind the phone's, and an account with a copy there from an
        /// earlier run with the right date. `heard`: the server answered this run already (each answer says its time).
        /// </summary>
        static World DateOff(double hours, bool heard, out DeviceRestore r)
        {
            var w = new World();
            w.Server.Now = w.Clock.UnixMs;
            w.Clock.UnixMs += (long)(hours * HOUR);
            w.Server.Down = !heard;
            r = w.Run();
            Assert.That(w.Phone.Start(r, w.Game) && r.Answer == (heard ? "none" : "net"), Is.True, "the run's key settles");
            w.Server.Down = false;
            w.Server.Rows[DEV_ID_1000] = new RestoreServer.Row { Pid = w.Phone.MyId, Blob = "AAAA" };
            w.Server.Last[w.Phone.MyId] = w.Server.Now - HOUR;
            return w;
        }

        /// <summary>
        /// A phone whose date is a day off deletes its copy at once, as one with the right date: its forget carries the
        /// server's time. Heard of before, the first one is right; else the refusal says it (409 "clock"; "ts", with the
        /// account's last time, on a phone behind), and the forgets are signed once more while the key is still here.
        /// </summary>
        [TestCase(24, true)]
        [TestCase(24, false)]
        [TestCase(-24, true)]
        [TestCase(-24, false)]
        public void APhoneADayOffDeletesItsCopyAtOnce(int hours, bool heard)
        {
            using var env = new ServerUrlEnv(TestServer);
            World w = DateOff(hours, heard, out DeviceRestore r);
            var told = new List<bool>();
            r.Forget(w.Phone, ok => told.Add(ok));
            Assert.That(told, Is.EqualTo(new[] { true }), "the server deleted the copy, said once");
            Assert.That(w.Server.Rows.Count == 0 && !w.Files.Files.ContainsKey(OWED), Is.True, "no copy there, no forget kept");
            Assert.That(w.Server.Paths(DeviceRestore.FORGET_PATH), Is.EqualTo(heard ? 1 : 2), "one call, or one more after the refusal");
            Assert.That(w.Server.Last[w.Phone.MyId], Is.InRange(w.Server.Now, w.Server.Now + 5 * 60 * 1000), "its time is the server's");
        }

        /// A call signed for the phone's own date that nobody answered (no internet) was never taken, and the account's last call
        /// may itself be some hours ahead (made by this phone at another date): neither keeps the forget from being taken.
        [Test]
        public void AForgetIsTakenWhateverWasSignedOnTheWrongDateBefore()
        {
            using var env = new ServerUrlEnv(TestServer);
            foreach ((bool heard, double lastHours, int calls) in new[] { (true, -1.0, 1), (false, -1.0, 2), (false, 3.0, 3) })
            {
                World w = DateOff(24, heard, out DeviceRestore r);
                w.Server.Last[w.Phone.MyId] = w.Server.Now + (long)(lastHours * HOUR);
                w.Server.Down = true;
                w.Api.Request("GET", "/v1/me", null);
                Assert.That(w.Api.LastTs(), Is.GreaterThanOrEqualTo(w.Clock.UnixMs), "(signed a day ahead, not answered)");
                w.Server.Down = false;
                var told = new List<bool>();
                r.Forget(w.Phone, ok => told.Add(ok));
                string what = heard + " " + lastHours;
                Assert.That(told, Is.EqualTo(new[] { true }), what);
                Assert.That(w.Server.Rows.Count == 0 && !w.Files.Files.ContainsKey(OWED), Is.True, what);
                Assert.That(w.Server.Paths(DeviceRestore.FORGET_PATH), Is.EqualTo(calls), what);
            }
        }

        /// With no internet the forgets wait for the next run, whose first call the first of them is: for the server's time
        /// too, so it is taken then (with the phone's own, a day ahead, it was refused for half a day more).
        [TestCase(24)]
        [TestCase(-24)]
        public void AForgetKeptOnAPhoneADayOffIsTakenByTheNextRun(int hours)
        {
            using var env = new ServerUrlEnv(TestServer);
            World w = DateOff(hours, true, out DeviceRestore r);
            string id = w.Phone.MyId;
            w.Server.Down = true;
            bool? told = null;
            r.Forget(w.Phone, ok => told = ok);
            Assert.That(told == false && ((List<object>)r.ReadOwed(OWED)["copies"]).Count == DeviceRestore.FORGET_COPIES, Is.True, "kept");
            w.Server.Down = false;
            int before = w.Server.Paths(DeviceRestore.FORGET_PATH);
            DeviceRestore next = w.Run();
            Assert.That(w.Phone.Start(next, w.Game) && next.Answer == "owed", Is.True);
            Assert.That(w.Server.Paths(DeviceRestore.FORGET_PATH) == before + 1 && w.Server.Rows.Count == 0 && !w.Files.Files.ContainsKey(OWED), Is.True,
                "the first call of the next run deletes the copy");
            Assert.That(next.GoneIds(), Is.EqualTo(new[] { id }), "(and that account's copy is never taken in it)");
        }

        /// A date the server takes (up to half a day ahead) stays the phone's: the account's other calls are signed with it, and
        /// a forget for the server's earlier time would be older than one of them (a paid room called off goes before it).
        [TestCase(3)]
        [TestCase(-3)]
        public void AForgetOfAPhoneSomeHoursOffIsNewerThanItsOtherCalls(int hours)
        {
            using var env = new ServerUrlEnv(TestServer);
            World w = DateOff(hours, true, out DeviceRestore r);
            w.Server.Last.Clear();
            w.Server.Hold = true;
            w.Api.Request("GET", "/v1/me", null);                   // (a call still out)
            w.Api.Request("POST", "/v1/t/leave", new GDict(), null, true);
            bool? told = null;
            r.Forget(w.Phone, ok => told = ok);
            while (w.Server.Held.Count > 0)
                w.Server.Release();
            Assert.That(told, Is.True);
            Assert.That(w.Server.Paths(DeviceRestore.FORGET_PATH), Is.EqualTo(1), "never refused as older");
            Assert.That(w.Server.Last[w.Phone.MyId], Is.EqualTo(w.Clock.UnixMs + DeviceRestore.FORGET_AHEAD_MS).Within(1000), "FORGET_AHEAD_MS after them");
        }

        /// Refused a second time, the forgets are kept and asked again later (never a loop); a refusal that comes when the key
        /// is gone, or another account's is there, leaves them as they were signed.
        [Test]
        public void ARefusedDateIsAnsweredOnceAndOnlyWithItsOwnKey()
        {
            using var env = new ServerUrlEnv(TestServer);
            World w = DateOff(24, false, out DeviceRestore r);
            w.Server.ForgetAnswers.Add((409, "clock", false));
            w.Server.ForgetAnswers.Add((409, "clock", false));
            w.Server.Now = w.Clock.UnixMs;                              // (a server that refuses whatever the time)
            bool? told = null;
            string id = w.Phone.MyId;
            r.Forget(w.Phone, ok => told = ok);
            var kept = (List<object>)r.ReadOwed(OWED)["copies"];
            Assert.That(told == false && w.Server.Paths(DeviceRestore.FORGET_PATH) == 2 && kept.Count == DeviceRestore.FORGET_COPIES
                && DeviceRestore.Signer(kept[0]) == id, Is.True, "two calls, then kept");

            foreach (string other in new[] { "", TestPhone.RandId() })
            {
                w = DateOff(24, false, out r);
                w.Server.Hold = true;
                told = null;
                id = w.Phone.MyId;
                r.Forget(w.Phone, ok => told = ok);
                string before = w.Files.Text(OWED);
                w.Phone.MyId = other;                                   // (DELETE MY DATA waits only so long for the answer)
                while (w.Server.Held.Count > 0)
                    w.Server.Release();
                Assert.That(told == false && w.Server.Paths(DeviceRestore.FORGET_PATH) == 1 && w.Files.Text(OWED) == before, Is.True,
                    other == "" ? "no key: nothing signed" : "another account's key: nothing signed");
            }
        }

        [Test]
        public void AnUnreadableForgetsFileIsKeptAsItIs()
        {
            using var env = new ServerUrlEnv(TestServer);
            var w = new World();
            w.Files.Put(OWED, "[\"not\", \"an object\"]");
            DeviceRestore r = w.Run();
            Assert.That(w.Phone.Start(r, w.Game) && r.Answer == "none", Is.True, "nothing owed can be read: the look-up goes");
            Assert.That(w.Files.Quarantined(OWED).Count == 1 && Starting(CarryOver.Lines(), "restore_unit_forget.owed: ") == 1, Is.True,
                "a copy is kept and GameState.Unreadable says so");
            w.Server.Down = true;
            bool? told = null;
            string id = w.Phone.MyId;
            r.Forget(w.Phone, ok => told = ok);
            Assert.That(told == false && w.Files.Text(OWED) == "[\"not\", \"an object\"]", Is.True,
                "DELETE MY DATA's forgets are not written over the file (the migration window)");
            Assert.That(Count(w.Log.Lines, "[LoneWolf] restore_unit_forget.owed not saved: it is read-only in this version (kept for this run only)"), Is.EqualTo(1),
                "the log says they are kept for this run only");
            Assert.That(r.GoneIds().Contains(id), Is.True, "this run never takes the deleted account's copy back");
            w.Server.Down = false;
            int before = w.Server.Paths(DeviceRestore.FORGET_PATH);
            w.Clock.TicksMs += DeviceRestore.OWED_RETRY_MS + 1000;
            r.Reset();
            w.Phone.Lobby(r);
            Assert.That(w.Server.Paths(DeviceRestore.FORGET_PATH) == before + 1 && w.Server.Sent[w.Server.Sent.Count - 1].Id == id, Is.True,
                "this run sends the kept forget again from memory");
        }

        /// The first `n` bytes of a file Godot wrote, then `tail`: a file a crash cut short (with bytes that are no
        /// UTF-8 text, which only a byte-for-byte copy keeps).
        static byte[] Cut(byte[] file, int n, params byte[] tail)
        {
            var b = new byte[n + tail.Length];
            Array.Copy(file, b, n);
            Array.Copy(tail, 0, b, n, tail.Length);
            return b;
        }

        /// <summary>
        /// restore_state.json at its own path, cut short beside the .bak Godot wrote before it (settled's state,
        /// files/restore_state.json.bak): game.gd read_json then reads the .bak, so _state_for gives the .bak's state.
        /// The file is copied once, byte for byte, logged and shown, and read-only in the migration window (this run's
        /// write is kept in memory); the next start reads the .bak again and names the copy made before; the file and
        /// its .bak stay exactly as they were.
        /// </summary>
        [Test]
        [Category("Golden")]
        public void AStateFileThatDoesNotReadIsQuarantinedOnceAndItsBakIsReadAsGodotReadsIt()
        {
            string id = Golden.Str(Files()["id"]);
            string bak = Golden.Out(Golden.Input(Golden.Text("files/restore_state.json.bak"), true));
            byte[] broken = Cut(Golden.Bytes("files/restore_state.json"), 40, 0x00, 0xFF, 0xFE, 0x80);
            var files = new MemoryFiles();
            files.Files[DeviceRestore.STATE_PATH] = broken;
            files.Files[DeviceRestore.STATE_PATH + ".bak"] = Golden.Bytes("files/restore_state.json.bak");
            var clock = new TestClock();
            var log = new TestLog();
            var r = new DeviceRestore(null, null, files, clock, log, null, ID);
            GDict st = r.StateFor(id);
            Assert.That(Golden.Out(st), Is.EqualTo(bak), "_state_for of the .bak Godot wrote (read_json: the file does not read)");
            List<string> copies = files.Quarantined(DeviceRestore.STATE_PATH);
            Assert.That(copies.Count == 1 && files.Quarantined(DeviceRestore.STATE_PATH + ".bak").Count == 0, Is.True, "one copy, of the file alone");
            Assert.That(files.Files[copies[0]], Is.EqualTo(broken), "the copy is the file, byte for byte");
            Assert.That(Starting(log.Lines, "[LoneWolf] unreadable restore_state.json is not JSON") == 1
                && Starting(CarryOver.Lines(), "restore_state.json: is not JSON") == 1, Is.True,
                "the log and GameState.Unreadable say so: " + string.Join(" | ", log.Lines));
            SortedDictionary<string, byte[]> kept = files.Snapshot();
            st["at"] = clock.UnixMs;
            st["sum"] = "a later save's";
            r.WriteState();
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "this run's write goes over neither the file nor its .bak (the migration window)");
            Assert.That(Count(log.Lines, "[LoneWolf] restore_state.json not saved: it is read-only in this version (kept for this run only)"), Is.EqualTo(1),
                "the log says so");
            r.State = new GDict();      // (read again, not the state in hand: through SaveFiles' hold)
            Assert.That(GV.Int(r.StateFor(id)["at"]), Is.EqualTo(clock.UnixMs), "this run keeps it in memory");
            var nextLog = new TestLog();
            var next = new DeviceRestore(null, null, files, clock, nextLog, null, ID);
            Assert.That(Golden.Out(next.StateFor(id)), Is.EqualTo(bak), "the next start reads the file again: the .bak's state");
            Assert.That(nextLog.Lines.Contains("WARNING: [CarryOver] restore_state.json is kept as it was; its copy: " + SaveFiles.Name(copies[0]) + " (made before)"),
                Is.True, "the next start names the copy made before: " + string.Join(" | ", nextLog.Lines));
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "the file, its .bak and the one copy as they were: nothing added");
        }

        /// <summary>
        /// restore_forget.owed at its own path, cut short beside the .bak Godot wrote (DELETE MY DATA's forgets of a
        /// deleted account with no answer from the server, files/restore_forget.owed.bak: the same bytes as Godot's file):
        /// game.gd read_json then reads the .bak, so read_owed gives what Godot's gives for that file, those forgets are
        /// still owed (no look-up while one is) and the deleted account's copy is never taken. The file is copied once,
        /// byte for byte, logged and shown, and read-only in the migration window (this run's write is kept in memory);
        /// the next start reads the .bak again and names the copy made before; the file and its .bak stay as they were.
        /// </summary>
        [Test]
        [Category("Golden")]
        public void AForgetsFileThatDoesNotReadIsQuarantinedOnceAndTheForgetsOfItsBakAreStillOwed()
        {
            string id = Golden.Str(Files()["id"]);
            string godot = Golden.Out(Typed(Part("owed")["read"]));
            byte[] broken = Cut(Golden.Bytes("files/restore_forget.owed"), 1000);
            var files = new MemoryFiles();
            files.Files[DeviceRestore.OWED_PATH] = broken;
            files.Files[DeviceRestore.OWED_PATH + ".bak"] = Golden.Bytes("files/restore_forget.owed.bak");
            var clock = new TestClock();
            var log = new TestLog();
            var r = new DeviceRestore(null, null, files, clock, log, null, ID);
            GDict owed = r.ReadOwed(DeviceRestore.OWED_PATH);
            Assert.That(Golden.Out(owed), Is.EqualTo(godot), "read_owed of the .bak Godot wrote (read_json: the file does not read)");
            r.BeginLookup(new TestPhone());
            Assert.That(r.Answer == "owed" && !r.Busy(), Is.True, "its forgets are owed: no look-up before they went");
            Assert.That(r.GoneIds(), Is.EqualTo(new List<string> { id }), "the deleted account's copy is never taken");
            List<string> copies = files.Quarantined(DeviceRestore.OWED_PATH);
            Assert.That(copies.Count == 1 && files.Quarantined(DeviceRestore.OWED_PATH + ".bak").Count == 0, Is.True, "one copy, of the file alone");
            Assert.That(files.Files[copies[0]], Is.EqualTo(broken), "the copy is the file, byte for byte");
            Assert.That(Starting(log.Lines, "[LoneWolf] unreadable restore_forget.owed is not JSON") == 1
                && Starting(CarryOver.Lines(), "restore_forget.owed: is not JSON") == 1, Is.True,
                "the log and GameState.Unreadable say so: " + string.Join(" | ", log.Lines));
            SortedDictionary<string, byte[]> kept = files.Snapshot();
            var held = (List<object>)owed["copies"];
            r.WriteOwed(held.GetRange(1, held.Count - 1), (List<object>)owed["gone"]);      // (the first forget's time was taken: the next)
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "this run's write goes over neither the file nor its .bak (the migration window)");
            Assert.That(Count(log.Lines, "[LoneWolf] restore_forget.owed not saved: it is read-only in this version (kept for this run only)"), Is.EqualTo(1),
                "the log says so");
            Assert.That(((List<object>)r.ReadOwed(DeviceRestore.OWED_PATH)["copies"]).Count, Is.EqualTo(held.Count - 1), "this run keeps it in memory");
            var nextLog = new TestLog();
            var next = new DeviceRestore(null, null, files, clock, nextLog, null, ID);
            Assert.That(Golden.Out(next.ReadOwed(DeviceRestore.OWED_PATH)), Is.EqualTo(godot), "the next start reads the file again: the .bak's forgets");
            Assert.That(nextLog.Lines.Contains("WARNING: [CarryOver] restore_forget.owed is kept as it was; its copy: " + SaveFiles.Name(copies[0]) + " (made before)"),
                Is.True, "the next start names the copy made before: " + string.Join(" | ", nextLog.Lines));
            Assert.That(files.Snapshot(), Is.EqualTo(kept), "the file, its .bak and the one copy as they were: nothing added");
        }
    }
}
