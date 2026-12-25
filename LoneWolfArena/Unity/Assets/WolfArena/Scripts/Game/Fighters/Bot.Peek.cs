// A bot's fight from behind a cover (25 Dec, the game's own: Core.Rules/BotPeek.cs, Tools/ported_from/brain.txt): the cover near it, the
// side it looks out from, and its steps. Godot space, the arena's own; the hall is asked (a dozen rays at most) only when it goes there,
// and nothing of it allocates.
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game.World;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public partial class Bot
    {
        /// <summary>Its fight from behind a cover.</summary>
        public BotPeek Peek { get; } = new BotPeek();

        // So near (m) it is where a step goes to; from here on it goes straight to its cover (the path ends some way off); how high its
        // head and its middle are over its feet as it stands (m), how far a place may lie off the mesh or above it, and how far from a
        // mate and from the cover he has.
        const double THERE_M = 0.25, STRAIGHT_M = 1.3, OFF_M = 0.35, UP_M = 0.8, MATE_M = 1.5;
        const float HEAD_M = 1.55f, MIDDLE_M = 1.1f;
        const int COVER_RAYS = 12;

        // A tick of a fight in the open: whether it goes behind a cover from now on.
        bool GoesToCover(double delta, double dist)
        {
            double chance = Level == BotRules.FIRST ? 0.0 : BotPeek.CHANCE[Difficulty];
            WeaponState gun = Weapon();
            if (!Peek.Wants(delta, gun.Ammo <= 0 && !gun.Infinite(), LastAttackedTime, dist, chance, rng))
                return false;
            GVec3 cover = NearCover();
            if (cover == GVec3.INF)
                return false;
            Peek.Go(cover);
            if (motion.Stance != MotionStance.Stand)
                TakeStance(MotionStance.Stand);
            return true;
        }

        // The arena's cover point within COVER_M that hides it from its target, on its own floor, not too near to him, out of the
        // flood and no mate's: the nearest and farthest from him first (_find_cover's score). INF: none.
        GVec3 NearCover()
        {
            Arena a = BrainArena();
            if (a == null || Target == null)
                return GVec3.INF;
            GVec3 best = GVec3.INF, his = Pos(Target);
            double bestScore = double.PositiveInfinity;
            Vector3 eye = Target.EyePosition();
            (GVec3 c, double r) = a.ZoneAt(a.Elapsed + BotRules.ZONE_AHEAD_S);
            IReadOnlyList<Vector3> pts = a.Map.CoverPoints;
            int rays = 0;
            for (int i = 0; i < pts.Count && rays < COVER_RAYS; i++)
            {
                GVec3 p = GodotSpace.ToGodot(pts[i]);
                double d = motion.Position.DistanceTo(p), from = p.DistanceTo(his);
                double score = d - from * 0.3;
                if (d > BotPeek.COVER_M || from < BotPeek.HIS_M || score >= bestScore || GMath.Absf(p.y - motion.Position.y) > UP_M
                    || Flat(p, c) > r - BotRules.ZONE_MARGIN || AMateHas(p))
                    continue;
                rays++;
                if (!SightBlocked(eye, W(p + GVec3.UP * MIDDLE_M)))
                    continue;
                bestScore = score;
                best = p;
            }
            return best;
        }

        // whether a mate stands at this cover, or fights from it
        bool AMateHas(GVec3 cover)
        {
            for (int i = 0; i < Allies.Count; i++)
            {
                FighterBase f = Allies[i];
                if (f != null && f.IsAlive && (Flat(Pos(f), cover) < MATE_M || f is Bot b && b.Peek.On && Flat(b.Peek.Cover, cover) < MATE_M))
                    return true;
            }
            return false;
        }

        // Where it looks out from: the cover's own place when that is low (it stands up there), else a step to the side that shows it the
        // place where it saw him last, the strafe's side first. INF: neither does.
        GVec3 LookOut()
        {
            Vector3 there = W(LastSeenPos + GVec3.UP * 1.3f);
            if (!SightBlocked(W(Peek.Cover + GVec3.UP * HEAD_M), there))
                return Peek.Cover;
            GVec3 way = LastSeenPos - Peek.Cover;
            way.y = 0f;
            way = way.Normalized();
            var side = new GVec3(-way.z, 0f, way.x) * (StrafeDir >= 0.0 ? 1f : -1f);
            Vector3 low = W(Peek.Cover + GVec3.UP * 0.6f);
            for (int i = 0; i < 4; i++)
            {
                double m = i < 2 ? BotPeek.OUT_M : BotPeek.OUT_FAR_M;
                GVec3 to = side * (i % 2 == 0 ? 1f : -1f), p = Peek.Cover + to * (float)m;
                if (SightBlocked(W(p + GVec3.UP * HEAD_M), there) || Trace(low, WDir(to), (float)m + 0.35f, BlockMask, out _)
                    || Flat(NavPoint(p), p) > OFF_M)
                    continue;
                return p;
            }
            return GVec3.INF;
        }

        // A tick of its fight from behind a cover. False: it has none (any more), and this tick is one of a fight in the open.
        bool FightsFromCover(double delta)
        {
            if (!Peek.On)
                return false;
            if (Target == null || !Target.IsAlive || KnockedOf(Target))
            {
                Peek.Stop();
                return false;
            }
            WeaponState gun = Weapon();
            BotPeek.P was = Peek.Phase;
            GVec3 goal = was == BotPeek.P.OUT ? Peek.Out : Peek.Cover;
            bool there = goal != GVec3.INF && Flat(motion.Position, goal) < THERE_M;
            bool over = false;
            if (was == BotPeek.P.FIRE && SeeTarget)
            {
                double pause = burstPause;
                AimAndShoot(delta);
                over = burstPause > pause;
            }
            BotPeek.P now = Peek.Step(delta, there, SeeTarget, gun.Reloading, gun.Ammo <= 0 && !gun.Infinite(), LastAttackedTime, over,
                Flat(motion.Position, SeeTarget ? Pos(Target) : LastSeenPos), rng);
            if (now != was)
                Turns(now);
            motion.Sprinting = false;
            GVec3 his = SeeTarget ? G(Target.ChestPosition()) : LastSeenPos + GVec3.UP * 1.3f;
            switch (Peek.Phase)
            {
                case BotPeek.P.IN:
                    if (Flat(motion.Position, Peek.Cover) < STRAIGHT_M)
                        SetMoveWorld(Peek.Cover - motion.Position);
                    else
                        MoveTo(Peek.Cover, delta);
                    if (SeeTarget)
                        AimAndShoot(delta);
                    else
                        FacePoint(his, delta, 0.8);
                    return true;
                case BotPeek.P.BEHIND:
                    motion.MoveDir = GVec2.ZERO;
                    FacePoint(his, delta, 0.6);
                    if (!gun.Reloading && !gun.Infinite() && gun.Ammo < gun.Def.Mag * BotHunt.LOAD_UNDER && gun.Reserve > 0)
                        StartReload();
                    return true;
                case BotPeek.P.OUT:
                    SetMoveWorld(Peek.Out - motion.Position);
                    if (SeeTarget)
                        AimAndShoot(delta);
                    else
                        FacePoint(his, delta, 1.0);
                    return true;
                case BotPeek.P.FIRE:
                    motion.MoveDir = GVec2.ZERO;
                    if (!SeeTarget)
                        FacePoint(his, delta, 1.0);
                    return true;
                case BotPeek.P.BACK:
                    SetMoveWorld(Peek.Cover - motion.Position);
                    FacePoint(his, delta, 1.0);
                    return true;
            }
            return false;               // (over: where he is it looks for him, or fights on)
        }

        // What it does now is another than a tick ago: low behind a low cover, up again to look out; and where it looks out from.
        void Turns(BotPeek.P now)
        {
            if (now == BotPeek.P.BEHIND)
            {
                if (!SightBlocked(Target.EyePosition(), W(Peek.Cover + GVec3.UP * HEAD_M)))
                    Crouch(true);
                return;
            }
            if (motion.Stance != MotionStance.Stand)
                TakeStance(MotionStance.Stand);
            if (now != BotPeek.P.OUT)
                return;
            Peek.Out = LookOut();
            burstPause = 0.0;
            burstLeft = 0;
            if (Peek.Out == GVec3.INF)
                Peek.Stop();
        }
    }
}
