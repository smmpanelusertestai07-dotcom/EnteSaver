// Relay lane, STEP 3d: NetVoice's engine half with Unity's audio (Scripts/Net/Voice: UnityVoiceIo, UnityVoicePlayer,
// VoicePlayerFilter), held to what net_voice.gd asks of Godot's: the microphone recording at the output's rate within
// what the device takes (source_rate), read from where the last read stopped, across the looping clip's end, mixed to
// mono, the newest half second at most (the capture's buffer_length), nothing without a device; each talker's player
// an AudioSource whose filter plays the generator's ring through Godot's resampler at the Voice bus's volume in every
// channel; out_loud from the players' fresh peaks and the SFX's. No microphone on a test machine and no audio thread in
// the Editor's tests: a microphone of the tests' own (FakeMic) and the filter called as the audio thread calls it.
// NetHostTests hold the game's hub (NetHost.VoiceService).
using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Net.Protocol;

namespace WolfArena.Net.Tests
{
    /// <summary>A microphone whose looping clip the test records into (Record), as UnityMic gives Unity's.</summary>
    internal sealed class FakeMic : IMicSource
    {
        public bool Device = true;
        public bool FailStart;
        public int MinCaps, MaxCaps;
        public int Frames = 1000;                  // the clip's length in frames
        public int ClipChannels = 1;
        public int GivenRate;                      // a device that records at another rate than asked (0: as asked)
        public int AskedRate, Starts, Ends;
        public float[] Clip = new float[0];
        bool recording;
        int position;
        long written;

        public bool HasDevice => Device;

        public void Caps(out int min, out int max)
        {
            min = MinCaps;
            max = MaxCaps;
        }

        public bool Start(int rate)
        {
            Starts++;
            AskedRate = rate;
            if (FailStart)
                return false;
            recording = true;
            Clip = new float[Frames * ClipChannels];
            position = 0;
            written = 0;
            return true;
        }

        public void End()
        {
            Ends++;
            recording = false;
        }

        public int Samples => recording ? Frames : 0;
        public int Channels => recording ? ClipChannels : 0;
        public int Frequency => recording ? (GivenRate > 0 ? GivenRate : AskedRate) : 0;
        public int Position => recording ? position : 0;

        public void GetData(float[] into, int offset)
        {
            int frames = into.Length / ClipChannels;
            for (int i = 0; i < frames; i++)
            {
                int f = (offset + i) % Frames;
                for (int c = 0; c < ClipChannels; c++)
                    into[i * ClipChannels + c] = Clip[f * ClipChannels + c];
            }
        }

        /// <summary>`count` frames recorded at the position (the n-th frame ever recorded: channel c is
        /// Sample(n, c)), the position moving on around the clip.</summary>
        public void Record(int count)
        {
            for (int i = 0; i < count; i++)
            {
                for (int c = 0; c < ClipChannels; c++)
                    Clip[position * ClipChannels + c] = Sample(written, c);
                position = (position + 1) % Frames;
                written++;
            }
        }

        /// <summary>No period that divides a clip's length: a frame read from the wrong lap would not match.</summary>
        public static float Sample(long n, int channel) => channel == 0 ? (n * 7 % 997) / 997f : -(n * 3 % 499) / 1000f;
    }

    public class UnityVoiceIoTests
    {
        GameObject host;
        FakeMic mic;
        UnityVoiceIo io;
        double gain;
        double now;
        int outRate;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("VoiceTestHost");
            mic = new FakeMic();
            gain = 1.0;
            now = 100.0;
            outRate = 48000;
            io = new UnityVoiceIo(host.transform, () => gain, mic) { OutputRate = () => outRate, Now = () => now };
            UnityVoiceIo.SfxPeak = null;
        }

        [TearDown]
        public void TearDown()
        {
            UnityVoiceIo.SfxPeak = null;
            UnityEngine.Object.DestroyImmediate(host);
        }

        /// <summary>The mono sample ReadCapture gives for the n-th frame recorded: the mean of its channels.</summary>
        float Mono(long n)
        {
            if (mic.ClipChannels == 1)
                return FakeMic.Sample(n, 0);
            double sum = 0.0;
            for (int c = 0; c < mic.ClipChannels; c++)
                sum += FakeMic.Sample(n, c);
            return (float)(sum / mic.ClipChannels);
        }

