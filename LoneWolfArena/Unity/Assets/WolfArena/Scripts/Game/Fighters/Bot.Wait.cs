// The game's own (Core.Rules/BotWait.cs; Tools/ported_from/brain.txt): a bot of a team waits for the doors of its start room like a
// person, not like a doll. Its body for that: its legs, its knees and where it looks. It knows, hears and decides nothing meanwhile.
using WolfArena.Core;
using WolfArena.Core.Rules;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public partial class Bot : BotWait.IRoom
    {
        readonly BotWait wait = new BotWait();

        /// <summary>It waits for the doors to open: it looks about and walks a step or two, and neither thinks nor hears.</summary>
        public bool Waiting => wait.On;

        /// <summary>What it does meanwhile.</summary>
        public BotWait Wait => wait;

        /// <summary>
        /// From now on it waits, where it stands and as it faces, until the arena holds it still or lets it go (Frozen), or a new round
        /// begins; its own gun comes in `pick` s. The same `seed`, the same acts.
        /// </summary>
        public void WaitForTheDoors(double pick, ulong seed)
        {
            motion.Frozen = false;
            wait.Begin(motion.Position, motion.AimYaw, pick, seed, this);
        }

        // One tick of it, in the place of _think.
        void WaitTick(double delta)
        {
            Arena a = BrainArena();
            wait.Tick(delta, a != null ? a.PrepLeft : 0.0, motion.Position, P.Turn, ref motion.AimYaw);
            motion.Sprinting = false;
            motion.MoveDir = BotSteer.MoveFor(motion.AimYaw, wait.Way) * (float)wait.Stick;
            if (wait.Hop && motion.OnFloor)
                motion.WantJump = true;
            if (wait.Knee != (motion.Stance == MotionStance.Crouch))
                Crouch(wait.Knee);
        }

        bool BotWait.IRoom.Free(GVec3 from, GVec3 to) => !NearAMate(to) && BotWait.Open(world, from, to);

        bool BotWait.IRoom.Crowded(GVec3 at) => NearAMate(at);

        // One of its team stands within a metre of `at`, or is on his way there, or has his own place there.
        bool NearAMate(GVec3 at)
        {
            for (int i = 0; i < Allies.Count; i++)
            {
                FighterBase f = Allies[i];
                if (f == null || !f.IsAlive)
                    continue;
                if (Flat(Pos(f), at) < BotWait.CLEAR_M)
                    return true;
                if (f is Bot b && b.Waiting && (Flat(b.wait.Goal, at) < BotWait.CLEAR_M || Flat(b.wait.Home, at) < BotWait.CLEAR_M))
                    return true;
            }
            return false;
        }
    }
}
