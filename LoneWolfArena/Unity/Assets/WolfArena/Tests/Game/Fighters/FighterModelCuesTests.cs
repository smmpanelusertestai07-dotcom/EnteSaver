using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using C = WolfArena.Core.Rules.Character.CharacterClips;
using Gait = WolfArena.Core.Rules.Character.CharacterGait;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The integration (unity/integrate): the combat lane's fight plays its actions on the chars lane's character model
    /// where fighter.gd calls character_model.gd (FighterBase.Model): set_loadout and await_pick dress the hands,
    /// switch_weapon plays the swap, start_reload the reload, take_damage the flinch, start_heal / cancel_heal the heal
    /// with its kit, a shot its kick, a punch a jab, throw_grenade the toss, die the death and reset_for_round the revive;
    /// arena.gd _conclude's player.model.play_victory() (FighterMatchCombat.PlayVictory) the cheer. The bot's model too.
    /// </summary>
    public class FighterModelCuesTests : ArenaFightFixture
    {
        static CharacterModel ModelOf(FighterBase f)
        {
            CharacterModel m = f.Model;
            Assert.That(m, Is.Not.Null, f.name + " drawn as the character model");
            return m;
        }

        // The fighter's tick to its model (update_locomotion) and a frame of the model's tree (the one-shots start).
        static void Frames(CharacterModel m, int n)
        {
            for (int i = 0; i < n; i++)
            {
                m.Tick(GVec2.ZERO, Stance.Stand, true, false, false, 1.0 / 60.0);
                m.Animate(1f / 60f);
            }
        }

        [Test]
        public void TheLoadoutThePickRoundAndASwapDressTheHands()
        {
            Player p = arena.Player;
            CharacterModel m = ModelOf(p);
            Assert.That(m.WeaponId, Is.EqualTo("weapon_ar"), "the round's pick in the hands");
            p.SetLoadout("smg");
            Assert.That(m.WeaponId, Is.EqualTo("weapon_smg"), "set_loadout: model.equip_weapon(the gun's model)");
            Assert.That(m.BackModel, Is.EqualTo("weapon_smg"), "model.back_model: the round's gun");
            p.AwaitPick();
            Assert.That(m.WeaponId, Is.EqualTo(""), "await_pick: model.empty_hands()");
            Assert.That(m.Holster, Is.Null, "nothing on the back either");
            p.SetLoadout("ar");
            Assert.That(m.WeaponId, Is.EqualTo("weapon_ar"), "the pick lands");
            Frames(m, 2);
            p.SwitchWeapon(Weapons.SIDE);
            Assert.That(m.Locomotion.PendingEquip, Is.EqualTo("weapon_sidearm"), "switch_weapon: model.play_swap(model, equip)");
            Assert.That(m.WeaponId, Is.EqualTo("weapon_ar"), "the sidearm comes once the gun is on the back, not before");
            Frames(m, 1);
            Assert.That(m.Locomotion.Work.Stow, Is.GreaterThan(0.0), "the gun is on its way there");
        }

        [Test]
        public void TheReloadTheFlinchAndTheHealPlayOnTheModel()
        {
            Player p = arena.Player;
            Bot b = arena.Bot;
            CharacterModel m = ModelOf(p);
            T tree = m.Locomotion.Tree;
            Frames(m, 2);
            p.Gun().Ammo = 3;
            Assert.That(p.StartReload(), Is.True);
            Frames(m, 1);
            Assert.That(tree.ShotActive(T.ShotReload), Is.True, "start_reload: model.play_reload(the gun's reload time)");
            Assert.That(p.TakeDamage(20.0, "body", b, b.transform.position), Is.GreaterThan(0.0));
            Frames(m, 1);
            Assert.That(m.Locomotion.Flinch.Forward, Is.LessThan(0.0), "take_damage: model.play_hit(), the flinch");
            Assert.That(p.StartHeal(), Is.True);
            Assert.That(m.Locomotion.Healing, Is.True, "start_heal: model.play_heal(true)");
            Assert.That(m.KitShown, Is.True, "the medkit in the left hand");
            p.CancelHeal();
            Assert.That(m.Locomotion.Healing, Is.False, "cancel_heal: model.play_heal(false)");
            Assert.That(m.KitShown, Is.False, "the kit put away");
        }

        [Test]
        public void TheShotThePunchAndTheThrowPlayOnTheModel()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            CharacterModel m = ModelOf(p);
            Frames(m, 2);
            double kick = m.Locomotion.Kick;
            p.Weapon().Cooldown = 0.0;
            Assert.That(p.PerformShot(p.EyePosition(), p.AimForward()), Is.True, "a shot");
            Assert.That(m.Locomotion.Kick, Is.GreaterThan(kick), "perform_shot: model.on_fire(), the gun's kick");
            Assert.That(m.GunUp(), Is.True, "the gun up along the aim");
            p.SwitchWeapon(Weapons.FISTS);
            p.Weapon().Cooldown = 0.0;
            bool left = m.Locomotion.PunchLeft;
            Assert.That(p.PerformShot(p.EyePosition(), p.AimForward()), Is.True, "a punch");
            Assert.That(m.Locomotion.PunchLeft, Is.Not.EqualTo(left), "_melee: model.on_punch(), a jab with the other hand");
            p.SwitchWeapon(Weapons.GUN);
            Frames(m, 2);
            Assert.That(p.ThrowGrenade(), Is.True);
            Frames(m, 1);
            Assert.That(m.Locomotion.Tree.ShotActive(T.ShotThrow), Is.True, "throw_grenade: model.play_throw()");
            Assert.That(m.WeaponShown, Is.True, "the gun stays with him");
            Assert.That(m.Locomotion.Work.Throwing, Is.GreaterThan(0.0), "in the left hand");
        }

        /// <summary>The clips go by the fighters' clock (FighterBase.Clock; Godot has one clock for both), so a test's time drives them
        /// too: the gun comes down again READY_HOLD s after a shot, and at a swap the other gun is in the hand once the first one is
        /// on the back, however long the machine takes.</summary>
        [Test]
        public void TheClipsGoByTheFightersClock()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            CharacterModel m = ModelOf(p);
            Assert.That(m.GunUp(), Is.True, "up as the round starts");
            now += 0.51;                                    // (the first half second)
            Assert.That(m.GunUp(), Is.False, "carried low");
            p.Weapon().Cooldown = 0.0;
            Assert.That(p.PerformShot(p.EyePosition(), p.AimForward()), Is.True, "a shot");
            now += Gait.READY_HOLD - 0.01;
            Assert.That(m.GunUp(), Is.True, "the gun up along the aim for READY_HOLD s");
            now += 0.02;
            Assert.That(m.GunUp(), Is.False, "then down again");
            p.SwitchWeapon(Weapons.SIDE);
            Frames(m, 30);
            Assert.That(m.WeaponId, Is.EqualTo("weapon_ar"), "no time has gone by: it waits for the gun to be on the back");
            now += 2.0;
            Frames(m, 1);
            Assert.That(m.WeaponId, Is.EqualTo("weapon_sidearm"), "past it");
        }

        [Test]
        public void TheDeathTheReviveAndTheVictoryPlayOnTheModels()
        {
            Player p = arena.Player;
            Bot b = arena.Bot;
            CharacterModel m = ModelOf(p);
            CharacterModel bm = ModelOf(b);
            b.Die(p);
            Assert.That(bm.Locomotion.Dead, Is.True, "die: model.play_death()");
            Assert.That(bm.Fall, Is.Not.Null, "he falls by his own weight (no clip: FallTests)");
            Assert.That(bm.Locomotion.TreeActive, Is.False, "and the tree poses him no more");
            Assert.That(bm.WeaponShown, Is.True, "the gun falls with him");
            b.ResetForRound(map.SpawnB, map.SpawnBYaw);
            Assert.That(bm.Locomotion.Dead, Is.False, "reset_for_round: model.revive()");
            Assert.That(bm.Fall, Is.Null, "on his feet again");
            Assert.That(bm.Locomotion.TreeActive, Is.True, "the tree poses the body again");
            Assert.That(bm.Playback.Enabled, Is.False);
            Assert.That(bm.WeaponId, Is.EqualTo("weapon_ar"), "then set_loadout: the round's gun in the hands");
            new FighterMatchCombat().PlayVictory(p);
            Assert.That(m.Playback.Current, Is.EqualTo(C.Victory), "arena.gd _conclude: player.model.play_victory()");
            Assert.That(m.Locomotion.ShowWeapon, Is.False, "the gun goes away");
            p.ResetForRound(map.SpawnA, map.SpawnAYaw);
            Assert.That(m.Playback.Enabled, Is.False, "revive() undoes play_victory");
            Assert.That(m.Locomotion.ShowWeapon, Is.True);
        }
    }
}
