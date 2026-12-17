// duelnet lane, tests only (EditMode): tests/sync_check.gd on main (50e2852; the file's last commit cffc694) with two
// arenas over a LoopbackLink (300 ms each way: the slow relay's 600 ms round trip of tests/mqtt_mock.gd) instead of two
// copies of the game, first to 2 rounds as the host counts it (tools/qa/run_checks.sh step "sync"). Each phone's own
// numbers are read from its arena; the Godot check writes them to a file per copy and compares the two.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Net;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The two phones agree on every round (the host decides them: _net_decide, "rend"):
    /// round 1, both players down in the zone about together, 2 s into the fight: a draw on both, no kill credit;
    /// round 2, the guest opens its pause menu: online the match runs on under it (no Paused, no Time.timeScale 0, its
    /// clock goes on); the host shoots the guest down (a real kill, credited, the host's elimination badge), which closes
    /// the guest's menu;
    /// round 3, the guest down in the zone, nobody's kill: the host shows the zone's line, not the badge.
    /// The guest believes the match lasts a round longer: the host's word ("fin") ends it. Both results then show the
    /// same table (each row the numbers of that player's own phone; the guest shows the host's time and HP).
    /// </summary>
    public class SyncCheckTests : DuelFixture
    {
        [Test]
        public void BothPhonesAgreeOnEveryRoundAndOnTheResults()
        {
            Arena h = Load(host, 2);
            Arena g = Load(guest, 3);               // (the guest's own count: first to 3)
            Assert.That(h.Online && g.Online, Is.True);
            Assert.That(h.RoundsToWin, Is.EqualTo(2));
            Assert.That(g.RoundsToWin, Is.EqualTo(3));
            // Each phone works the zone out itself and the session carries no app version: online the map's own start
            // radius (a 1.9.x phone's), not training's.
            Assert.That(h.ZoneStartRadius, Is.EqualTo((double)GreyboxMap.ZONE_START_R));
            Assert.That(g.ZoneStartRadius, Is.EqualTo((double)GreyboxMap.ZONE_START_R));
            Assert.That(h.Mode, Is.EqualTo("lonewolf"));
            Assert.That(h.ModeName, Does.EndWith(" · LOCAL"));
            Assert.That(g.ModeName, Does.EndWith(" · LOCAL"));
            Assert.That(host.Remote.DisplayName, Is.EqualTo("GUEST"));
            Assert.That(guest.Remote.DisplayName, Is.EqualTo("HOST"));
            // The invited phone starts at the other end.
            Assert.That((host.Player.transform.localPosition - h.Map.SpawnA).magnitude, Is.LessThan(0.01f));
            Assert.That((guest.Player.transform.localPosition - g.Map.SpawnB).magnitude, Is.LessThan(0.01f));
            Assert.That((guest.Remote.transform.localPosition - g.Map.SpawnA).magnitude, Is.LessThan(0.01f));

            // Round 1: both in the zone, about together.
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            Assert.That(g.ZoneFinal, Is.EqualTo(h.ZoneFinal), "both phones draw the same spot for the zone");
            Run(2.0);
            Assert.That(g.PickedWeapon, Is.EqualTo(h.PickedWeapon), "the host's pick reached the guest: the same gun");
            ZoneDeath(host);
            ZoneDeath(guest);
            Assert.That(RunUntil(() => RoundOver(host) && RoundOver(guest), 30.0), "round 1 never ended");
            Assert.That(HostFirst(host), Is.EqualTo("0:0"), "a draw");
            Assert.That(HostFirst(guest), Is.EqualTo("0:0"));
            Assert.That(host.Player.Stats.Kills + guest.Player.Stats.Kills, Is.Zero, "the zone credits nobody");
            Assert.That(host.HudCalls("KillBanner") + guest.HudCalls("KillBanner"), Is.Zero);

            // Round 2: the guest's pause menu over a running match; the host's real kill.
            Assert.That(RunUntil(() => BothFighting(2), 40.0), "round 2 never began its fight");
            int hostFrom = host.Hud.Calls.Count, guestFrom = guest.Hud.Calls.Count;
            double e0 = g.Elapsed;
            Use(guest);
            g.OpenPause();
            Assert.That(guest.Screens.PauseOpen, Is.True);
            Assert.That(g.Paused, Is.False, "online the match is not paused");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Run(2.0);
            Assert.That(g.Elapsed - e0, Is.GreaterThanOrEqualTo(1.5), "online, the pause menu stopped the match clock");
            Assert.That(guest.Screens.PauseOpen, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Run(1.0);
            ShootDown(host);
            Assert.That(RunUntil(() => RoundOver(host) && RoundOver(guest), 30.0), "round 2 never ended");
            Assert.That(HostFirst(host), Is.EqualTo("1:0"));
            Assert.That(HostFirst(guest), Is.EqualTo("1:0"));
            Assert.That(host.HudCalls("KillBanner GUEST|head", hostFrom), Is.EqualTo(1), "the host's kill: the elimination badge");
            Assert.That(guest.HudCalls("KillBanner", guestFrom) + guest.HudCalls("OutBanner", guestFrom), Is.Zero,
                "the guest, down, shows no banner");
            Run(0.3);
            Assert.That(guest.Screens.PauseOpen, Is.False, "the round's end closed the online pause menu");

            // Round 3: the guest down in the zone, nobody's kill.
            Assert.That(RunUntil(() => BothFighting(3), 40.0), "round 3 never began its fight");
            hostFrom = host.Hud.Calls.Count;
            guestFrom = guest.Hud.Calls.Count;
            Run(1.0);
            Assert.That(h.PickedWeapon, Is.EqualTo(g.PickedWeapon), "the guest picked this pair's gun: the host holds it too");
            ZoneDeath(guest);
            Assert.That(RunUntil(() => h.Phase == ArenaPhase.End && g.Phase == ArenaPhase.End, 30.0), "the match never ended on both");
            Assert.That(host.HudCalls("OutBanner GUEST|zone", hostFrom), Is.EqualTo(1), "the zone's line");
            Assert.That(host.HudCalls("KillBanner", hostFrom), Is.Zero, "nobody's kill: no elimination badge");
            Assert.That(guest.HudCalls("KillBanner", guestFrom) + guest.HudCalls("OutBanner", guestFrom), Is.Zero);
            Assert.That(ArenaRules.MatchOverAfter(g.RoundIndex, g.ScorePlayer, g.ScoreBot, g.RoundsToWin), Is.False,
                "the guest's own count goes on: the host's word ended its match");

            // The results, alike on both phones.
            Assert.That(RunUntil(() => h.ResultShown && g.ResultShown, 20.0), "the match never showed its result");
            Assert.That(host.Player.Stats.Kills, Is.EqualTo(1), "the host's one real kill");
            Assert.That(guest.Player.Stats.Kills, Is.Zero, "the zone credits nobody");
            Assert.That(HostFirst(host), Is.EqualTo("2:0"));
            Assert.That(HostFirst(guest), Is.EqualTo("2:0"));
            Assert.That(h.Winner, Is.SameAs(host.Player));
            Assert.That(g.Winner, Is.SameAs(guest.Remote));
            foreach (Phone p in new[] { host, guest })
            {
                GDict r = p.Arena.Result;
                Assert.That(GV.Int(r["score_player"]), Is.EqualTo((long)p.Arena.ScorePlayer), p.Name + ": the results' score");
                Assert.That(GV.Int(r["score_bot"]), Is.EqualTo((long)p.Arena.ScoreBot), p.Name);
                Assert.That(p.Arena.TheirFinal, Is.Not.Null, p.Name + ": the other phone's end-of-match numbers (\"fin\")");
                Assert.That(r["difficulty"], Is.EqualTo("LOCAL"), p.Name);
                Assert.That(r["local"], Is.EqualTo(true), p.Name);
                Assert.That(r["opponent_left"], Is.EqualTo(false), p.Name);
                Assert.That(p.Arena.Forfeit, Is.False, p.Name);
                Assert.That(p.Screens.Calls, Does.Contain("ShowResults"), p.Name);
                Assert.That(p.LastEntry["local"], Is.EqualTo(true), p.Name + ": HISTORY says LOCAL");
            }
            Assert.That(host.LastEntry["result"], Is.EqualTo("won"));
            Assert.That(guest.LastEntry["result"], Is.EqualTo("lost"));
            Assert.That(g.TheirFinal.Time, Is.GreaterThanOrEqualTo(0.0), "the host's \"fin\" carries its time");
            Assert.That(GV.Float(g.Result["time"]), Is.EqualTo(GMath.Snapped(h.MatchTime, 0.01)).Within(1e-6),
                "the guest shows the host's time");
            // The results' table: the same rows on both phones (you first on each).
            IReadOnlyList<GDict> hr = h.ScoreboardRows(), gr = g.ScoreboardRows();
            foreach (string k in new[] { "name", "alive", "hp", "kills", "damage", "headshots", "accuracy", "rounds", "deaths" })
            {
                Assert.That(gr[1][k], Is.EqualTo(hr[0][k]), "the host's row: " + k);
                Assert.That(gr[0][k], Is.EqualTo(hr[1][k]), "the guest's row: " + k);
            }
            Assert.That(hr[0]["name"], Is.EqualTo("HOST"));
            Assert.That(hr[0]["hp"], Is.EqualTo(200L), "the host ends at full HP");
            Assert.That(hr[1]["hp"], Is.EqualTo(0L), "the guest, down");
        }

        [Test]
        public void StatesGoOutTwentyASecondAndOnlyThisRoundsCount()
        {
            Load(host, 2);
            Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "round 1 never began its fight");
            int sent = link.Host.StatesSent;
            Run(1.0);
            Assert.That(link.Host.StatesSent - sent, Is.InRange(19, 21), "20 a second (state_interval)");
            Run(0.5);
            host.Frozen = true;                     // its phone sends nothing more of its own
            Run(0.5);
            Assert.That(guest.Remote.HpValue, Is.EqualTo(200.0));
            // A state says its round (its last value): one of another round is dropped (it would carry the HP and the
            // place of a round already over, or not begun here).
            var s = new float[RemoteFighter.STATE_SIZE];
            RemoteFighter.Pack(host.Player, s, host.Arena.RoundIndex + 1);
            s[RemotePack.HP] = 50f;
            Assert.That(link.Host.SendState(s), Is.True);
            Run(0.5);
            Assert.That(guest.Remote.HpValue, Is.EqualTo(200.0), "a state of another round");
            RemoteFighter.Pack(host.Player, s, host.Arena.RoundIndex);
            s[RemotePack.HP] = 50f;
            link.Host.SendState(s);
            Run(0.5);
            Assert.That(guest.Remote.HpValue, Is.EqualTo(50.0).Within(1e-3), "this round's state carries the HP");
        }

        // _shoot_down: phone `p`'s player lands real headshots on the other phone's fighter (one bullet each: the round's
        // gun's damage x its head multiplier x its armour penetration, at its rate) until that fighter is down here or the
        // round is over; at most 30.
        void ShootDown(Phone p)
        {
            WeaponDef d = Weapons.Def(p.Arena.RoundGun());
            double hit = d.Damage * d.HeadMult * Weapons.PenMult(d, "head");
            for (int i = 0; i < 30; i++)
            {
                if (!p.Remote.Alive || p.Arena.Phase != ArenaPhase.Fight)
                    return;
                Use(p);
                p.Remote.TakeDamage(hit, "head", p.Player, p.Player.transform.position);
                Run(Math.Max(d.Interval, 0.12));
            }
        }
    }
}
