// The test-world build: Assets/WolfArena/Scripts/Core/TestWorldUrl.cs (WolfArena.Core, engine-free). THE ADDRESS OF THE
// PRIVATE TEST WORLD: our own servers' code on one machine of ours, with their own empty database, their own keys and no
// money, for the two-phone online test. One marked test APK talks to it and to nothing else (WolfArena.Server.
// TestWorldBuild has that build's rules). Not in Godot (Tools/ported_from/unity_only.txt).
// THE ADDRESS is one line, https://<host>/<gate>: <gate> is one path part of GATE_MIN to GATE_MAX random characters a-z
// and 0-9, and it is a secret (a certificate makes <host> public, so the gate alone keeps strangers out). So nothing here
// ever puts the address, or a part of it, in a message: Problem says what is wrong in words. What the world serves:
//   <address>/v1/...              the accounts' server's calls (it sees /v1/...: the front takes the gate off, and the
//                                 phone signs the path without it)
//   wss://<host>/<gate>/mqtt      the relay
//   wss://<host>/v1/match/<room>  the match server, without the gate (each seat needs its signed ticket)
// The text comes from the build (BuildInfo.TestWorldResource, which the release mode writes for that one build): Take
// reads it once at the build's start. Every other build has no world: Has is false, and every address here is "".
// It sits in Core because the server's side (WolfArena.Server) and the relay's (WolfArena.Net.Protocol), which never see
// each other, both read it.
// Tests: Tests/Core/TestWorldUrlTests.cs; Dotnet/WolfArena.TestWorldBuild.Tests (the build's own code).
using System;
using System.Collections.Generic;
using System.Globalization;

namespace WolfArena.Core
{
    /// <summary>The private test world's address, its rules and what it serves: see the file's head.</summary>
    public static class TestWorldUrl
    {
        /// <summary>The gate's length: 24 to 40 characters a-z and 0-9.</summary>
        public const int GATE_MIN = 24;
        public const int GATE_MAX = 40;

        /// <summary>A host name's longest length, and one part's of it (RFC 1035).</summary>
        public const int HOST_MAX = 253;
        public const int LABEL_MAX = 63;

        /// <summary>The domain all our live servers are under: no address under it is a test world's, but for the one name of
        /// WORLD_FRONT.</summary>
        public const string LIVE_DOMAIN = "workers.dev";

        /// <summary>
        /// The front of the test world that stands on the live servers' own platform (LoneWolfArena/server/world,
        /// CLOUDFLARE.txt): WORLD_FRONT.&lt;the account's name&gt;.LIVE_DOMAIN, that and nothing longer or shorter. No live
        /// server has this name (a test holds LIVE_HOSTS to it), and the server's tool gives it to the front alone
        /// (Tools/test_build_apk_args.sh holds the two names together).
        /// </summary>
        public const string WORLD_FRONT = "wolf-world-front";

        /// <summary>
        /// Our live servers by name: the accounts' server, the relay, the crash reports' server and the download site
        /// (ServerConfig.BaseUrl, Cloud.RELAY_URL, ServerConfig.DiagUrl, ServerApi.UPDATE_HOSTS: a test holds this list to
        /// them). The rule refuses each of them whatever domain they move to.
        /// </summary>
        public static readonly IReadOnlyList<string> LIVE_HOSTS = new[]
        {
            "wa-api.wolfarena.workers.dev", "wa-relay.wolfarena.workers.dev", "wa-diag.wolfarena.workers.dev", "wa-dl.wolfarena.workers.dev",
        };

        const string Https = "https://";
        const string Wss = "wss://";

        // the world this build carries (null: none): set whole, read from any thread (a socket's worker)
        sealed class World
        {
            internal readonly string Base, Calls, Relay, Match;

            internal World(string host, string gate)
            {
                Base = Https + host + "/" + gate;
                Calls = Base + "/v1/";
                Relay = Wss + host + "/" + gate + "/mqtt";
                Match = Wss + host + "/v1/match/";
            }
        }

        static volatile World world;

        // ------------------------------------------------------------------ the rule

        /// <summary>
        /// Why `text` is not the address of a test world, or null when it is one line https://host/gate as the file's
        /// head says (one line break at its end is fine). `host` and `gate` get its two parts, or "" with a problem. The
        /// message never holds the address or a part of it. Tools/build_apk.sh asks the same before the build, the release
        /// mode asks this, and the build itself at its start (Take).
        /// </summary>
        public static string Problem(string text, out string host, out string gate)
        {
            host = "";
            gate = "";
            string line = text ?? "";
            if (line.EndsWith("\n", StringComparison.Ordinal))
                line = line.Substring(0, line.Length - 1);
            if (line.EndsWith("\r", StringComparison.Ordinal))
                line = line.Substring(0, line.Length - 1);
            if (line.Length == 0)
                return "there is no address";
            if (line.IndexOf('\n') >= 0 || line.IndexOf('\r') >= 0)
                return "there is more than one line: a test-world build has one address";
            if (line.IndexOf(Https, Https.Length < line.Length ? Https.Length : 0, StringComparison.Ordinal) > 0)
                return "there is more than one address on the line";
            if (!line.StartsWith(Https, StringComparison.Ordinal))
                return "the address does not start with https://";
            string rest = line.Substring(Https.Length);
            foreach (char c in rest)
            {
                string odd = OddCharacter(c);
                if (odd != null)
                    return "the address holds " + odd;
            }
            int slash = rest.IndexOf('/');
            if (slash < 0)
                return "the address has no gate (https://host/gate)";
            string h = rest.Substring(0, slash);
            string g = rest.Substring(slash + 1);
            string why = HostProblem(h) ?? GateProblem(g);
            if (why != null)
                return why;
            host = h;
            gate = g;
            return null;
        }

