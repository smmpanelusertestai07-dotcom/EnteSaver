using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Bay;

namespace WolfArena.App
{
    // The speed test's second part: after the hall the big map, twenty on it, always the same match. On LOW, MEDIUM and HIGH the view
    // goes round once at each of four places. The table has a row for each level (all four places together), the log one for each place too.
    public sealed partial class SpeedTest
    {
        const ulong BAY_SEED = 8;

        BayMatch bay;
        SpeedRow[] bayRows;
        int bayStep = -1;                           // the level times the places, and the place
        readonly SpeedMeter level = new SpeedMeter(4 * SpeedMeter.MOST);

        /// <summary>The big map's match once it is open, and the step of its part (-1: not there).</summary>
        public BayMatch Bay => bay;
        public int BayStep => state == State.BaySteps ? bayStep : -1;

        void OpenBay()
        {
            Switch(SpeedOff.Nothing);
            Stand();
            if (arena != null)
                arena.HoldForLeave();
            last = arena;
            arena = null;
            state = State.BayOpening;
            waited = 0.0;
            bayStep = -1;
            Sign("SPEED TEST  THE BIG MAP");
            BayStart.Seed = BAY_SEED;
            BayStart.Go();
            Services.Get<ISceneFlow>().GotoArena();              // (whoever asks for the bay goes to its scene himself)
        }

        void BayOpening(double delta)
        {
            waited += delta;
            if (waited > OPEN_S)
            {
                Stop("the big map did not open");
                return;
            }
            var entry = FindFirstObjectByType<BayEntry>();
            if (entry == null || !entry.Ready)
                return;
            bay = entry.Match;
            bay.BeginSpeedTest();
            state = State.BaySteps;
            BeginBay(0);
        }

        void BeginBay(int i)
        {
            bayStep = i;
            t = 0.0;
            counting = false;
            int graphics = i / BayMatch.SPEED_SPOTS;
            if (i % BayMatch.SPEED_SPOTS == 0)
            {
                Application.targetFrameRate = Math.Max(rateWas, RATE);
                game.Settings["graphics"] = (long)graphics;      // (in memory: the class comment)
                bay.ApplyGraphics();
            }
            bay.You.Place(bay.SpeedTestSpot(i % BayMatch.SPEED_SPOTS));
            bay.You.AimPitch = 0.0;
            Sign("SPEED TEST  " + SpeedTestRules.BAY_LEVELS[graphics] + "   " + Number(i % BayMatch.SPEED_SPOTS + 1) + " / " + Number(BayMatch.SPEED_SPOTS));
        }

        void BayPlaying(double delta)
        {
            if (bay == null || bay.You == null)
            {
                Stop("the match is gone");
                return;
            }
            if (Time.timeScale == 0f)
            {
                Stop("stopped by the player");
                return;
            }
            t += delta;
            bool first = bayStep % BayMatch.SPEED_SPOTS == 0;
            double calm = first ? SpeedTestRules.BAY_CALM_S : SpeedTestRules.SETTLE_S;
            if (counting)
                Measure(delta, level);
            else if (t >= calm)
            {
                counting = true;
                double limit = PhoneFacts.Limit(Application.targetFrameRate, PhoneFacts.ScreenHz());
                meter.Begin(GC.CollectionCount(0), limit);
                if (first)
                    level.Begin(GC.CollectionCount(0), limit);
            }
            bay.You.AimYaw = SpeedTestRules.Yaw((int)(Math.Max(0.0, t - calm) / SpeedTestRules.BAY_S * SpeedTestRules.VIEWS) % SpeedTestRules.VIEWS);
            if (t < calm + SpeedTestRules.BAY_S)
                return;
            int graphics = bayStep / BayMatch.SPEED_SPOTS, place = bayStep % BayMatch.SPEED_SPOTS;
            string name = SpeedTestRules.BAY_LEVELS[graphics];
            Say(SpeedTestReport.Line(meter.Row(name + ", PLACE " + Number(place + 1), GC.CollectionCount(0)), bayStep + 1, bayRows.Length * BayMatch.SPEED_SPOTS));
            if (place == BayMatch.SPEED_SPOTS - 1)
                bayRows[graphics] = level.Row(name, GC.CollectionCount(0));
            if (bayStep + 1 < bayRows.Length * BayMatch.SPEED_SPOTS)
                BeginBay(bayStep + 1);
            else
                Finish();
        }
    }
}
