using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.App
{
    /// <summary>
    /// The watch over long pictures (frames) of a test build, on the test plate's object (DebugOverlay.Build), so never in a
    /// release build: every picture that took longer than 50 ms outside of loading gets one line in the log, SLOWFRAME with
    /// its ms, what of it the processor and the graphics chip worked, how long the phone had no core free for the game's thread
    /// (CoreWait), whether garbage was collected, the match's phase, the seconds since the round's fight began, the scene, and
    /// what else happened in that picture (FrameMarks: a question to Android, a file loaded for the first time, a bot's new way,
    /// ...). At most SlowFrameRules.MOST_LINES a match, and two lines at its end: how many pictures there were and how often each
    /// of these things happened at all, and how much memory the app has now (PhoneFacts). It looks once a picture,
    /// at its very start (InputPhase: before the physics steps, which already belong to the new picture), and measures from look
    /// to look, by its own clock: so a picture's ms and its marks belong together (deltaTime may follow the screen, which shows
    /// a hang a picture later). It allocates nothing unless a picture has hung.
    /// </summary>
    public sealed class SlowFrames : MonoBehaviour
    {
        /// <summary>A scene's first moment, and the app's when it comes back, are loading: nothing is told then (s).</summary>
        public const float QUIET_S = 1f;

        static readonly string[] PHASES = { "PREP", "FIGHT", "END", "BREAK" };     // (ArenaPhase's order)

        /// <summary>Where a line goes: the log, without the stack trace, which would make a long picture of its own. Tests put
        /// their own in.</summary>
        public static Action<string> Say = line => Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line);

        readonly SlowFrameRules rules = new SlowFrameRules();
        Action onPicture;
        CoreWait cores;
        int garbage;
        double noCore;          // the CoreWait's ms when it looked last
        double looked;          // when that was (Time.realtimeSinceStartup, as quietUntil)
        double quietUntil;
        string scene = "";
        bool boot;              // LOADING, or the app's first scene: nothing but loading
        IArenaView arena;       // the match on the screen, looked for when a picture has hung

        void OnEnable()
        {
            onPicture ??= Look;
            garbage = GC.CollectionCount(0);
            looked = Time.realtimeSinceStartupAsDouble;
            if (!Application.isPlaying)
                return;
            cores = new CoreWait();
            noCore = cores.Ms();
            InputPhase.Add(onPicture);
            SceneManager.activeSceneChanged += OnScene;
            Enter(SceneManager.GetActiveScene().name);
        }

        void OnDisable()
        {
            InputPhase.Remove(onPicture);
            SceneManager.activeSceneChanged -= OnScene;
            cores?.Dispose();
        }

        void OnScene(Scene from, Scene to) => Enter(to.name);

        void Enter(string name)
        {
            string sum = DebugOverlay.IsMatchScene(scene) ? rules.Sum(scene) : null;
            if (sum != null)
            {
                Tell(sum);
                Tell(SlowFrameRules.Memory(scene, PhoneFacts.Ask(-1, 0)));      // (the match is over: Android may take its time)
            }
            scene = name ?? "";
            boot = scene == SceneNames.Bootstrap || scene == SceneNames.Loading;
            arena = null;
            rules.Begin();
            Quiet();
        }

        void Quiet() => quietUntil = Time.realtimeSinceStartupAsDouble + QUIET_S;

        void OnApplicationPause(bool paused) => Quiet();

        void Look()
        {
            double at = Time.realtimeSinceStartupAsDouble;
            double ms = (at - looked) * 1000.0;
            looked = at;
            FrameTimes.Read();
            int now = GC.CollectionCount(0);
            int collected = now - garbage;
            garbage = now;
            double before = noCore;
            noCore = cores.Ms();
            Picture(ms, FrameMarks.Take(), collected, boot || at < quietUntil, noCore - before);
        }

        /// <summary>The picture before this one, of `ms`, with its `marks` and collections of garbage (`loading`: not told), the
        /// game's thread `without` a core for so many ms of it; then the answers about older ones (FrameTimes).</summary>
        public void Picture(double ms, int marks, int collected, bool loading, double without = 0.0)
        {
            Tell(rules.Step());
            if (!loading)
                rules.Count(ms, marks);
            if (SlowFrameRules.Told(ms, loading))
            {
                IArenaView a = Match();
                int phase = a != null ? (int)a.Phase : 0;
                Tell(rules.Long(ms, marks, collected, phase >= 0 && phase < PHASES.Length ? PHASES[phase] : "",
                    a != null ? a.Elapsed : -1.0, scene, without));
            }
            for (int i = 0; i < FrameTimes.Count; i++)
            {
                ref readonly FrameTimes.Parts p = ref FrameTimes.At(i);
                Tell(rules.Parts(p.Total, p.Main, p.Draw, p.Gpu, p.Wait));
            }
        }

        static void Tell(string line)
        {
            if (line != null)
                Say(line);
        }

        // The match of this scene: an offline or a phone-to-phone one's Arena, or the match server's.
        IArenaView Match()
        {
            if (!DebugOverlay.IsMatchScene(scene))
                return null;
            if (arena == null || (arena is UnityEngine.Object o && o == null))
            {
                arena = NetarenaHooks.Net != null ? NetarenaHooks.Net.Arena : null;
                if (arena == null)
                {
                    Arena found = FindFirstObjectByType<Arena>();
                    arena = found != null ? found : null;
                }
            }
            return arena;
        }
    }

    /// <summary>
    /// How long the thread that makes it has been ready to work while the phone had no core free for it: the kernel counts it
    /// for every thread and tells it in a file (its own paper: scheduler/sched-stats). The file is opened once and stays open,
    /// so reading it once a picture allocates nothing.
    /// </summary>
    public sealed class CoreWait : IDisposable
    {
        /// <summary>The kernel's file about the thread that opens it. Tests put theirs in.</summary>
        public static string KernelFile = "/proc/thread-self/schedstat";

        readonly byte[] line = new byte[64];
        FileStream file;
        double last;

        public CoreWait()
        {
            try
            {
                file = File.Open(KernelFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);     // (only read)
            }
            catch (Exception)
            {
                // (this phone's kernel does not tell it)
            }
        }

        /// <summary>The ms so far; always the same where the phone does not tell them (any more).</summary>
        public double Ms()
        {
            if (file == null)
                return last;
            double ms = -1.0;
            try
            {
                file.Seek(0, SeekOrigin.Begin);
                ms = SlowFrameRules.NoCore(line, file.Read(line, 0, line.Length));
            }
            catch (Exception)
            {
                // (as if there were none)
            }
            if (ms >= 0.0)
                last = ms;
            else
                Dispose();
            return last;
        }

        public void Dispose()
        {
            file?.Dispose();
            file = null;
        }
    }
}
