using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The items (combat lane STEP 2: player.gd's use_shield, quick_wall, use_grenade, _take_item, _use_ready_item and
    /// set_firing's item branch, fighter.gd's throw_grenade and _release_grenade, grenade.gd's blast, on main 041233d) in
    /// the greybox's counted match: the grenade taken in hand, held on FIRE and thrown as FIRE is let go, leaving the hand
    /// THROW_RELEASE s later at grenade_launch(); QUICK WALL's wall at once, ahead along the aim; nothing in the prep;
    /// the blast's damage through the vest (blast_at at the chest's distance) with the thrower's stats, report, the
    /// bot's flinch and the player's shake; a blast the map hides, a cosmetic one, a wall in its radius.
    /// </summary>
    public class PlayerItemsTests : ArenaFightFixture
    {
        static Grenade[] Grenades() => Object.FindObjectsByType<Grenade>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        [Test]
        public void TheGrenadeInHandIsThrownAsFireIsLetGo()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            int tosses = 0;
            p.ThrowPlayed += () => tosses++;
            p.UseGrenade();
            Assert.That(p.ReadyItem, Is.EqualTo("grenade"));
            Assert.That(audio.Calls.Last(), Is.EqualTo("Play ui_select -10"));
            Assert.That(p.ActsAlongAim(), Is.True, "an item in hand faces the crosshair");
            p.SetFiring(true);
            Assert.That(p.ItemHeld, Is.True, "FIRE holds it (the aim, the arc)");
            Assert.That(p.Firing, Is.False, "no shot");
            p.Tick();
            Assert.That(p.Ammo, Is.EqualTo(30));
            Assert.That(p.Grenades, Is.EqualTo(1));
            p.SetFiring(false);
            Assert.That(p.ReadyItem, Is.EqualTo(""), "let go: thrown");
            Assert.That(p.ItemHeld, Is.False);
            Assert.That(p.Throwing, Is.True);
            Assert.That(p.Grenades, Is.Zero);
            Assert.That(tosses, Is.EqualTo(1), "the toss plays");
            Assert.That(p.ActsAlongAim(), Is.True, "a throw on its way faces the crosshair");
            for (int i = 0; i < 25; i++)
                p.Tick();
            Assert.That(Grenades(), Is.Empty, "THROW_RELEASE (0.43 s) is not over after 25 ticks");
            Assert.That(p.Throwing, Is.True);
            p.Tick();
            Assert.That(p.Throwing, Is.False);
            Grenade[] thrown = Grenades();
            Assert.That(thrown.Length, Is.EqualTo(1), "out of the hand on the 26th tick");
            Grenade g = thrown[0];
            Assert.That(g.Thrower, Is.SameAs(p));
            Assert.That(g.transform.parent, Is.SameAs(p.transform.parent), "under the arena (the current scene)");
            Assert.That(g.gameObject.layer, Is.EqualTo(Layers.Grenade));
            Assert.That(g.Fuse, Is.EqualTo(GrenadeRules.FUSE));
            p.GrenadeLaunch(out Vector3 pos, out Vector3 vel);
            Near(g.Body.position, pos, 1e-5f, "grenade_launch()'s place");
            Near(g.Body.linearVelocity, vel, 1e-4f, "grenade_launch()'s velocity");
            Assert.That(audio.Calls, Does.Contain("PlayAt grenade_throw -4"));
            p.UseGrenade();
            Assert.That(p.ReadyItem, Is.EqualTo(""), "none left");
        }

        [Test]
        public void TheSameButtonOrAWeaponPutsTheItemAway()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            p.UseGrenade();
            p.UseGrenade();
            Assert.That(p.ReadyItem, Is.EqualTo(""), "the same button again");
            p.UseGrenade();
            p.SelectWeapon(Weapons.SIDE);
            Assert.That(p.ReadyItem, Is.EqualTo(""), "a weapon");
            p.UseGrenade();
            p.SetFiring(true);
            p.CancelInput();
            Assert.That(p.ItemHeld, Is.False, "cancel_input lets go of FIRE ...");
            Assert.That(p.ReadyItem, Is.EqualTo("grenade"), "... the item stays in hand");
            p.SetFiring(false);
            Assert.That(p.Throwing, Is.False, "no throw on that release");
            Assert.That(p.Grenades, Is.EqualTo(1));
            p.ToggleAds();
            Assert.That(p.Ads, Is.False, "no sight with an item in hand");
        }

        /// The X beside the left throw button: put away while FIRE is held, the grenade stays in the bag, whatever finger lets go then.
        [Test]
        public void AnItemPutAwayWhileFireIsHeldIsNotThrown()
        {
            IPlayerControls p = arena.Player;
            arena.Player.HoldFire = false;
            p.UseGrenade();
            p.SetFiring(true);
            p.PutAwayItem();
            Assert.That(p.ReadyItem, Is.EqualTo(""));
            p.SetFiring(false);
            Assert.That(arena.Player.Throwing, Is.False, "nothing is thrown");
            Assert.That(p.Grenades, Is.EqualTo(1));
            Assert.That(p.Firing, Is.False);
        }

        [Test]
        public void QuickWallPutsAWallDownAtOnceAheadAlongTheAim()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            int tosses = 0;
            p.ThrowPlayed += () => tosses++;
            int before = ShieldWall.InPlay.Count;
            Assert.That(p.WallDistance(), Is.EqualTo(2.2), "level aim: 2.2 m");
            Vector3 f = p.AimForward();
            Assert.That(p.ShieldSpot(new Vector3(f.x, 0f, f.z), (float)p.WallDistance(), out Vector3 spot, out Vector3 facing), Is.True);
            p.UseShield();
            Assert.That(p.Shields, Is.EqualTo(1));
            Assert.That(ShieldWall.InPlay.Count, Is.EqualTo(before + 1));
            ShieldWall wall = ShieldWall.InPlay[ShieldWall.InPlay.Count - 1];
            Near(wall.transform.position, spot, 1e-4f, "where the ghost would show it");
            Near(wall.transform.forward, facing, 1e-4f, "facing along the aim");
            Assert.That(p.ReadyItem, Is.EqualTo(""), "the gun stays in hand");
            Assert.That(tosses, Is.EqualTo(1));
            Assert.That(audio.Calls, Does.Contain("PlayAt shield_deploy 0"));
            p.AimPitch = -0.6;
            Assert.That(p.WallDistance(), Is.EqualTo(Math.Max(2.2 + -0.6 * 180.0 / Math.PI * 0.05, 1.2)).Within(1e-12),
                "nearer looking down");
            Assert.That(p.QuickWall(), Is.True);
            Assert.That(p.Shields, Is.Zero);
            Assert.That(p.QuickWall(), Is.False, "none left");
            Assert.That(ShieldWall.InPlay.Count, Is.EqualTo(before + 2));
        }

        [Test]
        public void ThePrepHoldsTheItems()
        {
            Player p = arena.Player;
            Assert.That(p.HoldFire, Is.True, "the prep");
            p.UseGrenade();
            Assert.That(p.ReadyItem, Is.EqualTo(""));
            p.UseShield();
            Assert.That(p.Shields, Is.EqualTo(2));
            Assert.That(p.ThrowGrenade(), Is.False);
            Assert.That(p.Grenades, Is.EqualTo(1));
        }

        [Test]
        public void TheArcEndsWhereTheThrowLands()
        {
            Player p = arena.Player;
            p.AimPitch = -0.9;                       // (steeply down: it lands on the floor a few metres ahead)
            var arc = p.GrenadeArc();
            p.GrenadeLaunch(out Vector3 start, out _);
            Assert.That(arc.Count, Is.GreaterThanOrEqualTo(2));
            Near(arc[0], start, 1e-5f, "from the hand");
            Vector3 end = arc[arc.Count - 1];
            Assert.That(end.y, Is.EqualTo(p.transform.position.y).Within(0.02f), "on the floor");
            Assert.That(p.ArcNormal.y, Is.GreaterThan(0.99f), "the floor's up");
            Assert.That(Vector3.Distance(new Vector3(end.x, 0f, end.z), new Vector3(start.x, 0f, start.z)), Is.LessThan(4f));
        }

        [Test]
        public void TheBlastTakesBlastAtThroughTheVestAndTheThrowerCountsIt()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            var hits = RecordHits();
            Vector3 at = b.transform.position - Vector3.right * 1.5f + Vector3.up * 0.1f;
            Grenade g = Grenade.Spawn(arena.transform, p, at, Vector3.zero);
            Vector3 blast = at + Vector3.up * GrenadeRules.BLAST_LIFT;
            double d = Vector3.Distance(blast, b.ChestPosition());
            double want = FighterRules.HitPoints(GrenadeRules.BlastAt(d), "body", FighterRules.ArmorMult("body"));
            Assert.That(want, Is.InRange(45.0, 98.0));
            float toPlayer = Vector3.Distance(p.transform.position, blast);
            Assert.That(toPlayer, Is.GreaterThan(GrenadeRules.RADIUS), "the thrower out of its own blast");
            g.Explode();
            Assert.That(g == null, Is.True, "gone");
            Assert.That(b.HpValue, Is.EqualTo(FighterRules.MAX_HP - want).Within(1e-9), "blast_at(d) through the vest");
            Assert.That(b.LastHitCause, Is.EqualTo("frag"));
            Assert.That(b.LastAttacker, Is.SameAs(p));
            Assert.That(b.HitReacts, Is.EqualTo(1), "the bot flinches (model.play_hit)");
            Assert.That(p.Stats.Damage, Is.EqualTo(want).Within(1e-9));
            Assert.That(hits.Count, Is.EqualTo(1));
            Assert.That(hits[0].Target, Is.SameAs(b));
            Assert.That(hits[0].Amount, Is.EqualTo((float)want));
            Assert.That(hits[0].Head, Is.False);
            Assert.That(p.Hp, Is.EqualTo(200f));
            Assert.That(p.Recoil.Shake, Is.EqualTo(1.0 - toPlayer / 25.0).Within(1e-6), "shake_camera: less with the distance");
            Assert.That(audio.Calls, Does.Contain("PlayAt explosion 4"));
        }

        [Test]
        public void TheMapHidesFromTheBlastAndACosmeticOneHurtsNobody()
        {
            Player p = arena.Player;
            Bot b = BotAhead(10f);
            Vector3 at = b.transform.position - Vector3.right * 2f + Vector3.up * 0.1f;
            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cover.layer = Layers.World;
            cover.transform.SetParent(parent.transform, false);
            cover.transform.position = b.transform.position - Vector3.right * 1f + Vector3.up * 1f;
            cover.transform.localScale = new Vector3(0.2f, 3f, 3f);
            Physics.SyncTransforms();
            Grenade.Spawn(arena.transform, p, at, Vector3.zero).Explode();
            Assert.That(b.Hp, Is.EqualTo(200f), "behind the crate");
            Object.DestroyImmediate(cover);
            Physics.SyncTransforms();
            Grenade cosmetic = Grenade.Spawn(arena.transform, p, at, Vector3.zero, true);
            cosmetic.Explode();
            Assert.That(b.Hp, Is.EqualTo(200f), "an online copy's blast hurts nobody here");
            Assert.That(p.Stats.Damage, Is.Zero);
        }

        [Test]
        public void TheBlastWearsTheWallsInItsRadiusDown()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            Assert.That(p.QuickWall(), Is.True);
            ShieldWall wall = ShieldWall.InPlay[ShieldWall.InPlay.Count - 1];
            Grenade.Spawn(arena.transform, null, wall.transform.position + Vector3.right * 3f, Vector3.zero).Explode();
            Assert.That(wall.Hp, Is.EqualTo(ShieldWall.MAX_HP - GrenadeRules.WALL_DAMAGE));
        }
    }
}
