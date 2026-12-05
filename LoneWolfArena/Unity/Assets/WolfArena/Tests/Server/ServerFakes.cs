using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// The phone's identity as the server tests see it (ICloudLink): the goldens' TEST key's id and public key, and
    /// its signatures as Godot made them (Goldens/Server/signing.json "signed": RSA PKCS#1 v1.5 is deterministic,
    /// so a signature is fixed by the key and the text). Until the relay lane's Core.Crypto signs in C#, a text the
    /// goldens did not sign gets NO_SIG (a test that needs one fails on it).
    /// </summary>
    public sealed class GoldenCloud : ICloudLink
    {
        public const string NO_SIG = "<no golden signature>";
        readonly Dictionary<string, string> sigs = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly string pem;

        public GoldenCloud()
        {
            var key = Golden.Obj(Golden.Load("signing.json")["key"]);
            MyId = Golden.Str(key["id"]);
            pem = Golden.Str(key["public_pem"]);
            foreach (object c in Golden.List("signing.json", "signed"))
            {
                var e = Golden.Obj(c);
                sigs[Golden.Str(e["signed_text"])] = Golden.Str(e["sig"]);
            }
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
            return sigs.TryGetValue(text, out string sig) ? sig : NO_SIG;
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
    /// This phone's identity in the request machine's tests (tests/server_unit.gd's `cloud`, and `Cloud.new()`
    /// without a key: HasKey false). The goldens' TEST key's id and public key; a text the goldens signed gets
    /// Godot's own RSA signature, any other a stand-in "test-sig:" + its SHA-256 (until the relay lane's
    /// Core.Crypto signs in C#), so Verify proves a signature covers exactly that text, as Cloud.verify_signed does
    /// in Godot's tests (another text does not verify).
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

        public string SignText(string text)
        {
            if (!HasKey)
                return "";
            string sig = golden.SignText(text);
            return sig != GoldenCloud.NO_SIG ? sig : "test-sig:" + Wa1.Sha256Hex(text);
        }

        /// Whether `sig` is this key's signature of exactly `text`.
        public bool Verify(string text, string sig) => HasKey && !string.IsNullOrEmpty(sig) && sig == SignText(text);

        public string RoomTid => "";
        public string JoinState => "";
        public string JoiningCode() => "";
        public string RoomStartedCode() => "";
        public bool InSession() => false;
        public bool SessionMulti => false;
        public GDict Group => null;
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

    /// <summary>A clock the test sets (Time.get_ticks_msec / Cloud.unix_ms()).</summary>
    public sealed class TestClock : IClock
    {
        public long TicksMs { get; set; } = 1000;
        public long TicksUs => TicksMs * 1000;
        public long UnixMs { get; set; } = 1764950400000;
        public double UnixTime => UnixMs / 1000.0;
    }

    /// <summary>LW_SERVER_URL set for a block (the base URL's tests), as it was again after it.</summary>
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
