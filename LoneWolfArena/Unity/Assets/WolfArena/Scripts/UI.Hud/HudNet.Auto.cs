// HudNet, the calls that go out by themselves in an online DUO or SQUAD: THANKS for whoever helped him up, ONE DOWN when he knocked an
// enemy (and DOWN HERE when he is knocked himself: that one is CALL's, HUD.Down.cs). They are the bubble's phrases and go to the team as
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
        /// ONE DOWN at most once in so long; and how late a call may come (s).
        public const double DOWN_EVERY = 6.0, LATE = 3.0;
        // Somebody's revive that ran so shortly before he stood up helped him; a call the link holds back is tried again after so long (s).
        const double HELPED = 0.5, TRY_EVERY = 0.25;

        long waits = -1;                           // the call that waits for its turn (-1: none) ...
        double dueT, triedT;                       // ... since when, and when it was tried last
        bool lay;                                  // he lay knocked in the last frame
        double helpedT = double.NegativeInfinity, oneDownT = double.NegativeInfinity;

        internal bool AutoCalls => TeamTabs() && hud.SettingOn(AUTO_SETTING, true);

        void AutoCall(long id)
        {
            waits = id;
            dueT = time;
            triedT = double.NegativeInfinity;
        }

        /// He has knocked an enemy (HUD.KnockBanner). A call that waits already is the more important one.
        internal void Knocked()
        {
            if (waits >= 0 || time - oneDownT < DOWN_EVERY || !AutoCalls)
                return;
            oneDownT = time;
            AutoCall(ONE_DOWN);
        }

        // Every frame: what has happened to him, then the call whose turn it is.
        void StepAuto()
        {
            IFighterView me = hud.Player?.Fighter;
            bool lies = me != null && me.Alive && HudTeam.Knocked(me);
            if (lies && hud.Team != null && hud.Team.ReviveProgress(me) >= 0.0)
                helpedT = time;
            if (lies != lay)
            {
                lay = lies;
                if (lies)
                    waits = -1;                    // (his own call is the more important one)
                else if (me != null && me.Alive && time - helpedT < HELPED)
                    AutoCall(THANKS);
            }
            if (waits < 0)
                return;
            if (!AutoCalls || time - dueT > LATE)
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
