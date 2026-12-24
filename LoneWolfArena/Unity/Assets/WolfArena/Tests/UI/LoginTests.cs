using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The guest login (scripts/login.gd, pin 19eeff1: the first of its two commits) against Goldens/UI/login.json:
    /// the constants, the Terms of Use word for word and the Privacy Notice as Godot's but where this game does
    /// otherwise (owner decision (d), 17 Dec 2026: the match server, the crash reports, REPORT A PLAYER), with the
    /// values they are made from, what tests/login_check.gd checks of their texts and what the port's own sections
    /// must say (and the guard that keeps Godot's matches between the phones out of the notice now that the port's
    /// match client is in: TheNoticeChangesWithTheMatchServer), the guest login's tree at two sizes and with the restore copy on,
    /// the music, the Terms of Use and Privacy Notice popups' trees at three sizes and the quit dialog's
    /// (LobbyDialogs.QuitPopup); and what tests/shots_login.gd's guest tour does on the screen: the links open the
    /// popups, OK, the X and back close them, back on the guest step asks before quitting, CANCEL and the X close
    /// that, QUIT quits; the touch targets' sizes, the logo's and the version's corners; the cut in, the fades, the
    /// key art's push-in and the log markers; and its checks of the screen laid out (on a live panel, at its three
    /// window sizes): on the screen, tall enough, apart. (Its screenshots wait for uwrun shot.) The profile step, the
    /// second half: LoginTests.Profile.cs.
    /// </summary>
    public partial class LoginTests
    {
        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeRestore restore;
        FakeClock clock;
        FakeFiles files;
        FakeSceneFlow flow;
        GameState game;

        /// <summary>DeviceRestore as the login sees it (IRestoreLink.Enabled: the build keeps a restore copy).</summary>
        sealed class FakeRestore : IRestoreLink, IRestoreNotice
        {
            public bool On;

            public bool Enabled() => On;
            public bool Busy() => false;
            public void BeginLookup(ICloudLink cloud) { }
            public GDict TakeCopy() => null;
            public void Apply(GDict fields, GDict profile, bool look = true) { }
            public void Settled(string id, GDict copy = null) { }
            public void Tick(double delta, ICloudLink cloud) { }
            public void Stop() { }
            public void Reset() { }
            public void Forget(ICloudLink cloud, Action<bool> done) { }
            public void SendOwed() { }
            public List<string> GoneIds() => new List<string>();
            public bool Notice { get; set; }         // (device_restore.gd notice: WELCOME BACK still to be said)
        }

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            restore = new FakeRestore();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            flow = new FakeSceneFlow();
            // Game: a new install's (no files: its profile writable, saved at the first save) whose player has a
            // name (make_ui.gd's _login_profile_of). LoadAll leaves a new install so, but reads the settings with
            // Godot's clampi (GMath: the core lane's round 4); AfterDeleteMyData gives a GameState whose files are
            // gone the same writable new install.
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            game.Profile = ProfileOf("NEO WOLF 7");
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IRestoreLink>(restore);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(flow);
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
        }

        [TearDown]
        public void DropTheServices()
        {
            GameMarks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Dictionary<string, object> golden;

        static Dictionary<string, object> L() => golden ??= OurLook.Of(Golden.Load("login.json"));

        static Login Make(Vector2 viewport)
        {
            var view = new Login();
            view.Ready(viewport);
            return view;
        }

        /// <summary>The canvas of the window a golden's key names ("1280x720", "privacy 1024x768"): make_ui.gd sizes
        /// the window, and Godot's stretch (canvas_items, expand over 1280 x 720) makes the canvas the screen gets
        /// (get_viewport_rect: 1280 x 960 for 1024 x 768), as UiRoot.CanvasSize does.</summary>
        static Vector2 CanvasOf(string key) => UiRoot.CanvasSize(SizeOf(key));

        static Vector2 SizeOf(string key)
        {
            var m = Regex.Match(key, @"(\d+)x(\d+)");
            Assert.That(m.Success, Is.True, key);
            return new Vector2(float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        }

        static string Joined(List<(string title, string text)> sections)
        {
            var sb = new StringBuilder();
            foreach (var s in sections)
                sb.Append(s.title).Append('\n').Append(s.text).Append('\n');
            return sb.ToString();
        }

        // ------------------------------------------------------------------ the constants and the texts

        [Test]
        public void TheConstantsAreLoginGds()
        {
            var c = Golden.Obj(L()["constants"]);
            Assert.That(L()["pin"], Is.EqualTo("19eeff1"));
            Assert.That(Login.GUEST_NOTE, Is.EqualTo((string)c["GUEST_NOTE"]));
            Assert.That(Login.GUEST_NOTE_BACK, Is.EqualTo((string)c["GUEST_NOTE_BACK"]));
            Assert.That(Login.NAME_HINT, Is.EqualTo((string)c["NAME_HINT"]));
            Assert.That(Login.NAME_EMPTY, Is.EqualTo((string)c["NAME_EMPTY"]));
            var crop = Golden.List(c["PORTRAIT_CROP"]);
            Assert.That(Login.PORTRAIT_CROP, Is.EqualTo(new Rect(Golden.F(crop[0]), Golden.F(crop[1]), Golden.F(crop[2]), Golden.F(crop[3]))));
            Assert.That(Login.COL_W, Is.EqualTo(Golden.F(c["COL_W"])));
            Assert.That(Login.BOX_H, Is.EqualTo(Golden.F(c["BOX_H"])));
            Vector2 V(string k) => new Vector2(Golden.F(Golden.List(c[k])[0]), Golden.F(Golden.List(c[k])[1]));
            Assert.That(Login.CARD, Is.EqualTo(V("CARD")));
            Assert.That(Login.TILE, Is.EqualTo(V("TILE")));
            Assert.That(Login.BANNER_TILE, Is.EqualTo(V("BANNER_TILE")));
        }

        [Test]
        public void TheNoticesFactsAreTheGames()
        {
            var ctx = Golden.Obj(L()["context"]);
            Assert.That(Cloud.RELAY_URL, Is.EqualTo((string)ctx["Cloud.RELAY_URL"]), "the relay the port talks to is Godot's");
            Assert.That(ServerApi.BASE_URL, Is.EqualTo((string)ctx["ServerApi.BASE_URL"]), "the server the port talks to is Godot's");
            // The login golden is the pin 19eeff1's, where the Godot game was 1.14.0. Owner decision (c), 17 Dec: this
            // game is the Godot game's 1.14.1 (the pin 2e3ed58). BuildInfo holds it and check_project.py holds it against
            // project.godot and export_presets.cfg; Goldens/Server/signing.json, made at 2e3ed58, has it as the version
            // name hello sends (ServerSigningTests). The login screen shows the version this app is installed with
            // (BuildInfo.Reported: TheVersionIsTheOneThisAppIsInstalledWith).
            Assert.That((string)ctx["application/config/version"], Is.EqualTo("1.14.0"), "the version at the login golden's pin");
            Assert.That(BuildInfo.Version, Is.EqualTo("1.14.1"), "the Godot game's version since owner decision (c)");
            Assert.That(Cloud.RELAY_KEEP_DAYS, Is.EqualTo(Golden.I(ctx["Cloud.RELAY_KEEP_DAYS"])), "cloud.gd RELAY_KEEP_DAYS (the notice reads the relay lane's)");
            Assert.That(Login.RESTORE_MAX_AGE_MS, Is.EqualTo((long)Golden.Num(ctx["DeviceRestore.MAX_AGE_MS"])), "device_restore.gd MAX_AGE_MS");
            Assert.That(Login.CHAT_HISTORY_MAX, Is.EqualTo(Golden.I(ctx["NetChat.HISTORY_MAX"])), "net_chat.gd HISTORY_MAX");
            var stun = new List<string>();
            foreach (var srv in Golden.List(ctx["NetDirect.STUN_SERVERS"]))
                stun.Add((string)Golden.List(srv)[0]);
            Assert.That(Login.STUN_HOSTS, Is.EqualTo(stun), "net_direct.gd STUN_SERVERS' hosts");
            // login_check: the relay's own retention is shorter than the games' ages (a card, a request)
            long card = (long)Golden.Num(ctx["Cloud.CARD_MAX_AGE_S"]), request = (long)Golden.Num(ctx["Cloud.REQUEST_MAX_AGE_S"]);
            Assert.That(Cloud.CARD_MAX_AGE_S, Is.EqualTo(card), "cloud.gd CARD_MAX_AGE_S");
            Assert.That(Cloud.REQUEST_MAX_AGE_S, Is.EqualTo(request), "cloud.gd REQUEST_MAX_AGE_S");
            Assert.That(Cloud.RELAY_KEEP_DAYS * 86400L, Is.LessThanOrEqualTo(Math.Min(Cloud.CARD_MAX_AGE_S, Cloud.REQUEST_MAX_AGE_S)));
        }

        static void AssertSections(List<(string title, string text)> port, object gold, string what)
        {
            var g = Golden.List(gold);
            Assert.That(port.Count, Is.EqualTo(g.Count), what + ": the sections");
            for (int i = 0; i < g.Count; i++)
            {
                var s = Golden.List(g[i]);
                Assert.That(port[i].title, Is.EqualTo((string)s[0]), what + " " + i + " title");
                Assert.That(port[i].text, Is.EqualTo((string)s[1]), what + " " + i + " (" + s[0] + ")");
            }
        }

        /// <summary>The port's Privacy Notice's sections, in order (owner decision (d), 17 Dec 2026: the port's online
        /// matches run on the match server; Login.PrivacySections, DRAFT FOR OWNER APPROVAL): Godot's but
        /// PRIVACY_LEFT_OUT, in Godot's order, with the port's own sections where they belong.</summary>
        static readonly string[] PRIVACY_TITLES =
        {
            "", "Stored only on this phone", "The game's relay", "The game's server: your account and coins",
            "The game's match server", "Chat and voice are end-to-end encrypted", "Voice chat", "Reporting a player",
            "Crash reports", "Play without internet", "What the game never does", "Remove everything",
        };

        /// <summary>Godot's sections the port's notice leaves out: what Godot's says of its matches between the phones
        /// (end to end; the direct connection and its STUN servers). The port's "Chat and voice are end-to-end
        /// encrypted" keeps what stays true of the first.</summary>
        static readonly string[] PRIVACY_LEFT_OUT = { "Matches, chat and voice are end-to-end encrypted", "Direct connection" };

        /// <summary>Godot's sections the port words its own way (each other one Godot has is word for word): the intro
        /// (the match server, the crash reports), what stays on the phone (no rejoin file; the crash reporter's), the
        /// relay (no QUICK MATCH search on it), the server (online matches and reports, a paid room's winner from the
        /// match server, when the phone asks it), PLAY WITHOUT INTERNET (what a JOIN sends, as main's login.gd says
        /// since its seeks carry no player ID: the 21 Dec LAN fixes; the pin's words tell only of HOST), what leaves the
        /// phone, and what stays on the server after DELETE MY DATA.</summary>
        static readonly string[] PRIVACY_REWORDED =
        {
            "", "Stored only on this phone", "The game's relay", "The game's server: your account and coins",
            "Play without internet", "What the game never does", "Remove everything",
        };

        /// <summary>The golden's [title, text] sections (login.json's privacy_sections or terms_sections).</summary>
        static List<(string title, string text)> SectionsOf(object gold)
        {
            var sections = new List<(string title, string text)>();
            foreach (var g in Golden.List(gold))
            {
                var s = Golden.List(g);
                sections.Add(((string)s[0], (string)s[1]));
            }
            return sections;
        }

        [Test]
        public void TheTermsAreLoginGdsWordForWordAndTheNoticeIsGodotsButWhereTheGameDoesOtherwise()
        {
            AssertSections(Login.TermsSections(), L()["terms_sections"], "terms_sections");
            var port = Login.PrivacySections();
            var titles = port.ConvertAll(s => s.title);
            Assert.That(titles, Is.EqualTo(PRIVACY_TITLES), "the notice's sections");
            var godot = SectionsOf(L()["privacy_sections"]);
            var godotTitles = godot.ConvertAll(s => s.title);
            foreach (var title in PRIVACY_LEFT_OUT)
                Assert.That(godotTitles, Does.Contain(title), "Godot's notice has \"" + title + "\"");
            foreach (var title in PRIVACY_REWORDED)
                Assert.That(godotTitles, Does.Contain(title), "Godot's notice has \"" + title + "\"");
            foreach (var (title, text) in godot)
            {
                int at = titles.IndexOf(title);
                if (Array.IndexOf(PRIVACY_LEFT_OUT, title) >= 0)
                {
                    Assert.That(at, Is.EqualTo(-1), "left out: \"" + title + "\"");
                    continue;
                }
                Assert.That(at, Is.GreaterThanOrEqualTo(0), "Godot's \"" + title + "\" is in the notice");
                if (Array.IndexOf(PRIVACY_REWORDED, title) >= 0)
                    Assert.That(port[at].text, Is.Not.EqualTo(text), "the port words \"" + title + "\" its own way");
                else
                    Assert.That(port[at].text, Is.EqualTo(text), "Godot's \"" + title + "\" word for word");
            }
            var kept = godotTitles.FindAll(t => Array.IndexOf(PRIVACY_LEFT_OUT, t) < 0);
            Assert.That(titles.FindAll(t => godotTitles.Contains(t)), Is.EqualTo(kept), "Godot's sections in Godot's order");
        }

        [Test]
        public void AHostIsTheURLsHostName()
        {
            Assert.That(Login.Host("wss://wa-relay.wolfarena.workers.dev/mqtt"), Is.EqualTo("wa-relay.wolfarena.workers.dev"));
            Assert.That(Login.Host("https://wa-api.wolfarena.workers.dev"), Is.EqualTo("wa-api.wolfarena.workers.dev"));
            Assert.That(Login.Host("https://local.test:8443/v1"), Is.EqualTo("local.test"), "without the port");
            Assert.That(Login.Host("no scheme"), Is.EqualTo(""), "Godot's get_slice of a missing slice");
        }

        /// <summary>
        /// tests/login_check.gd _check_texts, the parts about the texts themselves and the classes the port has:
        /// every network address written in the game's scripts (the port's runtime scripts: a URL literal; the
        /// Editor's tools ship nothing) is named; what leaves the phone; the relay's retention; the phrases the
        /// notice must keep; the server's host and what its hello carries; the Terms of Use's coins and diamonds
        /// and the words they never use; no web links. What it checks of Godot's matches between the phones (end to
        /// end, the direct connection and its STUN servers) is not this game's: TheNoticeChangesWithTheMatchServer keeps
        /// those words out, and this test checks what the port's own sections say instead (owner decision (d): the
        /// match server, chat and voice on the relay, REPORT A PLAYER, the crash reports; their numbers read from the
        /// classes that hold them). (Its checks of the player card, the room card, the lobby
        /// announce, the relay's login, the LAN beacon, the relay's KEEP_MAX, a release build's relay URL and
        /// Cloud.forget_me read classes of other lanes: they come with those classes.)
        /// </summary>
        [Test]
        public void TheTextsSayWhatLoginCheckChecks()
        {
            string notice = Joined(Login.PrivacySections());
            // every network address the game's own scripts connect to is named
            var hosts = ScriptHosts();
            Assert.That(hosts, Does.Contain(Login.Host(Cloud.RELAY_URL)).And.Contain(Login.Host(ServerApi.BASE_URL)),
                "the scan of the scripts finds the relay's and the server's addresses (" + string.Join(", ", hosts) + ")");
            foreach (var host in hosts)
                Assert.That(notice, Does.Contain(host), "the Privacy Notice names " + host + ", an address the game connects to");
            foreach (var gone in new[] { "public message relay", "public relay", "broker", "backup relay" })
                Assert.That(notice.IndexOf(gone, StringComparison.OrdinalIgnoreCase), Is.EqualTo(-1), "the Privacy Notice no longer speaks of a " + gone);
            int from = notice.IndexOf("Apart from", StringComparison.Ordinal);
            int to = notice.IndexOf("nothing leaves your phone", StringComparison.Ordinal);
            Assert.That(from >= 0 && to > from, Is.True, "the Privacy Notice says what leaves the phone");
            string leaves = notice.Substring(from, to - from);
            Assert.That(leaves, Does.Contain("relay").And.Contain("server").And.Contain("your own network"), leaves);
            Assert.That(leaves, Does.Not.Contain("payment service"), leaves);
            Assert.That(leaves, Does.Contain("match server").And.Contain("crash report service"), leaves);
            // the port's own sections (owner decision (d)), with the numbers the game's classes hold
            foreach (var what in new[]
            {
                "Every online match is played on the game's own match server", "your phone sends only what you do",
                "so matches are not end-to-end encrypted, but nobody else can read them",
                GStr.Format("a pass that works for %d minutes, which your phone keeps only in memory",
                    (long)(WolfArena.Net.Protocol.Match.MatchProtocol.TicketMaxLifeS / 60)),
                "The other players of the match see your name, outfit and team",
                "The game's server keeps that result with your player ID", "(1 day, then 7 days, then for good)",
                "they never go through the match server", "no other chat line ever reaches the game's server",
                GStr.Format("carries that player's last %d lines", (long)ReportRules.LINES_MAX),
                GStr.Format("the words you add (up to %d characters)", (long)ReportRules.WORDS_MAX),
                "the reported player is never told who reported them", "The server keeps a report 90 days",
                "MY REPORTS (Settings, ONLINE) shows your reports of the last 30 days",
                "Unless you turn " + GStr.ToUpper(SettingsCrash.TITLE) + " off (Settings, ONLINE)",
                "It has no player ID, name, device ID, chat or location",
                GStr.Format("at most %d reports a day", (long)DiagQueue.MADE_DAY_MAX),
                GStr.Format("send within %d days", DiagQueue.AGE_MAX_MS / (24 * 3600 * 1000L)),
                "Turning SEND CRASH REPORTS off deletes the reports waiting to be sent",
                "the game's server keeps the results of your online matches",
                "apart from your online matches and reports (below), keeps nothing else about you",
                "while you search for or play an online match", "the winner the match server reported",
                "the reports it sent or got stay on the server too",
            })
                Assert.That(notice, Does.Contain(what), "the Privacy Notice says: " + what);
            // what Godot's says that this game does not do: the relay's QUICK MATCH search, the rejoin file, the phones'
            // votes on a paid room
            foreach (var gone in new[] { "the IDs of the other players it saw searching", "rejoin", "the winner their phone reported" })
                Assert.That(notice, Does.Not.Contain(gone), "the Privacy Notice no longer says: " + gone);
            Assert.That(notice, Does.Contain(GStr.Format("for a limited time (it deletes each once it is %d days old)", Cloud.RELAY_KEEP_DAYS)));
            Assert.That(notice, Does.Contain(GStr.Format("it deletes by itself once it is %d days old, your player card included", Cloud.RELAY_KEEP_DAYS)));
            foreach (var what in new[]
            {
                "random player ID, name, outfit and public key", "name card (profile picture, banner and signature line) and level",
                "the time you were last online", "whether you are in a match right now (only that, nothing about the match)", "match history", "blocked and muted players", "end-to-end encrypted",
                "career summary (matches, wins, kills, K/D and headshot rate) unless you turn SHOW MY CAREER off",
                GStr.Format("last %d chat messages with each friend", (long)Login.CHAT_HISTORY_MAX), "only your friend's phone can read it",
                "keeps your last unread message", "never a blocked player", "sent only while you speak", "never stored",
                "no microphone unless you turn MIC on",
                "No password, no e-mail address or phone number, no ads, no analytics",
                "Uninstall the game, or clear its data", "The relay only passes messages on", "for a limited time",
                "friend requests and their answers until the other phone takes them", "your last unread chat message to each friend",
                "signed in with your player ID", "it does not store it", "all run on Cloudflare",   // Godot's "both": the port names the match server and the crash report service too
                "these games never leave the local network", "your name, outfit, player ID and public key", "pairing code",
                "nobody joins without the pairing code your screen shows and your ACCEPT, which shows you the name and tag of the phone that asks",
                "While you JOIN, your phone asks that network who is hosting with a random number made for each search, never your player ID",
                "only to the game you pick, when you type its code",
                "never to know where you are", "DELETE MY DATA (Settings, ACCOUNT) deletes everything the game keeps on this phone",
                "asks the relay to delete your player card", "the last chat message to and from each friend",
                "A custom room you create is PUBLIC unless you switch its ROOM TYPE to PRIVATE",
                "while a public room is open, every player online can see its name, your name and player ID, its room ID",
                "whether it has a password (never the password)", "which version of the room messages your game uses", "a private room is never listed",
                "your player ID, name and public key and which version of the game you play", "your coins and their history",
                "your paid challenge entries and their results", "internet (IP) address only for abuse limits",
                "keeps nothing else about you", "A paid room is always public", "PAID CHALLENGE INVITES",
                "never sends it anywhere", "From the game's server, DELETE MY DATA deletes only the restore copy",
                "so your progress does not come back on this phone", "so the game reinstalled on the same phone brings your progress back",
                "with the player ID that made it (never the key behind it)", "only its recovery code, if you saved it, moves its coins",
                "and only this phone can find and open it", "for its restore copy", "the game never sees your bank details",
                "When you ask for a withdrawal of your winnings, it keeps that request with the UPI ID you give for it",
                "at no other time does it have a UPI ID of yours",
            })
                Assert.That(notice, Does.Contain(what), "the Privacy Notice says: " + what);
            // the game's server: the notice names its host, and its hello carries what the notice lists
            Assert.That(notice, Does.Contain("own server (" + Login.Host(ServerApi.BASE_URL) + ")"));
            var hello = ServerApi.HelloBodyFor(null, "").Keys();
            hello.Sort(StringComparer.Ordinal);
            Assert.That(hello, Is.EqualTo(new[] { "name", "pk", "ver" }), "the server's hello carries what the notice lists");
            // PLAY WITHOUT INTERNET: a HOST's beacon carries what the notice lists, a JOIN's seek a random number and no
            // player ID (the 21 Dec LAN fixes; login_check.gd's check of the two on main)
            var lan = new Lan(null, clock, files, game, null, log, null);
            var beacon = lan.Beacon().Keys();
            beacon.Sort(StringComparer.Ordinal);
            Assert.That(beacon, Is.EqualTo(new[] { "bundle", "caps", "id", "lw", "name", "nonce", "pk", "port", "t", "v" }),
                "the beacon: name, outfit, player ID, public key and which version of the game (and how to reach the game)");
            var seek = lan.SeekMsg().Keys();
            seek.Sort(StringComparer.Ordinal);
            Assert.That(seek, Is.EqualTo(new[] { "lw", "n", "t", "v" }),
                "the seek: the search's random number and which version of the game, never the player ID");
            // (The two say which version of the game the phone has since they tell UPDATE NEEDED. The page is not shown yet;
            // with the page the notice must say so, in main's login.gd's words: Tools/ported_from/gap_lan_page.txt, THE
            // PRIVACY NOTICE.)
            string local = Login.PrivacySections().Find(s => s.title == "Play without internet").text;
            if (LobbyRules.LAN_SHOWN)
                Assert.That(local, Does.Contain("your name, outfit, player ID, public key and which version of the game you play so they can find you")
                    .And.Contain("a random number made for each search and which version of the game you play, never your player ID"));
            // the Terms of Use
            string terms = Joined(Login.TermsSections());
            foreach (var what in new[]
            {
                "shooter for phones", "Play fair", "Keep chat decent", "does not insult", "goes through the game's own server",
                "provided as is", "can change with an update",
                "bought with UPI", "server holds your fee", "prize is paid in DIAMONDS", "every fee comes back to the wallet it came from",
                "Only diamonds can be withdrawn", "checks and pays by hand", "gives the diamonds back, with the reason",
                "cannot be sold, traded or passed to another player", "adults (18+)", "coins and diamonds on the game's server",
                "DELETE MY DATA",
            })
                Assert.That(terms, Does.Contain(what), "the Terms of Use say: " + what);
            string lower = terms.ToLowerInvariant();
            foreach (var word in new[]
            {
                "nothing to buy", "message relays", " law", "legal", "jurisdiction", "court", "gambl", "betting", "warning",
                "safety", "security", "support", "contact", "e-mail", "email", "phone number", "owner", "no money value", "cashed out",
            })
                Assert.That(lower, Does.Not.Contain(word), "the Terms of Use do not say \"" + word + "\"");
            Assert.That(notice + terms, Does.Not.Contain("http").And.Not.Contain("www."), "the documents carry no web links");
        }

        /// <summary>login_check _script_hosts for the port: the hosts of the URL literals ("ws://", "wss://", "http://",
        /// "https://") in the game's runtime scripts (Scripts/, without the Editor's tools), but DeadHosts'.</summary>
        static List<string> ScriptHosts()
        {
            var re = new Regex("\"(?:wss?|https?)://([^/\"]+)");
            string root = Path.Combine(Application.dataPath, "WolfArena", "Scripts");
            string editor = Path.Combine(root, "Editor") + Path.DirectorySeparatorChar;
            var hosts = new List<string>();
            foreach (var file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (file.StartsWith(editor, StringComparison.Ordinal))
                    continue;
                foreach (Match m in re.Matches(File.ReadAllText(file)))
                {
                    string host = m.Groups[1].Value;
                    int colon = host.IndexOf(':');
                    if (colon >= 0)
                        host = host.Substring(0, colon);
                    if (!hosts.Contains(host) && Array.IndexOf(DeadHosts, host) < 0)
                        hosts.Add(host);
                }
            }
            return hosts;
        }

        /// <summary>[The port's own.] The hosts of the dead addresses (ServerConfig.DeadUrl, RelayConfig.DeadUrl):
        /// this machine's own, which a run that is not a player build talks to without LW_SERVER_URL / LW_MQTT_URL (the
        /// owner's rule: local tests never touch the live servers). A phone's build never asks them, and nothing
        /// leaves a machine for them: no address of the Privacy Notice.</summary>
        static readonly string[] DeadHosts = { Login.Host(ServerConfig.DeadUrl), Login.Host(RelayConfig.DeadUrl) };

        // ------------------------------------------------------------------ the notice and the match server

        /// <summary>The match server's path (design/MATCH_SERVER.txt: wss://&lt;host&gt;/v1/match/&lt;room&gt;; the unet
        /// lane's MatchSocket.MatchPath).</summary>
        const string MATCH_PATH = "/v1/match/";

        /// <summary>The match client's classes (the unet lane's: MatchSocket, the socket to the match room; MatchSession,
        /// one online match in the engine's loop).</summary>
        static readonly string[] MATCH_CLASSES = { "MatchSocket", "MatchSession" };

        /// <summary>What Godot's Privacy Notice says of the matches between the phones that is not true once the match
        /// server runs them (OWNER_2240_SERVER; MATCH_SERVER.txt "WHY AND WHAT": the referee reads every match, so match
        /// data is no longer end-to-end between the phones; NetDirect, its STUN servers and the direct connection are
        /// not ported): its matches' section and the direct connection (its section, its switch, "the direct connection
        /// above"), its STUN servers and their hosts. Chat and voice stay end-to-end: those words are not here.</summary>
        static readonly string[] PEER_TO_PEER = { "Matches, chat and voice are end-to-end encrypted", "Everything sent during an online match", "direct connection", "STUN" };

        /// <summary>The PEER_TO_PEER words (and STUN hosts) `notice` has, in that order.</summary>
        static List<string> PeerToPeerWords(string notice)
        {
            var found = new List<string>();
            foreach (var w in PEER_TO_PEER)
                if (notice.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)
                    found.Add(w);
            foreach (var host in Login.STUN_HOSTS)
                if (notice.IndexOf(host, StringComparison.OrdinalIgnoreCase) >= 0)
                    found.Add(host);
            return found;
        }

        /// <summary>The port's match client, wherever it sits: the runtime scripts that name the match server's path
        /// (MatchPathIn) and the game's classes named as its classes (MatchClassesIn; the test assemblies and the
        /// Editor's are not the game). Empty while the port has no online matches of its own.</summary>
        static List<string> MatchClient()
        {
            var found = MatchPathIn(Path.Combine(Application.dataPath, "WolfArena", "Scripts"));
            var types = new List<Type>();
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n = asm.GetName().Name;
                if (!n.StartsWith("WolfArena.", StringComparison.Ordinal) || n.EndsWith(".Tests", StringComparison.Ordinal) || n == "WolfArena.Editor")
                    continue;
                try
                {
                    types.AddRange(asm.GetTypes());
                }
                catch (System.Reflection.ReflectionTypeLoadException e)
                {
                    foreach (var t in e.Types)
                        if (t != null)
                            types.Add(t);
                }
            }
            found.AddRange(MatchClassesIn(types));
            return found;
        }

        /// <summary>The runtime scripts under `scripts` (not the Editor's tools) that name MATCH_PATH, as paths under
        /// it, in order.</summary>
        static List<string> MatchPathIn(string scripts)
        {
            string editor = Path.Combine(scripts, "Editor") + Path.DirectorySeparatorChar;
            var found = new List<string>();
            foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                if (file.StartsWith(editor, StringComparison.Ordinal))
                    continue;
                if (File.ReadAllText(file).IndexOf(MATCH_PATH, StringComparison.Ordinal) >= 0)
                    found.Add(file.Substring(scripts.Length + 1).Replace('\\', '/'));
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        /// <summary>The full names of `types` named as the match client's classes, in order.</summary>
        static List<string> MatchClassesIn(IEnumerable<Type> types)
        {
            var found = new List<string>();
            foreach (var t in types)
                if (Array.IndexOf(MATCH_CLASSES, t.Name) >= 0)
                    found.Add(t.FullName);
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        /// <summary>
        /// The guard on the Privacy Notice's matches. Godot's notice says every match is end-to-end encrypted between
        /// the phones and describes the direct connection (STUN, the phones' addresses swapped). The port's online
        /// matches run on the match server instead (the owner's referee, OWNER_2240_SERVER), which reads them, and it
        /// has no direct connection. ScriptHosts cannot see that change: the match server's address comes at run time
        /// (the seat's url from wa-api), so no new host appears in the scripts. So with the match client in
        /// (MatchClient), the notice says none of PEER_TO_PEER and has the match server's section (owner decision (d),
        /// 17 Dec 2026: Login.PrivacySections; its words are a DRAFT FOR OWNER APPROVAL, approved before a build with
        /// online matches ships: the release steps, PLAN 10; Tools/ported_from/ui.txt, login.gd). The notice speaks of
        /// the match server whatever the branch has, so a branch without the match client fails here too.
        /// </summary>
        [Test]
        public void TheNoticeChangesWithTheMatchServer()
        {
            var client = MatchClient();
            string notice = Joined(Login.PrivacySections());
            Assert.That(client, Is.Not.Empty, "the notice speaks of the match server: the port's match client is in");
            var stale = PeerToPeerWords(notice);
            Assert.That(stale, Is.Empty,
                "the match client is in (" + string.Join(", ", client) + "): online matches run on the match server, which reads "
                + "them, and there is no direct connection, but the Privacy Notice still says: " + string.Join(" | ", stale));
            Assert.That(notice, Does.Contain("The game's match server\n"), "the notice has the match server's section");
            Assert.That(notice, Does.Contain("it reads the whole match, so matches are not end-to-end encrypted"),
                "and says that the match server reads the matches");
        }

        /// <summary>[sp-secure] The match server's section says what a release build's ticket asks carry exactly while
        /// they carry it: the integrity report's words (IntegrityReport.NOTICE, right after what an ask sends) while its
        /// switch is on, none while it is off (IntegrityReport.SEND_SIGNALS: off until the owner approves those words
        /// with the notice). Tests/Server/IntegritySignalsTests.cs holds the words to the report.</summary>
        [Test]
        public void TheNoticeSaysWhatATicketAskCarriesExactlyWhileItCarriesIt()
        {
            string MatchSection() => Login.PrivacySections().Find(s => s.title == "The game's match server").text;
            Assert.That(IntegrityReport.SendingOn(), Is.False, "the switch is off: no ask carries the report");
            Assert.That(MatchSection(), Does.Contain("your group's player IDs. The server answers with a place"));
            Assert.That(MatchSection(), Does.Not.Contain("a few checks of the phone"));
            IntegrityReport.SendAsked = true;
            try
            {
                Assert.That(MatchSection(), Does.Contain("your group's player IDs. " + IntegrityReport.NOTICE + " The server answers with a place"));
            }
            finally
            {
                IntegrityReport.SendAsked = false;
            }
            Assert.That(MatchSection(), Does.Not.Contain(IntegrityReport.NOTICE));
        }

        sealed class MatchSocket { }

        /// <summary>The guard's own parts: its scan finds the match server's path in a runtime script (not in the
        /// Editor's tools), its class check the match client's classes, and its words Godot's notice's matches between
        /// the phones, every one of them in Godot's (login.json's privacy_sections), not what stays true (chat and voice
        /// end to end).</summary>
        [Test]
        public void TheGuardSeesTheMatchClient()
        {
            string root = Path.Combine(Path.GetTempPath(), "wa-ui-guard-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "Net.Protocol", "Match"));
                Directory.CreateDirectory(Path.Combine(root, "Editor"));
                File.WriteAllText(Path.Combine(root, "Net.Protocol", "Match", "MatchSocket.cs"), "public const string MatchPath = \"/v1/match/\";");
                File.WriteAllText(Path.Combine(root, "Editor", "Tool.cs"), "// wss://host/v1/match/room");
                File.WriteAllText(Path.Combine(root, "Other.cs"), "// the relay: wss://host/mqtt");
                Assert.That(MatchPathIn(root), Is.EqualTo(new[] { "Net.Protocol/Match/MatchSocket.cs" }), "the runtime script that names it");
                File.Delete(Path.Combine(root, "Net.Protocol", "Match", "MatchSocket.cs"));
                Assert.That(MatchPathIn(root), Is.Empty, "the Editor's tools are not the game");
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
            Assert.That(MatchClassesIn(new[] { typeof(MatchSocket), typeof(Login), typeof(Cloud) }), Is.EqualTo(new[] { typeof(MatchSocket).FullName }));
            var every = new List<string>(PEER_TO_PEER);
            every.AddRange(Login.STUN_HOSTS);
            Assert.That(PeerToPeerWords(Joined(SectionsOf(L()["privacy_sections"]))), Is.EqualTo(every), "Godot's notice has every one");
            Assert.That(PeerToPeerWords("Chat and voice are end-to-end encrypted. Matches run on the game's match server."), Is.Empty,
                "what stays true is not flagged");
            Assert.That(PeerToPeerWords("turn DIRECT CONNECTION off"), Is.EqualTo(new[] { "direct connection" }));
        }

        // ------------------------------------------------------------------ the trees

        static readonly HashSet<string> CUTOUT = new HashSet<string>(StringComparer.Ordinal) { "VersionCorner" };

        /// <summary>The screen's root (scenes/login.tscn's Control, full rect, grow both) and everything on it.</summary>
        static void AssertScreen(Login view, Dictionary<string, object> g, string what)
        {
            Assert.That((string)g["class"], Is.EqualTo("Control"), what);
            if (g.TryGetValue("name", out var nm))
                Assert.That(view.name, Is.EqualTo((string)nm), what + " name");
            Assert.That(view.name, Is.EqualTo("Login"));
            var props = Golden.Obj(g["props"]);
            ScreenTree.AssertPlace(view, props, what);
            Assert.That(UiLayout.GetMouseFilter(view), Is.EqualTo(UiLayout.MOUSE_FILTER_STOP), what + ": mouse_filter STOP");
            var kids = Golden.List(g["children"]);
            Assert.That(view.childCount, Is.EqualTo(kids.Count), what + " children");
            for (int i = 0; i < kids.Count; i++)
                ScreenTree.AssertNode(view[i], Golden.Obj(kids[i]), what + " > " + i, CUTOUT);
        }

        [TestCase("1280x720", false)]
        [TestCase("1560x720", false)]
        [TestCase("1280x720, restore on", true)]
        public void TheGuestLoginIsLoginGds(string key, bool restoreOn)
        {
            restore.On = restoreOn;
            var view = Make(CanvasOf(key));
            AssertScreen(view, WithThePortsVersion(WithThePortsGuestGlyph(Golden.Obj(Golden.Obj(L()["guest"])[key]), key), key), key);
            Assert.That(view.Q<Label>("GuestNote").text, Is.EqualTo(restoreOn ? Login.GUEST_NOTE_BACK : Login.GUEST_NOTE));
            var music = Golden.List(Golden.Obj(L()["music"])[key]);
            Assert.That(audio.Music, Is.EqualTo(new List<(string, double)> { ((string)music[0], Golden.Num(music[1])) }),
                "Audio.play_music(\"lobby_music\", -4.0)");
            Assert.That(audio.Played, Is.Empty, "no sound");
        }

        /// <summary>The consent line reads as one sentence: its words keep the space at their end, so a link starts a space
        /// after the word before it (Godot's Label is as wide as its whole text, spaces included).</summary>
        [Test]
        public void TheConsentLineKeepsTheSpaceBeforeEachLink()
        {
            using var window = new GodotWindow(fonts);
            var consent = window.Show(Make(CanvasOf("1280x720"))).Q("Consent");
            string line = "";
            foreach (VisualElement part in consent.Children())
                line += ((TextElement)part).text;
            Assert.That(line, Is.EqualTo("By playing you accept the Terms of Use and the Privacy Notice"));
            Assert.That(consent.childCount, Is.EqualTo(4));
            float space = UiKit.StringWidth("semi", " ", 18);
            Assert.That(space, Is.GreaterThan(3f));
            for (int i = 0; i < 4; i += 2)
            {
                var words = (Label)consent[i];
                float upToTheSpace = UiKit.StringWidth("semi", words.text.Substring(0, words.text.Length - 1), 18);
                Assert.That(words.layout.width, Is.EqualTo(upToTheSpace + space).Within(1f), words.text);
                Assert.That(consent[i + 1].layout.xMin, Is.EqualTo(words.layout.xMax).Within(0.6f), "the link right after it");
            }
        }

        /// <summary>
        /// The golden screen with PLAY AS GUEST's glyph and caption where the port puts them. _guest_button centres
        /// the glyph and the caption as one from the caption's width, and each engine measures that in its own text
        /// layout: Godot rounds each glyph's advance to a whole pixel at sizes over 20 and kerns (165 px for PLAY AS
        /// GUEST in heavy 36), UI Toolkit lays the caption out unrounded (UiKit.StringWidth): the port's own width
        /// centres what it draws, and its glyph is within a pixel of Godot's.
        /// </summary>
        static Dictionary<string, object> WithThePortsGuestGlyph(Dictionary<string, object> screen, string what)
        {
            var copy = (Dictionary<string, object>)Copy(screen);
            var button = Find(copy, "GuestButton");
            Assert.That(button, Is.Not.Null, what + ": Godot's GuestButton");
            var kids = Golden.List(button["children"]);
            Assert.That(kids.Count, Is.EqualTo(2), what + ": the caption and the glyph");
            var caption = Golden.Obj(Golden.Obj(kids[0])["props"]);
            var glyph = Golden.Obj(Golden.Obj(kids[1])["props"]);
            float godotX0 = Golden.F(glyph["offset_left"]);
            Assert.That(Golden.F(glyph["offset_right"]), Is.EqualTo(godotX0 + 46f), what + ": Godot's glyph, 46 px");
            Assert.That(Golden.F(caption["offset_left"]), Is.EqualTo(godotX0 + 60f), what + ": Godot's caption 14 px after the glyph");
            float x0 = Login.GuestGlyphX(UiKit.StringWidth("heavy", "PLAY AS GUEST", 36));
            Assert.That(Math.Abs(x0 - godotX0), Is.LessThanOrEqualTo(1f), what + ": the guest glyph within a pixel of Godot's (" + x0 + ")");
            glyph["offset_left"] = (double)x0;
            glyph["offset_right"] = (double)(x0 + 46f);
            caption["offset_left"] = (double)(x0 + 60f);
            return copy;
        }

        /// <summary>The golden screen with the version this game is. The login golden is the pin 19eeff1's, where the
        /// Godot game was 1.14.0: its Version label says "v1.14.0". Owner decision (c), 17 Dec 2026: this game is the
        /// Godot game's 1.14.1 (BuildInfo.Version: TheNoticesFactsAreTheGames), and the label shows the version this app is
        /// installed with (BuildInfo.Reported: TheVersionIsTheOneThisAppIsInstalledWith) as _build_guest shows Godot's ("v"
        /// and the version).</summary>
        static Dictionary<string, object> WithThePortsVersion(Dictionary<string, object> screen, string what)
        {
            var copy = (Dictionary<string, object>)Copy(screen);
            var version = Find(copy, "Version");
            Assert.That(version, Is.Not.Null, what + ": Godot's Version label");
            var props = Golden.Obj(version["props"]);
            string pinned = (string)Golden.Obj(L()["context"])["application/config/version"];
            Assert.That((string)props["text"], Is.EqualTo("v" + pinned), what + ": Godot's label, \"v\" and the version at the pin");
            props["text"] = "v" + BuildInfo.Reported;
            return copy;
        }

        static object Copy(object o)
        {
            switch (o)
            {
                case Dictionary<string, object> d:
                    var nd = new Dictionary<string, object>(d.Count, StringComparer.Ordinal);
                    foreach (var pair in d)
                        nd[pair.Key] = Copy(pair.Value);
                    return nd;
                case List<object> l:
                    var nl = new List<object>(l.Count);
                    foreach (var x in l)
                        nl.Add(Copy(x));
                    return nl;
                default:
                    return o;
            }
        }

        static Dictionary<string, object> Find(Dictionary<string, object> node, string nodeName)
        {
            if (node.TryGetValue("name", out var n) && (string)n == nodeName)
                return node;
            if (node.TryGetValue("children", out var ch))
                foreach (var c in Golden.List(ch))
                {
                    var found = Find(Golden.Obj(c), nodeName);
                    if (found != null)
                        return found;
                }
            return null;
        }

        [Test]
        public void WithoutADeviceRestoreTheNoteSaysGuestProgressStaysOnThePhone()
        {
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            var view = Make(new Vector2(1280f, 720f));
            Assert.That(view.Q<Label>("GuestNote").text, Is.EqualTo(Login.GUEST_NOTE));
        }

        [TestCase("privacy 1280x720")]
        [TestCase("terms 1280x720")]
        [TestCase("privacy 1024x768")]
        [TestCase("terms 1560x720")]
        public void TheTermsOfUseAndThePrivacyNoticeAreLoginGds(string key)
        {
            var view = Make(CanvasOf(key));
            var link = view.Q<UiButton>(key.StartsWith("privacy", StringComparison.Ordinal) ? "PrivacyLink" : "TermsLink");
            audio.Played.Clear();
            link.EmitPressed();
            Assert.That(audio.Played, Is.EqualTo(new List<(string, double)> { ("ui_click", -4.0) }), "a link's tap: ui_click");
            var d = Golden.Obj(Golden.Obj(L()["docs"])[key]);
            if (key.StartsWith("privacy", StringComparison.Ordinal))
            {
                d = (Dictionary<string, object>)Copy(d);
                d["modal"] = WithThePortsNotice(Golden.Obj(d["modal"]), key);
            }
            AssertModal(view, d, key);
            Assert.That(view.Modal.Q<UiScroll>("DocScroll"), Is.Not.Null);
        }

        /// <summary>A golden tree that shows Godot's Privacy Notice in a DocScroll (the login's popup, the settings'
        /// sheet over the panel: _open_doc's loop and the settings' open_doc's) with the port's sections there instead
        /// (owner decision (d): Login.PrivacySections), each made from the golden's own nodes as Godot makes them (the
        /// untitled intro's dim label; a titled one's spacer, header and label), their texts the port's. Made from the
        /// sections the golden shows it is the golden again: the rewrite changes the texts and nothing else.</summary>
        internal static Dictionary<string, object> WithThePortsNotice(Dictionary<string, object> tree, string what)
        {
            var shown = ShownSections(Column(tree, what), what);
            Assert.That(Same(WithSections(tree, shown, what), tree), Is.True, what + ": the golden's own sections give it back");
            return WithSections(tree, Login.PrivacySections(), what);
        }

        /// <summary>The text column of the tree's DocScroll (its first child), in the tree itself.</summary>
        static Dictionary<string, object> Column(Dictionary<string, object> tree, string what)
        {
            var scroll = Find(tree, "DocScroll");
            Assert.That(scroll, Is.Not.Null, what + ": Godot's DocScroll");
            return Golden.Obj(Golden.List(scroll["children"])[0]);
        }

        /// <summary>The [title, text] sections a DocScroll's column shows: the intro's label, then a spacer, a header and
        /// a label each (the titles as the headers show them, in capitals).</summary>
        static List<(string title, string text)> ShownSections(Dictionary<string, object> column, string what)
        {
            var kids = Golden.List(column["children"]);
            Assert.That(kids.Count >= 4 && (kids.Count - 1) % 3 == 0, Is.True, what + ": the intro, then a spacer, a header and a label a section");
            string TextOf(object node) => (string)Golden.Obj(Golden.Obj(node)["props"])["text"];
            var shown = new List<(string title, string text)> { ("", TextOf(kids[0])) };
            for (int i = 1; i < kids.Count; i += 3)
                shown.Add((TextOf(Golden.List(Golden.Obj(kids[i + 1])["children"])[1]), TextOf(kids[i + 2])));
            return shown;
        }

        static Dictionary<string, object> WithSections(Dictionary<string, object> tree, List<(string title, string text)> sections, string what)
        {
            var copy = (Dictionary<string, object>)Copy(tree);
            var column = Column(copy, what);
            var kids = Golden.List(column["children"]);
            Dictionary<string, object> intro = Golden.Obj(kids[0]), spacer = Golden.Obj(kids[1]),
                header = Golden.Obj(kids[2]), label = Golden.Obj(kids[3]);
            var made = new List<object>();
            foreach (var (title, text) in sections)
            {
                if (title == "")
                {
                    made.Add(WithText(intro, text));
                    continue;
                }
                made.Add(Copy(spacer));
                var h = (Dictionary<string, object>)Copy(header);
                var hk = Golden.List(h["children"]);
                hk[1] = WithText(Golden.Obj(hk[1]), GStr.ToUpper(title));
                made.Add(h);
                made.Add(WithText(label, text));
            }
            column["children"] = made;
            return copy;
        }

        static Dictionary<string, object> WithText(Dictionary<string, object> node, string text)
        {
            var c = (Dictionary<string, object>)Copy(node);
            Golden.Obj(c["props"])["text"] = text;
            return c;
        }

        /// <summary>Whether two golden values are the same, all the way down.</summary>
        static bool Same(object a, object b)
        {
            switch (a)
            {
                case Dictionary<string, object> da:
                    if (!(b is Dictionary<string, object> db) || da.Count != db.Count)
                        return false;
                    foreach (var pair in da)
                        if (!db.TryGetValue(pair.Key, out var v) || !Same(pair.Value, v))
                            return false;
                    return true;
                case List<object> la:
                    if (!(b is List<object> lb) || la.Count != lb.Count)
                        return false;
                    for (int i = 0; i < la.Count; i++)
                        if (!Same(la[i], lb[i]))
                            return false;
                    return true;
                default:
                    return Equals(a, b);
            }
        }

        [Test]
        public void TheQuitDialogIsLobbyDialogsQuitPopup()
        {
            var view = Make(new Vector2(1280f, 720f));
            view.GoBack();
            AssertModal(view, Golden.Obj(L()["quit"]), "quit");
            Assert.That(view.Modal.name, Is.EqualTo("QuitDialog"));
        }

        static void AssertModal(Login view, Dictionary<string, object> d, string what)
        {
            Assert.That(view.Modal, Is.Not.Null, what + ": a popup is open");
            Assert.That(view.childCount, Is.EqualTo(Golden.I(d["children"])), what + ": the screen's children");
            Assert.That(view.IndexOf(view.Modal), Is.EqualTo(Golden.I(d["index"])), what + ": the popup's place");
            Assert.That((bool)d["fade_last"], Is.True);
            Assert.That(view[view.childCount - 1], Is.SameAs(view.Fade), what + ": the Fade stays over everything (move_child(_fade, -1))");
            ScreenTree.AssertNode(view.Modal, Golden.Obj(d["modal"]), what);
        }

        // ------------------------------------------------------------------ what the screen does (shots_login's guest tour)

        static UiButton Button(VisualElement root, string nodeName)
        {
            var b = root.Q<UiButton>(nodeName);
            Assert.That(b, Is.Not.Null, nodeName);
            return b;
        }

        [Test]
        public void TheLinksOpenThePopupsAndOkTheXAndBackCloseThem()
        {
            var view = Make(new Vector2(1280f, 720f));
            Button(view, "PrivacyLink").EmitPressed();
            var privacy = view.Modal;
            Assert.That(privacy.name, Is.EqualTo("Modal"));
            string text = string.Join("\n", Texts(privacy));
            Assert.That(text, Does.Contain(Login.Host(Cloud.RELAY_URL)).And.Contain(Login.Host(ServerApi.BASE_URL)),
                "the Privacy Notice names the relay and the server");
            Assert.That(privacy.Q<Label>("Title").text, Is.EqualTo("PRIVACY NOTICE"));
            audio.Played.Clear();
            Button(privacy, "ModalOk").EmitPressed();
            Assert.That(view.Modal, Is.Null, "OK closes it");
            Assert.That(privacy.parent, Is.Null, "gone from the screen");
            Assert.That(audio.Played, Is.EqualTo(new List<(string, double)> { ("ui_click", -4.0) }));

            Button(view, "TermsLink").EmitPressed();
            var terms = view.Modal;
            Assert.That(terms.Q<Label>("Title").text, Is.EqualTo("TERMS OF USE"));
            audio.Played.Clear();
            Button(terms, "Close").EmitPressed();
            Assert.That(view.Modal, Is.Null, "the X closes it");
            Assert.That(terms.parent, Is.Null);
            Assert.That(audio.Played, Is.EqualTo(new List<(string, double)> { ("ui_back", -4.0) }));

            Button(view, "TermsLink").EmitPressed();
            terms = view.Modal;
            view.GoBack();
            Assert.That(view.Modal, Is.Null, "back closes it");
            Assert.That(terms.parent, Is.Null);
            Assert.That(view.childCount, Is.EqualTo(5), "the screen as it was");
            Assert.That(view[4], Is.SameAs(view.Fade));
        }

        [Test]
        public void APopupOpensInPlaceOfTheOneOpen()
        {
            var view = Make(new Vector2(1280f, 720f));
            view.OpenDoc("TERMS OF USE", Login.TermsSections());
            var first = view.Modal;
            view.OpenDoc("PRIVACY NOTICE", Login.PrivacySections());
            Assert.That(first.parent, Is.Null, "_open_doc closes the open popup first");
            Assert.That(view.childCount, Is.EqualTo(6));
            view.ConfirmQuit();
            Assert.That(view.Modal.name, Is.EqualTo("QuitDialog"));
            Assert.That(view.childCount, Is.EqualTo(6), "_confirm_quit too");
        }

        [Test]
        public void BackOnTheGuestStepAsksBeforeQuittingAndCancelTheXAndBackCloseIt()
        {
            var view = Make(new Vector2(1280f, 720f));
            int quits = 0;
            view.QuitGame = () => quits++;
            foreach (var way in new[] { "QuitCancel", "Close", "back" })
            {
                view.GoBack();
                var dialog = view.Modal;
                Assert.That(dialog, Is.Not.Null, way + ": back on the guest step asks");
                Assert.That(dialog.name, Is.EqualTo("QuitDialog"));
                Assert.That(dialog.Q<Label>("Title").text, Is.EqualTo("QUIT THE GAME?"));
                Assert.That(Texts(dialog), Does.Contain(Login.QUIT_TEXT));
                if (way == "back")
                    view.GoBack();
                else
                    Button(dialog, way).EmitPressed();
                Assert.That(view.Modal, Is.Null, way + " closes it");
                Assert.That(dialog.parent, Is.Null, way + ": gone");
            }
            Assert.That(quits, Is.EqualTo(0), "nothing quits");
            view.GoBack();
            audio.Played.Clear();
            Button(view.Modal, "QuitConfirm").EmitPressed();
            Assert.That(quits, Is.EqualTo(1), "QUIT: get_tree().quit()");
            Assert.That(audio.Played, Is.EqualTo(new List<(string, double)> { ("ui_click", -4.0) }));
        }

        [Test]
        public void TheTouchTargetsAreBigEnough()
        {
            // shots_login: PLAY AS GUEST at least 76 px tall, the links at least 44, OK, CANCEL and QUIT at least 56
            var view = Make(new Vector2(1280f, 720f));
            Assert.That(view.GuestButton.CustomMinimumSize.y, Is.GreaterThanOrEqualTo(76f));
            Assert.That(Button(view, "TermsLink").CustomMinimumSize.y, Is.GreaterThanOrEqualTo(44f));
            Assert.That(Button(view, "PrivacyLink").CustomMinimumSize.y, Is.GreaterThanOrEqualTo(44f));
            Button(view, "PrivacyLink").EmitPressed();
            Assert.That(Button(view.Modal, "ModalOk").CustomMinimumSize.y, Is.GreaterThanOrEqualTo(56f));
            view.ConfirmQuit();
            Assert.That(Button(view.Modal, "QuitCancel").CustomMinimumSize.y, Is.GreaterThanOrEqualTo(56f));
            Assert.That(Button(view.Modal, "QuitConfirm").CustomMinimumSize.y, Is.GreaterThanOrEqualTo(56f));
        }

        [TestCase(1280f, 720f)]
        [TestCase(1560f, 720f)]
        [TestCase(2400f / (1080f / 720f), 720f)]
        public void TheLogoIsTopRightAndTheVersionTopLeft(float w, float h)
        {
            // shots_login: the logo starts past 70 % of the width and ends above 15 % of the height; the version
            // starts before 15 % of the width and ends above 10 % of the height
            var view = Make(new Vector2(w, h));
            var logo = view.Q<UiTextureRect>("Logo");
            float left = w + logo.style.marginLeft.value.value;          // anchor 1, offset_left
            float bottom = logo.style.marginTop.value.value + logo.style.height.value.value;   // anchor 0: offset_top and its height
            Assert.That(left, Is.GreaterThan(w * 0.7f), "the logo's left edge");
            Assert.That(bottom, Is.LessThan(h * 0.15f), "the logo's foot");
            var ver = view.Q<Label>("Version");
            Assert.That(ver.text, Is.EqualTo("v" + BuildInfo.Reported));
            Assert.That(ver.style.left.value.value, Is.LessThan(w * 0.15f));
            float tall = ver.style.top.value.value + ver.style.paddingTop.value.value + UiKit.Ascent("semi", 14) + UiKit.Descent("semi", 14)
                + ver.style.paddingBottom.value.value;
            Assert.That(tall, Is.LessThan(h * 0.1f), "the version's foot");
        }

        /// <summary>The version in the corner is the one this app is installed with and tells its server (BuildInfo.Reported): a
        /// release's own name, a test build's with its mark at the end, once.</summary>
        [TestCase(BuildInfo.ReleasePackage, "1.15.0", "v1.15.0")]
        [TestCase("com.lonewolf.arena.unity", BuildInfo.UnityVersionName, "v" + BuildInfo.UnityVersionName)]
        [TestCase("com.lonewolf.arena.unity", BuildInfo.UnityVersionName + BuildInfo.LiveTestSuffix, "v" + BuildInfo.UnityVersionName + BuildInfo.LiveTestSuffix)]
        [TestCase("com.lonewolf.arena.world", BuildInfo.UnityVersionName + BuildInfo.TestWorldSuffix, "v" + BuildInfo.UnityVersionName + BuildInfo.TestWorldSuffix)]
        public void TheVersionIsTheOneThisAppIsInstalledWith(string package, string name, string shown)
        {
            BuildInfo.SetInstalled(package, name);
            try
            {
                Assert.That(Make(new Vector2(1280f, 720f)).Q<Label>("Version").text, Is.EqualTo(shown));
            }
            finally
            {
                BuildInfo.ResetForTests();
            }
        }

        [Test]
        public void TheScreenCutsInAndTheGuestStepFadesIn()
        {
            var view = Make(new Vector2(1280f, 720f));
            Assert.That(view[view.childCount - 1], Is.SameAs(view.Fade), "the Fade over everything");
            Assert.That(view.Fade.Color, Is.EqualTo(Login.FADE_COLOR));
            Assert.That(view.Fade.pickingMode, Is.EqualTo(PickingMode.Ignore), "it lets the touches through");
            AssertFade(view.Fade, 1f, Login.FADE_S, 0f, "the cut in: color:a 1 -> 0 over 0.35 s");
            AssertFade(view.GuestStep, 0f, Login.GUEST_FADE_S, Login.GUEST_DELAY_S, "the guest step: after 0.12 s, 0 -> 1 over 0.3 s");
            Assert.That(Login.FADE_S, Is.EqualTo(0.35f));
            Assert.That(Login.GUEST_DELAY_S, Is.EqualTo(0.12f));
            Assert.That(Login.GUEST_FADE_S, Is.EqualTo(0.3f));
            view.OpenDoc("TERMS OF USE", Login.TermsSections());
            AssertFade(view.Modal, 0f, 0.15f, 0f, "_open_doc: 0 -> 1 over 0.15 s");
            view.ConfirmQuit();
            AssertFade(view.Modal, 0f, 0.12f, 0f, "quit_popup: 0 -> 1 over 0.12 s");
        }

        static void AssertFade(VisualElement e, float from, float seconds, float delay, string what)
        {
            Assert.That(e.style.opacity.value, Is.EqualTo(from), what + ": where it starts");
            Assert.That(e.style.transitionProperty.value, Is.EqualTo(new List<StylePropertyName> { new StylePropertyName("opacity") }), what);
            Assert.That(e.style.transitionDuration.value[0], Is.EqualTo(new TimeValue(seconds, TimeUnit.Second)), what);
            Assert.That(e.style.transitionDelay.value[0], Is.EqualTo(new TimeValue(delay, TimeUnit.Second)), what);
            Assert.That(e.style.transitionTimingFunction.value[0].mode, Is.EqualTo(EasingMode.Linear), what + ": Tween's default, linear");
        }

        [Test]
        public void TheKeyArtPushesInOverTwelveSeconds()
        {
            var view = Make(new Vector2(1280f, 720f));
            var art = view.KeyArt;
            Assert.That(art, Is.Not.Null);
            Assert.That(art.style.transformOrigin.value.x, Is.EqualTo(Length.Percent(36f)), "pivot_offset = size * (0.36, 0.42)");
            Assert.That(art.style.transformOrigin.value.y, Is.EqualTo(Length.Percent(42f)));
            for (int i = 0; i < 360; i++)
                view.Process(1.0 / 60.0);    // 6 s
            Assert.That(view.KeyArtZoom, Is.EqualTo(1f + 0.035f * 0.5f).Within(1e-5f), "half way");
            Assert.That(art.style.scale.value.value.x, Is.EqualTo(view.KeyArtZoom));
            Assert.That(art.style.scale.value.value.y, Is.EqualTo(view.KeyArtZoom));
            for (int i = 0; i < 600; i++)
                view.Process(1.0 / 60.0);    // 16 s
            Assert.That(view.KeyArtZoom, Is.EqualTo(1.035f).Within(1e-6f), "3.5 % bigger, and it stays");
            Assert.That(art.style.scale.value.value.x, Is.EqualTo(1.035f).Within(1e-6f));
        }

        [Test]
        public void TheFirstFrameLogsLoginReadyOnceAndWhereTheButtonIsOnceLaidOut()
        {
            var view = Make(new Vector2(1280f, 720f));
            Assert.That(log.Lines, Is.Empty, "nothing before the first frame");
            view.Process(1.0 / 60.0);
            view.Process(1.0 / 60.0);
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] login ready" }), "once");
            Assert.That(GameMarks.Marked("ui guest"), Is.False, "not on a panel: not laid out, no place to tap");
        }

        [Test]
        public void MarkUiGivesTheScreenPixelsOfAPoint()
        {
            var host = new GameObject("LoginMarks");
            try
            {
                var root = UiRoot.Create(host.transform, fonts).rootVisualElement;
                var e = new VisualElement();
                root.Add(e);
                Assert.That(e.panel, Is.Not.Null);
                var p = GameMarks.UiPoint(e, new Vector2(240f, 42f), 1.5f);
                var world = e.LocalToWorld(new Vector2(240f, 42f));
                Assert.That(p, Is.EqualTo(world * 1.5f), "the canvas point times the stretch scale");
                GameMarks.MarkUi("probe", e, new Vector2(240f, 42f));
                GameMarks.MarkUi("probe", e, new Vector2(1f, 1f));
                Assert.That(log.Lines.Count, Is.EqualTo(1), "once per name");
                Assert.That(log.Lines[0], Does.Match(@"^\[LoneWolf\] ui probe -?\d+ -?\d+$"));
                GameMarks.MarkUi("loose", new VisualElement(), Vector2.zero);
                Assert.That(GameMarks.Marked("ui loose"), Is.False, "an element on no panel is not marked");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void AReleaseBuildLeavesNoMarker()
        {
            // game.gd mark / mark_ui log only where Guard.logs_marks (a debug or QA build): a player's release build's
            // Guard is quiet, and then nothing is logged or remembered.
            var guard = new Guard("0123456789abcdef", "", new List<string>(), clock, log) { LogsMarks = false };
            Services.Register(guard);
            var host = new GameObject("LoginQuietMarks");
            try
            {
                var root = UiRoot.Create(host.transform, fonts).rootVisualElement;
                var e = new VisualElement();
                root.Add(e);
                GameMarks.Mark("login ready");
                GameMarks.MarkUi("probe", e, new Vector2(240f, 42f));
                Assert.That(log.Lines, Is.Empty);
                Assert.That(GameMarks.Marked("login ready"), Is.False);
                Assert.That(GameMarks.Marked("ui probe"), Is.False);
                guard.LogsMarks = true;                       // a test build's
                GameMarks.Mark("login ready");
                GameMarks.MarkUi("probe", e, new Vector2(240f, 42f));
                Assert.That(log.Lines.Count, Is.EqualTo(2));
                Assert.That(log.Lines[0], Is.EqualTo("[LoneWolf] login ready"));
                Assert.That(log.Lines[1], Does.Match(@"^\[LoneWolf\] ui probe -?\d+ -?\d+$"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void TheGuestGlyphAndTheCaptionAreCentredAsOne()
        {
            // _guest_button: x0 = roundf((480 - 84 * 0.25 - (46 + 14 + text_w)) * 0.5)
            Assert.That(Login.GuestGlyphX(165f), Is.EqualTo(117f));
            Assert.That(Login.GuestGlyphX(164f), Is.EqualTo(118f), "roundf: a half goes away from zero");
            var view = Make(new Vector2(1280f, 720f));
            var cap = view.GuestButton.Q<Label>("Caption");
            Assert.That(cap.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleLeft), "horizontal_alignment LEFT");
            float x0 = Login.GuestGlyphX(UiKit.StringWidth("heavy", "PLAY AS GUEST", 36));
            Assert.That(cap.style.left.value.value, Is.EqualTo(x0 + 60f));
        }

        [Test]
        public void ALinkIsUnderlined()
        {
            var ci = new PolyCanvas();
            Login.DrawUnderline(ci, new Vector2(120f, 56f), 100f, 24f, 5f);
            Assert.That(ci.Ops.Count, Is.EqualTo(1));
            var op = ci.Ops[0];
            Assert.That(op.Kind, Is.EqualTo(PolyCanvas.OpKind.Line));
            Assert.That(op.Width, Is.EqualTo(1.5f));
            Assert.That(op.Antialiased, Is.False);
            Assert.That(op.Color, Is.EqualTo(UiColor.WithAlpha(UiKit.ACCENT, 0.85f)));
            float y = (56f + 24f) * 0.5f - 5f + 3f;
            Assert.That(ci.Points[op.Start], Is.EqualTo(new Vector2(10f, y)), "under the text, centred");
            Assert.That(ci.Points[op.Start + 1], Is.EqualTo(new Vector2(110f, y)));
        }

        // ------------------------------------------------------------------ the guest tour laid out (shots_login)

        /// <summary>The screen on a live panel (the scene's document) in a frame of `size`, laid out.</summary>
        sealed class OnPanel : IDisposable
        {
            readonly GameObject host = new GameObject("LoginEntry");
            public readonly VisualElement Frame = new VisualElement { name = "Screen" };
            public readonly Login View = new Login();

            public OnPanel(UiFonts fonts, Vector2 size)
            {
                var root = UiRoot.Create(host.transform, fonts).rootVisualElement;
                Frame.style.position = Position.Absolute;
                Frame.style.left = 0f;
                Frame.style.top = 0f;
                Frame.style.width = size.x;
                Frame.style.height = size.y;
                root.Add(Frame);
                Frame.Add(View);
                View.Ready(size);
                ScreenTree.LayOut(View);
            }

            /// <summary>`e`'s rect on the screen (Control.get_global_rect).</summary>
            public Rect On(VisualElement e)
            {
                Assert.That(e, Is.Not.Null);
                var r = e.worldBound;
                var at = Frame.worldBound.position;
                return new Rect(r.x - at.x, r.y - at.y, r.width, r.height);
            }

            public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
        }

        static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + 2f * by, r.height + 2f * by);

        /// <summary>shots_login _inside: on the screen (its rect grown by a pixel encloses the control's).</summary>
        static void AssertInside(OnPanel s, VisualElement c, Vector2 size)
        {
            var r = s.On(c);
            var vr = Grow(new Rect(Vector2.zero, size), 1f);
            Assert.That(vr.xMin <= r.xMin && vr.yMin <= r.yMin && r.xMax <= vr.xMax && r.yMax <= vr.yMax, Is.True,
                c.name + " is on the screen (" + r + ")");
        }

        /// <summary>shots_login _tall: at least `px` tall.</summary>
        static void AssertTall(OnPanel s, VisualElement c, float px)
        {
            Assert.That(s.On(c).height, Is.GreaterThanOrEqualTo(px), c.name + " is at least " + px + " px tall");
        }

        /// <summary>shots_login _apart: the two do not overlap (each shrunk by a pixel).</summary>
        static void AssertApart(OnPanel s, VisualElement a, VisualElement b)
        {
            Assert.That(Grow(s.On(a), -1f).Overlaps(Grow(s.On(b), -1f)), Is.False, a.name + " and " + b.name + " do not overlap ("
                + s.On(a) + ", " + s.On(b) + ")");
        }

        /// <summary>
        /// tests/shots_login.gd _guest_tour on the screen laid out (its 1560 x 720, 1280 x 720 and 1024 x 768 runs):
        /// PLAY AS GUEST, the note, the consent line, the logo, the version and both links on the screen; the touch
        /// targets tall enough; the guest button and the note, the note and the consent line, the logo and the
        /// guest button, the consent line and the version apart; the version small in the top-left corner and the
        /// logo in the top-right one; the note showing all its lines; the Privacy Notice's OK and the quit dialog's
        /// CANCEL and QUIT on the screen and tall enough. (Its screenshots wait for uwrun shot.)
        /// </summary>
        [TestCase(1560f, 720f)]
        [TestCase(1280f, 720f)]
        [TestCase(1024f, 768f)]
        public void TheGuestTourLaidOut(float windowW, float windowH)
        {
            var size = UiRoot.CanvasSize(new Vector2(windowW, windowH));
            float w = size.x, h = size.y;
            using var s = new OnPanel(fonts, size);
            var view = s.View;
            Assert.That(s.On(view).size, Is.EqualTo(size), "the screen fills its frame");
            var guest = view.GuestButton;
            var note = view.Q<Label>("GuestNote");
            var consent = view.Q("Consent");
            var logo = view.Q("Logo");
            var ver = view.Q<Label>("Version");
            var terms = view.Q<UiButton>("TermsLink");
            var privacy = view.Q<UiButton>("PrivacyLink");
            foreach (var c in new[] { guest, note, consent, logo, ver, terms, privacy })
                AssertInside(s, c, size);
            AssertTall(s, guest, 76f);
            AssertTall(s, terms, 44f);
            AssertTall(s, privacy, 44f);
            AssertApart(s, guest, note);
            AssertApart(s, note, consent);
            AssertApart(s, logo, guest);
            AssertApart(s, consent, ver);
            var vr = s.On(ver);
            Assert.That(vr.xMin < w * 0.15f && vr.yMax < h * 0.1f, Is.True, "the version sits small in the top-left corner (" + vr + ")");
            var lr = s.On(logo);
            Assert.That(lr.xMin > w * 0.7f && lr.yMax < h * 0.15f, Is.True, "the logo sits in the top-right corner as on the boot screen (" + lr + ")");
            var need = note.MeasureTextSize(note.text, note.contentRect.width, VisualElement.MeasureMode.Exactly, 0f, VisualElement.MeasureMode.Undefined);
            Assert.That(note.contentRect.height, Is.GreaterThanOrEqualTo(need.y - 0.5f), "the guest note shows all its lines");
            Assert.That(s.On(guest).center.x, Is.EqualTo(w * 0.5f).Within(0.5f), "PLAY AS GUEST in the middle (SIZE_SHRINK_CENTER)");
            Assert.That(s.On(guest).size, Is.EqualTo(new Vector2(480f, 84f)), "PLAY AS GUEST at its minimum size");
            var glyph = guest.Q<UiTextureRect>();
            Assert.That(s.On(glyph).size, Is.EqualTo(new Vector2(46f, 46f)), "the guest glyph at its size (46 px, its minimum too)");
            var at = s.On(glyph).position - s.On(guest).position;
            Assert.That(at.x, Is.EqualTo(Login.GuestGlyphX(UiKit.StringWidth("heavy", "PLAY AS GUEST", 36))).Within(1f), "and its place (to a screen pixel)");
            Assert.That(at.y, Is.EqualTo(19f).Within(1f));
            // the first frame: "login ready", then where PLAY AS GUEST is (its middle, in screen pixels) for the tap
            view.Process(1.0 / 60.0);
            var mid = guest.worldBound.center * UiRoot.Scale(new Vector2(Screen.width, Screen.height));
            Assert.That(log.Lines, Is.EqualTo(new[]
            {
                "[LoneWolf] login ready",
                GStr.Format("[LoneWolf] ui guest %d %d", (long)Math.Round(mid.x, MidpointRounding.AwayFromZero), (long)Math.Round(mid.y, MidpointRounding.AwayFromZero)),
            }), "the marks, once laid out");

            privacy.EmitPressed();
            ScreenTree.LayOut(view);
            var ok = view.Modal.Q("ModalOk");
            AssertInside(s, ok, size);
            AssertTall(s, ok, 56f);
            var frame = s.On(view.Modal[1]);   // the shade, then the frame
            Assert.That(frame.size, Is.EqualTo(new Vector2(Mathf.Min(1000f, w - 64f), Mathf.Min(660f, h - 40f))), "the popup's frame");
            Assert.That(frame.center, Is.EqualTo(size * 0.5f), "in the middle");

            view.GoBack();
            view.GoBack();
            ScreenTree.LayOut(view);
            Assert.That(view.Modal.name, Is.EqualTo("QuitDialog"));
            foreach (var n in new[] { "QuitCancel", "QuitConfirm" })
            {
                AssertTall(s, view.Modal.Q(n), 56f);
                AssertInside(s, view.Modal.Q(n), size);
            }
            var quitFrame = s.On(view.Modal.Q("Frame"));
            Assert.That(quitFrame.width, Is.EqualTo(LobbyDialogs.QUIT_W), "the quit dialog's frame: 680 px wide");
            Assert.That(quitFrame.center.x, Is.EqualTo(w * 0.5f).Within(0.01f), "in the middle across");
            Assert.That(quitFrame.center.y, Is.EqualTo(h * 0.5f).Within(0.51f), "and down (grow_vertical BOTH)");
        }

        static List<string> Texts(VisualElement root)
        {
            var all = new List<string>();
            root.Query<Label>().ForEach(l => all.Add(l.text));
            return all;
        }
    }
}
