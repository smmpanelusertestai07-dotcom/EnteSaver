// An ILog that keeps what it is given, for tests: print lines, and the warnings and errors in the order they
// came (what a Godot Logger's _log_error sees, the "log" of the goldens).
using System.Collections.Generic;

namespace WolfArena.Core.Tests
{
    public sealed class RecordingLog : ILog
    {
        public readonly List<string> Printed = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public readonly List<string> Errors = new List<string>();
        /// Warnings and errors together, in order.
        public readonly List<string> Problems = new List<string>();

        public void Print(string line) => Printed.Add(line);

        public void Warn(string line)
        {
            Warnings.Add(line);
            Problems.Add(line);
        }

        public void Error(string line)
        {
            Errors.Add(line);
            Problems.Add(line);
        }

        /// The warnings and errors since the last call (and forgets them all).
        public List<string> TakeProblems()
        {
            var taken = new List<string>(Problems);
            Clear();
            return taken;
        }

        public void Clear()
        {
            Printed.Clear();
            Warnings.Clear();
            Errors.Clear();
            Problems.Clear();
        }
    }
}
