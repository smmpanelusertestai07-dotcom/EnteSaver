// Relay lane, STEP 3d: Assets/WolfArena/Scripts/Net.Protocol/Voice/VoiceRing.cs, assembly WolfArena.Net.Protocol
// (engine-free). Godot 4.7's AudioStreamGenerator and its playback (servers/audio/effects/audio_stream_generator.cpp,
// core/templates/ring_buffer.h) as net_voice.gd uses one per talker: mix_rate NetVoice.RATE, buffer_length 0.6 s, so a
// ring of 2^nearest_shift(8000 * 0.6) = 8192 frames of which 8191 can wait (RingBuffer.space_left keeps one free),
// push_buffer fills it from the main thread, and the mixer reads it (silence where it ran dry). NetVoice's jitter rules
// read get_frames_available (FramesAvailable) as Godot's do, so the C# player keeps Godot's ring exactly; the mixer's
// side is VoicePlayback (Godot's resampler, which reads the ring 128 frames at a time), which Unity's UnityVoicePlayer
// runs in its AudioSource's filter on the audio thread (another thread: every member locks).
// Mono: Godot's frames are Vector2(s, s) (both channels the same sample), so one float a frame.
using System;

namespace WolfArena.Net.Protocol
{
    /// <summary>A talker's AudioStreamGeneratorPlayback ring (thread-safe: the game pushes, the audio mixer reads).</summary>
    public sealed class VoiceRing
    {
        /// <summary>AudioStreamGenerator.buffer_length as net_voice.gd's _new_player sets it.</summary>
        public const double BUFFER_LENGTH_S = 0.6;

        readonly float[] buf;
        readonly int mask;
        readonly object gate = new object();
        int readPos;
        int writePos;
        long skips;

        /// <summary>The ring AudioStreamGenerator.instantiate_playback makes for `mixRate` and `bufferLength`:
        /// 2^nearest_shift(uint32(mix_rate * buffer_len)) frames (Godot's mix_rate and buffer_length are 32-bit
        /// floats).</summary>
        public VoiceRing(double mixRate = NetVoice.RATE, double bufferLength = BUFFER_LENGTH_S)
        {
            uint target = (uint)((float)mixRate * (float)bufferLength);
            int size = 1 << NearestShift(target);
            buf = new float[size];
            mask = size - 1;
        }

        /// <summary>Godot's nearest_shift (core/math/math_funcs.h): the bits `number` needs.</summary>
        public static int NearestShift(uint number)
        {
            for (int i = 30; i >= 0; i--)
            {
                if ((number & (1u << i)) != 0)
                    return i + 1;
            }
            return 0;
        }

        /// <summary>RingBuffer.size(): its frames (one always stays free).</summary>
        public int Size => buf.Length;

        /// <summary>get_frames_available(): RingBuffer.space_left(), the frames push_buffer may add now.</summary>
        public long FramesAvailable
        {
            get
            {
                lock (gate)
                    return SpaceLeft();
            }
        }

        /// <summary>The frames waiting to be played (RingBuffer.data_left()).</summary>
        public long FramesQueued
        {
            get
            {
                lock (gate)
                    return DataLeft();
            }
        }

        /// <summary>get_skips(): the reads that found the ring dry (their missing frames played as silence; Godot's
        /// _mix_internal counts one skip a read, however many frames it lacked).</summary>
        public long Skips
        {
            get
            {
                lock (gate)
                    return skips;
            }
        }

        /// <summary>
        /// push_buffer(frames): all `count` samples when they fit (FramesAvailable), else none and false (Godot's
        /// ERR_FAIL_COND_V(buffer.space_left() &lt; to_write, false)).
        /// </summary>
        public bool Push(float[] samples, int count)
        {
            if (samples == null || count < 0 || count > samples.Length)
                throw new ArgumentOutOfRangeException(nameof(count));
            lock (gate)
            {
                if (SpaceLeft() < count)
                    return false;
                for (int i = 0; i < count; i++)
                {
                    buf[writePos] = samples[i];
                    writePos = (writePos + 1) & mask;
                }
                return true;
            }
        }

        /// <summary>
        /// The mixer's _mix_internal: `count` frames into `into` from `at`, the ring's first, then silence (a read that
        /// lacked frames is one skip, as Godot counts them). Gives the frames that came from the ring.
        /// </summary>
        public int Read(float[] into, int at, int count)
        {
            lock (gate)
            {
                int have = Math.Min(DataLeft(), count);
                for (int i = 0; i < have; i++)
                {
                    into[at + i] = buf[readPos];
                    readPos = (readPos + 1) & mask;
                }
                for (int i = have; i < count; i++)
                    into[at + i] = 0f;
                if (have < count)
                    skips++;
                return have;
            }
        }

        /// <summary>clear_buffer(): nothing waits any more.</summary>
        public void Clear()
        {
            lock (gate)
            {
                readPos = 0;
                writePos = 0;
            }
        }

        int SpaceLeft()
        {
            int left = readPos - writePos;
            if (left < 0)
                return buf.Length + left - 1;
            if (left == 0)
                return buf.Length - 1;
            return left - 1;
        }

        int DataLeft() => buf.Length - 1 - SpaceLeft();
    }
}
