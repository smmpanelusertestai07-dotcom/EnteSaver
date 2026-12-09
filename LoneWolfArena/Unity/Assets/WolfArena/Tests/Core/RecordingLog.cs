// The shared ILog fake for every lane's tests: what the code under test printed, warned and reported as errors,
// each kind in its own list and all of them in order. Problems (warnings and errors, in order) is what a Godot
// Logger's _log_error sees, the "log" of the goldens; Lines is every line in order as "print: ...",
// "warn: ..." and "error: ..." (the form the lanes' own logs used).
using System;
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
        /// Every line in order: "print: <line>", "warn: <line>", "error: <line>".
        public readonly List<string> Lines = new List<string>();

        public void Print(string line)
        {
            Printed.Add(line);
            Lines.Add("print: " + line);
        }

        public void Warn(string line)
        {
            Warnings.Add(line);
            Problems.Add(line);
            Lines.Add("warn: " + line);
        }

        public void Error(string line)
        {
            Errors.Add(line);
            Problems.Add(line);
            Lines.Add("error: " + line);
        }

        /// The lines (of Lines) whose text after "print: " / "warn: " / "error: " starts with `start`.
        public List<string> Starting(string start)
        {
            var found = new List<string>();
            foreach (string l in Lines)
            {
                if (l.Substring(l.IndexOf(": ", StringComparison.Ordinal) + 2).StartsWith(start, StringComparison.Ordinal)) found.Add(l);
            }
            return found;
        }

        /// How many lines (of Lines) are exactly `line` ("print: ..." and so on).
        public int Count(string line)
        {
            int n = 0;
            foreach (string l in Lines)
            {
                if (string.Equals(l, line, StringComparison.Ordinal)) n++;
            }
            return n;
        }

        /// The warnings and errors since the last call (and forgets everything kept).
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
            Lines.Clear();
        }
    }
}
