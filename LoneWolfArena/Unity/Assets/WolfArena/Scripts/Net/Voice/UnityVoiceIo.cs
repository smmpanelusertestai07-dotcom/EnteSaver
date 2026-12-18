// Relay lane, STEP 3d: Assets/WolfArena/Scripts/Net/Voice/UnityVoiceIo.cs, assembly WolfArena.Net. The engine half of
// NetVoice (scripts/net_voice.gd at the pin 19eeff1; the engine-free half: Net.Protocol/Voice/NetVoice.cs), what
// net_voice.gd asks of Godot's audio done with Unity's:
//   - the microphone (_mic: an AudioStreamMicrophone playing into the muted bus "VoiceIn", whose AudioEffectCapture
//     _read_mic empties each frame): Unity's Microphone recording into a looping clip of one second (UnityMic), read
//     from where the last read stopped (ReadCapture) and mixed to mono, as Godot's capture of the microphone's one
//     channel is (NetVoice.TakeCapture then cuts it to 8 kHz as net_voice.gd's take_capture does);
//   - source_rate() (the mix rate the capture comes at): the rate the microphone records at, the output's rate
//     (AudioSettings.outputSampleRate, Godot's mix rate) within what the device takes (GetDeviceCaps; 44100 when the
//     output's is unknown, Godot's last fallback);
//   - _new_player() (an AudioStreamPlayer on the bus "Voice" whose stream is an AudioStreamGenerator at 8 kHz):
//     UnityVoicePlayer, an AudioSource whose filter plays the generator's ring through Godot's resampler
//     (VoicePlayback) at the Voice bus's volume (NetVoice.VoiceGain: SOUND > VOICE CHAT > VOICE);
//   - out_loud() (the "SFX" or the "Voice" bus peaking above NetVoice.OUT_LOUD_DB): the players' own peaks at that
//     volume, and the game's sound effects through SfxPeak, which Audio.Register sets (Game's Audio.SfxPeak: the
//     "SFX" bus's last mix step, mixed from what each of its sounds played; sp-voice lane).
// THE C# DIFFERENCES:
//   - Godot's capture keeps half a second (buffer_length 0.5) and drops what comes after it until a read; Unity's
//     clip keeps the last second: a read here takes the newest half second at most (a frame of the game stalled that
//     long loses the older part of it instead of the newer).
//   - The clip is read in whole chunks of CHUNK frames (AudioClip.GetData reads exactly its array, which is kept: no
//     garbage each frame); the rest, under 6 ms at 48 kHz, waits for the next read.
//   - No microphone on the device (Microphone.devices empty): MicPlay starts nothing and ReadCapture gives nothing, as
//     a Godot microphone that gives nothing: NetVoice's NO MIC INPUT note says so. The OS's permission is not asked
//     here: NetVoice asks IPlatform.RequestMic before it plays the microphone (Godot: OS.request_permission).
//   - The Voice bus's peak in Godot is that of all its players mixed; here the loudest player's (one talker: the same).
// Held to that by UnityVoiceIoTests (Tests/Net/Voice: a microphone of the tests' own, the players' filter called as the
// audio thread calls it); NetHost.VoiceService makes the game's (NetHostTests).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using WolfArena.Net.Protocol;

namespace WolfArena.Net
{
    /// <summary>
    /// The microphone as UnityVoiceIo reads it: Unity's Microphone and the looping clip it records into (UnityMic), or
    /// the tests' own.
    /// </summary>
    internal interface IMicSource
    {
        /// <summary>Microphone.devices is not empty.</summary>
        bool HasDevice { get; }

        /// <summary>Microphone.GetDeviceCaps: the device's lowest and highest rate (both 0: any rate).</summary>
        void Caps(out int min, out int max);

        /// <summary>Microphone.Start(default device, loop, 1 s, rate): false when it did not start.</summary>
        bool Start(int rate);

        /// <summary>Microphone.End (and its clip let go).</summary>
        void End();

        /// <summary>The clip's frames, channels and rate (0 while it does not record).</summary>
        int Samples { get; }
        int Channels { get; }
        int Frequency { get; }

        /// <summary>Microphone.GetPosition: the frame of the clip it records into next.</summary>
        int Position { get; }

        /// <summary>clip.GetData(into, offset): into.Length / Channels frames from `offset`, on from the clip's start
        /// past its end.</summary>
        void GetData(float[] into, int offset);
    }

    /// <summary>Unity's Microphone, its default device, recording into a looping clip of one second.</summary>
    internal sealed class UnityMic : IMicSource
    {
        AudioClip clip;

#if UNITY_WEBGL
        public bool HasDevice => false;                 // (no Microphone class in a WebGL build)
        public void Caps(out int min, out int max) { min = 0; max = 0; }
        public bool Start(int rate) => false;
        public void End() => clip = null;
        public int Position => 0;
#else
        public bool HasDevice => Microphone.devices.Length > 0;

