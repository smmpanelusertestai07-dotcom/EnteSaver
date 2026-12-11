// Squad lane (unity/squad STEP 1): the hud lane's read-only view of the player (IHudPlayerView: HudKitContracts.cs; until
// it merges, HudViewShims.cs) over the player's own members: spectating_now, kit_at_death (Player.Spectate.cs),
// last_shot_time on the HUD's clock, can_see, grenade_arc and arc_normal (Player.Items.cs).
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game
{
    public sealed partial class Player : IHudPlayerView
    {
        // the arcs handed to the HUD, one array per length (an arc's length varies a little: no array a frame)
        readonly List<Vector3[]> arcArrays = new List<Vector3[]>();

        IFighterView IHudPlayerView.SpectatingNow() => SpectatingNow() as IFighterView;

        /// <summary>
        /// last_shot_time on the HUD's clock (the registered IClock's TicksMs / 1000, else
        /// Time.realtimeSinceStartupAsDouble): FighterBase's is on FighterBase.Clock; the time since the shot is the
        /// same on both. -99 before the first shot.
        /// </summary>
        double IHudPlayerView.LastShotTime
        {
            get
            {
                if (LastShotTime <= -99.0)
                    return -99.0;
                double hudNow = Services.TryGet<IClock>(out IClock clock)
                    ? clock.TicksMs / 1000.0
                    : Time.realtimeSinceStartupAsDouble;
                return hudNow - (Clock() - LastShotTime);
            }
        }

        bool IHudPlayerView.CanSee(Vector3 point) => CanSee(point);

        Vector3[] IHudPlayerView.GrenadeArc()
        {
            IReadOnlyList<Vector3> points = GrenadeArc();
            int n = points.Count;
            while (arcArrays.Count <= n)
                arcArrays.Add(null);
            Vector3[] a = arcArrays[n] ??= new Vector3[n];
            for (int i = 0; i < n; i++)
                a[i] = points[i];
            return a;
        }
    }
}
