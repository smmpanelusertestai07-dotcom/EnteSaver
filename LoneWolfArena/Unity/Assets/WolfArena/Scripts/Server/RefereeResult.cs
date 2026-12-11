// Assembly WolfArena.Server (engine-free). The REFEREE's side of a paid challenge's result (PaidResult.cs: IPaidResult):
// the match server decides who won and the server settles from that alone (Tools/ported_from/server.txt, REFEREE), so this
// phone sends no vote and no cheat flag. It only reads what the server settled: the outcome line of GET /v1/t/<tid>
// (ServerApi.PageLine: the prize this phone's player won, ENTRY LOST, the fee back, or WAITING_LINE), the first read at
// once, the next ones RESULT_GAP_S apart up to RESULT_TRIES, then LATER_LINE. ServerApi.PaidResult is set to a
// RefereeResult when the match is the referee's (the online lane's match: ServerApi.PaidResult = new RefereeResult()).
// Every line of code of this path ends with "// REFEREE", as PaidResult.cs's do.
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>
    /// An IPaidResult that takes the winner from the match server: the phone reports nothing (the server's settlement is
    /// all it shows). ResultDue is PhoneVotes': the match started on this phone and nothing was reported yet (the prize
    /// banner shows meanwhile, the results screen asks once).
    /// </summary>
    public sealed class RefereeResult : IPaidResult                                                    // REFEREE
    {
        public bool ResultDue(GDict paid) => paid != null && !paid.IsEmpty() && ServerApi.Flag(paid, "started") && !ServerApi.Flag(paid, "reported");   // REFEREE

        /// win and cheat are not sent: the match server's report decides, not this phone's. onLine gets WAITING_LINE at once.
        public void ReportResult(ServerApi api, long win, bool cheat, Action<string> onLine)            // REFEREE
        {
            GDict paid = api.Paid;                                                                      // REFEREE
            if (!ResultDue(paid))                                                                       // REFEREE
                return;                                                                                 // REFEREE
            paid["reported"] = true;                                                                    // REFEREE
            string tid = ServerApi.TextAt(paid, "tid") ?? "";                                           // REFEREE
            long fee = ServerApi.IntAt(paid, "fee", 0);                                                 // REFEREE
            string me = api.Cloud != null ? api.Cloud.MyId : "";                                        // REFEREE
            onLine?.Invoke(ServerApi.WAITING_LINE);                                                     // REFEREE
            if (tid == "")                                                                              // REFEREE
                return;                                                                                 // REFEREE
            api.Request("GET", "/v1/t/" + tid, null, r =>                                               // REFEREE
            {
                string line = r.Ok ? ServerApi.PageLine(r.Data, me, fee) : ServerApi.WAITING_LINE;      // REFEREE
                if (line != ServerApi.WAITING_LINE)                                                     // REFEREE
                {
                    onLine?.Invoke(line);                                                               // REFEREE
                    return;                                                                             // REFEREE
                }
                PhoneVotes.ReadOutcome(api, tid, fee, me, ServerApi.RESULT_TRIES, onLine);              // REFEREE
            });                                                                                         // REFEREE
        }
    }
}
