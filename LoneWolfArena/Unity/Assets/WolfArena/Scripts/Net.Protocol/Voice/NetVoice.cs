// Relay lane, STEP 3d: Assets/WolfArena/Scripts/Net.Protocol/Voice/NetVoice.cs, assembly WolfArena.Net.Protocol
// (engine-free). Ported from the Godot game at the pin 19eeff1: scripts/net_voice.gd (Tools/ported_from/relay.txt), all
// of it: the consts, the codec (IMA ADPCM, 8 kHz mono, 100 ms frames of at most 404 bytes, the same packet layout), the
// open microphone's gate, the modes, the permission's states, the capture's cut to 8 kHz, the test tone, the talkers'
// jitter rules and the NO MIC INPUT detector. What net_voice.gd asks of Godot's engine (the microphone, its capture bus,
// the talkers' generators, the buses' peaks) goes through IVoiceIo (Unity's: Net/Voice/UnityVoiceIo); the OS's
// permission through IPlatform (MicGranted, RequestMic: RECORD_AUDIO); the settings through GameState.
// THE C# DIFFERENCES:
//   - NetVoice is not a Node: App's Net step makes the one hub (NetHost.VoiceService, Godot's hub(): on first use, for
//     the app's whole life) and runs its Process every frame (_process), Ready (_ready), ExitTree (_exit_tree) and
//     Notification (the app's pause, resume and focus: _notification). The talkers' players are IVoicePlayer.
//   - THE OWNER CHANGE of 5 Dec 22:40: the online match runs on the match server and has no phone-to-phone session.
//     [sp-talk] Its voice is the match's talk room (Cloud.MatchTalk.cs: the online Cloud in session in that room is
//     Game.session, SessionCloud(), channel "match"); out of it voice goes to the lobby's group or custom room (channel
//     "group": Cloud.SendGroupVoice), as in Godot out of a match. While talk with strangers is off (Core.Rules'
//     TalkReach) the MIC's ALL goes to the teammates only in that room (SendMode). The lan lane's STEP 4:
//     channel "match" for PLAY WITHOUT INTERNET, whose 1 vs 1 is a match room on the local network: Game.session is
//     GameSession (that match's Cloud, App's LanHooks sets the seam; null otherwise), its frames go out through
//     Cloud.SendVoice, and Game.lan's (GameLan) and Game.session's voice_from reach on_voice as Game.cloud's does.
//   - mic_mode(), speaker_mode(), push_to_talk() and is_muted() read the Game autoload in Godot: here the static ones
//     take the GameState (Cloud's _sync_group_voice reads them with its own), the hub's read its own.
//   - The permission's answer (Godot: SceneTree.on_request_permissions_result) comes through IPlatform.RequestMic's
//     callback: true at once (request_permission's true) or later, on the main thread (the platform's Process): an
//     answer given at once that is a refusal waits for the next Process, as Godot's signal comes in a later frame.
//   - Godot's frames are PackedFloat32Array and Vector2 (32-bit floats) with GDScript's 64-bit float arithmetic in
//     between: so here (float storage, double arithmetic). roundi is Godot's (half away from zero) until the foundation
//     lane's GMath.Roundi is on this branch (CATCH-UP foundation: then GMath.Roundi).
// UNITY ONLY (sp-voice lane): TalkLevel(id) and TalkHeld, the level the speaking indicator (Core.Rules' TalkPulse) shows
// for a player: this phone's microphone while its voice goes out, another player's frame as it plays here (each talker
// keeps when its pushed frames play and their RMS: Talker.Plays, LevelAt). Nothing Godot does changes (NetVoiceTalkTests).
// UNITY ONLY (lan21: MI-1, VC-RISK-01; Tools/ported_from/unity_only.txt): PLAY WITHOUT INTERNET's mic check (StartMicCheck,
// on HOST or JOIN: the microphone runs MIC_CHECK_MS before any pairing, and only zeros hold MIC OFF for that LAN match with
// MIC_OFF_NOTE), and AskMic in a LOCAL match, which asks nothing (LOBBY_FIRST_NOTE); MicNote carries both notes
// (NetVoiceMicCheckTests). [lan21: VC-RISK-04, GAP-F3] NO_INPUT_NOTE says why the microphone gives nothing
// (Godot's text is its head, NO_INPUT_MARK: NetVoiceGoldenTests' NOT_AS_GODOT), and MicNote says it for the match HUD.
// UNITY ONLY (Tools/ported_from/gap_social.txt): a mute is kept in the save until it is lifted (SetMuted: GameState.Mute),
// where Godot's lasts as long as the app runs, and it is every talk's: the typed and quick lines, stickers and marks of a
// muted player are dropped as a blocked player's are (Cloud's match room and group chat, NetChat's team chat).
// Held to Godot by NetVoiceTests (Goldens/Relay/voice.txt, make_voice.gd: the consts, the codec, the gate, the tables,
// the capture's cut, the tone; and the cases of tests/voice_unit.gd, by name).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    /// Voice between players, as the reference does it: the SPEAKER plays the others (ALL by
    /// default), the MIC is OFF until the player picks ALL or GROUP (asking Android for the microphone,
    /// RECORD_AUDIO, at that moment). One NetVoice (`hub()`, made on first use under the tree's root,
    /// it outlives scene changes) runs the microphone and every player's sound:
    ///  - CHANNELS (`channel()`): in a match (Game.session in session: the 1 vs 1, online or LOCAL, and
    ///    DUO / SQUAD) the match room (Cloud.send_voice: "vo" to everyone, "vg" to the own team only);
    ///    out of one, the lobby GROUP or CUSTOM ROOM this phone is in (Cloud.send_group_voice, the group
    ///    room's own voice topic). Every frame goes inside that room's end-to-end encryption and is
    ///    never stored. No channel (alone, offline): the microphone does not run.
    ///  - MIC MODE (setting mic_mode): OFF / ALL (everyone in the match, room or group: in a 1 vs 1 the
    ///    opponent too) / GROUP (the player's own group or team; with no teammates it sends nothing).
    ///    The open microphone sends only while the player speaks (`gate_next`: GATE_FRAMES frames in a
    ///    row louder than GATE_OPEN open it, GATE_HANG quiet frames close it, the frame before the voice
    ///    goes too). A phone without headphones hears its own loudspeaker, so while another player's
    ///    voice plays here (until ECHO_MS after it) the gate needs GATE_ECHO: the player's own voice,
    ///    close to the phone, gets through and the quieter echo of the loudspeaker does not (a talker who
    ///    never stops cannot shut the others out), and it needs GATE_LOUD while the game's own sound is
    ///    loud (shots, steps: OUT_LOUD_DB on the SFX or Voice bus); PUSH TO TALK (setting push_to_talk) sends only while TALK is held (`ptt_held`) and
    ///    runs the microphone only then.
    ///  - SPEAKER MODE (setting speaker_mode): OFF / ALL / GROUP (only teammates: Cloud.voice_from's
    ///    `mate`). A player muted (`set_muted`) or blocked is never played.
    ///  - Each talker gets an AudioStreamGenerator of its own (so two talkers mix) on the bus OUT_BUS,
    ///    whose volume is SOUND > VOICE CHAT > VOICE (setting vol_voice, Game.apply_settings), with a
    ///    small jitter buffer (START_FRAMES before it starts, MAX_QUEUE at most). `speaking(id)`: a frame
    ///    of that player played within SPEAKING_MS (the HUD's and the lobby's speaking marks); "" is
    ///    this phone (its gate open).
    ///  - MIC TEST (SOUND > VOICE CHAT, `test_loop`): the microphone's frames come back here through
    ///    the codec (what the others would hear) with the level meter (`level`), nothing is sent.
    /// The permission (perm_state): not asked, waiting (the system's question open), granted, denied
    /// (asked again only on the player's next tap) or denied for good ("don't ask again": Android shows
    /// no question any more, so the game never asks again and only says where to allow it). A refusal
    /// puts MIC MODE back to OFF with one note (mic_refused: REFUSED_NOTE). The OS calls are a seam
    /// (os_granted, os_request) the tests replace. Capturing with nothing but silence for NO_INPUT_MS
    /// (no frames, or exact zeros: a microphone another app holds, an input that never started) logs
    /// "voice: no input", shows NO MIC INPUT (MIC TEST, under the match's mic) and starts the stream
    /// once more; so does the grant, and the app's focus coming back while it captures.
    /// The microphone plays into the muted bus BUS through an AudioEffectCapture; the sound is cut to
    /// 8 kHz mono and packed as IMA ADPCM (4 bits a sample) in FRAME_MS frames (`encode`). On Android
    /// Godot starts the input only when the microphone stream starts, and it fails without the
    /// permission: when the permission arrives later (or the app comes back from the background) the
    /// stream is started again. `tone_source` (tests and the cloud phones, which have no microphone:
    /// LW_VOICE_TONE=1 in a debug build, or SETTINGS' hidden test switch) replaces the microphone with a
    /// generated tone that speaks for TONE_ON_S and pauses for TONE_OFF_S.
    public sealed class NetVoice
    {
        public const int RATE = 8000;
        public const int FRAME_MS = 100;
        public const int FRAME_SAMPLES = RATE * FRAME_MS / 1000;           // 800
        public const int HEADER = 4;                                       // version, predictor (int16), step index
        public const int MAX_FRAME = HEADER + FRAME_SAMPLES / 2;           // 404 bytes
        public const int MAX_B64 = 600;                                    // its base64 is 540 characters
        public const double MAX_FRAMES_S = 14.0;                           // frames a second accepted (10 are sent)
        public const int START_FRAMES = 2;
        public const int MAX_QUEUE = 6;
        public const double START_WAIT_S = 0.25;
        public const string BUS = "VoiceIn";
        public const string OUT_BUS = "Voice";                             // made by Game (_setup_audio_buses)
        public const string MIC_PERMISSION = "android.permission.RECORD_AUDIO";
        /// The modes of the settings mic_mode and speaker_mode.
        public const int OFF = 0;
        public const int ALL = 1;
        public const int GROUP = 2;
        public static readonly IReadOnlyList<string> MODE_NAMES = new[] { "OFF", "ALL", "GROUP" };
        /// The open microphone's gate: RMS of a 100 ms frame (-1..1) that opens it, and the quiet frames
        /// it stays open after the voice dropped (the ends of words are not cut).
        public const double GATE_OPEN = 0.02;
        public const int GATE_HANG = 6;
        public const int GATE_FRAMES = 2;                                  // loud frames in a row that open it (a click does not)
        public const double GATE_LOUD = 0.07;                              // what opens it while the game itself is loud (-23 dBFS)
        public const long ECHO_MS = 400;                                   // after another player's voice played here: GATE_ECHO
        public const double GATE_ECHO = 0.12;                              // what opens it while another player's voice plays here (-18 dBFS:
                                                                           // the own voice close to the phone, not the loudspeaker's echo)
        public const double OUT_LOUD_DB = -12.0;                           // the SFX / Voice bus peak that counts as loud (shots; not the ambience)
        public const double NEVER = 2.0;                                   // (above any frame's RMS: the gate stays shut)
        public const long SPEAKING_MS = 450;
        public const int MAX_TALKERS = 8;                                  // players heard at once (the oldest quiet one makes room)
        public const long QUIET_FREE_MS = 15000;                           // a talker's player is freed after this long without a frame
        public const double TONE_HZ = 440.0;
        public const double TONE_ON_S = 1.0;
        public const double TONE_OFF_S = 1.5;                              // (longer than the gate's hang: it closes between words)
        public const string ME = "";                                       // this phone in `speaking` and the MIC TEST's player
        public const string REFUSED_NOTE = "MICROPHONE NOT ALLOWED - ALLOW IT FOR WOLF ARENA IN ANDROID SETTINGS";
        /// [lan21: VC-RISK-04, GAP-F3; Godot's is NO_INPUT_MARK alone] Why: Quick Settings' microphone access off
        /// (Android then gives the app silence), or a call holding the microphone.
        public const string NO_INPUT_NOTE = "NO MIC INPUT - MIC ACCESS OFF? (QUICK SETTINGS) / A CALL?";
        /// [lan21] Godot's NO_INPUT_NOTE, NO_INPUT_NOTE's head: the short mark under the match's mic.
        public const string NO_INPUT_MARK = "NO MIC INPUT";
        public const long NO_INPUT_MS = 2000;                              // capturing with no frames (or only zeros) this long: no input
        /// [Unity only, lan21] PLAY WITHOUT INTERNET's mic check (StartMicCheck): the microphone runs this long on HOST or
        /// JOIN, before any pairing; only exact zeros hold MIC OFF for the LAN match, with MIC_OFF_NOTE.
        public const long MIC_CHECK_MS = 2000;
        public const string MIC_OFF_NOTE = "MIC ACCESS IS OFF IN QUICK SETTINGS";
        /// [Unity only, lan21] A LOCAL match's MIC tap without the permission: never asked there (its question would pause
        /// the match), this note instead.
        public const string LOBBY_FIRST_NOTE = "ALLOW THE MIC IN THE LOBBY FIRST";
        /// The microphone permission as this phone knows it (perm_state).
        public const string PERM_NOT_ASKED = "not_asked";
        public const string PERM_WAITING = "waiting";                      // the system's question is open
        public const string PERM_GRANTED = "granted";
        public const string PERM_DENIED = "denied";                        // refused once: asked again only on the player's next tap
        public const string PERM_DENIED_FOREVER = "denied_forever";        // "don't ask again": no dialog comes any more, never asked again
        public const long QUICK_DENIAL_MS = 400;                           // a refusal this fast with no dialog seen: "don't ask again"
        public const long GRANT_CHECK_MS = 1000;                           // the capture loop asks the system for the permission this often at most

        static readonly int[] steps =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80,
            88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724,
            796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428,
            4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385,
            24623, 27086, 29794, 32767,
        };
        static readonly int[] indexStep = { -1, -1, -1, -1, 2, 4, 6, 8 };
        public static readonly IReadOnlyList<int> STEPS = steps;
        public static readonly IReadOnlyList<int> INDEX_STEP = indexStep;

        /// signal frame_ready(frame): every frame the microphone lets out (sent, or the MIC TEST's).
        public event Action<byte[]> FrameReady;
        /// signal changed: a mode, a mute or the microphone changed (the buttons redraw).
        public event Action Changed;
        /// signal mic_refused: Android refused the microphone: the mic is OFF again (REFUSED_NOTE).
        public event Action MicRefused;
        /// [Unity only, lan21] A note about the microphone for the screen that shows it (the match HUD): LOBBY_FIRST_NOTE
        /// (AskMic in a LOCAL match), MIC_OFF_NOTE (the mic check heard only zeros), NO_INPUT_NOTE (CheckInput).
        public event Action<string> MicNote;

        /// (static var _hub) The one NetVoice. [C#: App's Net step makes it (NetHost.VoiceService) and sets it here.]
        public static NetVoice Hub { get; set; }
        /// Game.session as the voice reads it: the Cloud of the match being played phone to phone (PLAY WITHOUT
        /// INTERNET's: the lan lane's App LanHooks sets it), null while none (the "match" channel then never comes).
        public static Func<Cloud> GameSession;
        /// Game.lan as the voice reads it: PLAY WITHOUT INTERNET's Cloud once made (App's LanHooks), else null.
        public static Func<Cloud> GameLan;
        /// Tests and the cloud phones: a generated tone instead of the microphone (no permission needed).
        /// [C#: LW_VOICE_TONE is read where Godot reads it (not OS.has_feature("template")): the Unity Editor and
        /// dotnet, never a player build; SETTINGS' hidden test switch sets it there.]
        public static bool ToneSource = ToneFromEnvironment();
        /// (_muted) Muted for this run only: whom the save cannot name (SetMuted).
        static readonly HashSet<string> muted = new HashSet<string>(StringComparer.Ordinal);

        public bool Capturing;                         // the microphone (or the test tone) runs
        public bool Sending;                           // frames go out now: the gate is open, or TALK is held
        public bool PttHeld;                           // PUSH TO TALK: the TALK button is held
        public bool TestLoop;                          // MIC TEST: the own voice back here, nothing sent
        public double Level;                           // RMS of the last frame (0..1): the MIC TEST's meter
        public long FramesSent;
        public long FramesHeard;                       // frames pushed into a talker's generator
        public string PermState = PERM_NOT_ASKED;
        public bool NoInput;                           // capturing, but the microphone gives nothing (NO_INPUT_NOTE)
        public long Restarts;                          // times the microphone's stream was started again (tests, logs)
        public bool Checking;                          // [lan21] PLAY WITHOUT INTERNET's mic check runs (StartMicCheck)
        public bool MicHeld;                           // [lan21] ... and heard only zeros: MIC OFF for the LAN match (HoldsMic)
        internal long CheckFrom = -1;                  // [lan21] when the check's microphone started (-1: it does not run)
        internal bool CheckHeard;                      // [lan21] a sample that was not silence came during the check
        internal bool CheckAway;                       // [lan21] the app lost focus during the check: it waits for FocusIn
        internal bool CheckOnly;                       // [lan21] the microphone runs for the check alone: nothing sent or shown
        bool lanBefore;                                // [lan21] InLocalMatch() at the last Process (its end lets the hold go)

        readonly GameState game;
        readonly IPlatform platform;
        readonly IClock clock;
        readonly ILog log;
        readonly IVoiceIo io;
        readonly Func<Cloud> cloudOf;                  // Game.cloud (null: none yet)
        Cloud heardCloud;                              // the Cloud whose voice_from reaches on_voice
        readonly List<Cloud> heardToo = new List<Cloud>();   // ... and Game.lan's and Game.session's (HearToo)
        bool inTree;                                   // (is_inside_tree(): Ready ran, ExitTree did not)

        internal IVoicePlayer Out;                     // (_out) the MIC TEST's player (ME)
        internal readonly List<Talker> Talkers = new List<Talker>();   // (_talkers) id -> {"player", "gen", "queue", "wait", "room", "ms"}, in Godot's order
        internal float[] Pending = new float[FRAME_SAMPLES * 4];       // (_pending) 8 kHz samples not framed yet
        internal int PendingN;
        internal double Acc;                           // (_acc) resampling: input frames summed into the next 8 kHz sample
        internal long AccN;                            // (_acc_n)
        internal double Phase;                         // (_phase)
        internal double ToneT;                         // (_tone_t)
        internal double ToneDue;                       // (_tone_due)
        internal readonly GateState Gate = new GateState();          // (_gate)
        internal readonly List<byte[]> Prev = new List<byte[]>();    // (_prev) the last frames before the gate opened (they go first)
        internal long EchoUntil;                       // (_echo_until) ms: another player's voice played here until then (+ECHO_MS)
        internal long LoudUntil;                       // (_loud_until) ms: the game's own sound was loud until then (+ECHO_MS)
        internal readonly Dictionary<string, long> Heard = new Dictionary<string, long>(StringComparer.Ordinal);   // (_heard) id -> when its last frame came (ms; ME: the last one sent)
        internal bool Asking;                          // (_asking)
        internal bool Paused;                          // (_paused)
        internal int SpeakerBack = ALL;                // (_speaker_back) the match's speaker button turns this back on
        internal double LogT;                          // (_log_t)
        internal long AskMs = -1;                      // (_ask_ms) when the permission was last asked for
        internal bool FocusLost;                       // (_focus_lost) the app lost focus since then (the system's dialog showed)
        internal int Denials;                          // (_denials)
        internal long InputMs;                         // (_input_ms) when the microphone last gave a frame that was not silence
        internal bool InputRetry;                      // (_input_retry) the one restart after NO_INPUT_MS was made
        internal bool Granted;                         // (_granted) the microphone permission as the system last said
        internal long GrantedMs = -GRANT_CHECK_MS;     // (_granted_ms) ... and when it was asked (a system call: not every frame)
        float[] capture = new float[0];                // [C#: ReadCapture's buffer, kept]
        readonly float[] decoded = new float[FRAME_SAMPLES];          // [C#: a frame decoded for a generator, kept]
        bool? answerLater;                             // [C#: a refusal RequestMic gave at once: _on_permission at the next Process]

        /// The OS seam (tests replace them): whether RECORD_AUDIO is granted, and the request (true when
        /// granted at once; false when a question is shown, or with "don't ask again" none).
        /// [C#: instance seams, made from IPlatform (os_granted: MicGranted; os_request: RequestMic).]
        public Func<bool> OsGranted;
        public Func<bool> OsRequest;
        /// on_android: OS.get_name() == "Android" (IPlatform.OsName).
        public bool OnAndroid;

        /// NetVoice.new() [C#: with what it reads of the engine and the autoloads; `cloudOf` gives Game.cloud].
        public NetVoice(GameState game, IPlatform platform, IClock clock, ILog log, IVoiceIo io, Func<Cloud> cloudOf = null)
        {
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.platform = platform;
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.log = log;
            this.io = io;
            this.cloudOf = cloudOf;
            OnAndroid = platform != null && platform.OsName == "Android";
            OsGranted = () => this.platform != null && this.platform.MicGranted;
            OsRequest = RequestFromPlatform;
        }

        static bool ToneFromEnvironment()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            return Environment.GetEnvironmentVariable("LW_VOICE_TONE") == "1";