        // a character no address of ours holds, in words (never the character's surroundings); null: a fine one
        static string OddCharacter(char c)
        {
            if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '/')
                return null;
            switch (c)
            {
                case '@':
                    return "a user name (\"@\")";
                case ':':
                    return "a port (\":\")";
                case '?':
                    return "a query (\"?\")";
                case '#':
                    return "a fragment (\"#\")";
                case '%':
                    return "a \"%\"";
                case '\\':
                    return "a backslash";
                case ' ':
                case '\t':
                    return "a space";
            }
            if (c >= 'A' && c <= 'Z')
                return "a capital letter (lower-case letters, digits, \".\" and \"-\" only)";
            return "a character that is not a lower-case letter, a digit, \".\", \"-\" or \"/\"";
        }

        static string HostProblem(string host)
        {
            if (host.Length == 0)
                return "the address has no host";
            if (host.Length > HOST_MAX)
                return "the host is longer than " + HOST_MAX.ToString(CultureInfo.InvariantCulture) + " characters";
            string[] parts = host.Split('.');
            if (parts.Length < 2)
                return "the host is not a full name (name.domain)";
            foreach (string part in parts)
            {
                if (part.Length == 0 || part.Length > LABEL_MAX || part[0] == '-' || part[part.Length - 1] == '-')
                    return "the host is not a name (a part between its dots is empty, too long, or starts or ends with \"-\")";
            }
            if (!HasLetter(parts[parts.Length - 1]))
                return "the host is a number address, not a name";
            if (IsLiveHost(host))
                return "the address is a live server's of the game: a test world is never one";
            return null;
        }

        static bool HasLetter(string s)
        {
            foreach (char c in s)
            {
                if (c >= 'a' && c <= 'z')
                    return true;
            }
            return false;
        }

        static string GateProblem(string gate)
        {
            if (gate.IndexOf('/') >= 0)
                return "the address has more than one part after its host, or a \"/\" at its end";
            foreach (char c in gate)
            {
                if (c == '.' || c == '-')
                    return "the gate holds a character that is not a-z or 0-9";
            }
            if (gate.Length < GATE_MIN || gate.Length > GATE_MAX)
            {
                return "the gate has " + gate.Length.ToString(CultureInfo.InvariantCulture) + " characters, not "
                    + GATE_MIN.ToString(CultureInfo.InvariantCulture) + " to " + GATE_MAX.ToString(CultureInfo.InvariantCulture);
            }
            return null;
        }

        /// <summary>
        /// Whether `host` is a live server's of the game: LIVE_DOMAIN itself, any name under it but the test world's own
        /// front (WORLD_FRONT), or one of LIVE_HOSTS (compared without case and without a last dot, so no spelling of one
        /// passes).
        /// </summary>
        public static bool IsLiveHost(string host)
        {
            string h = GStr.ToLower(host ?? "").TrimEnd('.');
            foreach (string live in LIVE_HOSTS)
            {
                if (h == live)
                    return true;
            }
            return h == LIVE_DOMAIN || (h.EndsWith("." + LIVE_DOMAIN, StringComparison.Ordinal) && !IsWorldFront(h));
        }

        // WORLD_FRONT.<one part: the account's name>.LIVE_DOMAIN, whole
        static bool IsWorldFront(string h)
        {
            string start = WORLD_FRONT + ".", end = "." + LIVE_DOMAIN;
            int name = h.Length - start.Length - end.Length;
            return name > 0 && h.StartsWith(start, StringComparison.Ordinal) && h.EndsWith(end, StringComparison.Ordinal)
                && h.IndexOf('.', start.Length, name) < 0;
        }

        // ------------------------------------------------------------------ the world this build carries

        /// <summary>
        /// The build's start: the world `text` names is this build's from now on. Returns why it is none ("" when it is
        /// one); with a problem, the build has no world and so sends nothing (ServerConfig.MayOpen). Null: the build
        /// carries no address.
        /// </summary>
        public static string Take(string text)
        {
            if (text == null)
            {
                world = null;
                return "the build carries no address (" + BuildInfo.TestWorldResource + ")";
            }
            string why = Problem(text, out string host, out string gate);
            world = why == null ? new World(host, gate) : null;
            return why ?? "";
        }

        /// <summary>Whether this build has a world (Take read a good address).</summary>
        public static bool Has => world != null;

        /// <summary>The accounts' server's base URL, https://host/gate ("" without a world). Never in a log.</summary>
        public static string BaseUrl => world?.Base ?? "";

        /// <summary>The relay's URL, wss://host/gate/mqtt ("" without a world). Never in a log.</summary>
        public static string RelayUrl => world?.Relay ?? "";

        /// <summary>What every seat's URL starts with, wss://host/v1/match/ ("" without a world).</summary>
        public static string MatchUrls => world?.Match ?? "";

        /// <summary>
        /// Whether `url` is the world's: a call of its accounts' server (BaseUrl + "/v1/" and more), its relay (RelayUrl,
        /// exactly) or one of its match rooms (MatchUrls and more), each compared character by character from the scheme
        /// on, so no other host, port, user name or path passes. Without a world: nothing is.
        /// </summary>
        public static bool IsMine(string url)
        {
            World w = world;
            if (w == null || string.IsNullOrEmpty(url))
                return false;
            return StartsAndGoesOn(url, w.Calls) || string.Equals(url, w.Relay, StringComparison.Ordinal) || StartsAndGoesOn(url, w.Match);
        }

        static bool StartsAndGoesOn(string url, string start) => url.Length > start.Length && url.StartsWith(start, StringComparison.Ordinal);
    }
}
