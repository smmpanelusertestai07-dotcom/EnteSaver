// A match on MONSOON BAY in the player's profile: it counts from ten seconds ashore on, and is recorded once, whether he wins, is out
// (and watches on), or leaves; a walk alone is no match.
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    public class BayCountsTests
    {
        GameObject root;
        BayMatch match;
        GameState game, before;

        [SetUp]
        public void AProfile()
        {
            Services.TryGet(out before);
            game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            Services.Register<GameState>(game);
        }

        [TearDown]
        public void Down()
        {
            Time.timeScale = 1f;
            Object.DestroyImmediate(root);
            if (before != null)
                Services.Register<GameState>(before);
            else
                Services.Reset();
        }

        IEnumerator Ashore(double seconds, int bots = BayTown.MEN - 1)
        {
            root = new GameObject("Bay counts test");
            var camera = new GameObject("Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            match = BayMatch.Create(root.transform, camera, null, 7, bots);
            match.ClockTo(BayTown.BOATS_S + seconds);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
        }

        long Of(string key) => GV.Int(game.Profile.Get(key, 0L));
        IList<object> History => (List<object>)game.Profile["history"];
        GDict Last => (GDict)History[0];

        [UnityTest]
        public IEnumerator WhoIsOutHasHisPlaceAndHisPointsOnce()
        {
            yield return Ashore(90.0);
            Assert.AreEqual(1, Of("matches"));
            Assert.IsNull(match.Result);
            var foe = (FighterBase)match.Fighters[5];
            string name = match.Town.Men[5].Name;
            match.You.TakeDamage(999.0, "body", foe, foe.transform.position);
            Assert.AreEqual(BayEnd.Out, match.Ended);
            Assert.IsNotNull(match.Result, "nothing of it is kept");
            Assert.AreEqual(1, History.Count);
            Assert.AreEqual("lost", Last["result"]);
            Assert.AreEqual((long)match.Me.Place, Last["place"]);
            Assert.AreEqual((long)BayTown.MEN, Last["men"]);
            Assert.AreEqual(name, Last["enemy"]);
            Assert.AreEqual(BayXp.Of(match.Me.Place, BayTown.MEN, match.Me.Kills, match.You.Stats.Damage, match.YourTime), Of("xp"));
            Assert.AreEqual(1, Of("deaths"));
            yield return new WaitForFixedUpdate();
            match.WatchNext(true);
            match.RecordLeft();                                  // (LOBBY from his page)
            Assert.AreEqual(1, History.Count, "twice in HISTORY");
            Assert.AreEqual(1, Of("matches"));
        }

        [UnityTest]
        public IEnumerator TheLastManStandingWinsOnce()
        {
            yield return Ashore(90.0);
            for (int i = 2; i < BayTown.MEN; i++)
                match.Town.Fall(match.Town.Men[i], match.Town.Men[1], "body");
            Assert.AreEqual(0, History.Count);
            match.Town.Fall(match.Town.Men[1], match.Me, "body");
            Assert.AreEqual(BayEnd.Won, match.Ended);
            Assert.AreEqual(1, Of("wins"));
            Assert.AreEqual(1, History.Count);
            Assert.AreEqual("won", Last["result"]);
            Assert.AreEqual(1L, Last["place"]);
            Assert.AreEqual(1L, Last["kills"]);
            Assert.AreEqual(0, Of("deaths"));
            Assert.AreEqual(BayXp.Of(1, BayTown.MEN, 1, match.You.Stats.Damage, match.YourTime), Of("xp"));
        }

        [UnityTest]
        public IEnumerator WhoLeavesAMatchHePlayedHasLeftIt()
        {
            yield return Ashore(90.0);
            match.RecordLeft();
            match.RecordLeft();
            Assert.AreEqual(1, Of("matches"));
            Assert.AreEqual(1, History.Count);
            Assert.AreEqual("left", Last["result"]);
            Assert.AreEqual((long)match.AliveCount, Last["place"]);
            Assert.AreEqual(0, Of("xp"));
        }

        [UnityTest]
        public IEnumerator WhoLeavesAsHeLandsHasPlayedNothing()
        {
            yield return Ashore(0.0);
            Assert.AreEqual(0, Of("matches"));
            match.RecordLeft();
            Assert.AreEqual(0, Of("matches"));
            Assert.AreEqual(0, History.Count);
        }

        [UnityTest]
        public IEnumerator AWalkAloneIsNoMatch()
        {
            yield return Ashore(90.0, 0);
            Assert.AreEqual(0, Of("matches"));
            match.RecordLeft();
            Assert.AreEqual(0, History.Count);
        }
    }
}
