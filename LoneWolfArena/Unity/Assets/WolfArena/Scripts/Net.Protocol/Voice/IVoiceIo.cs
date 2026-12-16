// Relay lane, STEP 3d: Assets/WolfArena/Scripts/Net.Protocol/Voice/IVoiceIo.cs, assembly WolfArena.Net.Protocol
// (engine-free). The engine half of NetVoice (scripts/net_voice.gd at the pin 19eeff1): what net_voice.gd asks of
// Godot's AudioServer, its microphone player and capture bus, and the talkers' AudioStreamGenerator players. Unity's
// is Net/Voice/UnityVoiceIo (Microphone, and per talker an AudioSource whose filter plays a VoiceRing through Godot's
// resampler, VoicePlayback); the tests give fakes.
namespace WolfArena.Net.Protocol
{
    /// <summary>
    /// The microphone and the speaker as NetVoice uses them (net_voice.gd's _mic, _capture, _new_player, source_rate and
    /// out_loud). Every call comes from the main thread.
    /// </summary>
    public interface IVoiceIo
    {
        /// <summary>_mic.play(): the microphone's stream starts (and its capture with it).</summary>
        void MicPlay();

        /// <summary>_mic.stop()</summary>
        void MicStop();

        /// <summary>_capture.clear_buffer(): what was captured and not read yet is dropped.</summary>
        void ClearCapture();

        /// <summary>
        /// _capture.get_buffer(_capture.get_frames_available()): the microphone's frames captured since the last read,
        /// as mono samples (-1..1) at SourceRate, into `into` (grown when it is too short, and kept for the next read):
        /// how many. 0 when there are none. (Godot's capture gives stereo frames whose two channels are the microphone's
        /// one: NetVoice.TakeCapture takes a mono frame as one whose x and y are the same, which comes to the same
        /// sample, bit for bit.)
        /// </summary>
        int ReadCapture(ref float[] into);

        /// <summary>source_rate(): the rate (Hz) of the frames ReadCapture gives.</summary>
        double SourceRate { get; }

        /// <summary>out_loud(): whether this phone's own sound (the game's SFX, the players' Voice) peaks above
        /// NetVoice.OUT_LOUD_DB now.</summary>
        bool OutLoud();

        /// <summary>_new_player(): a player of its own for one talker (Godot: an AudioStreamPlayer on the bus OUT_BUS
        /// whose stream is an AudioStreamGenerator at RATE with a buffer of 0.6 s: VoiceRing).</summary>
        IVoicePlayer NewPlayer();
    }

    /// <summary>One talker's player (net_voice.gd's AudioStreamPlayer and its AudioStreamGeneratorPlayback).</summary>
    public interface IVoicePlayer
    {
        /// <summary>p.is_inside_tree()</summary>
        bool InTree { get; }

        /// <summary>p.play(); gen = p.get_stream_playback(): true when the playback is there to take frames (Godot's gen
        /// not null).</summary>
        bool Play();

        /// <summary>gen.get_frames_available(): the frames its buffer has room for now (VoiceRing.FramesAvailable).</summary>
        long FramesAvailable { get; }

        /// <summary>gen.push_buffer(frames): `count` samples at NetVoice.RATE, each played in both channels (Godot's
        /// Vector2(s, s)).</summary>
        void Push(float[] samples, int count);

        /// <summary>p.queue_free()</summary>
        void Free();
    }
}
