// WaterSounds, how the flood sounds (Tools/ported_from/flood_ring.txt): its files (short, as loud as the game's others, ready before
// the fight), a splash with every step of whoever runs in the water, as loud and as far as the floor's own step, the lapping where the
// line is nearest, the horn quieter than a shot, nothing allocated in a frame.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;

namespace WolfArena.Game.Tests.World
{
    public class WaterSoundsTests
    {
        const float DT = 1f / 60f;

        static readonly Rect HALL = new Rect(-27.6f, -15.6f, 55.2f, 31.2f);

        sealed class Ears : IAudio
        {
            public readonly List<(string name, GVec3 at, double db, double pitch, double reach)> Heard = new List<(string, GVec3, double, double, double)>(64);

            public void Play(string name, double db, double pitch) => Heard.Add((name, default, db, pitch, 0.0));
            public void PlayAt(string name, GVec3 at, double db, double pitch, double reach) => Heard.Add((name, at, db, pitch, reach));
            public void PlayMusic(string name, double db) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string name, double db) { }
            public void StopAmbience() { }
        }

        /// Somebody the room shows: where he is and how he moves is all that is asked of him.
        sealed class Runner : IFighterView, IHudFighterView
        {
            public Vector3 At, Speed;
            public float Head = 1.6f;

            public string DisplayName => "R";
            public bool IsPlayer => false;
            public bool Alive => true;
            public float Hp => 200f;
            public int Team => 0;
            public string PlayerId => "";
            public Vector3 Position => At;
            public float DrawnYawGodot => 0f;
            public float HpMax => 200f;
            public bool Healing => false;
            public float HealLeft => 0f;
            public Vector3 HeadPosition => At + Vector3.up * Head;
            public Vector3 ChestPosition => At + Vector3.up;
            public float AimYawGodot => 0f;
            public Vector3 Velocity => Speed;
        }

