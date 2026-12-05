using System;
using UnityEngine;

namespace WolfArena.Game
{
    /// <summary>
    /// A match: scripts/arena.gd at the pin 19eeff1. unity/arena STEP 1b is the TRAINING GROUND's start: _ready builds
    /// the map under the arena (map.build(self)) and _spawn_fighters puts the player at spawn A facing spawn A's yaw
    /// (the TRAINING GROUND plays on the phone: never the guest's end). The phases, rounds, zone, bot, dummy and the
    /// rest of arena.gd come with the later steps.
    /// </summary>
    public sealed class Arena : MonoBehaviour
    {
        public IMapBuilder Map { get; private set; }
        public Player Player { get; private set; }

        /// <summary>An arena under `parent` on `map` (built here), its player seen through `camera`.</summary>
        public static Arena Create(Transform parent, IMapBuilder map, Camera camera)
        {
            if (map == null)
                throw new ArgumentNullException(nameof(map));
            if (camera == null)
                throw new ArgumentNullException(nameof(camera));
            var go = new GameObject("Arena");
            go.transform.SetParent(parent, false);
            var arena = go.AddComponent<Arena>();
            arena.Map = map;
            map.Build(go.transform);
            arena.Player = Player.Create(go.transform, camera);
            arena.Player.ResetForRound(map.SpawnA, map.SpawnAYaw);
            return arena;
        }
    }
}
