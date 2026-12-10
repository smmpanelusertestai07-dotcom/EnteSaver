// Relay lane, STEP 3d: Assets/WolfArena/Scripts/Net.Protocol/Voice/VoicePlayback.cs, assembly WolfArena.Net.Protocol
// (engine-free). How Godot 4.7's mixer plays a talker's AudioStreamGenerator (net_voice.gd _new_player: mix_rate
// NetVoice.RATE): AudioStreamPlaybackResampled (servers/audio/audio_stream.cpp: begin_resample and mix) over the
// generator's ring (VoiceRing: AudioStreamGeneratorPlayback._mix_internal), from 8 kHz to the output's rate, in
// Godot's 16.16 fixed point with its cubic interpolation, the ring read INTERNAL_BUFFER_LEN frames at a time.
// Godot runs it on its mixer's thread; Unity's UnityVoicePlayer (Net/Voice) runs it in its AudioSource's filter, on the
// audio thread, so a talker sounds as it does on a Godot phone (the same 2-frame history, the same curve between two
// samples, the same 16 ms of silence read when play() starts it on an empty ring). Mono: Godot's AudioFrames are
// Vector2(s, s) from push_buffer, so both channels are the one sample.
// Held to Godot's rules by NetVoiceTests (ThePlaybackIsGodotsResamplerOverTheRing).
using System;

namespace WolfArena.Net.Protocol
{
    /// <summary>
    /// A talker's playback as Godot's mixer runs it (AudioStreamGeneratorPlayback, an AudioStreamPlaybackResampled):
    /// Begin is start()'s begin_resample, Mix is mix(). Not thread-safe by itself: its player calls both under one lock
    /// (the ring it reads locks on its own, for the main thread's pushes).
    /// </summary>
    public sealed class VoicePlayback
    {
        /// <summary>The fixed point of the read position (audio_stream.h FP_BITS, FP_LEN, FP_MASK).</summary>
        public const int FP_BITS = 16;
        public const long FP_LEN = 1L << FP_BITS;
        public const long FP_MASK = FP_LEN - 1;
        /// <summary>The frames read from the ring at a time (INTERNAL_BUFFER_LEN).</summary>
        public const int INTERNAL_BUFFER_LEN = 128;
        /// <summary>The frames kept before them for the curve (CUBIC_INTERP_HISTORY).</summary>
        public const int CUBIC_INTERP_HISTORY = 4;

        readonly VoiceRing ring;
        readonly float[] internalBuffer = new float[INTERNAL_BUFFER_LEN + CUBIC_INTERP_HISTORY];
        ulong mixOffset;

        public VoicePlayback(VoiceRing ring)
        {
            this.ring = ring ?? throw new ArgumentNullException(nameof(ring));
        }

        /// <summary>The generator's ring it plays.</summary>
        public VoiceRing Ring => ring;

        /// <summary>
        /// begin_resample() (AudioStreamGeneratorPlayback.start, which AudioStreamPlayer.play() calls): the history
        /// silent, the first INTERNAL_BUFFER_LEN frames read from the ring at once (silence when nothing waits yet, as
        /// when net_voice.gd's _feed starts a talker's player before it pushes), the read position at 0.
        /// </summary>
        public void Begin()
        {
            for (int i = 0; i < CUBIC_INTERP_HISTORY; i++)
                internalBuffer[i] = 0f;
            ring.Read(internalBuffer, CUBIC_INTERP_HISTORY, INTERNAL_BUFFER_LEN);
            mixOffset = 0;
        }

        /// <summary>
        /// mix()'s mix_increment for an output at `targetRate` Hz: uint64(((stream rate * pitch * speed) /
        /// double(target_rate)) * double(FP_LEN)) with the generator's mix_rate, a pitch and a playback speed of 1, and
        /// Godot's rates as 32-bit floats (10922 at 48 kHz, 11888 at 44.1 kHz: a little slower than exact, as Godot's).
        /// </summary>
        public static ulong Increment(double targetRate)
        {
            float target = (float)targetRate;
            float stream = (float)NetVoice.RATE * 1f * 1f;
            return (ulong)(stream / (double)target * (double)FP_LEN);
        }

        /// <summary>mix(): `frames` frames at `targetRate` Hz into `into` from `at`, reading the ring as it goes.</summary>
        public void Mix(float[] into, int at, int frames, double targetRate)
        {
            if (into == null)
                throw new ArgumentNullException(nameof(into));
            if (at < 0 || frames < 0 || at + frames > into.Length)
                throw new ArgumentOutOfRangeException(nameof(frames));
            ulong increment = Increment(targetRate);
            for (int i = 0; i < frames; i++)
            {
                uint idx = CUBIC_INTERP_HISTORY + (uint)(mixOffset >> FP_BITS);
                // standard cubic interpolation (Godot's: great quality/performance ratio)
                float mu = (mixOffset & (ulong)FP_MASK) / (float)FP_LEN;
                float y0 = internalBuffer[idx - 3];
                float y1 = internalBuffer[idx - 2];
                float y2 = internalBuffer[idx - 1];
                float y3 = internalBuffer[idx - 0];
                float mu2 = mu * mu;
                float h11 = mu2 * (mu - 1f);
                float z = mu2 - h11;
                float h01 = z - h11;
                float h10 = mu - z;
                into[at + i] = y1 + (y2 - y1) * h01 + ((y2 - y0) * h10 + (y3 - y1) * h11) * 0.5f;
                mixOffset += increment;
                while ((mixOffset >> FP_BITS) >= INTERNAL_BUFFER_LEN)
                {
                    internalBuffer[0] = internalBuffer[INTERNAL_BUFFER_LEN + 0];
                    internalBuffer[1] = internalBuffer[INTERNAL_BUFFER_LEN + 1];
                    internalBuffer[2] = internalBuffer[INTERNAL_BUFFER_LEN + 2];
                    internalBuffer[3] = internalBuffer[INTERNAL_BUFFER_LEN + 3];
                    ring.Read(internalBuffer, CUBIC_INTERP_HISTORY, INTERNAL_BUFFER_LEN);
                    mixOffset -= (ulong)INTERNAL_BUFFER_LEN << FP_BITS;
                }
            }
        }
    }
}
