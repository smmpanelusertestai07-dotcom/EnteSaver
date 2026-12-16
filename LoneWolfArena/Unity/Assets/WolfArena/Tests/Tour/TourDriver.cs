// The qa lane (STEP 1): how a tour's coroutines run under the harness with GDScript's await (scripts/autotest.gd,
// pin f469903: `var result = await runner.call("run", self)`). Engine-free: Unity compiles it into
// WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests.
//
// A tour's Run(at) and its helpers are C# iterators. What they yield:
// - another IEnumerator: `await helper()`: it runs at once, in the same frame, up to its first wait, and its caller
//   goes on when it has ended (a stack of coroutines, as GDScript's awaits);
// - a TourResult (ScriptTour.Gave(value)): `return value`: the coroutine ends there, Run()'s value is what the run gave;
// - anything else (null: a frame, as `await get_tree().process_frame`; WaitForFixedUpdate: a physics frame; an
//   AsyncOperation...): passed up to Unity, which resumes the stack when it is done.
// An exception out of a coroutine stops that coroutine where it came (GDScript stops a function at its SCRIPT ERROR)
// and its caller goes on, as a GDScript caller goes on after the await of a function that stopped. Each is reported
// as a SCRIPT ERROR line (AutoTour's log listener counts it). An exception out of Run() itself stops the run: Run()
// did not reach its end (StoppedAt, the line of Run() it came out of). One difference from GDScript: an exception in a
// plain (not awaited) C# method also leaves every caller up to the coroutine that called it, where a GDScript error
// stops only the function it is in; such a run is stricter (stopped, where Godot's would have gone on).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;

namespace WolfArena.Tour.Tests
{
    /// <summary>What a coroutine of a tour yields to end with a value (ScriptTour.Gave): GDScript's `return value`.</summary>
    public sealed class TourResult
    {
        public readonly object Value;

        public TourResult(object value)
        {
            Value = value;
        }
    }

    public sealed class TourDriver
    {
        readonly List<IEnumerator> stack = new List<IEnumerator>();
        readonly Action<string> report;
        readonly Func<bool> stopWanted;

        /// <summary>
        /// `run`: the tour's Run(at). `report`: where a SCRIPT ERROR's text goes (AutoTour: the Unity log as an error,
        /// which its listener counts; tests: a ScriptErrors through FromLog). `stopWanted`: true once the run must end
        /// where it is (get_tree().quit(): the process ends at the end of that frame).
        /// </summary>
        public TourDriver(IEnumerator run, Action<string> report, Func<bool> stopWanted = null)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            stack.Add(run);
            this.report = report ?? (_ => { });
            this.stopWanted = stopWanted;
        }

        /// <summary>The run is over: Run() ended, stopped, or the run was told to stop.</summary>
        public bool Finished { get; private set; }

        /// <summary>Run() reached its end (it gave a value, or ran off its end: null).</summary>
        public bool ReachedEnd { get; private set; }

        /// <summary>What Run() gave (ScriptTour.Gave); null when it ran off its end, stopped, or the run was stopped.</summary>
        public object Result { get; private set; }

        /// <summary>The line of Run() an exception stopped it at (at least 1), 0 when none did.</summary>
        public int StoppedAt { get; private set; }

        /// <summary>The run was told to stop (stopWanted) before Run() ended.</summary>
        public bool Interrupted { get; private set; }

        /// <summary>How many coroutines are running now (Run() and the helpers it awaits).</summary>
        public int Depth => stack.Count;

        /// <summary>The coroutine for Unity (a [UnityTest] or a coroutine of the harness yields it).</summary>
        public IEnumerator Drive()
        {
            while (stack.Count > 0)
            {
                if (stopWanted != null && stopWanted())
                {
                    Interrupted = true;
                    while (stack.Count > 0)
                        Dispose(Pop());
                    break;
                }
                if (Step(out object yielded))
                    yield return yielded;
            }
            Finished = true;
        }

        /// <summary>Runs the top coroutine on: true with what it yields for Unity, false when it ended, stopped, or
        /// awaits another (which runs next, in the same frame).</summary>
        bool Step(out object yielded)
        {
            yielded = null;
            IEnumerator top = stack[stack.Count - 1];
            bool more;
            try
            {
                more = top.MoveNext();
            }
            catch (Exception e)
            {
                Stopped(top, e);
                return false;
            }
            if (!more)
            {
                Ended(top, null);
                return false;
            }
            object current = top.Current;
            if (current is TourResult result)
            {
                Ended(top, result.Value);
                return false;
            }
            if (current is IEnumerator awaited)
            {
                stack.Add(awaited);
                return false;
            }
            yielded = current;
            return true;
        }

        void Ended(IEnumerator top, object value)
        {
            Pop();
            Dispose(top);
            if (stack.Count == 0)
            {
                ReachedEnd = true;
                Result = value;
            }
        }

        void Stopped(IEnumerator top, Exception e)
        {
            Pop();
            Dispose(top);
            Where(e, top, out string function, out string file, out int line, out int topLine);
            report(AutoTour.ScriptErrorText(e.GetType().Name + ": " + e.Message, function, file, line)
                + "\n" + e.StackTrace);
            if (stack.Count == 0)
                StoppedAt = Math.Max(topLine, 1);
        }

        IEnumerator Pop()
        {
            IEnumerator top = stack[stack.Count - 1];
            stack.RemoveAt(stack.Count - 1);
            return top;
        }

        static void Dispose(IEnumerator e)
        {
            // (a coroutine that ends early runs its finally blocks, as a foreach would)
            try
            {
                (e as IDisposable)?.Dispose();
            }
            catch (Exception)
            {
                // its own error at its end changes nothing of the run's
            }
        }

        /// <summary>
        /// Where `e` came from: the innermost frame of its stack trace that has a file (as Godot names a SCRIPT ERROR's
        /// function and line), and the line of `coroutine`'s own code it left (the frame of its MoveNext; without
        /// one, the innermost line).
        /// </summary>
        static void Where(Exception e, IEnumerator coroutine, out string function, out string file, out int line, out int coroutineLine)
        {
            function = AutoTour.GodotFunction(coroutine.GetType().Name);
            file = "";
            line = 0;
            coroutineLine = 0;
            bool found = false;
            StackFrame[] frames = new StackTrace(e, true).GetFrames() ?? new StackFrame[0];
            foreach (StackFrame frame in frames)
            {
                string f = frame.GetFileName();
                if (string.IsNullOrEmpty(f))
                    continue;
                var method = frame.GetMethod();
                if (!found)
                {
                    found = true;
                    function = AutoTour.GodotFunction(MethodName(method));
                    file = AutoTour.ProjectFile(f);
                    line = frame.GetFileLineNumber();
                }
                if (method != null && method.DeclaringType == coroutine.GetType())
                {
                    coroutineLine = frame.GetFileLineNumber();
                    break;
                }
            }
            if (coroutineLine == 0)
                coroutineLine = line;
        }

        static string MethodName(System.Reflection.MethodBase method)
        {
            if (method == null)
                return "";
            Type type = method.DeclaringType;
            return type == null ? method.Name : type.FullName + "." + method.Name;
        }
    }
}
