// What a hit has just taken: it stands on the health line a moment longer, in its own colour (UI.Hud/HUD.Info.cs), so that one sees how
// much it was. Only the first hit waits: what comes on top of a part that is still shown lets it run off, the faster the longer it is.
// (The Godot game began the wait again with each hit: under steady fire the line stood still while the health went.)
using System;

namespace WolfArena.Core.Rules
{
    public struct HealthLag
    {
        /// It stands so long (s), then goes by at least this much of a full line a second, a long part by RATE of itself.
        public const double HOLD_S = 0.30, LEAST = 0.6, RATE = 10.0;

        double last, hold;

        /// To here the line is drawn: the health, or what it was before the last hits.
        public double Hp { get; private set; }

        /// The health is `hp`, and nothing was lost.
        public void Set(double hp)
        {
            Hp = last = hp;
            hold = 0.0;
        }

        /// The health is `hp` of `full` now, `delta` seconds later.
        public void Step(double hp, double full, double delta)
        {
            if (hp < last && Hp <= last)
                hold = HOLD_S;
            last = hp;
            hold = Math.Max(hold - delta, 0.0);
            Hp = Math.Min(Hp, full);
            if (Hp <= hp)
                Hp = hp;
            else if (hold <= 0.0)
                Hp = Math.Max(hp, Hp - Math.Max(full * LEAST, (Hp - hp) * RATE) * delta);
        }
    }
}
