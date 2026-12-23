// lan21 (UNITY ONLY; MI-1, VC-RISK-01): PLAY WITHOUT INTERNET's page runs the voice's mic check (Net.Protocol's
// LanMicCheck over NetVoice.StartMicCheck) on HOST or JOIN, before any pairing, and its status line says
// NetVoice.MIC_OFF_NOTE under the tab's own line once the microphone gave only silence. The page in a bare host's popup
// stack (CoinsFrame) over a Lan whose network opens nothing (as LobbyLanTests), the game's hub on Android with the
// permission and no microphone (silence). The check's own rules are NetVoiceMicCheckTests'.
using System;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class LanPageMicCheckTests
    {
        /// <summary>A UDP socket that never binds: nothing opens.</summary>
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

        /// <summary>The phone's network: its addresses; no socket ever opens.</summary>
        sealed class NoNet : ILanNet
        {
            public IUdpPeer NewUdp() => new DeadUdp();
            public ITcpPeer NewTcp() => null;
            public ITcpServer NewTcpServer() => null;
            public string[] LocalAddresses() => new[] { "127.0.0.1", "192.168.1.20" };
            public IMulticastLock AcquireMulticastLock() => null;
        }

        /// <summary>Game as the tab reaches it: Game.lan once lan_service() made it.</summary>
        sealed class PageGame : ILanGame
        {
            public Lan Made;
            public bool Asked;
            public Lan Lan => Asked ? Made : null;

            public Lan LanService()
            {
                Asked = true;
                return Made;
            }

            public GameState State { get; set; }
            public void SetSession(Lan lan) { }
            public string LocalMatchWhy() => "";
        }

        UiFonts fonts;
        VisualElement host;
        IPopupFrame frame;
        FakeClock clock;
        GameState state;
        NetVoice hub;
        LanPage page;
        bool toneWas;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            NetVoice.ResetForTests();
            toneWas = NetVoice.ToneSource;
            NetVoice.ToneSource = false;
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            CoinsFrame.LobbyFrame = null;
            host = new VisualElement();
            frame = CoinsFrame.For(host);
            var files = new FakeFiles();
            clock = new FakeClock { Us = 100_000_000 };
            var log = new FakeLog();
            state = new GameState(files, clock, null, log);
            state.Profile["name"] = "NORTH WOLF";
            state.Settings["mic_mode"] = (long)NetVoice.ALL;
            var lan = new Lan(new NoNet(), clock, files, state, null, log, null);
            lan.Ready();
            var game = new PageGame { Made = lan, State = state };
            page = new LanPage(frame, new LanTab(null, new LanMatchStart(frame.CloseModal, new FakeSceneFlow()), game));
            // the game's hub (App's Net step makes it) on Android with the permission; no microphone: only silence
            hub = new NetVoice(state, null, clock, log, null) { OnAndroid = true };
            hub.OsGranted = () => true;
            hub.OsRequest = () => true;
            hub.Ready();
            NetVoice.Hub = hub;
        }

        [TearDown]
        public void TearDown()
        {
            NetVoice.ResetForTests();
            NetVoice.ToneSource = toneWas;
            Services.Reset();
            fonts.Dispose();
        }

        T Find<T>(string name) where T : VisualElement => host.Q<T>(name);

        /// <summary>The hub's frames for `ms` (100 ms each).</summary>
        void Run(long ms)
        {
            for (long t = 0; t < ms; t += 100)
            {
                clock.Us += 100_000;
                hub.Process(0.1);
            }
        }

        [Test]
        public void HostRunsTheMicCheckAndThePageSaysWhenTheMicGaveOnlySilence()
        {
            page.Open();
            page.Process(0.016);
            hub.Process(0.016);
            Assert.That(hub.Checking || hub.Capturing, Is.False, "HOST and JOIN on the page: no check, no microphone");
            Find<UiButton>("LanHost").EmitPressed();
            page.Process(0.016);
            Assert.That(hub.Checking, Is.True, "HOST: the mic check, before any pairing");
            hub.Process(0.016);
            Assert.That(hub.Capturing, Is.True, "the microphone runs on the page (Android's questions come here)");
            Run(NetVoice.MIC_CHECK_MS);
            Assert.That(hub.MicHeld, Is.True, "nothing but silence");
            page.Process(LanPage.REFRESH_S);
            Assert.That(page.Status.text, Is.EqualTo("GETTING READY...\nMIC ACCESS IS OFF IN QUICK SETTINGS"), "under the tab's line");
            hub.Process(0.016);
            Assert.That(hub.Capturing, Is.False, "the check's microphone stops");
            // CANCEL: the note stays on the page until the next check; HOST again checks again
            Find<UiButton>("LanStop").EmitPressed();
            Assert.That(page.Status.text, Is.EqualTo("PLAY WITHOUT INTERNET\nMIC ACCESS IS OFF IN QUICK SETTINGS"));
            page.Process(0.016);
            Find<UiButton>("LanHost").EmitPressed();
            page.Process(0.016);
            Assert.That(hub.Checking && !hub.MicHeld, Is.True, "HOST again: a new check");
            page.Process(LanPage.REFRESH_S);
            Assert.That(page.Status.text, Is.EqualTo("GETTING READY..."), "no note while it listens");
        }

        [Test]
        public void WithMicOffHostChecksNothing()
        {
            state.Settings["mic_mode"] = (long)NetVoice.OFF;
            page.Open();
            page.Process(0.016);
            Find<UiButton>("LanHost").EmitPressed();
            page.Process(0.016);
            hub.Process(0.016);
            Assert.That(hub.Checking || hub.Capturing, Is.False, "MIC OFF: no microphone at all");
            page.Process(LanPage.REFRESH_S);
            Assert.That(page.Status.text, Is.EqualTo("GETTING READY..."));
        }
    }
}
