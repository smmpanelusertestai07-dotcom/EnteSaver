// HudNet, the calls that go out by themselves in an online DUO or SQUAD: NEED BACKUP when the player is knocked (once more while he lies
// there alone), THANKS for whoever helped him up, ONE DOWN when he knocked an enemy. They are the bubble's phrases and go to the team as
// if he had tapped them. What he says himself goes first: a call waits for its turn behind it, and one that would come too late is
// dropped. SETTINGS > INFORMATION > AUTO CALLS puts them off. Unity's own.
using WolfArena.Game;

namespace WolfArena.UI.Hud
{
    public sealed partial class HudNet
    {
        public const string AUTO_SETTING = "auto_calls";
        /// NetChat.TEAM_QUICK's ids.
        public const long NEED_BACKUP = 100, THANKS = 108, ONE_DOWN = 110;
        /// NEED BACKUP so long after the knock, and again after so long; ONE DOWN at most once in so long; and how late a call may come (s).
        public const double HELP_AFTER = 0.4, HELP_AGAIN = 8.0, DOWN_EVERY = 6.0, LATE = 3.0;
        // Somebody's revive that ran so shortly before he stood up helped him; a call the link holds back is tried again after so long (s).
        const double HELPED = 0.5, TRY_EVERY = 0.25;

        long waits = -1;                           // the call that waits for its turn (-1: none) ...
        double dueT, triedT;                       // ... from when on, and when it was tried last
        bool lay, askedAgain;                      // he lay knocked in the last frame; NEED BACKUP has gone out twice for this knock
        double layT, helpedT = double.NegativeInfinity, oneDownT = double.NegativeInfinity;

        bool AutoCalls => TeamTabs() && hud.SettingOn(AUTO_SETTING, true);

        void AutoCall(long id, double after)
        {
            waits = id;
            dueT = time + after;
            triedT = double.NegativeInfinity;
        }

        /// He has knocked an enemy (HUD.KnockBanner). A call that waits already is the more important one.
        internal void Knocked()
        {
            if (waits >= 0 || time - oneDownT < DOWN_EVERY || !AutoCalls)
                return;
            oneDownT = time;
            AutoCall(ONE_DOWN, 0.0);
        }

        // Every frame: what has happened to him, then the call whose turn it is.
        void StepAuto()
        {
            IFighterView me = hud.Player?.Fighter;
            bool lies = me != null && me.Alive && HudTeam.Knocked(me);
            bool helped = lies && hud.Team != null && hud.Team.ReviveProgress(me) >= 0.0;
            if (helped)
                helpedT = time;
            if (lies != lay)
            {
                lay = lies;
                askedAgain = false;
                layT = time;
                if (lies)
                    AutoCall(NEED_BACKUP, HELP_AFTER);
                else if (me != null && me.Alive && time - helpedT < HELPED)
                    AutoCall(THANKS, 0.0);
                else if (waits == NEED_BACKUP)
                    waits = -1;                    // (out of the round)
            }
            else if (lies && !askedAgain && !helped && time - layT >= HELP_AGAIN)
            {
                askedAgain = true;
                AutoCall(NEED_BACKUP, 0.0);
            }
            if (waits < 0 || time < dueT)
                return;
            if (!AutoCalls || time - dueT > LATE || (helped && waits == NEED_BACKUP))
            {
                waits = -1;
                return;
            }
            if (time - saidT < HudNetRules.RATE_S || time - triedT < TRY_EVERY)
                return;
            triedT = time;
            string why = link.SendQuick(waits, true);
            if (why == "WAIT")
                return;
            if (why == "")
            {
                saidT = time;
                AddLine("YOU", HudNetRules.QuickText(waits), true);
            }
            waits = -1;
        }
    }
}
