// How a bot moves and turns while it sees nobody (25 Dec, the game's own: Tools/ported_from/brain.txt), by what it knows
// (Core.Rules/BotHunt.cs): it looks round where it came to, goes softly near where it saw or heard somebody, loads in a quiet
// moment and turns before it throws. Godot space, the arena's own; nothing of it allocates.
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    public partial class Bot
    {
        /// <summary>What it saw and heard, and its looks round.</summary>
        public BotHunt Hunt { get; } = new BotHunt();

        GVec3 started;                  // where it began this round
        GVec3 throwAt;                  // where the frag it is about to throw shall go ...
        double throwLeft;               // ... and s it still turns toward it (0: it throws none)

        /// <summary>It turns toward where its frag shall go.</summary>
        public bool TurnsToThrow => throwLeft > 0.0;

        // reset_for_round: it knows nothing of anybody
        void ResetHunt()
        {
            Hunt.ResetForRound();
            started = motion.Position;
            throwLeft = 0.0;
        }

        // The start the others began this round from: the one farther from its own.
        GVec3 HisStart(Arena a)
        {
            GVec3 one = GodotSpace.ToGodot(a.Map.SpawnA), two = GodotSpace.ToGodot(a.Map.SpawnB);
            return started.DistanceTo(one) > started.DistanceTo(two) ? one : two;
        }

        // The place it searches next: often round where it saw or heard somebody last (BotHunt.Near), else anywhere in the hall;
        // never where the flood stands, or will soon.
        GVec3 NextPlace(Arena a)
        {
            GVec3 any = RandomNavPoint(a);
            if (Target == null || rng.Randf() >= BotHunt.NEAR_SHARE)
                return any;
            GVec3 near = NavPoint(BotHunt.Round(Hunt.Near(HisStart(a), Pos(Target)), Difficulty, rng));
            (GVec3 c, double r) = a.ZoneAt(a.Elapsed + BotRules.ZONE_AHEAD_S);
            GVec3 off = near - c;
            off.y = 0f;
            return off.Length() < r - BotRules.ZONE_MARGIN ? near : any;
        }

        // whether a mate is so near that it would be in his way as it stands
        bool InAMatesWay()
        {
            for (int i = 0; i < Allies.Count; i++)
            {
                FighterBase f = Allies[i];
                if (f != null && f.IsAlive && !KnockedOf(f) && Pos(f).DistanceTo(motion.Position) < BotHunt.GIVE_WAY_M)
                    return true;
            }
            return false;
        }

        // A tick of a look round: it stands and turns to one side, then to the other. False: it does not look round (somebody is in
        // sight, a mate wants to get past, or it has something else to do).
        bool LooksRound(double delta)
        {
            if (!Hunt.Looking)
                return false;
            if (SeeTarget || State != BotRules.S.SEARCH || InAMatesWay())
            {
                Hunt.StopLooking();
                return false;
            }
            motion.MoveDir = GVec2.ZERO;
            motion.Sprinting = false;
            FacePoint(EyeG() + BotSteer.Facing(Hunt.Look(delta)) * 5f, delta, BotHunt.LOOK_TURN);
            return true;
        }

        // no sprint near where it saw or heard somebody (its steps would be heard, and he could be round the next corner)
        void GoSoftly()
        {
            if (Hunt.Softly(motion.Position))
                motion.Sprinting = false;
        }

        // A tick of its turn toward where the frag shall go, as fast as it turns in a fight; it throws once it faces there. Somebody
        // comes in sight, or the turn takes too long: it keeps the frag.
        bool TurnToThrow(double delta)
        {
            if (throwLeft <= 0.0)
                return false;
            throwLeft -= delta;
            if (SeeTarget || motion.Healing)
            {
                throwLeft = 0.0;
                return false;
            }
            motion.MoveDir = GVec2.ZERO;
            motion.Sprinting = false;
            if (FacePoint(throwAt + GVec3.UP * 1.0f, delta, 1.0))
            {
                throwLeft = 0.0;
                ThrowGrenade(W(throwAt));
            }
            return true;
        }

        // An empty gun is loaded at once (bot.gd), one less than half full when nobody was in sight for a while.
        void LoadUp()
        {
            WeaponState w = Weapon();
            if (!w.Reloading && (w.Ammo <= 0 || !SeeTarget && !w.Infinite() && Hunt.Loads(w.Ammo, w.Def.Mag, w.Reserve)))
                StartReload();
        }
    }
}
