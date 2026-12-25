// The lobby's word about the next cup (LobbyTonight): which one of the list it names, and what stands there. The list is the
// server's own (GET /v1/cups), the clock too; the days are India's, as on the page CUPS.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public static class CupsTonight
    {
        const long MINUTE = 60000, DAY_S = 86400;
        /// An evening begins at this hour: a cup from then on is TONIGHT's, one before it TODAY's.
        public const int EVENING = 17;
        static readonly string[] DAYS = { "THURSDAY", "FRIDAY", "SATURDAY", "SUNDAY", "MONDAY", "TUESDAY", "WEDNESDAY" };      // (1 Jan 1970)

        /// The next cup to begin that this player is in or can still sign up to; null: none. `paidShown`: the game shows cups with
        /// an entry too (his own it always does).
        public static CupCard Of(IReadOnlyList<CupCard> cups, long nowMs, bool paidShown)
        {
            CupCard next = null;
            for (int i = 0; cups != null && i < cups.Count; i++)
            {
                CupCard c = cups[i];
                bool open = c.Phase == CupsRules.SIGN || c.Phase == CupsRules.CHECK || c.Phase == CupsRules.SET;
                if (!open || c.Start <= nowMs || (!c.Mine && (nowMs >= c.Start - c.CloseMin * MINUTE || (!c.Free && !paidShown))))
                    continue;
                if (next == null || c.Start < next.Start)
                    next = c;
            }
            return next;
        }

        /// "TONIGHT 10:00 PM", "TOMORROW 9:00 PM", "SUNDAY 9:00 PM", from a week on "SUN 3 JAN 9:00 PM".
        public static string When(CupCard c, long nowMs)
        {
            long at = c.Start / 1000 + ServerApi.IST_S, days = at / DAY_S - (nowMs / 1000 + ServerApi.IST_S) / DAY_S;
            string time = " " + CupsRules.TimeText(c.Start);
            if (days == 0)
                return (at % DAY_S / 3600 >= EVENING ? "TONIGHT" : "TODAY") + time;
            return (days > 1 && days < 7 ? DAYS[(int)(at / DAY_S % 7)] : CupsRules.DayText(c.Start, nowMs)) + time;
        }

        /// "FREE" or "20 COINS".
        public static string Price(CupCard c) => c.Free ? CupsRules.FREE : GStr.Format("%d COINS", (long)c.Entry);

        /// "7 IN"; his own place comes first, and a cup nobody is in yet says what he can do.
        public static string In(CupCard c) =>
            c.Me == CupsRules.IN ? "YOU'RE IN" : c.Me == CupsRules.WAIT ? "YOU WAIT" : c.Left == 0 ? "FULL" : c.Players > 0 ? GStr.Format("%d IN", (long)c.Players) : "SIGN UP";
    }
}
