// The big map in the speed test (App/SpeedTest: a test build's measuring of the phone; never in a release build): the same twenty in
// every run, nobody goes out, and four places to look round from. A match that does not call these is as it always was.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;

namespace WolfArena.Game.Bay
{
    public sealed partial class BayMatch
    {
        /// <summary>How many places the test looks round from.</summary>
        public const int SPEED_SPOTS = 4;

        /// <summary>The match becomes the speed test's: everybody has landed, and nobody's health goes down.</summary>
        public void BeginSpeedTest()
        {
            ClockTo(BayTown.BOATS_S);
            for (int i = 0; i < bodies.Length; i++)
                if (bodies[i] != null)
                    bodies[i].F.EndlessHp = true;
        }

        /// <summary>The place `i` the test looks round from: the middle of the richest place, the top of a hill, a landing with the river
        /// before it, and a place at the map's side. Read off the map, so they go with it.</summary>
        public Vector3 SpeedTestSpot(int i)
        {
            BayMap map = World.Map;
            if (i == 2)
                return GodotSpace.ToUnity(BayPlaces.Ashore(map.Landings[0]));
            int field = i == 0 ? 4 : i == 1 ? 0 : 5, best = 0;
            BayPlace p = BayPlaces.Of(map, field);
            float least = float.MaxValue;
            for (int k = 0; k < map.Ways.Length; k++)
            {
                GVec3 w = map.Ways[k];
                if (BayPlaces.FieldAt(map, w.x, w.z) != field)
                    continue;
                float d = i == 1 ? -w.y : (w.x - p.X) * (w.x - p.X) + (w.z - p.Z) * (w.z - p.Z);
                if (d >= least)
                    continue;
                least = d;
                best = k;
            }
            GVec3 at = map.Ways[best];
            return GodotSpace.ToUnity(new GVec3(at.x, at.y + 0.05f, at.z));
        }

        /// <summary>The settings' graphics level counts now (as after a change in the settings).</summary>
        public void ApplyGraphics() => setup?.Apply();
    }
}
