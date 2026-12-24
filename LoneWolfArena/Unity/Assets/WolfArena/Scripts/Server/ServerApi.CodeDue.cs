// Not in Godot (Tools/ported_from/gap_doors.txt THE RECOVERY CODE COMES BY ITSELF): bought coins go with the phone when nobody wrote the
// recovery code down, so the code's page opens by itself (UI's CoinsCode): once coins were bought, at each purchase that still finds the
// code kept on this phone (I SAVED IT was not tapped), and once before the first withdrawal. A player with no code here any more is
// offered a new one in its place, once (I SAVED IT may have been tapped by mistake), and as often as the kept code would be shown when
// the one he wrote down is known to be no good. What was answered is kept with the account (ServerApi.Kept.cs): what it had bought in
// all by then, and that the page stood before a withdrawal.
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// So long the words of a purchase stand over the lobby ("+N COINS ADDED") before the code's page may come.
        public const long CODE_AFTER_MS = 5000;

        /// When bought coins last came, on this phone's clock (TakeBought, CheckNext).
        long boughtMs;

        /// The code's page is to open now: after a purchase whose own words were read, or, `withdrawing`, before a withdrawal.
        public bool CodeDue(bool withdrawing)
        {
            if (Closed || (withdrawing ? Kept(KEPT_CODE_OUT) : Bought <= CodeAnsweredAt()))
                return false;
            ICloudLink cloud = Cloud;
            if (KeptRecovery(cloud != null ? cloud.MyId : "", RecoveryPath) != "")
                return true;
            if (!OffersNewCode() || NewCodeOff)
                return false;
            GDict row = RecoveryRow(out _);                      // (what he wrote down is no good any more, or may not be soon: NewCodeLine)
            return row.Has(NewRecoveryCode.OLD) || row.Has(NewRecoveryCode.ASKED) || (CodeAnsweredAt() == 0 && !Kept(KEPT_CODE_OUT));
        }

        /// The lobby's question, every frame: coins were bought since the page was last answered, and the purchase's own words had
        /// their time (CodeDue then says whether there is something to show). Allocates nothing.
        public bool CodeWaits() => Bought > 0 && !Closed && clock.TicksMs - boughtMs >= CODE_AFTER_MS && Bought > CodeAnsweredAt();

        /// The page was answered (I SAVED IT, LATER, its X or the phone's back), or there was nothing for it to show: it comes again
        /// with the next purchase and, unless it was that one, before the first withdrawal.
        public void CodeAnswered(bool withdrawing)
        {
            Keep(KEPT_CODE_AT, Math.Max(Bought, 0));
            if (withdrawing)
                Keep(KEPT_CODE_OUT, true);
        }

        /// The rupees this account had bought in all when the page was last answered.
        long CodeAnsweredAt() => KeptNumber(KEPT_CODE_AT);
    }
}
