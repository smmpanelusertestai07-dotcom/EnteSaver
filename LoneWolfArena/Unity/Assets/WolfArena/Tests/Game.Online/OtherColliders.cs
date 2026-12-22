// Tests only: Assets/WolfArena/Tests/Game.Online/OtherColliders.cs, assembly WolfArena.Game.Online.Tests (PlayMode).
// What else is solid in the world while a test runs. The PlayMode tests share one physics world, and a test before may
// leave its scene loaded (TeamArenaNetSceneTests: the match's map): a view, a line of sight or a place for a wall
// measured among its walls is another one. The classes that measure these put such colliders aside for the test.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.Game.Online.Tests
{
    /// The colliders of others, off from PutAside (before the test builds its own) to PutBack.
    sealed class OtherColliders
    {
        readonly List<Collider> off = new List<Collider>();

        public void PutAside()
        {
            off.Clear();
            foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!c.enabled)
                    continue;
                c.enabled = false;
                off.Add(c);
            }
            if (off.Count > 0)
                TestContext.WriteLine(off.Count + " colliders of other tests put aside, the first " + off[0].name + " in the scene "
                    + off[0].gameObject.scene.name);
        }

        public void PutBack()
        {
            foreach (Collider c in off)
                if (c != null)
                    c.enabled = true;
            off.Clear();
        }
    }
}