        public void Caps(out int min, out int max) => Microphone.GetDeviceCaps(null, out min, out max);

        public bool Start(int rate)
        {
            End();
            clip = Microphone.Start(null, true, 1, rate);
            return clip != null;
        }

        public void End()
        {
            if (clip == null)
                return;
            Microphone.End(null);
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(clip);
            else
                UnityEngine.Object.DestroyImmediate(clip);
            clip = null;
        }

        public int Position => clip != null ? Microphone.GetPosition(null) : 0;
#endif

        public int Samples => clip != null ? clip.samples : 0;
        public int Channels => clip != null ? clip.channels : 0;
        public int Frequency => clip != null ? clip.frequency : 0;

        public void GetData(float[] into, int offset)
        {
            if (clip != null)
                clip.GetData(into, offset);
        }
    }

    /// <summary>
    /// net_voice.gd's microphone, capture, players and bus peaks with Unity's audio (IVoiceIo). Every call comes from the
    /// main thread except the players' filters (UnityVoicePlayer.Fill), which the audio thread calls.
    /// </summary>
    public sealed class UnityVoiceIo : IVoiceIo
    {
        /// <summary>The frames read from the microphone's clip at a time.</summary>
        public const int CHUNK = 256;
        /// <summary>The most a read takes: AudioEffectCapture.buffer_length as net_voice.gd's _ready sets it.</summary>
        public const double MAX_UNREAD_S = 0.5;
        /// <summary>source_rate()'s last fallback.</summary>
        public const int FALLBACK_RATE = 44100;
        /// <summary>How long a player's peak counts (Godot's bus peak is its last mix's: a player whose filter stopped
        /// running is not loud any more).</summary>
        public const double PEAK_FRESH_S = 0.1;
        /// <summary>AudioServer's AUDIO_PEAK_OFFSET (added to a peak before linear_to_db).</summary>
        public const double AUDIO_PEAK_OFFSET = 0.0000000001;

        /// <summary>
        /// The game's sound effects' peak now (linear, at the SFX bus's volume): Godot's "SFX" bus in out_loud().
        /// Audio.Register sets it to the app's Audio.SfxPeak (its Shutdown clears it); null: none counted. Main thread.
        /// </summary>
        public static Func<double> SfxPeak;

        readonly Transform host;
        readonly Func<double> gain;
        readonly IMicSource mic;
        readonly List<UnityVoicePlayer> players = new List<UnityVoicePlayer>();
        float[] raw = new float[0];
        bool recording;
        int last;
        int rate;
        AudioClip silence;

        /// <summary>The output's rate (AudioSettings.outputSampleRate: Godot's AudioServer mix rate). Tests set it.</summary>
        internal Func<int> OutputRate = () => AudioSettings.outputSampleRate;
        /// <summary>Seconds on a steady clock, from any thread (the players' peaks). Tests set it.</summary>
        internal Func<double> Now = () => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        /// <summary>Whether a player's source plays (AudioSource.isPlaying). Tests set it (the Editor's tests play no sound).</summary>
        internal Func<AudioSource, bool> Playing = s => s != null && s.isPlaying;

        /// <summary>The voice's players are made under `host`; `gain` is the Voice bus's volume (NetVoice.VoiceGain of
        /// the game's settings), read on the main thread whenever a player is started or given frames.</summary>
        public UnityVoiceIo(Transform host, Func<double> gain)
            : this(host, gain, new UnityMic())
        {
        }

        internal UnityVoiceIo(Transform host, Func<double> gain, IMicSource mic)
        {
            this.host = host;
            this.gain = gain ?? (() => 1.0);
            this.mic = mic ?? throw new ArgumentNullException(nameof(mic));
        }

        /// <summary>Whether the microphone records now (MicPlay found a device and it started).</summary>
        public bool Recording => recording;

        /// <summary>The players made and not freed (the MIC TEST's and each talker's).</summary>
        public IReadOnlyList<UnityVoicePlayer> Players => players;

        // ---------------------------------------------------------------- the microphone

        /// <summary>_mic.play(): the microphone starts afresh, read from where it records now.</summary>
        public void MicPlay()
        {
            MicStop();
            if (!mic.HasDevice)
                return;
            int want = MicRate();
            if (!mic.Start(want))
                return;
            recording = true;
            rate = mic.Frequency > 0 ? mic.Frequency : want;
            last = Math.Max(mic.Position, 0);
        }

        /// <summary>_mic.stop()</summary>
        public void MicStop()
        {
            if (!recording)
                return;
            mic.End();
            recording = false;
        }

        /// <summary>_capture.clear_buffer(): what was recorded and not read yet is dropped.</summary>
        public void ClearCapture()
        {
            if (recording)
                last = Math.Max(mic.Position, 0);
        }

