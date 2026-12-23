// lane gap_camera: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchWallSpot.cs, assembly WolfArena.Net.Protocol
// (engine-free, C# 9). WHERE THE ROOM WILL PUT A SHIELD WALL DOWN (server/match/src/core/combat.js ghostSpot, which is
// fighter.gd shield_spot with player.gd wall_distance): along the aim, flat, nearer looking down and farther looking up,
// 0.7 m short of what the map or a wall has in the way, at the thrower's own feet's height, facing along the aim; past
// the thrower's own lying body, in front of a fighter in the way; nowhere when there is no room. The room alone puts the
// wall down (WALL; combat.js wallSpot: this spot on the wire's grid, at most 8 mm from it along each axis, next to a body
// up to 4 cm): this is for the ghost of the wall in hand (Game/Online/MatchControls.WallGhost.cs).
//   - The bodies' rules are the game's own (Core.Rules FighterBodies.WallLeast, WallClearOfBodies) on a roster of this
//     one's own: Other puts each fighter near where the phone draws it, Clear takes them away.
//   - The way ahead (`open`) is the caller's to measure: how far a ray runs free along the flat aim from RayUp over the
//     feet, on the map and the walls (Reach is far enough).
// Units: Godot's space, metres, radians. Allocates nothing once each fighter was there.
// The golden: Goldens/Match/wall_spot.json, made by the server's ghostSpot.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Net.Protocol.Match
{
    /// Where the room will put a shield wall down (see the file's head).
    public sealed class MatchWallSpot
    {
        /// The ray along the aim starts this far over the feet.
        public const double RayUp = 1.0;
        /// How far that ray is worth asking: no wall goes farther (WallDistance's 3.4 m and the 0.6 m it looks past it).
        public const double Reach = 4.0;
        // combat.js ghostSpot: it looks this far past the spot, stands this far short of what it meets, and no nearer than this
        const double Past = 0.6, Short = 0.7, Nearest = 0.9;
        const int MostOthers = 16;         // (a match has at most 8 fighters)

        // (its bodies only: the map is the caller's ray)
        readonly MotionWorld bodies = new MotionWorld();
        readonly int[] ids = new int[MostOthers];
        readonly FighterMotionState[] others = new FighterMotionState[MostOthers];
        int count, had;

        /// No fighter is near any more.
        public void Clear() => count = 0;

        /// A living fighter (down too) with its feet at (x, y, z), in `stance`, its body along `yaw`.
        public void Other(double x, double y, double z, MatchStance stance, double yaw)
        {
            if (count == MostOthers) return;
            int i = count++;
            if (ids[i] == 0) ids[i] = bodies.Bodies.Add();
            ref FighterMotionState o = ref others[i];
            o.BodyId = ids[i];
            o.Alive = true;
            o.Position = new GVec3((float)x, (float)y, (float)z);
            o.Stance = (Stance)(int)stance;
            o.AimYaw = yaw;
            o.ProneYaw = yaw;
        }

        /// The wall the fighter at `feet` in `stance`, its lying body along `lies`, aiming along `yaw` and `pitch`, gets
        /// with the way ahead free for `open` metres: where it stands (it faces along `yaw`); false: none.
        public bool Of(GVec3 feet, MatchStance stance, double lies, double yaw, double pitch, double open, out GVec3 at)
        {
            for (int i = 0; i < had || i < count; i++)
            {
                if (i >= count) others[i].Alive = false;
                bodies.Bodies.Publish(in others[i]);
            }
            had = count;
            var own = new FighterMotionState { Position = feet, Stance = (Stance)(int)stance, ProneYaw = lies, Alive = true };
            var along = new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw));
            at = default;
            double least = FighterBodies.WallLeast(bodies, in own, along);
            double d = Math.Max(GrenadeRules.WallDistance(GMath.Clampf(pitch, MatchProtocol.PitchMin, MatchProtocol.PitchMax)), least);
            if (open < d + Past) d = GMath.Clampf(open - Short, Nearest, d);
            if (d < least || !FighterBodies.WallClearOfBodies(bodies, in own, along, least, ref d)) return false;
            at = new GVec3((float)(feet.x + along.x * d), feet.y, (float)(feet.z + along.z * d));
            return true;
        }
    }
}
