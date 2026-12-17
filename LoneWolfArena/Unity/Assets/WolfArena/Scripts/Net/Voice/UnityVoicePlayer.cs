// Relay lane, STEP 3d: Assets/WolfArena/Scripts/Net/Voice/UnityVoicePlayer.cs, assembly WolfArena.Net. One talker's
// player (net_voice.gd _new_player: an AudioStreamPlayer on the bus "Voice" playing an AudioStreamGenerator at 8 kHz
// with a buffer of 0.6 s) with Unity's audio: a child object of the voice's with an AudioSource (2D, looping a silent
// clip so that it runs its filters) and VoicePlayerFilter, whose OnAudioFilterRead (the audio thread) plays the
// generator's ring (VoiceRing: what NetVoice pushes) through Godot's resampler (VoicePlayback) at the output's rate,
// the same sample in every channel, at the Voice bus's volume; the loudest sample of each mix is its peak (out_loud).
// Godot's push_buffer that does not fit is an error print and nothing pushed: here nothing pushed (NetVoice pushes only
// what fits, as net_voice.gd does).
// Lane sp-mobile: a new audio device (a headset in or out) stops Unity's sources where Godot's audio server moves its
// players to the new device by itself: PlayOn (UnityVoiceIo.RouteChanged, from App's PhoneHost) plays a started player
// on, its ring kept, so the talker is heard on the new device and NetVoice's feed drains its queue again.
using System;
using UnityEngine;
using WolfArena.Net.Protocol;

namespace WolfArena.Net
{
    /// <summary>A talker's player (IVoicePlayer): the main thread starts it and pushes frames, the audio thread plays them.</summary>
    public sealed class UnityVoicePlayer : IVoicePlayer
    {
        /// <summary>The name of its object under the voice's.</summary>
        public const string ObjectName = "VoicePlayer";

        readonly UnityVoiceIo io;
        readonly GameObject go;
        readonly AudioSource source;
        readonly VoiceRing ring = new VoiceRing();
        readonly VoicePlayback playback;
        readonly object mixGate = new object();
        float[] mono = new float[4096];
        float gain;
        int outRate;
        float peak;
        double peakAt = double.NegativeInfinity;
        bool freed;
        bool started;                                  // Play ran: its source is meant to play until it is freed

        internal UnityVoicePlayer(UnityVoiceIo io, Transform host, AudioClip silence)
        {
            this.io = io;
            playback = new VoicePlayback(ring);
            go = new GameObject(ObjectName);
            if (host != null)
                go.transform.SetParent(host, false);
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;                  // (Godot's AudioStreamPlayer: not positional)
            source.priority = 0;                       // (voice is never the one Unity's voice limit drops)
            source.volume = 1f;                        // (the Voice bus's volume is the filter's)
            source.clip = silence;
            go.AddComponent<VoicePlayerFilter>().Player = this;
            Refresh();
        }

        /// <summary>Its object under the voice's (null once freed and destroyed).</summary>
        public GameObject PlayerObject => go;

        /// <summary>Its source (the filter runs while it plays).</summary>
        public AudioSource Source => source;

        /// <summary>The generator's ring NetVoice pushes into.</summary>
        public VoiceRing Ring => ring;

        /// <summary>p.is_inside_tree(): made and not freed.</summary>
        public bool InTree => !freed && go != null;

        /// <summary>p.play(); gen = p.get_stream_playback(): a new playback (Godot's play() makes one: an empty ring,
        /// its first 128 frames read at once), the source playing. False once freed.</summary>
        public bool Play()
        {
            if (!InTree)
                return false;
            Refresh();
            lock (mixGate)
            {
                ring.Clear();
                playback.Begin();
                peak = 0f;
                peakAt = double.NegativeInfinity;
            }
            source.Play();
            started = true;
            return true;
        }

        /// <summary>
        /// Lane sp-mobile: the phone's audio device changed and Unity's audio started again on it with its sources
        /// stopped. A started player whose source stopped plays on, its ring and playback kept (the frames waiting in it
        /// play, NetVoice's feed goes on), at the output's rate now. True when its source was started again; false for a
        /// player never started, freed, or still playing.
        /// </summary>
        internal bool PlayOn()
        {
            if (!InTree || !started || io.Playing(source))
                return false;
            Refresh();
            source.Play();
            return true;
        }

        /// <summary>gen.get_frames_available()</summary>
        public long FramesAvailable => ring.FramesAvailable;

        /// <summary>gen.push_buffer(frames): all `count` samples, or none when they do not fit.</summary>
        public void Push(float[] samples, int count)
        {
            Refresh();
            ring.Push(samples, count);
        }

        /// <summary>p.queue_free(): the source stops and its object goes (at the end of the frame while playing, as
        /// Godot's queue_free; at once in the Editor's tests).</summary>
        public void Free()
        {
            if (freed)
                return;
            freed = true;
            io.Forget(this);
            if (go == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(go);
            else
                UnityEngine.Object.DestroyImmediate(go);
        }

        /// <summary>The volume and the output's rate the audio thread uses, as the main thread reads them now.</summary>
        void Refresh()
        {
            float g = io.Gain();
            int r = io.OutRate();
            lock (mixGate)
            {
                gain = g;
                outRate = r;
            }
        }

        /// <summary>
        /// OnAudioFilterRead (the audio thread): every frame of `data` (interleaved, `channels` a frame) is the ring's
        /// voice resampled to the output's rate at the Voice bus's volume, the same in every channel (Godot's
        /// Vector2(s, s)); what the source played under it (its silent loop) is written over.
        /// </summary>
        internal void Fill(float[] data, int channels)
        {
            if (data == null || channels <= 0)
                return;
            int frames = data.Length / channels;
            lock (mixGate)
            {
                if (mono.Length < frames)
                    mono = new float[frames];
                playback.Mix(mono, 0, frames, outRate);
                float g = gain;
                float top = 0f;
                for (int i = 0; i < frames; i++)
                {
                    float s = mono[i] * g;
                    int at = i * channels;
                    for (int c = 0; c < channels; c++)
                        data[at + c] = s;
                    float a = Math.Abs(s);
                    if (a > top)
                        top = a;
                }
                for (int i = frames * channels; i < data.Length; i++)
                    data[i] = 0f;
                peak = top;
                peakAt = io.Now();
            }
        }

        /// <summary>Its last mix's peak (linear, at the volume) if that mix was at `since` or later, else 0.</summary>
        internal double PeakSince(double since)
        {
            lock (mixGate)
                return peakAt >= since ? peak : 0.0;
        }
    }
}
