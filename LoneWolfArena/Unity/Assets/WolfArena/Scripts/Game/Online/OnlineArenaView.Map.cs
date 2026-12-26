// The mapslot lane: Assets/WolfArena/Scripts/Game/Online/OnlineArenaView.Map.cs, assembly WolfArena.Game (namespace
// WolfArena.Game.Online). The online match's view goes over to another map: its scene was up before the seat came (a search
// of the scene's own), and the room plays elsewhere than the map the scene stands on (TeamArenaNetEntry).
using UnityEngine;

namespace WolfArena.Game.Online
{
    public sealed partial class OnlineArenaView
    {
        /// The match is on `map` from now on (built): its set-up anew (the sun, the quality, the minimap's picture), the flood
        /// over its floors, and the movement world of its shield walls, whose old map's go.
        public void PlayOn(IMapBuilder map)
        {
            if (ReferenceEquals(map, Map))
                return;
            bool up = setup != null, wet = zoneWall != null && zoneWall.Visible;
            setup?.Leave();
            setup = null;
            zoneWall?.Dispose();
            zoneWall = null;
            Map = map;
            wallWorld = null;
            noWallWorld = false;
            if (!up)
                return;
            SetUp();
            zoneWall.Visible = wet;
        }
    }
}
