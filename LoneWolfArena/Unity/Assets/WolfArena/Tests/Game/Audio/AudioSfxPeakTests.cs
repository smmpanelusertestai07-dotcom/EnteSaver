// sp-voice lane: Audio.SfxPeak, net_voice.gd out_loud()'s "SFX" bus for the voice gate (UnityVoiceIo.SfxPeak, which
// Audio.Register sets). EditMode plays no sound: whether a source plays and where it is in its clip stand in
// (Audio.IsPlaying, Audio.PlayedTo), and a sound's clip is swapped for one of known samples after the game's own
// Play, PlayAt or PlayAmbience set its source up.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.Net.Protocol;

namespace WolfArena.Game.Tests
{
    public class AudioSfxPeakTests
    {
        const int RATE = 44100;

        Audio audio;
        int outRate;
        readonly HashSet<AudioSource> playing = new HashSet<AudioSource>();
        readonly Dictionary<AudioSource, int> playedTo = new Dictionary<AudioSource, int>();
        readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            playing.Clear();
            playedTo.Clear();
            outRate = RATE;
            Audio.IsPlaying = s => s != null && playing.Contains(s);
            Audio.PlayedTo = s => s != null && playedTo.TryGetValue(s, out int at) ? at : 0;
            Audio.OutputRate = () => outRate;
            Audio.NextTake = (last, count) => 0;        // (a shot by its own name)
            UnityVoiceIo.SfxPeak = null;
            audio = Audio.CreateForTests();
        }

        [TearDown]
        public void TearDown()
        {
            audio.Shutdown();
            UnityEngine.Object.DestroyImmediate(audio.gameObject);
            foreach (var o in made)
                if (o != null)
                    UnityEngine.Object.DestroyImmediate(o);
            made.Clear();
            Audio.IsPlaying = Audio.DefaultIsPlaying;
            Audio.PlayedTo = Audio.DefaultPlayedTo;
            Audio.OutputRate = Audio.DefaultOutputRate;
            Audio.NextTake = Audio.DefaultNextTake;
            UnityVoiceIo.SfxPeak = null;
        }

        /// <summary>A clip of `frames` frames at 44.1 kHz whose sample at (frame, channel) is `sample`'s.</summary>
        AudioClip Clip(int frames, int channels, Func<int, int, float> sample)
        {
            var clip = AudioClip.Create("sfx peak test", frames, channels, RATE, false);
            made.Add(clip);
            var data = new float[frames * channels];
            for (int f = 0; f < frames; f++)
                for (int c = 0; c < channels; c++)
                    data[f * channels + c] = sample(f, c);
            Assert.That(clip.SetData(data, 0), Is.True);
            return clip;
        }

        /// <summary>A mono second of silence with `level` on its frames [start, start + width).</summary>
        AudioClip Block(int start, int width, float level)
            => Clip(RATE, 1, (f, c) => f >= start && f < start + width ? level : 0f);

        /// <summary>
        /// audio.gd play(sound, volumeDb) on the player it picks, that player's clip then swapped for `clip`: it plays,
        /// `at` frames into it.
        /// </summary>
        AudioSource Plays(Audio on, string sound, double volumeDb, AudioClip clip, int at)
        {
            int i = Audio.PickPlayer(on.Players, 0u);
            on.Play(sound, volumeDb);
            AudioSource p = on.Players[i];
            Assert.That(p.clip, Is.Not.Null, sound + " is on player " + i);
            p.clip = clip;
            playing.Add(p);
            playedTo[p] = at;
            return p;
        }

        AudioSource Plays(string sound, double volumeDb, AudioClip clip, int at) => Plays(audio, sound, volumeDb, clip, at);