#else
            return false;
#endif
        }

        /// The open microphone's gate as gate_next keeps it ({"open", "hang", "loud"}).
        public sealed class GateState
        {
            public bool Open;
            public long Hang;
            public long Loud;

            internal void Reset()
            {
                Open = false;
                Hang = 0;
                Loud = 0;
            }
        }

        /// One talker: {"player", "gen", "queue", "wait", "room", "ms"} (gen: Started, the playback taken).
        internal sealed class Talker
        {
            internal string Id;
            internal IVoicePlayer Player;
            internal bool Started;                     // ("gen" not null)
            internal readonly List<byte[]> Queue = new List<byte[]>();
            internal double Wait;
            internal long Room;
            internal long Ms;
            // [sp-voice, Unity only: the speaking indicator's level, TalkLevel] the last PLAYS frames pushed into the
            // generator: when each starts playing (ms, this phone's clock) and its RMS, a ring (kept: nothing per frame)
            internal readonly long[] PlaysAt = new long[PLAYS];
            internal readonly double[] PlaysRms = new double[PLAYS];
            internal int PlaysNext;
            internal int PlaysN;

            /// A frame pushed: it plays from `at` (ms) for FRAME_MS, at `rms`.
            internal void Plays(long at, double rms)
            {
                PlaysAt[PlaysNext] = at;
                PlaysRms[PlaysNext] = rms;
                PlaysNext = (PlaysNext + 1) % PLAYS;
                PlaysN = Math.Min(PlaysN + 1, PLAYS);
            }

            /// The RMS of the frame playing at `now` (ms): the newest one that has started, while it lasts; else 0.
            internal double LevelAt(long now)
            {
                for (int k = 1; k <= PlaysN; k++)
                {
                    int i = (PlaysNext - k + PLAYS) % PLAYS;
                    if (PlaysAt[i] <= now)
                        return now < PlaysAt[i] + FRAME_MS ? PlaysRms[i] : 0.0;
                }
                return 0.0;
            }
        }

        /// [sp-voice] The frames a talker's level ring keeps: more than its generator holds (VoiceRing: ten of FRAME_SAMPLES).
        internal const int PLAYS = 12;

        // ---------------------------------------------------------------- the settings

        /// [C#, lan21: OFF while the hub's mic check holds the mic for the LAN match (HoldsMic); else the setting.]
        public static int MicMode(GameState g) =>
            Hub != null && ReferenceEquals(Hub.game, g) && Hub.HoldsMic() ? OFF : SavedMicMode(g);

        /// [lan21] mic_mode as saved (the player's MIC MODE), whatever the mic check holds.
        public static int SavedMicMode(GameState g) => Clampi(GV.Int(g.Settings.Get("mic_mode", (long)OFF)), OFF, GROUP);

        /// [Unity only, lan21] A LOCAL match: PLAY WITHOUT INTERNET's Game.session in its session (GameSession), from the
        /// pairing in the lobby to the match's end.
        public static bool InLocalMatch() => GameSession?.Invoke() is Cloud s && s.InSession;

        /// [Unity only, lan21] The mic check heard only zeros and this is the LAN match it was made for: MIC is OFF.
        internal bool HoldsMic() => MicHeld && InLocalMatch();

        public static int SpeakerMode(GameState g) => Clampi(GV.Int(g.Settings.Get("speaker_mode", (long)ALL)), OFF, GROUP);

        public static bool PushToTalk(GameState g) => GV.Truthy(g.Settings.Get("push_to_talk", false));

        /// mic_mode() with this hub's settings. [lan21: OFF while the mic check holds it (HoldsMic).]
        public int MicMode() => HoldsMic() ? OFF : SavedMicMode(game);

        /// speaker_mode() with this hub's settings.
        public int SpeakerMode() => SpeakerMode(game);

        /// push_to_talk() with this hub's settings.
        public bool PushToTalk() => PushToTalk(game);

        /// Muted (V4), or blocked: never played, and nothing they say is shown.
        public static bool IsMuted(string id, GameState g) => Muted(id, g) || (id != "" && g.IsBlocked(id));

        /// Muted here with a MUTE button (`g`: the game whose player it is, null: none). Asked every frame: a set's answer,
        /// nothing allocated.
        internal static bool Muted(string id, GameState g) => id != null && (muted.Contains(id) || (g != null && g.IsMuted(id)));

        /// is_muted(id) with this hub's profile.
        public bool IsMuted(string id) => IsMuted(id, game);

        /// MUTE and UNMUTE. [Unity only: kept in the save (GameState.Mute, with the name this phone knows the player by), so
        /// it holds after a restart, until it is lifted here or in PROFILE > BLOCKED. Without the game's state, or for an id
        /// that is no player's, it lasts as long as the app runs, as Godot's does.]
        public static void SetMuted(string id, bool on)
        {
            GameState g = Player();
            if (!on)
            {
                muted.Remove(id);
                g?.Unmute(id);
            }
            else if (g != null && g.IsPlayerId(id))
                g.Mute(id, NameOf(id));
            else
                muted.Add(id);
            if (Hub != null)
            {
                Hub.DropTalker(id);
                Hub.Changed?.Invoke();
            }
        }

        /// This phone's player: the hub's game, else the app's (null: neither is there yet).
        static GameState Player() => Hub != null ? Hub.game : Services.TryGet(out GameState g) ? g : null;

        /// The name a player goes by in the match, the team or room, or the lobby now ("": in none of them).
        static string NameOf(string id)
        {
            string who = Hub?.SessionCloud()?.NameOf(id) ?? "";
            return who != "" ? who : Hub?.cloudOf?.Invoke()?.NameOf(id) ?? "";
        }

        /// Whether that player was heard within SPEAKING_MS (ME: this phone's own voice going out).
        public static bool Speaking(string id)
        {
            if (Hub == null || !Hub.Heard.TryGetValue(id, out long at))
                return false;
            return Hub.clock.TicksMs - at < SPEAKING_MS;
        }

        /// The volume of the bus OUT_BUS as game.gd apply_settings sets it (_set_bus("Voice", settings.vol_voice)): the
        /// linear gain (0 when the bus is muted). [C#: the data lane's Audio.BusGain("Voice") gives the same.]
        public static double VoiceGain(GameState g)
        {
            double lin = Math.Min(Math.Max(GV.Float(g.Settings.Get("vol_voice", 80L)) / 100.0, 0.0), 1.0);
            return lin <= 0.001 ? 0.0 : Math.Max(lin, 0.001);
        }

        /// Tests only: no player muted for this run, no hub, no Game.session or Game.lan.
        public static void ResetForTests()
        {
            muted.Clear();
            Hub = null;
            GameSession = null;
            GameLan = null;
        }

        /// Whether a frame from a player is played: the speaker mode (GROUP: teammates only), mutes.
        public static bool Hears(bool mate, int mode, bool isMuted)
        {
            if (isMuted || mode == OFF)
                return false;
            return mode == GROUP ? mate : true;
        }

        /// What the microphone sends in a channel: "" nothing, "all" to everyone, "group" to teammates.
        public static string Sends(int mode, string ch, long mateN)
        {
            if (mode == OFF || ch == "")
                return "";
            if (mode == GROUP)
                return mateN > 0 ? "group" : "";
            return "all";
        }

        /// The open microphone's gate over one frame's RMS. Shut, GATE_FRAMES frames in a row from `need`
        /// open it (GATE_OPEN; GATE_LOUD while the game is loud; GATE_ECHO while another player's voice
        /// plays here; NEVER: shut). Open, frames from GATE_OPEN keep it open (GATE_LOUD when `need` is higher: the player's own
        /// voice, close to the phone, is louder than its loudspeaker), GATE_HANG quieter ones close it.
        /// `state`: {"open", "hang", "loud"}.
        public static bool GateNext(GateState state, double rms, double need = GATE_OPEN)
        {
            if (state.Open)
            {
                state.Loud = 0;
                if (rms >= (need <= GATE_OPEN ? GATE_OPEN : GATE_LOUD))
                {
                    state.Hang = GATE_HANG;
                }
                else
                {
                    state.Hang -= 1;
                    if (state.Hang <= 0)
                        state.Open = false;
                }
                return state.Open;
            }
            state.Loud = rms >= need ? state.Loud + 1 : 0;
            if (state.Loud >= GATE_FRAMES)
            {
                state.Open = true;
                state.Hang = GATE_HANG;
            }
            return state.Open;
        }

        public static double RmsOf(float[] samples) => RmsOf(samples, 0, samples?.Length ?? 0);

        /// rms_of(samples.slice(at, at + n))
        public static double RmsOf(float[] samples, int at, int n)
        {
            if (n <= 0)
                return 0.0;
            double sum = 0.0;
            for (int i = 0; i < n; i++)
            {
                double v = samples[at + i];
                sum += v * v;
            }
            return Math.Sqrt(sum / n);
        }

        /// Where the voice goes now: "match" (Game.session in a session), "group" (the lobby group or
        /// custom room this phone is in, with someone else in it), "" (nowhere: the microphone stays off).
        /// [C#: Game.session is GameSession (a PLAY WITHOUT INTERNET match's Cloud), or [sp-talk] Game.cloud in a match's
        /// talk room (Godot's Game.session online: "match"; Cloud.MatchTalk.cs). Game.cloud in any other session gives no
        /// channel: the 1 vs 1 relay session is not ported (OWNER CHANGE, see the header).]
        public string Channel()
        {
            Cloud s = GameSession?.Invoke();
            if (s != null && s.InSession)
                return "match";
            Cloud c = cloudOf?.Invoke();
            if (c != null && c.InSession)
                return c.InMatchTalk() ? "match" : "";   // [sp-talk] Game.session online: a match's talk room (Cloud.MatchTalk.cs)
            if (c != null && c.VoiceGroupReady())
                return "group";
            return "";
        }

        /// [sp-talk] Game.session: the Cloud of the match in its session (PLAY WITHOUT INTERNET's, or the online Cloud in
        /// a match's talk room), null when none is.
        public Cloud SessionCloud()
        {
            Cloud s = GameSession?.Invoke();
            if (s != null && s.InSession)
                return s;
            Cloud c = cloudOf?.Invoke();
            return c != null && c.InSession && c.InMatchTalk() ? c : null;
        }

        /// [sp-talk] voice_buttons.gd channel_players' "group" branch: Game.cloud.group_members() without this phone's own
        /// entry, each (id, name), into `into` (cleared first; nothing while the channel is not "group"). Allocates nothing:
        /// the match HUD asks every frame.
        public void GroupMates(List<KeyValuePair<string, string>> into)
        {
            Cloud c = cloudOf?.Invoke();
            if (c != null && Channel() == "group")
                c.GroupMatesInto(into);
            else
                into.Clear();
        }

        /// [sp-talk] Whether the match session's talk reaches every player of the match (Cloud.TalkToAll; true out of a
        /// session): the match HUD hides what would reach everyone while it does not.
        public bool TalkToAll()
        {
            Cloud s = SessionCloud();
            return s == null || s.TalkToAll();
        }

        /// The other players of the channel who count as GROUP (teammates; in a 1 vs 1 none).
        public long Mates()
        {
            switch (Channel())
            {
                case "match":
                    return SessionCloud().VoiceMates();     // [sp-talk] (Game.session: SessionCloud)
                case "group":
                    return cloudOf().VoiceMates();
            }
            return 0;
        }

        /// [sp-talk] mic_mode() as the voice goes out: ALL in a match's talk room goes to the teammates only while talk with
        /// strangers is off (Core.Rules' TalkReach, owner question Q15), as GROUP does.
        int SendMode(string ch)
        {
            int mode = MicMode();
            if (mode == ALL && ch == "match" && !SessionCloud().TalkToAll())
                return GROUP;
            return mode;
        }

        public bool MicAllowed() => ToneSource || !OnAndroid || OsGranted();

        /// mic_allowed() for the capture loop, which runs every frame for the whole run: the system is
        /// asked at most once in GRANT_CHECK_MS, and at once after the permission's question was answered
        /// or the app came back (the player may have changed it in the phone's settings).
        internal bool MicGranted()
        {
            if (ToneSource || !OnAndroid)
                return true;
            long now = clock.TicksMs;
            if (now - GrantedMs >= GRANT_CHECK_MS)
            {
                Granted = OsGranted();
                GrantedMs = now;
            }
            return Granted;
        }

        /// MIC MODE (the lobby's and the match's popup): a mode other than OFF asks Android for the
        /// microphone the first time; refused, the mode goes back to OFF and mic_refused says so.
        public void SetMicMode(int m)
        {
            MicHeld = false;                      // [lan21] the player's MIC tap ends the mic check's hold
            game.Settings["mic_mode"] = (long)Clampi(m, OFF, GROUP);
            game.SaveSettings();
            if (m != OFF)
                AskMic();
            Changed?.Invoke();
        }

        public void SetSpeakerMode(int m)
        {
            game.Settings["speaker_mode"] = (long)Clampi(m, OFF, GROUP);
            game.SaveSettings();
            if (m == OFF)
            {
                for (int i = Talkers.Count - 1; i >= 0; i--)
                {
                    if (i < Talkers.Count && Talkers[i].Id != ME)
                        DropTalker(Talkers[i].Id);
                }
            }
            else
            {
                SpeakerBack = m;
            }
            Changed?.Invoke();
        }

        /// The match's speaker button: OFF, and back to what it was.
        public void ToggleSpeaker() => SetSpeakerMode(SpeakerMode() != OFF ? OFF : SpeakerBack);

        public void SetPushToTalk(bool on)
        {
            game.Settings["push_to_talk"] = on;
            game.SaveSettings();
            PttHeld = false;
            Changed?.Invoke();
        }

        /// True when the microphone may run now; else asks for it (only on the player's tap: MIC MODE,
        /// TALK, MIC TEST; never at start or in a loop) and the answer comes in _on_permission. After
        /// "don't ask again" (PERM_DENIED_FOREVER) Android shows no question any more: nothing is asked,
        /// the mic goes OFF and mic_refused says where to allow it.
        public bool AskMic()
        {
            GrantedMs = -GRANT_CHECK_MS;          // (the capture loop asks the system again)
            if (MicAllowed())
            {
                PermState = PERM_GRANTED;
                return true;
            }
            if (PermState == PERM_DENIED_FOREVER)
            {
                Refused();
                return false;
            }
            if (InLocalMatch())
            {
                NotInMatch();                     // [lan21] the question would pause the LAN match: not asked there
                return false;
            }
            long now = clock.TicksMs;
            if (Asking && now - AskMs < 30000)
                return false;                     // (the question is open: one at a time)
            Asking = true;
            PermState = PERM_WAITING;
            AskMs = now;
            FocusLost = false;
            if (OsRequest())
            {
                Asking = false;
                PermState = PERM_GRANTED;
                return true;
            }
            return false;
        }

        /// os_request through IPlatform.RequestMic: true when it said yes at once; a later answer goes to
        /// OnPermission (the platform gives it on the main thread), a refusal given at once at the next Process.
        bool RequestFromPlatform()
        {
            if (platform == null)
                return false;
            bool inCall = true;
            bool? atOnce = null;
            platform.RequestMic(granted =>
            {
                if (inCall)
                    atOnce = granted;
                else
                    OnPermission(MIC_PERMISSION, granted);
            });
            inCall = false;
            if (atOnce == false)
                answerLater = false;
            return atOnce == true;
        }

        internal void OnPermission(string perm, bool granted)
        {
            if (perm != MIC_PERMISSION)
                return;
            Asking = false;
            GrantedMs = -GRANT_CHECK_MS;
            if (granted)
            {
                PermState = PERM_GRANTED;
                if (Capturing)
                    RestartInput();               // Godot's input failed to start without it: start it again
            }
            else
            {
                Denials += 1;
                // A refusal at once with no question seen (the app never lost focus), or a second one:
                // Android asks no more ("don't ask again"), so neither does the game.
                bool quick = AskMs >= 0 && clock.TicksMs - AskMs < QUICK_DENIAL_MS && !FocusLost;
                PermState = quick || Denials >= 2 ? PERM_DENIED_FOREVER : PERM_DENIED;
                Refused();
            }
            Changed?.Invoke();
        }

        /// Refused: the mic OFF again (MIC MODE, MIC TEST, TALK) and one note (mic_refused: REFUSED_NOTE).
        void Refused()
        {
            TestLoop = false;
            PttHeld = false;
            game.Settings["mic_mode"] = (long)OFF;
            game.SaveSettings();
            MicRefused?.Invoke();
            Changed?.Invoke();
        }

        /// [Unity only, lan21: VC-RISK-01] AskMic in a LOCAL match without the permission: Android's question would pause
        /// the game until it is answered, and the LAN match ends after AWAY_MS away (CONNECTION LOST here, OPPONENT LEFT
        /// there). Not asked: the mic OFF again (as Refused) and LOBBY_FIRST_NOTE; perm_state stays, the lobby's tap asks.
        void NotInMatch()
        {
            TestLoop = false;
            PttHeld = false;
            game.Settings["mic_mode"] = (long)OFF;
            game.SaveSettings();
            MicNote?.Invoke(LOBBY_FIRST_NOTE);
            Changed?.Invoke();
        }

        /// The microphone's stream started again with an empty buffer (Godot on Android starts the input
        /// only when the stream starts: after the permission came, back from the background or a call).
        public void RestartInput()
        {
            Restarts += 1;
            InputMs = clock.TicksMs;
            if (inTree)
                io?.ClearCapture();
            if (!ToneSource && inTree && io != null)
            {
                io.MicStop();
                io.MicPlay();
            }
        }

        // ---------------------------------------------------------------- codec

        /// 8 kHz samples (-1..1) as one frame: [1, predictor lo, hi, step index] + two samples a byte.
        public static byte[] Encode(float[] samples) => Encode(samples, 0, samples?.Length ?? 0);

        /// encode(samples.slice(at, at + count))
        public static byte[] Encode(float[] samples, int at, int count)
        {
            int n = Math.Min(count, FRAME_SAMPLES);
            int pred = n > 0 ? (int)Clamp16(Roundi(samples[at] * 32767.0)) : 0;
            int index = 0;
            if (n > 1)
            {
                long firstDiff = Math.Abs(Roundi(samples[at + 1] * 32767.0) - pred);
                while (index < 88 && steps[index] < firstDiff / 4)
                    index++;
            }
            var output = new byte[HEADER + (n + 1) / 2];
            output[0] = 1;
            output[1] = (byte)(pred & 0xFF);
            output[2] = (byte)((pred >> 8) & 0xFF);
            output[3] = (byte)index;
            int w = HEADER;
            int low = 0;
            for (int i = 0; i < n; i++)
            {
                int target = (int)Clamp16(Roundi(samples[at + i] * 32767.0));
                int step = steps[index];
                int diff = target - pred;
                int code = 0;
                if (diff < 0)
                {
                    code = 8;
                    diff = -diff;
                }
                int delta = step >> 3;
                if (diff >= step)
                {
                    code |= 4;
                    diff -= step;
                    delta += step;
                }
                if (diff >= step >> 1)
                {
                    code |= 2;
                    diff -= step >> 1;
                    delta += step >> 1;
                }
                if (diff >= step >> 2)
                {
                    code |= 1;
                    delta += step >> 2;
                }
                pred = (int)Clamp16((code & 8) != 0 ? pred - delta : pred + delta);
                index = Clampi(index + indexStep[code & 7], 0, 88);
                if (i % 2 == 0)
                    low = code;
                else
                    output[w++] = (byte)(low | (code << 4));
            }
            if (n % 2 == 1)
                output[w] = (byte)low;
            return output;
        }

        /// A frame back to 8 kHz samples (-1..1); empty when it is not a frame (`frame_ok`).
        public static float[] Decode(byte[] frame)
        {
            if (!FrameOk(frame))
                return new float[0];
            var output = new float[(frame.Length - HEADER) * 2];
            DecodeInto(frame, output);
            return output;
        }

        /// decode(frame) into `into` (at least (frame.size() - HEADER) * 2 long): the samples written (0: not a frame).
        public static int DecodeInto(byte[] frame, float[] into)
        {
            if (!FrameOk(frame))
                return 0;
            int pred = frame[1] | (frame[2] << 8);
            if (pred >= 32768)
                pred -= 65536;
            int index = frame[3];
            int w = 0;
            for (int i = HEADER; i < frame.Length; i++)
            {
                for (int half = 0; half < 2; half++)
                {
                    int code = half == 0 ? frame[i] & 0x0F : frame[i] >> 4;
                    int step = steps[index];
                    int delta = step >> 3;
                    if ((code & 4) != 0)
                        delta += step;
                    if ((code & 2) != 0)
                        delta += step >> 1;
                    if ((code & 1) != 0)
                        delta += step >> 2;
                    pred = (int)Clamp16((code & 8) != 0 ? pred - delta : pred + delta);
                    index = Clampi(index + indexStep[code & 7], 0, 88);
                    into[w++] = (float)(pred / 32768.0);
                }
            }
            return w;
        }

        public static bool FrameOk(byte[] frame) =>
            frame != null && frame.Length > HEADER && frame.Length <= MAX_FRAME && frame[0] == 1 && frame[3] <= 88;

        // ---------------------------------------------------------------- microphone and speaker

        /// The microphone's muted bus with its capture (made once), and the MIC TEST's player.
        /// [C#: _ready: the engine's half (the bus, its capture, the microphone's player) is IVoiceIo's.]
        public void Ready()
        {
            inTree = true;
            Out = io?.NewPlayer();
            Talkers.Add(TalkerEntry(ME, Out));
            CheckSavedMode();
        }

        /// A saved MIC MODE other than OFF with the microphone permission gone (taken away in the phone's
        /// settings, Android's reset of an unused app's permissions, a restored backup, the app closed while
        /// the system's question was open): the buttons would say ON while nothing is sent. The mode goes
        /// back to OFF; the player's next tap on MIC MODE asks for the microphone again.
        internal void CheckSavedMode()
        {
            if (Asking || SavedMicMode(game) == OFF)   // [lan21] (Godot's mic_mode(): the saved one, whatever the mic check holds)
                return;                           // (an open question: its answer decides)
            if (!MicAllowed())
            {
                game.Settings["mic_mode"] = (long)OFF;
                game.SaveSettings();
                Changed?.Invoke();
            }
        }

        /// _exit_tree
        public void ExitTree()
        {
            if (io != null && Capturing)
                io.MicStop();
            Capturing = false;
            inTree = false;
        }

        /// The app's notifications as _notification takes them.
        public enum AppEvent
        {
            Paused,     // NOTIFICATION_APPLICATION_PAUSED (Android, iOS)
            Resumed,    // NOTIFICATION_APPLICATION_RESUMED
            FocusOut,   // NOTIFICATION_APPLICATION_FOCUS_OUT
            FocusIn,    // NOTIFICATION_APPLICATION_FOCUS_IN
        }

        /// No microphone in the background: it stops here at once (the main loop stops right after the
        /// pause on a phone, no _process would stop it), TALK is let go (its release never comes), and on
        /// the way back the next _process starts the input afresh (a call may have taken it meanwhile).
        public void Notification(AppEvent what)
        {
            switch (what)
            {
                case AppEvent.Paused:
                    Paused = true;
                    FocusLost = true;
                    PttHeld = false;
                    if (Capturing)
                        SetCapture(false);
                    break;
                case AppEvent.Resumed:
                    Paused = false;
                    GrantedMs = -GRANT_CHECK_MS;
                    CheckSavedMode();
                    break;
                case AppEvent.FocusOut:
                    FocusLost = true;             // (the permission question, a call, the notification shade)
                    CheckAway = Checking;         // [lan21] the mic check waits (Android's dialog may be up)
                    break;
                case AppEvent.FocusIn:
                    GrantedMs = -GRANT_CHECK_MS;
                    CheckSavedMode();
                    if (Capturing)
                        RestartInput();           // (another app may have held the microphone meanwhile)
                    if (CheckAway)
                    {
                        CheckAway = false;        // [lan21] the mic check starts its time again
                        CheckFrom = Capturing ? clock.TicksMs : -1;
                    }
                    break;
            }
        }

        // ---------------------------------------------------------------- [Unity only, lan21] the mic check

        /// [Unity only, lan21: MI-1, VC-RISK-01] PLAY WITHOUT INTERNET's mic check, on HOST or JOIN (Net.Protocol's
        /// LanMicCheck, which the page steps) with MIC not OFF, before any pairing: the microphone runs MIC_CHECK_MS, so
        /// what Android shows when an app opens it (the permission's question; with the Quick Settings switch off, its
        /// "unblock the microphone?" dialog, which pauses the game) comes on that page, not while the LAN match loads, where
        /// a pause longer than AWAY_MS ends the match. Nothing is sent or shown meanwhile. Only exact zeros (the switch
        /// off: Android gives the app silence) hold the mic OFF for that LAN match (MicHeld: MicMode() is OFF while
        /// InLocalMatch()) until the player picks a MIC MODE, and say MIC_OFF_NOTE (MicNote; the page's line: CheckNote).
        /// Away from the app (a pause, the focus gone) the check waits and then starts its time again. False when no check
        /// starts: MIC OFF, not Android, the test tone, one running, a LOCAL match already, or the permission refused.
        public bool StartMicCheck()
        {
            if (Checking || ToneSource || !OnAndroid || SavedMicMode(game) == OFF || InLocalMatch())
                return false;
            MicHeld = false;
            if (!AskMic() && SavedMicMode(game) == OFF)
                return false;                     // (refused for good: AskMic said where to allow it)
            Checking = true;
            CheckHeard = false;
            CheckAway = false;
            CheckFrom = Capturing ? clock.TicksMs : -1;
            Changed?.Invoke();
            return true;
        }

        /// [lan21] The PLAY WITHOUT INTERNET page's line for the mic check: MIC_OFF_NOTE while its hold is on, else "".
        public string CheckNote => MicHeld ? MIC_OFF_NOTE : "";

        /// [lan21] Process's step of the mic check (after this frame's samples).
        void StepCheck(long now)
        {
            if (SavedMicMode(game) == OFF || CheckHeard)
                EndCheck(false);                  // (MIC OFF meanwhile, or refused; or the microphone was heard)
            else if (InLocalMatch() && (!Capturing || CheckAway))
                EndCheck(false);                  // (the match began first: the check never runs in one)
            else if (!CheckAway && Capturing && CheckFrom >= 0 && now - CheckFrom >= MIC_CHECK_MS)
                EndCheck(true);
        }

        void EndCheck(bool silent)
        {
            Checking = false;
            CheckAway = false;
            CheckFrom = -1;
            MicHeld = silent;
            if (silent)
            {
                log?.Print("voice: mic check: only silence");
                MicNote?.Invoke(MIC_OFF_NOTE);
            }
            Changed?.Invoke();
        }

        Talker TalkerEntry(string id, IVoicePlayer p) => new Talker { Id = id, Player = p, Ms = clock.TicksMs };

        internal Talker TalkerOf(string id)
        {
            for (int i = 0; i < Talkers.Count; i++)
            {
                if (Talkers[i].Id == id)
                    return Talkers[i];
            }
            return null;
        }

        internal bool WantCapture()
        {
            CheckOnly = false;
            if (!inTree || Paused)
                return false;
            // What costs nothing first: with the mic OFF or TALK not held the system is never asked.
            string ch = Channel();
            if (!TestLoop && (Sends(SendMode(ch), ch, Mates()) == "" || (PushToTalk() && !PttHeld)))   // [sp-talk] SendMode
            {
                if (!Checking || CheckAway || InLocalMatch())
                    return false;
                CheckOnly = true;                 // [lan21] the mic check's microphone: heard, never sent
            }
            return MicGranted();
        }

        internal void SetCapture(bool on)
        {
            if (!on && Sending && !TestLoop)
            {
                ReadSource(0.0);
                if (PendingN > 0)
                    Send(Encode(Pending, 0, PendingN));   // the last words
            }
            Capturing = on;
            Sending = false;
            Level = 0.0;
            PendingN = 0;
            Acc = 0.0;
            AccN = 0;
            Phase = 0.0;
            ToneDue = 0.0;
            Gate.Reset();
            Prev.Clear();
            InputMs = clock.TicksMs;
            InputRetry = false;
            NoInput = false;
            if (Checking)
                CheckFrom = on ? clock.TicksMs : -1;   // [lan21] the mic check's time runs while the microphone does
            if (!ToneSource && io != null)
            {
                if (on)
                {
                    io.ClearCapture();
                    io.MicPlay();
                }
                else
                {
                    io.MicStop();
                }
            }
            Changed?.Invoke();
        }

        /// _process(delta)
        public void Process(double delta)
        {
            if (!inTree)
                return;
            if (answerLater.HasValue)
            {
                bool granted = answerLater.Value;
                answerLater = null;
                OnPermission(MIC_PERMISSION, granted);
            }
            Cloud c = cloudOf?.Invoke();
            if (c != null && c != heardCloud)
            {
                if (heardCloud != null)
                    heardCloud.VoiceFrom -= OnVoice;
                c.VoiceFrom += OnVoice;           // (Game.cloud's voice_from)
                heardCloud = c;
            }
            HearToo(GameLan?.Invoke());
            HearToo(GameSession?.Invoke());
            bool want = WantCapture();
            if (want != Capturing)
                SetCapture(want);
            if (Capturing)
            {
                ReadSource(delta);
                if (!Checking)
                    CheckInput(clock.TicksMs);    // [lan21] (the mic check's end decides, a pairing meanwhile too: no restart, no second dialog)
                int at = 0;
                while (PendingN - at >= FRAME_SAMPLES)
                {
                    Frame(Pending, at);
                    at += FRAME_SAMPLES;
                }
                if (at > 0)
                {
                    Array.Copy(Pending, at, Pending, 0, PendingN - at);
                    PendingN -= at;
                }
            }
            long now = clock.TicksMs;
            if (Checking)
                StepCheck(now);                   // [lan21] PLAY WITHOUT INTERNET's mic check
            bool inLan = InLocalMatch();
            if (lanBefore && !inLan && MicHeld)
            {
                MicHeld = false;                  // [lan21] the LAN match is over: so is the mic check's hold
                Changed?.Invoke();
            }
            lanBefore = inLan;
            for (int i = 0; i < Talkers.Count; i++)
            {
                Talker t = Talkers[i];
                Feed(t, delta);
                if (t.Id != ME && t.Started)
                {
                    long left = t.Room - t.Player.FramesAvailable;
                    if (left > 0)                 // (its voice comes out of this phone's speaker until then)
                        EchoUntil = Math.Max(EchoUntil, now + left * 1000 / RATE + ECHO_MS);
                }
                if (t.Id != ME && t.Queue.Count == 0 && now - t.Ms > QUIET_FREE_MS)
                {
                    DropTalker(t.Id);
                    i--;
                }
            }
            if (Capturing && io != null && io.OutLoud())
                LoudUntil = now + ECHO_MS;
            if (ToneSource)
            {
                LogT += delta;
                if (LogT >= 3.0)
                {
                    LogT = 0.0;
                    log?.Print("VOICE ch=" + Channel() + " mic=" + MODE_NAMES[MicMode()] + " spk=" + MODE_NAMES[SpeakerMode()]
                               + " capturing=" + (Capturing ? "true" : "false") + " sent=" + Itos(FramesSent)
                               + " heard=" + Itos(FramesHeard) + " talkers=" + Itos(Talkers.Count - 1));
                }
            }
        }

        /// The source's new samples into _pending: the microphone's capture, or the test tone.
        internal void ReadSource(double delta)
        {
            if (!ToneSource)
            {
                ReadMic();
                return;
            }
            ToneDue += delta * RATE;
            while (ToneDue >= 1.0)
            {
                ToneDue -= 1.0;
                ToneT += 1.0 / RATE;
                bool on = ToneT % (TONE_ON_S + TONE_OFF_S) < TONE_ON_S;
                AppendPending(on ? (float)(0.4 * Math.Sin(TAU * TONE_HZ * ToneT)) : 0f);
            }
        }

        /// One 100 ms frame of the source (_pending from `at`): the level, the gate, then out (or back here in the
        /// MIC TEST).
        void Frame(float[] samples, int at)
        {
            if (CheckOnly)
                return;                           // [lan21] the mic check's microphone: nothing sent, nothing shown
            Level = RmsOf(samples, at, FRAME_SAMPLES);
            byte[] enc = Encode(samples, at, FRAME_SAMPLES);
            if (TestLoop)
            {
                Sending = Level >= GATE_OPEN;
                QueueFrame(ME, enc);
                FrameReady?.Invoke(enc);
                return;
            }
            bool was = Sending;
            Sending = PushToTalk() ? PttHeld : GateNext(Gate, Level, GateNeed());
            if (Sending)
            {
                if (!was && !PushToTalk())
                {
                    for (int i = 0; i < Prev.Count; i++)
                        Send(Prev[i]);            // the start of the first word
                }
                Send(enc);
                FrameReady?.Invoke(enc);
                Heard[ME] = clock.TicksMs;
            }
            Prev.Add(enc);
            while (Prev.Count > GATE_FRAMES)
                Prev.RemoveAt(0);
        }

        /// What opens the gate now: GATE_ECHO while another player's voice plays here (or just did: its
        /// echo), GATE_LOUD while the game's own sound is loud, else GATE_OPEN.
        public double GateNeed()
        {
            long now = clock.TicksMs;
            if (now < EchoUntil)
                return GATE_ECHO;
            return now < LoudUntil ? GATE_LOUD : GATE_OPEN;
        }

        void Send(byte[] frame)
        {
            string ch = Channel();
            string kind = Sends(SendMode(ch), ch, Mates());     // [sp-talk] SendMode
            switch (ch)
            {
                case "match":
                    if (kind != "")
                    {
                        SessionCloud().SendVoice(frame, kind == "group");     // [sp-talk] (Game.session: SessionCloud)
                        FramesSent += 1;
                    }
                    break;
                case "group":
                    if (kind != "" && cloudOf().SendGroupVoice(frame, kind == "group"))
                        FramesSent += 1;
                    break;
            }
        }

        /// _process's voice_from.connect(on_voice) for Game.lan and Game.session (Game.cloud's: heardCloud): each Cloud
        /// once (is_connected; a LAN match's Game.session is Game.lan). [C#: kept, as Godot's connection lasts as long
        /// as the Cloud: the app's one Lan.]
        void HearToo(Cloud c)
        {
            if (c == null || c == heardCloud || heardToo.Contains(c))
                return;
            c.VoiceFrom += OnVoice;
            heardToo.Add(c);
        }

        /// A frame from another player (Cloud.voice_from): played unless the speaker mode, a mute or a block
        /// says no (GROUP: only a teammate's, `mate`).
        public void OnVoice(byte[] frame, string from, bool mate)
        {
            if (from == ME || !Hears(mate, SpeakerMode(), IsMuted(from)) || !FrameOk(frame))
                return;
            QueueFrame(from, frame);
        }

        internal void QueueFrame(string id, byte[] frame)
        {
            if (!inTree)
                return;
            long now = clock.TicksMs;
            Talker t = TalkerOf(id);
            if (t == null)
            {
                if (Talkers.Count > MAX_TALKERS)
                {
                    Talker oldest = null;
                    foreach (Talker k in Talkers)
                    {
                        if (k.Id != ME && (oldest == null || k.Ms < oldest.Ms))
                            oldest = k;
                    }
                    DropTalker(oldest != null ? oldest.Id : "");
                }
                t = TalkerEntry(id, io?.NewPlayer());
                Talkers.Add(t);
            }
            t.Queue.Add(frame);
            while (t.Queue.Count > MAX_QUEUE)
                t.Queue.RemoveAt(0);              // far behind: catch up
            t.Ms = now;
            if (id != ME)
                Heard[id] = now;
        }

        internal void DropTalker(string id)
        {
            Talker t = id == ME ? null : TalkerOf(id);
            if (t == null)
                return;
            Talkers.Remove(t);
            t.Player?.Free();
        }

        /// The captured sound so far, cut to 8 kHz mono (each 8 kHz sample the mean of its input frames).
        void ReadMic()
        {
            if (io == null || !inTree)
                return;
            int avail = io.ReadCapture(ref capture);
            if (avail <= 0)
                return;
            TakeCapture(capture, avail, 1, io.SourceRate);
        }

        /// Frames of the capture at `rate` Hz into _pending at RATE (the resampler keeps its place between
        /// calls); a frame that is not silence marks the input alive (_check_input).
        /// [C#: `frames` frames of `channels` floats each (1: mono, x and y the same; 2: x, y), Godot's Vector2s.]
        public void TakeCapture(float[] buf, int frames, int channels, double rate)
        {
            double ratio = (double)RATE / Math.Max(rate, (double)RATE);
            bool live = false;
            int last = channels - 1;
            for (int i = 0; i < frames; i++)
            {
                double x = buf[i * channels];
                double y = buf[i * channels + last];
                if (!live && (x != 0.0 || y != 0.0))
                    live = true;
                Acc += (x + y) * 0.5;
                AccN += 1;
                Phase += ratio;
                if (Phase >= 1.0)
                {
                    Phase -= 1.0;
                    AppendPending((float)Math.Min(Math.Max(Acc / AccN, -1.0), 1.0));
                    Acc = 0.0;
                    AccN = 0;
                }
            }
            if (live)
            {
                InputMs = clock.TicksMs;
                if (Checking)
                    CheckHeard = true;            // [lan21] the mic check heard the microphone
                if (NoInput)
                {
                    NoInput = false;
                    Changed?.Invoke();
                }
            }
        }

        void AppendPending(float v)
        {
            if (PendingN == Pending.Length)
                Array.Resize(ref Pending, Pending.Length * 2);
            Pending[PendingN++] = v;
        }

        /// _pending as Godot holds it (tests).
        internal float[] PendingCopy()
        {
            var copy = new float[PendingN];
            Array.Copy(Pending, copy, PendingN);
            return copy;
        }

        /// Capturing the microphone with nothing but silence (no frames, or only exact zeros) for
        /// NO_INPUT_MS: "voice: no input" once in the log, the NO MIC INPUT note (no_input), and the
        /// stream started once more.
        internal void CheckInput(long now)
        {
            if (ToneSource || NoInput || now - InputMs < NO_INPUT_MS)
                return;
            NoInput = true;
            log?.Print("voice: no input");
            Changed?.Invoke();
            MicNote?.Invoke(NO_INPUT_NOTE);       // [lan21] (the match HUD says why, longer and bigger than its mark)
            if (!InputRetry)
            {
                InputRetry = true;
                RestartInput();
                NoInput = true;                   // (the note stays until a frame comes)
            }
        }

        /// A talker's frames into its generator. After its sound ran dry (between two sentences)
        /// START_FRAMES wait in the queue first, or the frames that came once START_WAIT_S passed, so
        /// uneven packets do not chop the next words up. The generator plays silence when it has nothing.
        void Feed(Talker t, double delta)
        {
            List<byte[]> q = t.Queue;
            if (q.Count == 0)
            {
                t.Wait = 0.0;
                return;
            }
            t.Wait += delta;
            if (!t.Started)
            {
                IVoicePlayer p = t.Player;
                if (p == null || !p.InTree)
                    return;
                if (!p.Play())
                    return;
                t.Started = true;
                t.Room = p.FramesAvailable;
            }
            long buffered = t.Room - t.Player.FramesAvailable;
            if (buffered < FRAME_SAMPLES / 4 && q.Count < START_FRAMES && t.Wait < START_WAIT_S)
                return;
            long at = clock.TicksMs + buffered * 1000 / RATE;   // [sp-voice] the next frame plays after what is buffered
            while (q.Count > 0 && t.Player.FramesAvailable >= FRAME_SAMPLES)
            {
                byte[] frame = q[0];
                q.RemoveAt(0);
                int n = DecodeInto(frame, decoded);
                t.Player.Push(decoded, n);
                FramesHeard += 1;
                t.Plays(at, RmsOf(decoded, 0, n));                // [sp-voice] the speaking indicator's level (TalkLevel)
                at += (long)n * 1000 / RATE;
            }
        }

        /// [sp-voice, Unity only: the speaking indicator, Core.Rules' TalkPulse] The voice's level a player's indicator
        /// shows now (0..1 RMS; 0: silent, not heard or muted). ME: the microphone's last frame while this phone's voice
        /// goes out (the open microphone's gate open, or TALK held) or the MIC TEST runs. Another player: the frame of
        /// theirs this phone's speaker plays now (a frame pushed into the generator plays once the ones before it have:
        /// Feed notes when), so the indicator moves with what is heard, not ahead of it. Asked every frame, so nothing
        /// here allocates: a mute is a set's (SetMuted drops the talker too); a blocked player's frames never reach a
        /// talker (OnVoice asks IsMuted for each one), and the screens show a muted player's icon from IsMuted.
        public double TalkLevel(string id)
        {
            if (id == null)
                return 0.0;
            if (id == ME)
                return Capturing && (Sending || TestLoop) ? Level : 0.0;
            if (Muted(id, game))
                return 0.0;
            Talker t = TalkerOf(id);
            return t != null ? t.LevelAt(clock.TicksMs) : 0.0;
        }

        /// [sp-voice] Muted here (a MUTE button, in this session or an earlier one): what the speaking indicators ask every
        /// frame (nothing allocated; IsMuted also asks the profile's blocked list).
        public static bool MutedThisSession(string id) => Muted(id, Player());

        /// [sp-voice] PUSH TO TALK's TALK is held while the microphone runs: this phone's indicator shows even in silence.
        /// (push_to_talk() read without a boxed default: asked every frame, it allocates nothing.)
        public bool TalkHeld => Capturing && !TestLoop && PttHeld && GV.Truthy(game.Settings.Get("push_to_talk"));

        // ---------------------------------------------------------------- Godot's maths

        const double TAU = 6.2831853071795864769252867666;   // Godot's Math_TAU

        static int Clampi(long v, int lo, int hi) => v < lo ? lo : v > hi ? hi : (int)v;

        static long Clamp16(long v) => v < -32768 ? -32768 : v > 32767 ? 32767 : v;

        /// roundi(x): Godot's round (half away from zero) as an int64 (CATCH-UP foundation: GMath.Roundi). NaN and
        /// what int64 cannot hold give INT64_MIN as Godot's x86-64 build does (Core's GodotNumbers.TruncToInt64):
        /// encode clamps it to -32768 at once.
        static long Roundi(double x)
        {
            double r = Math.Round(x, MidpointRounding.AwayFromZero);
            if (double.IsNaN(r) || r >= 9223372036854775808.0 || r < -9223372036854775808.0)
                return long.MinValue;
            return (long)r;
        }

        static string Itos(long v) => v.ToString(CultureInfo.InvariantCulture);
    }
}