        /// <summary>
        /// _capture.get_buffer(_capture.get_frames_available()): the microphone's frames recorded since the last read,
        /// in whole chunks of CHUNK, the newest MAX_UNREAD_S at most, mixed to mono (the mean of its channels).
        /// </summary>
        public int ReadCapture(ref float[] into)
        {
            if (!recording)
                return 0;
            int samples = mic.Samples;
            int channels = mic.Channels;
            int pos = mic.Position;
            if (samples <= 0 || channels <= 0 || pos < 0 || pos >= samples)
                return 0;
            int waiting = pos - last;
            if (waiting < 0)
                waiting += samples;
            int most = Math.Max((int)(MAX_UNREAD_S * rate) / CHUNK, 1) * CHUNK;
            if (waiting > most)
            {
                last = ((pos - most) % samples + samples) % samples;
                waiting = most;
            }
            int chunks = waiting / CHUNK;
            if (chunks == 0)
                return 0;
            int n = chunks * CHUNK;
            if (into == null || into.Length < n)
                into = new float[n];
            if (raw.Length != CHUNK * channels)
                raw = new float[CHUNK * channels];
            for (int c = 0; c < chunks; c++)
            {
                mic.GetData(raw, last);
                int at = c * CHUNK;
                if (channels == 1)
                {
                    Array.Copy(raw, 0, into, at, CHUNK);
                }
                else
                {
                    for (int i = 0; i < CHUNK; i++)
                    {
                        double sum = 0.0;
                        for (int k = 0; k < channels; k++)
                            sum += raw[i * channels + k];
                        into[at + i] = (float)(sum / channels);
                    }
                }
                last = (last + CHUNK) % samples;
            }
            return n;
        }

        /// <summary>source_rate(): the rate the microphone records at (before it ever did: the one it would).</summary>
        public double SourceRate => rate > 0 ? rate : OutRate();

        /// <summary>The rate the microphone is started at: the output's, within the device's caps.</summary>
        int MicRate()
        {
            int r = OutRate();
            mic.Caps(out int min, out int max);
            if (max > 0 && r > max)
                r = max;
            if (min > 0 && r < min)
                r = min;
            return r;
        }

        /// <summary>The output's rate, FALLBACK_RATE when it is unknown (Godot: the input's rate, then 44100).</summary>
        internal int OutRate()
        {
            int r = OutputRate();
            return r > 0 ? r : FALLBACK_RATE;
        }

        // ---------------------------------------------------------------- the players

        /// <summary>out_loud(): the game's SFX or the players' voice peaking above NetVoice.OUT_LOUD_DB.</summary>
        public bool OutLoud()
        {
            double peak = SfxPeak != null ? SfxPeak() : 0.0;
            double since = Now() - PEAK_FRESH_S;
            for (int i = 0; i < players.Count; i++)
                peak = Math.Max(peak, players[i].PeakSince(since));
            return LinearToDb(peak + AUDIO_PEAK_OFFSET) > NetVoice.OUT_LOUD_DB;
        }

        /// <summary>Godot's linear_to_db (Math::linear_to_db: log(x) * 20 / ln 10).</summary>
        public static double LinearToDb(double linear) => Math.Log(linear) * 8.6858896380650365530225783783321;

        /// <summary>_new_player(): a player of its own for one talker, under the voice's object.</summary>
        public IVoicePlayer NewPlayer()
        {
            var p = new UnityVoicePlayer(this, host, Silence());
            players.Add(p);
            return p;
        }

        /// <summary>
        /// Lane sp-mobile: the phone's audio device changed (Unity's AudioSettings.OnAudioConfigurationChanged with a new
        /// device: a wired or Bluetooth headset in or out; App's PhoneHost calls this). Unity's audio starts again on the
        /// new device with its sources stopped, where Godot's moves its players there by itself: every started player
        /// whose source stopped plays on (UnityVoicePlayer.PlayOn), so the talkers are heard again and NetVoice's feed
        /// drains their queues (a stalled one would never be freed and would hold the open-mic gate at its echo level).
        /// How many went on again.
        /// </summary>
        public int RouteChanged()
        {
            int again = 0;
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].PlayOn())
                    again++;
            }
            return again;
        }

        /// <summary>The Voice bus's volume now (main thread).</summary>
        internal float Gain() => (float)Math.Min(Math.Max(gain(), 0.0), 1.0);

        internal void Forget(UnityVoicePlayer p) => players.Remove(p);

        /// <summary>
        /// The players' sources play this silent loop (an AudioSource runs its filters only while it plays a clip);
        /// their filters write the voice over it.
        /// </summary>
        AudioClip Silence()
        {
            if (silence == null)
            {
                int r = OutRate();
                silence = AudioClip.Create("VoiceSilence", 1024, 1, r, false);
                silence.SetData(new float[1024], 0);
            }
            return silence;
        }
    }
}
