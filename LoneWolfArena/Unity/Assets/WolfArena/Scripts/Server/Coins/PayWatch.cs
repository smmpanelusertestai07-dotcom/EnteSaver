// The coins lane's: scripts/lobby_buy.gd class PayWatch (on main), with no screen: the PAY WITH UPI page's clock and
// its GET /v1/buy/<oid> every ServerApi.BUY_POLL_S while the page is open, and BUY_LATE_S more after the QR expired
// (a late payment still counts). The page (WolfArena.UI: CoinsBuy) calls Step every frame (_process) and shows the
// end (show_end) when Ends says so.
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed class PayWatch
    {
        static readonly object ZERO = 0L;          // (order.get("until_ms", 0)'s default, boxed once)
        readonly GDict order;
        readonly Action<string, Action<bool, string, string, long>> buyState;
        double poll = ServerApi.BUY_POLL_S;
        bool asking;
        long shownS = long.MinValue;               // the whole second the clock's text is of
        string shown = "";

        /// <summary>ended: "paid", "failed" or "expired" once shown ("" before).</summary>
        public string Ended { get; private set; } = "";

        /// <summary>is_inside_tree(): false once the page is gone (an answer that comes later shows nothing).</summary>
        public bool InTree { get; set; } = true;

        /// <summary>_end: an end to show (show_end), "paid" also with its click (the order's coins are then those the payment
        /// brought, as the answer says them: PAYMENT RECEIVED +N).</summary>
        public event Action<string> Ends;

        /// <summary>`order`: ServerApi.CleanOrder's (oid, until_ms, coins); `buyState`: ServerApi.BuyState.</summary>
        public PayWatch(GDict order, Action<string, Action<bool, string, string, long>> buyState)
        {
            this.order = order ?? new GDict();
            this.buyState = buyState;
        }

        /// <summary>One frame of _process: `nowTicks` this phone's ticks (Time.get_ticks_msec), `delta` the frame's
        /// seconds. Gives the clock's text and whether it is red (under RED_S). The text is made again only when the
        /// whole second changes (the same string until then: the page sets its label again only then), so a frame
        /// allocates nothing.</summary>
        public string Step(long nowTicks, double delta, out bool red)
        {
            long leftMs = GV.Int(order.Get("until_ms", ZERO)) - nowTicks;
            long leftS = GMath.Ceili(leftMs / 1000.0);
            if (leftS != shownS)
            {
                shownS = leftS;
                shown = CoinsTexts.Clock(leftS);
            }
            string text = shown;
            red = leftS < CoinsTexts.RED_S;
            if (Ended == "" && leftMs <= 0)
                End("expired");
            if (Ended == "paid" || Ended == "failed" || leftMs < -(long)(ServerApi.BUY_LATE_S * 1000.0))
                return text;
            poll -= delta;
            if (poll <= 0.0 && !asking)
            {
                poll = ServerApi.BUY_POLL_S;
                asking = true;
                buyState?.Invoke(GV.Str(order.Get("oid", "")), (ok, state, err, coins) =>
                {
                    asking = false;
                    if (ok && state == "paid" && coins >= 0)
                        order["coins"] = coins;
                    if (ok && InTree && (state == "paid" || state == "failed" || state == "expired"))
                        End(state);
                });
            }
            return text;
        }

        void End(string state)
        {
            if (Ended == state || Ended == "paid")
                return;
            Ended = state;
            Ends?.Invoke(state);
        }
    }
}
