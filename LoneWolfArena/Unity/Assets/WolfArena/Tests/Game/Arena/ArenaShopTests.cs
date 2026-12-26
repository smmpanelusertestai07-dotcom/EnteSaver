using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Shop;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// GUN COUNTER offline (Arena.Shop.cs) on the greybox, four against four: the 12 s at the counter in the place of the pick,
    /// what is bought in the hands and on the body, the bots' buying, the points and what one keeps after a round.
    /// </summary>
    public class ArenaShopTests
    {
        const double Dt = 1.0 / 60.0;
        GameObject parent;
        Camera camera;
        Func<double> keepClock;

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            NavMesh.RemoveAllNavMeshData();
            keepClock = FighterBase.Clock;
            FighterBase.Clock = () => 100.0;
            var game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            game.LoadAll();
            Services.Register<IAudio>(new MatchAudio());
            Services.Register(game);
            parent = new GameObject("ArenaShopTests");
            camera = new GameObject("ArenaShopTests camera", typeof(Camera)).GetComponent<Camera>();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void RemoveTheScene()
        {
            Time.timeScale = 1f;
            foreach (Arena a in parent.GetComponentsInChildren<Arena>(true))
            {
                if (a.Map is IDisposable map)
                    map.Dispose();
                a.ZoneWall?.Dispose();
            }
            foreach (Renderer r in parent.GetComponentsInChildren<Renderer>(true))
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
            FighterBase.Clock = keepClock;
            Services.Reset();
        }

        Arena Make(bool shop = true)
        {
            GDict match = TeamRules.OfflineMatch(4, "training", 1, "ANIL", "default");
            if (shop)
                match["shop"] = true;
            Arena a = Arena.CreateTeam(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, match);
            a.Tick(Dt);
            return a;
        }

        static void Run(Arena a, double seconds)
        {
            for (double t = 0.0; t < seconds; t += Dt)
                a.Tick(Dt);
        }

        static int Gun(string id) => ShopPlans.Number(id);

        [Test]
        public void TheFirstRoundOpensTheCounterWithFiveHundredPointsAndThePistol()
        {
            Arena a = Make();
            Assert.That(a.ShopOpen, Is.True);
            Assert.That(a.PrepLeft, Is.EqualTo(ShopRules.BUY_S).Within(0.1));
            Assert.That(a.Shop.Man(a.MySlot).Points, Is.EqualTo(500));
            Assert.That(a.Player.Gun().Id, Is.EqualTo(Weapons.SIDEARM));
            Assert.That(new[] { a.Player.Medkits, a.Player.Shields, a.Player.Grenades }, Is.EqualTo(new[] { 0, 0, 0 }));
            Assert.That(new[] { a.Player.VestStops, a.Player.HelmetStops }, Is.EqualTo(new[] { 0.0, 0.0 }));
            Assert.That(a.ModeName, Is.EqualTo("GUN COUNTER"));
        }

        [Test]
        public void AProfilesFirstMatchWithACounterShowsTheHintsAtTheButtons()
        {
            GDict match = TeamRules.OfflineMatch(4, "training", 1, "ANIL", "default");
            match["shop"] = true;
            var hud = new MatchHud();
            Arena a = Arena.CreateTeam(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, match, hud);
            a.Tick(Dt);
            Assert.That(a.ShopOpen, Is.True);
            Assert.That(hud.TipsTime, Is.GreaterThan(0f), "as before any other first match");
            Assert.That(hud.Calls, Does.Not.Contain("OpenWeaponPick"), "the counter stands in the gun page's place");
        }

        [Test]
        public void OnlyAnOrderThatWasTakenCounts()
        {
            Arena a = Make();
            a.ShopOrder(Gun("ak"));
            Assert.That((a.ShopYes, a.ShopNo), Is.EqualTo((0, 0)), "500 points: no rifle");
            a.ShopOrder(ShopRules.KITS);
            Assert.That((a.ShopYes, a.ShopNo), Is.EqualTo((1, 0)));
        }

        [Test]
        public void ATeamMatchWithoutACounterIsAsBefore()
        {
            Arena a = Make(false);
            Assert.That(a.Shop, Is.Null);
            Assert.That(a.ShopOpen, Is.False);
            Assert.That(a.PrepLeft, Is.EqualTo(TeamRules.TEAM_PREP_S).Within(0.1));
            Assert.That(a.Player.Medkits, Is.EqualTo(FighterRules.START_MEDKITS));
            Assert.That(a.Player.HitPoints(100.0, "body"), Is.EqualTo(FighterRules.HitPoints(100.0, "body")));
        }

        [Test]
        public void WhatIsBoughtIsInTheHandAndOnTheBodyAndCanGoBack()
        {
            Arena a = Make();
            ShopMan me = a.Shop.Man(a.MySlot);
            me.Points = 9000;
            Assert.That(a.Player.HitPoints(100.0, "body"), Is.EqualTo(100.0));
            foreach (int code in new[] { Gun("ak"), ShopRules.VEST_FULL, ShopRules.HELMET, ShopRules.BAGS, ShopRules.FRAG, ShopRules.KITS })
                a.ShopOrder(code);
            Assert.That(a.Player.Gun().Id, Is.EqualTo("ak"));
            Assert.That(new[] { a.Player.Medkits, a.Player.Shields, a.Player.Grenades },
                Is.EqualTo(new[] { FighterRules.START_MEDKITS, FighterRules.START_SHIELDS, FighterRules.START_GRENADES }));
            Assert.That(a.Player.HitPoints(100.0, "body"), Is.EqualTo(65.0));
            Assert.That(a.Player.HitPoints(100.0, "head"), Is.EqualTo(55.0));
            Assert.That(me.Points, Is.EqualTo(9000 - 2000 - 1200 - 500 - 300 - 400 - 200));
            a.ShopOrder(Gun("ak") + ShopRules.BACK);
            a.ShopOrder(ShopRules.VEST);
            Assert.That(a.Player.Gun().Id, Is.EqualTo(Weapons.SIDEARM));
            Assert.That(a.Player.HitPoints(100.0, "body"), Is.EqualTo(80.0));
        }

        [Test]
        public void EveryBotHasBoughtAndTheFightBeginsWhenTheTimeIsOver()
        {
            Arena a = Make();
            Run(a, 6.0);
            foreach (FighterBase f in a.Members(1))
            {
                ShopMan m = a.Shop.Man(f.Slot);
                Assert.That(m.Ready, Is.True);
                Assert.That(m.Points, Is.LessThan(500));
            }
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep), "the player has not said READY");
            Run(a, 6.2);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(a.ShopOpen, Is.False);
            a.ShopOrder(ShopRules.HELMET);
            Assert.That(a.Shop.Man(a.MySlot).Helmet, Is.False, "the counter is closed");
        }

        [Test]
        public void ReadyFromEverybodyBeginsTheFightSooner()
        {
            Arena a = Make();
            a.ShopOrder(ShopRules.READY);
            Run(a, 5.2);
            Assert.That(a.PrepLeft, Is.LessThanOrEqualTo(Arena.SHOP_READY_S));
            Run(a, 3.1);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
        }

        [Test]
        public void ARoundGivesPointsAndWhoFellHasLostHisGun()
        {
            Arena a = Make();
            a.Shop.Man(a.MySlot).Points = 5000;
            a.ShopOrder(Gun("ak"));
            a.ShopOrder(ShopRules.HELMET);
            Run(a, 12.2);
            foreach (FighterBase f in new List<FighterBase>(a.Members(1)))
                a.RefereeDown(f.Slot, a.MySlot, false, "gun", false);
            Assert.That(a.Shop.Man(a.MySlot).Kills, Is.EqualTo(4));
            Run(a, 1.0);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(a.Shop.Man(a.MySlot).Points, Is.EqualTo(2500 + ShopRules.WIN + 4 * ShopRules.KILL));
            Assert.That(a.Shop.Man(4).GotRound, Is.EqualTo(ShopRules.LOSS));
            Run(a, RoundRules.BREAK_S + 0.2);
            Assert.That(a.ShopOpen, Is.True);
            Assert.That(a.Player.Gun().Id, Is.EqualTo("ak"));
            Assert.That(a.Player.HelmetStops, Is.EqualTo(Weapons.HELMET_REDUCTION));
            Assert.That(a.SlotFighter(4).Gun().Id, Is.EqualTo(Weapons.SIDEARM), "who fell begins with the pistol");
        }

        [Test]
        public void AGunLaidDownIsTakenByTheBotWithTheLeast()
        {
            Arena a = Make();
            Run(a, 5.2);
            a.Shop.Man(a.MySlot).Points = 6000;
            a.ShopOrder(Gun("groza"));
            a.ShopOrder(ShopRules.LAY);
            Run(a, 1.2);
            Assert.That(a.Player.Gun().Id, Is.EqualTo(Weapons.SIDEARM));
            int with = 0;
            foreach (FighterBase f in a.Members(0))
                if (f.Gun().Id == "groza")
                    with++;
            Assert.That(with, Is.EqualTo(1));
            a.ShopOrder(Gun("ak"));
            Assert.That(a.Player.Gun().Id, Is.EqualTo("ak"));
        }
    }
}
