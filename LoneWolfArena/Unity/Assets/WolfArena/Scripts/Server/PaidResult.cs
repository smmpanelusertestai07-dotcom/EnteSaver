// scripts/server_api.gd at the pin 19eeff1: a paid challenge's RESULT (result_due, win_team, outcome_line, report_result,
// _read_prize, page_line, _read_outcome), behind IPaidResult. Godot's way is PhoneVotes, the phones' votes: each phone
// of the match sends the side it saw win (POST /v1/t/<tid>/result) and the server settles the challenge from those votes
// (server/src/settle.js). A phone must not decide who won (the integrator's decision of 6 Dec 05:20): another
// IPaidResult takes the winner from the match server instead (a referee: Tools/ported_from/server.txt says what the
// server needs for it). So every line of code of this path ends with "// REFEREE" (the lone braces aside), and so do the
// beats' (ServerApi.Paid.cs: _beat, beat_ends), which only the votes need.
// Not as in Godot (Tools/ported_from/server.txt: "Godot bug, not ported"): /result's "settled" that is not a bool or a
// number (Godot's bool() stops there) is not settled, said once; a value outcome_line or page_line cannot read is its
// default (a side: no refund; a number: 0, a prize -1; a text: ""). on_line.is_valid(): Godot stops reading once the
// results screen that asked is freed; here a null on_line is no call, and the screen's on_line checks it is still open
// (the reads go on, at most RESULT_TRIES). Not at the pin (Godot's fix of the same bug, in the same commit): a /result
// the server did not answer is sent again until it has it (result_out, _send_result, _resend_results and
// _results_again: ServerApi's ResultOut, SendResult, ResendResults and ResultsAgain below; RESULT_RESEND_S and
// RESULT_FINAL: PhoneVotes').
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>
    /// Who decides a paid challenge's result, and what the results screen says of it (ServerApi.PaidResult).
    /// </summary>
    public interface IPaidResult                                                                        // REFEREE
    {
        /// Whether the paid challenge `paid` (ServerApi.Paid) has a result still to report: its match started on this
        /// phone and nothing was reported yet (the results screen reports it; the prize banner shows meanwhile).
        bool ResultDue(GDict paid);                                                                     // REFEREE

        /// The results screen's report: `win` the side that won as this screen shows it (WinTeam: BLUE 0, ORANGE 1, -1
        /// for a draw, no result or a match this phone's Guard voided), `cheat` that Guard voided it; onLine(text) gets
        /// the outcome line as it comes (WAITING_LINE at once, then the prize, ENTRY LOST, the fee back or LATER_LINE).
        void ReportResult(ServerApi api, long win, bool cheat, Action<string> onLine);                  // REFEREE
    }

    /// <summary>
    /// Godot's way (server_api.gd report_result): this phone's vote. POST /v1/t/&lt;tid&gt;/result {win_team, cheat},
    /// then the outcome line: WAITING_LINE at once, the line once the server has decided (at /result, or by GET
    /// /v1/t/&lt;tid&gt; up to RESULT_TRIES times, RESULT_GAP_S apart), LATER_LINE after the last read; a prize won is
    /// read once more for this player's own share (me.prize). A /result the server did not answer is sent again
    /// (ServerApi.ResultOut) until it has it; the lines stay those of the first one.
    /// </summary>
    public sealed class PhoneVotes : IPaidResult                                                        // REFEREE
    {
        /// (RESULT_RESEND_S) A /result the server did not answer (no network, a time out, a 5xx, ...) goes again this long
        /// after each try, about two minutes in all (ServerApi.ResultOut); then once more each time the app comes back to
        /// the foreground, until the server has it. Not ServerApi's: ServerConstsTests holds those to the pin's consts,
        /// which has none of these.
        internal static readonly IReadOnlyList<double> RESULT_RESEND_S = new[] { 5.0, 15.0, 30.0, 60.0 };   // REFEREE

        /// (RESULT_FINAL) The /result answers a re-send cannot change, which end its sending as a 200 does (the server's
        /// first vote counts, and a re-send of a vote it has is answered 200 again: server/src/challenges.js result's
        /// `vote IS NULL`): 400 "bad", 403 "player" (not of its roster), 404 "none" (no such challenge), 409 "state" (not
        /// started) and "referee" (the match server's room votes), an account closed or blocked, and none for this phone
        /// (server_full).
        internal static readonly IReadOnlyList<string> RESULT_FINAL = new[] { "bad", "player", "none", "state", "referee", "closed", "blocked", "server_full" };   // REFEREE

        bool settledOddSaid;                                                                            // REFEREE

        public bool ResultDue(GDict paid) => paid != null && !paid.IsEmpty() && ServerApi.Flag(paid, "started") && !ServerApi.Flag(paid, "reported");   // REFEREE

        public void ReportResult(ServerApi api, long win, bool cheat, Action<string> onLine)             // REFEREE
        {
            GDict paid = api.Paid;                                                                      // REFEREE
            if (!ResultDue(paid))                                                                       // REFEREE
                return;                                                                                 // REFEREE
            paid["reported"] = true;                                                                    // REFEREE
            string tid = ServerApi.TextAt(paid, "tid") ?? "";                                           // REFEREE
            long fee = ServerApi.IntAt(paid, "fee", 0);                                                 // REFEREE
            ICloudLink cloud = api.Cloud;                                                               // REFEREE
            string me = cloud != null ? cloud.MyId : "";                                                // REFEREE
            onLine?.Invoke(ServerApi.WAITING_LINE);                                                     // REFEREE
            var body = new GDict { ["win_team"] = win, ["cheat"] = cheat };                             // REFEREE
            api.ResultOut[tid] = new ServerApi.ResultVote { Body = body, Me = me };                     // REFEREE
            api.SendResult(tid, r =>                                                                    // REFEREE (its coins: SendResult's)
            {
                GDict oc = r.Data.Get("outcome") as GDict ?? new GDict();                               // REFEREE
                bool settled = r.Ok && Settled(api, r.Data);                                            // REFEREE
                if (settled && !oc.IsEmpty())                                                           // REFEREE
                {
                    string line = ServerApi.OutcomeLine(ServerApi.RefundSide(oc) ? "refunded" : "done", oc, "", me, fee);   // REFEREE
                    onLine?.Invoke(line);                                                               // REFEREE
                    if (line.EndsWith("WON", StringComparison.Ordinal))                                 // REFEREE
                        ReadPrize(api, tid, fee, me, onLine);                                           // REFEREE (this player's own prize: a share's leftover coins)
                    return;                                                                             // REFEREE
                }
                ReadOutcome(api, tid, fee, me, ServerApi.RESULT_TRIES, onLine);                         // REFEREE
            });                                                                                         // REFEREE
        }

        /// bool(data.get("settled", false)) of /result's answer: a bool, or a number that is not 0; anything else is not
        /// settled here, said once (Godot's bool() stops there).
        bool Settled(ServerApi api, GDict data)                                                         // REFEREE
        {
            if (!data.TryGetValue("settled", out object v))                                             // REFEREE
                return false;                                                                           // REFEREE
            if (v is bool b)                                                                            // REFEREE
                return b;                                                                               // REFEREE
            if (ServerApi.IsNum(v))                                                                     // REFEREE
                return GV.Truthy(v);                                                                    // REFEREE
            if (!settledOddSaid)                                                                        // REFEREE
            {
                settledOddSaid = true;                                                                  // REFEREE
                api.Say("[LoneWolf] server: report_result: /result's settled is not a bool or a number: read as false");   // REFEREE
            }
            return false;                                                                               // REFEREE
        }

        /// (_read_prize) GET /v1/t/<tid> once, at once: the outcome line again with this player's own prize (me.prize).
        static void ReadPrize(ServerApi api, string tid, long fee, string me, Action<string> onLine)    // REFEREE
        {
            api.Request("GET", "/v1/t/" + tid, null, r =>                                               // REFEREE
            {
                string line = r.Ok ? ServerApi.PageLine(r.Data, me, fee) : ServerApi.WAITING_LINE;      // REFEREE
                if (line != ServerApi.WAITING_LINE)                                                     // REFEREE
                    onLine?.Invoke(line);                                                               // REFEREE
            });                                                                                         // REFEREE
        }

        /// What the server settled of the challenge `paid` when this phone has no vote in it (the referee's match: RefereeResult,
        /// and ServerApi.ReadPaidEnd for one that no results screen reports): WAITING_LINE at once, then its outcome line for this
        /// player (the first read at once, the next ones ReadOutcome's).
        internal static void ReadSettled(ServerApi api, GDict paid, Action<string> onLine)              // REFEREE
        {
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
                    onLine?.Invoke(line);                                                               // REFEREE
                else                                                                                    // REFEREE
                    ReadOutcome(api, tid, fee, me, ServerApi.RESULT_TRIES, onLine);                     // REFEREE
            });                                                                                         // REFEREE
        }

        /// (_read_outcome) GET /v1/t/<tid> RESULT_GAP_S later (a timer of the frame loop: CreateTimer), up to `tries`
        /// times, until it says the line; LATER_LINE after the last read, or at once for Godot's tests' client (in no
        /// tree). A null onLine: nothing.
        internal static void ReadOutcome(ServerApi api, string tid, long fee, string me, long tries, Action<string> onLine)   // REFEREE
        {
            if (onLine == null)                                                                         // REFEREE
                return;                                                                                 // REFEREE
            if (tries <= 0 || !api.InTree)                                                              // REFEREE
            {
                onLine(ServerApi.LATER_LINE);                                                           // REFEREE
                return;                                                                                 // REFEREE
            }
            api.CreateTimer(ServerApi.RESULT_GAP_S, () => api.Request("GET", "/v1/t/" + tid, null, r =>   // REFEREE
            {
                string line = r.Ok ? ServerApi.PageLine(r.Data, me, fee) : ServerApi.WAITING_LINE;      // REFEREE
                if (line != ServerApi.WAITING_LINE)                                                     // REFEREE
                {
                    onLine(line);                                                                       // REFEREE
                    return;                                                                             // REFEREE
                }
                ReadOutcome(api, tid, fee, me, tries - 1, onLine);                                      // REFEREE
            }));                                                                                        // REFEREE
        }
    }

    public sealed partial class ServerApi
    {
        IPaidResult paidResult = new PhoneVotes();                                                      // REFEREE

        /// (result_out) The paid results the server has not answered yet, by tid (none: empty; in memory only, as Paid
        /// is): PhoneVotes' ReportResult puts its vote here; a 200 or a RESULT_FINAL answer takes it out (SendResult);
        /// Process sends it again when its time comes (ResendResults). On ServerApi, not on a PhoneVotes: a match's end
        /// sets a new one (RoomsHooks.EndMatch), and a new lobby forgets the played challenge (Paid), not its vote.
        internal readonly Dictionary<string, ResultVote> ResultOut = new Dictionary<string, ResultVote>(StringComparer.Ordinal);   // REFEREE
        readonly List<string> resultsDue = new List<string>();                                          // REFEREE (ResendResults' tids due now: one list, kept)

        /// One vote ResultOut keeps (result_out's {body, me, tries, at, out}).
        internal sealed class ResultVote                                                                // REFEREE
        {
            public GDict Body;                                                                          // REFEREE (the /result's {win_team, cheat})
            public string Me = "";                                                                      // REFEREE (the account that voted)
            public int Tries;                                                                           // REFEREE (since ReportResult, or the app's last return to the foreground)
            public long At = -1;                                                                        // REFEREE (the next try's ticks ms; -1 none until the app comes back to the foreground)
            public bool Out;                                                                            // REFEREE (one is out now: never two at once)
        }

        /// (_send_result) POST /v1/t/<tid>/result of the vote ResultOut keeps for `tid` (one out at a time), then
        /// done(reply). A 200 or a RESULT_FINAL answer takes the vote out (the server has it, or never will); any other
        /// sets its next try RESULT_RESEND_S later, and after the last of them none until the app comes back to the
        /// foreground (ResultsAgain). A 200's coins are taken (a prize: the coins that came are diamonds).
        internal void SendResult(string tid, Action<ServerReply> done = null)                           // REFEREE
        {
            ResultVote vote = ResultOut[tid];                                                           // REFEREE
            vote.Out = true;                                                                            // REFEREE
            Request("POST", "/v1/t/" + tid + "/result", vote.Body, r =>                                 // REFEREE
            {
                vote.Out = false;                                                                       // REFEREE
                bool kept = ResultOut.TryGetValue(tid, out ResultVote now) && ReferenceEquals(now, vote);   // REFEREE (not: DELETE MY DATA meanwhile, its votes gone)
                if (kept && (r.Ok || Has(PhoneVotes.RESULT_FINAL, r.Err)))                              // REFEREE
                    ResultOut.Remove(tid);                                                              // REFEREE
                else if (kept)                                                                          // REFEREE
                {
                    IReadOnlyList<double> gaps = PhoneVotes.RESULT_RESEND_S;                            // REFEREE
                    vote.At = vote.Tries < gaps.Count ? clock.TicksMs + (long)(gaps[vote.Tries] * 1000.0) : -1;   // REFEREE
                    vote.Tries++;                                                                       // REFEREE
                }
                if (r.Ok)                                                                               // REFEREE
                {
                    bool won = Flag(r.Data, "settled") && r.Data.Get("outcome") is GDict oc && oc.Get("winners") is List<object> winners && HasText(winners, vote.Me);   // REFEREE
                    TakeCoins(r.Data, "coins", false, won);                                             // REFEREE (a prize: the coins that came are diamonds)
                }
                done?.Invoke(r);                                                                        // REFEREE
            });                                                                                         // REFEREE
        }

        /// (_resend_results) Every frame (Process): the kept votes whose time came go again, one /result each.
        /// Allocates nothing while none is due (the frame's code: ServerUnitTests.FrameCodeAllocatesNothing).
        internal void ResendResults(long nowMs)                                                         // REFEREE
        {
            if (ResultOut.Count == 0)                                                                   // REFEREE
                return;                                                                                 // REFEREE
            resultsDue.Clear();                                                                         // REFEREE
            foreach (KeyValuePair<string, ResultVote> kv in ResultOut)                                  // REFEREE
            {
                if (!kv.Value.Out && kv.Value.At >= 0 && nowMs >= kv.Value.At)                          // REFEREE
                    resultsDue.Add(kv.Key);                                                             // REFEREE
            }
            foreach (string tid in resultsDue)                                                          // REFEREE (an answer at once changes ResultOut: not while it is read)
            {
                if (ResultOut.TryGetValue(tid, out ResultVote vote) && !vote.Out)                       // REFEREE
                    SendResult(tid);                                                                    // REFEREE
            }
        }

        /// (_results_again) The app is back in the foreground (FocusChanged): every kept vote goes again at once (the next
        /// frame), with its RESULT_RESEND_S tries anew.
        void ResultsAgain()                                                                             // REFEREE
        {
            foreach (ResultVote vote in ResultOut.Values)                                               // REFEREE
            {
                if (!vote.Out)                                                                          // REFEREE
                {
                    vote.Tries = 0;                                                                     // REFEREE
                    vote.At = 0;                                                                        // REFEREE
                }
            }
        }

        /// Who decides a paid challenge's result and what the results screen says of it: PhoneVotes (Godot's way, this
        /// phone's vote) unless another one is set (a referee's). Never null.
        public IPaidResult PaidResult                                                                   // REFEREE
        {
            get => paidResult;                                                                          // REFEREE
            set => paidResult = value ?? throw new ArgumentNullException(nameof(value), "ServerApi.PaidResult: one always (PhoneVotes is Godot's way)");   // REFEREE
        }

        /// Whether this phone's match is a paid challenge's whose result is still to be sent (the results screen then
        /// reports it and shows the outcome line; the prize banner shows meanwhile): PaidResult's. G1 (not at the pin:
        /// Godot asks paid_match_now() at each caller): only for the match of the challenge's own room (PaidMatchNow),
        /// the one choke point of the results screen, the prize banner and ReportResult. Allocates nothing (the prize
        /// banner asks every frame).
        public bool ResultDue() => PaidMatchNow() && paidResult.ResultDue(Paid);                       // REFEREE

        /// The results screen's report of the paid challenge's match (PaidResult's: IPaidResult.ReportResult). G1:
        /// nothing unless ResultDue(); once reported, the challenge has no match bound to it any more.
        public void ReportResult(long win, bool cheat, Action<string> onLine)                           // REFEREE
        {
            if (!ResultDue())                                                                           // REFEREE
                return;                                                                                 // REFEREE
            paidResult.ReportResult(this, win, cheat, onLine);                                          // REFEREE
            if (Flag(Paid, "reported"))                                                                 // REFEREE
                UnbindPaid();                                                                           // REFEREE
        }

        GDict paidEnd;                                                                                  // REFEREE (UnbindPaid: the match server's paid match whose result no results screen asked for; null none)

        /// The lobby's: the match server's paid match that was on here ended with no results screen: onLine gets what the server
        /// settled of it (WAITING_LINE at once, then the prize, ENTRY LOST, the fee back or LATER_LINE). Once a match. False: there is
        /// none, or no onLine (nobody to tell: it is let go). Not in Godot (gap_money.txt A PAID MATCH WITHOUT RESULTS).
        public bool ReadPaidEnd(Action<string> onLine)                                                  // REFEREE
        {
            GDict was = paidEnd;                                                                        // REFEREE
            paidEnd = null;                                                                             // REFEREE
            if (was == null || onLine == null)                                                          // REFEREE
                return false;                                                                           // REFEREE
            PhoneVotes.ReadSettled(this, was, onLine);                                                  // REFEREE
            return true;                                                                                // REFEREE
        }

        /// The side a results screen reports as the winner (win_team): this player's side (`myTeam`, 0 BLUE, 1 ORANGE)
        /// when it won, the other when it lost; -1 for a draw, no result, or a match this phone's Guard voided (its vote
        /// is dropped anyway: cheat).
        public static long WinTeam(bool won, bool draw, bool invalid, long myTeam)                      // REFEREE
        {
            if (invalid || draw || !(myTeam == 0 || myTeam == 1))                                       // REFEREE
                return -1;                                                                              // REFEREE
            return won ? myTeam : 1 - myTeam;                                                           // REFEREE
        }

        /// The outcome line of a paid challenge: the prize this player won (in diamonds: WON_FMT), ENTRY LOST, the fee
        /// back (REFUND_FMT), or WAITING_LINE while it is not decided. state: the challenge's ("open", "started", "done",
        /// "refunded"), outcome its {win_team, prize_each, winners, why} ({} or null before), mySt this player's entry
        /// ("won", "lost", "refunded", ...; "" when not known), myPrize what it won (GET /v1/t/<tid>'s me.prize: one
        /// winner may get the coins a share leaves over; -1 when not known: prize_each).
        public static string OutcomeLine(string state, GDict outcome, string mySt, string meId, long fee, long myPrize = -1)   // REFEREE
        {
            bool decided = outcome != null && !outcome.IsEmpty();                                       // REFEREE
            if (state == "refunded" || mySt == "refunded" || (decided && RefundSide(outcome)))          // REFEREE
                return GStr.Format(REFUND_FMT, fee);                                                    // REFEREE
            bool listed = outcome != null && outcome.Get("winners") is List<object> winners && HasText(winners, meId);   // REFEREE
            if (mySt == "won" || (state == "done" && listed))                                           // REFEREE
                return GStr.Format(WON_FMT, myPrize > 0 ? myPrize : IntAt(outcome, "prize_each", 0));   // REFEREE
            if (mySt == "lost" || state == "done")                                                      // REFEREE
                return "ENTRY LOST";                                                                    // REFEREE
            return WAITING_LINE;                                                                        // REFEREE
        }

        /// The outcome line of a GET /v1/t/<tid> answer ({t, players, me}).
        public static string PageLine(GDict data, string me, long fee)                                  // REFEREE
        {
            GDict t = data?.Get("t") as GDict;                                                          // REFEREE
            GDict mine = data?.Get("me") as GDict;                                                      // REFEREE
            GDict oc = t?.Get("outcome") as GDict;                                                      // REFEREE
            return OutcomeLine(TextAt(t, "state") ?? "", oc, TextAt(mine, "st") ?? "", me, fee, IntAt(mine, "prize", -1));   // REFEREE
        }

        /// int(outcome.get("win_team", -1)) == -1: the outcome gave every fee back (a side that cannot be read: no).
        internal static bool RefundSide(GDict outcome) => IntAt(outcome, "win_team", -1, out long side) && side == -1;   // REFEREE

        /// list.has(text): a text in the list (Array.has: a value of another type is no match).
        internal static bool HasText(List<object> list, string text)                                    // REFEREE
        {
            foreach (object x in list)                                                                  // REFEREE
            {
                if (x is string s && s == text)                                                         // REFEREE
                    return true;                                                                        // REFEREE
            }
            return false;                                                                               // REFEREE
        }
    }
}
