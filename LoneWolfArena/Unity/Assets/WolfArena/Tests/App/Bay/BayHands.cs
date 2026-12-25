// A beginner's hands for the player's man in a match that plays itself: the match's head says where to and at whom, the hands
// turn slowly, aim beside, fire long bursts, reload late and take what lies in the list. (For the matches played by a test.)
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.Bay;

namespace WolfArena.App.Tests
{
    [DefaultExecutionOrder(-4)]                                   // (after the match's tick, before the player's)
    public sealed class BayHands : MonoBehaviour
    {
        public BayMatch Match;
        /// <summary>How far beside he aims (degrees, one sigma), how fast he turns (rad/s), s until he fires at one he sees.</summary>
        public double Off = 3.0, Turn = 3.4, Reaction = 0.6;
        /// <summary>Shots he fired and what of them hit, for the table.</summary>
        public int Stuck;

        readonly Pcg32 rng = new Pcg32();
        double offYaw, offPitch, offIn, seen, burst, side = 1.0, sideIn, stuckIn, aside;
        GVec3 was;
        int tries;

        public static BayHands On(BayMatch match, ulong seed)
        {
            var h = match.gameObject.AddComponent<BayHands>();
            h.Match = match;
            h.rng.Seed = seed;
            match.Me.Led = true;
            return h;
        }

        double Normal() => (rng.Randf() + rng.Randf() + rng.Randf() + rng.Randf() - 2.0) * 1.73;

        void FixedUpdate()
        {
            Player you = Match.You;
            BayMan m = Match.Me;
            const double dt = FighterMotion.Dt;
            if (!m.Alive || Match.InBoats || Match.Ended != BayEnd.None)
            {
                if (you.Firing)
                    you.SetFiring(false);
                return;
            }
            GVec3 at = GodotSpace.ToGodot(you.transform.localPosition);
            Hold(you, m);
            bool walks = Match.Town.Next(m, out GVec3 to), fights = m.Do == BayDo.Fight && m.Foe != null && m.Foe.Alive;
            if (m.Do == BayDo.Heal && !fights)
            {
                you.MoveDir = Vector2.zero;
                if (!you.Healing && you.Medkits > 0)
                    you.UseMedkit();
                return;
            }
            double wantYaw = you.AimYaw, wantPitch = 0.0;
            if (fights)
            {
                seen += dt;
                offIn -= dt;
                if (offIn <= 0.0)
                {
                    offIn = rng.RandfRange(0.25, 0.5);
                    offYaw = Normal() * Off * Mathf.Deg2Rad;
                    offPitch = Normal() * Off * 0.6 * Mathf.Deg2Rad;
                }
                GVec3 d = m.Foe.At - at;
                wantYaw = System.Math.Atan2(-d.x, -d.z) + offYaw;
                wantPitch = System.Math.Atan2(m.Foe.At.y + 1.15 - at.y - 1.5, System.Math.Sqrt(d.x * d.x + d.z * d.z)) + offPitch;
            }
            else
            {
                seen = 0.0;
                if (walks)
                    wantYaw = System.Math.Atan2(-(to.x - at.x), -(to.z - at.z));
                else
                    wantYaw = m.Turn;
            }
            double by = GMath.AngleDifference(you.AimYaw, wantYaw), most = Turn * dt;
            you.AimYaw += System.Math.Max(-most, System.Math.Min(most, by));
            you.AimPitch += System.Math.Max(-most, System.Math.Min(most, wantPitch - you.AimPitch));

            burst -= dt;
            bool fire = fights && seen > Reaction && System.Math.Abs(by) < 0.12 && !you.Reloading && you.Weapon().Ammo > 0 && burst > 0.0;
            if (fights && burst < -0.35)
                burst = rng.RandfRange(0.5, 1.1);
            if (fire != you.Firing)
                you.SetFiring(fire);
            if (you.Weapon().Ammo <= 0 && !you.Reloading && you.Weapon().Reserve > 0)
                you.DoReload();

            var go = new Vector2();
            if (walks && (!fights || m.Goes))
            {
                GVec3 d = to - at;
                float up = d.y;
                d.y = 0f;
                if (m.Walking && d.Length() < 0.6 && System.Math.Abs(up) < 1.7)
                {
                    m.PathI++;
                    tries = 0;
                }
                if (aside > 0.0)
                {
                    aside -= dt;
                    d = new GVec3(-d.z * (float)side + d.x * 0.3f, 0f, d.x * (float)side + d.z * 0.3f);
                }
                go = Stick(you.AimYaw, d);
                stuckIn += dt;
                if (stuckIn > 0.8)
                {
                    stuckIn = 0.0;
                    if (at.DistanceTo(was) > 0.6)
                        tries = 0;
                    else if (++tries % 2 == 1)
                        you.DoJump();
                    else if (tries < 8)
                    {
                        side = -side;
                        aside = 0.5;
                    }
                    else
                    {
                        tries = 0;
                        Stuck++;
                        m.WantGoal = m.Goal;
                    }
                    was = at;
                }
            }
            else if (fights)
            {
                sideIn -= dt;
                if (sideIn <= 0.0)
                {
                    sideIn = rng.RandfRange(0.5, 1.4);
                    side = rng.Randf() < 0.3 ? 0.0 : -System.Math.Sign(side + 0.1);
                }
                go = new Vector2((float)side, 0f);
            }
            you.MoveDir = go;
            you.SetSprint(walks && !fights && go.y > 0.7f);
        }

        // the gun with rounds in his hands, the better one of his list into them
        void Hold(Player you, BayMan m)
        {
            if (you.Weapon().Ammo + you.Weapon().Reserve <= 0 || you.Current == Weapons.FISTS)
                foreach (int slot in new[] { Weapons.GUN, Weapons.SIDE })
                    if (BayLoot.GunWorth(you.WeaponId(slot)) > 0 && you.WeaponAt(slot).Ammo + you.WeaponAt(slot).Reserve > 0)
                        you.SelectWeapon(slot);
            for (int i = 0; i < Match.ListCount; i++)
            {
                BayThing t = Match.Listed(i);
                int a = BayLoot.GunWorth(m.GunA), b = BayLoot.GunWorth(m.GunB);
                if (!t.There || t.Ammo + t.Reserve <= 0 || (a > 0 && b > 0 && BayLoot.GunWorth(t.Gun) <= System.Math.Min(a, b)) || t.Gun == m.GunA || t.Gun == m.GunB)
                    continue;
                if (a > 0 && b > 0)
                    you.SelectWeapon(a <= b ? Weapons.GUN : Weapons.SIDE);
                Match.TakeListed(i);
                break;
            }
        }

        static Vector2 Stick(double yaw, GVec3 d)
        {
            double n = System.Math.Sqrt(d.x * d.x + d.z * d.z);
            if (n < 0.01)
                return Vector2.zero;
            double fx = -System.Math.Sin(yaw), fz = -System.Math.Cos(yaw);
            return new Vector2((float)((d.x * -fz + d.z * fx) / n), (float)((d.x * fx + d.z * fz) / n));
        }
    }
}
