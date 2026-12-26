using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/flow STEP 2): the results screen over the real Arena scene. The match's end hands its result to the
    /// scene's MatchScreens, whose ResultsScreen runs its frames with the capsule hero filming into its RenderTexture;
    /// CONTINUE opens page 2, LOBBY and PLAY AGAIN call the app's routing.
    /// </summary>
    public class ResultsSceneTests
    {
        ArenaEntry entry;

        [UnitySetUp]
        public IEnumerator LoadTheArenaScene()
        {
            if (!Services.TryGet<IUiFonts>(out _)) UiServices.Register();          // (the scene alone, without the Bootstrap's services)
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null && entry.Screens != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the arena and its screens");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator TheMatchesResultsRunOverTheArenaAndRouteBack()
        {
            var screens = entry.Screens;
            entry.Arena.EndRound(entry.Arena.Player);                // the match's end: the arena's own round flow, up to the results
            float until = Time.realtimeSinceStartup + (float)entry.Arena.ResultsDelay() + 6f;
            while (screens.ResultsView == null && Time.realtimeSinceStartup < until)
                yield return null;
            var results = screens.ResultsView;
            Assert.That(results, Is.Not.Null);
            string went = "";
            results.GoLobby = () => went += "lobby;";
            results.StartMatch = () => went += "match;";
            for (int i = 0; i < 6; i++)
                yield return null;                                   // (the entry calls Process each frame)
            Assert.That(results.Q<Label>("Title").text, Is.EqualTo("VICTORY"));
            Assert.That(results.Q<VisualElement>("HeroView"), Is.Not.Null);
            results.ContinueButton.EmitPressed();
            yield return null;
            Assert.That(results.Page, Is.EqualTo(2));
            Assert.That(results.Q<VisualElement>("YourRow"), Is.Not.Null);
            results.GoBack();                                        // (page 2: back to page 1)
            Assert.That(results.Page, Is.EqualTo(1));
            results.PlayAgainButton.EmitPressed();
            results.ShowPage(2);
            results.LobbyButton.EmitPressed();
            Assert.That(went, Is.EqualTo("match;lobby;"));
        }

        /// After a SQUAD the mates stand beside the player as real bodies: he with the page, each of them a frame after the one before,
        /// at his own place, in his own look and in the film's light alone; the best of the team has the win's pose; all of it goes
        /// with the page.
        [UnityTest]
        public IEnumerator AfterATeamsMatchEachMateComesInAFrameOfHisOwn()
        {
            var team = new List<ResultsTeam.One>
            {
                new ResultsTeam.One { Me = true, Name = "ME", Bundle = "default" },
                new ResultsTeam.One { Name = "ANN", Bundle = "desert", Best = true, X = -0.75f, Back = 0.4f },
                new ResultsTeam.One { Name = "BOB", Bundle = "neon", X = 0.75f, Back = 0.4f },
                new ResultsTeam.One { Name = "CAT", Bundle = "wolf", X = -1.5f, Back = 0.4f },
            };
            var page = new VisualElement();
            var box = new VisualElement();
            page.Add(box);
            var view = new ModelHeroView();
            view.ShowTeam(box, team, true, "victory_pose");
            Assert.That(page.Q("MateName_3"), Is.Not.Null, "their names come with the page");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Assert.That(view.Root, Is.Null, "without a screen only the place is made");
                yield break;
            }
            Assert.That(view.Mates, Is.Empty, "the page's first picture is out before them");
            for (int i = 0; i < 12 && view.Mates.Count < 3; i++)
            {
                int before = view.Mates.Count;
                yield return null;
                Assert.That(view.Mates.Count - before, Is.LessThanOrEqualTo(1), "one a frame");
            }
            Assert.That(view.Mates.Count, Is.EqualTo(3));
            TestContext.WriteLine("the slowest mate took " + view.LongestMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms");
            Assert.That(view.Model.Locomotion.WeaponId, Is.EqualTo(ModelHeroView.GUN), "the best one has the pose, not he");
            for (int i = 0; i < 3; i++)
            {
                CharacterModel mate = view.Mates[i];
                ResultsTeam.One who = team[i + 1];
                Vector3 at = mate.transform.parent.localPosition;
                Assert.That((at.x, at.z), Is.EqualTo((who.X, who.Back)), who.Name + ": beside him and behind");
                Assert.That(mate.Bundle, Is.EqualTo(who.Bundle), who.Name);
                Assert.That(mate.Locomotion.WeaponId, Is.EqualTo(who.Best ? ModelHeroView.GUN_RAISED : ModelHeroView.GUN), who.Name);
                foreach (Renderer r in mate.GetComponentsInChildren<Renderer>(true))
                    Assert.That(r.gameObject.layer, Is.EqualTo(ModelHeroView.LAYER), who.Name + ": " + r.name + " stays out of the arena's sun");
            }
            Assert.That((view.Target.width, view.Target.height), Is.EqualTo((CapsuleHeroView.TEAM_W, CapsuleHeroView.TEAM_H)));
            // the best of them cheers until the page says so, then he takes the pose that stays, the gun still in his hand
            CharacterModel best = view.Mates[0];
            Assert.That(best.Playback.Current, Is.EqualTo(CharacterClips.Victory));
            view.TakePose();
            Assert.That(best.Playback.Current, Is.EqualTo(CharacterClips.VictoryPose));
            Assert.That((best.Locomotion.ShowWeapon, best.Locomotion.WeaponId), Is.EqualTo((true, ModelHeroView.GUN_RAISED)));
            Assert.That(view.Mates[1].Playback.Current, Is.Not.EqualTo(CharacterClips.VictoryPose), "the others stand calm");
            yield return null;
            Assert.That(best.Playback.Current, Is.EqualTo(CharacterClips.VictoryPose));
            GameObject stage = view.Root;
            view.Dispose();
            yield return null;
            Assert.That(stage == null, Is.True, "they go with the page");
        }

        /// A page that shows its end at once (a tap, a phone without animations): who is made after it stands in his pose from his first moment.
        [UnityTest]
        public IEnumerator AMateMadeAfterTheEndWasShownStandsInHisPoseAtOnce()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                yield break;
            var team = new List<ResultsTeam.One>
            {
                new ResultsTeam.One { Me = true, Name = "ME", Bundle = "default" },
                new ResultsTeam.One { Name = "ANN", Bundle = "desert", Best = true, X = -0.75f, Back = 0.4f },
            };
            var page = new VisualElement();
            var box = new VisualElement();
            page.Add(box);
            var view = new ModelHeroView();
            view.ShowTeam(box, team, true, "victory_pose");
            view.TakePose();
            for (int i = 0; i < 12 && view.Mates.Count < 1; i++)
                yield return null;
            Assert.That(view.Mates[0].Playback.Current, Is.EqualTo(CharacterClips.VictoryPose));
            view.Dispose();
            var alone = new ModelHeroView();
            alone.Show(box, true, "default", "victory");
            Assert.That(alone.Model.Playback.Current, Is.EqualTo(CharacterClips.Victory), "a player who chose the cheer for his pose");
            alone.TakePose();
            Assert.That(alone.Model.Playback.Current, Is.EqualTo(CharacterClips.Victory), "goes on with it");
            alone.Dispose();
            alone = new ModelHeroView();
            alone.Show(box, false, "default", "victory_pose");
            alone.TakePose();
            Assert.That(alone.Model.Playback.Current, Is.Not.EqualTo(CharacterClips.VictoryPose), "nobody who lost takes it");
            alone.Dispose();
        }
    }
}