        // ---------------------------------------------------------------- the microphone

        [Test]
        public void TheMicrophoneRecordsAtTheOutputsRateWithinWhatTheDeviceTakes()
        {
            io.MicPlay();
            Assert.That(io.Recording, Is.True);
            Assert.That(mic.AskedRate, Is.EqualTo(48000), "Godot's capture runs at the mix rate: the output's");
            Assert.That(io.SourceRate, Is.EqualTo(48000.0));
            mic.MinCaps = 8000;
            mic.MaxCaps = 16000;
            io.MicPlay();
            Assert.That(mic.Ends, Is.EqualTo(1), "play() starts the stream afresh");
            Assert.That(mic.AskedRate, Is.EqualTo(16000), "a device that takes 16 kHz at most");
            Assert.That(io.SourceRate, Is.EqualTo(16000.0));
            mic.MinCaps = 96000;
            mic.MaxCaps = 192000;
            io.MicPlay();
            Assert.That(mic.AskedRate, Is.EqualTo(96000), "one that takes 96 kHz at least");
            mic.MinCaps = 0;
            mic.MaxCaps = 0;
            outRate = 0;
            io.MicPlay();
            Assert.That(mic.AskedRate, Is.EqualTo(UnityVoiceIo.FALLBACK_RATE), "the output's rate unknown: 44100, Godot's last");
            mic.GivenRate = 22050;
            io.MicPlay();
            Assert.That(io.SourceRate, Is.EqualTo(22050.0), "the clip's own rate is the one its frames come at");
            io.MicStop();
            Assert.That(io.Recording, Is.False);
            Assert.That(mic.Ends, Is.EqualTo(5));
            io.MicStop();
            Assert.That(mic.Ends, Is.EqualTo(5), "stopped once");
        }

