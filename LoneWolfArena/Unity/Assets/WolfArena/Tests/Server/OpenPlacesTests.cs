// The test-world build, tests only: Assets/WolfArena/Tests/Server/OpenPlacesTests.cs (WolfArena.Server.Tests). EVERY PLACE
// THAT OPENS SOMETHING OUTSIDE THE APP, or names an address: this one list. The test-world build (Scripts/Server/
// TestWorldBuild.cs) may reach the private test world its build names and nothing else, never a live server of the game;
// that holds only while each of these places asks first. So the list is held to the code: a request, a socket, a name
// look-up, a web page, a call into the phone's system that can open one, a native library or an address written in a
// string that is not on it fails here, and so does one that is gone or no longer asks. Whoever adds a place says here why
// a test-world build cannot leave its world through it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    public class OpenPlacesTests
    {
        const string Request = "request", Socket = "socket", LookUp = "look-up", Page = "page", Phone = "phone", Native = "native", Address = "address";

        // what counts as each kind, in code without its comments
        static readonly (string kind, Regex form)[] Kinds =
        {
            (Request, new Regex(@"\bnew\s+(?:UnityWebRequest|WWW)\b|\bUnityWebRequest\s*\.\s*(?:Get|Post|PostWwwForm|Put|Head|Delete)\b"
                + @"|\bUnityWebRequest(?:Texture|Multimedia|AssetBundle)\b"
                + @"|\b(?:HttpClient|HttpWebRequest|FtpWebRequest|WebClient|WebRequest|HttpListener|SmtpClient|GltfImport|GltfAsset)\b")),
            (Socket, new Regex(@"\bnew\s+(?:[\w.]+\.)?(?:ClientWebSocket|TcpClient|TcpListener|UdpClient|Socket|SslStream|NetworkStream|Ping)\b")),
            (LookUp, new Regex(@"\bDns\s*\.\s*\w+")),
            (Page, new Regex(@"\bOpenURL\b")),
            (Phone, new Regex("\"(?:android\\.content\\.Intent|android\\.webkit\\.|android\\.app\\.DownloadManager|java\\.net\\.|javax\\.net\\."
                + "|org\\.apache\\.http|okhttp|com\\.android\\.volley)[^\"\\n]*\""
                + "|\"connectivity\"")),               // (Android's ConnectivityManager: it can ask for a network and open on it)
            (Native, new Regex(@"\bDllImport\b")),
            (Address, new Regex("\"[^\"\\n]*(?:(?:https?|wss?)://|workers\\.dev)[^\"\\n]*\"")),
        };

        sealed class Place
        {
            public string File, Kind, Asks, Why;
            public int Count;
        }

        // `asks`: what stands in the file's code before it opens ("" none is needed: `why` says so)
        static Place P(string file, string kind, int count, string asks, string why) =>
            new Place { File = file, Kind = kind, Count = count, Asks = asks, Why = why };

        static readonly Place[] Places =
        {
            // what goes out
            P("Net/Http/UnityHttp.cs", Request, 1, "if (!ServerConfig.MayOpen(url))",
                "every call of ServerApi and every crash report (IHttp): only the world's calls start"),
            P("Net/StatusProbe.cs", Request, 1, "if (!ServerConfig.MayOpen(url))",
                "the debug overlay's GET /v1/status, to ServerApi.BaseUrl"),
            P("Net/Transport/UnityWebSocketPeer.cs", Socket, 4, "if (!ServerConfig.MayOpen(url))",
                "every WebSocket (NetFactory.NewWebSocket): the relay's link and the match's, opened by hand (a socket, its stream, its TLS) "
                + "or, where that cannot be, by ClientWebSocket: to the url asked for alone"),
            P("Net/Transport/UnityWebSocketPeer.cs", LookUp, 1, "if (!ServerConfig.MayOpen(url))", "that link's host: the url's own"),
            P("Net/Transport/UnityUdpPeer.cs", LookUp, 1, "ServerConfig.MayLookUp ? Dns.GetHostAddresses(host)",
                "the raw sockets' one look-up of a name (UnityTcpPeer's too)"),
            P("Net/Transport/UnityUdpPeer.cs", Socket, 1, "this(LookUp)",
                "the local network's play: the phones near by, found by their addresses; no name is looked up"),
            P("Net/Transport/UnityTcpPeer.cs", Socket, 1, "this(UnityUdpPeer.LookUp, StopwatchMs)",
                "the local network's play: the other phone's address"),
            P("Net/Transport/UnityTcpServer.cs", Socket, 1, "", "the local network's play: it only listens"),
            // pages and other apps
            P("App/Platform/OsCalls.cs", Page, 1, "if (ServerConfig.MayOpenPage)", "IPlatform.OpenUrl"),
            P("UI/Screens/Lobby/LobbyWallets.cs", Page, 1, "UpdateUrl() ?? \"\"", "the update page: ServerApi.UpdateUrl is \"\" in a test-world build"),
            P("UI/Screens/Coins/CoinsPage.cs", Page, 1, "UpdateUrl() ?? \"\"", "the update page: ServerApi.UpdateUrl is \"\" in a test-world build"),
            P("App/Platform/OsCalls.cs", Phone, 2, "",
                "the share sheet with a room's invite: text for an app the player picks (its download link is ServerApi.UpdateUrl, \"\" there)"),
            P("App/Mobile/AndroidPhone.cs", Phone, 2, "", "the game's own page in Android's settings; the kind of network in use, only read"),
            P("App/Platform/AndroidNetworks.cs", Phone, 1, "",
                "the local network's play: the phone's own list of its networks and addresses, only read (no network is asked for, bound or opened)"),
            // the addresses written in the code
            P("Server/ServerConfig.cs", Address, 5, "return TestWorldUrl.Has ? TestWorldUrl.BaseUrl : DeadUrl;",
                "BaseUrl and DiagUrl (the live ones: BaseUrlFrom and DiagTarget never give them to a test-world build), DeadUrl, two schemes read"),
            P("Net.Protocol/Cloud/Cloud.cs", Address, 1, "", "RELAY_URL (the live one: RelayConfig.RelayUrlFrom never gives it to a test-world build)"),
            P("Net.Protocol/Cloud/Cloud.Connection.cs", Address, 3, "return TestWorldUrl.Has ? TestWorldUrl.RelayUrl : DeadUrl;",
                "RelayConfig.DeadUrl, two schemes read"),
            P("Server/ServerApi.cs", Address, 1, "", "UPDATE_HOSTS: whose update links are taken (UpdateUrl gives a test-world build none)"),
            P("Server/ServerApi.Config.cs", Address, 2, "ServerConfig.MayOpenPage ? GV.Str(Cfg[\"update_url\"]) : \"\"", "a server's update link is checked: its scheme"),
            P("Core/TestWorldUrl.cs", Address, 9, "", "the world's own rule: two schemes, the live hosts it refuses, two messages"),
            P("Server/TestWorldBuild.cs", Address, 1, "", "the start's log line, the host hidden"),
            P("Net/Http/UnityHttp.cs", Address, 2, "", "two schemes read"),
            P("Net/Transport/UnityWebSocketPeer.cs", Address, 4, "", "two schemes read"),
            P("Net.Protocol/Match/MatchSocket.cs", Address, 2, "", "two schemes read"),
            P("UI/Screens/Lobby/LobbyWallets.cs", Address, 1, "", "the update link's scheme read"),
            P("UI/Screens/Coins/CoinsPage.cs", Address, 1, "phone.OpenUrl(SellerUrl)", "SELLER AND REFUNDS: the game's own website, opened by IPlatform.OpenUrl alone, which asks"),
        };

        static string Line(string file, string kind, int count) =>
            file + ": " + count.ToString(CultureInfo.InvariantCulture) + " " + kind;

        static List<string> Found()
        {
            var found = new List<string>();
            foreach (KeyValuePair<string, string> file in ScriptSources.All)
            {
                foreach ((string kind, Regex form) in Kinds)
                {
                    int count = form.Matches(file.Value).Count;
                    if (count > 0)
                        found.Add(Line(file.Key, kind, count));
                }
            }
            return found;
        }

        [Test]
        public void EveryPlaceThatOpensSomethingOrNamesAnAddressIsOnTheList()
        {
            Assert.That(ScriptSources.All.Count, Is.GreaterThan(200), "the sources are found");
            List<string> found = Found(), listed = Places.Select(p => Line(p.File, p.Kind, p.Count)).ToList();
            Assert.That(found.Except(listed, StringComparer.Ordinal), Is.Empty,
                "a place that opens something outside the app or names an address is not on this test's list: say there why a test-world build "
                + "(TestWorldBuild) cannot leave its own world through it, and make it ask (ServerConfig.MayOpen, MayOpenPage)");
            Assert.That(listed.Except(found, StringComparer.Ordinal), Is.Empty, "the list names a place that is not in the code");
            Assert.That(listed.Count, Is.EqualTo(listed.Distinct(StringComparer.Ordinal).Count()), "one line a place");
        }

        [Test]
        public void EachPlaceAsksBeforeItOpens()
        {
            foreach (Place place in Places)
            {
                Assert.That(place.Why, Is.Not.Empty, place.File);
                if (place.Asks.Length == 0)
                    continue;
                string code = ScriptSources.All[place.File];
                int asks = code.IndexOf(place.Asks, StringComparison.Ordinal);
                Assert.That(asks, Is.GreaterThanOrEqualTo(0), place.File + " (" + place.Kind + ") no longer has: " + place.Asks);
                if (place.Kind != Request && place.Kind != Page && place.File != "Net/Transport/UnityWebSocketPeer.cs")
                    continue;
                Regex form = Kinds.First(k => k.kind == place.Kind).form;
                if (place.File == "Net/Transport/UnityWebSocketPeer.cs")
                    form = new Regex(@"\blink\s*=\s*new\s+Link\(");       // (the socket itself is made by the link it starts)
                Match opens = form.Match(code);
                Assert.That(opens.Success, Is.True, place.File);
                Assert.That(opens.Index, Is.GreaterThan(asks), place.File + " (" + place.Kind + ") opens before it asks: " + place.Asks);
            }
            string http = ScriptSources.All["Net/Http/UnityHttp.cs"], probe = ScriptSources.All["Net/StatusProbe.cs"];
            Assert.That(http, Does.Contain("r.redirectLimit = ServerConfig.MayRedirect ? MAX_REDIRECTS : 0;"), "a test-world build follows no redirect");
            Assert.That(probe, Does.Contain("if (!ServerConfig.MayRedirect)"));
        }

        [Test]
        public void EverySocketOfTheGameIsOneOfTheListsOwn()
        {
            // the engine-free code asks for its sockets (INetFactory, IHttp, ILanNet) and never makes one itself
            foreach (KeyValuePair<string, string> file in ScriptSources.All)
            {
                if (!file.Key.StartsWith("Net/", StringComparison.Ordinal))
                    Assert.That(file.Value, Does.Not.Match(@"\busing\s+System\.Net(?:\.Sockets|\.WebSockets|\.Http)?\s*;"), file.Key);
            }
        }

        [TestCase("var r = UnityWebRequest.Get(url);", Request)]
        [TestCase("var r = new UnityWebRequest(url, \"GET\");", Request)]
        [TestCase("var r = UnityWebRequestTexture.GetTexture(url);", Request)]
        [TestCase("using (var c = new HttpClient())", Request)]
        [TestCase("var ws = new ClientWebSocket();", Socket)]
        [TestCase("var ws = new System.Net.WebSockets.ClientWebSocket();", Socket)]
        [TestCase("var t = new TcpClient(host, 443);", Socket)]
        [TestCase("IPAddress[] a = Dns.GetHostAddresses(host);", LookUp)]
        [TestCase("Application.OpenURL(link);", Page)]
        [TestCase("var i = new AndroidJavaObject(\"android.content.Intent\", action);", Phone)]
        [TestCase("var u = new AndroidJavaObject(\"java.net.URL\", link);", Phone)]
        [TestCase("var c = context.Call<AndroidJavaObject>(\"getSystemService\", \"connectivity\");", Phone)]
        [TestCase("[DllImport(\"net\")] static extern int Open();", Native)]
        [TestCase("const string Url = \"https://example.com\";", Address)]
        [TestCase("const string Host = \"wa-new.wolfarena.workers.dev\";", Address)]
        [TestCase("string u = $\"wss://{host}/x\";", Address)]
        public void ANewPlaceIsSeen(string code, string kind)
        {
            Assert.That(Kinds.Where(k => k.form.IsMatch(ScriptSources.Code(code))).Select(k => k.kind), Does.Contain(kind));
            Assert.That(Kinds.Any(k => k.form.IsMatch(ScriptSources.Code("// " + code + "\n/* " + code + " */ int x;"))), Is.False, "a comment is none");
        }

        [Test]
        public void TheReaderKeepsStringsAndDropsComments()
        {
            Assert.That(ScriptSources.Code("a // b\nc /* d\ne */ f"), Is.EqualTo("a  \nc   f"));
            Assert.That(ScriptSources.Code("x = \"a // b\"; y = '\"'; // z"), Is.EqualTo("x = \"a // b\"; y = '\"';  "));
            Assert.That(ScriptSources.Code("x = @\"a\\\"; // \"\n"), Is.EqualTo("x = @\"a\\\";  \n"), "a verbatim string ends at its quote");
            Assert.That(ScriptSources.Code("x = @\"a\"\"//b\"; '\\'' // c"), Is.EqualTo("x = @\"a\"\"//b\"; '\\''  "));
            Assert.That(ScriptSources.Code("x = \"\\\"//\"; //"), Is.EqualTo("x = \"\\\"//\";  "));
        }
    }
}
