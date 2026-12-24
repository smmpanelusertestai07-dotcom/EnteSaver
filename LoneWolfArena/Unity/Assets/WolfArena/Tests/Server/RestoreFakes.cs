using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// What tests/restore_unit.gd fakes for DeviceRestore: the game's server answering the three restore calls
    /// (RestoreServer), a phone's OS (TestPlatform), a phone's Cloud as the restore sees it (TestPhone: its key's id, its
    /// first run, the lobby's ticks: STEP 3b's RestoreRunTests) and restore_unit.gd's own phones (CloudPhone: a Cloud
    /// with a DeviceRestore and a key file, as cloud.gd's identity drives the restore: STEP 3c's port of its functions).
    /// </summary>
    public sealed class TestPlatform : IPlatform
    {
        public string OsName { get; set; } = "Android";
        public string UniqueId { get; set; } = "";
        public string Model { get; set; } = "SM-A155F";
        public string ArchitectureName { get; set; } = "arm64";
        public bool PerApp = true;
        public bool PerAppIds() => PerApp;
        public bool HasFeature(string tag) => false;
        public void Vibrate(int ms) { }
        public int VirtualKeyboardHeight => 0;
        public string ClipboardGet() => "";
        public void ClipboardSet(string text) { }
        public void OpenUrl(string url) { }
        public float ScreenRefreshRate => 60f;
        public float[] SafeAreaInsets => new float[4];
        public bool MicGranted => false;
        public void RequestMic(Action<bool> done) => done?.Invoke(false);
        public string SigningCheck(IList<byte[]> acceptedCertSha256) => "ok";
    }

    /// <summary>
    /// A phone's Cloud as DeviceRestore sees it (ICloudLink): the id of its key ("" until the first run settled it),
    /// whether a match runs (SessionMulti), how often progress came back. Signatures are not checked by RestoreServer
    /// (as restore_unit.gd's fake server): SignText gives a text of its own.
    /// </summary>
    public sealed class TestPhone : ICloudLink
    {
        public string MyId { get; set; } = "";
        public bool Multi;
        public int ProgressBacks;
        public bool HasIdentity() => MyId != "";
        public bool InMatchNow() => Multi;
        public void ProgressBack() => ProgressBacks++;
        public string PublicKeyPem() => "";
        public string SignText(string text) => MyId != "" ? "test-sig-" + GStr.Left(GStr.Sha256Text(MyId + text), 16) : "";
        public string RoomTid => "";
        public string JoinState => "";
        public string JoiningCode() => "";
        public string RoomStartedCode() => "";
        public bool InSession() => false;
        public bool SessionMulti => Multi;
        public GDict Group => null;

        /// A new key's id (Cloud's: 32 lowercase hex digits).
        public static string RandId() => GStr.HexEncode(GCrypto.GenerateRandomBytes(16));

        /// <summary>
        /// restore_unit.gd _start: the phone's first run until its key is settled, as cloud.gd's _begin_identity,
        /// _tick_identity and _settle_identity (Net.Protocol's Cloud.Identity) drive the restore: the look-up while the
        /// key is made, then the key's id, a copy's progress into the profile (the look too while the login has not
        /// made it: guest_ok), the profile saved, settled. Whether the key settled (the look-up ended in time).
        /// </summary>
        public bool Start(DeviceRestore restore, GameState game)
        {
            MyId = "";
            restore.BeginLookup(this);
            var waited = Stopwatch.StartNew();
            while (restore.Busy() && waited.ElapsedMilliseconds < 30000)
            {
                Thread.Sleep(2);
                restore.Tick(0.01, this);
            }
            if (restore.Busy())
                return false;
            MyId = RandId();
            GDict back = restore.TakeCopy();
            if (back.Count > 0)
            {
                restore.Apply(back, game.Profile, !GV.Truthy(game.Profile.Get("guest_ok", false)) || GameState.PlayedMore(back, game.Profile));
                game.SaveProfile();
            }
            restore.Settled(MyId, back);
            if (back.Count > 0)
                ProgressBack();
            return true;
        }

        /// restore_unit.gd _lobby: n of DeviceRestore's slow ticks (saves, looks, owed forgets), the key derivation's
        /// thread waited for.
        public void Lobby(DeviceRestore restore, int n = 1)
        {
            for (int i = 0; i < n; i++)
            {
                restore.Tick(DeviceRestore.TICK_S + 0.01, this);
                var waited = Stopwatch.StartNew();
                while (restore.Deriving && waited.ElapsedMilliseconds < 10000)
                {
                    Thread.Sleep(2);
                    restore.Tick(0.0, this);
                }
            }
        }
    }

    /// <summary>
    /// restore_unit.gd's phone, "a Cloud with a DeviceRestore on a given id": cloud.gd's identity as the relay lane's
    /// Cloud.Identity ports it (prepare_identity, _begin_identity, _tick_identity, _settle_identity) and forget_me's part
    /// of it, driving the restore exactly as Cloud does, on a key file in the phone's user:// folder (KEY_PATH:
    /// Cloud._key_path() with restore_unit.gd's LW_NET_ROLE). Its key stands in for Cloud's RSA key (the restore never
    /// sees a key: only the id and signatures): a text of its own kept in the key file (as CryptoKey.save writes the
    /// private key), the public text made from it and the id from that, as _use_key takes them (sha256_text().left(32)).
    /// RestoreServer checks no signature, as restore_unit.gd's fake server. Each frame moves the test's clock by its
    /// delta (Time and Cloud.unix_ms() of a phone that plays): saves a test makes apart are apart in time, as the real
    /// clock makes them in Godot's run.
    /// </summary>
    public sealed class CloudPhone : ICloudLink
    {
        /// Cloud._key_path() with LW_NET_ROLE "restore_unit" (restore_unit.gd ROLE: this test's own key file).
        public const string KEY_PATH = "user://net_identity_restore_unit.key";

        /// (restore) This phone's DeviceRestore.
        public readonly DeviceRestore Restore;
        readonly MemoryFiles files;
        readonly TestClock clock;
        readonly GameState game;
        string key = "";                // (_key) the private key's text ("" none)
        string made = "";               // (_made) a first run's new key, used once the restore look-up is over
        string pkPem = "";              // (_pk_pem)

        public CloudPhone(DeviceRestore restore, MemoryFiles files, TestClock clock, GameState game)
        {
            Restore = restore;
            this.files = files;
            this.clock = clock;
            this.game = game;
        }

        public string MyId { get; private set; } = "";
        /// (session_multi) An all-human match starting or on (in_match_now).
        public bool Multi;
        /// How often progress came back (progress_back).
        public int ProgressBacks;

        public bool HasIdentity() => key != "" && MyId != "";
        public bool InMatchNow() => Multi;
        public void ProgressBack() => ProgressBacks++;
        public string PublicKeyPem() => pkPem;
        public string SignText(string text) => key != "" ? "test-sig-" + GStr.Left(GStr.Sha256Text(key + text), 16) : "";
        public string RoomTid => "";
        public string JoinState => "";
        public string JoiningCode() => "";
        public string RoomStartedCode() => "";
        public bool InSession() => false;
        public bool SessionMulti => Multi;
        public GDict Group => null;

        /// (prepare_identity) Loads this phone's key, or starts making it (a first run: the restore's look-up meanwhile).
        public void PrepareIdentity()
        {
            if (key == "")
                BeginIdentity();
        }

        /// (_begin_identity) This phone's key from its file (true: it is there now), or a new one, used once the restore's
        /// look-up for this phone's copy is over (Cloud makes it on a worker thread meanwhile; here it is made at once).
        bool BeginIdentity()
        {
            if (key != "")
                return true;
            if (made != "" || Restore.Busy())
                return false;
            string saved = files.Text(KEY_PATH);
            if (saved != null)
            {
                UseKey(saved);
                return true;
            }
            made = NewKey();
            Restore.BeginLookup(this);
            return false;
        }

        /// (_settle_identity) The new key saved and used; a copy the look-up opened gives the profile its progress (the
        /// name and the look too while the login has not made it: guest_ok), saved; the restore told (settled).
        void SettleIdentity()
        {
            GDict back = Restore.TakeCopy();
            UseKey(made);
            made = "";
            files.Put(KEY_PATH, key);
            if (back.Count > 0)
            {
                Restore.Apply(back, game.Profile, !GV.Truthy(game.Profile.Get("guest_ok", false)) || GameState.PlayedMore(back, game.Profile));
                game.SaveProfile();
            }
            Restore.Settled(MyId, back);
            if (back.Count > 0)
                ProgressBack();
        }

        /// (_tick_identity) A frame of `delta` seconds: the clock moves by it, the restore ticks (its look-up, saves and
        /// owed forgets), and the first run's key is settled once the look-up is over.
        public void TickIdentity(double delta)
        {
            long ms = (long)Math.Round(delta * 1000.0);
            clock.TicksMs += ms;
            clock.UnixMs += ms;
            Restore.Tick(delta, this);
            if (key == "" && made != "" && !Restore.Busy())
                SettleIdentity();
        }

        /// (forget_me) DELETE MY DATA's part here: a key still being made is never saved, the restore forgets this run
        /// (reset), and the key and the id go (the caller deletes the key file with the other saves).
        public void ForgetMe()
        {
            made = "";
            Restore.Reset();
            key = "";
            pkPem = "";
            MyId = "";
        }

        /// (_use_key)
        void UseKey(string k)
        {
            key = k;
            pkPem = PublicOf(k);
            MyId = GStr.Left(GStr.Sha256Text(pkPem), 32);
        }

        /// A new key's text (Cloud's: an RSA-2048 key's PEM, as CryptoKey.save writes it): a test's mark and 32 random
        /// bytes in hex.
        static string NewKey() => "TEST PHONE KEY " + GStr.HexEncode(GCrypto.GenerateRandomBytes(32));

        /// The public text of a key file's key (CryptoKey.load, then save_to_string(true)).
        public static string PublicOf(string privateText) => "TEST PHONE PUBLIC KEY " + GStr.Sha256Text("public|" + (privateText ?? ""));
    }

    /// <summary>
    /// restore_unit.gd's fake server (_transport, _release, _serve) as the game's IHttp: it answers the three restore
    /// calls as server/src/restore.js does (one row per look-up id and per account; find unsigned, save and forget
    /// signed, and, as server/src/auth.js, a signed call taken only when its time is newer than the last one the
    /// account's calls had: 409 "ts" else), and keeps what was sent. It can hold the calls (answered later, one by
    /// one: Release), give the next forgets the answers a test lists, give every find an error, or not answer at all.
    /// </summary>
    public sealed class RestoreServer : IHttp
    {
        /// What reached the server: the path (from /v1 on), the body, the signer (X-WA-Id; "" unsigned) and X-WA-Ts.
        public sealed class Call
        {
            public string Path = "";
            public GDict Body = new GDict();
            public string Id = "";
            public long Ts;
        }

        public sealed class Row
        {
            public string Pid = "";
            public string Blob = "";
        }

        public readonly Dictionary<string, Row> Rows = new Dictionary<string, Row>(StringComparer.Ordinal);    // dev -> its row
        public readonly Dictionary<string, long> Last = new Dictionary<string, long>(StringComparer.Ordinal);  // pid -> newest X-WA-Ts taken
        public readonly List<Call> Sent = new List<Call>();
        public bool Down;                                    // no answer at all (no internet)
        public bool Hold;                                    // calls wait in Held until Release
        public readonly List<KeyValuePair<Call, Action<HttpResp>>> Held = new List<KeyValuePair<Call, Action<HttpResp>>>();
        public string FindErr = "";                          // an error every find gets: "rate" (429) or "server" (500)
        /// The server's own clock (unix ms): it says it in every answer ("now") and takes no signed call for a time more than
        /// 12 hours past the later of it and the account's last one (src/auth.js checkAhead: 409 "clock", nothing taken).
        /// 0: a server that looks at no clock and says none.
        public long Now;
        /// The next forgets' answers, in turn: the code, the error and whether the server takes its time.
        public readonly List<(int Code, string Err, bool Takes)> ForgetAnswers = new List<(int, string, bool)>();

        public void Send(HttpReq req, Action<HttpResp> done)
        {
            var h = FakeHttp.Headers(req);
            var r = new Call
            {
                Path = FakeHttp.PathOf(req),
                Body = req.Body != "" && GodotJson.TryParse(req.Body, out object parsed, out _, out _) && parsed is GDict d ? d : new GDict(),
                Id = h.TryGetValue("X-WA-Id", out string id) ? id : "",
                Ts = FakeHttp.LongHeader(req, "X-WA-Ts"),
            };
            Sent.Add(r);
            if (Down)
                done(new HttpResp { Result = 2, Code = 0 });
            else if (Hold)
                Held.Add(new KeyValuePair<Call, Action<HttpResp>>(r, done));
            else
                Serve(r, done);
        }

        /// The held call `i` answered now (they wait in the order they were sent).
        public void Release(int i = 0)
        {
            KeyValuePair<Call, Action<HttpResp>> item = Held[i];
            Held.RemoveAt(i);
            Serve(item.Key, item.Value);
        }

        /// How many calls on `path` reached the server (from the `since`-th on).
        public int Paths(string path, int since = 0)
        {
            int n = 0;
            for (int i = since; i < Sent.Count; i++)
            {
                if (Sent[i].Path == path)
                    n++;
            }
            return n;
        }

        /// (_serve) The server's answer to `r` (restore_unit.gd's _forget_race hands it a call made by hand).
        public void Serve(Call r, Action<HttpResp> done)
        {
            string pid = r.Id;
            string dev = GV.Str(r.Body.Get("dev", ""));
            if (pid != "")
            {
                long top = Last.TryGetValue(pid, out long l) ? l : 0;
                if (r.Ts <= top)
                {
                    done(Reply(409, new GDict { ["ok"] = false, ["err"] = "ts", ["last"] = top }));
                    return;
                }
                if (Now > 0 && r.Ts > Math.Max(Now, top) + 12L * 3600 * 1000)
                {
                    done(Reply(409, new GDict { ["ok"] = false, ["err"] = "clock" }));
                    return;
                }
                if (r.Path == DeviceRestore.FORGET_PATH && ForgetAnswers.Count > 0)
                {
                    (int code, string err, bool takes) = ForgetAnswers[0];
                    ForgetAnswers.RemoveAt(0);
                    if (takes)
                        Last[pid] = r.Ts;
                    done(Reply(code, new GDict { ["ok"] = false, ["err"] = err }));
                    return;
                }
                Last[pid] = r.Ts;
            }
            switch (r.Path)
            {
                case DeviceRestore.FIND_PATH:
                    if (FindErr != "")
                        done(Reply(FindErr == "rate" ? 429 : 500, new GDict { ["ok"] = false, ["err"] = FindErr }));
                    else if (Rows.TryGetValue(dev, out Row row))
                        done(Reply(200, new GDict { ["ok"] = true, ["blob"] = row.Blob }));
                    else
                        done(Reply(404, new GDict { ["ok"] = false, ["err"] = "none" }));
                    break;
                case DeviceRestore.SAVE_PATH:
                    foreach (string other in new List<string>(Rows.Keys))
                    {
                        if (Rows[other].Pid == pid && other != dev)
                            Rows.Remove(other);
                    }
                    Rows[dev] = new Row { Pid = pid, Blob = GV.Str(r.Body.Get("blob", "")) };
                    done(Reply(200, new GDict { ["ok"] = true }));
                    break;
                case DeviceRestore.FORGET_PATH:
                    foreach (string other in new List<string>(Rows.Keys))
                    {
                        if (Rows[other].Pid == pid)
                            Rows.Remove(other);
                    }
                    done(Reply(200, new GDict { ["ok"] = true }));
                    break;
                default:
                    done(Reply(404, new GDict { ["ok"] = false, ["err"] = "route" }));
                    break;
            }
        }

        HttpResp Reply(int code, GDict body)
        {
            if (Now > 0)
                body["now"] = Now;
            return new HttpResp { Result = 0, Code = code, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(body)) };
        }
    }
}
