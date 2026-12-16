using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// WA1 signing against Godot's own outputs (Goldens/Server/signing.json, made by make_server.gd from
    /// scripts/server_api.gd at the pin 19eeff1): base_url / base_path, signed_text, signed_headers, headers_for,
    /// hello_body. Plus tests/server_unit.gd _base_path (BasePath: the request as the queue sends it too).
    /// </summary>
    public class ServerSigningTests
    {
        [Test]
        public void BasePathIsGodotsForEveryBaseUrl()
        {
            // base_path() = base_url().get_slice("://", 1) from its first "/": Godot's get_slice gives the whole
            // text when "://" is missing ("x.test/api" -> "/api"), the slice between the first two "://" else.
            foreach (object c in Golden.List("signing.json", "base"))
            {
                var e = Golden.Obj(c);
                string url = Golden.Str(e["base_url"]);
                Assert.That(ServerConfig.BasePath(url), Is.EqualTo(Golden.Str(e["base_path"])), "base_path of " + url);
            }
        }

        /// The golden's base URL for LW_SERVER_URL `env` ("" none). Godot made them at the pin, where base_url()
        /// without the variable was BASE_URL wherever it ran; that is now a player build's (which never reads the
        /// variable), and a run that reads it talks to ServerConfig.DeadUrl without one. So "" is a player build's
        /// case here, any other value a run's that reads the variable.
        static string GoldenBaseUrl(string env) => ServerConfig.BaseUrlFrom(env, env == "");

        [Test]
        public void BaseUrlIsGodotsForEveryServerUrl()
        {
            // LW_SERVER_URL ("" none: BASE_URL in a player build) without ONE trailing "/" (trim_suffix), read by
            // base_url() itself; this run is not a player build, so without the variable it talks to DeadUrl
            foreach (object c in Golden.List("signing.json", "base"))
            {
                var e = Golden.Obj(c);
                string env = Golden.Str(e["env"]);
                Assert.That(GoldenBaseUrl(env), Is.EqualTo(Golden.Str(e["base_url"])), "base_url with " + env);
                Assert.That(ServerConfig.BaseUrlFrom(env, true), Is.EqualTo(ServerApi.BASE_URL), "a player build reads no " + env);
                string here = env == "" ? ServerConfig.DeadUrl : Golden.Str(e["base_url"]);
                using (new ServerUrlEnv(env))
                {
                    Assert.That(ServerApi.BaseUrl(), Is.EqualTo(here), "BaseUrl() with LW_SERVER_URL " + env);
                    Assert.That(ServerApi.BasePath(), Is.EqualTo(Golden.Str(e["base_path"])), "BasePath() with LW_SERVER_URL " + env);
                }
            }
        }

        [Test]
        public void BasePath()
        {
            // tests/server_unit.gd _base_path: "server: LW_SERVER_URL sets the base URL; its own path starts the
            // signed path" (the request as the queue sends it, with Godot's own headers: signing.json), then
            // "server: the base URL back"
            using (new ServerUrlEnv("https://x.test/api/"))
            {
                Assert.That(ServerApi.BaseUrl(), Is.EqualTo("https://x.test/api"));
                Assert.That(ServerApi.BasePath(), Is.EqualTo("/api"));
                string[] h = ServerApi.SignedHeaders(new GoldenCloud(), "GET", "/v1/me", "", 1764950400010);
                Assert.That(h[2], Is.EqualTo("X-WA-Sig: " + SigOf("GET", "/api/v1/me", 1764950400010)),
                    "the signature covers the base URL's own path and the path");
                var http = new FakeHttp { Hold = true };
                var cloud = new GoldenCloud();
                var api = new ServerApi(http, new TestClock { UnixMs = 1764950400010 }, null, null, null) { Cloud = cloud };
                api.Request("GET", "/v1/me", null);
                HttpReq req = http.Sent.Count > 0 ? http.Sent[0] : new HttpReq();
                Assert.That(req.Url, Is.EqualTo("https://x.test/api/v1/me"), "the URL: the base URL and the path");
                Assert.That(req.Headers, Is.EqualTo(new[] { "X-WA-Id: " + cloud.MyId, "X-WA-Ts: 1764950400010",
                    "X-WA-Sig: " + SigOf("GET", "/api/v1/me", 1764950400010) }), "sent signed over /api/v1/me, as Godot signs it");
                Assert.That(req.Method == "GET" && req.Body == "", Is.True, "a GET: no body");
            }
            using (new ServerUrlEnv(""))
                Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerConfig.DeadUrl), "no LW_SERVER_URL outside a player build: the dead port");
        }

        [Test]
        public void SignedTextIsGodotsForEveryRequest()
        {
            // "WA1", the method, the path with its query exactly as sent (the base URL's path first), the time and
            // the SHA-256 (hex) of the body's UTF-8 bytes, one per line, no LF at the end
            foreach (object c in Golden.List("signing.json", "signed"))
            {
                var e = Golden.Obj(c);
                string body = Golden.Str(e["body"]);
                string path = ServerConfig.BasePath(GoldenBaseUrl(Golden.Str(e["env"]))) + Golden.Str(e["path"]);
                Assert.That(path, Is.EqualTo(Golden.Str(e["signed_path"])));
                Assert.That(Wa1.Sha256Hex(body), Is.EqualTo(Golden.Str(e["body_sha256"])), "the body's SHA-256: " + body);
                Assert.That(ServerApi.SignedText(Golden.Str(e["method"]), path, Golden.Long(e["ts"]), body),
                    Is.EqualTo(Golden.Str(e["signed_text"])), "signed_text of " + e["method"] + " " + path);
            }
        }

        [Test]
        public void TheTestKeysIdAndPublicTextAreGodots()
        {
            // cloud.gd _use_key with the goldens' TEST key read by the relay lane's Core.Crypto: the public key's text as
            // save_to_string(true) writes it (hello sends it; the server takes one spelling of a key) and the id, the first
            // 32 hex of that text's SHA-256, as Godot made them (signing.json "key")
            var key = Golden.Obj(Golden.Load("signing.json")["key"]);
            var cloud = new GoldenCloud();
            Assert.That(cloud.PublicKeyPem(), Is.EqualTo(Golden.Str(key["public_pem"])));
            Assert.That(cloud.MyId, Is.EqualTo(Golden.Str(key["id"])));
        }

        [Test]
        public void SignedHeadersAreGodotsForEveryRequest()
        {
            // X-WA-Id, X-WA-Ts, X-WA-Sig (Cloud.sign_text of the signed text), and a POST's Content-Type, in this order.
            // The signatures are made here (GoldenCloud: Core.Crypto's RSA, PKCS#1 v1.5, deterministic): byte for byte
            // the ones Godot made with the same key.
            var cloud = new GoldenCloud();
            foreach (object c in Golden.List("signing.json", "signed"))
            {
                var e = Golden.Obj(c);
                var want = new List<string>();
                foreach (object h in (List<object>)e["headers"])
                    want.Add(Golden.Str(h));
                using (new ServerUrlEnv(Golden.Str(e["env"])))
                {
                    string[] got = ServerApi.SignedHeaders(cloud, Golden.Str(e["method"]), Golden.Str(e["path"]),
                        Golden.Str(e["body"]), Golden.Long(e["ts"]));
                    Assert.That(got, Is.EqualTo(want), "signed_headers of " + e["method"] + " " + e["path"]);
                }
            }
            Assert.That(cloud.Signed.Count, Is.EqualTo(Golden.List("signing.json", "signed").Count));
        }

        [Test]
        public void HeadersForTakesTheClockAndIsAlwaysNewer()
        {
            // headers_for: next_ts(Cloud.unix_ms(), _last_ts), kept as last_ts(); "server: the next request's time
            // is newer, even in the same millisecond"
            var clock = new TestClock { UnixMs = 1764950400000 };
            var api = new ServerApi(null, clock, null, null, null);
            var cloud = new GoldenCloud();
            using var env = new ServerUrlEnv("");
            string[] first = api.HeadersFor(cloud, "GET", "/v1/me", "");
            Assert.That(first, Is.EqualTo(new[] { "X-WA-Id: " + cloud.MyId, "X-WA-Ts: 1764950400000", "X-WA-Sig: " + SigOf("GET", "/v1/me", 1764950400000) }));
            Assert.That(api.LastTs(), Is.EqualTo(1764950400000));
            string[] again = api.HeadersFor(cloud, "GET", "/v1/me", "");
            Assert.That(again[1], Is.EqualTo("X-WA-Ts: 1764950400001"));
            clock.UnixMs = 5;
            Assert.That(api.HeadersFor(cloud, "GET", "/v1/me", "")[1], Is.EqualTo("X-WA-Ts: 1764950400002"), "a clock that went back");
            Assert.That(api.LastTs(), Is.EqualTo(1764950400002));
        }

        [Test]
        public void HelloBodyIsGodotsForEveryName()
        {
            // {pk: the public key's PEM text exactly, name: Game.clean_name(profile name).left(NAME_MAX) or
            // "PLAYER", ver: the version NAME (application/config/version "1.14.0", not VERSION_CODE)}; the body as
            // request() sends it (JSON.stringify: sorted keys). The name's cleaning is Game.clean_name's (the data
            // lane's GameState.CleanName): here its result as Godot sent it.
            var cloud = new GoldenCloud();
            Assert.That(Golden.Str(Golden.Load("signing.json")["version_name"]), Is.EqualTo(BuildInfo.Version));
            foreach (object c in Golden.List("signing.json", "hello_body"))
            {
                var e = Golden.Obj(c);
                var body = Golden.Obj(e["body"]);
                string name = Golden.Str(body["name"]);
                string clean = name == "PLAYER" ? "" : name;
                GDict got = ServerApi.HelloBodyFor((bool)e["cloud"] ? cloud : null, clean);
                Assert.That(Golden.Out(got), Is.EqualTo(Golden.Str(e["text"])), "hello_body for the name " + e["profile_name"]);
                Assert.That(got["ver"], Is.EqualTo("1.14.0"));
            }
            Assert.That(GV.Str(ServerApi.HelloBodyFor(cloud, "ABCDEFGHIJKLMNOPQRS")["name"]), Is.EqualTo("ABCDEFGHIJKLMNOP"), "at most NAME_MAX");
        }

        /// The golden signature of a request (signing.json "signed").
        static string SigOf(string method, string signedPath, long ts)
        {
            foreach (object c in Golden.List("signing.json", "signed"))
            {
                var e = Golden.Obj(c);
                if (Golden.Str(e["method"]) == method && Golden.Str(e["signed_path"]) == signedPath && Golden.Long(e["ts"]) == ts)
                    return Golden.Str(e["sig"]);
            }
            Assert.Fail("no golden signature for " + method + " " + signedPath + " " + ts);
            return "";
        }
    }
}
