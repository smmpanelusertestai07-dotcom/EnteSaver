using System;
using System.Collections;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Networking;
using WolfArena.Server;

namespace WolfArena.Net
{
    /// <summary>What one GET /v1/status came back with, and the line a screen shows for it.</summary>
    public readonly struct StatusResult
    {
        public readonly bool Ok;
        public readonly long Code;       // the HTTP status; 0 when nothing answered (no network, no name, the time limit)
        public readonly long LatencyMs;  // from sending until the whole answer was in
        public readonly string Error;    // the server's "err", or the transport's error when nothing answered

        public StatusResult(bool ok, long code, long latencyMs, string error)
        {
            Ok = ok;
            Code = code;
            LatencyMs = latencyMs;
            Error = error ?? "";
        }

        /// <summary>"server OK 123 ms", or what went wrong.</summary>
        public string Line
        {
            get
            {
                if (Ok)
                    return "server OK " + LatencyMs + " ms";
                if (Code == 0)
                    return "server not reachable" + (Error != "" ? ": " + Error : "");
                return "server error: HTTP " + Code + (Error != "" ? " " + Error : "");
            }
        }

        [Serializable]
        class Answer
        {
            public bool ok;
            public string err;
        }

        /// <summary>
        /// The answer read as server_api.gd _on_reply reads it: ok only for HTTP 200 with "ok": true;
        /// the server's "err" otherwise. code 0: nothing answered (transportError says why).
        /// </summary>
        public static StatusResult From(long code, string body, string transportError, long latencyMs)
        {
            if (code == 0)
                return new StatusResult(false, 0, latencyMs, transportError);
            Answer answer = null;
            if (!string.IsNullOrEmpty(body))
            {
                try
                {
                    answer = JsonUtility.FromJson<Answer>(body);
                }
                catch (ArgumentException)
                {
                    answer = null;   // not JSON: an error page from something in between
                }
            }
            bool ok = code == 200 && answer != null && answer.ok;
            string err = answer != null && !string.IsNullOrEmpty(answer.err) ? answer.err : "";
            if (!ok && err == "" && code == 200)
                err = "(answer not understood)";
            return new StatusResult(ok, code, latencyMs, err);
        }
    }

    /// <summary>
    /// One read-only GET /v1/status to the game's server (unsigned, as server_api.gd fetch_config sends
    /// it), timed from sending until the whole answer was in.
    /// </summary>
    public static class StatusProbe
    {
        /// <summary>
        /// What it asks: the server ServerApi talks to (ServerApi.BaseUrl()), so the live one only in a player build;
        /// in the Editor LW_SERVER_URL's, and without one ServerConfig.DeadUrl, where nothing listens ("server not
        /// reachable"): an Editor run never asks the live server by accident.
        /// </summary>
        public static string Url() => ServerApi.BaseUrl() + ServerConfig.StatusPath;

        public static IEnumerator Run(Action<StatusResult> done)
        {
            string url = Url();
            if (!ServerConfig.MayOpen(url))
            {
                // (a test-world build without its world asks nobody: TestWorldBuild)
                done?.Invoke(StatusResult.From(0, "", "no test world", 0));
                yield break;
            }
            var watch = Stopwatch.StartNew();
            using (var request = UnityWebRequest.Get(url))
            {
                if (!ServerConfig.MayRedirect)
                    request.redirectLimit = 0;
                request.timeout = (int)Math.Ceiling(ServerConfig.HttpTimeoutS);
                yield return request.SendWebRequest();
                watch.Stop();
                bool answered = request.result == UnityWebRequest.Result.Success
                    || request.result == UnityWebRequest.Result.ProtocolError;
                long code = answered ? request.responseCode : 0;
                string body = answered && request.downloadHandler != null ? request.downloadHandler.text : "";
                done?.Invoke(StatusResult.From(code, body, request.error, watch.ElapsedMilliseconds));
            }
        }
    }
}