        [Test]
        public void TheMicrophoneIsReadInWholeChunksAcrossTheClipsEndAndMixedToMono()
        {
            mic.ClipChannels = 2;
            io.MicPlay();
            var got = new float[0];
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(0), "nothing recorded yet");
            mic.Record(300);
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(256), "one whole chunk; 44 frames wait");
            Assert.That(got.Length, Is.GreaterThanOrEqualTo(256), "the buffer grown");
            for (int i = 0; i < 256; i++)
                Assert.That(got[i], Is.EqualTo(Mono(i)), "frame " + i + ": the mean of the two channels");
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(0), "less than a chunk waits");
            mic.Record(800);                                   // 1100 frames: the clip of 1000 went round
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(768), "844 waited: 3 chunks");
            for (int i = 0; i < 768; i++)
                Assert.That(got[i], Is.EqualTo(Mono(256 + i)), "frame " + (256 + i) + ", across the clip's end");
            float[] kept = got;
            mic.Record(180);                                   // 76 + 180 = 256
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(256));
            Assert.That(got, Is.SameAs(kept), "the buffer kept when it is long enough");
            Assert.That(got[0] == Mono(1024) && got[255] == Mono(1279), Is.True, "on from where the last read stopped");
        }

        [Test]
        public void AMonoMicrophoneIsReadAsItIs()
        {
            io.MicPlay();
            mic.Record(512);
            var got = new float[0];
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(512));
            for (int i = 0; i < 512; i++)
                Assert.That(got[i], Is.EqualTo(FakeMic.Sample(i, 0)));
        }

        [Test]
        public void AReadFarBehindTakesTheNewestHalfSecond()
        {
            mic.Frames = 48000;
            io.MicPlay();
            mic.Record(40000);
            var got = new float[0];
            int most = 24000 / UnityVoiceIo.CHUNK * UnityVoiceIo.CHUNK;
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(most), "half a second at 48 kHz, in whole chunks");
            Assert.That(got[0], Is.EqualTo(Mono(40000 - most)), "the newest: the older part is dropped");
            Assert.That(got[most - 1], Is.EqualTo(Mono(39999)));
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(0), "nothing left");
        }

        [Test]
        public void ClearCaptureDropsWhatWaitsAndAStoppedMicrophoneGivesNothing()
        {
            io.MicPlay();
            mic.Record(700);
            io.ClearCapture();
            var got = new float[0];
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(0), "_capture.clear_buffer()");
            mic.Record(256);
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(256));
            Assert.That(got[0], Is.EqualTo(Mono(700)), "what came after the clear");
            mic.Record(300);
            io.MicStop();
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(0), "stopped: nothing read");
        }

        [Test]
        public void WithoutAMicrophoneNothingStartsAndNothingIsRead()
        {
            mic.Device = false;
            io.MicPlay();
            Assert.That(mic.Starts, Is.EqualTo(0), "no device: nothing asked of Microphone");
            Assert.That(io.Recording, Is.False);
            var got = new float[0];
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(0), "NetVoice's NO MIC INPUT says the rest");
            io.MicStop();
            io.ClearCapture();
            Assert.That(mic.Ends, Is.EqualTo(0));
            mic.Device = true;
            mic.FailStart = true;
            io.MicPlay();
            Assert.That(mic.Starts, Is.EqualTo(1));
            Assert.That(io.Recording, Is.False, "a device that did not start");
            Assert.That(io.ReadCapture(ref got), Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- the players

        [Test]
        public void APlayerIsAnAudioSourceUnderTheVoicesObjectWithItsFilter()
        {
            var p = (UnityVoicePlayer)io.NewPlayer();
            Assert.That(io.Players, Is.EqualTo(new[] { p }));
            Assert.That(p.InTree, Is.True);
            Assert.That(p.PlayerObject.name, Is.EqualTo(UnityVoicePlayer.ObjectName));
            Assert.That(p.PlayerObject.transform.parent, Is.SameAs(host.transform));
            AudioSource s = p.Source;
            Assert.That(s, Is.SameAs(p.PlayerObject.GetComponent<AudioSource>()));
            Assert.That(s.playOnAwake, Is.False);
            Assert.That(s.loop, Is.True);
            Assert.That(s.spatialBlend, Is.EqualTo(0f), "not positional, as Godot's AudioStreamPlayer");
            Assert.That(s.volume, Is.EqualTo(1f), "the Voice bus's volume is the filter's");
            Assert.That(s.clip, Is.Not.Null, "a source runs its filters while it plays a clip");
            var clip = new float[s.clip.samples * s.clip.channels];
            s.clip.GetData(clip, 0);
            Assert.That(Array.TrueForAll(clip, x => x == 0f), Is.True, "a silent one");
            var filter = p.PlayerObject.GetComponent<VoicePlayerFilter>();
            Assert.That(filter, Is.Not.Null);
            Assert.That(filter.Player, Is.SameAs(p));
            var q = (UnityVoicePlayer)io.NewPlayer();
            Assert.That(q.Source.clip, Is.SameAs(s.clip), "one silent clip for all");
            Assert.That(p.Ring.Size, Is.EqualTo(8192), "Godot's generator ring (8 kHz, 0.6 s)");
        }

        [Test]
        public void APlayerPlaysItsRingThroughGodotsResamplerAtTheVoiceVolumeInEveryChannel()
        {
            gain = 0.5;
            outRate = 16000;
            var p = (UnityVoicePlayer)io.NewPlayer();
            Assert.That(p.Play(), Is.True);
            Assert.That(p.FramesAvailable, Is.EqualTo(8191), "a new playback: an empty ring");
            var frame = new float[800];
            for (int i = 0; i < frame.Length; i++)
                frame[i] = 0.8f;
            p.Push(frame, 800);
            Assert.That(p.FramesAvailable, Is.EqualTo(8191 - 800));
            var data = new float[2 * 600 + 1];
            for (int i = 0; i < data.Length; i++)
                data[i] = 9f;
            p.Fill(data, 2);                                   // (the audio thread: 600 stereo frames at 16 kHz)
            for (int f = 0; f < 256; f++)
                Assert.That(data[2 * f] == 0f && data[2 * f + 1] == 0f, Is.True,
                    "frame " + f + ": play() read the ring's first 128 before anything was pushed: 16 ms of silence");
            for (int f = 264; f < 600; f++)
                Assert.That(data[2 * f] == 0.4f && data[2 * f + 1] == 0.4f, Is.True, "frame " + f + ": 0.8 at half the volume");
            Assert.That(data[1200], Is.EqualTo(0f), "a sample past the last whole frame: silence");
            Assert.That(p.FramesAvailable, Is.EqualTo(8191 - 800 + 256), "300 frames at 8 kHz played: two reads of 128");
            Assert.That(io.OutLoud(), Is.True, "0.4 is above -12 dB (0.251)");
            gain = 0.25;
            p.Push(frame, 0);                                  // (each push takes the volume as it is now)
            p.Fill(data, 2);
            Assert.That(data[0], Is.EqualTo(0.2f));
            Assert.That(io.OutLoud(), Is.False, "0.2 is -14 dB");
            gain = 1.0;
            p.Push(frame, 0);
            p.Fill(data, 2);
            Assert.That(io.OutLoud(), Is.True);
            now += UnityVoiceIo.PEAK_FRESH_S + 0.001;
            Assert.That(io.OutLoud(), Is.False, "a peak that old: its filter stopped running");
            UnityVoiceIo.SfxPeak = () => 0.3;
            Assert.That(io.OutLoud(), Is.True, "the game's SFX loud");
            UnityVoiceIo.SfxPeak = () => 0.25;
            Assert.That(io.OutLoud(), Is.False, "-12.04 dB is not above -12");
            Assert.That(UnityVoiceIo.LinearToDb(1.0), Is.EqualTo(0.0));
            Assert.That(UnityVoiceIo.LinearToDb(0.5), Is.EqualTo(-6.0206).Within(1e-4));
        }

        [Test]
        public void PlayStartsAFreshPlaybackAndAPushThatDoesNotFitIsDropped()
        {
            var p = (UnityVoicePlayer)io.NewPlayer();
            p.Play();
            var big = new float[8191];
            p.Push(big, 8000);
            p.Push(big, 800);
            Assert.That(p.FramesAvailable, Is.EqualTo(191), "push_buffer takes all or nothing");
            p.Play();
            Assert.That(p.FramesAvailable, Is.EqualTo(8191), "play() again: a new, empty playback");
        }

        /// <summary>Lane sp-mobile: a headset in or out stops Unity's sources (AudioSettings.OnAudioConfigurationChanged);
        /// RouteChanged plays each started player on, its ring and playback kept, at the output's rate now.</summary>
        [Test]
        public void ANewAudioDevicePlaysTheStartedPlayersOnWithTheirRing()
        {
            var playing = new System.Collections.Generic.HashSet<AudioSource>();
            io.Playing = s => playing.Contains(s);
            var talker = (UnityVoicePlayer)io.NewPlayer();
            var other = (UnityVoicePlayer)io.NewPlayer();
            var never = (UnityVoicePlayer)io.NewPlayer();     // (the MIC TEST's player until a test plays it)
            var gone = (UnityVoicePlayer)io.NewPlayer();
            Assert.That(talker.Play() && other.Play() && gone.Play(), Is.True);
            gone.Free();
            var frame = new float[800];
            for (int i = 0; i < frame.Length; i++)
                frame[i] = 0.5f;
            talker.Push(frame, 800);                           // a talker's words waiting in its ring
            long room = talker.FramesAvailable;
            playing.Add(other.Source);                         // (a source Unity did not stop plays as it is)

            outRate = 16000;                                   // (a Bluetooth headset's rate)
            Assert.That(io.RouteChanged(), Is.EqualTo(1), "the stopped talker only: not the one never started, nor a freed one");
            Assert.That(talker.FramesAvailable, Is.EqualTo(room), "its ring kept: the waiting words play on the new device");
            var data = new float[2 * 600];
            talker.Fill(data, 2);
            Assert.That(talker.FramesAvailable, Is.EqualTo(room + 256), "300 frames at 8 kHz read at the new rate: two reads of 128");
            Assert.That(data[2 * 599], Is.EqualTo(0.5f), "the words, at the volume");
            Assert.That(never.InTree, Is.True, "a player never started stays as it is, till NetVoice plays it");

            playing.Add(talker.Source);
            Assert.That(io.RouteChanged(), Is.Zero, "every started player plays: nothing to start again");
        }

        [Test]
        public void AFreedPlayerIsGone()
        {
            var p = (UnityVoicePlayer)io.NewPlayer();
            GameObject o = p.PlayerObject;
            p.Free();
            Assert.That(p.InTree, Is.False);
            Assert.That(o == null, Is.True, "its object destroyed");
            Assert.That(io.Players, Is.Empty);
            Assert.That(p.Play(), Is.False);
            Assert.That(() => p.Free(), Throws.Nothing);
            Assert.That(host.transform.childCount, Is.EqualTo(0));
        }
    }
}
