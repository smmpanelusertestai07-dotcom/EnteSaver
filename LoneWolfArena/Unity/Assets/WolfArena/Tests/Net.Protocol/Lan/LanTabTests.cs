// The lan lane, STEP 3: PLAY WITHOUT INTERNET's tab without its controls (LanTab, LanTexts, LanMatchStart: scripts/
// lobby_lan.gd), engine-free, on the local network in memory (LanFakes: no socket is opened, nothing leaves the
// process). First tests/lan_check.gd's way through the tab: the host taps HOST and shows its code, the guest taps JOIN,
// finds the host, picks it, types a wrong code (WRONG CODE), a short one and then the right one, and both phones start
// the match: the 1 vs 1 (no team match), online, the Lan as Game.session, no room rules, the window closed and the arena
// loading (SceneFlow.GotoArena). Then each step on its own: the status line, the list's signature, the notes HOST, JOIN,
// CONNECT and the Lan's signals leave, CANCEL, the tab closing, the lobby leaving, a match against the bot already
// loading, and the end of the session. The 21 Dec LAN fixes, from main a685a805's lobby_lan.gd: the host's ACCEPT on
// the way to every match, the lines of a waiting guest, an asking host and the wrong-code lock, and the notes of each
// way an ask ends. Main a404eb58's: two versions of the game (UPDATE NEEDED, the host's line about another version, a
// refusal that names it), the tags that tell the right phone, and a paid match that holds this phone (local_match_why).
// The controls and the page: LobbyLanTests (Tests/UI, EditMode).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    [Category("Golden")]
    public class LanTabTests
    {
        const string HostIp = "192.168.1.10";
        const string GuestIp = "192.168.1.20";

        /// <summary>Game as the tab reaches it: Game.lan once lan_service() made it, the state, Game.session.</summary>
        sealed class TabGame : ILanGame
        {
            readonly Lan lan;
            bool made;
            public readonly List<Lan> Sessions = new List<Lan>();

            public TabGame(Lan lan, GameState state)
            {
                this.lan = lan;
                State = state;
            }

            public Lan Lan => made ? lan : null;

            public Lan LanService()
            {
                made = true;
                return lan;
            }

            public GameState State { get; }

            public void SetSession(Lan l) => Sessions.Add(l);

            public string Why = "";                  // Server.local_match_why(): "" when any match may start
            public string LocalMatchWhy() => Why;
        }

        /// <summary>The window the tab is in: its redraws counted.</summary>
        sealed class TabWindow : ILanWindow
        {
            public int Redraws;
            public void RedrawLocal() => Redraws++;
        }

        /// <summary>The scene flow: the arena loads counted.</summary>
        sealed class ArenaFlow : ISceneFlow
        {
            public readonly List<string> Calls = new List<string>();
            public string Current => SceneNames.Lobby;
            public void GotoLogin() => Calls.Add("login");
            public void GotoLobby() => Calls.Add("lobby");
            public void GotoArena() => Calls.Add("arena");
            public void GotoHudEditor() => Calls.Add("hud_editor");
        }

        /// <summary>One phone: its Lan, its game, its tab in its window, its lobby (LanMatchStart over its flow).</summary>
        sealed class Phone
        {
            public Lan Lan;
            public GameState State;
            public TabGame Game;
            public TabWindow Window;
            public ArenaFlow Flow;
            public LanMatchStart Lobby;
            public LanTab Tab;
            public int Closes;
            public readonly List<string> Ended = new List<string>();
        }

        FakeClock clock;
        RecordingLog log;
        FakeNetwork net;
        Phone host, guest;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock { TicksUs = 100_000_000 };
            log = new RecordingLog();
            net = new FakeNetwork();
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        Phone MakePhone(string ip, string key, string name)
        {
            var p = new Phone();
            var files = new MemoryFileStore();
            p.State = new GameState(files, clock, null, log);
            p.State.Profile["name"] = name;
            p.Lan = new Lan(new FakeLanNet(net, ip), clock, files, p.State, null, log, null);
            p.Lan.Ready();
            if (key != null)
                p.Lan.Cloud.UseKey(LanGolden.Key(key));
            p.Game = new TabGame(p.Lan, p.State);
            p.Window = new TabWindow();
            p.Flow = new ArenaFlow();
            p.Lobby = new LanMatchStart(() => p.Closes++, p.Flow);
            p.Tab = new LanTab(p.Window, p.Lobby, p.Game);
            p.Lan.Cloud.SessionEnded += p.Ended.Add;
            return p;
        }

        void TwoPhones()
        {
            host = MakePhone(HostIp, "key1_private", "NORTH WOLF");
            guest = MakePhone(GuestIp, "key2_private", "SOUTH WOLF");
        }

        /// <summary>One frame (16 ms) of both phones, as Game's _process drives them.</summary>
        void Frame()
        {
            clock.TicksUs += 16_000;
            host?.Lan.Process(0.016);
            guest?.Lan.Process(0.016);
        }

        /// <summary>Frames until `done`, `seconds` at most.</summary>
        bool Until(Func<bool> done, double seconds)
        {
            for (int i = 0; i < (int)Math.Ceiling(seconds / 0.016) && !done(); i++)
                Frame();
            return done();
        }

        static string Wrong(string code) => GStr.PadZeros(GV.Str((GStr.ToInt(code) + 1) % 10000), (int)Lan.CODE_DIGITS);

        /// <summary>The host's player taps ACCEPT once the guest asks (the 21 Dec LAN fixes, main's lobby_lan.gd: a right
        /// code asks the host first).</summary>
        void Accept()
        {
            Assert.That(Until(() => host.Lan.Asking != null && guest.Lan.WaitingAccept, 5.0), Is.True, "the host's player is asked");
            host.Tab.PressAccept();
        }

        // ---------------------------------------------------------------- lan_check.gd through the tab

        [Test]
        public void LanCheckTheTabPairsTwoPhonesAndStartsTheMatch()
        {
            TwoPhones();
            foreach (Phone p in new[] { host, guest })
            {
                p.State.TeamMatch = new GDict { ["size"] = 2L };      // (left over from a team match: the LAN is the 1 vs 1)
                p.State.RoomRules = new GDict { ["zone"] = "fast" };
            }
            Assert.That(host.Tab.StatusText(), Is.EqualTo(""), "no Lan yet: the note");
            Assert.That(host.Tab.Signature(), Is.EqualTo("none"));

            host.Tab.PressHost();
            Assert.That(host.Lan.Role, Is.EqualTo("host"), "HOST");
            Assert.That(GStr.Length(host.Lan.Code), Is.EqualTo(Lan.CODE_DIGITS));
            Assert.That(host.Tab.Note, Is.EqualTo(""));
            Assert.That(host.Tab.Connected, Is.True, "its signals are heard from the first tap");
            Assert.That(host.Window.Redraws, Is.GreaterThanOrEqualTo(1), "the tab is drawn again");
            Assert.That(host.Tab.StatusText(), Is.EqualTo("WAITING FOR THE OTHER PHONE..."));
            Assert.That(LanTexts.CodeLine(host.Lan.Code), Is.EqualTo("CODE  " + host.Lan.Code));

            guest.Tab.PressJoin();
            Assert.That(guest.Lan.Role, Is.EqualTo("join"), "JOIN");
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("LOOKING FOR GAMES..."));
            string hostId = host.Lan.Cloud.MyId;
            int redraws = guest.Window.Redraws;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True, "the host was found");
            Assert.That(guest.Window.Redraws, Is.GreaterThan(redraws), "hosts_changed draws the list again");
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("TAP A GAME, THEN TYPE ITS CODE"));
            Assert.That(guest.Tab.Signature(), Is.EqualTo("join||||false|" + hostId + ":NORTH WOLF:false"));
            Assert.That(LanTexts.HostRow(LanTab.HostName(guest.Lan, hostId), hostId),
                Is.EqualTo("NORTH WOLF   #" + GStr.ToUpper(GStr.Left(hostId, 8))));
            Assert.That(guest.Tab.CodeFieldShown(guest.Lan), Is.False, "no host picked yet");

            guest.Tab.Pick(hostId);
            Assert.That(guest.Tab.Picked, Is.EqualTo(hostId));
            Assert.That(guest.Tab.CodeFieldShown(guest.Lan), Is.True, "its code field and CONNECT");
            Assert.That(LanTexts.CodeHint(LanTab.HostName(guest.Lan, hostId)), Is.EqualTo("NORTH WOLF'S CODE"));
            Assert.That(guest.Tab.Signature(), Is.EqualTo("join||" + hostId + "||false|" + hostId + ":NORTH WOLF:false"));

            // A wrong code: refused by the host (pair_failed "code"), the draft cleared.
            guest.Tab.TypeCode(Wrong(host.Lan.Code));
            guest.Tab.ConnectTo(guest.Tab.CodeDraft);
            Assert.That(guest.Tab.Note, Is.EqualTo(""), "the code went to the host");
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("CONNECTING TO NORTH WOLF..."), "paired_with: the room entered");
            Assert.That(Until(() => guest.Tab.Note != "", 3.0), Is.True, "a wrong code was refused");
            Assert.That(guest.Tab.Note, Is.EqualTo("WRONG CODE: ASK FOR IT AGAIN"));
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("WRONG CODE: ASK FOR IT AGAIN"));
            Assert.That(guest.Tab.CodeDraft, Is.EqualTo(""));
            Assert.That(host.Flow.Calls.Count + guest.Flow.Calls.Count, Is.EqualTo(0), "no match");

            // A code that is not CODE_DIGITS long never leaves the phone.
            guest.Tab.ConnectTo(" 12 ");
            Assert.That(guest.Tab.Note, Is.EqualTo("THE CODE HAS 4 DIGITS"));
            Assert.That(guest.Lan.Cloud.Room, Is.EqualTo(""));

            // The right one: the host's player is asked first (main's ACCEPT), then both phones are in the session and the
            // match loads on both.
            guest.Tab.TypeCode(host.Lan.Code);
            guest.Tab.ConnectTo(guest.Tab.CodeDraft);
            Assert.That(guest.Tab.Note, Is.EqualTo(""));
            Assert.That(Until(() => host.Lan.Asking != null && guest.Lan.WaitingAccept, 5.0), Is.True, "the host's player is asked");
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("WAITING FOR NORTH WOLF TO ACCEPT...  YOUR TAG #" + guest.Lan.MyTag()));
            Assert.That(host.Tab.StatusText(), Is.EqualTo("ACCEPT OR NO? NO BY ITSELF IN 20 S"));
            Assert.That(host.Flow.Calls.Count + guest.Flow.Calls.Count, Is.EqualTo(0), "no match before ACCEPT");
            host.Tab.PressAccept();
            Assert.That(Until(() => host.Flow.Calls.Count > 0 && guest.Flow.Calls.Count > 0, 5.0), Is.True, "the match started on both");
            foreach (Phone p in new[] { host, guest })
            {
                string who = p == host ? "the host" : "the guest";
                Assert.That(p.Lan.Cloud.InSession, Is.True, who);
                Assert.That(p.Flow.Calls, Is.EqualTo(new[] { "arena" }), who + ": Loading.start_match, then the arena");
                Assert.That(p.Closes, Is.EqualTo(1), who + ": the window closed");
                Assert.That(p.Lobby.StartDisabled, Is.True, who + ": START greyed");
                Assert.That(p.State.TeamMatch.IsEmpty(), Is.True, who + ": the 1 vs 1");
                Assert.That(p.State.Online, Is.True, who + ": Game.online");
                Assert.That(p.Game.Sessions, Is.EqualTo(new[] { p.Lan }), who + ": Game.session = lan");
                Assert.That(p.State.RoomRules.IsEmpty(), Is.True, who + ": no room rules");
                Assert.That(p.Lan.Role, Is.EqualTo(""), who + ": discovery closed (lan.stop())");
                Assert.That(p.Lan.Cloud.Room, Is.EqualTo("lan"), who + ": the match's connection kept");
                Assert.That(p.Ended, Is.Empty, who);
            }
            Assert.That(host.Tab.StatusText(), Is.EqualTo("SOUTH WOLF IS JOINING..."));
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("CONNECTING TO NORTH WOLF..."));
            // The session holds while the arenas load (the match's own traffic is the arena's: duelnet).
            for (int i = 0; i < 60; i++)
                Frame();
            Assert.That(host.Lan.Cloud.InSession && guest.Lan.Cloud.InSession, Is.True);
        }

        [Test]
        public void TheMatchStartShowsTheLobbysCardAndGoesStraightToTheArenaOnlyWithoutOne()
        {
            // lobby_lan.gd _on_session: Loading.start_match(lobby): the match card, which goes on to the arena itself.
            var flow = new ArenaFlow();
            LanMatchStart start = null;
            var seen = new List<string>();
            bool lobby = true;
            start = new LanMatchStart(() => seen.Add("closed"), flow, null, () =>
            {
                seen.Add(start.StartDisabled ? "card, START greyed" : "card, START not greyed");
                return lobby;
            });
            start.CloseModal();
            start.StartMatch();
            Assert.That(seen, Is.EqualTo(new[] { "closed", "card, START greyed" }));
            Assert.That(flow.Calls, Is.Empty, "the card loads the arena when it has been seen");
            Assert.That(start.StartDisabled, Is.True);
            lobby = false;                           // (no lobby to show it on)
            start.StartMatch();
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena" }));
        }

        // ---------------------------------------------------------------- the texts, the status line, the signature

        [Test]
        public void TheTextsAreLobbyLansOwn()
        {
            Assert.That(LanTexts.GUIDE, Is.EqualTo("One phone: turn on hotspot. Other phone: join it and TURN MOBILE DATA OFF. VPN off on both. "
                + "Keep the phone's microphone access on and allow the mic in SETTINGS > SOUND > VOICE CHAT > Mic test "
                + "before a match. (The same Wi-Fi works too.)"));
            Assert.That(LanTexts.CodeLine("0427"), Is.EqualTo("CODE  0427"));
            Assert.That(LanTexts.CodeLine(""), Is.EqualTo("CODE  ----"), "before the code is made");
            Assert.That(LanTexts.Tell("NORTH WOLF", "0A1B2C3D"),
                Is.EqualTo("Tell the other player this code. They tap JOIN, pick NORTH WOLF #0A1B2C3D and type it."));
            Assert.That(LanTexts.YourTag("0A1B2C3D"), Is.EqualTo("YOUR TAG  #0A1B2C3D"));
            Assert.That(LanTexts.CheckTag("NORTH WOLF", "0a1b2c3d4e5f"), Is.EqualTo("CHECK: NORTH WOLF'S SCREEN SHOWS #0A1B2C3D"), "Cloud.friend_code");
            Assert.That(LanTexts.CodeHint("NORTH WOLF"), Is.EqualTo("NORTH WOLF'S CODE"));
            Assert.That(LanTexts.HostRow("NORTH WOLF", "0a1b2c3d4e5f"), Is.EqualTo("NORTH WOLF   #0A1B2C3D"), "Cloud.friend_code");
            Assert.That(LanTexts.CodeDigits(), Is.EqualTo("THE CODE HAS 4 DIGITS"));
            Assert.That(LanTexts.PairFailed("code"), Is.EqualTo("WRONG CODE: ASK FOR IT AGAIN"));
            Assert.That(LanTexts.PairFailed("busy"), Is.EqualTo("THAT GAME IS BUSY"));
            Assert.That(LanTexts.PairFailed("gone"), Is.EqualTo("THE OTHER PHONE WENT AWAY - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"));
            Assert.That(LanTexts.PairFailed("bad"), Is.EqualTo("THE OTHER PHONE WENT AWAY - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"), "anything else");
            Assert.That(LanTexts.InviteFailed("NORTH WOLF"), Is.EqualTo("NORTH WOLF COULD NOT BE REACHED - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"));
            Assert.That(LanTexts.COULD_NOT_CONNECT, Is.EqualTo("COULD NOT CONNECT - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"));
            Assert.That(LanTexts.Ended("left"), Is.EqualTo("THE OTHER PLAYER LEFT"));
            Assert.That(LanTexts.Ended("connection lost"), Is.EqualTo("CONNECTION LOST"));
            // (Unity only: gap_lan_page.txt) what the phone itself tells of what is in the way
            Assert.That(LanTexts.NetHint(LanAddresses.HINT_VPN),
                Is.EqualTo("A VPN IS ON: turn it off on this phone, or the two phones may not find each other."));
            Assert.That(LanTexts.NetHint(LanAddresses.HINT_MOBILE),
                Is.EqualTo("MOBILE DATA IS IN USE: turn it off on this phone, or it may not find the other one on this Wi-Fi."));
            Assert.That(LanTexts.NetHint(""), Is.EqualTo(""));
            Assert.That(LanTexts.Connecting("NORTH WOLF"), Is.EqualTo("CONNECTING TO NORTH WOLF..."));
            Assert.That(LanTexts.Joining("SOUTH WOLF"), Is.EqualTo("SOUTH WOLF IS JOINING..."));
            // The host's ACCEPT (main a685a805's lobby_lan.gd, the 21 Dec LAN fixes).
            Assert.That(LanTexts.ACCEPT, Is.EqualTo("ACCEPT"));
            Assert.That(LanTexts.NO, Is.EqualTo("NO"));
            Assert.That(LanTexts.Asks("SOUTH WOLF", "f0e1d2c3b4a5"), Is.EqualTo("SOUTH WOLF  #F0E1D2C3 WANTS TO PLAY"), "Cloud.friend_code");
            Assert.That(LanTexts.WaitingAccept("NORTH WOLF", "0A1B2C3D"), Is.EqualTo("WAITING FOR NORTH WOLF TO ACCEPT...  YOUR TAG #0A1B2C3D"));
            Assert.That(LanTexts.AcceptOrNo(20), Is.EqualTo("ACCEPT OR NO? NO BY ITSELF IN 20 S"));
            Assert.That(LanTexts.Locked(12), Is.EqualTo("SOMEONE TYPED A WRONG CODE 5 TIMES. NEW CODE BELOW; NEW TRIES IN 12 S. "
                + "IF IT KEEPS HAPPENING, USE A PHONE'S HOTSPOT"));
            Assert.That(LanTexts.PairFailed("declined", "NORTH WOLF"), Is.EqualTo("NORTH WOLF SAID NO"));
            Assert.That(LanTexts.PairFailed("slow", "NORTH WOLF"), Is.EqualTo("NORTH WOLF DID NOT ACCEPT IN TIME: TRY AGAIN"));
            Assert.That(LanTexts.PairFailed("declined"), Is.EqualTo("THE HOST SAID NO"), "a host whose name this phone does not know");
            Assert.That(LanTexts.NoAnswerInTime("SOUTH WOLF"), Is.EqualTo("NO ANSWER IN TIME: SOUTH WOLF CAN ASK AGAIN"));
            Assert.That(LanTexts.StoppedAsking("SOUTH WOLF"), Is.EqualTo("SOUTH WOLF STOPPED ASKING"));
            // Unity only (the 21 Dec LAN fixes; main says THAT GAME IS BUSY and THE OTHER PHONE WENT AWAY there): the host's
            // lock and a port that did not open
            Assert.That(LanTexts.LockedOut(), Is.EqualTo("TOO MANY WRONG CODES: WAIT 30 S, ASK FOR THE NEW CODE"));
            Assert.That(LanTexts.PairFailed("locked", "NORTH WOLF"), Is.EqualTo(LanTexts.LockedOut()));
            Assert.That(LanTexts.PairFailed("port"), Is.EqualTo("COULD NOT OPEN THE GAME HERE: TRY AGAIN"));
            // Another version of the game (main's; the words themselves: LanGoldenTests, asked of the real game).
            Assert.That(LanTexts.UPDATE_NEEDED, Is.EqualTo("UPDATE NEEDED"));
            Assert.That(LanTexts.UpdateText(4, "1.14.1", 100), Is.EqualTo("OLDER GAME (1.14.1): UPDATE THAT PHONE"));
            Assert.That(LanTexts.UpdateText(101, "", 100), Is.EqualTo("NEWER GAME: UPDATE THIS PHONE"));
            Assert.That(LanTexts.UpdateText(101, null, 100), Is.EqualTo("NEWER GAME: UPDATE THIS PHONE"));
            Assert.That(LanTexts.PairFailed("version", "NORTH WOLF"), Is.EqualTo("UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME"));
        }

        // Tools/ported_from/gap_lan_page.txt, ONE EMPTY LIST IS NO ANSWER: the page tells a player to turn the hotspot on only
        // when the phone's own list says that it is off.
        [Test]
        public void AListOfAddressesThatCouldNotBeReadIsNotTakenForNoWifi()
        {
            var phone = new FakeLanNet(net, HostIp);
            var files = new MemoryFileStore();
            var lan = new Lan(phone, clock, files, new GameState(files, clock, null, log), null, log, null);
            Assert.That(LanTab.NotOnWifi(lan), Is.False, "on Wi-Fi");
            phone.Addresses = new[] { "127.0.0.1", "192.0.0.4", "fe80:0:0:0:0:0:0:1" };
            Assert.That(LanTab.NotOnWifi(lan), Is.True, "neither Wi-Fi nor hotspot");
            phone.Addresses = new string[0];
            Assert.That(LanTab.NotOnWifi(lan), Is.False, "the system gave no list: its own hotspot may be on");
            phone.Addresses = new[] { "192.168.1.10" };
            Assert.That(LanTab.NotOnWifi(lan), Is.False, "Android alone tells of a Wi-Fi");
            phone.Addresses = new[] { "127.0.0.1" };
            lan.Autotest = "lan";
            Assert.That(LanTab.NotOnWifi(lan), Is.False, "an automated run plays on 127.0.0.1");
        }

        [Test]
        public void TwoVersionsOfTheGameSayWhyOnBothPages()
        {
            // Main's lobby_lan.gd (E8), a Godot phone (protocol 4, version 1.14.1) and this game's: before, both pages waited
            // for ever and the JOIN's said to look at the hotspot.
            TwoPhones();
            host.Lan.Proto = 4;
            host.Lan.Version = "1.14.1";
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId) && host.Lan.OtherVersionLooking(), 3.0), Is.True);
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME"));
            Assert.That(host.Tab.StatusText(), Is.EqualTo("A PHONE WITH ANOTHER VERSION IS LOOKING: BOTH PHONES NEED THE SAME UPDATE."));
            Assert.That(guest.Tab.Signature(), Is.EqualTo("join||||false|" + hostId + ":NORTH WOLF:true"));
            Assert.That(LanTexts.UpdateText((GDict)guest.Lan.Hosts[hostId], guest.Lan.Proto), Is.EqualTo("OLDER GAME (1.14.1): UPDATE THAT PHONE"));
            for (int i = 0; i < (int)(LanTab.NOTHING_FOUND_MS / 16) + 60; i++)
                Frame();
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME"), "not the hotspot hint, however long");
            // It has no code field, whoever picks it (a game that was this version's when it was picked).
            guest.Tab.Pick(hostId);
            Assert.That(guest.Tab.CodeFieldShown(guest.Lan), Is.False);
            guest.Tab.ConnectTo(host.Lan.Code);
            Assert.That(guest.Lan.Cloud.Room, Is.EqualTo(""), "nothing connects");
            guest.Tab.Note = "";
            // A game this phone can join beside it: the line is about that one.
            Phone third = MakePhone("192.168.1.30", "key3_private", "EAST WOLF");
            third.Tab.PressHost();
            Assert.That(Until(() => { third.Lan.Process(0.016); return guest.Lan.Hosts.Count == 2; }, 3.0), Is.True);
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("TAP A GAME, THEN TYPE ITS CODE"));
            // A note comes before the host's line; the line goes once nobody of another version looks any more.
            host.Tab.Note = "THAT GAME IS BUSY";
            Assert.That(host.Tab.StatusText(), Is.EqualTo("THAT GAME IS BUSY"));
            host.Tab.Note = "";
            guest.Tab.PressCancel();
            Assert.That(Until(() => host.Tab.StatusText() == "WAITING FOR THE OTHER PHONE...", (Lan.HOST_TIMEOUT_MS + 1000) / 1000.0), Is.True);
            third.Lan.Stop();
        }

        [Test]
        public void ARefusalForAnotherVersionSaysWhichPhoneNeedsTheUpdate()
        {
            TwoPhones();
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            host.Lan.Proto = Lan.PROTOCOL + 1;           // (a later build that lists itself under this one's number refuses this one)
            host.Lan.Version = "1.16.0";
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            Assert.That(Until(() => guest.Tab.Note != "", 3.0), Is.True);
            Assert.That(guest.Tab.Note, Is.EqualTo("NEWER GAME (1.16.0): UPDATE THIS PHONE"));
            Assert.That(host.Tab.StatusText(), Is.EqualTo("A PHONE WITH ANOTHER VERSION IS LOOKING: BOTH PHONES NEED THE SAME UPDATE."));
            // A host that gives the reason alone.
            guest.Lan.RefusedProto = -1;
            guest.Tab.OnPairFailed("version");
            Assert.That(guest.Tab.Note, Is.EqualTo("UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME"));
        }

        [Test]
        public void EachPlayerCanCheckTheOtherScreensTagBeforeTheMatch()
        {
            // Main's lobby_lan.gd build: two phones may carry one name; the tag (the start of the player ID) tells them apart.
            // What one screen says of the other phone is what that phone's own screen shows.
            TwoPhones();
            Phone twin = MakePhone("192.168.1.30", "key3_private", "NORTH WOLF");     // (another host of the same name)
            twin.Tab.PressHost();
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => { twin.Lan.Process(0.016); return guest.Lan.Hosts.Count == 2; }, 3.0), Is.True);
            string onHost = LanTexts.YourTag(host.Lan.MyTag());
            Assert.That(onHost, Is.Not.EqualTo(LanTexts.YourTag(twin.Lan.MyTag())));
            string tag = onHost.Substring("YOUR TAG  ".Length);
            Assert.That(tag, Has.Length.EqualTo(9), "# and eight letters");
            Assert.That(LanTexts.HostRow(LanTab.HostName(guest.Lan, hostId), hostId), Does.EndWith("   " + tag), "the row to tap");
            Assert.That(LanTexts.Tell(host.Tab.PlayerName, host.Lan.MyTag()), Does.Contain("pick NORTH WOLF " + tag + " and type it"));
            guest.Tab.Pick(hostId);
            Assert.That(LanTexts.CheckTag(LanTab.HostName(guest.Lan, hostId), guest.Tab.Picked), Is.EqualTo("CHECK: NORTH WOLF'S SCREEN SHOWS " + tag));
            guest.Tab.ConnectTo(host.Lan.Code);
            Assert.That(Until(() => host.Lan.Asking != null && guest.Lan.WaitingAccept, 5.0), Is.True);
            string mine = "#" + guest.Lan.MyTag();
            Assert.That(guest.Tab.StatusText(), Does.EndWith("YOUR TAG " + mine));
            GDict who = host.Lan.Asking.Who;
            Assert.That(LanTexts.Asks(GV.Str(who["name"]), GV.Str(who["id"])), Is.EqualTo("SOUTH WOLF  " + mine + " WANTS TO PLAY"));
            twin.Lan.Stop();
        }

        [Test]
        public void WhileAPaidMatchHoldsThisPhoneHostAndJoinOnlySayWhy()
        {
            // server_api.gd local_match_why (G1): in a paid room, or with its START gone and its match not begun, the match
            // that costs money comes first: its host may START meanwhile, and a player away from it loses the fee.
            Assert.That(LanTexts.PAID_ROOM, Is.EqualTo("YOU ARE IN A PAID ROOM: LEAVE IT FIRST."));
            Assert.That(LanTexts.PAID_WAIT, Is.EqualTo("YOUR PAID MATCH HAS NOT STARTED: TAP START IN THE ROOM AGAIN, OR LEAVE THE ROOM. IF NOBODY PLAYS IT, EVERY ENTRY FEE COMES BACK BY ITSELF."));
            TwoPhones();
            host.Tab.Service();
            foreach (string why in new[] { LanTexts.PAID_ROOM, LanTexts.PAID_WAIT })
            {
                host.Game.Why = why;
                Assert.That(host.Tab.StatusText(), Is.EqualTo(why), "said before any tap");
                int redraws = host.Window.Redraws;
                host.Tab.PressHost();
                Assert.That(host.Lan.Role, Is.EqualTo(""), "HOST does nothing");
                Assert.That(host.Lan.GettingReady(), Is.False);
                Assert.That(host.Tab.StatusText(), Is.EqualTo(why));
                host.Tab.Picked = "somebody";
                host.Tab.PressJoin();
                Assert.That(host.Lan.Role, Is.EqualTo(""), "JOIN does nothing");
                Assert.That(host.Tab.Picked, Is.EqualTo(""));
                Assert.That(host.Tab.StatusText(), Is.EqualTo(why));
                Assert.That(host.Window.Redraws, Is.EqualTo(redraws + 2));
            }
            // Out of the paid room: the line goes, HOST opens.
            host.Game.Why = "";
            Assert.That(host.Tab.StatusText(), Is.EqualTo("PLAY WITHOUT INTERNET"), "nothing left of it");
            host.Tab.PressHost();
            Assert.That(host.Lan.Role, Is.EqualTo("host"));
        }

        [Test]
        public void APairingThatCompletesWhileAPaidMatchHoldsThisPhoneIsLeft()
        {
            // lobby_lan.gd _on_session: the other phone is told, no match loads here and Game.session stays as it was
            TwoPhones();
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            Accept();
            host.Game.Why = LanTexts.PAID_ROOM;
            Assert.That(Until(() => host.Ended.Count > 0 && guest.Ended.Count > 0, 5.0), Is.True, "both sessions are over");
            Assert.That(host.Ended, Is.EqualTo(new[] { "left" }));
            Assert.That(host.Tab.Note, Is.EqualTo(LanTexts.PAID_ROOM), "why, not THE OTHER PLAYER LEFT");
            Assert.That(host.Tab.StatusText(), Is.EqualTo(LanTexts.PAID_ROOM));
            Assert.That(host.Flow.Calls, Is.Empty, "no match");
            Assert.That(host.Game.Sessions, Is.Empty);
            Assert.That(host.State.Online, Is.False);
            Assert.That(host.Lobby.StartDisabled, Is.False, "START as it was");
            Assert.That(host.Closes, Is.EqualTo(0), "the page stays");
            Assert.That(guest.Ended, Is.EqualTo(new[] { "left" }), "the other phone is told");
        }

        [Test]
        public void TheNotesOfAConnectionThatFailedNameTheSettingsTheGuideNames()
        {
            // The 21 Dec LAN fixes: on a hotspot without internet a joining phone with mobile data (or a VPN) on sends
            // its connection elsewhere. The guide says so, and so does each note of a JOIN that did not get through.
            Assert.That(LanTexts.GUIDE, Does.Contain("TURN MOBILE DATA OFF").And.Contain("VPN off on both"));
            Assert.That(LanTexts.RETRY_HINT, Is.EqualTo(" - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"));
            foreach (string note in new[] { LanTexts.COULD_NOT_CONNECT, LanTexts.PairFailed("gone"), LanTexts.InviteFailed("NORTH WOLF") })
                Assert.That(note, Does.EndWith(LanTexts.RETRY_HINT), note);
            // A note that is no connection problem says only its own.
            foreach (string note in new[] { LanTexts.WRONG_CODE, LanTexts.BUSY, LanTexts.GAME_GONE, LanTexts.CodeDigits(), LanTexts.Ended("left") })
                Assert.That(note, Does.Not.Contain("MOBILE DATA"), note);
        }

        [Test]
        public void TheStatusLineSaysWhatThisPhoneDoesAndTheNoteComesFirst()
        {
            TwoPhones();
            host.Tab.Note = "THAT GAME IS BUSY";
            Assert.That(host.Tab.StatusText(), Is.EqualTo("THAT GAME IS BUSY"), "Game.lan null: the note");
            host.Tab.Note = "";
            host.Tab.Service();
            Assert.That(host.Tab.StatusText(), Is.EqualTo("PLAY WITHOUT INTERNET"), "neither HOST nor JOIN");
            Assert.That(host.Tab.Signature(), Is.EqualTo("||||false"));
            host.Tab.PressHost();
            Assert.That(host.Tab.Signature(), Is.EqualTo("host|" + host.Lan.Code + "|||false"));
            host.Tab.Note = "NORTH WOLF COULD NOT BE REACHED";
            Assert.That(host.Tab.StatusText(), Is.EqualTo("NORTH WOLF COULD NOT BE REACHED"), "the note before WAITING");

            // HOST before this phone's key is ready (a first run that never went online): GETTING READY.
            Phone keyless = MakePhone("192.168.1.30", null, "EAST WOLF");
            keyless.Tab.PressHost();
            Assert.That(keyless.Tab.Note, Is.EqualTo(""), "host() said yes: it will open once the key is there");
            Assert.That(keyless.Lan.Role, Is.EqualTo(""));
            Assert.That(keyless.Lan.GettingReady(), Is.True);
            Assert.That(keyless.Tab.StatusText(), Is.EqualTo("GETTING READY..."));
            Assert.That(keyless.Tab.Signature(), Is.EqualTo("||||true"));
            Assert.That(LanTab.Choosing(keyless.Lan), Is.False, "no HOST / JOIN while it gets ready: CANCEL");
        }

        [Test]
        public void TenSecondsOfJoinWithNoGameListedSayWhatToCheck()
        {
            // [Unity only: the 21 Dec LAN fixes] lobby_lan.gd says LOOKING FOR GAMES... for as long as nothing is listed.
            Assert.That(LanTexts.NOTHING_FOUND, Is.EqualTo("SAME HOTSPOT? OTHER PHONE ON HOST? PUBLIC WI-FI BLOCKS PHONES: USE A HOTSPOT"));
            Assert.That(LanTab.NOTHING_FOUND_MS, Is.EqualTo(10000));
            TwoPhones();
            guest.Tab.PressJoin();
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("LOOKING FOR GAMES..."));
            Assert.That(Until(() => guest.Lan.NothingFoundMs() >= LanTab.NOTHING_FOUND_MS - 100, 11.0), Is.True);
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("LOOKING FOR GAMES..."), "not before 10 s");
            Assert.That(Until(() => guest.Lan.NothingFoundMs() >= LanTab.NOTHING_FOUND_MS, 1.0), Is.True);
            Assert.That(guest.Tab.StatusText(), Is.EqualTo(LanTexts.NOTHING_FOUND), "10 s of JOIN and no game listed");

            // A game listed: no hint.
            host.Tab.PressHost();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("TAP A GAME, THEN TYPE ITS CODE"));
            Assert.That(guest.Lan.NothingFoundMs(), Is.EqualTo(0));
            Frame();
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("TAP A GAME, THEN TYPE ITS CODE"), "while it is listed");

            // Its game gone (the host stopped): the 10 s count from then.
            host.Tab.PressCancel();
            Assert.That(Until(() => guest.Lan.Hosts.IsEmpty(), (Lan.HOST_TIMEOUT_MS + 1000) / 1000.0), Is.True);
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("LOOKING FOR GAMES..."), "its game just went");
            Assert.That(Until(() => guest.Tab.StatusText() == LanTexts.NOTHING_FOUND, 11.0), Is.True);
            Assert.That(guest.Lan.NothingFoundMs(), Is.InRange(LanTab.NOTHING_FOUND_MS, LanTab.NOTHING_FOUND_MS + 16));

            // A note comes first; CANCEL ends the look.
            guest.Tab.Note = LanTexts.GAME_GONE;
            Assert.That(guest.Tab.StatusText(), Is.EqualTo(LanTexts.GAME_GONE));
            guest.Tab.PressCancel();
            Assert.That(guest.Lan.NothingFoundMs(), Is.EqualTo(0));
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("PLAY WITHOUT INTERNET"));
        }

        // ---------------------------------------------------------------- the head's buttons

        [Test]
        public void HostAndJoinThatCannotOpenSaySoAndCancelGoesBack()
        {
            TwoPhones();
            // Another app holds the discovery port, and the next port the system would give: nothing opens.
            var other = new FakeUdp(net, HostIp);
            Assert.That(other.Bind((int)Lan.DISCOVERY_PORT), Is.EqualTo(0));
            var other2 = new FakeUdp(net, HostIp);
            Assert.That(other2.Bind(net.NextPort), Is.EqualTo(0));
            host.Tab.PressHost();
            Assert.That(host.Tab.Note, Is.EqualTo("COULD NOT OPEN THE GAME HERE: TRY AGAIN"));
            Assert.That(host.Lan.Role, Is.EqualTo(""));
            Assert.That(LanTab.Choosing(host.Lan), Is.True, "HOST and JOIN again");
            host.Tab.PressJoin();
            Assert.That(host.Tab.Note, Is.EqualTo("COULD NOT LOOK FOR GAMES HERE: TRY AGAIN"));
            Assert.That(host.Tab.StatusText(), Is.EqualTo("COULD NOT LOOK FOR GAMES HERE: TRY AGAIN"));
            other.Close();
            other2.Close();

            host.Tab.PressJoin();
            Assert.That(host.Tab.Note, Is.EqualTo(""), "JOIN works now");
            Assert.That(host.Lan.Role, Is.EqualTo("join"));
            host.Tab.Picked = "somebody";
            host.Tab.Note = "THAT GAME IS BUSY";
            int redraws = host.Window.Redraws;
            host.Tab.PressCancel();
            Assert.That(host.Lan.Role, Is.EqualTo(""), "CANCEL: discovery closed");
            Assert.That(host.Tab.Picked, Is.EqualTo(""));
            Assert.That(host.Tab.Note, Is.EqualTo(""));
            Assert.That(host.Window.Redraws, Is.EqualTo(redraws + 1));
            Assert.That(host.Tab.StatusText(), Is.EqualTo("PLAY WITHOUT INTERNET"));
        }

        [Test]
        public void ConnectSaysWhyACodeCannotGo()
        {
            TwoPhones();
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo("123");
            Assert.That(guest.Tab.Note, Is.EqualTo("THE CODE HAS 4 DIGITS"));
            guest.Tab.ConnectTo("12a4");
            Assert.That(guest.Tab.Note, Is.EqualTo("COULD NOT CONNECT - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"), "join() refused it, the host still listed");
            guest.Tab.Pick("0123456789abcdef");
            Assert.That(guest.Tab.Note, Is.EqualTo(""), "a tap on a host clears the note");
            guest.Tab.ConnectTo(host.Lan.Code);
            Assert.That(guest.Tab.Note, Is.EqualTo("THAT GAME IS GONE: TAP JOIN AGAIN"), "the picked host is not listed");
            Assert.That(guest.Tab.CodeFieldShown(guest.Lan), Is.False);
            Assert.That(guest.Lan.Cloud.Room, Is.EqualTo(""));
        }

        // ---------------------------------------------------------------- the Lan's signals

        [Test]
        public void TheLansSignalsLeaveTheirNote()
        {
            TwoPhones();
            guest.Tab.Service();
            guest.Tab.CodeDraft = "1234";
            int redraws = guest.Window.Redraws;
            guest.Tab.OnPairFailed("busy");
            Assert.That(guest.Tab.Note, Is.EqualTo("THAT GAME IS BUSY"));
            Assert.That(guest.Tab.CodeDraft, Is.EqualTo(""));
            guest.Tab.OnPairFailed("gone");
            Assert.That(guest.Tab.Note, Is.EqualTo("THE OTHER PHONE WENT AWAY - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"));
            guest.Tab.OnInviteFailed("NORTH WOLF");
            Assert.That(guest.Tab.Note, Is.EqualTo("NORTH WOLF COULD NOT BE REACHED - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"));
            guest.Tab.OnPairFailed("declined");
            Assert.That(guest.Tab.Note, Is.EqualTo("THE HOST SAID NO"), "no host said no yet: THE HOST");
            guest.Lan.RefusedBy = "NORTH WOLF";
            guest.Tab.OnPairFailed("slow");
            Assert.That(guest.Tab.Note, Is.EqualTo("NORTH WOLF DID NOT ACCEPT IN TIME: TRY AGAIN"), "the host that said no last (refused_by)");
            Assert.That(guest.Window.Redraws, Is.EqualTo(redraws + 5), "each one draws the tab again");

            guest.State.Online = true;
            guest.Tab.OnEnded("left");
            Assert.That(guest.Tab.Note, Is.EqualTo("THE OTHER PLAYER LEFT"));
            Assert.That(guest.State.Online, Is.False, "no match loading: offline again");
            guest.State.Online = true;
            guest.Lobby.StartDisabled = true;
            guest.Tab.OnEnded("connection lost");
            Assert.That(guest.Tab.Note, Is.EqualTo("CONNECTION LOST"));
            Assert.That(guest.State.Online, Is.True, "its match is loading: the arena finds the session gone");
            guest.State.Online = false;
            guest.Tab.OnEnded("left");
            Assert.That(guest.State.Online, Is.False);
        }

        [Test]
        public void TheHostsPlayerIsAskedAndEachWayTheAskEndsIsSaid()
        {
            // The 21 Dec LAN fixes (main a685a805's lobby_lan.gd, lan_check.gd's "accept" and "no"): a right code asks the
            // host's player first, the guest showing its own tag meanwhile; NO, no answer in time and a guest that gives
            // up each say so on the phone they reach.
            TwoPhones();
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            int redraws = host.Window.Redraws;
            Assert.That(Until(() => host.Lan.Asking != null && guest.Lan.WaitingAccept, 3.0), Is.True, "the host's player is asked");
            Assert.That(host.Window.Redraws, Is.GreaterThan(redraws), "ask_changed draws the tab again (the ask row)");
            string tag = guest.Lan.MyTag();
            Assert.That(tag, Is.EqualTo(GStr.ToUpper(GStr.Left(guest.Lan.Cloud.MyId, 8))), "the start of its player id, as JOIN lists a host");
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("WAITING FOR NORTH WOLF TO ACCEPT...  YOUR TAG #" + tag));
            GDict who = host.Lan.Asking.Who;
            Assert.That(LanTexts.Asks(GV.Str(who["name"]), GV.Str(who["id"])), Is.EqualTo("SOUTH WOLF  #" + tag + " WANTS TO PLAY"),
                "the prompt shows the tag the guest's screen shows");
            Assert.That(host.Tab.StatusText(), Is.EqualTo("ACCEPT OR NO? NO BY ITSELF IN 20 S"));
            host.Tab.Note = "THAT GAME IS BUSY";
            Assert.That(host.Tab.StatusText(), Is.EqualTo("ACCEPT OR NO? NO BY ITSELF IN 20 S"), "before the note");
            host.Tab.Note = "";
            Assert.That(Until(() => host.Tab.StatusText() == "ACCEPT OR NO? NO BY ITSELF IN 19 S", 2.0), Is.True, "it counts down");

            // NO: the guest hears who said no; this player's own tap leaves no note.
            host.Tab.PressDecline();
            Assert.That(host.Lan.Asking, Is.Null);
            Assert.That(host.Tab.Note, Is.EqualTo(""));
            Assert.That(host.Tab.StatusText(), Is.EqualTo("WAITING FOR THE OTHER PHONE..."));
            Assert.That(Until(() => guest.Tab.Note != "", 1.0), Is.True);
            Assert.That(guest.Tab.Note, Is.EqualTo("NORTH WOLF SAID NO"));
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("NORTH WOLF SAID NO"));

            // No answer in time: both phones say so.
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 2.0), Is.True, "listed again");
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            Assert.That(guest.Tab.Note, Is.EqualTo(""));
            Assert.That(Until(() => guest.Tab.Note != "", (Lan.ACCEPT_WAIT_MS + 2000) / 1000.0), Is.True);
            Assert.That(guest.Tab.Note, Is.EqualTo("NORTH WOLF DID NOT ACCEPT IN TIME: TRY AGAIN"));
            Assert.That(host.Tab.Note, Is.EqualTo("NO ANSWER IN TIME: SOUTH WOLF CAN ASK AGAIN"));
            Assert.That(host.Tab.StatusText(), Is.EqualTo("NO ANSWER IN TIME: SOUTH WOLF CAN ASK AGAIN"));

            // A guest that gives up (CANCEL while it waits): the host's player is told; a new ask clears the note first.
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 2.0), Is.True);
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            Assert.That(Until(() => host.Lan.Asking != null, 3.0), Is.True);
            Assert.That(host.Tab.Note, Is.EqualTo(""), "a guest asks: the note goes");
            guest.Tab.PressCancel();
            Assert.That(Until(() => host.Lan.Asking == null, 1.0), Is.True);
            Assert.That(host.Tab.Note, Is.EqualTo("SOUTH WOLF STOPPED ASKING"));
            Assert.That(host.Flow.Calls.Count + guest.Flow.Calls.Count, Is.EqualTo(0), "no match");
        }

        [Test]
        public void TooManyWrongCodesTellTheHostsPlayerWhyTheCodeChanged()
        {
            // The 21 Dec LAN fixes (main's line_for and lan_unit_check.gd S3): MAX_TRIES wrong codes make a new code and no
            // try is checked for LOCK_MS; the host's player is told why.
            TwoPhones();
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            string first = host.Lan.Code, nonce = host.Lan.Nonce;
            for (int i = 0; i < Lan.MAX_TRIES; i++)
            {
                guest.Tab.Pick(hostId);
                guest.Tab.ConnectTo(Wrong(first));
                Assert.That(Until(() => guest.Tab.Note != "", 3.0), Is.True, "wrong code " + (i + 1));
                Assert.That(guest.Tab.Note, Is.EqualTo("WRONG CODE: ASK FOR IT AGAIN"));
                if (i < Lan.MAX_TRIES - 1)
                    Assert.That(host.Tab.StatusText(), Is.EqualTo("WAITING FOR THE OTHER PHONE..."), "no lock before the last one");
            }
            Assert.That(host.Lan.Nonce, Is.Not.EqualTo(nonce), "a new code (and nonce)");
            Assert.That(host.Tab.StatusText(), Is.EqualTo("SOMEONE TYPED A WRONG CODE 5 TIMES. NEW CODE BELOW; NEW TRIES IN 30 S. "
                + "IF IT KEEPS HAPPENING, USE A PHONE'S HOTSPOT"));
            host.Tab.Note = "THAT GAME IS BUSY";
            Assert.That(host.Tab.StatusText(), Does.StartWith("SOMEONE TYPED A WRONG CODE 5 TIMES."), "before the note");
            host.Tab.Note = "";
            host.Lan.LockUntil = clock.TicksMs + 12000;
            Assert.That(host.Tab.StatusText(), Is.EqualTo("SOMEONE TYPED A WRONG CODE 5 TIMES. NEW CODE BELOW; NEW TRIES IN 12 S. "
                + "IF IT KEEPS HAPPENING, USE A PHONE'S HOTSPOT"));
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("WRONG CODE: ASK FOR IT AGAIN"), "the guest's line is its own");
            // Unity only (the 21 Dec LAN fixes; main answers "busy": THAT GAME IS BUSY): the new code typed while the host
            // checks no try tells the guest why
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId) && GV.Str(((GDict)guest.Lan.Hosts[hostId])["nonce"]) == host.Lan.Nonce, 3.0),
                Is.True, "the new code's beacon heard");
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            Assert.That(Until(() => guest.Tab.Note == LanTexts.LockedOut(), 3.0), Is.True, guest.Tab.Note);
            Assert.That(guest.Tab.StatusText(), Is.EqualTo("TOO MANY WRONG CODES: WAIT 30 S, ASK FOR THE NEW CODE"));
            Assert.That(host.Lan.Tries, Is.EqualTo(0), "not counted");
            Assert.That(Until(() => host.Lan.LockLeftS() == 0, 13.0), Is.True);
            Assert.That(host.Tab.StatusText(), Is.EqualTo("WAITING FOR THE OTHER PHONE..."), "the lock over");
        }

        [Test]
        public void ATapThatWaitedForTheKeyAndCouldNotOpenGetsThatTapsNote()
        {
            // Unity only (the 21 Dec LAN fixes; main says "gone": THE OTHER PHONE WENT AWAY): HOST or JOIN tapped while the
            // key is still being made, its port taken meanwhile: the note the same tap gets when it cannot open at once
            host = MakePhone(HostIp, null, "NORTH WOLF");
            host.Tab.PressHost();
            Assert.That(host.Lan.GettingReady(), Is.True);
            var otherApp = new FakeLanNet(net, HostIp);
            for (long p = Lan.GAME_PORT; p < Lan.GAME_PORT + 6; p++)
                Assert.That(((FakeTcpServer)otherApp.NewTcpServer()).Listen((int)p), Is.EqualTo(0));
            host.Lan.Cloud.UseKey(LanGolden.Key("key1_private"));
            Frame();
            Assert.That(host.Lan.GettingReady(), Is.False);
            Assert.That(host.Tab.Note, Is.EqualTo("COULD NOT OPEN THE GAME HERE: TRY AGAIN"));

            guest = MakePhone(GuestIp, null, "SOUTH WOLF");
            guest.Tab.PressJoin();
            var thief = (FakeUdp)new FakeLanNet(net, GuestIp).NewUdp();
            Assert.That(thief.Bind((int)Lan.DISCOVERY_PORT), Is.EqualTo(0));
            net.NextPort = (int)Lan.DISCOVERY_PORT;        // (bind(0) gets that one too: refused)
            guest.Lan.Cloud.UseKey(LanGolden.Key("key2_private"));
            Frame();
            Assert.That(guest.Lan.GettingReady(), Is.False);
            Assert.That(guest.Tab.Note, Is.EqualTo("COULD NOT LOOK FOR GAMES HERE: TRY AGAIN"));
        }

        [Test]
        public void ASessionWhileAMatchAgainstTheBotLoadsIsLeft()
        {
            TwoPhones();
            host.Lobby.StartDisabled = true;           // (START was tapped: a match against the bot is loading)
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            Accept();
            Assert.That(Until(() => host.Ended.Count > 0, 5.0), Is.True, "the host's session ended");
            Assert.That(host.Ended, Is.EqualTo(new[] { "left" }), "lan.end_session(\"left\"): the other phone is told");
            Assert.That(host.Flow.Calls, Is.Empty, "no LAN match over the bot's");
            Assert.That(host.Closes, Is.EqualTo(0));
            Assert.That(host.Game.Sessions, Is.Empty);
            Assert.That(host.State.Online, Is.False);
            Assert.That(host.Lan.Cloud.InSession, Is.False);
            Assert.That(Until(() => guest.Ended.Count > 0, 5.0), Is.True, "the guest hears it");
            Assert.That(guest.Tab.Note, Is.EqualTo("THE OTHER PLAYER LEFT"));
        }

        // ---------------------------------------------------------------- the tab closing, the lobby leaving

        [Test]
        public void ClosingTheTabStopsHostAndJoinButNotAMatch()
        {
            TwoPhones();
            host.Tab.OnTabClosed();
            Assert.That(host.Lan.Role, Is.EqualTo(""), "nothing was open (Game.lan null)");
            host.Tab.PressHost();
            host.Tab.Picked = "x";
            host.Tab.OnTabClosed();
            Assert.That(host.Lan.Role, Is.EqualTo(""), "HOST stopped");
            Assert.That(host.Lan.Code, Is.EqualTo(""));
            Assert.That(host.Tab.Picked, Is.EqualTo(""));

            // A match going on keeps its connection.
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            Accept();
            Assert.That(Until(() => host.Lan.Cloud.InSession && guest.Lan.Cloud.InSession, 5.0), Is.True);
            guest.Tab.OnTabClosed();
            Assert.That(guest.Lan.Cloud.InSession, Is.True, "in_session: nothing stops");
            Assert.That(guest.Lan.Cloud.Room, Is.EqualTo("lan"));
        }

        [Test]
        public void TheLobbyLeavingStopsDiscoveryAndTheTabNoLongerListens()
        {
            TwoPhones();
            host.Tab.OnLobbyExit();
            Assert.That(host.Tab.Window, Is.Null, "Game.lan null: only the window let go");
            host.Tab.Window = host.Window;
            host.Tab.PressHost();
            Assert.That(host.Tab.Connected, Is.True);
            host.Tab.OnLobbyExit();
            Assert.That(host.Lan.Role, Is.EqualTo(""), "discovery stopped");
            Assert.That(host.Tab.Connected, Is.False, "its handlers are off the Lan");
            Assert.That(host.Tab.Window, Is.Null);
            // The Lan's signals reach the tab no more (code_changed: a new code).
            host.Tab.Window = host.Window;
            int redraws = host.Window.Redraws;
            Assert.That(host.Lan.Host(), Is.True);
            Assert.That(host.Window.Redraws, Is.EqualTo(redraws), "code_changed is not heard");
            host.Lan.Asking = new LanAsking(new FakeTcp(net, "192.168.1.30"), null, new GDict { ["name"] = "THIRD" }, null, null, 0);
            host.Lan.EndAsk("");
            Assert.That(host.Window.Redraws, Is.EqualTo(redraws), "ask_changed is not heard");
            host.Lan.Stop();
            // The next tab opening listens again.
            host.Tab.Service();
            Assert.That(host.Tab.Connected, Is.True);
            Assert.That(host.Lan.Host(), Is.True);
            Assert.That(host.Window.Redraws, Is.EqualTo(redraws + 1), "code_changed heard");
            host.Lan.Stop();
        }

        // ---------------------------------------------------------------- the lobby's stand-in

        [Test]
        public void TheMatchStartWithoutTheLobbysSeamClosesTheWindowAndLoadsTheArena()
        {
            int closes = 0;
            var flow = new ArenaFlow();
            var start = new LanMatchStart(() => closes++, flow);
            Assert.That(start.StartDisabled, Is.False);
            start.CloseModal();
            Assert.That(closes, Is.EqualTo(1));
            Assert.That(flow.Calls, Is.Empty);
            start.StartMatch();
            Assert.That(start.StartDisabled, Is.True, "START greyed while the match loads");
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena" }), "SceneFlow.GotoArena");
            new LanMatchStart(null, flow).CloseModal();
            Assert.Throws<ArgumentNullException>(() => new LanMatchStart(null, null));
        }

        [Test]
        public void TheMatchStartReadsTheLobbysStartEachTime()
        {
            var flow = new ArenaFlow();
            bool loading = false;
            var start = new LanMatchStart(null, flow, () => loading);
            Assert.That(start.StartDisabled, Is.False);
            loading = true;                                    // (START tapped: a match against the bot is loading)
            Assert.That(start.StartDisabled, Is.True, "the lobby's START greyed");
            loading = false;
            Assert.That(start.StartDisabled, Is.False, "and enabled again");
            start.StartMatch();
            Assert.That(start.StartDisabled, Is.True, "its own match loading");
            start.StartDisabled = false;
            Assert.That(start.StartDisabled, Is.False);
        }

        [Test]
        public void APairingWhileTheLobbysStartIsGreyedIsLeft()
        {
            TwoPhones();
            bool loading = true;                               // (START tapped on the host: a match against the bot loads)
            host.Lobby = new LanMatchStart(() => host.Closes++, host.Flow, () => loading);
            host.Tab = new LanTab(host.Window, host.Lobby, host.Game);
            host.Tab.PressHost();
            guest.Tab.PressJoin();
            string hostId = host.Lan.Cloud.MyId;
            Assert.That(Until(() => guest.Lan.Hosts.Has(hostId), 3.0), Is.True);
            guest.Tab.Pick(hostId);
            guest.Tab.ConnectTo(host.Lan.Code);
            Accept();
            Assert.That(Until(() => host.Ended.Count > 0, 5.0), Is.True, "the host's session ended");
            Assert.That(host.Ended, Is.EqualTo(new[] { "left" }), "lan.end_session(\"left\"): the other phone is told");
            Assert.That(host.Flow.Calls, Is.Empty, "no LAN match over the bot's");
            Assert.That(host.Game.Sessions, Is.Empty);
            Assert.That(Until(() => guest.Ended.Count > 0, 5.0), Is.True, "the guest hears it");
            Assert.That(guest.Tab.Note, Is.EqualTo("THE OTHER PLAYER LEFT"));
            host.Lan.Stop();
            guest.Lan.Stop();
        }
    }
}
