// duelnet lane (STEP 1): scripts/fighter.gd's net part on main (b2353d6; the file's last commit 65f9cbc): held_recently,
// net_arms and net_local, and what remote_fighter.gd (RemoteFighter.cs) and the arena's session code read or set of
// any fighter: pack() of its state (RemotePack), its HP as the other phone reports it, its gunshot and near miss as
// fighter.gd's own shots make them. STEP 2 (arena.gd on main 50e2852): what the arena's session code sets on a fighter
// (_rules_to_fighters: hp_max, rule_speed, rule_jump; _on_sync: global_position and velocity).
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Game
{
    public abstract partial class FighterBase
    {
        /// <summary>
        /// net_local: run on this phone in an online team match (the player; on the host also the bots): its hits on a
        /// fighter the other phone runs (RemoteFighter) are sent there. The team matches over a phone-to-phone session
        /// (TeamArenaNet) are not ported (the match server plays them): never set in the 1 vs 1.
        /// </summary>
        public bool NetLocal;

        readonly List<WeaponDef> netArms = new List<WeaponDef>(3);

        /// <summary>held_recently(index): whether weapon `index` of the kit is in hand (RemoteFighter: or was, a moment ago).</summary>
        public virtual bool HeldRecently(int index) => index == current;

        /// <summary>
        /// net_arms(): the weapons whose numbers bound this fighter's hits as the other phone reports them (the arena's
        /// _max_remote_hit, _remote_hit_allowed): its gun and the fists always, the sidearm while it is (or was a moment
        /// ago) in hand. A reported hit does not say which weapon made it. The list is this fighter's own, filled again
        /// at each call.
        /// </summary>
        public IReadOnlyList<WeaponDef> NetArms()
        {
            netArms.Clear();
            netArms.Add(Gun().Def);
            netArms.Add(Weapons.Def("fists"));
            if (HeldRecently(Weapons.SIDE))
                netArms.Add(Weapons.Def(Weapons.SIDEARM));
            return netArms;
        }

        /// <summary>
        /// RemoteFighter.pack(f, round_index) of this fighter into `state` (RemotePack.STATE_SIZE floats): its feet (the
        /// arena's Godot space), the aim, the stance, the flags (the player's: its body's facing too; UNITY ONLY: its reload
        /// and throw, RemoteFighter.RELOADING, ROUNDS_LEFT and THROWING), the kit's index in hand, the HP and the round.
        /// </summary>
        public void PackState(float[] state, long roundIndex = 1)
        {
            bool isPlayer = this is Player;
            double bodyTurn = this is Player p ? p.BodyTurn : 0.0;
            long flags = RemotePack.Flags(motion.Sprinting, motion.Ads, motion.Healing, motion.OnFloor, motion.Knocked,
                motion.Reviving, isPlayer, bodyTurn)
                | (Weapon().Reloading ? RemoteFighter.RELOADING | (Weapon().Ammo > 0 ? RemoteFighter.ROUNDS_LEFT : 0) : 0) | (throwing ? RemoteFighter.THROWING : 0);
            // TODO(squad): the knock HP while knocked (f.knock_hp if f.knocked), once the team modes keep it; the 1 vs 1
            // never knocks (team -1).
            RemotePack.Pack(state, motion.Position, motion.AimYaw, AimPitch, (int)motion.Stance, flags, current, HpValue,
                roundIndex);
        }

        /// <summary>
        /// hp = value from the other phone (RemoteFighter's states; the arena's death word sets 0): kept as fighter.gd's
        /// SecureNum keeps it (thousandths; a NaN as 0).
        /// </summary>
        public void SetHpFromNet(double value) => hp.SetValue(value);

        /// <summary>
        /// arena.gd _rules_to_fighters on this fighter (duelnet STEP 2): the room's health (hp_max, and the HP now at most
        /// that), movement speed and jump (rule_speed, rule_jump). Today's rules give FighterRules.MAX_HP and 1.
        /// </summary>
        public void SetRoomRules(double hpMax, double speed, double jump)
        {
            HpMax = hpMax;
            motion.RuleSpeed = speed;
            motion.RuleJump = jump;
            hp.SetValue(System.Math.Min(HpValue, HpMax));
        }

        /// <summary>
        /// global_position = pos, velocity = Vector3.ZERO (duelnet STEP 2: arena.gd _on_sync puts this phone's player where
        /// the other phone saw it stand while it was away): `pos` in the parent's (the arena's) own Unity space.
        /// </summary>
        public void NetPlace(Vector3 pos)
        {
            motion.Position = GodotSpace.ToGodot(pos);
            motion.Velocity = default;
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            PublishBody();
        }

        /// <summary>arena.on_gunshot(self) for a shot the other phone fired (RemoteFighter.remote_shot): Gunshot.</summary>
        protected void NetGunshot() => Gunshot?.Invoke(this);

        /// <summary>
        /// _near_miss(arena.player, origin, dir, {"target": target}) for a shot the other phone fired (Unity space): the
        /// whiz when it passed the player's head close by without hitting the player.
        /// </summary>
        protected void NetNearMiss(Vector3 from, Vector3 dir, FighterBase target)
        {
            if (ArenaPlayer() is FighterBase me)
                NearMiss(me, from, dir, new ShotTally { Target = target });
        }
    }
}