        [Test]
        public void NothingPlayingPeaksAtNothing()
        {
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0));
            var p = Plays("ui_click", 0.0, Block(0, RATE, 0.9f), 5000);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.9).Within(1e-6));
            playing.Remove(p);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0), "a sound that stopped is off the bus");
        }

        [Test]
        public void ASoundCountsWhatItPlayedInTheLastStepAtItsVolumeThenTheEffectsBus()
        {
            // A click of 0.8 on frames 10000-10003 of a silent clip; at pitch 1 on a 44.1 kHz output a step is 512 of them.
            audio.SetBus(Audio.SFX, 50);
            var p = Plays("ui_click", -6.0, Block(10000, 4, 0.8f), 10000);
            double expected = 0.8f * (float)(Audio.DbToLinear(-6.0) * Audio.BusGainFor(50));
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0), "the click is next: not played yet");
            playedTo[p] = 10001;
            Assert.That(audio.SfxPeak(), Is.EqualTo(expected).Within(1e-6), "just played: at its volume, then the bus's");
            playedTo[p] = 10000 + 4 + Audio.PEAK_FRAMES - 1;
            Assert.That(audio.SfxPeak(), Is.EqualTo(expected).Within(1e-6), "its last frame is the step's first");
            playedTo[p] = 10000 + 4 + Audio.PEAK_FRAMES;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0), "a step later it is gone: Godot's bus peak is its last step's");
            playedTo[p] = 10100;
            audio.SetBus(Audio.MASTER, 30);
            Assert.That(audio.SfxPeak(), Is.EqualTo(expected).Within(1e-6),
                "Master's volume is not in it: Godot measures the SFX bus where its own volume is applied");
            audio.SetBus(Audio.SFX, 0);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0), "the effects off: a muted bus");
        }

        [Test]
        public void TheStepFollowsTheSoundsPitchAndItsClipsRate()
        {
            // On a 48 kHz output a 44.1 kHz clip at pitch 1 gives 0.919 of its frames a frame: a step is its last 471.
            outRate = 48000;
            var p = Plays("ui_click", 0.0, Block(10000, 8, 0.5f), 10000 + 8 + 462);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.5).Within(1e-6));
            playedTo[p] = 10000 + 8 + 471;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0), "471 frames back: before the step");
            // At pitch 2 on a 44.1 kHz output a step is 1024 of them.
            outRate = RATE;
            p.pitch = 2f;
            playedTo[p] = 10000 + 8 + 1000;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.5).Within(1e-6));
            playedTo[p] = 10000 + 8 + 1024;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0));
            outRate = 0;
            playedTo[p] = 10000 + 8 + 1000;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.5).Within(1e-6), "no output rate from Unity: Godot's 44.1 kHz");
        }

        [Test]
        public void SoundsAddUpAsTheBusMixesThem()
        {
            // Two sounds of 0.15: each -16.5 dB alone, together 0.3 (-10.5 dB: loud); with opposite signs, nothing.
            Plays("ui_click", 0.0, Block(0, RATE, 0.15f), 5000);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.15).Within(1e-6));
            var b = Plays("ui_back", 0.0, Block(0, RATE, 0.15f), 9000);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.3).Within(1e-6), "one bus: their sum, not the louder of them");
            b.clip = Block(0, RATE, -0.15f);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0).Within(1e-6), "out of phase they cancel, as in Godot's mix");
        }

        [Test]
        public void ASoundThatJustStartedWasSilentBeforeALoopComesRoundFromItsEnd()
        {
            // A click on a clip's last 100 frames; the sound is 100 frames in.
            var p = Plays("ui_click", 0.0, Block(RATE - 100, 100, 0.7f), 100);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0), "100 frames in it played only those: before them, nothing");
            p.loop = true;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.7).Within(1e-6), "a looping one's step came round from its clip's end");
            playedTo[p] = 0;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.7).Within(1e-6), "...also right at its start");
            p.loop = false;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0), "a sound that has not begun played nothing");
            Plays("ui_back", 0.0, Block(0, 50, 0.6f), 100);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.6).Within(1e-6), "its first 50 frames were played");
        }

        [Test]
        public void TheAmbienceCountsAtItsFadeTheMusicNot()
        {
            audio.PlayAmbience("match_ambience", -10.0);
            AudioSource ambience = audio.AmbiencePlayer;
            ambience.clip = Block(0, RATE, 0.5f);
            playing.Add(ambience);
            playedTo[ambience] = 3000;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.5 * Audio.DbToLinear(Audio.FADE_FROM_DB)).Within(1e-6), "fading in from -40 dB");
            audio.Tick(Audio.AMBIENCE_FADE_S);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.5 * Audio.DbToLinear(-10.0)).Within(1e-6), "on bus SFX at its volume");
            audio.PlayMusic("lobby_music");
            AudioSource music = audio.MusicPlayer;
            music.clip = Clip(RATE, 2, (f, c) => 0.9f);
            playing.Add(music);
            playedTo[music] = 3000;
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.5 * Audio.DbToLinear(-10.0)).Within(1e-6), "the music is on bus Music");
        }

        [Test]
        public void A3DSoundCountsAtItsGainAndPanFromTheCamera()
        {
            var ears = new GameObject("ears");
            made.Add(ears);
            audio.Listener = ears.transform;                 // at the origin, looking down Godot's -Z
            audio.SetBus(Audio.SFX, 80);
            var where = new GVec3(6f, 0f, -8f);             // 10 m away, ahead and to the right
            AudioSource source = audio.SourceOf(audio.PlayAt("land", where, -2.0));
            Assert.That(source, Is.Not.Null);
            source.clip = Block(0, RATE, 0.5f);
            playing.Add(source);
            playedTo[source] = 2000;
            Vector3 local = GodotSpace.ToUnity(where);
            double gain = Audio.Gain3D(local.magnitude, -2.0, 90.0) * Audio.BusGainFor(80);
            Audio.Pan3D(Audio.Azimuth(local.x, local.z), out double left, out double right);
            Assert.That(right, Is.GreaterThan(left), "to the right");
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.5 * gain * right).Within(1e-6), "the louder channel: Godot's right");
            ears.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.5 * gain * right).Within(1e-6), "turned round: on the left now, as loud");
            playing.Remove(source);
            Assert.That(audio.SfxPeak(), Is.EqualTo(0.0));
        }

        [Test]
        public void RegisterGivesTheVoiceGateTheEffectsPeak()
        {
            Services.Reset();
            Audio.ResetForTests();
            var host = new GameObject("voice host");
            made.Add(host);
            try
            {
                Audio app = Audio.Register();
                Assert.That(UnityVoiceIo.SfxPeak, Is.Not.Null, "out_loud() hears the SFX bus");
                var io = new UnityVoiceIo(host.transform, () => 1.0);
                Assert.That(io.OutLoud(), Is.False, "nothing plays");
                Plays(app, "ui_click", 0.0, Block(0, RATE, 0.5f), 4000);
                Assert.That(UnityVoiceIo.SfxPeak(), Is.EqualTo(app.SfxPeak()));
                Assert.That(io.OutLoud(), Is.True, "0.5 is -6 dB, above OUT_LOUD_DB: the gate opens harder (GATE_LOUD)");
                app.SetBus(Audio.SFX, 40);
                Assert.That(io.OutLoud(), Is.False, "0.2 is -14 dB");
                Audio.ResetForTests();
                Assert.That(UnityVoiceIo.SfxPeak, Is.Null, "the app's Audio gone: the gate stops asking it");
                Assert.That(io.OutLoud(), Is.False);
            }
            finally
            {
                Audio.ResetForTests();
                Services.Reset();
            }
        }

        [Test]
        public void EverySoundEffectCanBeReadAndAShotIsLoud()
        {
            foreach (var clip in Resources.LoadAll<AudioClip>("Audio"))
                if (clip.name != "lobby_music")              // (on bus Music: never read)
                    Assert.That(clip.loadType, Is.EqualTo(AudioClipLoadType.DecompressOnLoad),
                        clip.name + ": AudioClip.GetData reads only a clip decompressed on load");
            // A real shot at full volume (its stereo copy plays): its loudest frame just played is the bus's peak.
            AudioClip shot = audio.Stream("ar_shot");
            var all = new float[shot.samples * shot.channels];
            Assert.That(shot.GetData(all, 0), Is.True);
            int loudest = 0;
            for (int f = 1; f < shot.samples; f++)
                if (Math.Abs(all[f]) > Math.Abs(all[loudest]))
                    loudest = f;
            int i = Audio.PickPlayer(audio.Players, 0u);
            audio.Play("ar_shot", 0.0);
            AudioSource p = audio.Players[i];
            Assert.That(p.clip.channels, Is.EqualTo(2), "the stereo copy");
            playing.Add(p);
            playedTo[p] = loudest + 1;
            double peak = audio.SfxPeak();
            Assert.That(peak, Is.EqualTo(Math.Abs(all[loudest])).Within(1e-6));
            Assert.That(UnityVoiceIo.LinearToDb(peak + UnityVoiceIo.AUDIO_PEAK_OFFSET), Is.GreaterThan(NetVoice.OUT_LOUD_DB),
                "a gunshot at full volume is loud");
        }

        [Test]
        public void APeakAllocatesNothing()
        {
            var ears = new GameObject("ears");
            made.Add(ears);
            audio.Listener = ears.transform;
            Plays("ui_click", 0.0, Block(0, RATE, 0.3f), 3000);
            Plays("ui_back", -3.0, Block(0, RATE, 0.2f), 100).loop = true;
            Plays("ui_select", -3.0, Block(0, RATE, 0.2f), 100);
            AudioSource source = audio.SourceOf(audio.PlayAt("land", new GVec3(3f, 0f, -4f)));
            source.clip = Block(0, RATE, 0.4f);
            playing.Add(source);
            playedTo[source] = 6000;
            audio.SfxPeak();                                 // (the first one makes its buffer)
            QuietFrame.AllocatesNothing(() =>
            {
                for (int n = 0; n < 60; n++)
                    audio.SfxPeak();
            }, "a second of frames while the microphone runs");
        }
    }
}
