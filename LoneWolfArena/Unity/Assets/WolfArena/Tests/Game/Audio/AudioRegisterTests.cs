// Data lane (STEP 2e): AppRoot's RegisterAudio (Godot's autoload Audio, after Guard, Game and Server): Audio.Register
// makes the app's one Audio the IAudio service, its buses the settings the data step loaded (game.gd _ready's
// apply_settings set Godot's buses before the Audio autoload was made). EditMode; the app's start in PlayMode:
// Tests/App/AppRootDataStepsTests.
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Game.Tests
{
    public class AudioRegisterTests
    {
        [SetUp]
        public void Prepare()
        {
            Services.Reset();
            Audio.ResetForTests();
        }

        [TearDown]
        public void Forget()
        {
            Audio.ResetForTests();
            Services.Reset();
        }

        [Test]
        public void TheAppsOneAudioIsTheAudioService()
        {
            Audio audio = Audio.Register();
            Assert.That(audio, Is.Not.Null);
            Assert.That(Services.Get<IAudio>(), Is.SameAs(audio));
            Assert.That(Services.Get<Audio>(), Is.SameAs(audio), "as itself too: the relay lane's voice reads BusGain(\"Voice\")");
            Assert.That(Audio.Ensure(), Is.SameAs(audio));
            Assert.That(Audio.Register(), Is.SameAs(audio), "made once");
            Assert.That(audio.Players.Count, Is.EqualTo(Audio.PLAYERS), "audio.gd _ready's players");
            foreach (string bus in new[] { Audio.MASTER, Audio.MUSIC, Audio.SFX, Audio.VOICE })
                Assert.That(audio.BusGain(bus), Is.EqualTo(1.0), bus + ": no settings loaded, Godot's buses at 0 dB");
        }

        [Test]
        public void ItsBusesAreTheSettingsTheDataStepLoaded()
        {
            var game = new GameState(new NoFiles(), null, null, null);
            game.Settings["vol_music"] = 40L;
            game.Settings["vol_sfx"] = 0L;
            game.Settings["vol_voice"] = 12L;
            Services.Register(game);

            Audio audio = Audio.Register();

            Assert.That(audio.BusGain(Audio.MASTER), Is.EqualTo(1.0), "Master at 100");
            Assert.That(audio.BusGain(Audio.MUSIC), Is.EqualTo(Audio.BusGainFor(40)).Within(1e-12));
            Assert.That(audio.BusGain(Audio.SFX), Is.EqualTo(0.0), "vol_sfx 0: muted");
            Assert.That(audio.BusGain(Audio.VOICE), Is.EqualTo(Audio.BusGainFor(12)).Within(1e-12));
        }

        [Test]
        public void ResetForTestsRemovesTheAppsAudioAtOnce()
        {
            Audio audio = Audio.Register();
            GameObject made = audio.gameObject;
            Audio.ResetForTests();
            Assert.That(made == null, "destroyed at once");
            Assert.That(Audio.Ensure(), Is.Not.SameAs(audio), "the next Ensure makes a new one");
        }

        /// A files folder with nothing in it that takes nothing (the settings here are set, not read).
        sealed class NoFiles : IFileStore
        {
            public string Root => "none";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => new string[0];
        }
    }
}
