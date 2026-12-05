using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>autoload/audio.gd as the kit sees it: the sounds played, in order.</summary>
    sealed class FakeAudio : IAudio
    {
        public readonly List<(string name, double volumeDb)> Played = new List<(string, double)>();

        public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) => Played.Add((soundName, volumeDb));
        public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) { }
        public void PlayMusic(string soundName, double volumeDb = -3.0) { }
        public void StopMusic() { }
        public void DuckMusic(double db) { }
        public void PlayAmbience(string soundName, double volumeDb = -10.0) { }
        public void StopAmbience() { }
    }

    /// <summary>Time.get_ticks_msec under the test's control.</summary>
    sealed class FakeClock : IClock
    {
        public long Ms;

        public long TicksMs => Ms;
        public long TicksUs => Ms * 1000;
        public double UnixTime => 1.7e9 + Ms / 1000.0;
        public long UnixMs => 1700000000000L + Ms;
    }
}
