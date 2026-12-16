// duelnet lane (STEP 2): when net_grenade goes out in the 1 vs 1 against another phone (scripts/fighter.gd on main,
// 50e2852: _release_grenade calls the arena's net_grenade(pos, vel) with the frag's launch). FighterBase has no call to
// the arena there (the combat lane's file: TODO(combat), a release event on FighterBase replaces this watch), so the
// arena looks after its player's throws from a tick of its own that runs after the fighters' and before the engine's
// physics step: the frag that left the hand in this tick is still where it left it, as fast.
using UnityEngine;

namespace WolfArena.Game
{
    /// <summary>
    /// The online arena's physics tick after the fighters' (Arena -1, Player 0, Bot and RemoteFighter 1; this 2) and
    /// before the physics step moves anything: a throw of the player's that ended in this tick sends its frag
    /// (net_grenade) at its launch's place and speed. On the arena's own object while it plays over a session.
    /// </summary>
    [DefaultExecutionOrder(2)]
    public sealed class ArenaNetWatch : MonoBehaviour
    {
        Arena arena;

        /// <summary>The watch of `arena`, on the arena's object.</summary>
        internal static ArenaNetWatch Attach(Arena arena)
        {
            var watch = arena.gameObject.AddComponent<ArenaNetWatch>();
            watch.arena = arena;
            return watch;
        }

        void FixedUpdate()
        {
            Tick();
        }

        /// <summary>One tick of the watch (play mode: after the fighters' FixedUpdate; the tests: after their ticks).</summary>
        public void Tick()
        {
            if (arena != null)
                arena.NetWatchFrags();
        }
    }
}
