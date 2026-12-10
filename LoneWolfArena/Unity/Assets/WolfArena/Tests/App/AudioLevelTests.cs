using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// Audio.cs as Unity's mixer plays it (PlayMode: the Editor's mixer runs on FMOD's nosound output, and the
    /// listener's OnAudioFilterRead hears the mix): first the mixer laws Audio counts on, then the game's own
    /// sounds coming out at Godot 4.7.2's levels (Tests/Game/Audio/AudioTests holds Godot's measured output).
    /// </summary>
    public class AudioLevelTests
    {
        /// <summary>Sums what reaches the listener: Want frames from when it is set.</summary>
        sealed class Tap : MonoBehaviour
        {
            public volatile int Want;
            public int Got;
            public double SumL, SumR, SumL2, SumR2;

            public void Take(int frames)
            {
                Got = 0;
                SumL = SumR = SumL2 = SumR2 = 0.0;
                Want = frames;
            }

            void OnAudioFilterRead(float[] data, int channels)
            {
                if (Want <= 0 || channels < 2)
                    return;
                for (int i = 0; i + 1 < data.Length && Got < Want; i += channels)
                {
                    double l = data[i], r = data[i + 1];
                    SumL += l;
                    SumR += r;
                    SumL2 += l * l;
                    SumR2 += r * r;
                    Got++;
                }
                if (Got >= Want)
                    Want = 0;
            }
        }

        /// <summary>
        /// Everything else that listens or sounds (the app's Audio and its listener, which a test that started the app
        /// leaves for the rest of the run, and whatever a scene left playing) is off while a test listens, and back on
        /// after it: the tap hears this test's sources alone, through this test's listener.
        /// </summary>
        sealed class Quiet : IDisposable
        {
            readonly List<AudioListener> listeners = new List<AudioListener>();
            readonly List<AudioSource> sources = new List<AudioSource>();

            public Quiet()
            {
                foreach (var l in UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!l.enabled)
                        continue;
                    l.enabled = false;
                    listeners.Add(l);
                }
                foreach (var s in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (s.mute)
                        continue;
                    s.mute = true;
                    sources.Add(s);
                }
            }

            public void Dispose()
            {
                foreach (var l in listeners)
                    if (l != null)
                        l.enabled = true;
                foreach (var s in sources)
                    if (s != null)
                        s.mute = false;
            }
        }

        static IEnumerator Listen(Tap tap, int frames)
        {
            yield return new WaitForSecondsRealtime(0.25f);     // Unity ramps a new volume in
            tap.Take(frames);
            float until = Time.realtimeSinceStartup + 10f;
            while (tap.Want > 0 && Time.realtimeSinceStartup < until)
                yield return null;
            if (tap.Want > 0)
                Assert.Inconclusive("no mix reached the listener (this Editor's audio does not run)");
        }

        [UnityTest]
        public IEnumerator UnitysMixerHasTheLawsAudioCountsOn()
        {
            var quiet = new Quiet();
            var ears = new GameObject("ears");
            ears.AddComponent<AudioListener>();
            var tap = ears.AddComponent<Tap>();
            var sourceObject = new GameObject("source");
            var source = sourceObject.AddComponent<AudioSource>();
            const int rate = 44100;
            var mono = AudioClip.Create("dc mono", rate, 1, rate, false);
            var one = new float[rate];
            for (int i = 0; i < rate; i++)
                one[i] = 0.25f;
            mono.SetData(one, 0);
            var stereo = AudioClip.Create("dc stereo", rate, 2, rate, false);
            var two = new float[rate * 2];
            for (int i = 0; i < two.Length; i++)
                two[i] = 0.25f;
            stereo.SetData(two, 0);
            var leftOnly = AudioClip.Create("dc left only", rate, 2, rate, false);
            for (int i = 0; i < two.Length; i++)
                two[i] = i % 2 == 0 ? 0.25f : 0f;
            leftOnly.SetData(two, 0);
            try
            {
                source.clip = mono;
                source.loop = true;
                source.spatialBlend = 0f;
                source.Play();
                // A mono clip: L = sqrt((1 - p) / 2), R = sqrt((1 + p) / 2) of its volume (Audio.UNITY_MONO_CENTRE at 0).
                foreach (float pan in new[] { 0f, 0.2f, 0.6f, -0.6f, 1f })
                {
                    source.panStereo = pan;
                    yield return Listen(tap, 4096);
                    Assert.That(tap.SumL / tap.Got / 0.25, Is.EqualTo(Math.Sqrt((1.0 - pan) / 2.0)).Within(1e-4), "left at pan " + pan);
                    Assert.That(tap.SumR / tap.Got / 0.25, Is.EqualTo(Math.Sqrt((1.0 + pan) / 2.0)).Within(1e-4), "right at pan " + pan);
                }
                source.panStereo = 0f;
                Assert.That(Math.Sqrt(0.5), Is.EqualTo(Audio.UNITY_MONO_CENTRE).Within(1e-12));
                source.volume = 0.5f;
                yield return Listen(tap, 4096);
                Assert.That(tap.SumL / tap.Got / 0.25, Is.EqualTo(0.5 * Audio.UNITY_MONO_CENTRE).Within(1e-4), "volume is linear");
                // A stereo clip at pan 0: full level in each channel.
                source.volume = 1f;
                source.clip = stereo;
                source.Play();
                yield return Listen(tap, 4096);
                Assert.That(tap.SumL / tap.Got / 0.25, Is.EqualTo(1.0).Within(1e-4));
                Assert.That(tap.SumR / tap.Got / 0.25, Is.EqualTo(1.0).Within(1e-4));
                // Its pan is a balance: L = min(1, 1 - p), R = min(1, 1 + p) of its volume (Audio.StereoOut, for the
                // stereo copy of a loud 3D sound).
                foreach (float pan in new[] { -1f, -0.6f, -0.3f, 0.3f, 0.6f, 1f })
                {
                    source.panStereo = pan;
                    yield return Listen(tap, 4096);
                    Assert.That(tap.SumL / tap.Got / 0.25, Is.EqualTo(Math.Min(1.0, 1.0 - pan)).Within(1e-4), "stereo, left at pan " + pan);
                    Assert.That(tap.SumR / tap.Got / 0.25, Is.EqualTo(Math.Min(1.0, 1.0 + pan)).Within(1e-4), "stereo, right at pan " + pan);
                }
                source.panStereo = -0.3f;
                source.volume = 0.5f;
                yield return Listen(tap, 4096);
                Assert.That(tap.SumL / tap.Got / 0.25, Is.EqualTo(0.5).Within(1e-4), "stereo, the volume linear: left");
                Assert.That(tap.SumR / tap.Got / 0.25, Is.EqualTo(0.35).Within(1e-4), "stereo, the volume linear: right");
                // Each channel stays on its own side: the left channel alone never reaches the right.
                source.volume = 1f;
                source.clip = leftOnly;
                source.Play();
                foreach (float pan in new[] { -0.5f, 0.5f })
                {
                    source.panStereo = pan;
                    yield return Listen(tap, 4096);
                    Assert.That(tap.SumL / tap.Got / 0.25, Is.EqualTo(Math.Min(1.0, 1.0 - pan)).Within(1e-4), "left channel alone, left at pan " + pan);
                    Assert.That(tap.SumR / tap.Got / 0.25, Is.EqualTo(0.0).Within(1e-4), "left channel alone, right at pan " + pan);
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(sourceObject);
                UnityEngine.Object.Destroy(ears);
                UnityEngine.Object.Destroy(mono);
                UnityEngine.Object.Destroy(stereo);
                UnityEngine.Object.Destroy(leftOnly);
                quiet.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator TheGamesSoundsComeOutAtGodotsLevels()
        {
            var quiet = new Quiet();      // (before the test's Audio: its listener does not step aside for the app's)
            var audio = Audio.CreateForTests();
            var ears = new GameObject("camera");
            try
            {
                if (!audio.Ears3D.enabled)
                    Assert.Inconclusive("another listener is in the scene");
                Assert.That(audio.Ears3D.GetComponent<AudioSource>(), Is.Null, "the listener's object has no source");
                var tap = audio.Ears3D.gameObject.AddComponent<Tap>();
                audio.SetBus(Audio.SFX, 100);
                audio.Listener = ears.transform;      // Godot's camera at the origin, looking down its -Z

                // The heal loop, one whole loop at a time: the output's RMS over the clip's is the gain.
                var heal = audio.Stream("heal");
                var samples = new float[heal.samples];
                Assert.That(heal.GetData(samples, 0), Is.True);
                double clip2 = 0.0;
                foreach (var s in samples)
                    clip2 += (double)s * s;
                double clipRms = Math.Sqrt(clip2 / samples.Length);
                Assert.That(clipRms, Is.GreaterThan(0.01));
                int loop = (int)Math.Round((double)heal.samples * AudioSettings.outputSampleRate / heal.frequency);

                // 2D at -6 dB (Godot: db_to_linear(-6) in each channel): the mono clip at sqrt(2) times that.
                audio.Play("heal", -6.0);
                yield return Listen(tap, loop);
                double want = Audio.DbToLinear(-6.0);
                Assert.That(Math.Sqrt(tap.SumL2 / tap.Got) / clipRms, Is.EqualTo(want).Within(want * 0.03), "2D -6 dB, left");
                Assert.That(Math.Sqrt(tap.SumR2 / tap.Got) / clipRms, Is.EqualTo(want).Within(want * 0.03), "2D -6 dB, right");
                foreach (var p in audio.Players)
                    p.Stop();

                // 2D at 0 dB (Godot: 1.0 in each channel, past what a mono source gives): the stereo copy.
                audio.Play("heal", 0.0);
                yield return Listen(tap, loop);
                Assert.That(Math.Sqrt(tap.SumL2 / tap.Got) / clipRms, Is.EqualTo(1.0).Within(0.03), "2D 0 dB, left");
                Assert.That(Math.Sqrt(tap.SumR2 / tap.Got) / clipRms, Is.EqualTo(1.0).Within(0.03), "2D 0 dB, right");
                foreach (var p in audio.Players)
                    p.Stop();

                // 3D, 8 m to the right at -6 dB, max_distance 90: Godot's gain and its pan (L^2 0.2, R^2 0.8).
                var sound = audio.PlayAt("heal", new GVec3(8f, 0f, 0f), -6.0, 1.0, 90.0);
                yield return Listen(tap, loop);
                double gain = Audio.Gain3D(8.0, -6.0, 90.0);
                double l = Math.Sqrt(tap.SumL2 / tap.Got) / clipRms, r = Math.Sqrt(tap.SumR2 / tap.Got) / clipRms;
                Assert.That(l, Is.EqualTo(gain * Math.Sqrt(0.2)).Within(gain * 0.03), "3D right, left channel");
                Assert.That(r, Is.EqualTo(gain * Math.Sqrt(0.8)).Within(gain * 0.03), "3D right, right channel");
                Assert.That(r / l, Is.EqualTo(2.0).Within(0.02), "Godot's R / L at 90 degrees");
                sound.QueueFree();

                // 3D and loud: 5 m away, 4 ahead and 3 to the right (sin 0.6), at -2 dB. Godot's gain is 1.20 (left 0.68,
                // right 0.99), past a mono source's 1.0: the stereo copy gives both channels.
                var loud = audio.PlayAt("heal", new GVec3(3f, 0f, -4f), -2.0, 1.0, 90.0);
                Assert.That(audio.SourceOf(loud).clip.channels, Is.EqualTo(2), "the stereo copy");
                yield return Listen(tap, loop);
                gain = Audio.Gain3D(5.0, -2.0, 90.0);
                Assert.That(gain, Is.GreaterThan(1.15));
                Audio.Pan3D(0.6, out double left, out double right);
                l = Math.Sqrt(tap.SumL2 / tap.Got) / clipRms;
                r = Math.Sqrt(tap.SumR2 / tap.Got) / clipRms;
                Assert.That(l, Is.EqualTo(gain * left).Within(gain * left * 0.03), "3D loud, left channel");
                Assert.That(r, Is.EqualTo(gain * right).Within(gain * right * 0.03), "3D loud, right channel");
                loud.QueueFree();
            }
            finally
            {
                UnityEngine.Object.Destroy(ears);
                UnityEngine.Object.Destroy(audio.gameObject);
                quiet.Dispose();
            }
        }
    }
}
