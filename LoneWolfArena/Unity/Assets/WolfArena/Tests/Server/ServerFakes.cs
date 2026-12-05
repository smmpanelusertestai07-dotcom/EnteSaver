using System;
using System.Collections.Generic;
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
