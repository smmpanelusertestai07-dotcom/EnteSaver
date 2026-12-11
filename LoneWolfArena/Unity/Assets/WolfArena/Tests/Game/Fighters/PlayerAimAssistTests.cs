using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The aim assist and the drag headshot (combat lane STEP 2: player.gd _update_aim_assist, _update_drag_head,
    /// _drag_head_dir, add_look's drag regions, on main 041233d) against the bot 12 m ahead in the greybox's counted
    /// match, as autotest.gd's AIM checks drive Godot's: the red crosshair and the zone the crosshair is on; and FIRE's
    /// own drag from the chest over six ticks (the thumbs of "AIM thumbs"): a normal flick (0.15 of the screen) takes ONE
    /// drag headshot (the helmet's 82) and firing then holds the body; a short one (0.045) stays on the body without one.
    /// The bot takes the hits without going down (endless_hp: "hits count, HP stays").
    /// </summary>
    public class PlayerAimAssistTests : ArenaFightFixture
    {
        const float ViewHeight = 1280f;           // (the headless window's, as Godot's checks ran)

        [Test]
        public void TheCrosshairTurnsRedOnTheBodyAndTheHead()
        {
            Player p = arena.Player;
            Bot b = BotAhead(12f);
            SettleAimAt(p, b.ChestPosition);
            p.Tick();
            Assert.That(p.CrosshairOnTarget, Is.True, "red on the chest");
            Assert.That(p.AssistTarget, Is.SameAs(b));
            Assert.That(p.AimZone, Is.EqualTo("body"));
            Assert.That(p.CrosshairMeets(b), Is.True, "its line meets the bot");
            SettleAimAt(p, b.HeadPosition);
            p.Tick();
            Assert.That(p.AimZone, Is.EqualTo("head"));
            Assert.That(p.CrosshairOnTarget, Is.True);
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 1.2f);
            p.Tick();
            Assert.That(p.CrosshairOnTarget, Is.False, "1.2 m beside it");
            Assert.That(p.AimZone, Is.EqualTo(""));
            Assert.That(p.AssistTarget, Is.SameAs(b), "still within the assist's cone (9 degrees at 10 m: 7.5 at 12 m)");
            SettleAimAt(p, () => b.ChestPosition() + Vector3.forward * 12f);
            p.Tick();
            Assert.That(p.AssistTarget, Is.Null, "far off: no target");
        }

        // autotest.gd "AIM thumbs": aimed at the chest, FIRE down, the drag over six ticks (`up` screen heights), half a
        // second on; the zone the crosshair is on then, and the drag headshots taken.
        string Thumb(Player p, Bot b, float up, out int dragShots)
        {
            SettleAimAt(p, b.ChestPosition);
            p.Tick();
            int before = p.DragShots;
            p.SetFiring(true);
            for (int i = 0; i < 6; i++)
            {
                p.AddLook(new Vector2(0f, -up * ViewHeight / 6f), true, ViewHeight);
                p.Tick();
            }
            for (int i = 0; i < 30; i++)
                p.Tick();
            string zone = p.AimZone;
            p.SetFiring(false);
            dragShots = p.DragShots - before;
            return zone;
        }

        [Test]
        public void ANormalFlickAtThePressTakesOneDragHeadshotThenFiringHoldsTheBody()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            var hits = RecordHits();
            string zone = Thumb(p, b, 0.15f, out int dragShots);
            Assert.That(dragShots, Is.EqualTo(1), "one drag headshot a flick");
            Assert.That(hits.Count(h => h.Head && h.Amount == 82f), Is.GreaterThanOrEqualTo(1), "the head through the helmet");
            Assert.That(hits[0].Head, Is.True, "the press's first shot is the drag headshot");
            Assert.That(zone, Is.EqualTo("body"), "then the body again (no lasting head lock)");
            Assert.That(p.Stats.Shots, Is.GreaterThan(1));
        }

        [Test]
        public void AShortFlickStaysOnTheBody()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            string zone = Thumb(p, b, 0.045f, out int dragShots);
            Assert.That(dragShots, Is.Zero, "too little for the head");
            Assert.That(zone, Is.EqualTo("body"));
        }

        [Test]
        public void ManualAimHasNoDragHeadshot()
        {
            Player p = arena.Player;
            p.HoldFire = false;
            p.AssistOn = false;
            Bot b = BotAhead(12f);
            b.EndlessHp = true;
            Thumb(p, b, 0.15f, out int dragShots);
            Assert.That(dragShots, Is.Zero);
            Assert.That(p.AssistActive(), Is.False);
            Assert.That(AimAssist.Allowed(2, false), Is.False, "Aim precision 2: fully manual");
        }
    }
}
