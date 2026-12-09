// The data lane's ILog (Core's contract): Godot's print / push_warning / push_error on Unity's log, which goes to
// logcat on a phone (tag "Unity"; the Godot game's tag was "godot").
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.App
{
    public sealed class Log : ILog
    {
        /// print(line): the line exactly as given ("[LoneWolf] ..." lines are read by tools), without a stack trace
        /// (Godot's print has none, and capturing one for every line costs frames).
        public void Print(string line) => Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line);

        /// push_warning(line): a warning, with Unity's stack trace (Godot's names the script line).
        public void Warn(string line) => Debug.LogWarning(line);

        /// push_error(line): an error, with Unity's stack trace.
        public void Error(string line) => Debug.LogError(line);
    }
}
