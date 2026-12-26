// The way into MONSOON BAY: the Arena scene becomes the walk when the mode page asked for it, once, and the hall else.
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App.Tests
{
    public class BayEntryTests
    {
        [UnityTearDown]
        public IEnumerator Away()
        {
            BayStart.Wanted = false;
            Time.timeScale = 1f;
            Scene empty = SceneManager.CreateScene("After the bay " + Time.frameCount);
            Scene was = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync(was);
        }

        [OneTimeSetUp]
        public void Fonts()
        {
            if (!Services.TryGet<IUiFonts>(out _))
                UiServices.Register();                           // (as the app's start: the HUD draws nothing without them)
            Services.TryGet(out before);
            var game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            Services.Register<GameState>(game);                  // (the settings over the match read it)
        }

        GameState before;

        [OneTimeTearDown]
        public void Back()
        {
            if (before != null)
                Services.Register<GameState>(before);
            else
                Services.Reset();                                // (none was in before: the tests' reset, as the neighbours)
        }

        [UnityTest]
        public IEnumerator TheArenaSceneIsTheMatchWhenTheBayWasAskedForAndItsPagesOpenAndClose()
        {
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            yield return null;
            yield return null;
            var entry = Object.FindFirstObjectByType<BayEntry>();
            Assert.IsNotNull(entry, "no match in the Arena scene");
            Assert.IsNotNull(entry.Match.You);
            Assert.AreEqual(BayTown.MEN, entry.Match.AliveCount);
            Assert.IsNull(Object.FindFirstObjectByType<Arena>(), "the hall was built as well");
            Services.TryGet(out GameState game);
            Assert.AreEqual((1L, 0), (GV.Int(game.Settings["difficulty"]), LobbyRules.Difficulty(game)), "a new player meets EASY bots until he has won");
            for (int i = 1; i < BayTown.MEN; i++)
                Assert.AreEqual(0, entry.Match.Town.Men[i].Level, "the bots are of the level that BOT LEVEL shows");
            Assert.IsFalse(BayStart.Wanted, "the next match would be the bay again");
            var hud = Object.FindFirstObjectByType<HUD>();
            Assert.IsNotNull(hud);
            for (int i = 0; i < 20 && entry.Map == null; i++)
                yield return null;
            Assert.IsNotNull(entry.Map, "no large map");
            Assert.IsFalse(entry.Match.Practice, "a button to change the gun, and nothing to change it with");
            entry.Match.Chosen();
            yield return new WaitForSecondsRealtime(0.3f);

            entry.Map.Show(true);
            yield return null;
            Assert.IsTrue(entry.Map.Open);
            Assert.IsFalse(hud.IsProcessingInput(), "a tap on the open map is a tap on the buttons under it");
            entry.Back();
            Assert.IsFalse(entry.Map.Open, "BACK closes the open map first");
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.IsTrue(hud.IsProcessingInput(), "the buttons stay asleep");

            entry.Back();
            Assert.IsNotNull(entry.Menu, "BACK does nothing");
            Assert.AreEqual(0f, Time.timeScale, "the bots go on while he looks at the settings");
            yield return null;
            entry.Back();
            yield return null;
            Assert.IsNull(entry.Menu);
            Assert.AreEqual(1f, Time.timeScale);

            entry.Map.Show(true);
            entry.AppPaused();                                   // (a call comes, or he looks at another app)
            Assert.IsNotNull(entry.Menu, "the bots go on while he is on the phone");
            Assert.AreEqual(0f, Time.timeScale);
            PauseMenu open = entry.Menu;
            entry.AppPaused();
            Assert.AreSame(open, entry.Menu, "a second menu over the first");
            yield return null;
            entry.Back();
            yield return null;
            Assert.AreEqual(1f, Time.timeScale);
            entry.Map.Show(false);
            yield return new WaitForSecondsRealtime(0.2f);

            entry.Match.OpenPause();
            yield return null;
            entry.Menu.Quit.EmitPressed();
            yield return null;
            Assert.IsNull(entry.Menu);
            Assert.IsTrue(entry.EndPage.Asking, "a running match is left without a question");
            entry.Back();
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.IsFalse(entry.EndPage.Asking);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsTrue(hud.IsProcessingInput());
        }

        [UnityTest]
        public IEnumerator TheBoatsWaitUntilHeHasChosenWhereHeLands()
        {
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            for (int i = 0; i < 20 && Object.FindFirstObjectByType<BayEntry>()?.Land == null; i++)
                yield return null;
            var entry = Object.FindFirstObjectByType<BayEntry>();
            BayMatch match = entry.Match;
            var hud = Object.FindFirstObjectByType<HUD>();
            yield return null;
            yield return null;
            Assert.IsTrue(entry.Land.Open, "nobody asks him where he lands");
            Assert.IsFalse(hud.IsProcessingInput(), "a tap on the map is a tap on the buttons under it");
            BayPlace rich = BayPlaces.Of(match.World.Map, 4);
            BaySpot[] all = match.World.Map.Landings;
            float Far(int i) => new Vector2(all[i].X - rich.X, all[i].Z - rich.Z).magnitude;
            for (int i = 0; i < all.Length; i++)
                Assert.GreaterOrEqual(Far(i) + 0.01f, Far(match.Landing), "the first time a landing by the best guns is chosen");

            Vector2 page = hud.Minimap.Element.parent.layout.size;
            var used = new HashSet<int>();
            for (int i = 0; i < all.Length; i++)
            {
                entry.Land.Tap(BayLandPage.Spot(all[i], BayLandPage.MapRect(page)));
                Assert.AreEqual(i, match.Landing);
                used.Clear();
                foreach (BayMan m in match.Town.Men)
                    Assert.IsTrue(used.Add(m.Landing), "two boats to one landing");
                Vector3 at = match.You.transform.localPosition;
                Vector2 from = new Vector2(at.x - all[i].X, -at.z - all[i].Z), way = new Vector2(-Mathf.Sin(all[i].Yaw), -Mathf.Cos(all[i].Yaw));
                Assert.Greater(Vector2.Dot(from, way), 8f, "his boat waits off landing " + i);
                Assert.Less((from - way * Vector2.Dot(from, way)).magnitude, 2.5f, "his boat waits off landing " + i);
            }
            Assert.AreEqual(0.0, match.Clock, "the clock runs while he chooses");

            entry.Back();
            Assert.IsNotNull(entry.Menu, "BACK does nothing");
            double left = match.ChoiceLeft;
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(left, match.ChoiceLeft, "his seconds run while he looks at the settings");
            entry.Back();
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsNull(entry.Menu);
            Assert.IsTrue(entry.Land.Open);
            Assert.IsFalse(hud.IsProcessingInput(), "the buttons under the page are awake");
            Assert.Less(match.ChoiceLeft, left);

            entry.Land.Tap(BayLandPage.Spot(all[13], BayLandPage.MapRect(page)));
            match.Chosen();                                      // (GO)
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.IsFalse(entry.Land.Open);
            Assert.IsTrue(hud.IsProcessingInput(), "the buttons stay asleep");
            Assert.Greater(match.Clock, 0.0);
            Assert.IsTrue(match.InBoats);
            match.LandAt(2);
            Assert.AreEqual(13, match.Landing, "the boats turn round on the water");
        }

        [UnityTest]
        public IEnumerator ATapOnTheMapSetsHisMarkAndOneOnTheMarkTakesItAway()
        {
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            for (int i = 0; i < 20 && Object.FindFirstObjectByType<BayEntry>()?.Land == null; i++)
                yield return null;
            var entry = Object.FindFirstObjectByType<BayEntry>();
            BayMatch match = entry.Match;
            VisualElement all = Object.FindFirstObjectByType<HUD>().Minimap.Element.parent;
            match.ClockTo(BayTown.BOATS_S);
            yield return new WaitForSecondsRealtime(0.3f);
            entry.Map.Show(true);
            yield return null;
            Rect map = BayMapPage.MapRect(all.layout.size);
            float k = map.width / (2f * BayMap.HALF);
            entry.Map.Tap(map.center + new Vector2(60f, -40f) * k);
            Assert.IsTrue(entry.Map.Open, "a tap on the map closes it");
            Assert.IsTrue(match.Mark.HasValue);
            Assert.AreEqual(60f, match.Mark.Value.x, 0.1f);
            Assert.AreEqual(40f, match.Mark.Value.z, 0.1f);
            Assert.AreEqual(new Vector2(60f, -40f).x, entry.Map.Mark.Value.x, 0.1f);
            entry.Map.Tap(new Vector2(map.xMin - 20f, map.center.y));
            Assert.IsTrue(match.Mark.HasValue, "a tap beside the map");
            Assert.AreEqual(60f, match.Mark.Value.x, 0.1f);
            Rect x = all.Q("BayMapClose").worldBound, page = all.worldBound;
            Assert.IsTrue(page.Contains(x.min) && page.Contains(x.max) && x.width >= 60f * page.height / 720f, "the X lies at " + x + " of " + page);
            entry.Back();
            Assert.IsFalse(entry.Map.Open, "BACK closes the map");
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.AreEqual(DisplayStyle.Flex, all.Q("BayMark").resolvedStyle.display, "no sign of his mark over the match");
            Vector3 feet = match.You.transform.localPosition;
            Assert.AreEqual(new Vector2(60f - feet.x, 40f - feet.z).magnitude, match.MarkMetres, 1.5f);

            entry.Map.Show(true);
            yield return null;                                   // (nobody taps on a page before it is seen)
            entry.Map.Tap(map.center + new Vector2(60f, -40f) * k);
            Assert.IsFalse(match.Mark.HasValue, "a tap on the mark leaves it");
            entry.Map.Tap(map.center + new Vector2(feet.x + 1f, -feet.z) * k);
            entry.Map.Show(false);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.IsFalse(match.Mark.HasValue, "he stands on his mark");
            yield return new WaitForSecondsRealtime(0.1f);
            Assert.AreEqual(DisplayStyle.None, all.Q("BayMark").resolvedStyle.display);
        }

        [UnityTest]
        public IEnumerator WhoTapsNothingLandsWhereHeLandedLast()
        {
            Services.TryGet(out GameState game);
            game.Settings["bay_landing"] = 6L;
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            for (int i = 0; i < 20 && Object.FindFirstObjectByType<BayEntry>()?.Land == null; i++)
                yield return null;
            var entry = Object.FindFirstObjectByType<BayEntry>();
            BayMatch match = entry.Match;
            Assert.AreEqual(6, match.Landing);
            for (int i = 0; i < BayMatch.CHOICE_S * 60.0 + 2.0 && match.Choosing; i++)
                match.Tick();
            Assert.IsFalse(match.Choosing, "the boats never leave");
            Assert.AreEqual(6, match.Landing);
            Assert.Less(match.Clock, 0.1, "the clock starts when the boats do");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsFalse(entry.Land.Open);
        }

        [Test]
        public void OnesArrowOnTheMapStandsWhereOneIsAndNeverBeyondTheEdge()
        {
            var map = new Rect(400f, 20f, 660f, 660f);
            Assert.AreEqual(map.center, BayMapPage.Stands(Vector3.zero, map));
            Vector2 east = BayMapPage.Stands(new Vector3(100f, 3f, 50f), map);          // (north is up: Unity's z)
            Assert.AreEqual(map.center.x + 100f * map.width / (2f * BayMap.HALF), east.x, 0.01f);
            Assert.AreEqual(map.center.y - 50f * map.width / (2f * BayMap.HALF), east.y, 0.01f);
            foreach (var far in new[] { new Vector3(900f, 0f, 0f), new Vector3(-900f, 0f, 900f), new Vector3(BayMap.HALF, 0f, -BayMap.HALF) })
            {
                Vector2 at = BayMapPage.Stands(far, map);
                Assert.That(at.x, Is.InRange(map.xMin + 25f, map.xMax - 25f));
                Assert.That(at.y, Is.InRange(map.yMin + 25f, map.yMax - 25f));
            }
        }

        [Test]
        public void TheListOfGunsLiesBesideTheSightAndOverNoButton()
        {
            foreach (var vs in new[] { new Vector2(1280f, 576f), new Vector2(1280f, 720f), new Vector2(1600f, 720f), new Vector2(1280f, 800f) })
                for (int i = 0; i < 3; i++)
                {
                    Rect row = BayHud.RowRect(vs, i);
                    Assert.Greater(row.xMin, vs.x * 0.55f, "a row lies over the sight at " + vs);
                    foreach (string id in new[] { "fire_r", "scope", "jump", "crouch", "prone", "wall", "grenade", "reload", "swap", "weapons" })
                    {
                        GRect2 b = HudLayout.HitRect(id, (GDict)HudLayout.DEFAULTS[id], new GVec2(vs.x, vs.y));
                        Assert.IsFalse(row.Overlaps(new Rect(b.position.x, b.position.y, b.size.x, b.size.y)), "row " + i + " lies over " + id + " at " + vs);
                    }
                }
        }

        [UnityTest]
        public IEnumerator WhoIsOutReadsHisPageAndTheButtonsOfTheFightAreGone()
        {
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            for (int i = 0; i < 20 && Object.FindFirstObjectByType<BayEntry>()?.Screen == null; i++)
                yield return null;
            var entry = Object.FindFirstObjectByType<BayEntry>();
            BayMatch match = entry.Match;
            var hud = Object.FindFirstObjectByType<HUD>();
            VisualElement all = hud.Minimap.Element.parent;
            Assert.AreEqual(0, hud.Wears(0) + hud.Wears(1), "he wears what he has not found");
            match.Me.Vest = 2;
            Assert.AreEqual(2, hud.Wears(1));
            match.ClockTo(BayTown.BOATS_S);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            var foe = (FighterBase)match.Fighters[3];
            match.You.TakeDamage(999.0, "body", foe, foe.transform.position);
            yield return new WaitForSecondsRealtime(3f);
            Assert.AreEqual(BayEnd.Out, match.Ended);
            Assert.AreEqual(DisplayStyle.Flex, all.Q("BayEnd").resolvedStyle.display, "no page");
            foreach (string part in new[] { "Hud Gun", "Hud Stick", "Hud fire_r", "Hud Info", "BayTop" })
                Assert.AreEqual(Visibility.Hidden, all.Q(part).resolvedStyle.visibility, part + " under the page");
            entry.EndPage.Watch();
            yield return null;
            yield return null;
            foreach (string part in new[] { "Hud Gun", "Hud Stick", "Hud fire_r" })
                Assert.AreEqual(Visibility.Hidden, all.Q(part).resolvedStyle.visibility, part + ": he has no hands any more");
            foreach (string part in new[] { "Hud Info", "Hud Over", "BayTop" })
                Assert.AreEqual(Visibility.Visible, all.Q(part).resolvedStyle.visibility, part + ": whom does he watch?");
            Rect next = all.Q("BayNEXT").worldBound, page = all.worldBound;
            Assert.IsTrue(page.Contains(next.min) && next.yMax < page.yMin + page.height * 0.84f, "NEXT lies over the line of the watched man: " + next + " of " + page);
        }

        [UnityTest]
        public IEnumerator OneTapOnTheListTakesTheGun()
        {
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            for (int i = 0; i < 20 && Object.FindFirstObjectByType<BayEntry>()?.Screen == null; i++)
                yield return null;
            BayMatch match = Object.FindFirstObjectByType<BayEntry>().Match;
            VisualElement all = Object.FindFirstObjectByType<HUD>().Minimap.Element.parent;
            match.ClockTo(BayTown.BOATS_S);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Vector3 feet = match.You.transform.localPosition;
            foreach (string gun in new[] { "ar", "smg" })
                match.Town.Loot.Put(new BayItem { Kind = BayKind.Gun, Gun = gun, Ammo = 9, Reserve = 9, Count = 1, X = feet.x + (gun == "ar" ? 0.6f : 1.4f), Y = feet.y, Z = -feet.z });
            yield return new WaitForSeconds(0.6f);
            VisualElement first = all.Q("BayGun0"), second = all.Q("BayGun1"), third = all.Q("BayGun2");
            Assert.IsNotNull(first, "no list for what lies at his feet");
            Assert.AreEqual(DisplayStyle.Flex, second.resolvedStyle.display);
            Assert.AreEqual(DisplayStyle.None, third.resolvedStyle.display, "two lie there, not three");
            Rect r = second.worldBound, page = all.worldBound;
            Assert.IsTrue(page.Contains(r.min) && page.Contains(r.max) && r.width > 0.2f * page.height && r.xMin > page.center.x, "the row lies at " + r + " of " + page);
            using (PointerDownEvent tap = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = r.center }))
            {
                tap.target = second;
                second.SendEvent(tap);
            }
            yield return null;
            Assert.AreEqual("smg", match.You.WeaponId(Core.Rules.Combat.Weapons.GUN), "the tap took nothing");
        }

        [UnityTest]
        public IEnumerator WhoIsOutSeesHisPlaceWatchesAndTheLastOneHasHisMoment()
        {
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            for (int i = 0; i < 20 && Object.FindFirstObjectByType<BayEntry>()?.EndPage == null; i++)
                yield return null;
            var entry = Object.FindFirstObjectByType<BayEntry>();
            BayMatch match = entry.Match;
            match.ClockTo(BayTown.BOATS_S);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            BayMan by = match.Town.Men[5];
            var killer = (FighterBase)match.Fighters[5];
            match.You.TakeDamage(999.0, "body", killer, killer.transform.position);
            Assert.IsFalse(match.You.IsAlive);
            Assert.AreEqual(BayEnd.Out, match.Ended);
            Assert.AreEqual(20, match.Me.Place);
            Assert.AreSame(by, match.Me.OutBy);
            Assert.AreEqual(1, by.Kills);
            Assert.IsFalse(entry.EndPage.Open, "the page stands over his fall");
            yield return new WaitForSecondsRealtime(BayEndPage.OUT_AFTER_S + 0.3f);
            Assert.IsTrue(entry.EndPage.Open, "no page for who is out");
            entry.EndPage.Watch();
            yield return null;
            Assert.IsFalse(entry.EndPage.Open);
            Assert.AreSame(by, match.Seen, "one watches the one who beat him");
            killer.TakeDamage(999.0, "body", match.Fighters[7] as FighterBase, killer.transform.position);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreSame(match.Town.Men[7], match.Seen, "then the one who beat that one");
            match.WatchNext(true);
            Assert.AreNotSame(match.Town.Men[7], match.Seen);
            Assert.IsTrue(match.Seen.Alive);
            Assert.AreEqual(18, match.AliveCount);
        }

        [UnityTest]
        public IEnumerator TheLastManStandingHasWon()
        {
            BayStart.Wanted = true;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            for (int i = 0; i < 20 && Object.FindFirstObjectByType<BayEntry>()?.EndPage == null; i++)
                yield return null;
            var entry = Object.FindFirstObjectByType<BayEntry>();
            BayMatch match = entry.Match;
            match.ClockTo(BayTown.BOATS_S);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            for (int i = 1; i < BayTown.MEN; i++)
                ((FighterBase)match.Fighters[i]).TakeDamage(999.0, "body", match.You, match.You.transform.position);
            Assert.AreEqual(1, match.AliveCount);
            Assert.AreEqual(BayEnd.Won, match.Ended);
            Assert.AreEqual(1, match.Me.Place);
            Assert.AreEqual(19, match.YourKills);
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsFalse(entry.EndPage.Open, "the page stands over his moment");
            float far = Vector3.Distance(Camera.main.transform.position, match.You.transform.position + Vector3.up);
            Assert.That(far, Is.InRange(0.8f, 4.5f), "the camera goes round him");
            yield return new WaitForSecondsRealtime(BayEndPage.WON_AFTER_S - 1.2f);
            Assert.IsTrue(entry.EndPage.Open, "no winner's page");
        }
    }
}
