// uwarm's half inside the Editor that stays open (Tools/uwarm.py). uwarm copies this folder into ITS OWN project folder
// (Assets/WarmRunner), never into a worktree, a slot of uwrun or an APK: nothing of it ships.
//
// One request at a time, from Library/Warm/request.json: import and compile what changed, then run the asked-for tests in a
// domain loaded AFTER that compile, and answer in Library/Warm/status.json. How it knows: each request comes with a new
// WarmStamp.cs (its id as a constant), so every request compiles at least this assembly and reloads the domain exactly once
// (the first request of a new Editor finds its code loaded: the Editor started with it), and the tests start only in a domain
// whose WarmStamp.Id is the request's. No stale code, no static state of the run before. uwarm asks again only once it has the
// answer; when it never read one (its caller was killed) it starts a new Editor.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace WolfArena.Warm
{
    [InitializeOnLoad]
    static class WarmRunner
    {
        const string Dir = "Library/Warm";
        const string RequestFile = Dir + "/request.json";
        const string StatusFile = Dir + "/status.json";
        // what outlives a domain reload (SessionState), but not the Editor
        const string StepKey = "WolfArena.Warm.step", RequestKey = "WolfArena.Warm.request";
        const string ResultKey = "WolfArena.Warm.result", UsedKey = "WolfArena.Warm.used";
        const string Idle = "", Compile = "compile", Run = "run";
        const int QuietTicks = 50;     // updates in a row with nothing going on before the runner asks, or gives up

        [Serializable]
        sealed class Request
        {
            public string id = "", action = "", mode = "", xml = "";
            public string[] filters = Array.Empty<string>();
            public string[] env = Array.Empty<string>();   // NAME=value, for this request only
        }

        [Serializable]
        sealed class Status
        {
            public string id = "", state = "", error = "";
            public string[] messages = Array.Empty<string>();
            public int pid;
        }

        static readonly List<string> messages = new List<string>();   // the compile's, of this domain
        static Request request = new Request();
        static string step;
        static bool compiled;           // a compile ended in this domain since the request came
        static int quiet;
        static readonly double idleExitS = Seconds("UW_WARM_IDLE_S", 1200);

        static WarmRunner()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            step = SessionState.GetString(StepKey, Idle);
            if (step != Idle) request = JsonUtility.FromJson<Request>(SessionState.GetString(RequestKey, "{}"));
            CompilationPipeline.compilationStarted += _ => { messages.Clear(); compiled = false; };
            CompilationPipeline.assemblyCompilationFinished += Keep;
            CompilationPipeline.compilationFinished += _ => compiled = true;
            if (step == Run) Listen();          // (play mode reloaded the domain under the run: the framework resumes it)
            EditorApplication.update += Tick;
        }

        static double Seconds(string name, double otherwise) =>
            double.TryParse(Environment.GetEnvironmentVariable(name), out double s) && s > 0 ? s : otherwise;

        static void Keep(string assembly, CompilerMessage[] all)
        {
            foreach (CompilerMessage m in all)
                if (m.type == CompilerMessageType.Error && !messages.Contains(m.message)) messages.Add(m.message);
        }

        static void Tick()
        {
            try
            {
                if (step == Idle) TakeWhenAsked();
                else if (step == Compile) AfterCompile();
                else AfterRun();
                // (nothing else holds back the loop of an Editor in batch mode: open and idle it took a whole core)
                if (step == Idle) Thread.Sleep(100);
                else if (step == Compile) Thread.Sleep(5);
            }
            catch (Exception e)
            {
                End("broken", "the runner in the Editor broke: " + e);
            }
        }

        static void Go(string next)
        {
            step = next;
            quiet = 0;
            SessionState.SetString(StepKey, next);
        }

        // ---- a request comes ----------------------------------------------------------------------------------------

        static void TakeWhenAsked()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (!File.Exists(RequestFile))
            {
                if (!File.Exists(StatusFile)) Write("ready", "", null);     // (the Editor is up: uwarm waits for this)
                float used = SessionState.GetFloat(UsedKey, 0f);
                if (EditorApplication.timeSinceStartup - used > idleExitS) EditorApplication.Exit(0);
                return;
            }
            string text = File.ReadAllText(RequestFile);
            File.Delete(RequestFile);
            request = JsonUtility.FromJson<Request>(text);
            SessionState.SetString(RequestKey, text);
            SessionState.SetFloat(UsedKey, (float)EditorApplication.timeSinceStartup);
            SessionState.SetString(ResultKey, "");
            SetEnvironment(request.env);
            Write("compiling", "", null);
            // (as a fresh Editor starts: an untitled scene nobody changed, so the framework has nothing to save)
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            compiled = false;
            messages.Clear();
            Go(Compile);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        /// <summary>This request's LW_ and WA_ variables and no others (an earlier request's, or one a test left).</summary>
        static void SetEnvironment(string[] all)
        {
            var old = new List<string>();
            foreach (object name in Environment.GetEnvironmentVariables().Keys) old.Add((string)name);
            foreach (string name in old)
                if (name.StartsWith("LW_", StringComparison.Ordinal) || name.StartsWith("WA_", StringComparison.Ordinal))
                    Environment.SetEnvironmentVariable(name, null);
            foreach (string line in all)
            {
                int eq = line.IndexOf('=');
                if (eq > 0) Environment.SetEnvironmentVariable(line.Substring(0, eq), line.Substring(eq + 1));
            }
        }

        // ---- its code is compiled -----------------------------------------------------------------------------------

        static void AfterCompile()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { quiet = 0; return; }
            if (WarmStamp.Id == request.id)
            {
                // (it is loaded, and nothing of the project waits to be: a file that came later and does not compile would)
                if (EditorUtility.scriptCompilationFailed) End("compile", "the scripts do not compile");
                else if (request.action == "test") Begin();
                else End("done", "");
                return;
            }
            if (compiled && EditorUtility.scriptCompilationFailed) { End("compile", "the scripts do not compile"); return; }
            quiet++;
            if (quiet == QuietTicks) CompilationPipeline.RequestScriptCompilation();
            if (quiet > 10 * QuietTicks) End("broken", "the Editor never loaded the code of this request");
        }

        // ---- the tests run ------------------------------------------------------------------------------------------

        static void Begin()
        {
            Go(Run);
            Write("running", "", null);
            Listen();
            var filter = new Filter
            {
                testMode = request.mode == "playmode" ? TestMode.PlayMode : TestMode.EditMode,
                groupNames = request.filters,       // (as Unity's own -testFilter: names or regular expressions)
            };
            ScriptableObject.CreateInstance<TestRunnerApi>().Execute(new ExecutionSettings(filter));
        }

        static void Listen() => TestRunnerApi.RegisterTestCallback(new Results());

        sealed class Results : IErrorCallbacks
        {
            public void RunStarted(ITestAdaptor tests) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                if (step != Run || result == null) return;
                TestRunnerApi.SaveResultToFile(result, request.xml);
                SessionState.SetString(ResultKey, "saved");
            }

            public void OnError(string message)
            {
                if (step == Run) SessionState.SetString(ResultKey, "error " + message);
            }
        }

        static void AfterRun()
        {
            // (the framework still puts the scenes back, or play mode still ends)
            if (RunActive() || EditorApplication.isPlayingOrWillChangePlaymode) { quiet = 0; return; }
            string result = SessionState.GetString(ResultKey, "");
            if (result == "saved") End("done", "");
            else if (result.StartsWith("error ", StringComparison.Ordinal)) End("run", result.Substring(6));
            else if (++quiet > QuietTicks) End("run", "the test run ended without a result");
        }

        static readonly MethodInfo runActive =
            typeof(TestRunnerApi).GetMethod("IsRunActive", BindingFlags.NonPublic | BindingFlags.Static);

        static bool RunActive() => runActive != null && (bool)runActive.Invoke(null, null);

        // ---- the end ------------------------------------------------------------------------------------------------

        static void End(string state, string error)
        {
            SessionState.SetFloat(UsedKey, (float)EditorApplication.timeSinceStartup);
            Go(Idle);
            Write(state, error, state == "compile" ? messages.ToArray() : null);
        }

        static void Write(string state, string error, string[] lines)
        {
            Directory.CreateDirectory(Dir);
            var s = new Status
            {
                id = request.id, state = state, error = error, messages = lines ?? Array.Empty<string>(),
                pid = System.Diagnostics.Process.GetCurrentProcess().Id,
            };
            File.WriteAllText(StatusFile + ".new", JsonUtility.ToJson(s));
            if (File.Exists(StatusFile)) File.Replace(StatusFile + ".new", StatusFile, null);
            else File.Move(StatusFile + ".new", StatusFile);
        }
    }
}
