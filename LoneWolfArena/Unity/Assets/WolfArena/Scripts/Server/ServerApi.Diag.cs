// Not in Godot (Tools/ported_from/unity_only.txt): the Unity game's crash reports. One report goes to wa-diag's POST
// /v1/diag (ServerConfig.DiagTarget, DiagPath) unsigned: no X-WA-* header, no account, no id, nothing but the report's
// JSON (DiagReport). It goes through the same IHttp as the other calls but not through their queue: a report never
// waits behind a hello, a buy or a restore and never holds one up, and its answer touches nothing of the account's
// (not ServerOffset, not the settings). LiveWrites' gate holds for it as for wa-api (ServerConfig.MayDiag). DiagQueue
// (Diag/DiagQueue.cs) decides what is sent and when; CrashLog (WolfArena.App) flushes it with this ServerApi.
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi : IDiagSender
    {
        /// Whether the log has said once that this build sends no crash report.
        bool diagOffSaid;

        /// <summary>
        /// Whether this build sends crash reports now: a transport, a crash server for this run (ServerConfig.DiagTarget:
        /// "" in the Editor and under dotnet without LW_DIAG_URL) and LiveWrites' gate (ServerConfig.MayDiag).
        /// </summary>
        public bool DiagReady => http != null && ServerConfig.MayDiag(ServerConfig.DiagTarget());

        /// <summary>
        /// POSTs one report's JSON (a queued file as it is) to DiagTarget() + DiagPath with its Content-Type only;
        /// done(code, retryH) once, on the main thread: the HTTP code (0 when nothing answered: no network, the time
        /// out, or not sent at all because DiagReady is false) and the answer's retry_h (wa-diag's 503s and 500s say
        /// 24), a whole number of hours, 0 when there is none.
        /// </summary>
        public void SendDiag(string json, Action<long, long> done)
        {
            string target = ServerConfig.DiagTarget();
            if (http == null || !ServerConfig.MayDiag(target))
            {
                if (!diagOffSaid)
                {
                    diagOffSaid = true;
                    log?.Print("[LoneWolf] crash reports: this build sends none (no crash server for this run, or live writes off)");
                }
                CallDeferred(() => done?.Invoke(0, 0));
                return;
            }
            var req = new HttpReq
            {
                Method = "POST", Url = target + ServerConfig.DiagPath, Headers = new[] { "Content-Type: application/json" },
                Body = json ?? "", TimeoutS = HTTP_TIMEOUT_S,
            };
            Http(req, (code, text) => done?.Invoke(code, DiagRetryH(text)));
        }

        /// An answer's retry_h: a whole number of hours from 1 to 1000, else 0 (none, or not a number this reads).
        internal static long DiagRetryH(string text)
        {
            if (string.IsNullOrEmpty(text) || !GodotJson.TryParse(text, out object parsed, out _, out _) || !(parsed is GDict data))
                return 0;
            return data.Get("retry_h") is double h && h >= 1 && h <= 1000 && Math.Floor(h) == h ? (long)h : 0;
        }
    }
}
