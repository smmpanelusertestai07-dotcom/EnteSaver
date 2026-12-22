// Relay lane, STEP 3d: NetVoice, scripts/net_voice.gd at the pin 19eeff1, engine-free (its engine half, IVoiceIo, a
// fake here; Unity's UnityVoiceIo has its own tests in Tests/Net/Voice). Held to Godot's own answers
// (Goldens/Relay/voice.txt, make_voice.gd): every const, the codec (IMA ADPCM: encode, decode, frame_ok, rms_of, byte
// for byte and bit for bit), the open microphone's gate, hears / sends, the capture's cut to 8 kHz (the resampler's
// state too) and the test tone. Then the cases of tests/voice_unit.gd by name (the permission through the OS seam, the
// NO MIC INPUT detector, the cut from 44.1 and 48 kHz, the system asked once in GRANT_CHECK_MS, a saved MIC MODE
// without the permission) and what _process does with the fake microphone and players: the jitter buffer, the talkers,
// the MIC TEST loop, the gate's echo and loud needs, the last words, the background, the cloud phones' log line.
// [Category("Golden")]: core's IL2CPP golden runner runs both classes on the phone (PLAN 3.6); NetVoiceGoldenTests' frames
// are what the phones exchange, Godot phones and Unity phones alike.
// Not held here yet, and why: is_muted asks Game.is_blocked (GameState.IsBlocked: the data lane's profile half, a
// NotImplementedException on this branch): OnVoice of a player who is not muted for the session runs by itself once
// that is merged (APlayersFrameIsPlayedUnlessTheSpeakerModeOrAMuteSaysNo); a muted player's never asks it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    /// IVoiceIo as the tests drive it: a microphone that gives what Mic holds (mono, at SourceRate), players that keep
    /// what was pushed in a VoiceRing (Godot's generator ring), counts of what was asked.
    internal sealed class FakeVoiceIo : IVoiceIo
    {
        public int Plays, Stops, Clears;
        public readonly List<float> Mic = new List<float>();
        public bool Loud;
        public readonly List<FakeVoicePlayer> Players = new List<FakeVoicePlayer>();

        public double SourceRate { get; set; } = 44100.0;
        public void MicPlay() => Plays++;
        public void MicStop() => Stops++;

        public void ClearCapture()
        {
            Clears++;
            Mic.Clear();
        }

        public int ReadCapture(ref float[] into)
        {
            int n = Mic.Count;
            if (into.Length < n)
                into = new float[n];
            Mic.CopyTo(into);
            Mic.Clear();
            return n;
        }

        public bool OutLoud() => Loud;

        public IVoicePlayer NewPlayer()
        {
            var p = new FakeVoicePlayer();
            Players.Add(p);
            return p;
        }
    }

    internal sealed class FakeVoicePlayer : IVoicePlayer
    {
        public readonly VoiceRing Ring = new VoiceRing();
        public readonly List<float> Pushed = new List<float>();
        public bool Playing, Freed;
        public int Pushes;

        public bool InTree { get; set; } = true;
        public long FramesAvailable => Ring.FramesAvailable;

        public bool Play()
        {
            Playing = true;
            return true;
        }

        public void Push(float[] samples, int count)
        {
            Assert.That(Ring.Push(samples, count), Is.True, "a push that fits (net_voice.gd pushes only into room)");
            for (int i = 0; i < count; i++)
                Pushed.Add(samples[i]);
            Pushes++;
        }

        public void Free() => Freed = true;

        /// The mixer took `n` frames (they left the ring).
        public void Mix(int n) => Ring.Read(new float[n], 0, n);
    }

    /// An OS whose microphone permission the test sets, and whose RequestMic answers as the test says: at once (Now),
    /// or later (Later keeps the callback).
    internal sealed class FakeMicPlatform : IPlatform
    {
        public string OsName { get; set; } = "Android";
        public bool Granted;
        public bool? Now;
        public Action<bool> Later;
        public int Requests;

        public bool MicGranted => Granted;

        public void RequestMic(Action<bool> done)
        {
            Requests++;
            if (Now.HasValue)
                done(Now.Value);
            else
                Later = done;
        }

        public string UniqueId => "test-device-0001";
        public string Model => "test phone";
        public bool HasFeature(string tag) => false;
        public void Vibrate(int ms) { }
        public int VirtualKeyboardHeight => 0;
        public string ClipboardGet() => "";
        public void ClipboardSet(string text) { }
        public void OpenUrl(string url) { }
        public float ScreenRefreshRate => 60f;
        public float[] SafeAreaInsets => new float[4];
        public string SigningCheck(IList<byte[]> acceptedCertSha256) => "ok";
        public string ArchitectureName => "arm64";
        public bool PerAppIds() => false;
    }

    /// The golden's numbers and sample arrays (make_voice.gd's header: f64= / f32= as the hex of their bytes).
    internal static class VoiceHex
    {
        internal static double F64(string hex)
        {
            Assert.That(BitConverter.IsLittleEndian, Is.True);
            return BitConverter.ToDouble(RelayGolden.Hex(hex), 0);
        }

        internal static float[] F32(string hex)
        {
            byte[] b = RelayGolden.Hex(hex);
            var a = new float[b.Length / 4];
            for (int i = 0; i < a.Length; i++)
                a[i] = BitConverter.ToSingle(b, 4 * i);
            return a;
        }

        internal static string OfF32(float[] a, int n = -1)
        {
            n = n < 0 ? a.Length : n;
            var b = new byte[4 * n];
            for (int i = 0; i < n; i++)
                Buffer.BlockCopy(BitConverter.GetBytes(a[i]), 0, b, 4 * i, 4);
            return RelayGolden.HexOf(b);
        }

        internal static string OfF64(double x) => RelayGolden.HexOf(BitConverter.GetBytes(x));

        internal static string Num(long v) => v.ToString(CultureInfo.InvariantCulture);
    }

    [Category("Golden")]
    public class NetVoiceGoldenTests
    {
        [Test]
        public void TheGoldenIsThePinsAndHoldsEveryKind()
        {
            Assert.That(RelayGolden.VoiceCases("meta")[0].Get("pin"), Is.EqualTo(RelayGolden.Pin));
            var counts = new Dictionary<string, int>
            {
                ["const"] = 48, ["encode"] = 15, ["decode"] = 11, ["gate"] = 8, ["hears"] = 12, ["sends"] = 27, ["capture"] = 13,
                ["tone"] = 4, ["gv_text"] = 10, ["gv_tag"] = 5, ["tag_ok"] = 10, ["vk_seal"] = 6, ["vk_open"] = 15, ["mates"] = 14,
                ["send"] = 10, ["recv"] = 31, ["vk_sync"] = 9, ["gvk_pk"] = 12, ["gvk"] = 4, ["on_gvk"] = 10, ["sync"] = 9,
            };
            foreach (KeyValuePair<string, int> k in counts)
                Assert.That(RelayGolden.VoiceCases(k.Key), Has.Count.EqualTo(k.Value), "make_voice.gd's " + k.Key + " cases");
        }

        [Test]
        public void EveryConstIsGodots()
        {
            var failures = new List<string>();
            foreach (GoldenLine c in RelayGolden.VoiceCases("const"))
            {
                string name = c.Get("name");
                Type owner = typeof(NetVoice);
                string field = name;
                if (name.StartsWith("Cloud.", StringComparison.Ordinal))
                {
                    owner = typeof(Cloud);
                    field = name.Substring(6);
                }
                FieldInfo f = owner.GetField(field, BindingFlags.Public | BindingFlags.Static);
                if (f == null)
                {
                    failures.Add(name + ": no public static field");
                    continue;
                }
                object v = f.GetValue(null);
                if (c.Get("int") != null)
                {
                    if (Convert.ToInt64(v, CultureInfo.InvariantCulture) != RelayGolden.Long(c, "int"))
                        failures.Add(name + ": " + v + ", Godot's " + c.Get("int"));
                }
                else if (c.Get("f64") != null)
                {
                    if (!(v is double d) || VoiceHex.OfF64(d) != c.Get("f64"))
                        failures.Add(name + ": " + v + ", Godot's " + VoiceHex.F64(c.Get("f64")).ToString("R", CultureInfo.InvariantCulture));
                }
                else if (c.Get("ints") != null)
                {
                    var ints = new List<string>();
                    foreach (int x in (IReadOnlyList<int>)v)
                        ints.Add(VoiceHex.Num(x));
                    if (string.Join(",", ints) != c.Get("ints"))
                        failures.Add(name + ": not Godot's table");
                }
                else
                {
                    string text = v is IReadOnlyList<string> list ? string.Join(",", list) : (string)v;
                    string godot = RelayGolden.TextOf(c, "text_hex");
                    if (NOT_AS_GODOT.TryGetValue(name, out var change))
                    {
                        if (godot != change.godot || text != change.ours)
                            failures.Add(name + ": \"" + text + "\" for Godot's \"" + godot + "\", not as Godot on purpose: \""
                                + change.ours + "\" for \"" + change.godot + "\"");
                    }
                    else if (text != godot)
                    {
                        failures.Add(name + ": \"" + text + "\", Godot's \"" + godot + "\"");
                    }
                }
            }
            Assert.That(failures, Is.Empty);
            Assert.That(NetVoice.NO_INPUT_MARK, Is.EqualTo(NOT_AS_GODOT["NO_INPUT_NOTE"].godot), "[lan21] Godot's note: the mic's mark");
        }

        /// [lan21: VC-RISK-04, GAP-F3] The consts that are not Godot's on purpose: (Godot's, this game's). NO_INPUT_NOTE
        /// says why the microphone gives nothing (Godot's text waits for the owner's wording batch); Godot's text is
        /// NO_INPUT_MARK, the mark under the match's mic.
        static readonly Dictionary<string, (string godot, string ours)> NOT_AS_GODOT = new Dictionary<string, (string godot, string ours)>(StringComparer.Ordinal)
        {
            ["NO_INPUT_NOTE"] = ("NO MIC INPUT", "NO MIC INPUT - MIC ACCESS OFF? (QUICK SETTINGS) / A CALL?"),
        };

        [Test]
        public void EncodeDecodeAndRmsAreGodotsBitForBit()
        {
            var failures = new List<string>();
            foreach (GoldenLine c in RelayGolden.VoiceCases("encode"))
            {
                string name = c.Get("name");
                float[] samples = VoiceHex.F32(c.Get("in"));
                Assert.That(samples.Length, Is.EqualTo((int)RelayGolden.Long(c, "n")), name);
                byte[] frame = NetVoice.Encode(samples);
                if (RelayGolden.HexOf(frame) != c.Get("frame"))
                    failures.Add(name + ": encode is not Godot's frame");
                if (VoiceHex.OfF32(NetVoice.Decode(RelayGolden.Hex(c.Get("frame")))) != c.Get("decoded"))
                    failures.Add(name + ": decode of Godot's frame is not Godot's samples");
                if (VoiceHex.OfF64(NetVoice.RmsOf(samples)) != c.Get("rms"))
                    failures.Add(name + ": rms_of is not Godot's");
                // (the same from inside a longer buffer: _process frames _pending in place)
                var inside = new float[samples.Length + 7];
                Array.Copy(samples, 0, inside, 5, samples.Length);
                if (RelayGolden.HexOf(NetVoice.Encode(inside, 5, samples.Length)) != c.Get("frame")
                    || VoiceHex.OfF64(NetVoice.RmsOf(inside, 5, samples.Length)) != c.Get("rms"))
                    failures.Add(name + ": not the same from the middle of a buffer");
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void DecodeTakesTheFramesGodotTakesAndGivesItsSamples()
        {
            var failures = new List<string>();
            int ok = 0;
            foreach (GoldenLine c in RelayGolden.VoiceCases("decode"))
            {
                string name = c.Get("name");
                byte[] frame = RelayGolden.Hex(c.Get("frame"));
                if (NetVoice.FrameOk(frame) != RelayGolden.Bool(c, "ok"))
                    failures.Add(name + ": frame_ok is not Godot's");
                if (VoiceHex.OfF32(NetVoice.Decode(frame)) != c.Get("out"))
                    failures.Add(name + ": not Godot's samples");
                var into = new float[NetVoice.FRAME_SAMPLES + 2];
                int n = NetVoice.DecodeInto(frame, into);
                if (VoiceHex.OfF32(into, n) != c.Get("out"))
                    failures.Add(name + ": DecodeInto is not decode");
                ok += RelayGolden.Bool(c, "ok") ? 1 : 0;
            }
            Assert.That(failures, Is.Empty);
            Assert.That(ok, Is.EqualTo(5), "the frames that open, and those that do not (version, index 89, sizes)");
            Assert.That(NetVoice.FrameOk(null), Is.False);
        }

        [Test]
        public void TheGateOpensHangsAndClosesAsGodots()
        {
            var failures = new List<string>();
            foreach (GoldenLine c in RelayGolden.VoiceCases("gate"))
            {
                var state = new NetVoice.GateState();
                var outs = new List<string>();
                foreach (string step in c.Get("in").Split(','))
                {
                    string[] two = step.Split(':');
                    bool ret = NetVoice.GateNext(state, VoiceHex.F64(two[0]), VoiceHex.F64(two[1]));
                    outs.Add((state.Open ? "1" : "0") + "/" + VoiceHex.Num(state.Hang) + "/" + VoiceHex.Num(state.Loud) + "/" + (ret ? "1" : "0"));
                }
                if (string.Join(",", outs) != c.Get("out"))
                    failures.Add(c.Get("name") + ": " + string.Join(",", outs) + ", Godot's " + c.Get("out"));
            }
            Assert.That(failures, Is.Empty);
            Assert.That(NetVoice.GateNext(new NetVoice.GateState(), 0.5), Is.False, "one loud frame (a click) does not open it");
        }

        [Test]
        public void HearsAndSendsAreGodotsTables()
        {
            foreach (GoldenLine c in RelayGolden.VoiceCases("hears"))
            {
                Assert.That(NetVoice.Hears(RelayGolden.Bool(c, "mate"), (int)RelayGolden.Long(c, "mode"), RelayGolden.Bool(c, "muted")),
                    Is.EqualTo(RelayGolden.Bool(c, "out")), c.ToString());
            }
            foreach (GoldenLine c in RelayGolden.VoiceCases("sends"))
            {
                Assert.That(NetVoice.Sends((int)RelayGolden.Long(c, "mode"), c.Get("ch"), RelayGolden.Long(c, "mates")),
                    Is.EqualTo(c.Get("out")), c.ToString());
            }
        }

        [Test]
        public void TheCaptureIsCutTo8kHzAsGodotCutsItAndItsResamplerKeepsItsPlace()
        {
            var failures = new List<string>();
            foreach (GoldenLine c in RelayGolden.VoiceCases("capture"))
            {
                string name = c.Get("name");
                float[] xy = VoiceHex.F32(c.Get("in"));
                double rate = VoiceHex.F64(c.Get("rate"));
                NetVoice v = NetVoiceTests.Voice(out _, out _);
                int at = 0;
                foreach (string k in c.Get("chunks").Split(','))
                {
                    int n = int.Parse(k, CultureInfo.InvariantCulture);
                    var chunk = new float[2 * n];
                    Array.Copy(xy, 2 * at, chunk, 0, 2 * n);
                    v.TakeCapture(chunk, n, 2, rate);
                    at += n;
                }
                Assert.That(2 * at, Is.EqualTo(xy.Length), name + ": the chunks cover the input");
                if (VoiceHex.OfF32(v.PendingCopy()) != c.Get("pending"))
                    failures.Add(name + ": _pending is not Godot's (" + VoiceHex.Num(v.PendingN) + " samples)");
                if (VoiceHex.OfF64(v.Acc) != c.Get("acc") || v.AccN != RelayGolden.Long(c, "acc_n") || VoiceHex.OfF64(v.Phase) != c.Get("phase"))
                    failures.Add(name + ": the resampler's state after is not Godot's");
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void AMonoCaptureIsTheStereoFrameWithBothChannelsTheSame()
        {
            // (UnityVoiceIo gives the microphone's one channel: Godot's frames are Vector2(x, x) there)
            foreach (GoldenLine c in RelayGolden.VoiceCases("capture"))
            {
                if (!c.Get("name").StartsWith("sine_", StringComparison.Ordinal))
                    continue;
                float[] xy = VoiceHex.F32(c.Get("in"));
                var mono = new float[xy.Length / 2];
                for (int i = 0; i < mono.Length; i++)
                    mono[i] = xy[2 * i];
                NetVoice v = NetVoiceTests.Voice(out _, out _);
                v.TakeCapture(mono, mono.Length, 1, VoiceHex.F64(c.Get("rate")));
                Assert.That(VoiceHex.OfF32(v.PendingCopy()), Is.EqualTo(c.Get("pending")), c.Get("name"));
                Assert.That(VoiceHex.OfF64(v.Phase), Is.EqualTo(c.Get("phase")), c.Get("name"));
            }
        }

        [Test]
        public void TheTestToneIsGodotsOverItsOnAndOffEdges()
        {
            bool saved = NetVoice.ToneSource;
            try
            {
                NetVoice.ToneSource = true;
                var failures = new List<string>();
                foreach (GoldenLine c in RelayGolden.VoiceCases("tone"))
                {
                    NetVoice v = NetVoiceTests.Voice(out _, out _);
                    v.ToneT = VoiceHex.F64(c.Get("t0"));
                    foreach (string d in c.Get("deltas").Split(','))
                        v.ReadSource(VoiceHex.F64(d));
                    if (VoiceHex.OfF32(v.PendingCopy()) != c.Get("pending"))
                        failures.Add(c.Get("name") + ": _pending is not Godot's (" + VoiceHex.Num(v.PendingN) + " samples)");
                    if (VoiceHex.OfF64(v.ToneT) != c.Get("t") || VoiceHex.OfF64(v.ToneDue) != c.Get("due"))
                        failures.Add(c.Get("name") + ": _tone_t / _tone_due after are not Godot's");
                }
                Assert.That(failures, Is.Empty);
            }
            finally
            {
                NetVoice.ToneSource = saved;
            }
        }
    }

    [Category("Golden")]
    public class NetVoiceTests
    {
        static FakeClock clock;
        static RecordingLog log;
        static MemoryFileStore files;
        static GameState game;
        int asked;
        bool granted;
        bool savedTone;

        [SetUp]
        public void Fresh()
        {
            savedTone = NetVoice.ToneSource;
            NetVoice.ToneSource = false;
            NetVoice.ResetForTests();
            Services.Reset();
            CarryOver.ResetForTests();
            asked = 0;
            granted = false;
        }

        [TearDown]
        public void Forget()
        {
            NetVoice.ToneSource = savedTone;
            NetVoice.ResetForTests();
            Services.Reset();
            CarryOver.ResetForTests();
        }

        /// A NetVoice out of the tree (as voice_unit.gd's NetVoice.new()), a fresh clock at 100 s, settings and a log.
        internal static NetVoice Voice(out FakeVoiceIo io, out GameState g, Func<Cloud> cloudOf = null, IPlatform platform = null)
        {
            clock = new FakeClock { TicksUs = 100_000_000 };
            log = new RecordingLog();
            files = new MemoryFileStore();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            g = game;
            io = new FakeVoiceIo();
            return new NetVoice(game, platform, clock, log, io, cloudOf);
        }

        /// Game's settings as on a new install (DEFAULT_SETTINGS), for a test in which NetVoice saves them
        /// (Game.save_settings: GameState.SaveSettings). They check their ranges with GMath, the foundation lane's, merged
        /// in integration round 3: a stub of it here again fails such a test, and says which.
        static void Saves(GameState g)
        {
            try
            {
                g.LoadAll();
            }
            catch (NotImplementedException e)
            {
                Assert.Fail("GameState.SaveSettings' range checks are a stub again (GMath." + (e.TargetSite?.Name ?? "?")
                            + ": the foundation lane's, merged in integration round 3)");
            }
            log.Lines.Clear();
        }

        /// voice_unit.gd's _voice(): Android, the OS seam the test's (os_granted: `granted`; os_request counts `asked`).
        NetVoice SeamVoice(out FakeVoiceIo io)
        {
            asked = 0;
            granted = false;
            NetVoice v = Voice(out io, out _);
            v.OnAndroid = true;
            v.OsGranted = () => granted;
            v.OsRequest = () =>
            {
                asked += 1;
                return granted;
            };
            return v;
        }

        static void Advance(long ms) => clock.TicksUs += ms * 1000;

        // ---------------------------------------------------------------- tests/voice_unit.gd

        [Test]
        public void Grant()
        {
            NetVoice v = SeamVoice(out _);
            Assert.That(v.PermState, Is.EqualTo(NetVoice.PERM_NOT_ASKED), "the microphone is not asked for before the player's tap");
            Assert.That(!v.AskMic() && asked == 1 && v.PermState == NetVoice.PERM_WAITING, Is.True, "a tap asks once and waits for the answer");
            Assert.That(!v.AskMic() && asked == 1, Is.True, "a second tap while the question is open does not ask again");
            v.Notification(NetVoice.AppEvent.FocusOut);     // (the system's question showed)
            v.Capturing = true;
            granted = true;
            v.OnPermission(NetVoice.MIC_PERMISSION, true);
            Assert.That(v.PermState == NetVoice.PERM_GRANTED && v.Restarts == 1, Is.True, "the grant starts the microphone's stream again");
            v.Notification(NetVoice.AppEvent.FocusIn);
            Assert.That(v.Restarts, Is.EqualTo(2), "the app's focus back while it captures starts the stream again");
            Assert.That(v.AskMic() && asked == 1, Is.True, "granted, nothing is asked any more");
            v.OnPermission("android.permission.CAMERA", false);
            Assert.That(v.PermState, Is.EqualTo(NetVoice.PERM_GRANTED), "another permission's answer is not the microphone's");
        }

        [Test]
        public void Deny()
        {
            NetVoice v = SeamVoice(out _);
            Saves(game);
            game.Settings["mic_mode"] = (long)NetVoice.ALL;
            int notes = 0;
            v.MicRefused += () => notes++;
            v.AskMic();
            v.Notification(NetVoice.AppEvent.FocusOut);
            v.AskMs = clock.TicksMs - 2000;                       // (the player read the question)
            v.OnPermission(NetVoice.MIC_PERMISSION, false);
            Assert.That(v.PermState == NetVoice.PERM_DENIED && NetVoice.MicMode(game) == NetVoice.OFF && notes == 1, Is.True,
                "a refusal puts MIC MODE back to OFF with one note (" + v.PermState + ", " + VoiceHex.Num(notes) + ")");
            Assert.That(NetVoice.REFUSED_NOTE, Does.Contain("ANDROID SETTINGS"), "the note says where to allow it");
            v.AskMic();
            Assert.That(asked, Is.EqualTo(2), "after one refusal the next tap may ask again");
            v.Notification(NetVoice.AppEvent.FocusOut);
            v.AskMs = clock.TicksMs - 2000;
            v.OnPermission(NetVoice.MIC_PERMISSION, false);
            Assert.That(v.PermState, Is.EqualTo(NetVoice.PERM_DENIED_FOREVER), "a second refusal counts as for good (Android asks no more)");
        }

        [Test]
        public void DenyForGood()
        {
            NetVoice v = SeamVoice(out _);
            Saves(game);
            int notes = 0;
            v.MicRefused += () => notes++;
            v.AskMic();
            v.OnPermission(NetVoice.MIC_PERMISSION, false);       // at once, no question seen
            Assert.That(v.PermState, Is.EqualTo(NetVoice.PERM_DENIED_FOREVER), "a refusal at once with no question is \"don't ask again\"");
            for (int i = 0; i < 3; i++)
                Assert.That(v.AskMic(), Is.False, "denied for good, a tap gives no microphone");
            Assert.That(asked == 1 && notes == 4, Is.True, "denied for good, the game never asks twice and only says where to allow it ("
                + VoiceHex.Num(asked) + " asks, " + VoiceHex.Num(notes) + " notes)");
        }

        [Test]
        public void NoInput()
        {
            NetVoice v = SeamVoice(out _);
            var notes = new List<string>();
            v.MicNote += notes.Add;                               // [lan21] the match HUD's note
            v.Capturing = true;
            long now = clock.TicksMs;
            v.InputMs = now - 1000;
            v.CheckInput(now);
            Assert.That(v.NoInput, Is.False, "a second of silence is not yet no input");
            v.TakeCapture(new float[2 * 441], 441, 2, 44100.0);
            v.InputMs = now - NetVoice.NO_INPUT_MS - 100;
            v.CheckInput(now);
            Assert.That(v.NoInput && v.Restarts == 1, Is.True, "2 s of exact zeros give the NO MIC INPUT note and one restart");
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: voice: no input" }));
            Assert.That(NetVoice.NO_INPUT_NOTE, Is.EqualTo("NO MIC INPUT - MIC ACCESS OFF? (QUICK SETTINGS) / A CALL?"), "[lan21] it says why");
            Assert.That(notes, Is.EqualTo(new[] { NetVoice.NO_INPUT_NOTE }), "[lan21] and the voice says it to the match HUD");
            v.InputMs = now - NetVoice.NO_INPUT_MS - 100;
            v.NoInput = false;
            v.CheckInput(now);
            Assert.That(v.NoInput && v.Restarts == 1, Is.True, "the stream is started again only once");
            Assert.That(notes, Has.Count.EqualTo(2), "[lan21] each time no input begins, its note");
            var voice = new float[2 * 441];
            for (int i = 0; i < voice.Length; i++)
                voice[i] = 0.1f;
            v.TakeCapture(voice, 441, 2, 44100.0);
            Assert.That(v.NoInput, Is.False, "a frame that is not silence clears the note");
        }

        [Test]
        public void Resample()
        {
            foreach (int rate in new[] { 44100, 48000 })
            {
                NetVoice v = SeamVoice(out _);
                int n = rate / 10;
                var buf = new float[2 * n];
                for (int i = 0; i < n; i++)
                {
                    float x = (float)(0.3 * Math.Sin(Math.PI * 2.0 * 400.0 * i / rate));
                    buf[2 * i] = x;
                    buf[2 * i + 1] = x;
                }
                v.TakeCapture(buf, n, 2, rate);
                Assert.That(Math.Abs(v.PendingN - NetVoice.FRAME_SAMPLES), Is.LessThanOrEqualTo(1),
                    "100 ms of a " + VoiceHex.Num(rate) + " Hz capture give " + VoiceHex.Num(NetVoice.FRAME_SAMPLES) + " samples");
            }
            // (source_rate() > 0: UnityVoiceIo's, Tests/Net/Voice; Audio.stream("ui_invite", ...): the data lane's sounds)
        }

        [Test]
        public void SystemCalls()
        {
            NetVoice v = SeamVoice(out _);
            int calls = 0;
            v.OsGranted = () =>
            {
                calls += 1;
                return true;
            };
            game.Settings["mic_mode"] = 0L;
            v.Ready();
            v.TestLoop = false;
            for (int i = 0; i < 30; i++)
                v.WantCapture();
            Assert.That(calls, Is.EqualTo(0), "with the mic OFF the capture loop never asks the system for the permission");
            v.TestLoop = true;                              // MIC TEST: the microphone runs
            bool on = true;
            for (int i = 0; i < 30; i++)
                on = v.WantCapture() && on;
            Assert.That(on && calls == 1, Is.True, "with the mic on it asks once, not every frame (" + VoiceHex.Num(calls) + " calls in 30 frames)");
            v.Notification(NetVoice.AppEvent.FocusIn);
            Assert.That(v.WantCapture() && calls == 2, Is.True, "back in the app it asks again (" + VoiceHex.Num(calls) + ")");
            Advance(NetVoice.GRANT_CHECK_MS);
            Assert.That(v.WantCapture() && calls == 3, Is.True, "and again GRANT_CHECK_MS later");
        }

        [Test]
        public void SavedMode()
        {
            NetVoice v = SeamVoice(out _);
            Saves(game);
            game.Settings["mic_mode"] = (long)NetVoice.ALL;
            v.Ready();
            Assert.That(NetVoice.MicMode(game) == NetVoice.OFF && asked == 0, Is.True,
                "a saved MIC MODE with the permission gone starts as OFF, and nothing is asked");
            granted = true;
            game.Settings["mic_mode"] = (long)NetVoice.GROUP;
            v.Notification(NetVoice.AppEvent.Resumed);
            Assert.That(NetVoice.MicMode(game), Is.EqualTo(NetVoice.GROUP), "with the permission there the saved mode stays");
            granted = false;                                // (taken away in the phone's settings meanwhile)
            v.Notification(NetVoice.AppEvent.FocusIn);
            Assert.That(NetVoice.MicMode(game), Is.EqualTo(NetVoice.OFF), "back in the app with the permission taken away the mic is OFF");
            game.Settings["mic_mode"] = (long)NetVoice.ALL;
            v.AskMic();                                     // (the system's question opens)
            v.Notification(NetVoice.AppEvent.FocusIn);
            Assert.That(NetVoice.MicMode(game), Is.EqualTo(NetVoice.ALL), "while the system's question is open the mode waits for its answer");
        }

        // ---------------------------------------------------------------- the permission through IPlatform

        [Test]
        public void ThePermissionGoesThroughThePlatformWithGodotsAnswers()
        {
            var os = new FakeMicPlatform { Now = true };
            NetVoice v = Voice(out _, out _, null, os);
            Assert.That(v.OnAndroid, Is.True, "on_android: OS.get_name() == \"Android\"");
            Assert.That(v.AskMic() && v.PermState == NetVoice.PERM_GRANTED && os.Requests == 1, Is.True, "a grant at once: the mic runs");

            os = new FakeMicPlatform();                     // the system's question shows; its answer comes later
            v = Voice(out FakeVoiceIo io, out GameState g, null, os);
            Saves(g);
            v.Ready();
            g.Settings["mic_mode"] = (long)NetVoice.ALL;
            int notes = 0, changed = 0;
            v.MicRefused += () => notes++;
            v.Changed += () => changed++;
            Assert.That(!v.AskMic() && v.PermState == NetVoice.PERM_WAITING && os.Later != null, Is.True);
            v.Notification(NetVoice.AppEvent.FocusOut);
            Advance(3000);
            v.Capturing = true;
            os.Granted = true;
            os.Later(true);
            Assert.That(v.PermState == NetVoice.PERM_GRANTED && v.Restarts == 1 && changed == 1 && notes == 0, Is.True,
                "the later grant: the input started again");
            Assert.That(io.Stops == 1 && io.Plays == 1 && io.Clears == 1, Is.True, "(stop, play: Godot's input starts with the stream)");

            os = new FakeMicPlatform { Now = false };       // "don't ask again": the system answers no at once
            v = Voice(out _, out g, null, os);
            Saves(g);
            v.Ready();
            g.Settings["mic_mode"] = (long)NetVoice.GROUP;
            notes = 0;
            v.MicRefused += () => notes++;
            Assert.That(!v.AskMic() && v.PermState == NetVoice.PERM_WAITING && notes == 0, Is.True,
                "a refusal given at once is the next frame's answer (Godot's signal comes later)");
            v.Process(1.0 / 60.0);
            Assert.That(v.PermState == NetVoice.PERM_DENIED_FOREVER && notes == 1 && NetVoice.MicMode(g) == NetVoice.OFF, Is.True,
                "with no question seen it is \"don't ask again\": the mic OFF and one note");
            Assert.That(!v.AskMic() && os.Requests == 1 && notes == 2, Is.True, "never asked again, only the note");

            v = Voice(out _, out _, null, new FakeMicPlatform { OsName = "Linux" });
            Assert.That(!v.OnAndroid && v.MicAllowed(), Is.True, "off Android the microphone needs no permission");
            Assert.That(new NetVoice(game, null, clock, log, null).MicAllowed(), Is.True, "no platform: not Android");
        }

        // ---------------------------------------------------------------- _process: the talkers

        static byte[] Tone(double amp, double hz, int phase = 0)
        {
            var s = new float[NetVoice.FRAME_SAMPLES];
            for (int i = 0; i < s.Length; i++)
                s[i] = (float)(amp * Math.Sin(Math.PI * 2.0 * hz * (i + phase) / NetVoice.RATE));
            return NetVoice.Encode(s);
        }

        [Test]
        public void ATalkersFramesWaitForTheJitterBufferThenPlayDecoded()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out _);
            v.Ready();
            Assert.That(io.Players, Has.Count.EqualTo(1), "the MIC TEST's player (ME) is made at once");
            string id = new string('a', 32);
            byte[] f1 = Tone(0.3, 440.0), f2 = Tone(0.3, 440.0, 800), f3 = Tone(0.3, 440.0, 1600);
            v.QueueFrame(id, f1);
            Assert.That(NetVoice.Speaking(id), Is.False, "no hub: nobody speaks");
            NetVoice.Hub = v;
            Assert.That(NetVoice.Speaking(id), Is.True, "a frame of that player within SPEAKING_MS");
            v.Process(1.0 / 60.0);
            FakeVoicePlayer p = io.Players[1];
            Assert.That(p.Playing && p.Pushes == 0 && v.FramesHeard == 0, Is.True, "one frame waits (START_FRAMES 2)");
            v.QueueFrame(id, f2);
            v.Process(1.0 / 60.0);
            Assert.That(p.Pushes, Is.EqualTo(2), "two frames: both go");
            Assert.That(VoiceHex.OfF32(p.Pushed.ToArray()), Is.EqualTo(VoiceHex.OfF32(Join(NetVoice.Decode(f1), NetVoice.Decode(f2)))),
                "what the generator gets is decode's samples");
            Assert.That(v.FramesHeard, Is.EqualTo(2));
            // (the sound now playing: one frame more goes at once, nothing waits while some is buffered)
            v.QueueFrame(id, f3);
            v.Process(1.0 / 60.0);
            Assert.That(p.Pushes, Is.EqualTo(3));
            Assert.That(v.GateNeed(), Is.EqualTo(NetVoice.GATE_ECHO), "another player's voice plays here: the gate needs GATE_ECHO");
            // ran dry: one frame waits START_WAIT_S at most
            p.Mix(3 * NetVoice.FRAME_SAMPLES);
            v.QueueFrame(id, f1);
            v.Process(0.1);
            Assert.That(p.Pushes, Is.EqualTo(3), "after the sound ran dry a single frame waits ...");
            v.Process(0.2);
            Assert.That(p.Pushes, Is.EqualTo(4), "... until START_WAIT_S passed");
            Advance(1000);
            Assert.That(NetVoice.Speaking(id), Is.False, "nothing within SPEAKING_MS");
        }

        static float[] Join(float[] a, float[] b)
        {
            var all = new float[a.Length + b.Length];
            a.CopyTo(all, 0);
            b.CopyTo(all, a.Length);
            return all;
        }

        [Test]
        public void AFarBehindQueueCatchesUpAndAFullRingWaits()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out _);
            v.Ready();
            string id = new string('b', 32);
            var made = new List<byte[]>();
            for (int i = 0; i < 9; i++)
            {
                made.Add(Tone(0.2, 300.0, 800 * i));
                v.QueueFrame(id, made[i]);
            }
            NetVoice.Talker t = v.TalkerOf(id);
            Assert.That(t.Queue, Has.Count.EqualTo(NetVoice.MAX_QUEUE), "far behind: the oldest frames go (MAX_QUEUE)");
            Assert.That(t.Queue[0], Is.SameAs(made[3]), "the newest MAX_QUEUE stay");
            v.Process(1.0 / 60.0);
            FakeVoicePlayer p = io.Players[1];
            Assert.That(p.Pushes, Is.EqualTo(6), "all six fit");
            for (int i = 0; i < 6; i++)
                v.QueueFrame(id, made[i]);
            v.Process(1.0 / 60.0);
            Assert.That(p.Pushes == 10 && t.Queue.Count == 2, Is.True, "the ring (8191 frames) holds ten frames of 800: two wait");
            p.Mix(2 * NetVoice.FRAME_SAMPLES);
            v.Process(1.0 / 60.0);
            Assert.That(p.Pushes == 12 && t.Queue.Count == 0, Is.True, "room again: they go");
            Assert.That(v.FramesHeard, Is.EqualTo(12));
        }

        [Test]
        public void TheOldestQuietTalkerMakesRoomAndAQuietOneIsFreed()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out _);
            v.Ready();
            byte[] f = Tone(0.2, 300.0);
            for (int i = 0; i < NetVoice.MAX_TALKERS; i++)
            {
                v.QueueFrame("t" + VoiceHex.Num(i), f);
                Advance(10);
            }
            Assert.That(v.Talkers, Has.Count.EqualTo(NetVoice.MAX_TALKERS + 1), "ME and MAX_TALKERS players");
            v.QueueFrame("t0", f);                            // (t0 spoke again: t1 is the oldest now)
            Advance(10);
            v.QueueFrame("late", f);
            Assert.That(v.TalkerOf("t1"), Is.Null, "the oldest one makes room");
            Assert.That(io.Players[2].Freed, Is.True, "its player freed");
            Assert.That(v.TalkerOf("late"), Is.Not.Null);
            Assert.That(v.Talkers[v.Talkers.Count - 1].Id, Is.EqualTo("late"), "(Godot's dictionary order: the new one last)");
            foreach (NetVoice.Talker t in v.Talkers)
                t.Queue.Clear();
            Advance(NetVoice.QUIET_FREE_MS + 1);
            v.Process(1.0 / 60.0);
            Assert.That(v.Talkers, Has.Count.EqualTo(1), "QUIET_FREE_MS without a frame: every player but ME freed");
            Assert.That(v.Talkers[0].Id, Is.EqualTo(NetVoice.ME));
        }

        [Test]
        public void TheSpeakerOffAndAMuteDropTheirTalkers()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out GameState g, () => null);
            Saves(g);
            v.Ready();
            NetVoice.Hub = v;
            int changed = 0;
            v.Changed += () => changed++;
            v.QueueFrame("x", Tone(0.2, 300.0));
            v.QueueFrame("y", Tone(0.2, 300.0));
            NetVoice.SetMuted("x", true);
            Assert.That(v.TalkerOf("x"), Is.Null, "muted: its player goes");
            Assert.That(changed, Is.EqualTo(1));
            Assert.That(NetVoice.IsMuted("x", g), Is.True, "muted for this session (no profile asked)");
            v.OnVoice(Tone(0.2, 300.0), "x", true);
            Assert.That(v.TalkerOf("x"), Is.Null, "a muted player is never played");
            v.SetSpeakerMode(NetVoice.OFF);
            Assert.That(v.Talkers, Has.Count.EqualTo(1), "the speaker OFF: every other player goes");
            Assert.That(NetVoice.SpeakerMode(g), Is.EqualTo(NetVoice.OFF));
            v.ToggleSpeaker();
            Assert.That(NetVoice.SpeakerMode(g), Is.EqualTo(NetVoice.ALL), "the match's speaker button turns it back on");
            v.SetSpeakerMode(NetVoice.GROUP);
            v.ToggleSpeaker();
            v.ToggleSpeaker();
            Assert.That(NetVoice.SpeakerMode(g), Is.EqualTo(NetVoice.GROUP), "... to what it was");
            NetVoice.SetMuted("x", false);
            Assert.That(changed, Is.EqualTo(7), "every mute and mode change redraws the buttons");
            v.OnVoice(Tone(0.2, 300.0), NetVoice.ME, true);
            Assert.That(v.Talkers, Has.Count.EqualTo(1), "this phone's own frames never come back as a talker");
        }

        [Test]
        public void APlayersFrameIsPlayedUnlessTheSpeakerModeOrAMuteSaysNo()
        {
            NetVoice v = Voice(out _, out GameState g);
            Saves(g);
            v.Ready();
            try
            {
                v.OnVoice(Tone(0.2, 300.0), "mate", true);
                Assert.That(v.TalkerOf("mate"), Is.Not.Null, "ALL: a teammate's");
                v.OnVoice(Tone(0.2, 300.0), "other", false);
                Assert.That(v.TalkerOf("other"), Is.Not.Null, "ALL: anyone's");
                v.SetSpeakerMode(NetVoice.GROUP);
                v.OnVoice(Tone(0.2, 300.0), "enemy", false);
                Assert.That(v.TalkerOf("enemy"), Is.Null, "GROUP: only teammates");
                v.OnVoice(new byte[] { 2, 0, 0, 0, 1 }, "mate2", true);
                Assert.That(v.TalkerOf("mate2"), Is.Null, "not a frame");
            }
            catch (NotImplementedException)
            {
                Assert.Fail("is_muted asks Game.is_blocked: GameState.IsBlocked, the data lane's profile half (merged in "
                            + "integration round 3), is a stub again");
            }
        }

        // ---------------------------------------------------------------- _process: the microphone

        [Test]
        public void TheMicTestLoopsTheCodecBackHereWithTheLevelAndSendsNothing()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out _);
            v.OnAndroid = false;
            v.Ready();
            var frames = new List<byte[]>();
            v.FrameReady += frames.Add;
            v.TestLoop = true;
            io.SourceRate = 8000.0;
            var s = new float[NetVoice.FRAME_SAMPLES * 2 + 100];
            for (int i = 0; i < s.Length; i++)
                s[i] = (float)(0.5 * Math.Sin(Math.PI * 2.0 * 440.0 * i / 8000.0));
            v.Process(1.0 / 60.0);
            Assert.That(v.Capturing && io.Plays == 1 && io.Clears == 1, Is.True, "MIC TEST: the microphone starts (its buffer cleared)");
            io.Mic.AddRange(s);
            v.Process(1.0 / 60.0);
            Assert.That(frames, Has.Count.EqualTo(2), "two whole frames, 100 samples wait");
            Assert.That(v.PendingN, Is.EqualTo(100));
            Assert.That(RelayGolden.HexOf(frames[0]), Is.EqualTo(RelayGolden.HexOf(NetVoice.Encode(s, 0, NetVoice.FRAME_SAMPLES))));
            Assert.That(v.Level, Is.EqualTo(NetVoice.RmsOf(s, NetVoice.FRAME_SAMPLES, NetVoice.FRAME_SAMPLES)), "the meter: the last frame's RMS");
            Assert.That(v.Sending, Is.True, "(MIC TEST: sending means the level shows a voice)");
            Assert.That(v.FramesSent, Is.EqualTo(0), "nothing is sent");
            Assert.That(v.TalkerOf(NetVoice.ME).Queue.Count + io.Players[0].Pushes, Is.EqualTo(2), "both go to the MIC TEST's own player");
            v.TestLoop = false;
            v.Process(1.0 / 60.0);
            Assert.That(!v.Capturing && io.Stops == 1, Is.True, "the test over (mic OFF): the microphone stops");
        }

        [Test]
        public void TheOpenMicNeedsTheGateAndPushToTalkNeedsTalkHeld()
        {
            // (a lobby group on a live relay; what goes out is Cloud.SendGroupVoice's: CloudGroupVoiceTests)
            NetVoice v = Voice(out FakeVoiceIo io, out GameState g);
            Saves(g);
            Cloud c = CloudGroupVoiceTests.GroupPhone(clock, files, g, log);
            v = new NetVoice(g, null, clock, log, io, () => c);
            v.Ready();
            g.Settings["mic_mode"] = (long)NetVoice.ALL;
            io.SourceRate = 8000.0;
            v.Process(1.0 / 60.0);
            Assert.That(v.Capturing, Is.True, "MIC MODE ALL in a group: the microphone runs");
            Assert.That(v.Channel(), Is.EqualTo("group"));
            Assert.That(v.Mates(), Is.EqualTo(1));
            var frames = new List<byte[]>();
            v.FrameReady += frames.Add;
            io.Mic.AddRange(new float[NetVoice.FRAME_SAMPLES]);            // a quiet frame
            v.Process(0.1);
            Assert.That(!v.Sending && frames.Count == 0, Is.True, "quiet: the gate stays shut");
            for (int k = 0; k < 3; k++)
            {
                for (int i = 0; i < NetVoice.FRAME_SAMPLES; i++)
                    io.Mic.Add((float)(0.3 * Math.Sin(Math.PI * 2.0 * 300.0 * i / 8000.0)));
                v.Process(0.1);
            }
            Assert.That(v.Sending, Is.True, "GATE_FRAMES loud frames open it");
            Assert.That(v.FramesSent, Is.EqualTo(4), "the frames before the voice go first (the quiet one and the first word's), then the rest");
            Assert.That(NetVoice.Speaking(NetVoice.ME), Is.False, "(no hub)");
            NetVoice.Hub = v;
            Assert.That(NetVoice.Speaking(NetVoice.ME), Is.True, "this phone speaks");
            io.Mic.AddRange(new float[NetVoice.FRAME_SAMPLES / 2]);
            v.Notification(NetVoice.AppEvent.Paused);
            Assert.That(!v.Capturing && v.FramesSent == 5, Is.True, "to the background while sending: the last words (half a frame) go");
            Assert.That(io.Stops, Is.EqualTo(1), "and the microphone stops at once");
            v.PttHeld = true;
            v.Process(0.1);
            Assert.That(v.Capturing, Is.False, "paused: it stays off");
            v.Notification(NetVoice.AppEvent.Resumed);
            v.Process(0.1);
            Assert.That(v.Capturing && io.Plays == 2, Is.True, "back: the next frame starts the input afresh");
            v.SetPushToTalk(true);
            v.Process(0.1);
            Assert.That(v.Capturing, Is.False, "PUSH TO TALK: the microphone runs only while TALK is held");
            v.PttHeld = true;
            v.Process(0.1);
            io.Mic.AddRange(new float[NetVoice.FRAME_SAMPLES]);
            v.Process(0.1);
            Assert.That(v.FramesSent, Is.EqualTo(6), "TALK held: even a quiet frame goes, alone (no frames before it)");
            v.PttHeld = false;
            v.Process(0.1);
            Assert.That(!v.Capturing && v.FramesSent == 6, Is.True, "TALK let go: the microphone stops (nothing waited)");
            g.Settings["mic_mode"] = (long)NetVoice.OFF;
            v.SetPushToTalk(false);
            v.Process(0.1);
            Assert.That(v.Capturing, Is.False, "the mic OFF: nothing runs");
            int published = 0;
            foreach (byte[] packet in c.OutQ)
            {
                if (RelayLimits.TopicOf(packet) == Cloud.ROOT + "/g/" + CloudGroupVoiceTests.Gid + "/v")
                    published++;
            }
            Assert.That(published, Is.EqualTo(6), "each frame sent is one message on the group's voice topic");
        }

        [Test]
        public void TheGateNeedsMoreWhileTheGameIsLoud()
        {
            NetVoice v = Voice(out FakeVoiceIo io, out _);
            v.OnAndroid = false;
            v.Ready();
            Assert.That(v.GateNeed(), Is.EqualTo(NetVoice.GATE_OPEN));
            v.TestLoop = true;
            io.Loud = true;
            v.Process(1.0 / 60.0);
            Assert.That(v.GateNeed(), Is.EqualTo(NetVoice.GATE_LOUD), "the game's own sound loud while it captures: GATE_LOUD");
            io.Loud = false;
            Advance(NetVoice.ECHO_MS);
            Assert.That(v.GateNeed(), Is.EqualTo(NetVoice.GATE_OPEN), "ECHO_MS later: GATE_OPEN again");
        }

        [Test]
        public void TheCloudPhonesToneSpeaksAndLogsEveryThreeSeconds()
        {
            NetVoice.ToneSource = true;
            NetVoice v = Voice(out FakeVoiceIo io, out GameState g);
            v.Ready();
            v.TestLoop = true;
            for (int i = 0; i < 200; i++)
                v.Process(1.0 / 60.0);
            Assert.That(io.Plays + io.Stops, Is.EqualTo(0), "the tone needs no microphone");
            Assert.That(v.Capturing, Is.True);
            Assert.That(v.FramesHeard, Is.EqualTo(10), "the MIC TEST's player (never mixed here) holds ten frames");
            Assert.That(log.Lines, Is.EqualTo(new[] { "print: VOICE ch= mic=OFF spk=ALL capturing=true sent=0 heard=10 talkers=0" }),
                "_process's line, every 3 s");
            Assert.That(v.MicAllowed(), Is.True, "the tone needs no permission");
        }

        [Test]
        public void TheVoiceBusVolumeIsGameApplySettings()
        {
            Voice(out _, out GameState g);
            foreach ((object vol, double gain) in new (object, double)[] { (80L, 0.8), (100L, 1.0), (150L, 1.0), (0L, 0.0), (-5L, 0.0), (0.05, 0.0), (0.2, 0.002), (55.5, 0.555) })
            {
                g.Settings["vol_voice"] = vol;
                Assert.That(NetVoice.VoiceGain(g), Is.EqualTo(gain).Within(1e-12), "vol_voice " + vol);
            }
        }

        // ---------------------------------------------------------------- the generator's ring

        [Test]
        public void TheRingIsGodotsGeneratorRing()
        {
            var r = new VoiceRing();
            Assert.That(r.Size, Is.EqualTo(8192), "2^nearest_shift(8000 * 0.6)");
            Assert.That(r.FramesAvailable, Is.EqualTo(8191), "one frame always free");
            Assert.That(VoiceRing.NearestShift(4800), Is.EqualTo(13));
            Assert.That(VoiceRing.NearestShift(4096), Is.EqualTo(13), "(Godot's nearest_shift: the bits the number needs)");
            Assert.That(VoiceRing.NearestShift(0), Is.EqualTo(0));
            var s = new float[8191];
            for (int i = 0; i < s.Length; i++)
                s[i] = i / 8191f;
            Assert.That(r.Push(s, 8000), Is.True);
            Assert.That(r.Push(s, 192), Is.False, "push_buffer takes all or nothing");
            Assert.That(r.FramesQueued, Is.EqualTo(8000));
            var into = new float[9000];
            Assert.That(r.Read(into, 0, 9000), Is.EqualTo(8000), "the mixer reads what is there ...");
            Assert.That(into[7999], Is.EqualTo(s[7999]));
            Assert.That(into[8000] == 0f && into[8999] == 0f && r.Skips == 1, Is.True, "... then silence: one skip (a read that ran dry)");
            r.Read(into, 0, 10);
            Assert.That(r.Skips, Is.EqualTo(2), "each read that runs dry is one more");
            Assert.That(r.Push(s, 8191), Is.True, "around the end of the ring");
            Assert.That(r.Read(into, 5, 8191), Is.EqualTo(8191));
            Assert.That(into[5 + 8190], Is.EqualTo(s[8190]));
            r.Push(s, 10);
            r.Clear();
            Assert.That(r.FramesAvailable, Is.EqualTo(8191));
        }

        // ---------------------------------------------------------------- the mixer's resampler over the ring

        /// The ring holding `values`, its playback begun (start(): the first 128 frames read at once).
        static VoicePlayback Begun(params float[] values)
        {
            var ring = new VoiceRing();
            Assert.That(ring.Push(values, values.Length), Is.True);
            var p = new VoicePlayback(ring);
            p.Begin();
            return p;
        }

        [Test]
        public void ThePlaybackIsGodotsResamplerOverTheRing()
        {
            // mix_increment: Godot's rates are 32-bit floats and the increment is cut, not rounded.
            Assert.That(VoicePlayback.Increment(8000.0), Is.EqualTo(65536UL), "1:1");
            Assert.That(VoicePlayback.Increment(16000.0), Is.EqualTo(32768UL));
            Assert.That(VoicePlayback.Increment(48000.0), Is.EqualTo(10922UL), "8000 / 48000 * 65536 = 10922.67, cut");
            Assert.That(VoicePlayback.Increment(44100.0), Is.EqualTo(11888UL), "8000 / 44100 * 65536 = 11888.62, cut");

            // At 8 kHz out, each output is y1 of its four: the ring's frames two frames late (the history's two silent
            // ones first), and the ring read 128 frames at a time.
            var ramp = new float[400];
            for (int i = 0; i < ramp.Length; i++)
                ramp[i] = (i + 1) / 1000f;
            VoicePlayback one = Begun(ramp);
            Assert.That(one.Ring.FramesQueued, Is.EqualTo(400 - 128), "start() read the first 128 at once");
            var outBuf = new float[256];
            one.Mix(outBuf, 0, 256, 8000.0);
            Assert.That(outBuf[0] == 0f && outBuf[1] == 0f, Is.True, "two frames of the silent history first");
            for (int i = 2; i < 256; i++)
                Assert.That(outBuf[i], Is.EqualTo(ramp[i - 2]), "frame " + i);
            Assert.That(one.Ring.FramesQueued, Is.EqualTo(400 - 3 * 128), "a read each 128 frames played (the second at 128)");
            Assert.That(one.Ring.Skips, Is.EqualTo(0));

            // At 16 kHz out, every other one is between two samples: Godot's cubic gives the Catmull-Rom curve, so a
            // single 1 among 0s comes out as -1/16, 9/16, 1, 9/16, -1/16 around it, a line stays a line.
            var spike = new float[16];
            spike[4] = 1f;
            VoicePlayback two = Begun(spike);
            var o2 = new float[24];
            two.Mix(o2, 0, 24, 16000.0);
            var want = new float[24];
            want[9] = -0.0625f;
            want[11] = 0.5625f;
            want[12] = 1f;
            want[13] = 0.5625f;
            want[15] = -0.0625f;
            Assert.That(o2, Is.EqualTo(want), "the spike at internal frame 8: out[2k] is frame k+2, out[2k+1] halfway on");
            VoicePlayback line = Begun(ramp);
            var o3 = new float[200];
            line.Mix(o3, 0, 200, 16000.0);
            for (int k = 2; k < 99; k++)
            {
                Assert.That(o3[2 * k + 2], Is.EqualTo(ramp[k - 1]), "on a sample");
                Assert.That(o3[2 * k + 3], Is.EqualTo((ramp[k - 1] + ramp[k]) / 2f).Within(1e-6), "halfway on a line");
            }

            // A dry ring plays silence and counts a skip for each read that found it so (begin's read is one).
            var dry = new VoicePlayback(new VoiceRing());
            dry.Begin();
            var o4 = new float[1000];
            o4[999] = 5f;
            dry.Mix(o4, 0, 1000, 48000.0);
            Assert.That(Array.TrueForAll(o4, x => x == 0f), Is.True, "silence");
            Assert.That(dry.Ring.Skips, Is.EqualTo(2), "begin, then one more read: 1000 frames at 48 kHz are 166 at 8 kHz");

            // At 48 kHz the ring's 8191 frames play a little over a second: 48000 frames read 63 x 128 of them.
            var second = new float[8191];
            for (int i = 0; i < second.Length; i++)
                second[i] = 0.5f;
            VoicePlayback out48 = Begun(second);
            var o5 = new float[48000];
            out48.Mix(o5, 0, 48000, 48000.0);
            Assert.That(o5[47999], Is.EqualTo(0.5f), "still playing after 48000 frames (10922 / 65536 of a frame each)");
            Assert.That(out48.Ring.FramesQueued, Is.EqualTo(8191 - 63 * 128), "63 reads of 128: 7999.5 frames played");
            Assert.That(out48.Ring.Skips, Is.EqualTo(0));
            Assert.That(() => out48.Mix(o5, 47990, 11, 48000.0), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }
    }
}
