using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// The phone's identity as the server tests see it (ICloudLink), made as cloud.gd makes its own: the goldens' TEST
    /// key (Goldens/Server/test_key.txt: an RSA-2048 key Godot made for the goldens only) loaded by the relay lane's
    /// Core.Crypto (CryptoKey.load_from_string), its public key text and id as _use_key takes them (save_to_string(true);
    /// the text's sha256_text().left(32)), and sign_text's signatures (_sign: base64 of Crypto.sign(HASH_SHA256,
    /// text.sha256_buffer(), key)). RSA PKCS#1 v1.5 is deterministic, so a text Godot signed with this key
    /// (signing.json "signed") gets the very signature Godot made. The game's ICloudLink is the relay lane's Cloud
    /// (Net.Protocol), which needs the relay, the clock and the files: the server's tests sign through this one.
    /// </summary>
    public sealed class GoldenCloud : ICloudLink
    {
        /// The first line of test_key.txt (make_server.gd KEY_MARK).
        public const string KEY_MARK = "TEST KEY FOR GOLDENS ONLY";

        static CryptoKey testKey;
        readonly CryptoKey key;
        readonly string pem;

        public GoldenCloud()
        {
            key = TestKey();
            pem = key.SaveToString(true);
            MyId = GStr.Left(GStr.Sha256Text(pem), 32);
        }

        /// The goldens' TEST key, read once a run: test_key.txt is KEY_MARK, a LF, then the private key's text as
        /// CryptoKey.save_to_string gives it (make_server.gd _key).
        public static CryptoKey TestKey()
        {
            if (testKey != null)
                return testKey;
            string text = Golden.Text(Golden.Str(Golden.Obj(Golden.Load("signing.json")["key"])["file"]));
            Assert.That(text.StartsWith(KEY_MARK + "\n", StringComparison.Ordinal), Is.True, "test_key.txt starts with " + KEY_MARK);
            string privatePem = text.Substring(KEY_MARK.Length + 1);
            var loaded = new CryptoKey();
            Assert.That(loaded.LoadFromString(privatePem, false), Is.EqualTo(CryptoKey.OK), "the goldens' TEST key loads");
            Assert.That(loaded.IsPublicOnly(), Is.False, "a private key");
            Assert.That(loaded.SaveToString(false), Is.EqualTo(privatePem), "and its text is written again as Godot wrote it");
            testKey = loaded;
            return testKey;
        }

        /// The texts signed so far, in order.
        public readonly List<string> Signed = new List<string>();

        public string MyId { get; }
        public bool HasIdentity() => true;
        public bool InMatchNow() => false;
        public void ProgressBack() { }
        public string PublicKeyPem() => pem;

        public string SignText(string text)
        {
            Signed.Add(text);
            return GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(text), key));
        }

        /// cloud.gd verify_signed(pk, text, sig) for this key's public text: at most 700 characters, the public key
        /// loaded, 256 bytes of base64, Crypto.verify over text.sha256_buffer(). (Its key_text_ok, the relay lane's
        /// Cloud.KeyTextOk, holds for this text: Godot wrote it.)
        public bool Verify(string text, string sig)
        {
            if (sig == null || sig.Length > 700)
                return false;
            var pub = new CryptoKey();
            if (pub.LoadFromString(pem, true) != CryptoKey.OK)
                return false;
            byte[] raw = GStr.FromBase64(sig);
            return raw != null && raw.Length == 256 && GCrypto.Verify(HashType.Sha256, GStr.Sha256Buffer(text), raw, pub);
        }

        public string RoomTid => "";
        public string JoinState => "";
        public string JoiningCode() => "";
        public string RoomStartedCode() => "";
        public bool InSession() => false;
        public bool SessionMulti => false;
        public GDict Group => null;
    }

    /// <summary>
    /// This phone's identity in the request machine's tests (tests/server_unit.gd's `cloud`, and `Cloud.new()` without
    /// a key: HasKey false): GoldenCloud's key, id and signatures, and Verify as Cloud.verify_signed checks a signature
    /// in Godot's tests (it covers exactly that text: another text does not verify).
    /// </summary>
    public sealed class TestCloud : ICloudLink
    {
        readonly GoldenCloud golden = new GoldenCloud();

        /// False: a Cloud with no key yet (Cloud.new()): no id, nothing signed.
        public bool HasKey = true;

        public string MyId => HasKey ? golden.MyId : "";
        public bool HasIdentity() => HasKey;
        public bool InMatchNow() => false;
        public void ProgressBack() { }
        public string PublicKeyPem() => HasKey ? golden.PublicKeyPem() : "";

        /// cloud.gd sign_text: "" while there is no key.
        public string SignText(string text) => HasKey ? golden.SignText(text) : "";

        /// Whether `sig` is this key's signature of exactly `text` (Cloud.verify_signed(public_key_pem(), text, sig)).
        public bool Verify(string text, string sig) => HasKey && golden.Verify(text, sig);

        /// The room this phone is in as cloud.gd keeps it (server_unit.gd sets its fields: room_tid, join_state,
        /// group, in_session, session_multi; _join and _left_room as what joining_code() and room_started_code()
        /// give): none by default.
        public string RoomTid { get; set; } = "";
        public string JoinState { get; set; } = "";
        /// joining_code(): the code of the join in progress (cloud.gd _join.code).
        public string JoinCode = "";
        /// room_started_code(): the room whose START reached this phone as a player ("" none).
        public string StartedCode = "";
        public bool Session;
        public string JoiningCode() => JoinCode;
        public string RoomStartedCode() => StartedCode;
        public bool InSession() => Session;
        public bool SessionMulti { get; set; }
        public GDict Group { get; set; }
    }

    /// <summary>
    /// The server's HTTP in the tests (IHttp), as tests/server_unit.gd's fake transport: every request is kept
    /// (Sent) and answered at once from Answers, in order (none left: no answer); with Hold the requests wait (a
    /// slow network) until Release answers them, in order, from Answers.
    /// </summary>
    public sealed class FakeHttp : IHttp
    {
        public readonly List<HttpReq> Sent = new List<HttpReq>();
        /// The next answers: the HTTP code and the body (a GDict or a list: its JSON text, as Godot's fake
        /// transport sends JSON.stringify of it; a string: that text as it is).
        public readonly List<KeyValuePair<int, object>> Answers = new List<KeyValuePair<int, object>>();
        public bool Hold;
        public readonly List<Action<HttpResp>> Held = new List<Action<HttpResp>>();
        /// What no answer is, as Godot's HTTPRequest.Result (2 CANT_CONNECT: no network; 13 TIMEOUT ...).
        public int NoAnswerResult = 2;

        public void Answer(int code, object body) => Answers.Add(new KeyValuePair<int, object>(code, body));

        public void Send(HttpReq req, Action<HttpResp> done)
        {
            Sent.Add(req);
            if (Hold)
            {
                Held.Add(done);
                return;
            }
            done(Next());
        }

        /// The requests held answered now, in order (server_unit.gd _release).
        public void Release()
        {
            Hold = false;
            var list = new List<Action<HttpResp>>(Held);
            Held.Clear();
            foreach (Action<HttpResp> done in list)
                done(Next());
        }

        public void Clear()
        {
            Sent.Clear();
            Answers.Clear();
            Hold = false;
            Held.Clear();
        }

        HttpResp Next()
        {
            if (Answers.Count == 0)
                return new HttpResp { Result = NoAnswerResult, Code = 0 };
            KeyValuePair<int, object> a = Answers[0];
            Answers.RemoveAt(0);
            string text = a.Value is string s ? s : GodotJson.Stringify(a.Value);
            return new HttpResp { Result = 0, Code = a.Key, Body = new UTF8Encoding(false).GetBytes(text) };
        }

        /// A request's path from /v1 on, with its query (its URL without ServerApi.BaseUrl()).
        public static string PathOf(HttpReq r)
        {
            string url = r.Url ?? "";
            string baseUrl = ServerApi.BaseUrl();
            return url.StartsWith(baseUrl, StringComparison.Ordinal) ? url.Substring(baseUrl.Length) : url;
        }

        /// A request's headers by name (server_unit.gd _headers).
        public static Dictionary<string, string> Headers(HttpReq r)
        {
            var h = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in r.Headers ?? new string[0])
            {
                int at = line.IndexOf(": ", StringComparison.Ordinal);
                if (at >= 0)
                    h[line.Substring(0, at)] = line.Substring(at + 2);
                else
                    h[line] = "";
            }
            return h;
        }

        /// A header's value as a whole number (0 when it is not there).
        public static long LongHeader(HttpReq r, string name)
        {
            return Headers(r).TryGetValue(name, out string v) && long.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : 0;
        }
    }

    /// <summary>The log lines a test's ServerApi wrote (print / push_warning / push_error).</summary>
    public sealed class TestLog : ILog
    {
        public readonly List<string> Lines = new List<string>();
        public void Print(string line) => Lines.Add(line);
        public void Warn(string line) => Lines.Add("WARNING: " + line);
        public void Error(string line) => Lines.Add("ERROR: " + line);
    }

    /// <summary>
    /// The phone's user:// folder in the tests (IFileStore), in memory: what each file holds, byte for byte. Read as
    /// the game's file store reads (Godot's FileAccess.get_file_as_string: UTF-8, a byte order mark skipped), written
    /// as UTF-8 with no byte order mark (FileAccess.store_string); a rename replaces its target. FailWrite and
    /// FailRename make those calls fail for a path (a full phone), GarbleWrite makes a write to a path keep all but
    /// its last byte and say it went well (a store that loses the end of a write), ThrowExists makes Exists throw (a
    /// store that lets an error through); Ops lists the writes, renames and removes in order.
    /// </summary>
    public sealed class MemoryFiles : IFileStore
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        /// settings_account.gd (pin 19eeff1) SAVE_EXTENSIONS: what erase_files deletes at the top of user://.
        static readonly string[] SaveExtensions = { "json", "key", "bak", "tmp", "bin" };

        public readonly SortedDictionary<string, byte[]> Files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        public readonly HashSet<string> FailWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> FailRename = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> GarbleWrite = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<string> Ops = new List<string>();
        public bool ThrowExists;

        public string Root => "memory";
        public string Abs(string userPath) => Root + "/" + Name(userPath);

        public bool Exists(string userPath)
        {
            if (ThrowExists)
                throw new System.IO.IOException("the store let an error through (a test's)");
            return Files.ContainsKey(userPath);
        }

        public string ReadText(string userPath)
        {
            if (!Files.TryGetValue(userPath, out byte[] b))
                return null;
            int skip = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            return Utf8.GetString(b, skip, b.Length - skip);
        }

        public byte[] ReadBytes(string userPath) => Files.TryGetValue(userPath, out byte[] b) ? (byte[])b.Clone() : null;

        public bool WriteText(string userPath, string text) => WriteBytes(userPath, Utf8.GetBytes(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            Ops.Add("write " + userPath);
            if (FailWrite.Contains(userPath))
                return false;
            byte[] kept = (byte[])data.Clone();
            if (GarbleWrite.Contains(userPath) && kept.Length > 0)
                Array.Resize(ref kept, kept.Length - 1);
            Files[userPath] = kept;
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            Ops.Add("rename " + fromUserPath + " " + toUserPath);
            if (FailRename.Contains(fromUserPath) || !Files.TryGetValue(fromUserPath, out byte[] b))
                return false;
            Files.Remove(fromUserPath);
            Files[toUserPath] = b;
            return true;
        }

        public bool Remove(string userPath)
        {
            Ops.Add("remove " + userPath);
            return Files.Remove(userPath);
        }

        public string[] List(string userDirPath)
        {
            string dir = userDirPath.EndsWith("/", StringComparison.Ordinal) ? userDirPath : userDirPath + "/";
            var names = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(dir, StringComparison.Ordinal) && p.IndexOf('/', dir.Length) < 0)
                    names.Add(p.Substring(dir.Length));
            }
            return names.ToArray();
        }

        /// A file's text as written (UTF-8, nothing skipped); null when there is none.
        public string Text(string userPath) => Files.TryGetValue(userPath, out byte[] b) ? Utf8.GetString(b) : null;

        /// Puts a file's text (UTF-8, no byte order mark), or takes it away (null), as another program would.
        public void Put(string userPath, string text)
        {
            if (text == null)
                Files.Remove(userPath);
            else
                Files[userPath] = Utf8.GetBytes(text);
        }

        /// The paths of the copies CarryOver.Quarantine made of `userPath` (<path>.unreadable-<ms>).
        public List<string> Quarantined(string userPath)
        {
            var found = new List<string>();
            foreach (string p in Files.Keys)
            {
                if (p.StartsWith(userPath + ".unreadable-", StringComparison.Ordinal))
                    found.Add(p);
            }
            return found;
        }

        /// DELETE MY DATA's deletes as the game makes them after ServerApi.Forget: settings_account.gd (pin 19eeff1)
        /// erase_files' rule (every file at the top of user:// whose get_extension() is one of SAVE_EXTENSIONS; a
        /// quarantine copy's is "unreadable-<ms>"), then CarryOver.EraseCopies, which the port of erase_files (the ui
        /// lane's) calls right after it (the data lane's rule 2 in Tools/ported_from/data.txt). How many files went.
        public int EraseAsDeleteMyData()
        {
            int n = 0;
            foreach (string name in List("user://"))
            {
                int dot = name.LastIndexOf('.');
                if (dot >= 0 && Array.IndexOf(SaveExtensions, name.Substring(dot + 1)) >= 0 && Remove("user://" + name))
                    n++;
            }
            return n + CarryOver.EraseCopies(this);
        }

        /// A copy of every file (path -> bytes), to compare after a step.
        public SortedDictionary<string, byte[]> Snapshot()
        {
            var copy = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> e in Files)
                copy[e.Key] = (byte[])e.Value.Clone();
            return copy;
        }

        static string Name(string userPath) =>
            userPath.StartsWith("user://", StringComparison.Ordinal) ? userPath.Substring(7) : userPath;
    }

    /// <summary>
    /// A phone's storage that takes its time (FileJobs' tests): files in memory that any thread may ask for. A write empties
    /// the file first and fills it at its end, and a rename takes the old file away first, as a program stopped between would
    /// leave them; between the two it takes WriteMs, and a write waits for LetGo while the store is held (Hold), HELD_MS at the
    /// longest (nobody lets a write go that runs on the test's own thread). It counts the calls that are inside at the same time
    /// (Most) and the writes that ended (Written).
    /// </summary>
    public sealed class SlowFiles : IFileStore
    {
        public const int HELD_MS = 3000;

        readonly Dictionary<string, string> text = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly ManualResetEventSlim free = new ManualResetEventSlim(true);
        int inside, most, begun, written;

        public int WriteMs;
        public int Most => Volatile.Read(ref most);
        public int Written => Volatile.Read(ref written);

        public void Hold() => free.Reset();
        public void LetGo() => free.Set();

        /// <summary>Gives a job (`give`) and comes back once the phone is at its `step`-th write or rename.</summary>
        public void During(int step, Action give)
        {
            int until = Volatile.Read(ref begun) + step;
            give();
            Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref begun) >= until, 20000), Is.True, "the phone is at it");
        }

        public string Root => "memory";
        public string Abs(string userPath) => userPath;
        public bool Exists(string userPath) => Inside(() => Kept(userPath) != null);
        public string ReadText(string userPath) => Inside(() => Kept(userPath));
        public byte[] ReadBytes(string userPath) => Inside(() => Kept(userPath) is string t ? Encoding.UTF8.GetBytes(t) : null);
        public bool WriteBytes(string userPath, byte[] data) => data != null && WriteText(userPath, Encoding.UTF8.GetString(data));

        public bool WriteText(string userPath, string t) => t != null && Inside(() =>
        {
            Keep(userPath, "");
            TakeTime();
            free.Wait(HELD_MS);
            Keep(userPath, t);
            Interlocked.Increment(ref written);
            return true;
        });

        public bool Rename(string fromUserPath, string toUserPath) => Inside(() =>
        {
            string t = Kept(fromUserPath);
            if (t == null)
                return false;
            lock (text)
                text.Remove(toUserPath);
            TakeTime();
            lock (text)
            {
                text.Remove(fromUserPath);
                text[toUserPath] = t;
            }
            return true;
        });

        void TakeTime()
        {
            Interlocked.Increment(ref begun);
            if (WriteMs > 0)
                Thread.Sleep(WriteMs);
        }

        public bool Remove(string userPath) => Inside(() =>
        {
            lock (text)
                return text.Remove(userPath);
        });

        public string[] List(string userDirPath) => Inside(() =>
        {
            var names = new List<string>();
            lock (text)
            {
                foreach (string p in text.Keys)
                {
                    if (p.StartsWith(userDirPath, StringComparison.Ordinal))
                        names.Add(p.Substring(userDirPath.Length));
                }
            }
            names.Sort(StringComparer.Ordinal);
            return names.ToArray();
        });

        string Kept(string userPath)
        {
            lock (text)
                return text.TryGetValue(userPath, out string t) ? t : null;
        }

        void Keep(string userPath, string t)
        {
            lock (text)
                text[userPath] = t;
        }

        T Inside<T>(Func<T> call)
        {
            int now = Interlocked.Increment(ref inside);
            lock (text)
                most = Math.Max(most, now);
            try
            {
                return call();
            }
            finally
            {
                Interlocked.Decrement(ref inside);
            }
        }
    }

    /// <summary>A phone that has a network, as the app registers it (IPhoneLife), for the length of a `using`.</summary>
    public sealed class PhoneWithANetwork : IDisposable
    {
        public PhoneWithANetwork() => Services.Register<IPhoneLife>(new PhoneLife(new TestClock()));

        public void Dispose() => Services.Reset();
    }

    /// <summary>A clock the test sets (Time.get_ticks_msec / Cloud.unix_ms()).</summary>
    public sealed class TestClock : IClock
    {
        public long TicksMs { get; set; } = 1000;
        public long TicksUs => TicksMs * 1000;
        public long UnixMs { get; set; } = 1764950400000;
        public double UnixTime => UnixMs / 1000.0;
    }

    /// <summary>LW_SERVER_URL set for a block (the base URL's tests), as it was again after it. A player's build never reads
    /// it (ServerConfig.EnvUrl); the goldens app, which runs these tests on a phone, is none and does (ServerConfig.PlayerBuild).</summary>
    public sealed class ServerUrlEnv : IDisposable
    {
        readonly string was;

        public ServerUrlEnv(string url)
        {
            was = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", string.IsNullOrEmpty(url) ? null : url);
        }

        public void Dispose() => Environment.SetEnvironmentVariable("LW_SERVER_URL", was);
    }
}
