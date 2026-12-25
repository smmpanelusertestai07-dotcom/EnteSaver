using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Shop;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/squad STEP 2): the TeamArena scene as game.gd's arena_scene opens it for a team match on this phone
    /// (GameScenes.ArenaScene), in the engine's own frame loop. TeamArenaEntry builds the team arena on the world lane's
    /// CARGO CAGE from Game.team_match (a SQUAD here: 8 fighters, LONE WOLF · SQUAD, stage 2 of 120 s), or a TRAINING
    /// GROUND DUO when there is none (the scene loaded straight away); the bots pick their guns in the prep on the scene's
    /// own physics ticks; once the player is out of the fight the camera follows the nearest teammate still UP after the
    /// fall was shown (spectating_now, counted in the camera's frames). No HUD here (ArenaEntry.NewHud null): the
    /// temporary touch driver drives the player; a session that ended during the load leaves no player to drive.
    /// </summary>
    public class TeamArenaSceneTests
    {
        Func<Transform, IHud> hudBefore;
        string folder;

        [SetUp]
        public void NoHud()
        {
            hudBefore = ArenaEntry.NewHud;
            ArenaEntry.NewHud = null;
            ResetServices();
        }

        // Services has no single Unregister: the tests' reset (PLAN 2.2), as ArenaPracticeSceneTests does; the next
        // AppRoot.Start registers again.
        static void ResetServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [TearDown]
        public void PutBack()
        {
            ArenaEntry.NewHud = hudBefore;
            ResetServices();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        static IEnumerator LoadTheScene(Action<TeamArenaEntry> found)
        {
            Assert.That(SceneEntry.EntryFor(SceneNames.TeamArena), Is.EqualTo(typeof(TeamArenaEntry)), "the TeamArena scene's entry");
            yield return SceneManager.LoadSceneAsync(SceneNames.TeamArena, LoadSceneMode.Single);
            // TeamArenaEntry builds the match in its Start, before the scene's first frame is drawn
            float until = Time.realtimeSinceStartup + 10f;
            TeamArenaEntry entry;
            while (true)
            {
                entry = Object.FindAnyObjectByType<TeamArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "TeamArenaEntry builds the team arena");
                yield return null;
            }
            found(entry);
        }

        [UnityTest]
        public IEnumerator WithNoTeamMatchTheSceneIsATrainingDuo()
        {
            TeamArenaEntry entry = null;
            yield return LoadTheScene(e => entry = e);
            Arena arena = entry.Arena;
            Assert.That(arena.IsTeamArena, Is.True);
            Assert.That(arena.Map, Is.InstanceOf<MapBuilder>(), "the world lane's CARGO CAGE");
            Assert.That(arena.TeamSize, Is.EqualTo(2));
            Assert.That(arena.Fighters, Has.Count.EqualTo(4));
            Assert.That(arena.ModeName, Is.EqualTo("TRAINING GROUND · DUO"));
            Assert.That(arena.Player, Is.SameAs(arena.SlotFighter(0)));
            Assert.That(arena.Player.Camera, Is.SameAs(Camera.main), "the scene's Main Camera is the player's view");
            Assert.That(Camera.main.clearFlags, Is.EqualTo(CameraClearFlags.Skybox), "over the map's sky");
            Assert.That(entry.Hud, Is.Null);
            Assert.That(entry.Driver, Is.Not.Null, "no HUD: the temporary touch driver");
            Assert.That(entry.Driver.Player, Is.SameAs(arena.Player));
            Assert.That(entry.Screens, Is.Not.Null);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            // every bot picks its own gun in 1.5 to 3.5 s of the prep's physics ticks
            float until = Time.realtimeSinceStartup + 15f;
            while (arena.PickTimer(1) >= 0.0 || arena.PickTimer(2) >= 0.0 || arena.PickTimer(3) >= 0.0)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the bots' picks");
                yield return new WaitForFixedUpdate();
            }
            for (int s = 1; s < 4; s++)
                Assert.That(Weapons.PICKABLE, Does.Contain(arena.PickedBySlot[s]), "bot " + s + "'s gun");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep), "the prep runs TEAM_PREP_S");
        }

        /// GUN COUNTER in the real scene with the real HUD: the page opens with the counter, a tap buys, READY of everybody
        /// begins the fight and the page is gone.
        [UnityTest]
        public IEnumerator AMatchWithACounterOpensItsPageAndGoesOnToTheFight()
        {
            folder = PlatformTestKit.NewFolder();
            var game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();
            Services.Register(game);
            GDict match = TeamRules.OfflineMatch(4, "training", 1, "ME", "default");
            match["shop"] = true;
            game.TeamMatch = match;
            UiServices.Register();          // (the scene alone, without the Bootstrap's services: the HUD draws with them)
            ArenaEntry.NewHud = hudBefore;
            TeamArenaEntry entry = null;
            yield return LoadTheScene(e => entry = e);
            Arena arena = entry.Arena;
            float until = Time.realtimeSinceStartup + 10f;
            while ((entry.Shop == null || !entry.Shop.Open) && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(entry.Shop, Is.Not.Null, "the counter's page");
            Assert.That(entry.Shop.Open, Is.True);
            yield return null;
            entry.Shop.LayOut(entry.Shop.Page.layout.size);
            entry.Shop.Tap(entry.Shop.BoxOf(ShopRules.HELMET).center);
            Assert.That(arena.Shop.Man(arena.MySlot).Helmet, Is.True);
            Assert.That(arena.Player.HelmetStops, Is.EqualTo(Weapons.HELMET_REDUCTION));
            // LOOK puts the page down; a finger on the tab that brings it back presses nothing under the tab
            Vector2 size = entry.Shop.Page.layout.size;
            entry.Shop.Tap(new Vector2(size.x - 60f * size.y / 720f, 50f * size.y / 720f));
            Assert.That(entry.Shop.Open, Is.False);
            var fingers = new ScriptedTouchSource();
            TouchRouter router = ((HUD)entry.Hud).Router;
            router.SetSource(fingers);
            yield return null;
            yield return null;
            Rect tab = entry.Shop.Page.parent.Q("HudShopTab").layout;
            fingers.Down(0, CanvasSpace.OfScreen(Screen.width, Screen.height).ToScreen(tab.center));
            yield return null;
            yield return null;
            Assert.That(router.TryGetClaim(0, out TouchClaim held) && ReferenceEquals(held.Owner, entry.Shop), Is.True, "the tab at " + tab);
            fingers.Up(0);
            yield return null;
            entry.Shop.LayOut(size);
            entry.Shop.Tap(entry.Shop.BoxOf(ShopRules.READY).center);
            until = Time.realtimeSinceStartup + 25f;
            while (arena.Phase == ArenaPhase.Prep && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(entry.Shop.Open, Is.False);
        }

        /// <summary>arena.gd _ready's return when the session ended during the load (Game.online, no session in it): the
        /// arena stays its map alone, with no fighters, so there is no player for the temporary touch driver (as in
        /// ArenaEntry), and the scene starts without an error.</summary>
        [UnityTest]
        public IEnumerator ASessionOverDuringTheLoadLeavesNoPlayerToDrive()
        {
            folder = PlatformTestKit.NewFolder();
            var game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();
            Services.Register(game);
            game.Online = true;                     // (an online match was on its way; its session is over, none here)
            var noticeWas = Arena.MatchNotice;
            try
            {
                TeamArenaEntry entry = null;
                yield return LoadTheScene(e => entry = e);
                Assert.That(entry.Arena.Player, Is.Null, "no fighters: _ready returned before _spawn_fighters");
                Assert.That(entry.Arena.Fighters, Is.Empty);
                Assert.That(entry.Hud, Is.Null);
                Assert.That(entry.Driver, Is.Null, "no player to drive");
                Assert.That(game.Online, Is.False, "back to the lobby");
                Assert.That(Arena.MatchNotice, Has.Count.EqualTo(2));
                Assert.That(Arena.MatchNotice[0], Is.EqualTo("OPPONENT LEFT"), "the lobby says why");
                yield return null;                  // (a frame of the scene as it stays)
            }
            finally
            {
                Arena.MatchNotice = noticeWas;
            }
        }

        [UnityTest]
        public IEnumerator ASquadFromTheLobbyAndTheViewOfAMateOnceOut()
        {
            folder = PlatformTestKit.NewFolder();
            var game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();                 // (a running game's settings: the fight start's own pick saves last_pick)
            Services.Register(game);
            game.TeamMatch = TeamRules.OfflineMatch(4, "squad", 0, "ME", "default");
            Assert.That(GameScenes.ArenaScene(game.TeamMatch), Is.EqualTo(SceneNames.TeamArena), "game.gd arena_scene: a team match here");
            TeamArenaEntry entry = null;
            yield return LoadTheScene(e => entry = e);
            Arena arena = entry.Arena;
            Assert.That(arena.TeamSize, Is.EqualTo(4));
            Assert.That(arena.Fighters, Has.Count.EqualTo(8));
            Assert.That(arena.ModeName, Is.EqualTo("LONE WOLF · SQUAD"));
            Assert.That(arena.Stage2Time(), Is.EqualTo(RoundRules.SQUAD_STAGE2_S));
            Assert.That(arena.Player.DisplayName, Is.EqualTo("ME"));

            // the fight: the prep cut short
            arena.PrepLeft = 0.05;
            float until = Time.realtimeSinceStartup + 5f;
            while (arena.Phase != ArenaPhase.Fight)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the fight starts");
                yield return new WaitForFixedUpdate();
            }
            Assert.That(game.Profile["matches"], Is.EqualTo(1L), "round 1's fight counts the match");

            // out: after the fall (Player.SPECTATE_WAIT_S of the camera's frames) the nearest teammate UP: slot 2, SPAWN_BACK
            // behind the player's spot (slot 1 stands two SPAWN_SIDE beside it); the bots stand still (no brain yet)
            Player player = arena.Player;
            player.Die(arena.SlotFighter(4));
            until = Time.realtimeSinceStartup + (float)Player.SPECTATE_WAIT_S + 5f;
            while (arena.Spectated() == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the camera goes to a teammate");
                yield return null;
            }
            Assert.That(arena.Spectated(), Is.SameAs(arena.SlotFighter(2)), "the nearest teammate UP");
            arena.SpectateNext();
            Assert.That(player.Spectating, Is.SameAs(arena.SlotFighter(3)), "NEXT");
        }

        /// <summary>Not Godot's, which saves all settings with the pick: the file is written when the round is over (KeptPick,
        /// ArenaTeamRoundsTests), or here, as the match is left before that.</summary>
        [UnityTest]
        public IEnumerator AMatchLeftInItsRoundHasThePlayersPickInTheFile()
        {
            folder = PlatformTestKit.NewFolder();
            var files = new FileStore(folder, new Log());
            var game = new GameState(files, null, null, null);
            game.LoadAll();
            Services.Register(game);
            TeamArenaEntry entry = null;
            yield return LoadTheScene(e => entry = e);
            entry.Arena.OnTeamWeaponPicked("sg");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("sg"));
            yield return OwnScene.Only("TeamArenaSceneTests.Left");
            Assert.That(entry == null, Is.True, "the match's scene is gone");
            var next = new GameState(files, null, null, null);
            next.LoadAll();
            Assert.That(next.Settings["last_pick"], Is.EqualTo("sg"), "the panel stands on it after the app's next start");
        }

        [UnityTest]
        public IEnumerator TheBotsWearOutfitsOnlyTheOtherTeamIsOutlinedAndTheReviverKneels()
        {
            TeamArenaEntry entry = null;
            yield return LoadTheScene(e => entry = e);
            Arena arena = entry.Arena;
            Player p = arena.Player;
            // _spawn_fighters' setup_fighter(outfit, pick): the player in the profile's outfit, each bot of an offline
            // match in the one BundleBody.pick_bot_bundle draws
            Assert.That(p.Model, Is.Not.Null, "the player's character model");
            Assert.That(p.Model.Bundle, Is.EqualTo(Player.ProfileBundle()));
            string[] outfits = CharacterBundles.BotBundlesFor((int)Player.Setting("graphics", 1.0));
            for (int s = 1; s < 4; s++)
            {
                Assert.That(arena.SlotFighter(s).Model, Is.Not.Null, "bot " + s + "'s character model");
                Assert.That(outfits, Does.Contain(arena.SlotFighter(s).Model.Bundle), "bot " + s + " wears a bot outfit");
                for (int other = 0; other < s; other++)
                    Assert.That(arena.SlotFighter(s).Model.Bundle, Is.Not.EqualTo(arena.SlotFighter(other).Model.Bundle),
                        "fighters " + s + " and " + other + ": there are looks enough for four, so no two are dressed alike");
            }
            // apply_outlines over team_arena.gd is_enemy (ENEMY OUTLINE on, as a new install has it): the other team only; the
            // line itself is there once he is near (CharacterLineTests)
            Assert.That(p.Model.Outlined, Is.False, "never the player's own");
            Assert.That(arena.SlotFighter(1).Model.Outlined, Is.False, "never a teammate");
            Assert.That(arena.SlotFighter(2).Model.Side == FighterSide.Enemy && arena.SlotFighter(3).Model.Side == FighterSide.Enemy,
                Is.True, "the other team");

            // start_revive's model.play_heal(true): the reviver kneels; _end_revive's play_heal(false) stands it up
            arena.PrepLeft = 0.05;
            float until = Time.realtimeSinceStartup + 5f;
            while (arena.Phase != ArenaPhase.Fight)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the fight starts");
                yield return new WaitForFixedUpdate();
            }
            for (int s = 1; s < 4; s++)
                ((Bot)arena.SlotFighter(s)).Frozen = true;
            var mate = (Bot)arena.SlotFighter(1);
            mate.Place(Vector3.Lerp(mate.transform.localPosition, p.transform.localPosition, 0.5f));   // within REVIVE_RANGE
            FighterBase foe = arena.SlotFighter(2);
            mate.TakeDamage(9999.0, "head", foe, foe.transform.position);
            Assert.That(mate.Knocked, Is.True, "knocked, its teammate UP");
            Assert.That(arena.StartRevive(p, mate), Is.True, "the player starts the revive");
            Assert.That(p.Model.Locomotion.Healing, Is.True, "the reviver kneels (the heal's loop)");
            arena.CancelRevive(p);
            Assert.That(p.Model.Locomotion.Healing, Is.False, "and stands when the revive ends");
        }
    }
}
