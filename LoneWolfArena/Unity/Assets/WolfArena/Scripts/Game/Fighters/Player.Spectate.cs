// Squad lane (unity/squad STEP 1): scripts/player.gd's eliminated view and victory camera on main (46a80e5): spectating,
// _spectate_wait, spectating_now(), die()'s kit_at_death and spectating = killer with its 1.0 s wait, victory_cam and
// reset_for_round's victory_cam / _watched / spectating reset. _process's camera for them is PlayerCamera.Out.cs's;
// FighterBase.Die calls NoteDeath first, ResetCombat calls ResetTeam.
using System;
using WolfArena.Core;

namespace WolfArena.Game
{
    public sealed partial class Player
    {
        /// <summary>die(): s on the own fall before the camera goes to the killer (_spectate_wait).</summary>
        public const double SPECTATE_WAIT_S = 1.0;

        bool victoryCam;
        double spectateWait;

        /// <summary>
        /// spectating: eliminated: whose view the camera follows (die(): the killer; null: nobody). The team arena sets
        /// it to a teammate still up (team_arena.gd spectate_next, _update_spectate: STEP 2); the wait stays die()'s.
        /// </summary>
        public FighterBase Spectating { get; set; }

        /// <summary>_spectate_wait: s left on the own fall before the camera goes to them.</summary>
        public double SpectateWait => spectateWait;

        /// <summary>
        /// kit_at_death: what this player still carried when eliminated ({"walls", "frags", "medkits"}, whole numbers;
        /// {} until the first elimination): the SPECTATING card shows it. A new round keeps it, as Godot's does.
        /// </summary>
        public GDict KitAtDeath { get; private set; } = new GDict();

        /// <summary>
        /// victory_cam: the match won: the own character plays its victory pose; the camera stays where it is (no orbit
        /// to the front: the reference shows no camera move after the last kill) and the controls stay off
        /// (FighterMatchCombat.PlayVictory sets it).
        /// </summary>
        public bool VictoryCam
        {
            get => victoryCam;
            set
            {
                victoryCam = value;
                if (value && Rig != null)
                    Rig.Owner = this;
            }
        }

        /// <summary>
        /// spectating_now(): whom the camera follows now (null: the own character): the killer, once the fall was shown
        /// (alive, nobody, a killer no longer up or the wait not over: null).
        /// </summary>
        public FighterBase SpectatingNow()
        {
            if (motion.Alive || Spectating == null || !Spectating.IsAlive || spectateWait > 0.0)
                return null;
            return Spectating;
        }

        /// <summary>
        /// player.gd die()'s own part (after put_away_item, before the fighter's): eliminated alive, the kit it carried;
        /// after a moment on the fall the camera follows whoever made the kill, from behind their shoulder (nobody for
        /// a fall, the zone or its own frag).
        /// </summary>
        protected override void NoteDeath(FighterBase killer)
        {
            if (motion.Alive)
            {
                var kit = new GDict(3);
                kit.Add("walls", (long)Shields);
                kit.Add("frags", (long)Grenades);
                kit.Add("medkits", (long)Medkits);
                KitAtDeath = kit;
            }
            Spectating = killer != null && killer != this ? killer : null;
            spectateWait = SPECTATE_WAIT_S;
            if (Rig != null)
                Rig.Owner = this;
        }

        /// <summary>reset_for_round's: no victory view, nobody watched, nobody to spectate (the wait runs out by itself).</summary>
        protected override void ResetTeam()
        {
            base.ResetTeam();
            victoryCam = false;
            Spectating = null;
            if (Rig != null)
                Rig.ForgetWatched();
        }

        /// <summary>_process's: the wait counts down by the frame's `delta` (always), then whom the camera follows now.</summary>
        internal FighterBase SpectateFrame(double delta)
        {
            spectateWait = Math.Max(spectateWait - delta, 0.0);
            return SpectatingNow();
        }
    }
}
