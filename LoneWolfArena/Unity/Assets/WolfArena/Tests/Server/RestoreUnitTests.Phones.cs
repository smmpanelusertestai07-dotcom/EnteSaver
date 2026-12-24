using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// tests/restore_unit.gd (pin 19eeff1), STEP 3c: its functions that run phones against its fake server, and _quiet,
    /// one [Test] each with the Godot name, each check with its Godot message. Its fake server is RestoreServer (the
    /// game's IHttp: one row per look-up id and per account, signed calls taken only when newer); a phone is a
    /// CloudPhone (cloud.gd's identity driving a DeviceRestore on a given id, with a key file), the phones of a test
    /// sharing one user:// folder (MemoryFiles), one ServerApi (restore_unit.gd's `api`: its transport is the fake
    /// server) and one GameState (Game: its profile). The restore's calls go out only to a test server (PLAN 2.6:
    /// LW_SERVER_URL is 127.0.0.1 for these tests; the requests never leave the test). Time is the test's clock, moved
    /// by each frame's delta (CloudPhone): Godot's run takes the real clock.
    /// Not here (the ui lane's): the texts _forget_errors and _quiet read of Login (privacy_sections, terms_sections,
    /// GUEST_NOTE_BACK) and SettingsAccount (done_text, DELETE_TEXT).
    /// </summary>
    public partial class RestoreUnitTests
    {
        const string STATE = "user://restore_unit_state.json";
        const string STATE_B = "user://restore_unit_state_b.json";
        const string OWED = "user://restore_unit_forget.owed";
        const string TestServer = "http://127.0.0.1:47841";

        RestoreServer server;           // (rows, last, sent, down, hold, held, find_err, forget_answers)
        ServerApi api;
        MemoryFiles files;              // (user://: the phones of a test share it)
        TestClock clock;
        TestLog log;
        GameState game;                 // (Game: the profile)
        ServerUrlEnv url;

        [SetUp]
        public void Begin()
        {
            CarryOver.ResetForTests();
            url = new ServerUrlEnv(TestServer);
            server = new RestoreServer();
            clock = new TestClock();
            log = new TestLog();
            files = new MemoryFiles();
            api = new ServerApi(server, clock, files, null, log) { OrdersChecked = true };
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.LoadAll();
        }

        [TearDown]
        public void End()
        {
            url?.Dispose();
            url = null;
            CarryOver.ResetForTests();
        }

        // ------------------------------------------------------------------ the fake server and phones

        /// (_wipe) What an uninstall leaves of the game on the phone: nothing (the kept forgets only when `keepOwed`).
        void Wipe(bool keepOwed = false)
        {
            var paths = new List<string> { CloudPhone.KEY_PATH, STATE, STATE_B };
            if (!keepOwed)
                paths.Add(OWED);
            foreach (string p in paths)
            {
                foreach (string f in new[] { p, p + ".bak", p + ".tmp" })
                    files.Files.Remove(f);
            }
        }

        /// (_phone) The game on a phone with this `id` (its key file and restore state as they are now), the profile a
        /// new install's. (Godot's also sets api.closed = false: no call of these tests closes this phone's account.)
        CloudPhone Phone(string id, string state = STATE)
        {
            var restore = new DeviceRestore(api, game, files, clock, log, null, id)
            {
                StatePath = state, OwedPath = OWED, LobbyOnly = false, Rounds = 1000,
            };
            var c = new CloudPhone(restore, files, clock, game);
            api.Cloud = c;
            api.HelloOk = false;
            game.Profile = GameState.DefaultProfile();
            return c;
        }

        /// (_start) The phone's start until its key is settled: whether it is.
        static bool Start(CloudPhone c)
        {
            c.PrepareIdentity();
            var waited = Stopwatch.StartNew();
            while (c.MyId == "" && waited.ElapsedMilliseconds < 30000)
            {
                Thread.Sleep(1);
                c.TickIdentity(0.01);
            }
            return c.MyId != "";
        }

        /// (_lobby) The lobby a while: n of DeviceRestore's slow ticks (saves, looks, owed forgets), the key derivation's
        /// thread waited for.
        static void Lobby(CloudPhone c, int n = 1)
        {
            for (int i = 0; i < n; i++)
            {
                c.TickIdentity(DeviceRestore.TICK_S + 0.01);
                var waited = Stopwatch.StartNew();
                while (c.Restore.Deriving && waited.ElapsedMilliseconds < 10000)
                {
                    Thread.Sleep(1);
                    c.TickIdentity(0.0);
                }
            }
        }

        /// (_paths)
        int Paths(string of, int since = 0) => server.Paths(of, since);

        /// (_done) (Godot also waits for the phone's key thread, then frees it: here the key is made at once.)
        static void Done(CloudPhone c) => c.Restore.Reset();

        /// (_other_phone) Another phone's key file is not this one's: the key file goes, the rest stays.
        void OtherPhone()
        {
            files.Files.Remove(CloudPhone.KEY_PATH);
            files.Files.Remove(CloudPhone.KEY_PATH + ".bak");
        }

        /// (_row_fields) The fields of the copy filed under ID's look-up id ({} none, or one that does not open).
        GDict RowFields()
        {
            string blob = server.Rows.TryGetValue(DEV_ID_1000, out RestoreServer.Row row) ? row.Blob : "";
            GDict opened = DeviceRestore.OpenBlob(blob, DeviceRestore.Derive(ID, 1000));
            return Err(opened) == "" ? (GDict)opened["fields"] : new GDict();
        }

        /// The account whose row is filed under ID's look-up id ("" none: rows.get(DEV_ID_1000, {}).get("pid", "")).
        string RowPid() => server.Rows.TryGetValue(DEV_ID_1000, out RestoreServer.Row row) ? row.Pid : "";

        /// The fields of that row as it opens ({"err", "fields"}).
        GDict RowOpened() => DeviceRestore.OpenBlob(server.Rows[DEV_ID_1000].Blob, DeviceRestore.Derive(ID, 1000));

        /// (_file_copy) A copy of `profile` made by account `id` on install `install` at `at` (the clock's now when
        /// none), filed under ID's look-up id.
        void FileCopy(string id, GDict profile, string install, long at = -1)
        {
            GDict f = DeviceRestore.FieldsOf(profile, id, install, at >= 0 ? at : clock.UnixMs);
            server.Rows[DEV_ID_1000] = new RestoreServer.Row { Pid = id, Blob = DeviceRestore.Seal(f, DeviceRestore.Derive(ID, 1000)) };
        }

        /// (_delete) DELETE MY DATA's part here: the forget (told: [answered, deleted]), then the key and id go.
        static void Delete(CloudPhone c, bool[] told) => c.Restore.Forget(c, ok =>
        {
            told[0] = true;
            told[1] = ok;
        });

        /// DeviceRestore.read_owed(OWED) (static in Godot: here a restore of its own reads the file).
        GDict ReadOwed() => new DeviceRestore(null, null, files, clock, log, null, ID).ReadOwed(OWED);

        /// (_ts_of) The time of a signed request's headers (X-WA-Ts), -1 when there is none.
        static long TsOf(object headers)
        {
            foreach (object h in (IEnumerable)headers)
            {
                if (h is string s && s.StartsWith("X-WA-Ts: ", StringComparison.Ordinal))
                    return long.Parse(s.Substring(9), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            }
            return -1;
        }

        /// A list of ids as GDScript's str() of an Array of texts shows it.
        static string IdList(object list)
        {
            var parts = new List<string>();
            foreach (object x in (IEnumerable)list)
                parts.Add(x as string ?? "?");
            return Text(parts);
        }

        static string Num(long n) => n.ToString(CultureInfo.InvariantCulture);

        static bool HasMark(CloudPhone c) => c.Restore.State.Get("shared") is bool b && b;

        // ------------------------------------------------------------------ save, reinstall, find

        /// Install 1 plays and saves; a reinstall finds its copy: a new player ID with the old progress.
        [Test]
        public void Reinstall()
        {
            Wipe();
            server.Rows.Clear();
            server.Sent.Clear();
            CloudPhone a = Phone(ID);
            Assert.That(Start(a) && a.Restore.Answer == "none" && a.HasIdentity() && !a.Restore.Restored,
                "restore: a first run with no copy makes a new key as before");
            RestoreServer.Call first = server.Sent.Count > 0 ? server.Sent[0] : new RestoreServer.Call { Id = "x" };
            Assert.That(first.Path == DeviceRestore.FIND_PATH && first.Id == "" && GV.Str(first.Body.Get("dev", "")) == DEV_ID_1000 && first.Body.Count == 1,
                "restore: the look-up is unsigned and carries only the look-up id");
            string id = a.MyId;
            game.Profile.Merge(new GDict { ["name"] = "WOLFIE", ["xp"] = 2600L, ["wins"] = 3L, ["matches"] = 5L, ["kills"] = 9L, ["banner"] = "hive" }, true);
            Lobby(a);
            Assert.That(Paths(DeviceRestore.SAVE_PATH) == 0, "restore: no save before the server's hello answered");
            api.HelloOk = true;
            Lobby(a);
            Assert.That(RowPid() == id && Paths(DeviceRestore.SAVE_PATH) == 1 && GV.Str(RowFields().Get("id", "")) == id,
                "restore: saved after the hello, signed by the account, under the look-up id");
            a.Multi = true;
            game.Profile["xp"] = 3000L;
            Lobby(a, 3);
            a.Multi = false;
            Assert.That(Paths(DeviceRestore.SAVE_PATH) == 1, "restore: never saved in a match");
            Lobby(a, 3);
            Assert.That(Paths(DeviceRestore.SAVE_PATH) == 1, "restore: a change waits SAVE_GAP_MS after the last save");
            a.Restore.State["at"] = GV.Int(a.Restore.State["at"]) - DeviceRestore.SAVE_GAP_MS - 1000;
            Lobby(a);
            Assert.That(Paths(DeviceRestore.SAVE_PATH) == 2, "restore: saved again once the copied fields changed, SAVE_GAP_MS later");
            Lobby(a, 3);
            Assert.That(Paths(DeviceRestore.SAVE_PATH) == 2, "restore: nothing saved while nothing changed");
            string oldPk = a.PublicKeyPem();
            Done(a);
            // The reinstall: the key and the state are gone; the server's copy stays.
            Wipe();
            server.Sent.Clear();
            CloudPhone b = Phone(ID);
            Assert.That(Start(b) && b.MyId != id && b.PublicKeyPem() != oldPk && b.Restore.Answer == "found" && b.Restore.Restored
                && b.Restore.Notice && b.HasIdentity(), "restore: after a reinstall the same phone gets a new player ID (the copy holds no key)");
            Assert.That(GV.Str(game.Profile["name"]) == "WOLFIE" && GV.Int(game.Profile["xp"]) == 3000 && GV.Int(game.Profile["wins"]) == 3
                && GV.Str(game.Profile["banner"]) == "hive" && GV.Truthy(game.Profile["guest_ok"]), "restore: and the old name, look, level and counts");
            Assert.That(files.Files.ContainsKey(CloudPhone.KEY_PATH) && CloudPhone.PublicOf(files.Text(CloudPhone.KEY_PATH)) == b.PublicKeyPem(),
                "restore: the new key is kept as before");
            api.HelloOk = true;
            Lobby(b);
            GDict mine = RowFields();
            Assert.That(RowPid() == b.MyId && !HasMark(b) && GV.Str(mine.Get("id", "")) == b.MyId
                && GV.Str(mine.Get("install", "")) == GV.Str(b.Restore.State["install"]) && GV.Int(mine.Get("xp", 0L)) == 3000,
                "restore: the new account saves its own copy over the one it took (no shared mark)");
            Done(b);
        }

        /// Two phones that report the same id (one image copied): the second phone's first install never becomes the
        /// first phone's account.
        [Test]
        public void TwoPhones()
        {
            Wipe();
            server.Rows.Clear();
            server.Sent.Clear();
            CloudPhone p1 = Phone(ID);
            Start(p1);
            game.Profile.Merge(new GDict { ["name"] = "FIRSTPHONE", ["xp"] = 9000L, ["wins"] = 40L, ["kills"] = 120L }, true);
            api.HelloOk = true;
            Lobby(p1);
            string firstId = p1.MyId;
            string firstPk = p1.PublicKeyPem();
            string firstKey = files.Text(CloudPhone.KEY_PATH);
            GDict copy = RowFields();
            string copyText = GodotJson.Stringify(copy);
            // [C#: and neither this phone's key text nor its public text (CloudPhone's key holds no "PRIVATE KEY")]
            Assert.That(RowPid() == firstId && !copy.IsEmpty() && !copyText.Contains("PRIVATE KEY") && !copyText.Contains(firstKey)
                && !copyText.Contains(firstPk), "restore: the first phone's copy holds no key");
            OtherPhone();                   // (the second phone: a fresh install, its own files)
            server.Sent.Clear();
            CloudPhone p2 = Phone(ID, STATE_B);
            Assert.That(Start(p2) && p2.Restore.Answer == "found" && p2.MyId != firstId && p2.PublicKeyPem() != firstPk,
                "restore: a second phone on the same id finds the copy but is never the first phone's account (its own key and player ID)");
            api.Cloud = p2;
            api.HelloOk = true;
            Lobby(p2);
            var signers = new List<string>();
            foreach (RestoreServer.Call s in server.Sent)
            {
                if (s.Id != "" && !signers.Contains(s.Id))
                    signers.Add(s.Id);
            }
            Assert.That(signers.Count == 1 && signers[0] == p2.MyId, "restore: everything it signs is its own account's (" + Text(signers) + ")");
            Assert.That(GV.Str(game.Profile["name"]) == "FIRSTPHONE" && GV.Int(game.Profile["xp"]) == 9000,
                "restore: (it takes the first phone's progress: a name, a look and counts, what the public card shows)");
            Done(p1);
            Done(p2);
        }

        /// Every failure gives a new key that goes online, with no error and no crash.
        [Test]
        public void Failures()
        {
            RestoreKeys keys = DeviceRestore.Derive(ID, 1000);
            string someone = RandId();
            string good = DeviceRestore.Seal(DeviceRestore.FieldsOf(GameState.DefaultProfile(), someone, "i0", clock.UnixMs), keys);
            byte[] raw = GStr.FromBase64(good);
            var flipped = (byte[])raw.Clone();
            flipped[60] = (byte)(flipped[60] ^ 0x80);
            var cases = new List<KeyValuePair<string, string[]>>
            {
                new KeyValuePair<string, string[]>("bad", new[]
                {
                    GStr.Base64(flipped), GStr.Base64(Slice(raw, 0, 81)), WithVersion(raw, 1, keys),
                    DeviceRestore.Seal(DeviceRestore.FieldsOf(GameState.DefaultProfile(), someone, "i0", clock.UnixMs), DeviceRestore.Derive(OTHER, 1000)),
                }),
                new KeyValuePair<string, string[]>("newer", new[] { WithVersion(raw, DeviceRestore.VERSION + 1, keys) }),
                new KeyValuePair<string, string[]>("old", new[]
                {
                    DeviceRestore.Seal(DeviceRestore.FieldsOf(GameState.DefaultProfile(), someone, "i0",
                        clock.UnixMs - DeviceRestore.MAX_AGE_MS - 60000), keys),
                }),
            };
            var odd = new List<string>();
            foreach (KeyValuePair<string, string[]> want in cases)
            {
                foreach (string blob in want.Value)
                {
                    Wipe();
                    server.Rows.Clear();
                    server.Rows[DEV_ID_1000] = new RestoreServer.Row { Pid = someone, Blob = blob };
                    CloudPhone c = Phone(ID);
                    bool ok = Start(c);
                    if (!ok || c.Restore.Answer != want.Key || c.Restore.Restored || !c.HasIdentity() || c.MyId == someone)
                        odd.Add("[" + want.Key + ", " + c.Restore.Answer + "]");
                    else if (want.Key != "newer")
                    {
                        api.HelloOk = true;
                        Lobby(c);
                        if (server.Rows[DEV_ID_1000].Pid != c.MyId)
                            odd.Add("[" + want.Key + ", not saved over]");
                    }
                    Done(c);
                }
            }
            Assert.That(odd.Count == 0,
                "restore: a copy cut short, changed, of version 1, made on another phone or too old: a new key, saved over it (" + Text(odd) + ")");
            // A newer game's copy: kept KEEP_NEWER_MS after it was first seen, then saved over.
            Wipe();
            server.Rows.Clear();
            server.Rows[DEV_ID_1000] = new RestoreServer.Row { Pid = someone, Blob = cases[1].Value[0] };
            CloudPhone n = Phone(ID);
            Start(n);
            api.HelloOk = true;
            server.Sent.Clear();
            Lobby(n, 3);
            Assert.That(server.Rows[DEV_ID_1000].Pid == someone && Paths(DeviceRestore.SAVE_PATH) == 0 && Paths(DeviceRestore.FIND_PATH) == 1,
                "restore: a newer game's copy is kept (one look a run)");
            n.Restore.Checked = false;      // (a later run, KEEP_NEWER_MS after it was first seen)
            n.Restore.Waits = false;
            n.Restore.State["keep_at"] = GV.Int(n.Restore.State["keep_at"]) - DeviceRestore.KEEP_NEWER_MS - 1000;
            Lobby(n);
            Assert.That(server.Rows[DEV_ID_1000].Pid == n.MyId, "restore: then this account is saved over it (never unsaved for good)");
            Done(n);
        }

        // ------------------------------------------------------------------ no answer at first: taken later

        /// A first look-up with no answer or an error, with the copy of this phone's account before the reinstall there:
        /// the key goes online at once; the look before its first save adds that progress and saves this account over it.
        [Test]
        public void Late()
        {
            GDict before = GameState.DefaultProfile();
            before.Merge(new GDict { ["name"] = "OLDWOLF", ["xp"] = 1000L, ["matches"] = 8L, ["wins"] = 2L, ["kills"] = 11L, ["banner"] = "gold_rush" }, true);
            GDict fresh = GameState.DefaultProfile();
            foreach (string how in new[] { "rate", "server", "net" })
            {
                Wipe();
                server.Rows.Clear();
                string oldId = RandId();
                FileCopy(oldId, before, "old-install");
                server.FindErr = how != "net" ? how : "";
                server.Down = how == "net";
                CloudPhone c = Phone(ID);
                Assert.That(Start(c) && c.Restore.Answer == (how == "net" ? "net" : "error") && c.HasIdentity() && c.MyId != oldId
                    && GV.Str(game.Profile["name"]) == GV.Str(fresh["name"]),
                    "restore: a first look-up answered \"" + how + "\": a new key, online at once, nothing taken yet");
                server.FindErr = "";
                server.Down = false;
                game.Profile.Merge(new GDict { ["name"] = "NEWWOLF", ["xp"] = 40L, ["guest_ok"] = true, ["name_set"] = true }, true);    // (the login, a match meanwhile)
                api.HelloOk = true;
                server.Sent.Clear();
                Lobby(c);
                GDict row = RowFields();
                Assert.That(c.Restore.Notice && c.Restore.Restored && GV.Int(game.Profile["xp"]) == 1040 && GV.Int(game.Profile["kills"]) == 11
                    && GV.Str(game.Profile["name"]) == GV.Str(before["name"]) && GV.Str(game.Profile["banner"]) == GV.Str(before["banner"]),
                    "restore: (" + how + ") the look before the first save adds the old copy's counts (and its name and look: it has played more)");
                Assert.That(server.Rows[DEV_ID_1000].Pid == c.MyId && GV.Str(row.Get("id", "")) == c.MyId && GV.Int(row.Get("xp", 0L)) == 1040
                    && GV.Str(row.Get("name", "")) == GV.Str(before["name"]),
                    "restore: (" + how + ") and saves this account over it: backed up, never kept unsaved for good");
                c.Restore.Checked = false;  // (its next run)
                c.Restore.State["at"] = GV.Int(c.Restore.State["at"]) - DeviceRestore.REFRESH_MS;
                game.Profile["xp"] = 1100L;
                int saves = Paths(DeviceRestore.SAVE_PATH);
                Lobby(c);
                Assert.That(!HasMark(c) && Paths(DeviceRestore.SAVE_PATH) == saves + 1 && GV.Int(game.Profile["xp"]) == 1100,
                    "restore: (" + how + ") its next run finds its own copy: saved again, nothing counted twice");
                Done(c);
            }
            // The first look-up saw no copy: one that turns up later is another phone's, never taken.
            Wipe();
            server.Rows.Clear();
            CloudPhone d = Phone(ID);
            Start(d);
            FileCopy(RandId(), before, "elsewhere");
            api.HelloOk = true;
            Lobby(d);
            Assert.That(!d.Restore.Restored && GV.Int(game.Profile["xp"]) == 0 && HasMark(d),
                "restore: a copy that turns up after a look-up that saw none is not taken (another phone: the shared mark)");
            Done(d);
        }

        // ------------------------------------------------------------------ DELETE MY DATA

        [Test]
        public void Forget()
        {
            Wipe();
            server.Rows.Clear();
            CloudPhone a = Phone(ID);
            Start(a);
            api.HelloOk = true;
            Lobby(a);
            string id = a.MyId;
            var told = new[] { false, false };
            Delete(a, told);
            Assert.That(told[0] && told[1] && server.Rows.Count == 0 && !files.Files.ContainsKey(OWED),
                "restore: DELETE MY DATA deletes the account's copy on the server");
            a.ForgetMe();
            Wipe();
            CloudPhone b = Phone(ID);
            Assert.That(Start(b) && b.MyId != id && b.Restore.Answer == "none" && !b.Restore.Restored, "restore: a deleted account's progress does not come back");
            Done(b);
            // No answer: the forget is kept, sent first by the next run (no look-up before it), never signed again.
            Wipe();
            server.Rows.Clear();
            CloudPhone c = Phone(ID);
            Start(c);
            api.HelloOk = true;
            Lobby(c);
            string cid = c.MyId;
            server.Down = true;
            told = new[] { false, true };
            Delete(c, told);
            GDict owed = ReadOwed();
            var copies = (List<object>)owed["copies"];
            Assert.That(told[0] && !told[1] && copies.Count == DeviceRestore.FORGET_COPIES && IdList(owed["gone"]) == "[" + cid + "]"
                && server.Rows.ContainsKey(DEV_ID_1000), "restore: with no answer the signed forgets are kept, with the deleted account's id");
            c.ForgetMe();
            Wipe(true);                     // (DELETE MY DATA's erase_files leaves them)
            server.Down = false;
            server.Sent.Clear();
            CloudPhone d = Phone(ID);
            Assert.That(Start(d) && d.MyId != cid && d.Restore.Answer == "owed" && !server.Rows.ContainsKey(DEV_ID_1000) && !files.Files.ContainsKey(OWED)
                && Paths(DeviceRestore.FIND_PATH) == 0 && server.Sent[0].Id == cid && server.Sent[0].Ts == TsOf(copies[0]),
                "restore: the next run sends the kept forget first, as it was signed, and looks for no copy");
            api.HelloOk = true;
            Lobby(d);
            Assert.That(RowPid() == d.MyId, "restore: the new account saves its own copy");
            Done(d);
            // An earlier build's kept forget (one signed request) is still sent, as that build wrote it.
            Wipe();
            string goneId = RandId();
            FileCopy(goneId, GameState.DefaultProfile(), "g");
            GameState.WriteJson(files, OWED, new GDict
            {
                ["path"] = DeviceRestore.FORGET_PATH,
                ["headers"] = new List<object> { "X-WA-Id: " + goneId, "X-WA-Ts: 5", "X-WA-Sig: x", "Content-Type: application/json" },
            });
            server.Sent.Clear();
            CloudPhone e = Phone(ID);
            Assert.That(Start(e) && e.Restore.Answer == "owed" && server.Sent[0].Id == goneId && server.Sent[0].Ts == 5
                && !server.Rows.ContainsKey(DEV_ID_1000) && !files.Files.ContainsKey(OWED), "restore: an earlier build's kept forget is sent as it was");
            Done(e);
            // A "closed" answer to the kept forget is the deleted account's, not this phone's.
            Wipe();
            GameState.WriteJson(files, OWED, new GDict
            {
                ["path"] = DeviceRestore.FORGET_PATH,
                ["copies"] = new List<object> { new List<object> { "X-WA-Id: " + RandId(), "X-WA-Ts: 1", "X-WA-Sig: x", "Content-Type: application/json" } },
                ["gone"] = new List<object>(),
            });
            server.ForgetAnswers.Add((403, "closed", false));
            CloudPhone f = Phone(ID);
            Start(f);
            server.ForgetAnswers.Clear();
            Assert.That(!api.Closed && f.HasIdentity() && !files.Files.ContainsKey(OWED),
                "restore: a \"closed\" answer to the kept forget does not close this phone's account");
            Done(f);
        }

        /// A server error or the server's rate limit is not "deleted": the notice says so, the forget is kept, and the
        /// same run's new guest (PLAY AS GUEST after DELETE MY DATA) gets nothing back. (The notice's text,
        /// SettingsAccount.done_text: the ui lane's.)
        [Test]
        public void ForgetErrors()
        {
            foreach ((int Code, string Err, bool Takes) how in new[] { (500, "server", false), (429, "slow", true), (503, "maintenance", false) })
            {
                Wipe();
                server.Rows.Clear();
                CloudPhone a = Phone(ID);
                Start(a);
                game.Profile.Merge(new GDict { ["name"] = "DELETEME", ["xp"] = 5000L }, true);
                api.HelloOk = true;
                Lobby(a);
                string id = a.MyId;
                server.ForgetAnswers.Add(how);
                var told = new[] { false, true };
                Delete(a, told);
                server.ForgetAnswers.Clear();
                // (Godot also reads SettingsAccount.done_text(true, told[1]) here: "did not confirm that it deleted": the ui lane's)
                Assert.That(told[0] && !told[1] && server.Rows.ContainsKey(DEV_ID_1000) && IdList(ReadOwed()["gone"]) == "[" + id + "]",
                    "restore: a forget answered " + Num(how.Code) + " \"" + how.Err + "\" is not counted as deleted (kept; the notice says so)");
                // The same run: the game goes back to the guest login, PLAY AS GUEST.
                a.ForgetMe();
                game.Profile = GameState.DefaultProfile();
                OtherPhone();
                int since = server.Sent.Count;
                Assert.That(Start(a) && a.MyId != id && a.Restore.Answer == "owed" && Paths(DeviceRestore.FIND_PATH, since) == 0
                    && !a.Restore.Restored && GV.Str(game.Profile["name"]) != "DELETEME" && GV.Int(game.Profile["xp"]) == 0,
                    "restore: (" + how.Err + ") the same run's new guest makes no look-up and gets nothing of the deleted account back");
                Assert.That(!server.Rows.ContainsKey(DEV_ID_1000) && !files.Files.ContainsKey(OWED) && server.Sent[since].Id == id
                    && (how.Err != "slow" || server.Sent[since].Ts > server.Sent[since - 1].Ts),
                    "restore: (" + how.Err + ") it sends the kept forget again first (the next copy after a rate limit): deleted");
                Done(a);
            }
        }

        /// No save of the account being deleted follows its forget.
        [Test]
        public void ForgetRace()
        {
            // A save waiting in the server's queue (behind a slow call) when DELETE MY DATA starts.
            Wipe();
            server.Rows.Clear();
            CloudPhone a = Phone(ID);
            Start(a);
            api.HelloOk = true;
            Lobby(a);
            server.Hold = true;
            api.Request("GET", "/v1/lobby", null);      // (a lobby poll still out)
            game.Profile["xp"] = 777L;
            a.Restore.State["at"] = GV.Int(a.Restore.State["at"]) - DeviceRestore.REFRESH_MS;
            Lobby(a);                                   // (a save comes due: it waits behind the poll)
            bool queued = api.QueuedPaths().Contains(DeviceRestore.SAVE_PATH);
            var told = new[] { false, false };
            Delete(a, told);
            int goneAt = server.Sent.Count;
            while (server.Held.Count > 0)
                server.Release();
            server.Hold = false;
            int forgetAt = -1;
            for (int i = goneAt - 1; i < server.Sent.Count; i++)
            {
                if (forgetAt < 0 && i >= 0 && server.Sent[i].Path == DeviceRestore.FORGET_PATH)
                    forgetAt = i;
            }
            Assert.That(queued && forgetAt >= 0 && Paths(DeviceRestore.SAVE_PATH, forgetAt) == 0 && !server.Rows.ContainsKey(DEV_ID_1000) && told[1],
                "restore: a save waiting in the queue when DELETE MY DATA starts is dropped, never sent after the forget");
            // The lobby keeps ticking during DELETE MY DATA's wait, with the key still there: nothing is saved.
            int since = server.Sent.Count;
            game.Profile["xp"] = 999L;
            a.Restore.State["at"] = 1L;
            Lobby(a, 4);
            Assert.That(Paths(DeviceRestore.SAVE_PATH, since) == 0 && Paths(DeviceRestore.FIND_PATH, since) == 0 && !server.Rows.ContainsKey(DEV_ID_1000),
                "restore: the lobby's ticks during DELETE MY DATA's wait send no save or look-up");
            Done(a);
            // A save of that account signed after the forget (the key is still there during the wait) that reaches the
            // server after it is refused: the forget's time is FORGET_AHEAD_MS ahead.
            Wipe();
            server.Rows.Clear();
            CloudPhone b = Phone(ID);
            Start(b);
            api.HelloOk = true;
            Lobby(b);
            long before = api.LastTs();
            told = new[] { false, false };
            Delete(b, told);
            long forgetTs = server.Sent[server.Sent.Count - 1].Ts;
            string lateBody = GodotJson.Stringify(new GDict { ["dev"] = DEV_ID_1000, ["blob"] = "AAAA" });
            string[] late = api.HeadersFor(b, "POST", DeviceRestore.SAVE_PATH, lateBody);
            int answer = 0;
            server.Serve(new RestoreServer.Call { Path = DeviceRestore.SAVE_PATH, Body = (GDict)GodotJson.ParseString(lateBody), Id = b.MyId, Ts = TsOf(late) },
                r => answer = r.Code);
            Assert.That(told[1] && forgetTs >= before + DeviceRestore.FORGET_AHEAD_MS && answer == 409 && !server.Rows.ContainsKey(DEV_ID_1000),
                "restore: the forget's time is FORGET_AHEAD_MS ahead: a save of that account signed after it that reaches the server after it is refused");
            Done(b);
        }

        /// The kept forgets: a time not newer takes the next copy at once; BLOCKED, or no copy left, stops asking; the
        /// deleted account's copy is never taken here, and the next account's save replaces it.
        [Test]
        public void ForgetCopies()
        {
            Wipe();
            server.Rows.Clear();
            CloudPhone a = Phone(ID);
            Start(a);
            api.HelloOk = true;
            Lobby(a);
            server.ForgetAnswers.Add((409, "ts", false));
            server.ForgetAnswers.Add((409, "ts", false));
            var told = new[] { false, false };
            server.Sent.Clear();
            Delete(a, told);
            server.ForgetAnswers.Clear();
            var ts = new List<long>();
            foreach (RestoreServer.Call s in server.Sent)
                ts.Add(s.Ts);
            Assert.That(told[1] && !server.Rows.ContainsKey(DEV_ID_1000) && ts.Count == 3 && ts[0] < ts[1] && ts[1] < ts[2] && !files.Files.ContainsKey(OWED),
                "restore: a forget whose time was not newer moves on to the next copy at once (" + Text(ts.ConvertAll(Num)) + ")");
            Done(a);
            var blocked = new List<(int Code, string Err, bool Takes)> { (403, "blocked", false) };
            var allTs = new List<(int Code, string Err, bool Takes)>();
            for (int i = 0; i < 6; i++)
                allTs.Add((409, "ts", false));
            foreach (List<(int Code, string Err, bool Takes)> how in new[] { blocked, allTs })
            {
                Wipe();
                server.Rows.Clear();
                CloudPhone b = Phone(ID);
                Start(b);
                game.Profile.Merge(new GDict { ["name"] = "BLOCKEDONE", ["xp"] = 3333L }, true);
                api.HelloOk = true;
                Lobby(b);
                string bid = b.MyId;
                string what = how.Count == 1 ? how[0].Err : "no copy left";
                server.ForgetAnswers.AddRange(how);
                told = new[] { false, true };
                Delete(b, told);
                server.ForgetAnswers.Clear();
                GDict owed = ReadOwed();
                Assert.That(!told[1] && ((List<object>)owed["copies"]).Count == 0 && IdList(owed["gone"]) == "[" + bid + "]" && server.Rows.ContainsKey(DEV_ID_1000),
                    "restore: (" + what + ") no more asking; the deleted account's id is kept");
                b.ForgetMe();
                Wipe(true);
                server.Sent.Clear();
                CloudPhone c = Phone(ID);
                Assert.That(Start(c) && c.Restore.Answer == "gone" && !c.Restore.Restored && GV.Int(game.Profile["xp"]) == 0 && Paths(DeviceRestore.FORGET_PATH) == 0,
                    "restore: (" + what + ") the next install finds that copy but never takes it");
                api.HelloOk = true;
                Lobby(c);
                Assert.That(server.Rows[DEV_ID_1000].Pid == c.MyId && !HasMark(c) && !files.Files.ContainsKey(OWED),
                    "restore: (" + what + ") its account saves over it, and the kept id goes");
                Done(c);
            }
        }

        // ------------------------------------------------------------------ one id, two phones

        [Test]
        public void Shared()
        {
            Wipe();
            server.Rows.Clear();
            CloudPhone p1 = Phone(ID);
            Start(p1);
            OtherPhone();
            CloudPhone p2 = Phone(ID, STATE_B);
            Start(p2);
            api.Cloud = p1;
            api.HelloOk = true;
            Lobby(p1);
            string firstId = p1.MyId;
            Assert.That(server.Rows[DEV_ID_1000].Pid == firstId, "restore: the first phone on the id saves");
            api.Cloud = p2;
            Lobby(p2);
            GDict row = RowOpened();
            Assert.That(HasMark(p2) && ((GDict)row["fields"]).Has("shared") && server.Rows[DEV_ID_1000].Pid == p2.MyId && !p2.Restore.Restored,
                "restore: a second phone that finds another account where it saw none files the shared mark instead of its copy");
            int saves = Paths(DeviceRestore.SAVE_PATH);
            int finds = Paths(DeviceRestore.FIND_PATH);
            game.Profile["xp"] = 777L;
            p2.Restore.State["at"] = 0L;
            Lobby(p2, 2);
            Assert.That(Paths(DeviceRestore.SAVE_PATH) == saves && Paths(DeviceRestore.FIND_PATH) == finds, "restore: and never saves there again");
            // The first phone looked in this run already: its next save replaces the mark. The second phone looks once
            // in each of its runs and files the mark again.
            api.Cloud = p1;
            game.Profile["xp"] = 888L;
            p1.Restore.State["at"] = GV.Int(p1.Restore.State["at"]) - DeviceRestore.SAVE_GAP_MS - 1000;
            Lobby(p1);
            Assert.That(server.Rows[DEV_ID_1000].Pid == firstId, "restore: (the first phone's next save in that run replaces the mark)");
            api.Cloud = p2;
            p2.Restore.Checked = false;     // (its next run)
            Lobby(p2, 3);
            row = RowOpened();
            Assert.That(((GDict)row["fields"]).Has("shared") && server.Rows[DEV_ID_1000].Pid == p2.MyId && Paths(DeviceRestore.FIND_PATH) == finds + 1,
                "restore: the phone with the mark files it again in its next run (one look a run)");
            Lobby(p2, 2);
            p2.Restore.Checked = false;     // (a run after that: the mark is there)
            saves = Paths(DeviceRestore.SAVE_PATH);
            Lobby(p2, 2);
            Assert.That(Paths(DeviceRestore.FIND_PATH) == finds + 2 && Paths(DeviceRestore.SAVE_PATH) == saves, "restore: a run that finds the mark there leaves it");
            api.Cloud = p1;
            p1.Restore.Checked = false;     // (its next run)
            game.Profile["xp"] = 999L;
            p1.Restore.State["at"] = GV.Int(p1.Restore.State["at"]) - DeviceRestore.REFRESH_MS;
            Lobby(p1);
            Assert.That(HasMark(p1) && Paths(DeviceRestore.SAVE_PATH) == saves, "restore: the first phone reads the mark and stops saving too");
            Done(p1);
            Done(p2);
            Wipe();
            CloudPhone p3 = Phone(ID);
            Assert.That(Start(p3) && p3.Restore.Answer == "shared" && p3.MyId != firstId && !p3.Restore.Restored, "restore: a later install on that id restores nothing");
            Done(p3);
            // The copy a phone took, saved again by the install that made it: that install is alive (another phone on
            // the id): the mark.
            Wipe();
            server.Rows.Clear();
            CloudPhone a = Phone(ID);
            Start(a);
            api.HelloOk = true;
            Lobby(a);
            GDict aState = a.Restore.State.Duplicate();
            OtherPhone();
            CloudPhone b = Phone(ID, STATE_B);
            Start(b);                       // (b took a's progress: the risk the mark limits)
            api.Cloud = a;
            api.HelloOk = true;
            a.Restore.State = aState;
            game.Profile["xp"] = 4444L;
            a.Restore.State["at"] = GV.Int(aState["at"]) - DeviceRestore.REFRESH_MS;
            Lobby(a);                       // (a saves again in its run)
            api.Cloud = b;
            api.HelloOk = true;
            Lobby(b);
            Assert.That(b.Restore.Restored && b.MyId != a.MyId && HasMark(b),
                "restore: the copy a phone took, saved again since by the install that made it: the shared mark");
            Done(a);
            Done(b);
        }

        // ------------------------------------------------------------------ nothing secret printed, the texts

        /// The lines of the restore's own C# files (DeviceRestore*.cs: device_restore.gd's port) that log or print, as
        /// _quiet reads the script's prints: each one's code, trimmed, the files in ordinal order (comments left out).
        static List<string> LogCalls()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Golden.Root()), "Assets", "WolfArena", "Scripts", "Server");
            var sources = new List<string>();
            foreach (string f in Directory.GetFiles(dir, "DeviceRestore*.cs"))
            {
                if (f.EndsWith(".cs", StringComparison.Ordinal))
                    sources.Add(f);
            }
            sources.Sort(StringComparer.Ordinal);
            var logs = new Regex(@"\blog\??\.(Print|Warn|Error)\(|Console\.|Trace\.|Debug\.", RegexOptions.CultureInvariant);
            var calls = new List<string>();
            foreach (string file in sources)
            {
                foreach (string line in File.ReadAllLines(file, new UTF8Encoding(false)))
                {
                    string code = line.Trim();
                    if (!code.StartsWith("//", StringComparison.Ordinal) && logs.IsMatch(code))
                        calls.Add(code);
                }
            }
            return calls;
        }

        /// Nothing secret is printed: the restore's only log lines are fixed markers (Godot's four prints; here also the
        /// line of the live-writes gate, PLAN 2.6, how long the first look-up took and how it ended (LookupLine: seconds and
        /// the answer's word), and the worker's failure, which names the exception's type only). The
        /// texts: FIELDS and the copy's age. (The Privacy Notice, the Terms of Use and DELETE MY DATA's texts _quiet also
        /// reads are Login's and SettingsAccount's: the ui lane's.)
        [Test, Category("NotOnThePhone")]   // (it reads the game's own scripts)
        public void Quiet()
        {
            List<string> printed = LogCalls();
            var want = new List<string>
            {
                "log?.Print(\"[LoneWolf] restore \" + (Device != \"\" ? \"on\" : \"off\"));",
                "log?.Print(LiveOffLine);",
                "log?.Print(LookupLine(answer, lookupKeysMs - lookupMs, Ticks() - lookupKeysMs));",
                "log?.Print(\"[LoneWolf] restore found\");",
                "log?.Print(\"[LoneWolf] restore found\");",
                "log?.Print(\"[LoneWolf] restore shared\");",
                "log.Error(\"DeviceRestore: the restore keys could not be made: \" + (e.InnerException ?? e).GetType().Name);",
            };
            Assert.That(Text(printed) == Text(want),
                "restore: nothing it prints or logs carries the id, a key, the look-up id or a copy (" + Text(printed) + ")");
            // [C#: and what a run logs (a reinstall that finds its copy, its save, DELETE MY DATA with no answer, the next
            // run's kept forget): no line holds the phone's id, the look-up id, a key or a copy.]
            RestoreKeys keys = DeviceRestore.Derive(ID, 1000);
            FileCopy(RandId(), Profile(new GDict { ["name"] = "OLDWOLF", ["xp"] = 1000L, ["wins"] = 2L, ["banner"] = "hive" }), "old");
            CloudPhone c = Phone(ID);
            bool found = Start(c) && c.Restore.Answer == "found";
            api.HelloOk = true;
            Lobby(c, 2);
            int saves = Paths(DeviceRestore.SAVE_PATH);
            server.Down = true;
            var told = new[] { false, true };
            Delete(c, told);
            c.ForgetMe();
            Wipe(true);
            server.Down = false;
            CloudPhone d = Phone(ID);
            bool owed = Start(d) && d.Restore.Answer == "owed";
            Done(d);
            Assert.That(found && saves > 0 && told[0] && !told[1] && owed && !server.Rows.ContainsKey(DEV_ID_1000)
                && log.Lines.Contains("[LoneWolf] restore found"), "restore: (the run found the copy, saved, and its kept forget went)");
            var secrets = new List<string>
            {
                ID, DEV_ID_1000, GStr.HexEncode(keys.Enc), GStr.HexEncode(keys.Mac), GStr.Base64(keys.Enc), GStr.Base64(keys.Mac),
            };
            foreach (RestoreServer.Call s in server.Sent)
            {
                if (s.Body.Get("blob") is string blob && blob != "")
                    secrets.Add(blob);
            }
            var leaked = new List<string>();
            foreach (string line in log.Lines)
            {
                foreach (string secret in secrets)
                {
                    if (line.Contains(secret) && !leaked.Contains(line))
                        leaked.Add(line);
                }
            }
            Assert.That(leaked, Is.Empty, "restore: no line a run logs holds the id, the look-up id, a key or a copy");
            Assert.That(Text(DeviceRestore.FIELDS) == "[id, name, outfit, avatar, banner, xp, matches, wins, kills, at, install]",
                "restore: the Privacy Notice lists what a copy holds, and that a reinstall gives a new player ID (a new field needs the notice changed)");
            long days = DeviceRestore.MAX_AGE_MS / (24 * 3600 * 1000);
            Assert.That(days * 24 * 3600 * 1000 == DeviceRestore.MAX_AGE_MS && DeviceRestore.REFRESH_MS < DeviceRestore.MAX_AGE_MS,
                "restore: the Privacy Notice gives the age after which a copy is not used (" + Num(days) + " days)");
        }
    }
}
