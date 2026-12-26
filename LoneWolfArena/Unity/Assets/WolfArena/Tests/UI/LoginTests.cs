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
    /// the constants, the port's own two texts (the Terms of Use and the Privacy Policy: word for word the files of
    /// LoneWolfArena/legal, short enough to be read, and true to what the game's classes send and keep, as
    /// tests/login_check.gd holds Godot's to its scripts), the guest login's tree at two sizes and with the restore copy on,
    /// the music, the Terms of Use and Privacy Policy popups' trees at three sizes and the quit dialog's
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
            // three of its sentences are this game's own (Godot's promise that all comes back, or that all is lost)
            Assert.That(Login.GUEST_NOTE, Is.EqualTo("Your progress is only on this phone: uninstalling loses it. Coins come back with your recovery code."));
            Assert.That(Login.GUEST_NOTE_BACK, Is.EqualTo("A reinstall on this phone can bring back name, look and level. Coins come back with your recovery code."));
            Assert.That(Login.NAME_HINT, Is.EqualTo("Up to 14 letters or digits (spaces and . _ - too). Everybody sees it: not your real name."));
            foreach (string note in new[] { Login.GUEST_NOTE, Login.GUEST_NOTE_BACK })
                Assert.That(UiKit.StringWidth("semi", note, 18), Is.LessThan(780f), "one line under PLAY AS GUEST: " + note);
            Assert.That(UiKit.StringWidth("semi", Login.NAME_HINT, 16), Is.LessThan(Login.COL_W), "one line under the name");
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
            Assert.That(Cloud.RELAY_KEEP_DAYS, Is.EqualTo(Golden.I(ctx["Cloud.RELAY_KEEP_DAYS"])), "cloud.gd RELAY_KEEP_DAYS");
            Assert.That(DeviceRestore.MAX_AGE_MS, Is.EqualTo((long)Golden.Num(ctx["DeviceRestore.MAX_AGE_MS"])), "device_restore.gd MAX_AGE_MS");
            Assert.That(NetChat.HISTORY_MAX, Is.EqualTo(Golden.I(ctx["NetChat.HISTORY_MAX"])), "net_chat.gd HISTORY_MAX");
            // login_check: the relay's own retention is shorter than the games' ages (a card, a request)
            long card = (long)Golden.Num(ctx["Cloud.CARD_MAX_AGE_S"]), request = (long)Golden.Num(ctx["Cloud.REQUEST_MAX_AGE_S"]);
            Assert.That(Cloud.CARD_MAX_AGE_S, Is.EqualTo(card), "cloud.gd CARD_MAX_AGE_S");
            Assert.That(Cloud.REQUEST_MAX_AGE_S, Is.EqualTo(request), "cloud.gd REQUEST_MAX_AGE_S");
            Assert.That(Cloud.RELAY_KEEP_DAYS * 86400L, Is.LessThanOrEqualTo(Math.Min(Cloud.CARD_MAX_AGE_S, Cloud.REQUEST_MAX_AGE_S)));
        }

        static void AssertSections(List<(string title, string text)> shown, List<(string title, string text)> want, string what)
        {
            for (int i = 0; i < Math.Min(shown.Count, want.Count); i++)
            {
                Assert.That(shown[i].title, Is.EqualTo(want[i].title), what + ": the heading of part " + i);
                Assert.That(shown[i].text, Is.EqualTo(want[i].text), what + ": " + want[i].title);
            }
            Assert.That(shown.Count, Is.EqualTo(want.Count), what + ": the parts");
        }

        static List<string> Sorted(GDict d)
        {
            var keys = d.Keys();
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }

        /// <summary>
        /// tests/login_check.gd _check_texts for the port's own two texts: they say what the game's classes do. Each list of
        /// fields below is what a class sends today, beside the words that say it: another field, another address or another
        /// rule fails here until the texts say it too (LoneWolfArena/legal/README.txt: how to change them). What only the
        /// servers decide, the keeping times and the bans, server/dl/test/legal.test.mjs holds to the servers' code.
        /// </summary>
        [Test]
        public void TheTextsSayWhatLoginCheckChecks()
        {
            const string blocked = "0123456789abcdef0123456789abcdef", friend = "fedcba9876543210fedcba9876543210";
            string notice = Joined(Login.PrivacySections()), terms = Joined(Login.TermsSections());
            void Says(string words) => Assert.That(notice, Does.Contain(words), "the Privacy Policy says: " + words);
            void TermsSay(string words) => Assert.That(terms, Does.Contain(words), "the Terms of Use say: " + words);

            // the addresses the game's own scripts connect to: the server for friends and chat, the game's server and the crash
            // reports' (a match's comes with its seat). One more: the policy must say what goes there
            Assert.That(ScriptHosts(), Is.EquivalentTo(new[] { HostOf(Cloud.RELAY_URL), HostOf(ServerApi.BASE_URL), HostOf(ServerConfig.DiagUrl) }));

            // the account: what the phone's hello carries, and the answer to ARE YOU 18 OR OLDER
            Assert.That(Sorted(ServerApi.HelloBodyFor(null, "")), Is.EqualTo(new[] { "name", "pk", "ver" }));
            Says("Account (player ID, name, public key, scrambled recovery code, 18+ answer with its day, game version, first and last visit)");

            // on the phone: the matches of HISTORY, the lines of a friend's chat, the small file of the account (ServerApi.Kept.cs)
            Says(GStr.Format("last %d matches, last coin orders, notes about your account (18+ answer, diamonds, coins bought), friends, recent, "
                + "blocked and muted players", (long)GameState.MAX_HISTORY));
            Says(GStr.Format("Your last %d messages with each friend", (long)NetChat.HISTORY_MAX));

            // what everyone online can see: the player card, the career on it unless it is off, and the lobby's announce
            var cloud = new Cloud(null, clock, files, game, null, log);
            Assert.That(Sorted(cloud.MyCard()), Is.EqualTo(new[] { "avatar", "banner", "bundle", "career", "level", "name", "signature" }));
            Says("your player card (name, player ID, outfit, pictures, signature, level, last visit)");
            Assert.That(((GDict)cloud.MyCard()["career"]).Count, Is.GreaterThan(0), "shown unless the player says no");
            game.Settings["show_career"] = false;
            Assert.That(((GDict)cloud.MyCard()["career"]).Count, Is.Zero);
            Says("your career unless you turn SHOW MY CAREER off");
            Assert.That(Sorted(cloud.HelloMsg()), Is.SubsetOf(new[] { "bundle", "id", "im", "name", "nw", "pk", "sig", "t", "ts" }));
            Says("whether you are online or in a match");

            // a search for a match: whom this player may meet
            game.Profile["blocked"] = new List<object> { new GDict { ["id"] = blocked, ["name"] = "A" } };
            game.Profile["friends"] = new GDict { [friend] = new GDict { ["name"] = "B" } };
            var ask = new GDict();
            MatchMeeting.Add(ask, game);
            Assert.That(Sorted(ask), Is.EqualTo(new[] { "blocked" }));
            game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            MatchMeeting.Add(ask, game);
            Assert.That(Sorted(ask), Is.EqualTo(new[] { "blocked", "challenges_from", "friends" }));
            Says("A match search also sends the player IDs of your group, your blocked players and sometimes your friends.");

            // who hears a player in a match: his team, whoever they are, and nobody who is neither in it nor in his group (TalkReach)
            bool strangers = Core.Rules.Net.TalkReach.STRANGERS;
            Assert.That(strangers, Is.False, "talk reaches others too now: the policy has to say so");
            Says("In a match, talk reaches your team, strangers too.");
            Assert.That(GV.Int(GameState.DEFAULT_SETTINGS["mic_mode"]), Is.Zero);
            Says("The microphone is off until you turn MIC on");
            Assert.That(ServerApi.CHAT_KEEP_H, Is.EqualTo(24L));
            Says("Your last message to an offline friend: about 24 hours.");

            // a report
            var chat = new ReportTarget { Id = blocked, Name = "A", Ctx = "chat", Lines = new List<string> { "1", "2", "3", "4", "5", "6" } };
            var report = ReportRules.Body(chat, "abuse_chat", "words", 1);
            Assert.That(Sorted(report), Is.EqualTo(new[] { "ctx", "ctx_id", "ctx_t", "lines", "reason", "target", "words" }));
            Assert.That(((List<object>)report["lines"]).Count, Is.EqualTo(ReportRules.LINES_MAX));
            Says(GStr.Format("REPORT sends us the player, the place, the reason, your words and, from a chat, up to %d of their last lines.",
                (long)ReportRules.LINES_MAX));

            // the pages the texts name, by the game's own names; what stays after DELETE MY DATA, as its question says it
            Says("see HISTORY, " + CoinsTexts.TX_TITLE + ", SUPPORT and " + ReportRules.MY_REPORTS + ".");
            TermsSay("Only your recovery code (COINS, " + CoinsTexts.ACCOUNT_HEAD + ") moves them to a new player ID.");
            Assert.That(SettingsAccount.DELETE_TEXT, Does.Contain("STAYS ON OUR SERVERS: ").And.Contain("match results, bans and reports"));
            Says("Records of coins, payments, rooms, matches, bans, reports and the deletion stay");
            Assert.That(ServerApi.ErrText("adult"), Does.Contain(" 18 "));
            TermsSay("Buying coins, PAID CUSTOM rooms and withdrawing are only for adults (18+).");
            Assert.That(notice + terms, Does.Not.Contain("http").And.Not.Contain("www."), "the documents carry no web links");

            // PLAY WITHOUT INTERNET is hidden, and the texts say nothing of it. With the page the notice must say what these two
            // carry (Tools/ported_from/gap_lan_page.txt, THE PRIVACY POLICY: main's login.gd has the words)
            var lan = new Lan(null, clock, files, game, null, log, null);
            Assert.That(Sorted(lan.Beacon()), Is.EqualTo(new[] { "bundle", "caps", "id", "lw", "name", "nonce", "pk", "port", "t", "v" }),
                "a HOST's beacon: name, outfit, player ID, public key and which version of the game (and how to reach the game)");
            Assert.That(Sorted(lan.SeekMsg()), Is.EqualTo(new[] { "lw", "n", "t", "v" }),
                "a JOIN's seek: the search's random number and which version of the game, never the player ID");
            bool said = (notice + terms).IndexOf("without internet", StringComparison.OrdinalIgnoreCase) >= 0;
            Assert.That(said, Is.EqualTo(LobbyRules.LAN_SHOWN));
            if (LobbyRules.LAN_SHOWN)
                Assert.That(notice, Does.Contain("your name, outfit, player ID, public key and which version of the game you play so they can find you")
                    .And.Contain("a random number made for each search and which version of the game you play, never your player ID"));
        }

        static string HostOf(string url) => new Uri(url).Host;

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
        /// leaves a machine for them: no address of the Privacy Policy.</summary>
        static readonly string[] DeadHosts = { HostOf(ServerConfig.DeadUrl), HostOf(RelayConfig.DeadUrl) };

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
            using var his = GodotLetters.InPlace();        // (the guest's glyph stands where his caption's width puts it)
            restore.On = restoreOn;
            var view = Make(CanvasOf(key));
            var godot = Golden.Obj(Golden.Obj(L()["guest"])[key]);
            godot = WithOwnWords(godot, "GuestNote", restoreOn ? "GUEST_NOTE_BACK" : "GUEST_NOTE", restoreOn ? Login.GUEST_NOTE_BACK : Login.GUEST_NOTE, key);
            AssertScreen(view, WithOurFade(WithTheLogoOfTheBootPage(WithThePortsConsent(WithThePortsVersion(WithThePortsGuestGlyph(godot, key), key), key), CanvasOf(key))), key);
            Assert.That(view.Q<Label>("GuestNote").text, Is.EqualTo(restoreOn ? Login.GUEST_NOTE_BACK : Login.GUEST_NOTE));
            var music = Golden.List(Golden.Obj(L()["music"])[key]);
            Assert.That(audio.Music, Is.EqualTo(new List<(string, double)> { ((string)music[0], Golden.Num(music[1])) }),
                "Audio.play_music(\"lobby_music\", -4.0)");
            Assert.That(audio.Played, Is.Empty, "no sound");
        }

        /// <summary>The golden screen with the logo where our boot page has it (Loading.MakeBigLogo, large in the middle of the sky:
        /// LoadingTests holds its numbers), not small in the upper right corner.</summary>
        static Dictionary<string, object> WithTheLogoOfTheBootPage(Dictionary<string, object> screen, Vector2 canvas)
        {
            var copy = (Dictionary<string, object>)Copy(screen);
            var at = Golden.Obj(Find(copy, "Logo")["props"]);
            LoadingTests.OurLogosForm(at);
            IStyle ours = Loading.MakeBigLogo("Logo", canvas).style;
            double left = ours.marginLeft.value.value, top = ours.marginTop.value.value;
            at["anchor_left"] = at["anchor_right"] = 0.5;
            (at["offset_left"], at["offset_top"]) = (left, top);
            (at["offset_right"], at["offset_bottom"]) = (left + ours.width.value.value, top + ours.height.value.value);
            return copy;
        }

        /// <summary>The golden screen with the fade it comes out of in the pages' ink, not in Godot's near-black: one ground from the icon to the
        /// first page (Tools/ported_from/ui3.txt, START).</summary>
        static Dictionary<string, object> WithOurFade(Dictionary<string, object> screen)
        {
            var copy = (Dictionary<string, object>)Copy(screen);
            var colour = Golden.List(Golden.Obj(Find(copy, "Fade")["props"])["color"]);
            Color ink = Palette.ClearColor;
            (colour[0], colour[1], colour[2]) = ((double)ink.r, (double)ink.g, (double)ink.b);
            return copy;
        }

        /// <summary>The golden tree with this game's own sentence in its label `nodeName`, where Godot's is login.gd's constant
        /// `godots`.</summary>
        static Dictionary<string, object> WithOwnWords(Dictionary<string, object> tree, string nodeName, string godots, string own, string what)
        {
            var copy = (Dictionary<string, object>)Copy(tree);
            var node = Find(copy, nodeName);
            Assert.That(node, Is.Not.Null, what + ": Godot's " + nodeName);
            var props = Golden.Obj(node["props"]);
            Assert.That((string)props["text"], Is.EqualTo((string)Golden.Obj(L()["constants"])[godots]), what + ": login.gd " + godots);
            props["text"] = own;
            return copy;
        }

        /// <summary>The consent line's words around its two links. Not login.gd's "By playing you accept the Terms of Use and the
        /// Privacy Notice": a player accepts the terms; the policy tells, it is not a deal to accept.</summary>
        static readonly string[] CONSENT = { "By playing you accept the ", ". The ", " says what we keep." };

        /// <summary>The golden screen with the port's consent line: Godot's words and links in their order (four), the words
        /// the port's, and Godot's words' label once more behind the second link, whose name is the policy's.</summary>
        static Dictionary<string, object> WithThePortsConsent(Dictionary<string, object> screen, string what)
        {
            var copy = (Dictionary<string, object>)Copy(screen);
            var parts = Golden.List(Find(copy, "Consent")["children"]);
            Assert.That(parts.ConvertAll(p => (string)Golden.Obj(Golden.Obj(p)["props"])["text"]),
                Is.EqualTo(new[] { "By playing you accept the ", "Terms of Use", " and the ", "Privacy Notice" }), what + ": Godot's line");
            var words = Golden.Obj(parts[2]);
            parts[2] = WithText(words, CONSENT[1]);
            parts[3] = WithText(Golden.Obj(parts[3]), "Privacy Policy");
            parts.Add(WithText(words, CONSENT[2]));
            return copy;
        }

        /// <summary>The consent line reads as two sentences: its words keep the space beside each link (Godot's Label is as
        /// wide as its whole text, spaces included), and every part starts right after the one before it.</summary>
        [Test]
        public void TheConsentLineKeepsTheSpaceBesideEachLink()
        {
            using var window = new GodotWindow(fonts);
            var consent = window.Show(Make(CanvasOf("1280x720"))).Q("Consent");
            string line = "";
            foreach (VisualElement part in consent.Children())
                line += ((TextElement)part).text;
            Assert.That(line, Is.EqualTo("By playing you accept the Terms of Use. The Privacy Policy says what we keep."));
            Assert.That(consent.childCount, Is.EqualTo(5));
            float space = UiKit.StringWidth("semi", " ", 18);
            Assert.That(space, Is.GreaterThan(3f));
            for (int i = 0; i < 5; i += 2)
            {
                var words = (Label)consent[i];
                Assert.That(words.text, Is.EqualTo(CONSENT[i / 2]));
                string bare = words.text.Trim(' ');
                float wide = UiKit.StringWidth("semi", bare, 18) + (words.text.Length - bare.Length) * space;
                Assert.That(words.layout.width, Is.EqualTo(wide).Within(1f), "\"" + words.text + "\"");
            }
            for (int i = 1; i < 5; i++)
                Assert.That(consent[i].layout.xMin, Is.EqualTo(consent[i - 1].layout.xMax).Within(0.6f), "part " + i + " right after the one before it");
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
        public void TheTwoTextsPopupsAreLoginGds(string key)
        {
            var view = Make(CanvasOf(key));
            var link = view.Q<UiButton>(key.StartsWith("privacy", StringComparison.Ordinal) ? "PrivacyLink" : "TermsLink");
            audio.Played.Clear();
            link.EmitPressed();
            Assert.That(audio.Played, Is.EqualTo(new List<(string, double)> { ("ui_click", -4.0) }), "a link's tap: ui_click");
            var d = (Dictionary<string, object>)Copy(Golden.Obj(Golden.Obj(L()["docs"])[key]));
            d["modal"] = WithThePortsText(Golden.Obj(d["modal"]),
                key.StartsWith("privacy", StringComparison.Ordinal) ? Login.PrivacySections() : Login.TermsSections(), key);
            AssertModal(view, d, key);
            Assert.That(view.Modal.Q<UiScroll>("DocScroll"), Is.Not.Null);
        }

        /// <summary>A golden tree that shows one of Godot's two texts in a DocScroll (the login's popup, the settings' sheet
        /// over the panel: _open_doc's loop and the settings' open_doc's) with the port's own there instead (`sections`), each
        /// part made from the golden's own nodes as Godot makes them (the untitled one's dim label; a titled one's spacer,
        /// header and label), but with a label for each of its lines. Made from the sections the golden shows it is the golden
        /// again: the rewrite changes the texts and nothing else.</summary>
        internal static Dictionary<string, object> WithThePortsText(Dictionary<string, object> tree, List<(string title, string text)> sections, string what)
        {
            var shown = ShownSections(Column(tree, what), what);
            Assert.That(Same(WithSections(tree, shown, what), tree), Is.True, what + ": the golden's own sections give it back");
            var own = WithSections(tree, sections, what);
            var title = Golden.Obj(Find(own, "Title")["props"]);
            if ((string)title["text"] == "PRIVACY NOTICE")
                title["text"] = "PRIVACY POLICY";      // (its name here and on the website)
            return own;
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
                if (title != "")
                {
                    made.Add(Copy(spacer));
                    var h = (Dictionary<string, object>)Copy(header);
                    var hk = Golden.List(h["children"]);
                    hk[1] = WithText(Golden.Obj(hk[1]), GStr.ToUpper(title));
                    made.Add(h);
                }
                foreach (string line in text.Split('\n'))
                    made.Add(WithText(title == "" ? intro : label, line));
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
            Assert.That(string.Join("\n", Texts(privacy)), Does.Contain(Joined(Login.PrivacySections()).Trim('\n')), "the whole Privacy Policy");
            Assert.That(privacy.Q<Label>("Title").text, Is.EqualTo("PRIVACY POLICY"));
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
            view.OpenDoc("PRIVACY POLICY", Login.PrivacySections());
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
        public void TheLogoStandsWhereTheBootPageHasItAndTheVersionTopLeft(float w, float h)
        {
            // (ours: large in the middle of the sky, on the boot page and here at one place: no jump between them. The version as
            // in shots_login: it starts before 15 % of the width and ends above 10 % of the height)
            var view = Make(new Vector2(w, h));
            IStyle logo = view.Q<UiTextureRect>("Logo").style, boot = Loading.MakeBigLogo("BootLogo", new Vector2(w, h)).style;
            Assert.That((logo.left.value, logo.marginLeft.value.value, logo.width.value.value), Is.EqualTo((boot.left.value, boot.marginLeft.value.value, boot.width.value.value)));
            Assert.That((logo.top.value, logo.marginTop.value.value, logo.height.value.value), Is.EqualTo((boot.top.value, boot.marginTop.value.value, boot.height.value.value)));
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

        /// After the start the page is there at once, on the ground the start had; from anywhere else it comes up out of that ground.
        [Test]
        public void AfterTheStartThePageIsThereAtOnce()
        {
            IntroSting.AutomatedRun = true;                     // (no warm-up of a test's own)
            try
            {
                var start = new Loading();
                start.Ready(null, new Vector2(1280f, 720f));
                for (int i = 0; i < 120 && !start.Leaving; i++)
                    start.Process(1.0 / 60.0);
                Assert.That(start.Leaving, Is.True);
                var view = Make(new Vector2(1280f, 720f));
                Assert.That(view.Fade.style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(view[view.childCount - 1], Is.SameAs(view.Fade));
                view = Make(new Vector2(1280f, 720f));
                Assert.That(view.Fade.style.display.keyword, Is.EqualTo(StyleKeyword.Null));
                AssertFade(view.Fade, 1f, Login.FADE_S, 0f, "another way in");
                Assert.That(Login.FADE_COLOR, Is.EqualTo(Palette.BootBackground));
            }
            finally
            {
                IntroSting.AutomatedRun = false;
                Loading.ResetMarksForTests();
            }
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
        /// logo (ours) large in the middle of the upper third, clear of it; the note showing all its lines; the Privacy Policy's OK and the quit dialog's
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
            Assert.That(lr.center.x, Is.EqualTo(w * 0.5f).Within(1f), "the logo in the middle (" + lr + ")");
            Assert.That((lr.width > w * 0.24f || lr.height > h * 0.24f) && lr.yMax < h * 0.34f && lr.xMin > vr.xMax, Is.True, "large, in the upper third, clear of the version (" + lr + ")");   // (a logo on two lines is as tall as it may be, a wide one as wide)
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
