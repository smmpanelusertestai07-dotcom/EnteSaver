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
// (the reads go on, at most RESULT_TRIES).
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
    /// read once more for this player's own share (me.prize).
    /// </summary>
    public sealed class PhoneVotes : IPaidResult                                                        // REFEREE
    {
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
            api.Request("POST", "/v1/t/" + tid + "/result", body, r =>                                  // REFEREE
            {
                GDict oc = r.Data.Get("outcome") as GDict ?? new GDict();                               // REFEREE
                bool settled = r.Ok && Settled(api, r.Data);                                            // REFEREE
                if (r.Ok)                                                                               // REFEREE
                {
                    bool won = settled && oc.Get("winners") is List<object> winners && ServerApi.HasText(winners, me);   // REFEREE
                    api.TakeCoins(r.Data, "coins", false, won);                                         // REFEREE (a prize: the coins that came are diamonds)
                }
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
