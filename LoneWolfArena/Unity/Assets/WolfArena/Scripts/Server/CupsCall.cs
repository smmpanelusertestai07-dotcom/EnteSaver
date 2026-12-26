// CUPS, new in Unity (no Godot source; design/CUPS.txt): when a cup needs its player, wherever he is in the menus. From the list of
// GET /v1/cups this says the one thing he must do now (check in, go to his match), until when, and how soon to ask the server
// again. Who is in no cup asks nothing. Times are India's clock; no line counts down. The bar that shows it: UI/Screens/Cups/CupBar.cs.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public enum CupCallKind : byte { None, Check, Match, Back }

    /// What he must do now for a cup of his.
    public struct CupCall
    {
        public CupCallKind Kind;
        /// The cup, and what the call is about (a new one rings once), the big line and the small one.
        public string Cid, Key, Head, Sub;
        /// The last minute of it.
        public bool Urgent;
        /// When the bar has to be looked at again (unix ms): the last minute begins, the time is over, a check-in opens.
        public long Until;
    }

    public static class CupsCall
    {
        /// Asked again after so many seconds: from the check-in until he is out of the cup, and before it.
        public const double NEAR_S = 5, FAR_S = 30;
        public const long LAST_MS = 60000;

        /// The call of `list` at `nowMs` (the server's clock): a match that is on, then one he is called to, then a check-in; of two the
        /// one that ends sooner.
        public static CupCall Of(IReadOnlyList<CupCard> list, long nowMs)
        {
            CupCard cup = null;
            var kind = CupCallKind.None;
            long end = long.MaxValue, opens = long.MaxValue;
            for (int i = 0; list != null && i < list.Count; i++)
            {
                CupCard c = list[i];
                if (!c.Mine || c.Over)
                    continue;
                CupCallKind k = KindOf(c, nowMs, out long till);
                if (c.Phase == CupsRules.SIGN && nowMs < c.CheckAt)
                    opens = Math.Min(opens, c.CheckAt);
                if (k == CupCallKind.None || (cup != null && (k < kind || (k == kind && till >= end))))
                    continue;
                (cup, kind, end) = (c, k, till);
            }
            if (cup == null)
                return new CupCall { Cid = "", Key = "", Head = "", Sub = "", Until = opens };
            bool last = end - nowMs <= LAST_MS;
            var call = new CupCall { Kind = kind, Cid = cup.Cid, Urgent = last, Until = last || end == long.MaxValue ? end : end - LAST_MS };
            switch (kind)
            {
                case CupCallKind.Check:
                    call.Key = cup.Cid;
                    call.Head = "CHECK IN NOW";
                    call.Sub = last ? cup.Name + ": THE LAST MINUTE" : GStr.Format("%s: UNTIL %s", cup.Name, CupsRules.TimeText(end));
                    break;
                case CupCallKind.Match:
                    call.Key = cup.Next.Gid;
                    call.Head = "YOUR MATCH: " + cup.Next.Vs;
                    call.Sub = last ? "THE LAST MINUTE: TAP TO GO" : GStr.Format("BE THERE BY %s", CupsRules.TimeText(end));
                    break;
                default:
                    call.Key = cup.Next.Gid;
                    call.Head = "YOUR MATCH IS ON";
                    call.Sub = "TAP TO GO BACK";
                    break;
            }
            return call;
        }

        static CupCallKind KindOf(CupCard c, long nowMs, out long till)
        {
            till = long.MaxValue;
            if (c.Next != null && c.Me == CupsRules.IN)
            {
                if (c.Next.Playing)
                    return c.Next.Without ? CupCallKind.None : CupCallKind.Back;     // (his team plays, and he has no seat there)
                till = c.Next.Late;
                return nowMs < till ? CupCallKind.Match : CupCallKind.None;
            }
            if ((c.Phase != CupsRules.CHECK && c.Phase != CupsRules.SIGN) || c.Checked || nowMs < c.CheckAt || nowMs >= c.CloseAt)
                return CupCallKind.None;
            till = c.CloseAt;
            return CupCallKind.Check;
        }

        /// A match of his own choice (PLAY, TRAINING, REMATCH) is asked about from so long before the start of his cup on.
        public const long ASK_MS = 10 * 60000;

        /// The cup of `list` such a match would come in the way of (null: none): he has checked in and it starts within ASK_MS, or it
        /// runs and calls him. Of two the one that starts first.
        public static CupCard Soon(IReadOnlyList<CupCard> list, long nowMs)
        {
            CupCard soon = null;
            for (int i = 0; list != null && i < list.Count; i++)
            {
                CupCard c = list[i];
                if (c.Me != CupsRules.IN || (soon != null && c.Start >= soon.Start))
                    continue;
                bool waits = (c.Phase == CupsRules.CHECK || c.Phase == CupsRules.SET) && c.Checked && nowMs >= c.Start - ASK_MS;
                if (waits || (c.Phase == CupsRules.RUN && (c.Next != null || (!c.League && c.Still))))
                    soon = c;
            }
            return soon;
        }

        /// The question then.
        public static string SoonText(CupCard c) => c.Phase == CupsRules.RUN ? "YOUR CUP IS RUNNING. PLAY ANYWAY?"
            : GStr.Format("YOUR CUP STARTS AT %s. PLAY ANYWAY?", CupsRules.TimeText(c.Start));

        /// Seconds until the list is asked for again; 0: never by itself (he is in no cup, or out of all of them).
        public static double AskS(IReadOnlyList<CupCard> list, long nowMs)
        {
            double s = 0.0;
            for (int i = 0; list != null && i < list.Count; i++)
            {
                CupCard c = list[i];
                if (!c.Mine || c.Over)
                    continue;
                double left = (c.CheckAt - nowMs) / 1000.0, one = FAR_S;
                if (c.Phase == CupsRules.SIGN && left > 0.0)
                    one = Math.Min(FAR_S, left + 1.0);
                else if (c.Phase == CupsRules.RUN ? c.Next != null || (!c.League && c.Still) : c.Phase != CupsRules.DONE)
                    one = NEAR_S;
                else if (c.Phase == CupsRules.RUN && !c.League)
                    continue;                       // (out of a knock-out: nothing calls him any more)
                s = s <= 0.0 ? one : Math.Min(s, one);
            }
            return s;
        }
    }
}
