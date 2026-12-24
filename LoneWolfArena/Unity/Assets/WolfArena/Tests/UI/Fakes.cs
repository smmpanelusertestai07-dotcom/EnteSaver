using System;
using System.Collections.Generic;
using System.Text;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>The OS calls a screen makes (IPlatform): the screen's refresh rate (-1: not known, as a headless
    /// Godot says), whether this is a phone (OS.has_feature("mobile")), and the buzzes asked for, in ms.</summary>
    sealed class FakePlatform : IPlatform
    {
        public float RefreshRate = -1f;
        public bool Mobile;
        public readonly List<int> Buzzes = new List<int>();

        public string OsName => Mobile ? "Android" : "Linux";
        public string UniqueId => "";
        public string Model => "";
        public bool HasFeature(string tag) => Mobile && string.Equals(tag, "mobile", StringComparison.Ordinal);
        public void Vibrate(int ms) => Buzzes.Add(ms);
        public int VirtualKeyboardHeight => 0;
        public string Clipboard = "";        // what ClipboardSet put there last
        public string ClipboardGet() => Clipboard;
        public void ClipboardSet(string text) => Clipboard = text;
        public readonly List<string> Opened = new List<string>();      // the pages opened outside the game
        public void OpenUrl(string url) => Opened.Add(url);
        public float ScreenRefreshRate => RefreshRate;
        public float[] SafeAreaInsets => new float[4];
        public bool MicGranted => false;
        public void RequestMic(Action<bool> done) => done?.Invoke(false);
        public string SigningCheck(IList<byte[]> acceptedCertSha256) => "unknown (not Android)";
        public string ArchitectureName => "x86_64";
        public bool PerAppIds() => false;
    }

    /// <summary>autoload/audio.gd as the kit sees it: the sounds played and the music started, in order.</summary>
    sealed class FakeAudio : IAudio
    {
        public readonly List<(string name, double volumeDb)> Played = new List<(string, double)>();
        public readonly List<(string name, double volumeDb)> Music = new List<(string, double)>();

        public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) => Played.Add((soundName, volumeDb));
        public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) { }
        public void PlayMusic(string soundName, double volumeDb = -3.0) => Music.Add((soundName, volumeDb));
        public void StopMusic() { }
        public readonly List<double> Ducks = new List<double>();
        public void DuckMusic(double db) => Ducks.Add(db);
        public void PlayAmbience(string soundName, double volumeDb = -10.0) { }
        public void StopAmbience() { }
    }

    /// <summary>game.gd's goto_* as a screen sees them (ISceneFlow): the calls, in order.</summary>
    sealed class FakeSceneFlow : ISceneFlow
    {
        public readonly List<string> Calls = new List<string>();

        public int Count(string call)
        {
            int n = 0;
            foreach (var c in Calls)
                if (string.Equals(c, call, System.StringComparison.Ordinal))
                    n++;
            return n;
        }

        public void GotoLogin() => Calls.Add("goto_login");
        public void GotoLobby() => Calls.Add("goto_lobby");
        public void GotoArena() => Calls.Add("goto_arena");
        public void GotoHudEditor() => Calls.Add("goto_hud_editor");
        public string Current => SceneNames.Loading;
    }

    /// <summary>The log's lines (print, push_warning, push_error), in order.</summary>
    sealed class FakeLog : ILog
    {
        public readonly List<string> Lines = new List<string>();

        public void Print(string line) => Lines.Add(line);
        public void Warn(string line) => Lines.Add("WARNING: " + line);
        public void Error(string line) => Lines.Add("ERROR: " + line);
    }

    /// <summary>Time.get_ticks_msec and Time.get_ticks_usec under the test's control (Ms: the clock in whole
    /// milliseconds; Us: in microseconds).</summary>
    sealed class FakeClock : IClock
    {
        public long Us;

        public long Ms
        {
            get => Us / 1000;
            set => Us = value * 1000;
        }

        public long TicksMs => Us / 1000;
        public long TicksUs => Us;
        public double UnixTime => 1.7e9 + Us / 1000000.0;
        public long UnixMs => 1700000000000L + Us / 1000;
    }

    /// <summary>user:// in memory (FileAccess as GameState and Cloud use it: a write replaces the file, a rename
    /// replaces its target).</summary>
    sealed class FakeFiles : IFileStore
    {
        public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        public string Root => "memory";
        public string Abs(string userPath) => userPath;
        public bool Exists(string userPath) => Files.ContainsKey(userPath);
        public string ReadText(string userPath) => Files.TryGetValue(userPath, out var b) ? Encoding.UTF8.GetString(b) : null;
        public byte[] ReadBytes(string userPath) => Files.TryGetValue(userPath, out var b) ? (byte[])b.Clone() : null;
        public bool WriteText(string userPath, string text) => WriteBytes(userPath, Encoding.UTF8.GetBytes(text));

        public bool WriteBytes(string userPath, byte[] data)
        {
            Files[userPath] = (byte[])data.Clone();
            return true;
        }

        public bool Rename(string fromUserPath, string toUserPath)
        {
            if (!Files.TryGetValue(fromUserPath, out var b))
                return false;
            Files.Remove(fromUserPath);
            Files[toUserPath] = b;
            return true;
        }

        public bool Remove(string userPath) => Files.Remove(userPath);

        public string[] List(string userDirPath)
        {
            string dir = userDirPath.EndsWith("/", StringComparison.Ordinal) ? userDirPath : userDirPath + "/";
            var names = new List<string>();
            foreach (var path in Files.Keys)
                if (path.StartsWith(dir, StringComparison.Ordinal) && path.IndexOf('/', dir.Length) < 0)
                    names.Add(path.Substring(dir.Length));
            names.Sort(StringComparer.Ordinal);
            return names.ToArray();
        }
    }
}
