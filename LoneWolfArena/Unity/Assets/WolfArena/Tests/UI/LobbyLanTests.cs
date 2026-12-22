// The lan lane, STEP 3: PLAY WITHOUT INTERNET's controls and page (Screens/Lan: LobbyLan = scripts/lobby_lan.gd's build and
// fill, LanPage = lobby_friends.gd's "local" page) in a bare host's popup stack (CoinsFrame), over a Lan whose network
// opens nothing (no socket in this test: HOST and JOIN that would open one are the engine-free LanTabTests' and the
// loopback LanLoopbackTests'): Godot's node names, texts, sizes and styles, what a tap on each does, the code field's
// digits, the status line and the list kept current (every 0.4 s, and drawn again when what it shows changed), HOST /
// JOIN stopped once the page is gone, and the match start going to the arena. The 21 Dec LAN fixes: the host's ask row
// (main a685a805's lobby_lan.gd: LanAsk, LanAccept, LanDecline) and what its two buttons do. Main a404eb58's: the rows of
// games of another version (UPDATE NEEDED, LanUpdate_<n>) and the host's line about one, and the tags (LanTag, the tag in
// what to tell, LanCheckTag).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class LobbyLanTests
    {
        /// <summary>A UDP socket that never binds (another app holds every port): nothing opens.</summary>
        sealed class DeadUdp : IUdpPeer
        {
            public int Bind(int port, string bindAddress = "*", int recvBufSize = 65536) => 2;
            public bool IsBound() => false;
            public void Close() { }
            public int SetDestAddress(string host, int port) => 0;
            public int PutPacket(byte[] data) => 1;
            public int GetAvailablePacketCount() => -1;
            public byte[] GetPacket() => Array.Empty<byte>();
            public string GetPacketIp() => "";
            public int GetPacketPort() => 0;
            public int GetLocalPort() => 0;
            public void SetBroadcastEnabled(bool on) { }
            public int JoinMulticastGroup(string address, string interfaceName) => 0;
            public int LeaveMulticastGroup(string address, string interfaceName) => 0;
        }

        /// <summary>The phone's network as the test sets it: its addresses, what Android says is in the way; no socket ever
        /// opens.</summary>
        sealed class NoNet : ILanNet, ILanPhone
        {
            public string[] Addresses = { "127.0.0.1", "192.168.1.20" };
            public string Hinted = "";
            public void Look() { }
            public string Hint() => Hinted;
            public IUdpPeer NewUdp() => new DeadUdp();
            public ITcpPeer NewTcp() => null;
            public ITcpServer NewTcpServer() => null;
            public string[] LocalAddresses() => Addresses;
            public IMulticastLock AcquireMulticastLock() => null;
        }

        /// <summary>A guest's connection while it asks to play (the ask row's tests): open until closed, what the host
        /// says kept.</summary>
        sealed class AskingTcp : ITcpPeer
        {
            public readonly List<byte[]> Sent = new List<byte[]>();
            public bool Closed;
            public int ConnectToHost(string host, int port) => 0;
            public void SetNoDelay(bool on) { }
            public int Poll() => 0;
            public TcpStatus GetStatus() => Closed ? TcpStatus.None : TcpStatus.Connected;

            public int PutPartialData(byte[] data, int offset, out int sent)
            {
                sent = 0;
                if (Closed)
                    return 1;
                var part = new byte[data.Length - offset];
                Buffer.BlockCopy(data, offset, part, 0, part.Length);
                Sent.Add(part);
                sent = part.Length;
                return 0;
            }

            public int GetAvailableBytes() => 0;
            public byte[] GetData(int bytes) => Array.Empty<byte>();
            public void DisconnectFromHost() => Closed = true;
            public string GetConnectedHost() => Closed ? "" : "192.168.1.20";
        }

        /// <summary>Game as the tab reaches it: Game.lan once lan_service() made it.</summary>
        sealed class PageGame : ILanGame
        {
            public Lan Made;
            public bool Asked;
            public readonly List<Lan> Sessions = new List<Lan>();
            public Lan Lan => Asked ? Made : null;

            public Lan LanService()
            {
                Asked = true;
                return Made;
            }

            public GameState State { get; set; }
            public void SetSession(Lan lan) => Sessions.Add(lan);
            public string Why = "";
            public string LocalMatchWhy() => Why;
        }

        const string HOST_ID = "0a1b2c3d4e5f60718293a4b5c6d7e8f9";
        const string OTHER_ID = "f0e1d2c3b4a5968778695a4b3c2d1e0f";

        UiFonts fonts;
        FakeClock clock;
        VisualElement host;
        IPopupFrame frame;
        NoNet net;
        PageGame game;
        FakeSceneFlow flow;
        LanMatchStart start;
        LanPage page;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            CoinsFrame.LobbyFrame = null;
            host = new VisualElement();
            frame = CoinsFrame.For(host);
            net = new NoNet();
            var files = new FakeFiles();
            clock = new FakeClock { Us = 100_000_000 };
            var log = new FakeLog();
            var state = new GameState(files, clock, null, log);
            state.Profile["name"] = "NORTH WOLF";
            var lan = new Lan(net, clock, files, state, null, log, null);
            lan.Ready();
            game = new PageGame { Made = lan, State = state };
            flow = new FakeSceneFlow();
            start = new LanMatchStart(frame.CloseModal, flow);
            page = new LanPage(frame, new LanTab(null, start, game));
        }

        [TearDown]
        public void TearDown()
        {
            Services.Reset();
            fonts.Dispose();
        }

        Lan TheLan => game.Made;

        T Find<T>(string name) where T : VisualElement => host.Q<T>(name);

        static string Caption(UiButton b) => UiKit.Child(b, "Caption") is Label cap ? cap.text : b.text;

        /// <summary>JOIN with these hosts found (as the Lan lists them: id -> {"name", ...}), no socket opened.</summary>
        void Joining(params string[] idsAndNames)
        {
            TheLan.Role = "join";
            for (int i = 0; i < idsAndNames.Length; i += 2)
                TheLan.Hosts[idsAndNames[i]] = new GDict { ["name"] = idsAndNames[i + 1], ["ip"] = "192.168.1.10", ["port"] = 47791L };
        }

        [Test]
        public void ThePageShowsHostAndJoinUnderItsSection()
        {
            page.Open();
            Assert.That(page.Alive, Is.True);
            Assert.That(game.Asked, Is.True, "build asks for the Lan (service: lan_service)");
            Assert.That(page.Lan.Tab.Connected, Is.True, "its signals heard from the first build");
            Assert.That(Find<Label>("PageTitle").text, Is.EqualTo("PLAY WITHOUT INTERNET"), "open_page(\"PLAY WITHOUT INTERNET\", false)");
            Assert.That(Find<UiButton>("Help"), Is.Not.Null, "the section's \"?\" (LobbyLan.GUIDE)");
            Assert.That(page.Status.text, Is.EqualTo("PLAY WITHOUT INTERNET"));
            Assert.That(Find<Label>("LanAddress"), Is.Null, "on Wi-Fi: no NOT ON WI-FI line");
            var hostBtn = Find<UiButton>("LanHost");
            var joinBtn = Find<UiButton>("LanJoin");
            Assert.That(hostBtn, Is.Not.Null);
            Assert.That(joinBtn, Is.Not.Null);
            Assert.That(Caption(hostBtn), Is.EqualTo("HOST"));
            Assert.That(Caption(joinBtn), Is.EqualTo("JOIN"));
            Assert.That(hostBtn.CustomMinimumSize, Is.EqualTo(new Vector2(260f, 64f)));
            Assert.That(Find<UiButton>("LanStop"), Is.Null);
            Assert.That(Find<Label>("LanCode"), Is.Null);
            Assert.That(page.List, Is.Not.Null);
            Assert.That(page.List.name, Is.EqualTo("NetList"));
            Assert.That(page.List.childCount, Is.EqualTo(0), "JOIN's list: nobody looked yet");
            Assert.That(Find<UiScroll>("NetScroll"), Is.Not.Null);
        }

        [Test]
        public void OffWiFiTheTabSaysSo()
        {
            net.Addresses = new[] { "127.0.0.1", "fe80:0:0:0:0:0:0:1" };
            page.Open();
            var off = Find<Label>("LanAddress");
            Assert.That(off, Is.Not.Null);
            Assert.That(off.text, Is.EqualTo("NOT ON WI-FI: turn on this phone's hotspot, or join the other phone's hotspot or the same Wi-Fi."));
            TheLan.Autotest = "lan";
            page.Open();
            Assert.That(Find<Label>("LanAddress"), Is.Null, "an automated run plays on 127.0.0.1");
        }

        [Test]
        public void WhatStandsInTheWayIsSaidAndGoesOnceItIsGone()
        {
            // (Unity only: gap_lan_page.txt, WHAT STANDS IN THE WAY)
            net.Hinted = LanAddresses.HINT_VPN;
            page.Open();
            var said = Find<Label>("LanNetHint");
            Assert.That(said, Is.Not.Null, "a VPN carries this app's connections");
            Assert.That(said.text, Is.EqualTo("A VPN IS ON: turn it off on this phone, or the two phones may not find each other."));
            Assert.That(said.style.fontSize.value.value, Is.EqualTo(18f), "as NOT ON WI-FI");
            Assert.That(said.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal));
            Assert.That(Find<Label>("LanAddress"), Is.Null);
            page.Process(0.5);
            Assert.That(Find<Label>("LanNetHint"), Is.SameAs(said), "nothing changed: the page stays as it is");
            net.Hinted = LanAddresses.HINT_MOBILE;
            page.Process(0.6);
            Assert.That(Find<Label>("LanNetHint").text,
                Is.EqualTo("MOBILE DATA IS IN USE: turn it off on this phone, or it may not find the other one on this Wi-Fi."));
            net.Hinted = "";
            net.Addresses = new[] { "127.0.0.1" };   // (and the Wi-Fi goes off)
            page.Process(LanPage.WARN_S + 0.1);
            Assert.That(Find<Label>("LanNetHint"), Is.Null);
            Assert.That(Find<Label>("LanAddress"), Is.Not.Null, "NOT ON WI-FI");
            net.Addresses = new[] { "127.0.0.1", "192.168.43.1" };
            page.Process(LanPage.WARN_S + 0.1);
            Assert.That(Find<Label>("LanAddress"), Is.Null, "the hotspot is on: the page says so without being opened again");
            Assert.That(Find<UiButton>("LanHost"), Is.Not.Null);
        }

        [Test]
        public void WhileACodeIsTypedTheHeadStaysAsItIs()
        {
            Joining(HOST_ID, "NORTH WOLF");
            page.Open();
            Find<UiButton>("LanHost_0").EmitPressed();
            var field = Find<UiLineEdit>("LanCodeField");
            Assert.That(field, Is.Not.Null);
            net.Hinted = LanAddresses.HINT_VPN;
            page.Process(LanPage.WARN_S + 0.1);
            page.Process(LanPage.WARN_S + 0.1);
            Assert.That(Find<UiLineEdit>("LanCodeField"), Is.SameAs(field), "a new page would take the keyboard away");
            Assert.That(Find<Label>("LanNetHint"), Is.Null);
        }

        [Test]
        public void HostWithoutTheKeyGetsReadyAndCancelGoesBack()
        {
            page.Open();
            Find<UiButton>("LanHost").EmitPressed();
            Assert.That(TheLan.GettingReady(), Is.True, "host() waits for this phone's key");
            Assert.That(page.Status.text, Is.EqualTo("GETTING READY..."), "drawn again at once");
            var stop = Find<UiButton>("LanStop");
            Assert.That(stop, Is.Not.Null, "CANCEL while it gets ready");
            Assert.That(Caption(stop), Is.EqualTo("CANCEL"));
            Assert.That(Find<UiButton>("LanHost"), Is.Null);
            stop.EmitPressed();
            Assert.That(TheLan.GettingReady(), Is.False, "stopped");
            Assert.That(Find<UiButton>("LanHost"), Is.Not.Null, "HOST and JOIN again");
            Assert.That(page.Status.text, Is.EqualTo("PLAY WITHOUT INTERNET"));
        }

        [Test]
        public void TheHostShowsItsCodeItsTagAndWhatToTell()
        {
            TheLan.Role = "host";
            TheLan.Code = "0427";
            TheLan.Cloud.MyId = HOST_ID;
            page.Open();
            var code = Find<Label>("LanCode");
            Assert.That(code, Is.Not.Null);
            Assert.That(code.text, Is.EqualTo("CODE  0427"));
            Assert.That(code.style.fontSize.value.value, Is.EqualTo(40f));
            Assert.That(UiLayout.GetSizeFlagsHorizontal(code), Is.EqualTo(UiLayout.SIZE_EXPAND_FILL));
            var tag = Find<Label>("LanTag");
            Assert.That(tag, Is.Not.Null, "main's lobby_lan.gd: this phone's tag, which the other player's screen names");
            Assert.That(tag.text, Is.EqualTo("YOUR TAG  #0A1B2C3D"));
            Assert.That(tag.style.fontSize.value.value, Is.EqualTo(20f));
            Assert.That(tag.style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            Assert.That(tag.parent, Is.SameAs(code.parent));
            Assert.That(tag.parent.IndexOf(tag), Is.EqualTo(tag.parent.IndexOf(code) + 1), "between the code and CANCEL");
            Assert.That(host.Query<Label>().Where(l => l.text == TELL).First(), Is.Not.Null, "the profile's name and the tag");
            Assert.That(Find<UiButton>("LanStop"), Is.Not.Null);
            Assert.That(page.Status.text, Is.EqualTo("WAITING FOR THE OTHER PHONE..."));
            Assert.That(page.List.childCount, Is.EqualTo(0), "a host lists nobody");
            TheLan.Code = "";
            page.Open();
            Assert.That(Find<Label>("LanCode").text, Is.EqualTo("CODE  ----"));
        }

        /// <summary>HOST with a guest asking (SOUTH WOLF, OTHER_ID), as a pairing that checked out leaves Lan.Asking.</summary>
        AskingTcp GuestAsks()
        {
            TheLan.Role = "host";
            TheLan.Code = "0427";
            var tcp = new AskingTcp();
            var keys = new List<object> { new byte[32], new byte[32] };
            TheLan.Asking = new LanAsking(tcp, Array.Empty<byte>(), new GDict { ["id"] = OTHER_ID, ["name"] = "SOUTH WOLF", ["bundle"] = "default" },
                keys, null, clock.TicksMs);
            return tcp;
        }

        static Color Bg(UiButton b) => ((StyleBoxFlat)b.GetThemeStyleboxOverride("normal")).BgColor;

        /// <summary>A frame the host sent the guest: its two bytes of length (high byte first, so a short message starts
        /// with a NUL, where get_string_from_utf8 stops), then the message read as text.</summary>
        static string FrameText(byte[] frame)
        {
            Assert.That(frame.Length, Is.GreaterThan(2));
            Assert.That(frame[0] << 8 | frame[1], Is.EqualTo(frame.Length - 2), "the frame's length first");
            var message = new byte[frame.Length - 2];
            Buffer.BlockCopy(frame, 2, message, 0, message.Length);
            return GStr.FromUtf8(message);
        }

        /// <summary>What a host tells the other player (NORTH WOLF, HOST_ID).</summary>
        const string TELL = "Tell the other player this code. They tap JOIN, pick NORTH WOLF #0A1B2C3D and type it.";

        [Test]
        public void AGuestAskingShowsWhoAndAcceptAndNo()
        {
            // The 21 Dec LAN fixes (main a685a805's lobby_lan.gd build): a right code asks the host's player first: the
            // guest's name and tag, ACCEPT and NO in place of what to tell.
            GuestAsks();
            TheLan.Cloud.MyId = HOST_ID;
            page.Open();
            var ask = Find<Label>("LanAsk");
            Assert.That(ask, Is.Not.Null, "who asks");
            Assert.That(ask.text, Is.EqualTo("SOUTH WOLF  #F0E1D2C3 WANTS TO PLAY"), "its name and the tag its own screen shows");
            Assert.That(ask.style.fontSize.value.value, Is.EqualTo(22f));
            Assert.That(ask.style.color.value, Is.EqualTo(UiKit.ACCENT));
            Assert.That(ask.style.unityFontDefinition.value.fontAsset, Is.SameAs(fonts.FontAsset("heavy")));
            Assert.That(ask.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), "autowrap WORD_SMART");
            Assert.That(UiLayout.GetSizeFlagsHorizontal(ask), Is.EqualTo(UiLayout.SIZE_EXPAND_FILL));
            var row = (UiBox)ask.parent;
            Assert.That(row.Vertical, Is.False, "an HBoxContainer");
            Assert.That(row.Separation, Is.EqualTo(12));
            var yes = Find<UiButton>("LanAccept");
            var no = Find<UiButton>("LanDecline");
            Assert.That(yes, Is.Not.Null);
            Assert.That(no, Is.Not.Null);
            Assert.That(yes.parent, Is.SameAs(row));
            Assert.That(no.parent, Is.SameAs(row));
            Assert.That(row.IndexOf(ask), Is.LessThan(row.IndexOf(yes)));
            Assert.That(row.IndexOf(yes), Is.LessThan(row.IndexOf(no)));
            Assert.That(Caption(yes), Is.EqualTo("ACCEPT"));
            Assert.That(Caption(no), Is.EqualTo("NO"));
            Assert.That(yes.CustomMinimumSize, Is.EqualTo(new Vector2(170f, 56f)));
            Assert.That(no.CustomMinimumSize, Is.EqualTo(new Vector2(120f, 56f)));
            Assert.That(yes.FontKind, Is.EqualTo("heavy"), "button(\"ACCEPT\", 20, \"primary\")");
            Assert.That(yes.style.fontSize.value.value, Is.EqualTo(24f), "20 + 4 for a primary button");
            Assert.That(Bg(yes), Is.EqualTo(UiKit.ACCENT));
            Assert.That(no.FontKind, Is.EqualTo("bold"), "button(\"NO\", 20, \"dark\")");
            Assert.That(no.style.fontSize.value.value, Is.EqualTo(20f));
            Assert.That(Bg(no), Is.EqualTo(Bg(UiKit.Button("NO", 20, "dark"))));
            Assert.That(host.Query<Label>().Where(l => l.text == TELL).First(), Is.Null, "the ask in place of what to tell");
            Assert.That(Find<Label>("LanCode").text, Is.EqualTo("CODE  0427"), "the code still shown");
            Assert.That(Find<Label>("LanTag").text, Is.EqualTo("YOUR TAG  #0A1B2C3D"), "and the tag the guest checks");
            Assert.That(page.Status.text, Is.EqualTo("ACCEPT OR NO? NO BY ITSELF IN 20 S"));
        }

        [Test]
        public void NoTellsTheGuestAndAcceptLetsItIn()
        {
            AskingTcp tcp = GuestAsks();
            TheLan.Cloud.MyId = HOST_ID;
            page.Open();
            Find<UiButton>("LanDecline").EmitPressed();
            Assert.That(TheLan.Asking, Is.Null, "answer_guest(false)");
            Assert.That(GodotJson.Stringify(TheLan.LastAsk), Is.EqualTo("{\"name\":\"SOUTH WOLF\",\"why\":\"declined\"}"));
            Assert.That(tcp.Sent.Count, Is.EqualTo(1));
            Assert.That(FrameText(tcp.Sent[0]), Is.EqualTo("{\"t\":\"no\",\"why\":\"declined\"}"), "the guest is told");
            Assert.That(tcp.Closed, Is.True);
            Assert.That(Find<UiButton>("LanAccept"), Is.Null, "drawn again: no prompt");
            Assert.That(Find<Label>("LanAsk"), Is.Null);
            Assert.That(host.Query<Label>().Where(l => l.text == TELL).First(), Is.Not.Null, "what to tell again");
            Assert.That(page.Status.text, Is.EqualTo("WAITING FOR THE OTHER PHONE..."));
            Assert.That(page.Lan.Tab.Note, Is.EqualTo(""), "this player's own tap leaves no note");

            tcp = GuestAsks();
            page.Open();
            Find<UiButton>("LanAccept").EmitPressed();
            Assert.That(TheLan.Asking, Is.Null, "answer_guest(true)");
            Assert.That(TheLan.PairedWith(), Is.EqualTo("SOUTH WOLF"), "the room starts");
            Assert.That(TheLan.Cloud.IsHost, Is.True);
            Assert.That(GodotJson.Stringify(TheLan.LastAsk), Is.EqualTo("{\"name\":\"SOUTH WOLF\",\"why\":\"ok\"}"));
            Assert.That(tcp.Closed, Is.False, "the connection is the match's now");
            Assert.That(tcp.Sent.Count, Is.EqualTo(1));
            Assert.That(FrameText(tcp.Sent[0]), Is.EqualTo("{\"t\":\"ok\"}"), "let in");
            Assert.That(Find<UiButton>("LanAccept"), Is.Null);
            Assert.That(page.Status.text, Is.EqualTo("SOUTH WOLF IS JOINING..."), "drawn again");
        }

        [Test]
        public void JoinListsTheHostsAndATapAsksForTheCode()
        {
            Joining(HOST_ID, "NORTH WOLF", OTHER_ID, "SOUTH WOLF");
            page.Open();
            Assert.That(page.Status.text, Is.EqualTo("TAP A GAME, THEN TYPE ITS CODE"));
            Assert.That(host.Query<Label>().Where(l => l.text == "GAMES ON THIS NETWORK").First(), Is.Not.Null);
            Assert.That(page.List.childCount, Is.EqualTo(2), "one row a host, in the order found");
            var first = Find<UiButton>("LanHost_0");
            var second = Find<UiButton>("LanHost_1");
            Assert.That(Caption(first), Is.EqualTo("JOIN"));
            Assert.That(Caption(second), Is.EqualTo("JOIN"));
            Assert.That(page.List[0].Q<Label>().text, Is.EqualTo("NORTH WOLF   #0A1B2C3D"), "the name and the friend code");
            Assert.That(Find<UiLineEdit>("LanCodeField"), Is.Null, "no code asked before a tap");

            second.EmitPressed();
            Assert.That(page.Lan.Tab.Picked, Is.EqualTo(OTHER_ID));
            Assert.That(Caption(Find<UiButton>("LanHost_1")), Is.EqualTo("PICKED"), "the list drawn again");
            Assert.That(Caption(Find<UiButton>("LanHost_0")), Is.EqualTo("JOIN"));
            var field = Find<UiLineEdit>("LanCodeField");
            Assert.That(field, Is.Not.Null, "its code field");
            Assert.That(field.PlaceholderText, Is.EqualTo("SOUTH WOLF'S CODE"));
            Assert.That(field.MaxLength, Is.EqualTo(4), "Lan.CODE_DIGITS");
            Assert.That(field.keyboardType, Is.EqualTo(TouchScreenKeyboardType.NumberPad), "the number keyboard");
            Assert.That(Caption(Find<UiButton>("LanConnect")), Is.EqualTo("CONNECT"));
            var check = Find<Label>("LanCheckTag");
            Assert.That(check, Is.Not.Null, "main's lobby_lan.gd: the tag the host's own screen shows");
            Assert.That(check.text, Is.EqualTo("CHECK: SOUTH WOLF'S SCREEN SHOWS #F0E1D2C3"));
            Assert.That(check.style.fontSize.value.value, Is.EqualTo(17f));
            Assert.That(check.style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            Assert.That(check.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), "autowrap WORD_SMART");
            Assert.That(check.parent, Is.SameAs(field.parent.parent), "under the code field's row");
            Assert.That(check.parent.IndexOf(check), Is.EqualTo(field.parent.parent.IndexOf(field.parent) + 1));

            // Only digits stay (the filter runs first; the draft keeps what was typed, as Godot's second handler does).
            field.Text = "1a2";
            field.EmitTextChanged();
            Assert.That(field.Text, Is.EqualTo("12"));
            Assert.That(page.Lan.Tab.CodeDraft, Is.EqualTo("1a2"));
            Find<UiButton>("LanConnect").EmitPressed();
            Assert.That(page.Lan.Tab.Note, Is.EqualTo("THE CODE HAS 4 DIGITS"), "CONNECT with the field's text");
            Assert.That(page.Status.text, Is.EqualTo("THE CODE HAS 4 DIGITS"));
            Assert.That(Find<UiLineEdit>("LanCodeField").Text, Is.EqualTo("1a2"), "built again with the draft");
            Find<UiLineEdit>("LanCodeField").EmitTextSubmitted();
            Assert.That(page.Lan.Tab.Note, Is.EqualTo("THE CODE HAS 4 DIGITS"), "ENTER is CONNECT");
        }

        [Test]
        public void AGameOfAnotherVersionIsListedAsUpdateNeededAndCannotBePicked()
        {
            // main's lobby_lan.gd fill and update_text (E8): the row says which phone needs the update; before, the JOIN page
            // waited for ever and said to look at the hotspot
            Joining(HOST_ID, "NORTH WOLF");
            TheLan.Hosts[OTHER_ID] = new GDict { ["name"] = "OLD WOLF", ["v"] = "1.14.1", ["proto"] = 4L, ["update"] = true, ["ip"] = "192.168.1.11" };
            page.Open();
            Assert.That(page.Status.text, Is.EqualTo("TAP A GAME, THEN TYPE ITS CODE"), "one of them can be joined");
            Assert.That(page.List.childCount, Is.EqualTo(2));
            var row = (UiBox)page.List[1];
            Assert.That(row.Separation, Is.EqualTo(14));
            var col = (UiBox)row[0];
            Assert.That(col.Vertical, Is.True, "a VBoxContainer: the name, then why");
            Assert.That(UiLayout.GetSizeFlagsHorizontal(col), Is.EqualTo(UiLayout.SIZE_EXPAND_FILL));
            var name = col[0].Q<Label>();
            Assert.That(name.text, Is.EqualTo("OLD WOLF   #F0E1D2C3"));
            Assert.That(name.style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            var why = Find<Label>("LanUpdate_1");
            Assert.That(why, Is.Not.Null);
            Assert.That(why.text, Is.EqualTo("OLDER GAME (1.14.1): UPDATE THAT PHONE"));
            Assert.That(why.style.fontSize.value.value, Is.EqualTo(16f));
            Assert.That(why.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), "autowrap WORD_SMART");
            Assert.That(why.style.color.value, Is.EqualTo(UiKit.TEXT_DIM));
            var update = Find<UiButton>("LanHost_1");
            Assert.That(Caption(update), Is.EqualTo("UPDATE NEEDED"));
            Assert.That(update.Disabled, Is.True);
            Assert.That(update.CustomMinimumSize, Is.EqualTo(new Vector2(210f, 56f)));
            Assert.That(update.style.fontSize.value.value, Is.EqualTo(17f));
            update.EmitPressed();
            Assert.That(page.Lan.Tab.Picked, Is.EqualTo(""), "a tap picks nothing");
            // the other row is as before, with no such line
            Assert.That(((UiBox)page.List[0])[0].Q<Label>().style.color.value, Is.EqualTo(UiKit.TEXT));
            Assert.That(Find<Label>("LanUpdate_0"), Is.Null);
            Assert.That(Caption(Find<UiButton>("LanHost_0")), Is.EqualTo("JOIN"));
            Assert.That(Find<UiButton>("LanHost_0").Disabled, Is.False);
            // a picked game whose phone comes back as another version loses its code field with the next drawing
            Find<UiButton>("LanHost_0").EmitPressed();
            Assert.That(Find<UiLineEdit>("LanCodeField"), Is.Not.Null);
            TheLan.Hosts[HOST_ID] = new GDict { ["name"] = "NORTH WOLF", ["v"] = "", ["proto"] = Lan.PROTOCOL + 1, ["update"] = true };
            page.Process(0.5);
            Assert.That(Caption(Find<UiButton>("LanHost_0")), Is.EqualTo("UPDATE NEEDED"), "the list is built again");
            Assert.That(Find<Label>("LanUpdate_0").text, Is.EqualTo("NEWER GAME: UPDATE THIS PHONE"));
            Assert.That(page.Status.text, Is.EqualTo("UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME"));
            page.RedrawLocal();
            Assert.That(Find<UiLineEdit>("LanCodeField"), Is.Null);
        }

        [Test]
        public void TheHostsLineSaysThatAPhoneOfAnotherVersionLooks()
        {
            TheLan.Role = "host";
            TheLan.Code = "0427";
            page.Open();
            Assert.That(page.Status.text, Is.EqualTo("WAITING FOR THE OTHER PHONE..."));
            TheLan.OtherSeekMs = clock.TicksMs;
            page.Process(0.5);
            Assert.That(page.Status.text, Is.EqualTo("A PHONE WITH ANOTHER VERSION IS LOOKING: BOTH PHONES NEED THE SAME UPDATE."));
            clock.Us += (Lan.HOST_TIMEOUT_MS + 1) * 1000;
            page.Process(0.5);
            Assert.That(page.Status.text, Is.EqualTo("WAITING FOR THE OTHER PHONE..."), "it no longer looks");
        }

        [Test]
        public void HostAndJoinOnlySayWhyWhileAPaidMatchHoldsThisPhone()
        {
            game.Why = LanTexts.PAID_ROOM;
            page.Open();
            Assert.That(page.Status.text, Is.EqualTo("YOU ARE IN A PAID ROOM: LEAVE IT FIRST."), "said before any tap");
            Find<UiButton>("LanHost").EmitPressed();
            Assert.That(TheLan.GettingReady() || TheLan.Role != "", Is.False, "HOST opens nothing");
            Assert.That(page.Status.text, Is.EqualTo(LanTexts.PAID_ROOM));
            Find<UiButton>("LanJoin").EmitPressed();
            Assert.That(TheLan.GettingReady() || TheLan.Role != "", Is.False, "nor JOIN");
            game.Why = "";
            page.Process(0.5);
            Assert.That(page.Status.text, Is.EqualTo("PLAY WITHOUT INTERNET"), "the paid room left: the line goes by itself");
            Find<UiButton>("LanHost").EmitPressed();
            Assert.That(TheLan.GettingReady(), Is.True);
        }

        [Test]
        public void TheListFollowsTheLanEveryFewTenthsOfASecond()
        {
            Joining();
            page.Open();
            Assert.That(page.Status.text, Is.EqualTo("LOOKING FOR GAMES..."));
            Assert.That(page.List.childCount, Is.EqualTo(0));
            TheLan.Hosts[HOST_ID] = new GDict { ["name"] = "NORTH WOLF" };
            page.Process(0.016);
            Assert.That(page.List.childCount, Is.EqualTo(1), "the first refresh at once");
            TheLan.Hosts[OTHER_ID] = new GDict { ["name"] = "SOUTH WOLF" };
            page.Process(0.2);
            Assert.That(page.List.childCount, Is.EqualTo(1), "not before 0.4 s");
            page.Process(0.25);
            Assert.That(page.List.childCount, Is.EqualTo(2));
            VisualElement row = page.List[0];
            page.Process(0.5);
            Assert.That(page.List[0], Is.SameAs(row), "the same signature: the list is not built again");
        }

        [Test]
        public void HostAndJoinStopOnceThePageIsGone()
        {
            Joining(HOST_ID, "NORTH WOLF");
            page.Open();
            page.Process(0.016);
            Assert.That(TheLan.Role, Is.EqualTo("join"), "the page is open");
            frame.CloseModal();
            Assert.That(page.Alive, Is.False);
            page.Process(0.016);
            Assert.That(TheLan.Role, Is.EqualTo(""), "on_tab_closed: JOIN stopped");
            Assert.That(TheLan.Hosts.IsEmpty(), Is.True);
            page.RedrawLocal();
            Assert.That(frame.Modal, Is.Null, "redraw_local: only while it is open");
        }

        [Test]
        public void TheMatchStartClosesTheWindowAndLoadsTheArena()
        {
            page.Open();
            game.State.RoomRules = new GDict { ["zone"] = "fast" };
            page.Lan.Tab.OnSession(false);
            Assert.That(frame.Modal, Is.Null, "the window closed");
            Assert.That(start.StartDisabled, Is.True);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }), "SceneFlow.GotoArena");
            Assert.That(game.State.Online, Is.True);
            Assert.That(game.Sessions, Is.EqualTo(new[] { TheLan }), "Game.session = lan");
            Assert.That(game.State.RoomRules.IsEmpty(), Is.True);
        }

        [Test]
        public void TheLobbyLeavingLetsTheLanGo()
        {
            TheLan.Role = "host";
            TheLan.Code = "0427";
            page.Open();
            page.OnLobbyExit();
            Assert.That(TheLan.Role, Is.EqualTo(""), "discovery stopped");
            Assert.That(page.Lan.Tab.Connected, Is.False);
            Assert.That(page.Lan.Tab.Window, Is.Null);
        }
    }
}
