// Before the boats of MONSOON BAY start the player chooses on the map where he lands (UI.Hud/BayLandPage.cs). The clock stands until
// he has, or until his seconds are over: the landing of last time is chosen beforehand, the first time one by the richest place.
// Everybody else gets a landing of his own, and nobody says which.
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Save;

namespace WolfArena.Game.Bay
{
    public sealed partial class BayMatch
    {
        /// <summary>s to choose in; the last choice stands when they are over.</summary>
        public const double CHOICE_S = 7.0;
        const string LANDING = "bay_landing";

        /// <summary>The player still chooses: the clock stands and the boats wait.</summary>
        public bool Choosing { get; private set; }
        /// <summary>The page of the way in still lies over it: his seconds do not run yet.</summary>
        public bool Covered { get; set; }
        public double ChoiceLeft { get; private set; }
        /// <summary>The landing the player's boat goes to (an index into World.Map.Landings).</summary>
        public int Landing => Me.Landing;

        /// <summary>The match waits for the player's choice (before its first tick; else nothing happens).</summary>
        public void Choose()
        {
            if (!Many || Choosing || Clock > 0.0)
                return;
            Choosing = true;
            ChoiceLeft = CHOICE_S;
            LandAt(LastLanding());
        }

        /// <summary>The player's landing while he chooses; the others get theirs anew.</summary>
        public void LandAt(int landing)
        {
            if (!Choosing || landing < 0 || landing >= World.Map.Landings.Length)
                return;
            Town.Land(landing);
            You.AimYaw = Me.Yaw;
            Boats();
            Modes();
        }

        /// <summary>He has chosen: the boats start. Kept for the next match.</summary>
        public void Chosen()
        {
            if (!Choosing)
                return;
            Choosing = false;
            if (!Services.TryGet(out GameState game) || GV.Int(game.Settings.Get(LANDING)) == Landing)
                return;
            game.Settings[LANDING] = (long)Landing;
            game.PersistSettings();
        }

        void ChoiceTick(double dt)
        {
            if (Covered)
                return;
            ChoiceLeft -= dt;
            if (ChoiceLeft <= 0.0)
                Chosen();
            Boats();
        }

        int LastLanding()
        {
            BaySpot[] all = World.Map.Landings;
            long last = GV.Int(Arena.Setting(LANDING));
            if (last >= 0 && last < all.Length)
                return (int)last;
            int rich = 0, best = 0;
            for (int f = 1; f < BayPlaces.FIELDS; f++)
                if (BayLoot.Riches(f) > BayLoot.Riches(rich))
                    rich = f;
            BayPlace p = BayPlaces.Of(World.Map, rich);
            float near = float.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                float d = (all[i].X - p.X) * (all[i].X - p.X) + (all[i].Z - p.Z) * (all[i].Z - p.Z);
                if (d >= near)
                    continue;
                near = d;
                best = i;
            }
            return best;
        }

        /// <summary>The place 0..8 whose middle is nearest to a landing.</summary>
        public int PlaceBy(int landing)
        {
            BaySpot l = World.Map.Landings[landing];
            int best = 0;
            float near = float.MaxValue;
            for (int f = 0; f < BayPlaces.FIELDS; f++)
            {
                BayPlace p = BayPlaces.Of(World.Map, f);
                float d = (l.X - p.X) * (l.X - p.X) + (l.Z - p.Z) * (l.Z - p.Z);
                if (d >= near)
                    continue;
                near = d;
                best = f;
            }
            return best;
        }
    }
}
