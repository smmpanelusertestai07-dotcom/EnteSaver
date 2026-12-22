using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    /// <summary>
    /// team_arena.gd _update_shadow_cut, for a team match offline (Arena.Team.cs) and online (OnlineFighters): at LOW and
    /// MEDIUM (graphics 0 / 1) the other fighters farther than SHADOW_CUT_M from the camera cast no shadow, looked at every
    /// SHADOW_CUT_S. A cut fighter's meshes are looked at again each time (a gun picked later brings new ones), and only
    /// the meshes cut here get their shadows back. Allocates nothing once each fighter's meshes were cut.
    /// </summary>
    public sealed class ShadowCut
    {
        static readonly List<Renderer> Scan = new List<Renderer>();

        readonly bool[] cut;                                            // _shadow_cut: slot -> its shadow is cut
        readonly HashSet<Renderer> meshes = new HashSet<Renderer>();    // the meshes' "lw_shadow_cut" meta
        double wait;                                                    // _shadow_t

        public ShadowCut(int slots) => cut = new bool[slots];

        /// <summary>`delta` s on: whether it is time to look at the fighters again.</summary>
        public bool Due(double delta)
        {
            wait -= delta;
            if (wait > 0.0)
                return false;
            wait = TeamRules.SHADOW_CUT_S;
            return true;
        }

        /// <summary>Whether the graphics level cuts far shadows at all (LOW and MEDIUM).</summary>
        public static bool Wanted => GV.Int(Arena.Setting("graphics")) <= 1;

        /// <summary>The fighter in `slot`, drawn as `body` and standing at `at`, looked at from the camera's place `eye`;
        /// `wanted`: Wanted, asked once for all of them.</summary>
        public void Look(int slot, Transform body, Vector3 at, Vector3 eye, bool wanted)
        {
            if (body == null || (uint)slot >= (uint)cut.Length)
                return;
            bool far = wanted && Vector3.Distance(at, eye) > TeamRules.SHADOW_CUT_M;
            if (!far && !cut[slot])
                return;
            cut[slot] = far;
            body.GetComponentsInChildren(true, Scan);
            for (int k = 0; k < Scan.Count; k++)
            {
                Renderer r = Scan[k];
                if (far && r.shadowCastingMode == ShadowCastingMode.On)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    meshes.Add(r);
                }
                else if (!far && meshes.Remove(r))
                {
                    r.shadowCastingMode = ShadowCastingMode.On;
                }
            }
            Scan.Clear();
        }

        /// <summary>Whether the shadow of the fighter in `slot` is cut now.</summary>
        public bool IsCut(int slot) => (uint)slot < (uint)cut.Length && cut[slot];
    }
}
