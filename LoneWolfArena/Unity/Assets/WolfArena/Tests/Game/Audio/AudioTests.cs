using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// Audio.cs: autoload/audio.gd (pin 19eeff1) and game.gd apply_settings' buses, with Godot 4.7.2's own output
    /// as the reference. EditMode plays no sound: these check what Audio sets on its sources (clip, loop, pitch,
    /// volume, stereo pan) against Godot's numbers; Tests/App/AudioLevelTests listens to Unity's mixer.
    /// </summary>
    public class AudioTests
    {
        /// <summary>Resources/Audio: every sound the game plays by name. The names of assets/audio at pin 19eeff1, and the guns'
        /// own shots, takes and reloads (Tools/ported_from/unity_only.txt), which are there instead of reload_mag, reload_shell and pump.</summary>
        static readonly string[] GodotSounds =
        {
            "ak_shot", "ak_shot_2", "ak_shot_3", "ar_shot", "ar_shot_2", "ar_shot_3", "bizon_shot", "bizon_shot_2",
            "bizon_shot_3", "bullet_whiz", "countdown_beep", "countdown_go", "defeat_sting", "down_self", "dry_click",
            "explosion", "flood_tick", "footstep_1", "footstep_2", "footstep_3", "footstep_4", "grenade_throw", "groza_shot",
            "groza_shot_2", "groza_shot_3", "grunt_1", "grunt_2", "grunt_3", "heal", "heal_done", "hit_body",
            "hit_head", "hurt", "impact_concrete", "impact_concrete_2", "impact_concrete_3", "impact_metal",
            "impact_metal_2", "impact_metal_3", "impact_wood", "impact_wood_2", "impact_wood_3", "intro_sting",
            "jump", "kar98k_shot", "kar98k_shot_2", "kar98k_shot_3", "kill_2", "kill_3", "kill_confirm", "knock",
            "land", "lever_shot", "lever_shot_2", "lever_shot_3", "lobby_music", "m1917_shot", "m1917_shot_2", "m1917_shot_3",
            "match_ambience", "match_found", "match_point", "mate_down", "pistol_shot", "pistol_shot_2", "pistol_shot_3", "punch_hit",
            "punch_swish", "reload_ak", "reload_ar", "reload_bizon", "reload_groza", "reload_kar98k", "reload_lever",
            "reload_m1917", "reload_pistol", "reload_sg", "reload_sidearm", "reload_sks", "reload_smg",
            "reload_sniper", "revived", "round_lost", "round_won", "sg_shot", "sg_shot_2", "sg_shot_3", "shield_break", "shield_deploy", "shop_buy", "shop_no",
            "sidearm_shot",
            "sidearm_shot_2", "sidearm_shot_3", "sks_shot", "sks_shot_2", "sks_shot_3", "smg_shot", "smg_shot_2",
            "smg_shot_3", "sniper_shot", "sniper_shot_2", "sniper_shot_3", "ui_back", "ui_click", "ui_invite",
            "ui_msg", "ui_select", "victory_sting", "weapon_draw",
        };

        /// <summary>
        /// Godot 4.7.2's own output: Goldens/Save/audio.json, made by Goldens/Save/make_audio.gd (its header says how):
        /// a constant mono stream on an AudioStreamPlayer ("plain") and on an AudioStreamPlayer3D set up as play_at sets
        /// it ("gain": [volume_db, distance, "ahead" or "right", left, right]; "pan": [x, y, z, left, right] at a gain
        /// of 1), heard from a Camera3D at the origin looking down -Z, each channel over the stream's level.
        /// </summary>
        static GDict Golden()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                if (string.IsNullOrEmpty(start))
                    continue;
                for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                {
                    string path = Path.Combine(d.FullName, "Goldens", "Save", "audio.json");
                    if (File.Exists(path))
                        return (GDict)GodotJson.ParseString(File.ReadAllText(path, new UTF8Encoding(false, true)));
                }
            }
            throw new FileNotFoundException("no Goldens/Save/audio.json above the working folder or the test assembly");
        }

        static List<object> Rows(string key) => (List<object>)Golden().Get(key);

        static double Num(List<object> row, int i) => GV.Float(row[i]);

        Audio audio;
        readonly HashSet<AudioSource> playing = new HashSet<AudioSource>();
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<Behaviour> switchedOff = new List<Behaviour>();

        [SetUp]
        public void SetUp()
        {
            playing.Clear();
            Audio.IsPlaying = s => s != null && playing.Contains(s);
            Audio.NextTake = (last, count) => 0;        // (each sound by its own name)
            audio = Audio.CreateForTests();
        }

        [TearDown]
        public void TearDown()
        {
            audio.Shutdown();
            UnityEngine.Object.DestroyImmediate(audio.gameObject);
            foreach (var go in made)
                if (go != null)
                    UnityEngine.Object.DestroyImmediate(go);
            made.Clear();
            foreach (var b in switchedOff)
                if (b != null)
                    b.enabled = true;
            switchedOff.Clear();
            Audio.IsPlaying = Audio.DefaultIsPlaying;
            Audio.NextTake = Audio.DefaultNextTake;
        }

        Transform Ears(Vector3 position, Quaternion rotation)
        {
            var go = new GameObject("ears");
            made.Add(go);
            go.transform.SetPositionAndRotation(position, rotation);
            audio.Listener = go.transform;
            return go.transform;
        }

        AudioSource TheOnlyBusyPlayer()
        {
            AudioSource found = null;
            foreach (var p in audio.Players)
                if (p.clip != null)
                {
                    Assert.That(found, Is.Null, "one player has a sound");
                    found = p;
                }
            Assert.That(found, Is.Not.Null, "a player has the sound");
            return found;
        }

        [Test]
        public void EveryGodotSoundLoadsByItsName()
        {
            foreach (var name in GodotSounds)
            {
                var clip = audio.Stream(name);
                Assert.That(clip, Is.Not.Null, name);
                Assert.That(clip.length, Is.GreaterThan(0f), name);
                Assert.That(clip.frequency, Is.EqualTo(44100), name);
                Assert.That(clip.channels, Is.EqualTo(name == "lobby_music" ? 2 : 1), name + ": every sound is mono but the music");
                Assert.That(audio.Stream(name), Is.SameAs(clip), name + " is loaded once");
            }
        }

        [Test]
        public void ASoundThatIsNotThereIsNullAndPlaysNothing()
        {
            Assert.That(audio.Stream("no_such_sound"), Is.Null);
            Assert.That(audio.Stream(null), Is.Null);
            audio.Play("no_such_sound");
            foreach (var p in audio.Players)
                Assert.That(p.clip, Is.Null);
            var sound = audio.PlayAt("no_such_sound", new GVec3(1f, 0f, 0f));
            Assert.That(sound.Valid, Is.False, "play_at gives null");
            Assert.That(audio.Playing3D, Is.EqualTo(0));
            audio.PlayAmbience("no_such_sound");
            Assert.That(audio.AmbiencePlayer.clip, Is.Null);
            audio.PlayMusic("lobby_music");
            var musicClip = audio.MusicPlayer.clip;
            audio.PlayMusic("no_such_sound");     // play_music: _music.stop() and nothing else
            Assert.That(audio.MusicPlayer.clip, Is.SameAs(musicClip));
            Assert.That(audio.MusicPlayer.isPlaying, Is.False);
        }

        [Test]
        public void TheLoopingSoundsLoopAsGodotLoopsTheirStreams()
        {
            Assert.That(Audio.LOOPING, Is.EqualTo(new[] { "lobby_music", "match_ambience", "heal" }));
            foreach (var name in GodotSounds)
                Assert.That(Audio.Looping(name), Is.EqualTo(Array.IndexOf(Audio.LOOPING, name) >= 0), name);
            audio.PlayMusic("lobby_music");
            Assert.That(audio.MusicPlayer.loop, Is.True);
            audio.PlayAmbience("match_ambience");
            Assert.That(audio.AmbiencePlayer.loop, Is.True);
            Assert.That(audio.SourceOf(audio.PlayAt("heal", new GVec3(0f, 0f, -5f))).loop, Is.True);
            Assert.That(audio.SourceOf(audio.PlayAt("land", new GVec3(0f, 0f, -5f))).loop, Is.False);
            audio.Play("ui_click");
            Assert.That(TheOnlyBusyPlayer().loop, Is.False);
        }

        [Test]
        public void PlayTakesTheFirstFreePlayerElseARandomOne()
        {
            var pool = audio.Players;
            Assert.That(pool.Count, Is.EqualTo(14));
            Assert.That(Audio.PickPlayer(pool, 9u), Is.EqualTo(0));
            playing.Add(pool[0]);
            playing.Add(pool[1]);
            playing.Add(pool[3]);
            Assert.That(Audio.PickPlayer(pool, 9u), Is.EqualTo(2));
            foreach (var p in pool)
                playing.Add(p);
            Assert.That(Audio.PickPlayer(pool, 9u), Is.EqualTo(9), "randi() % 14");
            Assert.That(Audio.PickPlayer(pool, 14u + 5u), Is.EqualTo(5));
            Assert.That(Audio.PickPlayer(pool, uint.MaxValue), Is.EqualTo((int)(uint.MaxValue % 14u)));

            // Through Play: a busy player keeps its sound, the next free one takes the new one.
            playing.Clear();
            audio.Play("ui_click", -6.0, 1.2);
            Assert.That(pool[0].clip.name, Is.EqualTo("ui_click"));
            Assert.That(pool[0].pitch, Is.EqualTo(1.2f));
            playing.Add(pool[0]);
            audio.Play("ui_back", -6.0);
            Assert.That(pool[0].clip.name, Is.EqualTo("ui_click"));
            Assert.That(pool[1].clip.name, Is.EqualTo("ui_back"));
            Assert.That(pool[1].pitch, Is.EqualTo(1f));
            playing.Add(pool[1]);
            audio.Play("ui_select", -6.0, 0.0);     // Godot refuses pitch_scale 0: the player keeps its own
            Assert.That(pool[2].pitch, Is.EqualTo(1f));
        }

        [Test]
        public void A2DSoundComesOutAtGodotsLevel()
        {
            // Godot: a mono stream on an AudioStreamPlayer at volume_db v on bus SFX at s% gives db_to_linear(v) *
            // s / 100 in each channel; Unity gives UNITY_MONO_CENTRE of a mono source's volume in each.
            audio.SetBus(Audio.SFX, 90);
            audio.Play("ui_click", -6.0);
            var p = TheOnlyBusyPlayer();
            Assert.That(p.clip.channels, Is.EqualTo(1));
            Assert.That(p.volume * Audio.UNITY_MONO_CENTRE, Is.EqualTo(Audio.DbToLinear(-6.0) * 0.9).Within(1e-6));

            // 0 dB at 90%: a mono source would need 1.27, more than Unity's 1.0: its stereo copy at 0.9.
            playing.Add(p);
            audio.Play("kill_confirm", 0.0);
            var q = audio.Players[1];
            var mono = audio.Stream("kill_confirm");
            Assert.That(q.clip.channels, Is.EqualTo(2), "the stereo copy");
            Assert.That(q.clip.samples, Is.EqualTo(mono.samples));
            Assert.That(q.clip.frequency, Is.EqualTo(mono.frequency));
            Assert.That(q.volume, Is.EqualTo(0.9f).Within(1e-6));
            var a = new float[mono.samples];
            var b = new float[mono.samples * 2];
            Assert.That(mono.GetData(a, 0), Is.True);
            Assert.That(q.clip.GetData(b, 0), Is.True);
            for (int i = 0; i < a.Length; i += 97)
            {
                Assert.That(b[2 * i], Is.EqualTo(a[i]), "left " + i);
                Assert.That(b[2 * i + 1], Is.EqualTo(a[i]), "right " + i);
            }
            playing.Add(q);
            audio.Play("kill_confirm", 0.0);
            Assert.That(audio.Players[2].clip, Is.SameAs(q.clip), "one copy per sound");

            // The stereo music needs nothing: Unity plays a stereo clip at full level in each channel.
            audio.SetBus(Audio.MUSIC, 45);
            audio.PlayMusic("lobby_music", -4.0);
            audio.Tick(5.0);
            Assert.That(audio.MusicPlayer.volume, Is.EqualTo(Audio.DbToLinear(-4.0) * 0.45).Within(1e-6));
        }

        /// <summary>
        /// How close Godot's numbers are: the golden rounds them to 1e-6, and Godot's mixer works in 32-bit floats
        /// (a few 1e-8 of the level).
        /// </summary>
        const double GOLDEN = 1e-6;

        [Test]
        public void GodotPlaysAMonoSoundAtFullLevelInEachChannel()
        {
            // The ground of A2DSoundComesOutAtGodotsLevel: Godot's AudioStreamPlayer, a mono stream at 0 dB.
            var plain = Rows("plain");
            Assert.That(Num(plain, 0), Is.EqualTo(1.0).Within(GOLDEN));
            Assert.That(Num(plain, 1), Is.EqualTo(1.0).Within(GOLDEN));
        }

        [Test]
        public void Gain3DIsGodotsOwnOutput()
        {
            int rows = 0;
            foreach (List<object> row in Rows("gain"))
            {
                double volumeDb = Num(row, 0), distance = Num(row, 1), left = Num(row, 3), right = Num(row, 4);
                string where = (string)row[2];
                string what = where + " at " + distance.ToString(CultureInfo.InvariantCulture) + " m, "
                    + volumeDb.ToString(CultureInfo.InvariantCulture) + " dB";
                double gain = Audio.Gain3D(distance, volumeDb, 90.0);
                Audio.Pan3D(where == "ahead" ? 0.0 : 1.0, out double l, out double r);
                Assert.That(gain * l, Is.EqualTo(left).Within(GOLDEN), what + ", left");
                Assert.That(gain * r, Is.EqualTo(right).Within(GOLDEN), what + ", right");
                rows++;
            }
            Assert.That(rows, Is.EqualTo(60));
            // No max_distance (0): no limit and no fade.
            Assert.That(Audio.Gain3D(800.0, 0.0, 0.0), Is.EqualTo(Audio.DbToLinear(Audio.LinearToDb(1.0 / (100.0 + Audio.CMP_EPSILON)))).Within(1e-12));
        }

        [Test]
        public void TheStereoPanIsGodotsOwnOutput()
        {
            // The run's player: 20 m away, unit_size 20, no max_distance: a gain of 1 / (1 + CMP_EPSILON).
            double gain = Audio.Gain3D(20.0, 0.0, 0.0, 20.0);
            Assert.That(gain, Is.EqualTo(1.0 / (1.0 + Audio.CMP_EPSILON)).Within(1e-12));
            int rows = 0;
            foreach (List<object> row in Rows("pan"))
            {
                double x = Num(row, 0), z = Num(row, 2);
                string what = "direction " + x.ToString(CultureInfo.InvariantCulture) + ", "
                    + Num(row, 1).ToString(CultureInfo.InvariantCulture) + ", " + z.ToString(CultureInfo.InvariantCulture);
                // Godot's camera looks down -Z, Unity's down +Z: the sideways part (x) is the same in both.
                Audio.Pan3D(Audio.Azimuth(x, -z), out double l, out double r);
                Assert.That(gain * l, Is.EqualTo(Num(row, 3)).Within(GOLDEN), what + ", left");
                Assert.That(gain * r, Is.EqualTo(Num(row, 4)).Within(GOLDEN), what + ", right");
                rows++;
            }
            Assert.That(rows, Is.EqualTo(19));
            Assert.That(Audio.Azimuth(0.0, 0.0), Is.EqualTo(0.0), "at the listener: the centre");
        }

        [Test]
        public void PlayAtIsHeardFromTheCameraAsGodotHearsIt()
        {
            audio.SetBus(Audio.SFX, 100);
            // A camera at the origin as Godot's at yaw 0 (looking down Godot's -Z, Unity's +Z).
            var ears = Ears(Vector3.zero, Quaternion.identity);
            // 8 m to the right in Godot's space: Unity (8, 0, 0).
            var right = audio.SourceOf(audio.PlayAt("land", new GVec3(8f, 0f, 0f), -9.0, 1.1, 90.0));
            Assert.That(right.spatialBlend, Is.EqualTo(0f), "Godot's volume and pan are set here");
            Assert.That(right.pitch, Is.EqualTo(1.1f));
            Assert.That(right.volume, Is.EqualTo(Audio.Gain3D(8.0, -9.0, 90.0)).Within(1e-6));
            Assert.That(right.panStereo, Is.EqualTo(0.6f).Within(1e-6));
            // Godot's -Z (ahead) is Unity's +Z: in the middle; Godot's +Z behind: the middle too.
            var ahead = audio.SourceOf(audio.PlayAt("land", new GVec3(0f, 0f, -30f), 0.0, 1.0, 90.0));
            Assert.That(ahead.volume, Is.EqualTo(Audio.Gain3D(30.0, 0.0, 90.0)).Within(1e-6));
            Assert.That(ahead.panStereo, Is.EqualTo(0f).Within(1e-6));
            var left = audio.SourceOf(audio.PlayAt("land", new GVec3(-6f, 8f, 0f), 0.0, 1.0, 90.0));
            Assert.That(left.volume, Is.EqualTo(Audio.Gain3D(10.0, 0.0, 90.0)).Within(1e-6), "6-8-10: the distance counts the height");
            Assert.That(left.panStereo, Is.EqualTo(-0.6f).Within(1e-6), "the pan does not");
            // Beyond max_distance: silent.
            var far = audio.SourceOf(audio.PlayAt("land", new GVec3(0f, 0f, -31f), 0.0, 1.0, 30.0));
            Assert.That(far.volume, Is.EqualTo(0f));

            // The camera turns a quarter to the right (Unity yaw +90: looking down +X): the right-hand sound is
            // now ahead and the one ahead on the left. Tick hears them anew.
            foreach (var s in new[] { right, ahead, left, far })
                playing.Add(s);
            ears.rotation = Quaternion.Euler(0f, 90f, 0f);
            audio.Tick(0.016);
            Assert.That(right.panStereo, Is.EqualTo(0f).Within(1e-5));
            Assert.That(ahead.panStereo, Is.EqualTo(-0.6f).Within(1e-5));
            // The camera moves: the distance follows it.
            ears.position = new Vector3(8f, 0f, -8f);
            audio.Tick(0.016);
            Assert.That(right.volume, Is.EqualTo(Audio.Gain3D(8.0, -9.0, 90.0)).Within(1e-5));

            // The effects' volume: at once, on every 3D sound.
            audio.SetBus(Audio.SFX, 50);
            Assert.That(right.volume, Is.EqualTo(Audio.Gain3D(8.0, -9.0, 90.0) * 0.5).Within(1e-5));
            // Near, started at 0.71 (the effects at 50%) on its mono clip, then turned up while it plays: Godot's +3 dB
            // (1.41) stops at Unity's 1.0. (A sound louder than 1.0 when it starts plays its stereo copy: the next test.)
            var near = audio.SourceOf(audio.PlayAt("explosion", new GVec3(8f, 0f, 8f), 4.0, 1.0, 140.0));
            Assert.That(near.clip.channels, Is.EqualTo(1));
            audio.SetBus(Audio.SFX, 100);
            Assert.That(Audio.Gain3D(0.0, 4.0, 140.0), Is.EqualTo(Audio.DbToLinear(3.0)).Within(1e-9));
            Assert.That(near.volume, Is.EqualTo(1f));
        }

        /// <summary>Unity's pan of a stereo clip, measured (Tests/App/AudioLevelTests): a balance, each channel on its own side.</summary>
        static double BalanceLeft(double volume, double pan) => volume * Math.Min(1.0, 1.0 - pan);
        static double BalanceRight(double volume, double pan) => volume * Math.Min(1.0, 1.0 + pan);

        [Test]
        public void StereoOutGivesBothChannelsThroughUnitysBalance()
        {
            foreach (var lr in new[] { new[] { 0.9, 0.9 }, new[] { 0.95, 0.4 }, new[] { 0.3, 0.85 }, new[] { 1.0, 0.5 }, new[] { 0.62, 0.98 } })
            {
                Audio.StereoOut(lr[0], lr[1], out double volume, out double pan);
                Assert.That(volume, Is.InRange(0.0, 1.0));
                Assert.That(pan, Is.InRange(-1.0, 1.0));
                Assert.That(BalanceLeft(volume, pan), Is.EqualTo(lr[0]).Within(1e-12), "left of " + lr[0] + ", " + lr[1]);
                Assert.That(BalanceRight(volume, pan), Is.EqualTo(lr[1]).Within(1e-12), "right of " + lr[0] + ", " + lr[1]);
            }
            Audio.StereoOut(0.0, 0.0, out double v0, out double p0);
            Assert.That(v0, Is.EqualTo(0.0));
            Assert.That(p0, Is.EqualTo(0.0));
            // Past Unity's 1.0 (Godot's near channel of a loud sound at the side): 1.0, the other in Godot's ratio.
            Audio.StereoOut(0.632, 1.264, out double v1, out double p1);
            Assert.That(v1, Is.EqualTo(1.0));
            Assert.That(BalanceRight(v1, p1), Is.EqualTo(1.0).Within(1e-12));
            Assert.That(BalanceLeft(v1, p1), Is.EqualTo(0.5).Within(1e-12));
        }

        [Test]
        public void ALoud3DSoundPlaysItsStereoCopyAtGodotsLevelInEachChannel()
        {
            // The end of the player's own heal (fighter.gd: "heal_done", -4 dB, max_distance 90) heard from player.gd's camera:
            // 3.25 m behind, 1.82 m above and 0.55 m to the right of the player's feet (3.77 m), the effects at game.gd's
            // default 90%. Godot's gain is 1.156, more than a mono source's 1.0 (the review of STEP 2e: 1.26 dB lost).
            audio.SetBus(Audio.SFX, 90);
            var ears = Ears(Vector3.zero, Quaternion.identity);
            var feet = new GVec3(-0.55f, -1.82f, -3.25f);
            double distance = Math.Sqrt(0.55 * 0.55 + 1.82 * 1.82 + 3.25 * 3.25);
            double sin = -0.55 / Math.Sqrt(0.55 * 0.55 + 3.25 * 3.25);
            double gain = Audio.Gain3D(distance, -4.0, 90.0) * 0.9;
            Assert.That(gain, Is.EqualTo(1.156).Within(0.0005));
            Audio.Pan3D(sin, out double left, out double right);
            var reload = audio.SourceOf(audio.PlayAt("heal_done", feet, -4.0));
            Assert.That(reload.clip.channels, Is.EqualTo(2), "the stereo copy");
            Assert.That(reload.clip.samples, Is.EqualTo(audio.Stream("heal_done").samples));
            Assert.That(BalanceLeft(reload.volume, reload.panStereo), Is.EqualTo(gain * left).Within(1e-5), "Godot's left");
            Assert.That(BalanceRight(reload.volume, reload.panStereo), Is.EqualTo(gain * right).Within(1e-5), "Godot's right");
            // One copy per sound, for 2D and 3D alike.
            audio.Play("heal_done", 0.0);
            Assert.That(TheOnlyBusyPlayer().clip, Is.SameAs(reload.clip));

            // A quiet one at the same place (a jump, -9 dB: 0.65) keeps its mono clip and Unity's mono law.
            var jump = audio.SourceOf(audio.PlayAt("jump", feet, -9.0));
            Assert.That(jump.clip.channels, Is.EqualTo(1));
            Assert.That(jump.volume, Is.EqualTo(Audio.Gain3D(distance, -9.0, 90.0) * 0.9).Within(1e-5));
            Assert.That(jump.panStereo, Is.EqualTo(Audio.PAN_DEPTH * sin).Within(1e-5));

            // An explosion 2 m to the right with every bus at 100%: Godot's right channel is 1.25, its left 0.62. The
            // right stops at 1.0, the left with it in Godot's ratio (2: the direction kept).
            audio.SetBus(Audio.SFX, 100);
            var blast = audio.SourceOf(audio.PlayAt("explosion", new GVec3(2f, 0f, 0f), 4.0, 1.0, 140.0));
            Assert.That(blast.clip.channels, Is.EqualTo(2));
            Assert.That(Audio.Gain3D(2.0, 4.0, 140.0) * Math.Sqrt(0.8), Is.GreaterThan(1.2));
            Assert.That(BalanceRight(blast.volume, blast.panStereo), Is.EqualTo(1.0).Within(1e-6));
            Assert.That(BalanceLeft(blast.volume, blast.panStereo), Is.EqualTo(0.5).Within(1e-5));
            // The camera goes 12 m behind it: Tick hears it anew, now below 1.0 in each channel, exactly Godot's.
            foreach (var s in new[] { reload, jump, blast })
                playing.Add(s);
            ears.position = new Vector3(2f, 0f, -12f);
            audio.Tick(0.016);
            double far = Audio.Gain3D(12.0, 4.0, 140.0) * Math.Sqrt(0.5);
            Assert.That(BalanceLeft(blast.volume, blast.panStereo), Is.EqualTo(far).Within(1e-5));
            Assert.That(BalanceRight(blast.volume, blast.panStereo), Is.EqualTo(far).Within(1e-5));
        }

        // ---------------------------------------------------------------- a match's sounds, ready before its fight

        /// <summary>The code whose sounds a match plays: the arenas', the fighters', the items', the HUD's (the Audio itself only
        /// names sounds).</summary>
        static IEnumerable<string> TheFightsCode()
        {
            string scripts = Path.Combine(Application.dataPath, "WolfArena", "Scripts");
            foreach (string folder in new[] { "Game", "UI.Hud" })
                foreach (string file in Directory.GetFiles(Path.Combine(scripts, folder), "*.cs", SearchOption.AllDirectories))
                    if (!file.Replace('\\', '/').Contains("/Game/Audio/"))
                        yield return File.ReadAllText(file);
        }

        static Dictionary<string, double> MatchSounds()
        {
            var list = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach ((string name, double loudestDb) in Audio.MATCH_SOUNDS)
                list.Add(name, loudestDb);
            return list;
        }

        [Test]
        public void TheMatchsSoundsAreTheOnesTheFightPlaysEachAsLoudAsItGoes()
        {
            Dictionary<string, double> list = MatchSounds();
            foreach (string name in list.Keys)
                Assert.That(GodotSounds, Does.Contain(name));
            var onTheScreen = new Regex("\\b(?:Play|Later)\\(\"(\\w+)\", (-?\\d+(?:\\.\\d+)?)");
            var inTheWorld = new Regex("\\bPlayAt\\(\"(\\w+)\"");
            int plays = 0, places = 0;
            foreach (string code in TheFightsCode())
            {
                foreach (Match m in onTheScreen.Matches(code))
                {
                    string name = m.Groups[1].Value;
                    double db = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    Assert.That(list, Does.ContainKey(name), "Play(\"" + name + "\")");
                    Assert.That(list[name], Is.GreaterThanOrEqualTo(db), name + " is played at " + m.Groups[2].Value + " dB");
                    plays++;
                }
                foreach (Match m in inTheWorld.Matches(code))
                {
                    // ("impact_" and what was hit: every sound that starts so)
                    foreach (string name in GodotSounds)
                        if (m.Groups[1].Value.EndsWith("_", StringComparison.Ordinal)
                            ? name.StartsWith(m.Groups[1].Value, StringComparison.Ordinal) : name == m.Groups[1].Value)
                        {
                            Assert.That(list, Does.ContainKey(name), "PlayAt(\"" + m.Groups[1].Value + "\")");
                            Assert.That(list[name], Is.EqualTo(Audio.IN_WORLD), name + " plays at a place");
                            places++;
                        }
                }
                // and every other sound the code names (one of a list, one of two); the ambience loads as it starts
                foreach (string name in GodotSounds)
                    if (name != "match_ambience" && code.Contains("\"" + name + "\""))
                        Assert.That(list, Does.ContainKey(name), "\"" + name + "\"");
            }
            Assert.That(plays, Is.GreaterThan(15), "the scan finds the plays");
            Assert.That(places, Is.GreaterThan(20));
            foreach (KeyValuePair<string, WeaponDef> gun in Weapons.DEFS)
                if (!gun.Value.Melee)
                {
                    Assert.That(list[gun.Value.Sound], Is.EqualTo(Audio.IN_WORLD), gun.Key + ": another's shot plays where it is fired");
                    Assert.That(Audio.THREE_TAKES, Does.Contain(gun.Value.Sound), gun.Key + ": three takes of its shot");
                    Assert.That(list[gun.Value.ReloadSound], Is.EqualTo(Audio.IN_WORLD), gun.Key + ": its own reload");
                }
            foreach (string name in Audio.THREE_TAKES)
                for (int take = 2; take <= 3; take++)
                    Assert.That(list[name + "_" + take], Is.EqualTo(list[name]), name + ": take " + take);
        }

        [Test]
        public void AShotTakesOneOfItsThreeTakesNeverTheOneBefore()
        {
            Audio.NextTake = Audio.DefaultNextTake;
            var heard = new HashSet<string>();
            string before = null;
            for (int i = 0; i < 60; i++)
            {
                Sound3D shot = audio.PlayAt("ar_shot", new GVec3(0f, 0f, -30f), -20.0);     // (quiet: its mono clip, by its name)
                string name = audio.SourceOf(shot).clip.name;
                Assert.That(name, Is.Not.EqualTo(before), "shot " + i);
                Assert.That(name, Is.EqualTo("ar_shot").Or.EqualTo("ar_shot_2").Or.EqualTo("ar_shot_3"));
                heard.Add(before = name);
                shot.QueueFree();
            }
            Assert.That(heard, Has.Count.EqualTo(3));
            Sound3D land = audio.PlayAt("land", new GVec3(0f, 0f, -30f), -20.0);
            Assert.That(audio.SourceOf(land).clip.name, Is.EqualTo("land"), "one recording: itself");
        }

        [Test]
        public void AReloadKeepsItsMonoClipAndGoesWithTheRunner()
        {
            audio.SetBus(Audio.SFX, 100);
            Ears(Vector3.zero, Quaternion.identity);
            Sound3D reload = audio.PlayAt("reload_ar", new GVec3(0f, 0f, -2f), -4.0);
            AudioSource source = audio.SourceOf(reload);
            Assert.That(source.clip, Is.SameAs(audio.Stream("reload_ar")), "no stereo copy, however near");
            Assert.That(source.volume, Is.EqualTo(1f).Within(1e-6f), "as loud as a mono clip goes");
            playing.Add(source);
            reload.MoveTo(new GVec3(0f, 0f, -20f));
            audio.Tick(0.016);
            Assert.That(source.volume, Is.EqualTo(Audio.Gain3D(20.0, -4.0, 90.0)).Within(1e-5), "heard from where it is now");
            reload.QueueFree();
            reload.MoveTo(new GVec3(0f, 0f, -2f));      // (over: nothing to move)
            Assert.That(reload.Valid, Is.False);
        }

        [Test]
        public void EachGunsReloadIsHeardAsLongAsItTakes()
        {
            foreach (WeaponDef gun in Weapons.DEFS.Values)
                if (!gun.Melee)
                    Assert.That((double)audio.Stream(gun.ReloadSound).length, Is.InRange(gun.Reload - 0.15, gun.Reload + 0.02),
                        gun.Id + ": a reload time that changes needs a sound of its new length");
        }

        /// <summary>A sound of a match as loud as the fight plays it: at a place half a metre from the camera, or on the screen.</summary>
        AudioSource Loudest(string name, double loudestDb)
        {
            if (loudestDb == Audio.IN_WORLD)
                return audio.SourceOf(audio.PlayAt(name, new GVec3(0.3f, 0f, -0.4f), 4.0, 1.0, 140.0));
            audio.Play(name, loudestDb);
            return audio.Players[0];
        }

        static string Mib(long bytes) => (bytes / 1048576.0).ToString("0.00", CultureInfo.InvariantCulture) + " MiB";

        [Test]
        public void EverySoundOfAMatchIsReadyBeforeItsFight()
        {
            audio.SetBus(Audio.SFX, 90);        // (game.gd's default)
            Ears(Vector3.zero, Quaternion.identity);
            audio.EnterScene(SceneNames.Lobby);
            Assert.That(audio.StereoCopies, Is.EqualTo(0), "nothing for the lobby");
            foreach ((string name, double _) in Audio.MATCH_SOUNDS)
                Resources.Load<AudioClip>(Audio.DIR + name).UnloadAudioData();      // (packed, as the game's start leaves them)
            var clock = System.Diagnostics.Stopwatch.StartNew();
            audio.EnterScene(SceneNames.Arena);
            double ms = clock.Elapsed.TotalMilliseconds;
            int ready = audio.StereoCopies;
            Assert.That(ready, Is.GreaterThan(30));
            long bytes = 0, frames = 0;
            foreach ((string name, double loudestDb) in Audio.MATCH_SOUNDS)
            {
                AudioSource s = Loudest(name, loudestDb);
                bool loud = !Audio.StaysMono(name) && (loudestDb == Audio.IN_WORLD || Audio.DbToLinear(loudestDb) * 0.9 > Audio.UNITY_MONO_CENTRE);
                Assert.That(s.clip.channels, Is.EqualTo(loud ? 2 : 1), name + (loud ? ": louder than its mono clip goes" : ": never that loud"));
                Assert.That(s.clip.loadState, Is.EqualTo(AudioDataLoadState.Loaded), name + ": its data is there");
                bytes += Profiler.GetRuntimeMemorySizeLong(s.clip);
                if (loud)
                {
                    frames += s.clip.samples;
                    Assert.That(audio.Stream(name).loadState, Is.EqualTo(AudioDataLoadState.Unloaded), name + ": in memory once");
                }
            }
            Assert.That(audio.StereoCopies, Is.EqualTo(ready), "no copy was made in the fight");
            TestContext.WriteLine("a match's sounds: ready in " + ms.ToString("0", CultureInfo.InvariantCulture) + " ms, " + ready
                + " stereo copies of " + frames + " frames, " + Mib(bytes) + " in all; made in the fight they would leave "
                + Mib(12 * frames) + " of garbage");
            audio.EnterScene(SceneNames.Lobby);
            audio.EnterScene(SceneNames.Arena);
            string sting = "victory_sting";
            Assert.That(() => audio.Play(sting, 0.0), Is.Not.AllocatingGCMemory(), "a play makes nothing");
            audio.EnterScene(SceneNames.TeamArena);
            audio.EnterScene(SceneNames.TeamArenaNet);
            Assert.That(audio.StereoCopies, Is.EqualTo(ready), "the next match finds them ready");
        }

        [Test]
        public void WithTheEffectsTurnedDownNoCopyIsMade()
        {
            audio.SetBus(Audio.SFX, 60);        // +3 dB is 0.85 then: every sound fits its mono clip
            Ears(Vector3.zero, Quaternion.identity);
            audio.EnterScene(SceneNames.TeamArena);
            Assert.That(audio.StereoCopies, Is.EqualTo(0));
            foreach ((string name, double loudestDb) in Audio.MATCH_SOUNDS)
            {
                AudioSource s = Loudest(name, loudestDb);
                Assert.That(s.clip, Is.SameAs(audio.Stream(name)), name);
                Assert.That(s.clip.loadState, Is.EqualTo(AudioDataLoadState.Loaded), name + ": its data is there");
            }
            Assert.That(audio.StereoCopies, Is.EqualTo(0));
            // Turned up in the pause menu: the copy is made at the first play that needs it, as before.
            audio.SetBus(Audio.SFX, 100);
            Assert.That(Loudest("explosion", Audio.IN_WORLD).clip.channels, Is.EqualTo(2));
            Assert.That(audio.StereoCopies, Is.EqualTo(1));
        }

        [Test]
        public void AFightNeverUnpacksASoundWhoseCopyWent([Values(false, true)] bool inTheFight)
        {
            // A match at full volume keeps its sounds as their copies alone. A headset pulled out takes the copies, and with the
            // effects turned down the files themselves play: in the next match, or in this one (the pause menu has the volume too).
            audio.SetBus(Audio.SFX, 90);
            Ears(Vector3.zero, Quaternion.identity);
            audio.EnterScene(SceneNames.Arena);
            Assert.That(audio.Stream("explosion").loadState, Is.EqualTo(AudioDataLoadState.Unloaded), "the copy alone");
            if (!inTheFight)
                audio.EnterScene(SceneNames.Lobby);
            audio.SetBus(Audio.SFX, 60);
            audio.RouteChanged();
            if (!inTheFight)
                audio.EnterScene(SceneNames.TeamArena);
            Assert.That(audio.StereoCopies, Is.EqualTo(0));
            foreach ((string name, double _) in Audio.MATCH_SOUNDS)
                Assert.That(audio.Stream(name).loadState, Is.EqualTo(AudioDataLoadState.Loaded), name + ": its data is there");
        }

        [Test]
        public void WhenMemoryRunsShortAMatchKeepsTheFloodsSoundsAndTheLobbyGivesThemUp()
        {
            var names = new List<string>(WolfArena.Game.World.WaterSounds.STEPS) { WolfArena.Game.World.WaterSounds.HORN };
            audio.EnterScene(SceneNames.TeamArena);
            AudioClip music = audio.Stream("lobby_music");
            var water = names.ConvertAll(name => audio.Stream(name));
            Assert.That(water, Has.All.Not.Null);
            audio.LetGo();
            Assert.That(music.loadState, Is.EqualTo(AudioDataLoadState.Unloaded), "the lobby's music goes in a match");
            for (int i = 0; i < names.Count; i++)
                Assert.That(water[i].loadState, Is.EqualTo(AudioDataLoadState.Loaded), names[i] + " is there for the next step in the water");
            audio.EnterScene(SceneNames.Lobby);
            audio.LetGo();
            for (int i = 0; i < names.Count; i++)
                Assert.That(water[i].loadState, Is.EqualTo(AudioDataLoadState.Unloaded), names[i] + " is of no use in the lobby");
        }

        [Test]
        public void ASoundMadeReadyPlaysItsCopyAtEveryVolumeAtGodotsLevel()
        {
            audio.SetBus(Audio.SFX, 90);
            Ears(Vector3.zero, Quaternion.identity);
            audio.EnterScene(SceneNames.Arena);
            // the results' kills tick at -8 dB: Unity gives a stereo clip at full level in each channel, as Godot a mono one
            audio.Play("kill_confirm", -8.0);
            AudioSource p = TheOnlyBusyPlayer();
            Assert.That(p.clip.channels, Is.EqualTo(2));
            Assert.That(p.volume, Is.EqualTo(Audio.DbToLinear(-8.0) * 0.9).Within(1e-6));
            // a jump 12 m to the right: quiet, Godot's left and right of it
            AudioSource jump = audio.SourceOf(audio.PlayAt("jump", new GVec3(12f, 0f, 0f), -9.0));
            double gain = Audio.Gain3D(12.0, -9.0, 90.0) * 0.9;
            Audio.Pan3D(1.0, out double left, out double right);
            Assert.That(jump.clip.channels, Is.EqualTo(2));
            Assert.That(BalanceLeft(jump.volume, jump.panStereo), Is.EqualTo(gain * left).Within(1e-6), "Godot's left");
            Assert.That(BalanceRight(jump.volume, jump.panStereo), Is.EqualTo(gain * right).Within(1e-6), "Godot's right");
            // each channel is the sound itself
            var mono = Resources.Load<AudioClip>(Audio.DIR + "jump");
            Assert.That(mono.LoadAudioData(), Is.True);
            var a = new float[mono.samples];
            var b = new float[mono.samples * 2];
            Assert.That(mono.GetData(a, 0), Is.True);
            Assert.That(jump.clip.GetData(b, 0), Is.True);
            for (int i = 0; i < a.Length; i++)
                if (b[2 * i] != a[i] || b[2 * i + 1] != a[i])
                    Assert.Fail("frame " + i + ": " + b[2 * i] + ", " + b[2 * i + 1] + " for " + a[i]);
        }

        /// <summary>The samples of a clip as they are in memory now, or null where it has none.</summary>
        static float[] Samples(AudioClip clip)
        {
            var data = new float[clip.samples * clip.channels];
            return clip.GetData(data, 0) ? data : null;
        }

        [Test]
        public void TheCopiesKeepTheirSoundWhenThePhonesAudioStartsAgain()
        {
            // A headset in or out: Unity's audio starts again on the new device. (AudioSettings.Reset is that start.)
            audio.SetBus(Audio.SFX, 90);
            Ears(Vector3.zero, Quaternion.identity);
            audio.EnterScene(SceneNames.Arena);
            audio.Play("victory_sting", 0.0);
            AudioClip copy = TheOnlyBusyPlayer().clip;
            Assert.That(copy.channels, Is.EqualTo(2));
            float[] before = Samples(copy), grunt = Samples(audio.Stream("grunt_1"));
            Assert.That(before, Has.Some.GreaterThan(0.05f));
            Assert.That(grunt, Has.Some.GreaterThan(0.05f));
            int ready = audio.StereoCopies;
            LogAssert.ignoreFailingMessages = true;     // (a machine without a sound card says so at each start of its audio)
            try
            {
                Assert.That(AudioSettings.Reset(AudioSettings.GetConfiguration()), Is.True);
                Assert.That(Samples(copy), Is.Null, "Unity has dropped what code gave a clip");
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }
            audio.RouteChanged();
            Assert.That(audio.StereoCopies, Is.EqualTo(ready), "a match goes on: every copy anew");
            audio.Play("victory_sting", 0.0);
            Assert.That(Samples(TheOnlyBusyPlayer().clip), Is.EqualTo(before), "the sting as it was");
            Assert.That(Samples(audio.Stream("grunt_1")), Is.EqualTo(grunt), "a sound that is a file kept its own");
            // in a menu they wait for the next match
            audio.EnterScene(SceneNames.Lobby);
            audio.RouteChanged();
            Assert.That(audio.StereoCopies, Is.EqualTo(0));
        }

        /// <summary>The test scene's own cameras and listeners (and SetUp's listener), off for one test; TearDown puts them back.</summary>
        void SwitchOffTheScenesEarsAndCameras()
        {
            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (c.enabled)
                {
                    c.enabled = false;
                    switchedOff.Add(c);
                }
            foreach (var l in UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.enabled)
                {
                    l.enabled = false;
                    switchedOff.Add(l);
                }
        }

        [Test]
        public void WithoutACameraA3DSoundIsSilent()
        {
            SwitchOffTheScenesEarsAndCameras();
            Assert.That(Camera.main, Is.Null);
            audio.Listener = null;
            var src = audio.SourceOf(audio.PlayAt("land", new GVec3(1f, 0f, 0f)));
            Assert.That(src.volume, Is.EqualTo(0f));
        }

        [Test]
        public void A3DSoundIsFreedWhenItEndsAndALoopWhenItsCallerFreesIt()
        {
            Ears(Vector3.zero, Quaternion.identity);
            var land = audio.PlayAt("land", new GVec3(0f, 0f, -4f));
            var heal = audio.PlayAt("heal", new GVec3(0f, 0f, -4f), -6.0);
            Assert.That(land.Valid && heal.Valid, Is.True);
            Assert.That(audio.Playing3D, Is.EqualTo(2));
            var landSource = audio.SourceOf(land);
            playing.Add(landSource);
            audio.Tick(0.016);
            Assert.That(land.Valid, Is.True, "still playing");
            playing.Remove(landSource);
            audio.Tick(0.016);
            Assert.That(land.Valid, Is.False, "finished: freed (finished.connect(queue_free))");
            Assert.That(landSource.clip, Is.Null);
            Assert.That(heal.Valid, Is.True, "the heal loop never finishes on its own");
            Assert.That(audio.Playing3D, Is.EqualTo(1));

            // fighter.gd _stop_heal_sound: is_instance_valid, then queue_free.
            var healSource = audio.SourceOf(heal);
            heal.QueueFree();
            Assert.That(heal.Valid, Is.False);
            Assert.That(healSource.clip, Is.Null);
            Assert.That(audio.Playing3D, Is.EqualTo(0));
            heal.QueueFree();      // twice: nothing

            // A freed voice is used again; the old handle stays dead and never stops the new sound.
            var next = audio.PlayAt("jump", new GVec3(0f, 0f, -2f));
            Assert.That(next.Valid, Is.True);
            land.QueueFree();
            heal.QueueFree();
            Assert.That(next.Valid, Is.True);
            Assert.That(default(Sound3D).Valid, Is.False);
            default(Sound3D).QueueFree();
        }

        /// A reload that is done before its sound: no click, and no bolt that nobody pulls.
        [Test]
        public void A3DSoundThatIsToEndGoesQuietEvenlyAndIsFreed()
        {
            Ears(Vector3.zero, Quaternion.identity);
            var reload = audio.PlayAt("reload_ar", new GVec3(0f, 0f, -12f));
            var other = audio.PlayAt("heal", new GVec3(0f, 0f, -12f));
            AudioSource source = audio.SourceOf(reload);
            playing.Add(source);
            audio.Tick(0.016);
            float loud = source.volume, others = audio.SourceOf(other).volume;
            Assert.That(loud, Is.InRange(0.1f, 0.95f), "(nearer it is as loud as a source goes, and its first step would not be heard)");
            reload.FadeOut(0.05);
            audio.Tick(0.02);
            Assert.That(source.volume, Is.EqualTo(loud * 0.6f).Within(1e-4f));
            reload.FadeOut(0.05);      // (again: it goes on as it was going)
            audio.Tick(0.02);
            Assert.That(source.volume, Is.EqualTo(loud * 0.2f).Within(1e-4f));
            Assert.That(reload.Valid, Is.True);
            audio.Tick(0.02);
            Assert.That(reload.Valid, Is.False, "over: freed");
            Assert.That(audio.SourceOf(other).volume, Is.EqualTo(others), "the others stay as loud");
            reload.FadeOut(0.05);      // (nothing)
            default(Sound3D).FadeOut(0.05);

            // the voice is used again at its full loudness; no time to fade: at once
            var next = audio.PlayAt("reload_ar", new GVec3(0f, 0f, -12f));
            playing.Add(audio.SourceOf(next));
            audio.Tick(0.016);
            Assert.That(audio.SourceOf(next).volume, Is.EqualTo(loud).Within(1e-4f));
            next.FadeOut(0.0);
            Assert.That(next.Valid, Is.False);
        }

        [Test]
        public void TheMusicFadesInFromMinus40DbOver1Point2Seconds()
        {
            audio.SetBus(Audio.MUSIC, 100);
            audio.PlayMusic("lobby_music", -4.0);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-40.0));
            Assert.That(audio.MusicPlayer.volume, Is.EqualTo((float)Audio.DbToLinear(-40.0)).Within(1e-6));
            audio.Tick(0.6);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-22.0).Within(1e-9), "linear in dB (Godot's Tween on volume_db)");
            audio.Tick(0.6);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-4.0));
            audio.Tick(1.0);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-4.0));
            Assert.That(audio.MusicPlayer.volume, Is.EqualTo((float)Audio.DbToLinear(-4.0)).Within(1e-6));

            // The same music already playing goes on, at its volume (a later duck still starts from -4 dB).
            playing.Add(audio.MusicPlayer);
            audio.PlayMusic("lobby_music", -10.0);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-4.0));
            audio.DuckMusic(-6.0);
            audio.Tick(0.4);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-10.0).Within(1e-9));

            // Stopped, it starts again from -40 dB, to its volume with the duck.
            audio.StopMusic();
            playing.Remove(audio.MusicPlayer);
            audio.PlayMusic("lobby_music", -4.0);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-40.0));
            audio.Tick(1.2);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-10.0).Within(1e-9));
        }

        [Test]
        public void DuckMusicGoesFromWhereTheMusicIsOver0Point4Seconds()
        {
            audio.PlayMusic("lobby_music", -4.0);
            audio.Tick(1.2);
            audio.DuckMusic(-6.0);
            audio.Tick(0.2);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-7.0).Within(1e-9));
            audio.Tick(0.2);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-10.0).Within(1e-9));
            audio.DuckMusic(-6.005);           // within 0.01 dB of the duck: nothing
            audio.Tick(0.1);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-10.0).Within(1e-9));
            audio.DuckMusic(0.0);              // back
            audio.Tick(0.4);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-4.0).Within(1e-9));

            // A duck during the fade-in: from wherever the fade got to, to the ducked volume, in 0.4 s.
            audio.StopMusic();
            audio.PlayMusic("lobby_music", -4.0);
            audio.Tick(0.6);                    // -22 dB
            audio.DuckMusic(-6.0);
            audio.Tick(0.2);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-16.0).Within(1e-9));
            audio.Tick(0.2);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-10.0).Within(1e-9));
            audio.Tick(1.0);
            Assert.That(audio.MusicVolumeDb, Is.EqualTo(-10.0).Within(1e-9), "the fade-in is gone (the one tween)");
        }

        [Test]
        public void TheAmbienceFadesInFromMinus40DbOver1Point5SecondsOnTheEffectsBus()
        {
            audio.SetBus(Audio.SFX, 90);
            audio.PlayAmbience("match_ambience", -16.0);
            Assert.That(audio.AmbienceVolumeDb, Is.EqualTo(-40.0));
            audio.Tick(0.75);
            Assert.That(audio.AmbienceVolumeDb, Is.EqualTo(-28.0).Within(1e-9));
            audio.Tick(0.75);
            Assert.That(audio.AmbienceVolumeDb, Is.EqualTo(-16.0));
            Assert.That(audio.AmbiencePlayer.clip.channels, Is.EqualTo(1));
            Assert.That(audio.AmbiencePlayer.volume * Audio.UNITY_MONO_CENTRE, Is.EqualTo(Audio.DbToLinear(-16.0) * 0.9).Within(1e-6));
            audio.SetBus(Audio.SFX, 45);
            Assert.That(audio.AmbiencePlayer.volume * Audio.UNITY_MONO_CENTRE, Is.EqualTo(Audio.DbToLinear(-16.0) * 0.45).Within(1e-6));
            // A second play_ambience starts its own fade from -40 dB (the later tween wins).
            audio.PlayAmbience("match_ambience", -10.0);
            Assert.That(audio.AmbienceVolumeDb, Is.EqualTo(-40.0));
            audio.Tick(1.5);
            Assert.That(audio.AmbienceVolumeDb, Is.EqualTo(-10.0));
            audio.StopAmbience();
            Assert.That(audio.AmbiencePlayer.isPlaying, Is.False);
        }

        [Test]
        public void TheBusesAreGameGdApplySettings()
        {
            Assert.That(Audio.BusGainFor(100), Is.EqualTo(1.0).Within(1e-12));
            Assert.That(Audio.BusGainFor(90), Is.EqualTo(0.9).Within(1e-12));
            Assert.That(Audio.BusGainFor(45), Is.EqualTo(0.45).Within(1e-12));
            Assert.That(Audio.BusGainFor(0), Is.EqualTo(0.0), "muted");
            Assert.That(Audio.BusGainFor(0.1), Is.EqualTo(0.0), "0.001 and less: muted");
            Assert.That(Audio.BusGainFor(0.2), Is.EqualTo(0.002).Within(1e-12));
            Assert.That(Audio.BusGainFor(150), Is.EqualTo(1.0).Within(1e-12), "clamped");
            Assert.That(Audio.BusGainFor(-5), Is.EqualTo(0.0));
            Assert.That(Audio.BusGainFor(double.NaN), Is.EqualTo(0.001).Within(1e-12), "Godot's maxf(NaN, 0.001)");

            // A new install's settings (game.gd DEFAULT_SETTINGS: vol_music 45, vol_sfx 90, vol_voice 80).
            var settings = new GDict();
            foreach (var kv in GameState.DEFAULT_SETTINGS)
                settings[kv.Key] = kv.Value;
            audio.SetBus(Audio.MASTER, 30);
            audio.ApplySettings(settings);
            Assert.That(audio.BusGain(Audio.MASTER), Is.EqualTo(1.0).Within(1e-12), "no master volume since version 6");
            Assert.That(audio.BusGain(Audio.MUSIC), Is.EqualTo(0.45).Within(1e-12));
            Assert.That(audio.BusGain(Audio.SFX), Is.EqualTo(0.9).Within(1e-12));
            Assert.That(audio.BusGain(Audio.VOICE), Is.EqualTo(0.8).Within(1e-12));
            Assert.That(audio.BusGain("Nope"), Is.EqualTo(0.0));
            audio.SetBus("Nope", 10);                      // get_bus_index -1: nothing
            Assert.That(audio.BusGain(Audio.SFX), Is.EqualTo(0.9).Within(1e-12));

            // A setting that is not there leaves its bus; a float works as Godot's float(percent).
            var some = new GDict();
            some["vol_sfx"] = 12.5;
            audio.ApplySettings(some);
            Assert.That(audio.BusGain(Audio.SFX), Is.EqualTo(0.125).Within(1e-12));
            Assert.That(audio.BusGain(Audio.MUSIC), Is.EqualTo(0.45).Within(1e-12));

            // A sound playing follows its bus at once; the music its own.
            audio.ApplySettings(settings);
            audio.Play("ui_select", -4.0);
            var p = TheOnlyBusyPlayer();
            audio.PlayMusic("lobby_music", -4.0);
            audio.Tick(2.0);
            var sfx = new GDict();
            sfx["vol_sfx"] = 30L;
            sfx["vol_music"] = 0L;
            audio.ApplySettings(sfx);
            Assert.That(p.volume * Audio.UNITY_MONO_CENTRE, Is.EqualTo(Audio.DbToLinear(-4.0) * 0.3).Within(1e-6));
            Assert.That(audio.MusicPlayer.volume, Is.EqualTo(0f), "Music at 0: muted");
        }

        [Test]
        public void TheAppHearsThroughThisListenerUnlessASceneBringsOne()
        {
            SwitchOffTheScenesEarsAndCameras();
            var alone = Audio.CreateForTests();
            Audio second = null;
            try
            {
                Assert.That(alone.Ears3D, Is.Not.Null);
                Assert.That(alone.Ears3D.transform.parent, Is.SameAs(alone.transform), "it goes where the Audio goes");
                Assert.That(alone.Ears3D.GetComponent<AudioSource>(), Is.Null,
                    "on an object of its own: a filter that hears the mix (OnAudioFilterRead) can sit beside it");
                Assert.That(alone.Ears3D.enabled, Is.True, "no other listener: this one hears");
                alone.Ears3D.enabled = false;
                var scene = new GameObject("a scene's camera");
                made.Add(scene);
                scene.AddComponent<AudioListener>();
                second = Audio.CreateForTests();
                Assert.That(second.Ears3D.enabled, Is.False, "the scene has one: Unity warns at two");
            }
            finally
            {
                foreach (var a in new[] { alone, second })
                    if (a != null)
                    {
                        a.Shutdown();
                        UnityEngine.Object.DestroyImmediate(a.gameObject);
                    }
            }
        }
    }
}
