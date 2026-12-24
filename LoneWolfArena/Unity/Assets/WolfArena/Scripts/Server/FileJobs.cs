// Not in Godot (Tools/ported_from/unity_only.txt). Assembly WolfArena.Server (engine-free): the files a match writes while
// it plays, written beside the picture: the seat's time every few seconds (MatchResume.Touch) and the running marker every
// minute (DiagLog). A phone's storage can hold a write up for longer than a picture may take; written by the game's own
// thread, each of them made the fight stand still for a moment.
//   ADD    gives a job to the one worker and comes back at once. The jobs run one after the other, in the order they were
//          given, never two at once: each reads, changes and writes its file under the same names.
//   WAIT   comes back once every job given before is done, however long that takes. Whoever reads, writes or deletes one of
//          these files himself waits first (MatchResume: Save, Note, Load, Offer, Clear; DiagLog: the start, another scene,
//          a pause, the end, DELETE MY DATA), and a match that goes to the background waits too: Android may close the app
//          there. The one who waits does the jobs still in the line himself: he waits for no thread to come free, only for
//          the job that runs now.
//   A JOB  is given what it writes (the time, the lines, the names) and asks nothing of the engine nor of what the game
//          changes meanwhile. One that fails leaves its file as it was, and the next one runs.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WolfArena.Server
{
    /// <summary>Files written beside the picture, one after the other (see the file's head).</summary>
    public static class FileJobs
    {
        /// <summary>True: a job runs inside Add, on the thread that gives it, as if there were no worker (tests that read the
        /// file right after).</summary>
        public static bool AtOnce;

        static readonly object gate = new object();
        static readonly Queue<Func<bool>> line = new Queue<Func<bool>>();
        static readonly Action WorkFn = Work;
        static bool worker;             // one is on its way or at work
        static bool busy;               // a job runs now ...
        static int on;                  // ... on this thread

        /// <summary>The job done beside the picture, after those given before it. True: it was given (AtOnce: what the job
        /// itself said).</summary>
        public static bool Add(Func<bool> job)
        {
            if (job == null)
                return false;
            if (AtOnce)
                return Now(job);
            lock (gate)
            {
                line.Enqueue(job);
                if (worker)
                    return true;
                worker = true;
            }
            Task.Run(WorkFn);
            return true;
        }

        /// <summary>Every job given so far is done when this comes back. (Called by a job itself it does nothing: a job
        /// never waits for itself.)</summary>
        public static void Wait()
        {
            while (One(false))
            {
            }
        }

        static bool Now(Func<bool> job)
        {
            Wait();
            try
            {
                return job();
            }
            catch (Exception)
            {
                return false;
            }
        }

        static void Work()
        {
            while (One(true))
            {
            }
        }

        // The next job of the line done on this thread, once the one that runs now has ended. False: none was left (the
        // worker goes home, under the lock: a job added after it finds no worker and calls a new one).
        static bool One(bool isWorker)
        {
            int me = Environment.CurrentManagedThreadId;
            Func<bool> job;
            lock (gate)
            {
                if (busy && on == me)
                    return false;
                while (busy)
                    Monitor.Wait(gate);
                if (line.Count == 0)
                {
                    if (isWorker)
                        worker = false;
                    return false;
                }
                job = line.Dequeue();
                busy = true;
                on = me;
            }
            try
            {
                job();
            }
            catch (Exception)
            {
                // (its file stays as it was; the next job runs)
            }
            finally
            {
                lock (gate)
                {
                    busy = false;
                    Monitor.PulseAll(gate);
                }
            }
            return true;
        }
    }
}
