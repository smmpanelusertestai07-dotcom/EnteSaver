using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using WolfArena.Game;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// The two long sounds (PlayMode: the Editor's mixer runs without a sound card, and a script on the listener hears the mix, as in
    /// AudioLevelTests). The lobby's music lies in memory packed and is unpacked as it plays; the ambience of a match stays
    /// unpacked, since the voice chat's gate reads it (AudioSfxPeakTests). Both start at once and go round without a gap.
    /// </summary>
    public class LongSoundsTests
    {
        /// <summary>Writes down what reaches the listener's left ear, from Start on.</summary>
        sealed class Tape : MonoBehaviour
        {
            public float[] Heard;
            volatile int at;
            volatile bool runs;

            public int Length => at;

            public void Record(int frames)
            {
                runs = false;
                if (Heard == null || Heard.Length != frames)
                    Heard = new float[frames];
                Array.Clear(Heard, 0, frames);
                at = 0;
                runs = true;
            }

            public bool Full => at >= Heard.Length;

            void OnAudioFilterRead(float[] data, int channels)
            {
                if (!runs || channels < 1)
                    return;
                int n = at;
                for (int i = 0; i < data.Length && n < Heard.Length; i += channels)
                    Heard[n++] = data[i];
                at = n;
                if (n >= Heard.Length)
                    runs = false;
            }
        }

        readonly List<AudioListener> listeners = new List<AudioListener>();
        readonly List<AudioSource> others = new List<AudioSource>();
        GameObject ears;
        AudioSource source;
        Tape tape;

        [SetUp]
        public void OnlyThisSound()
        {
            // (whatever another test left listening or playing is off meanwhile)
            foreach (AudioListener l in UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.enabled)
                {
                    l.enabled = false;
                    listeners.Add(l);
                }
            foreach (AudioSource s in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (!s.mute)
                {
                    s.mute = true;
                    others.Add(s);
                }
            ears = new GameObject("LongSoundsTests ears", typeof(AudioListener));
            tape = ears.AddComponent<Tape>();
            source = new GameObject("LongSoundsTests source").AddComponent<AudioSource>();
            source.transform.SetParent(ears.transform, false);
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0.5f;
            source.loop = true;
        }

        [TearDown]
        public void AsBefore()
        {
            UnityEngine.Object.DestroyImmediate(ears);
            foreach (AudioListener l in listeners)
                if (l != null)
                    l.enabled = true;
            foreach (AudioSource s in others)
                if (s != null)
                    s.mute = false;
            listeners.Clear();
            others.Clear();
        }

        [Test]
        public void TheLobbysMusicLiesPackedInMemory()
        {
            var music = Resources.Load<AudioClip>(Audio.DIR + "lobby_music");
            Assert.That(music.loadType, Is.EqualTo(AudioClipLoadType.CompressedInMemory), "unpacked as it plays");
            Assert.That(music.LoadAudioData(), Is.True);
            Assert.That((music.samples, music.channels, music.frequency), Is.EqualTo((1209600, 2, 44100)), "all of it, as the file has it");
            long bytes = Profiler.GetRuntimeMemorySizeLong(music);
            TestContext.WriteLine("the lobby's music in memory: " + bytes / 1024 + " KB (unpacked " + music.samples / 1024 * music.channels * 2 + " KB)");
            Assert.That(bytes, Is.LessThan(512 * 1024));
        }

        /// <summary>Plays the clip from `from` (its own frames) and writes down `seconds` of the mix, the first sound of it first.</summary>
        IEnumerator Play(AudioClip clip, int from, double seconds, Action<float[]> heard)
        {
            source.Stop();
            source.clip = clip;
            yield return null;
            int rate = AudioSettings.outputSampleRate, wait = (int)(START_S * rate), want = (int)(seconds * rate);
            tape.Record(wait + want);
            source.timeSamples = from;
            source.Play();
            float until = Time.realtimeSinceStartup + 20f;
            while (!tape.Full && Time.realtimeSinceStartup < until)
                yield return null;
            source.Stop();
            if (tape.Length == 0)
                Assert.Inconclusive("no mix reached the listener (this Editor's audio does not run)");
            Assert.That(tape.Full, Is.True, "the mix went on");
            int first = Array.FindIndex(tape.Heard, x => Math.Abs(x) > 1e-4f);
            Assert.That(first, Is.InRange(0, wait), clip.name + " sounds within " + START_S + " s (" + first + " frames)");
            TestContext.WriteLine(clip.name + " from " + from + ": the first sound after " + (1000.0 * first / rate).ToString("F0") + " ms");
            var sound = new float[want];
            Array.Copy(tape.Heard, first, sound, 0, want);
            heard(sound);
        }

        /// <summary>A slow frame of this Editor and a few of its mixes.</summary>
        const double START_S = 0.5;

        /// <summary>
        /// Once round: half a second before its end the sound goes on into its start with no hole (each 5 ms of both files is louder
        /// than -40 dB) and no time lost or added: what comes after the last frame is what the sound begins with.
        /// </summary>
        [UnityTest]
        public IEnumerator ALongSoundStartsAtOnceAndGoesRoundWithoutAGap([Values("lobby_music", "match_ambience")] string name)
        {
            var clip = Resources.Load<AudioClip>(Audio.DIR + name);
            Assert.That(clip.LoadAudioData(), Is.True);
            float[] start = null, round = null;
            yield return Play(clip, 0, 0.5, x => start = x);
            int before = clip.frequency / 2;
            yield return Play(clip, clip.samples - before, 1.0, x => round = x);

            int rate = AudioSettings.outputSampleRate, window = rate / 200;
            for (int i = 0; i + window <= round.Length; i += window)
            {
                double sum = 0.0;
                for (int k = 0; k < window; k++)
                    sum += round[i + k] * round[i + k];
                Assert.That(10.0 * Math.Log10(sum / window + 1e-12), Is.GreaterThan(-46.0), name + ": a hole " + 1000.0 * i / rate + " ms after it began"); // (at half volume)
            }
            int seam = (int)Math.Round((double)before * rate / clip.frequency), slack = rate / 200, length = rate / 4;
            int best = 0;
            double top = -1.0;
            for (int lag = -slack; lag <= slack; lag++)
            {
                double xy = 0.0, xx = 0.0, yy = 0.0;
                for (int k = 0; k < length; k++)
                {
                    double x = start[slack + k], y = round[seam + lag + slack + k];
                    xy += x * y;
                    xx += x * x;
                    yy += y * y;
                }
                double alike = xy / Math.Sqrt(xx * yy);
                if (alike > top)
                {
                    top = alike;
                    best = lag;
                }
            }
            TestContext.WriteLine(name + ": round after " + before + " frames; its start comes " + best + " of " + rate + "ths of a second off, " + top.ToString("F4") + " alike");
            Assert.That(top, Is.GreaterThan(0.97), name + ": its start follows its end");
            Assert.That(Math.Abs(best), Is.LessThanOrEqualTo(rate / 1000), name + ": no time lost or added");
        }
    }
}
