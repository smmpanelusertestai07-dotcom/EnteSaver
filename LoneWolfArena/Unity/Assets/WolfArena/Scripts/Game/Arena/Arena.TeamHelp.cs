// The game's own (Core.Rules/BotRules.cs; Tools/ported_from/brain.txt): who of a team helps a knocked player up. In the Godot game each bot of
// his team decides for itself, after a second and a half without a sound: in a fight of four against four that hardly comes, and nobody
// does. Here the arena names one of them, twice a second, and the others go on fighting.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    public sealed partial class Arena
    {
        readonly FighterBase[] helperOf = new FighterBase[TeamRules.MAX_FIGHTERS];     // by the slot of the one who is down
        readonly double[] helperT = new double[TeamRules.MAX_FIGHTERS];                 // the Elapsed it was chosen at ...
        readonly bool[] helperAsked = new bool[TeamRules.MAX_FIGHTERS];                 // ... if ever

        /// <summary>
        /// The one bot that helps the knocked fighter `down` up now: whoever revives him already, else the one of his team with the shortest
        /// way to him that can (Bot.CanHelp) and gets there in time (BotRules.HelpsInTime), chosen again every HELPER_S. Null: he is not
        /// down in a fight, or nobody can.
        /// </summary>
        public FighterBase HelperOf(FighterBase down)
        {
            if (!IsTeamArena || down == null || !down.IsAlive || !down.Knocked || Phase != ArenaPhase.Fight)
                return null;
            if (!ReferenceEquals(down.RevivedBy, null))
                return down.RevivedBy;
            int s = down.Slot;
            if (s < 0 || s >= helperOf.Length)
                return null;
            double since = Elapsed - helperT[s];
            if (helperAsked[s] && since >= 0.0 && since < BotRules.HELPER_S)
                return helperOf[s];
            helperAsked[s] = true;
            helperT[s] = Elapsed;
            helperOf[s] = null;
            GVec3 at = down.GodotPosition;
            (GVec3 c, double r) = ZoneAt(Elapsed + BotRules.ZONE_AHEAD_S);
            double off = new GVec3(at.x - c.x, 0f, at.z - c.z).Length(), bleed = down.KnockHp * TeamRules.BLEED_S / TeamRules.KNOCK_HP;
            double best = double.PositiveInfinity;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                if (!(teamFighters[i] is Bot b) || b == down || b.Team != down.Team || !RunsHere(b) || !b.CanHelp)
                    continue;
                if (!BotRules.HelpsInTime(b.GodotPosition.DistanceTo(at), bleed, off, r))
                    continue;                   // (its way is no shorter than that: no path is asked for)
                double way = b.WayTo(at);
                if (way < best && BotRules.HelpsInTime(way, bleed, off, r))
                {
                    best = way;
                    helperOf[s] = b;
                }
            }
            return helperOf[s];
        }
    }
}
