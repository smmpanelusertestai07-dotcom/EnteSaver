// REPORT A PLAYER's two calls, new in Unity (no Godot source: OWNER CHANGE 15 Dec): POST /v1/reports/send and
// GET /v1/reports, signed and through the one queue like every call but the status (so ServerConfig.LiveWrites' gate
// answers them "net" in a build that may not reach the live server). The rules, the body and the words are
// ReportRules'; the sheet and MY REPORTS are UI/Screens/Report.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        public const string REPORTS_SEND_PATH = "/v1/reports/send";
        public const string REPORTS_PATH = "/v1/reports";

        /// Sends a report of t (a reason of ReportRules.REASONS, the player's own words, cleaned here); done(answer)
        /// once the server answered, with the sheet's line (ReportAnswer.Text). A report that cannot be sent (no
        /// reason, no other real player, a place the server does not know) is answered "bad" at once and nothing
        /// goes out. When it happened goes on the server's clock (ServerOffset; ReportRules.CtxTime).
        public void SendReport(ReportTarget t, string reason, string words, Action<ReportAnswer> done)
        {
            string me = Cloud != null ? Cloud.MyId : "";
            if (!ReportRules.CanSend(t, reason, me))
            {
                done?.Invoke(ReportRules.AnswerOf(false, new GDict(), "bad", 0));
                return;
            }
            long ctxT = ReportRules.CtxTime(t.CtxT, clock.UnixMs, ServerOffset);
            Request("POST", REPORTS_SEND_PATH, ReportRules.Body(t, reason, words, ctxT),
                r => done?.Invoke(ReportRules.AnswerOf(r.Ok, r.Data, r.Err, r.Code)));
        }

        /// MY REPORTS: this account's reports of the last 30 days and what became of them, the newest first
        /// (ReportRules.RowsOf); done(null) when the server could not be asked or refused.
        public void MyReports(Action<List<ReportRow>> done)
        {
            Request("GET", REPORTS_PATH, null, r => done?.Invoke(r.Ok ? ReportRules.RowsOf(r.Data.Get("reports")) : null));
        }
    }
}