        GameObject root;
        Transform listener;
        Ears ears;
        WaterSounds sounds;
        bool playing;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Services.Register<IAudio>(ears = new Ears());
            root = new GameObject("WaterSoundsTests");
            listener = new GameObject("ears").transform;
            sounds = new WaterSounds(root.transform);
            playing = false;
            Audio.IsPlaying = s => s == sounds.Loop && playing;     // (an EditMode test plays nothing)
        }

        [TearDown]
        public void TearDown()
        {
            sounds.Dispose();
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(listener.gameObject);
            Audio.IsPlaying = Audio.DefaultIsPlaying;
            Services.Reset();
        }

        // ---------------------------------------------------------------- the files

        static IEnumerable<string> Names => WaterSounds.STEPS.Concat(new[] { WaterSounds.HORN, WaterSounds.LOOP });

        static float[] Samples(string name)
        {
            var clip = Resources.Load<AudioClip>(Audio.DIR + name);
            Assert.That(clip, Is.Not.Null, name);
            Assert.That(clip.LoadAudioData(), Is.True, name);
            var all = new float[clip.samples * clip.channels];
            Assert.That(clip.GetData(all, 0), Is.True, name);
            return all;
        }

        [TestCaseSource(nameof(Names))]
        public void AFileIsReadyAtOnceAndAsLoudAsTheOthers(string name)
        {
            var clip = Resources.Load<AudioClip>(Audio.DIR + name);
            bool step = WaterSounds.STEPS.Contains(name);
            // (a step close by is louder than Unity plays one channel: two of the same, so that no copy is made in a fight)
            Assert.That((clip.channels, clip.frequency, clip.loadType), Is.EqualTo((step ? 2 : 1, 44100, AudioClipLoadType.DecompressOnLoad)));
            Assert.That(clip.length, name == WaterSounds.LOOP ? Is.EqualTo(12f).Within(0.001f) : Is.InRange(step ? 0.2f : 1f, step ? 0.4f : 3f));
            float[] all = Samples(name);
            Assert.That(all.Max(Math.Abs), Is.InRange(0.5f, 0.95f), "its loudest sample");
            Assert.That(Math.Abs(all.Average()), Is.LessThan(0.005), "no direct current");
            for (int i = 0; step && i < all.Length; i += 2)
                Assert.That(all[i], Is.EqualTo(all[i + 1]).Within(0.002f), "both channels the same");
            if (name != WaterSounds.LOOP)
                Assert.That(Math.Abs(all[0]) + Math.Abs(all[all.Length - 1]), Is.LessThan(0.02f), "it begins and ends in silence: no click");
        }

        [Test]
        public void TheLoopGoesRoundWithoutAStepAndWithoutAHole()
        {
            float[] all = Samples(WaterSounds.LOOP);
            double between = 0.0;
            for (int i = 1; i < all.Length; i++)
                between = Math.Max(between, Math.Abs(all[i] - all[i - 1]));
            Assert.That(Math.Abs(all[0] - all[all.Length - 1]), Is.LessThan(between), "from its end to its start as from one sample to the next");
            double whole = Rms(all, 0, all.Length);
            const int part = 4410;                                  // 0.1 s
            for (int at = 0; at + part <= all.Length; at += part)
                Assert.That(Rms(all, at, part), Is.InRange(whole * 0.3, whole * 3.0), "steady water at " + at / 44100f + " s");
        }

        static double Rms(float[] x, int from, int n)
        {
            double sum = 0.0;
            for (int i = from; i < from + n; i++)
                sum += x[i] * x[i];
            return Math.Sqrt(sum / n);
        }

        /// The loudest `seconds` of a sound, as they come out of a loudspeaker at `db`.
        static double Loudest(string name, double seconds, double db)
        {
            float[] all = Samples(name);
            int channels = Resources.Load<AudioClip>(Audio.DIR + name).channels, n = Math.Min(all.Length, (int)(seconds * 44100) * channels);
            double most = 0.0;
            for (int at = 0; at + n <= all.Length; at += Math.Max(1, n / 8))
                most = Math.Max(most, Rms(all, at, n));
            return most * Audio.DbToLinear(db);
        }

        [Test]
        public void TheHornIsQuieterThanAShot()
        {
            double shot = Loudest("ar_shot", 0.05, 0.0), horn = Loudest(WaterSounds.HORN, 0.05, WaterSounds.HORN_DB);
            Assert.That(horn, Is.InRange(shot * 0.2, shot * 0.5), "at its loudest");
            Assert.That(Loudest(WaterSounds.HORN, 0.35, WaterSounds.HORN_DB), Is.LessThan(Loudest("ar_shot", 0.35, 0.0)), "and over a third of a second");
        }

        [Test]
        public void TogetherTheFilesAreSmall()
        {
            long bytes = Names.Sum(n => new FileInfo(Path.Combine(Application.dataPath, "WolfArena/Resources/Audio", n + ".ogg")).Length);
            Assert.That(bytes, Is.InRange(50_000, 200_000), "bytes in the app");
        }

        // ---------------------------------------------------------------- a step

        [Test]
        public void AStepIsHeardAsTheFloorsOwnStepIs()
        {
            var feet = new Vector3(1f, 0f, 2f);
            foreach (bool mine in new[] { false, true })
                foreach (bool quiet in new[] { false, true })
                {
                    ears.Heard.Clear();
                    sounds.Step(feet, mine, quiet);
                    Assert.That(ears.Heard.Count, Is.EqualTo(1));
                    (string name, GVec3 at, double db, double pitch, double reach) = ears.Heard[0];
                    Assert.That(WaterSounds.STEPS, Does.Contain(name));
                    Assert.That(at.z, Is.EqualTo(-2f), "where the feet are, in the game's own space");
                    Assert.That(db, Is.EqualTo(FighterSteps.Volume(mine, quiet) + WaterSounds.STEP_DB));
                    Assert.That(reach, Is.EqualTo(FighterSteps.Reach(mine, quiet)), "no farther than on dry ground");
                    Assert.That(pitch, Is.InRange(WaterSounds.PITCH_MIN, WaterSounds.PITCH_MAX));
                }
            // the recordings are louder than the floor's: with STEP_DB they are not
            Assert.That(WaterSounds.STEPS.Max(n => Loudest(n, 0.05, WaterSounds.STEP_DB)), Is.LessThan(Loudest("footstep_1", 0.05, 0.0)));
        }

        [Test]
        public void NoTwoStepsAreTheSameInARow()
        {
            for (int i = 0; i < 200; i++)
                sounds.Step(Vector3.zero, i % 2 == 0, false);
            Assert.That(ears.Heard.Select(h => h.name).Distinct().OrderBy(n => n), Is.EqualTo(WaterSounds.STEPS));
            for (int i = 1; i < ears.Heard.Count; i++)
                Assert.That(ears.Heard[i].name, Is.Not.EqualTo(ears.Heard[i - 1].name));
        }

        /// The count of a fighter the room shows goes as OnlineFighters' does: with every step of his on the floor one falls here.
        [Test]
        public void AStepFallsWithTheFloorsOwn()
        {
            var who = new Runner();
            foreach ((double speed, float head) in new[] { (FighterMotion.RUN_SPEED, 1.6f), (FighterMotion.WALK_SPEED, 1.6f), (2.4, 1.0f), (1.0, 1.6f) })
            {
                Assert.That(sounds.Falls(3, null, true, DT, out _), Is.False, "nobody there: the count starts again");
                double floor = 0.0;
                int steps = 0;
                who.Speed = new Vector3((float)speed, 0f, 0f);
                who.Head = head;
                for (int i = 0; i < 600; i++)
                {
                    bool up = i % 100 > 90;                          // a jump now and then
                    bool his = FighterSteps.Step(ref floor, DT, !up, (float)speed, head > 1.4f ? Stance.Stand : Stance.Crouch, out bool soft);
                    Assert.That(sounds.Falls(3, who, !up, DT, out bool quiet), Is.EqualTo(his), speed + " m/s, picture " + i);
                    Assert.That(quiet, Is.EqualTo(soft));
                    steps += his ? 1 : 0;
                }
                Assert.That(steps, speed < FighterSteps.MIN_SPEED ? Is.Zero : Is.InRange(6, 34), speed + " m/s for ten seconds");
            }
        }

        // ---------------------------------------------------------------- the lapping

        /// The loop's volume and side after a second at that place, looking along z.
        (float volume, float side) At(float x, float z, float radius, bool any = true, float middleX = 0f)
        {
            listener.position = new Vector3(x, 1.6f, z);
            for (int i = 0; i < 60; i++)
            {
                sounds.Frame(any, new Vector3(middleX, 0f, 0f), radius, HALL, listener, DT);
                playing = sounds.Loop.volume > 0f && playing || !playing && sounds.Loop.clip != null && any;
            }
            return (sounds.Loop.volume, sounds.Loop.panStereo);
        }

        [Test]
        public void TheWaterLapsWhereItsLineIsNearest()
        {
            sounds.Laps = true;
            Assert.That(sounds.Loop.clip.name, Is.EqualTo("water_loop"));
            (float onIt, _) = At(10f, 0f, 10f);
            Assert.That(onIt, Is.InRange(0.12f, 0.27f), "quiet, on the line itself");
            (float near, float right) = At(6f, 0f, 10f);
            Assert.That(right, Is.EqualTo((float)Audio.PAN_DEPTH).Within(0.05f), "4 m to the right");
            Assert.That(near, Is.InRange(onIt * 0.4f, onIt * 0.8f));
            Assert.That(At(-6f, 0f, 10f).side, Is.EqualTo(-(float)Audio.PAN_DEPTH).Within(0.05f), "to the left");
            Assert.That(At(14f, 0f, 10f).volume, Is.EqualTo(near).Within(0.02f), "as loud from the water side");
            Assert.That(At(0f, 0f, 14.5f).volume, Is.LessThan(0.01f), "too far");
            // 24 m round the middle: beside him the circle runs behind the hall's long wall, and what is wet is far away in the corners
            Assert.That(At(0f, 12f, 24f).volume, Is.LessThan(0.01f), "nothing laps behind a wall");
            Assert.That(At(20f, 12f, 24f).volume, Is.GreaterThan(0.05f), "in the corner it does");
        }

        [Test]
        public void ADryHallAndTheLowestLevelAreSilent()
        {
            Assert.That(sounds.Laps, Is.False);
            At(10f, 0f, 10f);
            Assert.That(sounds.Loop.clip, Is.Null, "LOW: it is not even read");
            sounds.Laps = true;
            Assert.That(At(10f, 0f, 10f).volume, Is.GreaterThan(0.1f));
            for (int i = 0; i < 60; i++)
                sounds.Frame(false, Vector3.zero, 999f, HALL, listener, DT);
            Assert.That(sounds.Loop.volume, Is.LessThan(0.02f), "the round is over: it fades");
            sounds.Laps = false;
            Assert.That(sounds.Loop.clip, Is.Null);
        }

        [Test]
        public void TheEffectsVolumeIsTheLappingsToo()
        {
            Audio audio = Audio.CreateForTests();
            try
            {
                Services.Register(audio);
                sounds.Laps = true;
                audio.SetBus(Audio.SFX, 100);
                float all = At(10f, 0f, 10f).volume;
                audio.SetBus(Audio.SFX, 50);
                Assert.That(At(10f, 0f, 10f).volume, Is.EqualTo(all * 0.5f).Within(0.02f * all));
                audio.SetBus(Audio.SFX, 0);
                Assert.That(At(10f, 0f, 10f).volume, Is.Zero);
            }
            finally
            {
                audio.Shutdown();
                UnityEngine.Object.DestroyImmediate(audio.gameObject);
            }
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            ears.Heard.Capacity = 4096;
            sounds.Laps = true;
            var who = new Runner { Speed = new Vector3(5f, 0f, 0f) };
            At(4f, 9f, 24f);
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 60; i++)
                {
                    if (sounds.Falls(0, who, true, DT, out bool quiet))
                        sounds.Step(who.At, false, quiet);
                    sounds.Frame(true, Vector3.zero, 24f, HALL, listener, DT);
                }
            }, "a second of steps and water");
        }

        [Test]
        public void ItLeavesNothingBehind()
        {
            sounds.Laps = true;
            sounds.Dispose();
            Assert.That(root.transform.childCount, Is.EqualTo(0));
            sounds.Dispose();
        }
    }
}
