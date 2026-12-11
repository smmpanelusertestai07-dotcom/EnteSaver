// Brain lane: scripts/bot.gd's moves on main (b2353d6; the file's last commit 3508844). STEP 1: _set_move_world (the
// stick for a direction in the world: BotSteer.MoveFor). STEP 2 brings _move_to (the navigation path: MapNavMesh),
// _blocked, _start_detour and _check_stuck here (Bot.Brain.cs declares them).
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Game
{
    public sealed partial class Bot
    {
        /// <summary>
        /// _set_move_world(dir): the stick that moves the bot along `dir` (Godot space, flat; its length does not matter)
        /// whichever way it aims; at rest for a direction shorter than 0.05.
        /// </summary>
        public void SetMoveWorld(GVec3 dir)
        {
            motion.MoveDir = BotSteer.MoveFor(motion.AimYaw, dir);
        }
    }
}
