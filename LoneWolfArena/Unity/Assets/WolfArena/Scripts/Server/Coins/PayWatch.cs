// The coins lane's: scripts/lobby_buy.gd class PayWatch (on main), with no screen: the PAY WITH UPI page's clock and
// its GET /v1/buy/<oid> every ServerApi.BUY_POLL_S while the page is open, and BUY_LATE_S more after the QR expired
// (a late payment still counts). The page (WolfArena.UI: CoinsBuy) calls Step every frame (_process) and shows the
// end (show_end) when Ends says so.
// Not as Godot: ON ONE PHONE the QR is saved, paid in the UPI app and the player comes back, mostly after the QR's end, and the
// payment service may take some time to say so. BUY_LATE_S then counts from his return: until it is over the page says
// CHECKING YOUR PAYMENT... and asks on, and QR EXPIRED comes only after it.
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
        const long AWAY_MS = 2000;                 // no Step for longer than this: the app did not run (another app was in front)
        bool stepped;                              // Step ran once ..
        long lastTicks;                            // .. and when it last did
        bool back;                                 // he was away and came back (or the page opened after the QR's end) ..
        long backMs;                               // .. then ..
        int backs;                                 // .. and how often he did
        bool heard;                                // the server said something about the order since then (ServerApi.NoWord: it did not)

        /// <summary>The QR is over and he came back less than BUY_LATE_S ago, or the server has said nothing since: it is asked on
        /// before the end is told (the page says CHECKING YOUR PAYMENT...).</summary>
        public bool Checking { get; private set; }

        /// <summary>ended: "paid", "failed" or "expired" once shown ("" before).</summary>
        public string Ended { get; private set; } = "";

        /// <summary>is_inside_tree(): false once the page is gone (an answer that comes later shows nothing).</summary>
        public bool InTree { get; set; } = true;

        /// <summary>_end: an end to show (show_end), "paid" also with its click (the order's coins are then those the payment
        /// brought, as the answer says them: PAYMENT RECEIVED +N).</summary>
        public event Action<string> Ends;

        /// <summary>The payment came through, but its page is gone (he left it while this question was on its way): the coins it brought,
        /// or the order's. Nobody else says it: the order is finished by then, so CheckOrders does not ask about it again.</summary>
        public event Action<long> PaidLater;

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
            long until = GV.Int(order.Get("until_ms", ZERO));
            long leftMs = until - nowTicks;
            long leftS = GMath.Ceili(leftMs / 1000.0);
            if (leftS != shownS)
            {
                shownS = leftS;
                shown = CoinsTexts.Clock(leftS);
            }
            string text = shown;
            red = leftS < CoinsTexts.RED_S;
            if (nowTicks - (stepped ? lastTicks : Math.Min(until, nowTicks)) > AWAY_MS)
            {
                back = true;
                backMs = nowTicks;
                backs++;
                heard = false;
                poll = 0.0;                        // (asked at once)
            }
            stepped = true;
            lastTicks = nowTicks;
            bool late = leftMs <= 0;
            bool over = nowTicks - (back ? Math.Max(until, backMs) : until) > (long)(ServerApi.BUY_LATE_S * 1000.0);
            if (back && heard && nowTicks - backMs > (long)(ServerApi.BUY_LATE_S * 1000.0))
                back = false;
            Checking = back && late && Ended == "";
            if (Ended == "" && late && !back)
                End("expired");
            if (Ended == "paid" || Ended == "failed" || (over && !Checking))
                return text;
            poll -= delta;
            if (poll <= 0.0 && !asking)
                Question(late);
            return text;
        }

        /// <summary>GET /v1/buy/&lt;oid&gt; once; `late`: the QR is over. (A method of its own: the answer's closure is made when Step has
        /// something to ask, not on every frame, as an optimized build makes it inside Step.)</summary>
        void Question(bool late)
        {
            poll = ServerApi.BUY_POLL_S;
            asking = true;
            int asked = backs;
            buyState?.Invoke(GV.Str(order.Get("oid", "")), (ok, state, err, coins) =>
            {
                asking = false;
                if (ok && state == "paid" && coins >= 0)
                    order["coins"] = coins;
                if (asked == backs && (ok || !ServerApi.NoWord(err)))
                    heard = true;                  // (a question from before his return: its answer may be from before he paid)
                if (!InTree)
                {
                    if (ok && state == "paid")
                        PaidLater?.Invoke(GV.Int(order.Get("coins", ZERO)));
                    return;
                }
                if (ok && (state == "paid" || state == "failed"))
                    End(state);
                else if (!back && (late || (ok && state == "expired")))
                    End("expired");
            });
        }

        void End(string state)
        {
            if (Ended == state || Ended == "paid")
                return;
            Ended = state;
            Checking = false;
            Ends?.Invoke(state);
        }
    }
}
