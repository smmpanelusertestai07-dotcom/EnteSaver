// Data lane, tests only: the services the save code uses (IClock, ILog, IPlatform), set by hand. The foundation
// lane ships shared fakes in Core's test assembly; the Save tests keep these small ones so they need nothing but
// the Save assembly and the contracts.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Save.Tests
{
    /// Time.get_ticks_usec / get_unix_time_from_system as the test sets them.
    internal sealed class FakeClock : IClock
    {
        public long TicksUs { get; set; }
        public double UnixTime { get; set; }
        public long TicksMs => TicksUs / 1000;
        public long UnixMs => (long)(UnixTime * 1000.0);

        /// Both clocks move: the game clock by gameS seconds, the wall clock by wallS seconds.
        public void Advance(double gameS, double wallS)
        {
            TicksUs += (long)Math.Round(gameS * 1e6);
            UnixTime += wallS;
        }
    }

    /// print / push_warning / push_error, kept in order as "print: ...", "warn: ...", "error: ...".
    internal sealed class RecordingLog : ILog
    {
        public readonly List<string> Lines = new List<string>();
        public void Print(string line) => Lines.Add("print: " + line);
        public void Warn(string line) => Lines.Add("warn: " + line);
        public void Error(string line) => Lines.Add("error: " + line);
    }

    /// An OS as the test describes it; SigningCheck answers SigningAnswer and keeps what it was asked.
    internal sealed class FakePlatform : IPlatform
    {
        public string OsName { get; set; } = "Linux";
        public readonly HashSet<string> Features = new HashSet<string>(StringComparer.Ordinal);
        public string SigningAnswer = "ok";
        public readonly List<IList<byte[]>> SigningAsked = new List<IList<byte[]>>();

        public string UniqueId => "test-device-0001";
        public string Model => "test phone";
        public bool HasFeature(string tag) => Features.Contains(tag);
        public void Vibrate(int ms) { }
        public int VirtualKeyboardHeight => 0;
        public string ClipboardGet() => "";
        public void ClipboardSet(string text) { }
        public void OpenUrl(string url) { }
        public float ScreenRefreshRate => 60f;
        public float[] SafeAreaInsets => new float[4];
        public bool MicGranted => false;
        public void RequestMic(Action<bool> done) => done?.Invoke(false);
        public string ArchitectureName => "arm64";
        public bool PerAppIds() => false;

        public string SigningCheck(IList<byte[]> acceptedCertSha256)
        {
            SigningAsked.Add(acceptedCertSha256);
            return SigningAnswer;
        }
    }
}
