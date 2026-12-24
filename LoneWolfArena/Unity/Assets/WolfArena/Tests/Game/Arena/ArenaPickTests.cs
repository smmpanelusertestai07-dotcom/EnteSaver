using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The prep's weapon pick of a counted match (combat lane; arena.gd on main 041233d: _spawn_fighters' last_pick,
    /// _start_prep's pick round, _i_pick, the bot's pick in the prep's ticks, _bot_choice, _apply_pick, _start_fight's
    /// fallback): round 1's prep waits for this player's pick with the fists in hand, the pick lands on both fighters and
    /// is kept, a prep that runs out takes the preselected gun; the pair's second round says its gun; the next pair is
    /// the bot's, watched, picked off the cooldowns. The rounds after the first come from the round flow (its next
    /// round: round_index, then _start_prep), started here by hand.
    /// </summary>
    public class ArenaPickTests
    {
        GameObject parent;
        Camera camera;
        MatchLog log;
        float scale3D;

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            scale3D = GraphicsLevels.Scale3D;
            Services.Register<IAudio>(new MatchAudio());
            log = new MatchLog();
            parent = new GameObject("ArenaPickTests");
            camera = new GameObject("ArenaPickTests camera", typeof(Camera)).GetComponent<Camera>();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            foreach (var r in parent.GetComponentsInChildren<Renderer>(true))
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
        }

        GameState NewGame(IFileStore files = null)
        {
            var game = new GameState(files ?? new EmptyFiles(), null, null, log);
            game.LoadAll();         // (a running game's settings: the pick is kept as last_pick)
            Services.Register(game);
            return game;
        }

        // the gun the pick panel stands on after the app's next start
        string PickAtTheNextStart(IFileStore files)
        {
            var next = new GameState(files, null, null, log);
            next.LoadAll();
            return GV.Str(next.Settings.Get("last_pick"));
        }

        Arena NewArena(IHud hud) => Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false);

        static IEnumerable<FighterBase> Fighters(Arena arena) => new FighterBase[] { arena.Player, arena.Bot };

        // The prep of round `r`, as the round flow's next round starts it (round_index, then _start_prep).
        static void NextPrep(Arena arena, int r)
        {
            typeof(Arena).GetProperty(nameof(Arena.RoundIndex)).GetSetMethod(true).Invoke(arena, new object[] { r });
            typeof(Arena).GetMethod("StartPrep", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(arena, null);
        }

        static void HoldTheGun(Arena arena, string gun)
        {
            foreach (FighterBase f in Fighters(arena))
            {
                Assert.That(f.WeaponId(Weapons.GUN), Is.EqualTo(gun), f.name);
                Assert.That(f.AwaitingPick, Is.False, f.name);
                Assert.That(f.Current, Is.EqualTo(Weapons.GUN), f.name + ": the gun in hand");
            }
        }

        static void WaitWithTheFists(Arena arena)
        {
            foreach (FighterBase f in Fighters(arena))
            {
                Assert.That(f.AwaitingPick, Is.True, f.name);
                Assert.That(f.Current, Is.EqualTo(Weapons.FISTS), f.name + ": await_pick, the fists only until the pick");
            }
        }

        [Test]
        public void RoundOnesPrepWaitsForThisPlayersPickWithTheFistsInHand()
        {
            GameState game = NewGame();
            game.Settings["last_pick"] = "sniper";
            var hud = new MatchHud();
            Arena arena = NewArena(hud);
            foreach (FighterBase f in Fighters(arena))
                Assert.That(f.WeaponId(Weapons.GUN), Is.EqualTo("sniper"), f.name + ": setup_fighter(bundle, last_pick)");
            WaitWithTheFists(arena);
            Assert.That(hud.Calls, Is.EqualTo(new[] { "OpenWeaponPick" }), "_i_pick(): this player picks the first pair");
            Assert.That(arena.PickedWeapon, Is.EqualTo(""));
            Assert.That(arena.PickNote, Is.EqualTo(""), "no line under PREPARE: the panel is this player's");
            Assert.That(arena.PreselectedPick(), Is.EqualTo("sniper"), "the panel starts on last_pick");
            Assert.That(arena.PickCooldowns(), Is.Empty, "round 1: no gun rests");
            Assert.That(arena.PickCooldowns(), Is.SameAs(arena.PickCooldowns()), "worked out once a round");

            // the pick lands: both fighters' kit, kept as last_pick, resting for the next pairs' picks
            arena.OnWeaponPicked("sg");
            Assert.That(arena.PickedWeapon, Is.EqualTo("sg"));
            Assert.That(arena.Picks[1], Is.EqualTo("sg"));
            Assert.That(game.Settings["last_pick"], Is.EqualTo("sg"));
            Assert.That(arena.PickNote, Is.EqualTo(""));
            Assert.That(log.Lines, Does.Contain("[LoneWolf] weapon picked: sg"));
            HoldTheGun(arena, "sg");

            // the fight: nothing left to pick
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(hud.Calls, Does.Not.Contain("CloseWeaponPick"));
            HoldTheGun(arena, "sg");
        }

        [Test]
        public void APrepThatRunsOutBeforeThePickTakesThePreselectedGun()
        {
            GameState game = NewGame();
            game.Settings["last_pick"] = "smg";
            var hud = new MatchHud();
            Arena arena = NewArena(hud);
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(hud.Calls, Is.EqualTo(new[] { "OpenWeaponPick", "CloseWeaponPick", "ShowRoundBanner 1|" + arena.MapName + "|" }),
                "_start_fight: hud.close_weapon_pick(), then _on_weapon_picked(preselected_pick())");
            Assert.That(arena.PickedWeapon, Is.EqualTo("smg"));
            Assert.That(arena.Picks[1], Is.EqualTo("smg"));
            Assert.That(game.Settings["last_pick"], Is.EqualTo("smg"));
            HoldTheGun(arena, "smg");
        }

        /// One press and it goes on: PICK_SEEN_S to see what was taken, then the short prep of a round without a pick (the
        /// Godot game waits out the pick's 15 s).
        [Test]
        public void ThePrepGoesOnOnceTheGunIsPickedAndNeverLastsLonger()
        {
            const double Seen = RoundRules.PICK_SEEN_S + Arena.PREP_SHORT;
            Assert.That(RoundRules.PICK_SEEN_S, Is.GreaterThanOrEqualTo(0.6));
            Arena arena = NewArena(new MatchHud());
            for (int i = 0; i < 120; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(arena.PrepLeft, Is.EqualTo(Arena.PREP_TIME - 2.0).Within(1e-9), "till then the whole time to pick in");
            arena.OnWeaponPicked("sg");
            Assert.That(arena.PrepLeft, Is.EqualTo(Seen));
            int ticks = 0;
            while (arena.Phase == ArenaPhase.Prep && ticks < 1000)
            {
                arena.Tick(FighterMotion.Dt);
                ticks++;
            }
            Assert.That(ticks * FighterMotion.Dt, Is.EqualTo(Seen).Within(2 * FighterMotion.Dt), "then the fight");
            HoldTheGun(arena, "sg");

            NextPrep(arena, 5);
            arena.PrepLeft = 2.0;
            arena.OnWeaponPicked("ak");
            Assert.That(arena.PrepLeft, Is.EqualTo(2.0), "a late pick makes nothing longer");
        }

        /// <summary>Not Godot's, which saves all settings with the pick, just before the fight (KeptPick).</summary>
        [Test]
        public void APickIsWrittenOnceItsRoundIsOver()
        {
            var files = new KeptFiles();
            GameState game = NewGame(files);
            Arena arena = NewArena(new MatchHud());
            int before = files.Written(GameState.SETTINGS_PATH), told = 0;
            game.SettingsChanged += () => told++;
            arena.OnWeaponPicked("sg");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("sg"), "kept at once");
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(files.Written(GameState.SETTINGS_PATH), Is.EqualTo(before), "no settings written as the fight begins");
            Assert.That(told, Is.Zero, "nor all of them applied again");

            arena.EndRound(arena.Player);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(files.Written(GameState.SETTINGS_PATH), Is.EqualTo(before + 1), "both stand still: written");
            Assert.That(PickAtTheNextStart(files), Is.EqualTo("sg"));
            arena.AppPaused();
            Assert.That(files.Written(GameState.SETTINGS_PATH), Is.EqualTo(before + 1), "once");
            Assert.That(told, Is.Zero, "no other setting changed: nobody is told");
        }

        [Test]
        public void TheSameGunAgainIsNotWritten()
        {
            var files = new KeptFiles();
            GameState game = NewGame(files);
            game.Settings["last_pick"] = "smg";
            Arena arena = NewArena(new MatchHud());
            int before = files.Written(GameState.SETTINGS_PATH);
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.PickedWeapon, Is.EqualTo("smg"), "no pick by the fight's start: the gun picked last");
            arena.EndRound(arena.Player);
            Assert.That(files.Written(GameState.SETTINGS_PATH), Is.EqualTo(before));
        }

        [Test]
        public void AnAppThatGoesAwayInTheRoundHasThePickInItsFile()
        {
            var files = new KeptFiles();
            NewGame(files);
            Arena arena = NewArena(new MatchHud());
            arena.OnWeaponPicked("sg");
            arena.AppPaused();
            Assert.That(PickAtTheNextStart(files), Is.EqualTo("sg"), "to the background");
            arena.OnWeaponPicked("sniper");
            typeof(Arena).GetMethod("OnApplicationQuit", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(arena, null);
            Assert.That(PickAtTheNextStart(files), Is.EqualTo("sniper"), "closed");
        }

        [Test]
        public void ThePairsSecondRoundSaysItsGunAndTheBotPicksTheNextPair()
        {
            var hud = new MatchHud();
            Arena arena = NewArena(hud);           // (no GameState: a new install's settings)
            arena.OnWeaponPicked("ar");

            // round 2: the pair's second round keeps its gun: no panel, the short prep, the line under PREPARE says it
            NextPrep(arena, 2);
            Assert.That(arena.PrepLeft, Is.EqualTo(Arena.PREP_SHORT));
            Assert.That(arena.PickNote, Is.EqualTo("WEAPON: M4A1"));
            Assert.That(arena.PickedWeapon, Is.EqualTo("ar"));
            Assert.That(hud.Calls, Is.EqualTo(new[] { "OpenWeaponPick" }), "round 1's panel only");
            HoldTheGun(arena, "ar");

            // round 3: the bot's pair (offline it picks 2.5 to 5 s into the prep), its panel watched read-only
            NextPrep(arena, 3);
            Assert.That(arena.PrepLeft, Is.EqualTo(Arena.PREP_TIME));
            Assert.That(hud.Calls, Is.EqualTo(new[] { "OpenWeaponPick", "WatchWeaponPick" }));
            Assert.That(arena.PickNote, Is.EqualTo(arena.Bot.DisplayName + " IS PICKING THE WEAPON"));
            Assert.That(arena.PickedWeapon, Is.EqualTo(""));
            Assert.That(arena.PickCooldowns()["ar"], Is.EqualTo(4), "the first pair's gun rests: 4 ROUNDS");
            WaitWithTheFists(arena);
            int ticks = 0;
            while (arena.PickedWeapon == "" && ticks < 400)
            {
                arena.Tick(FighterMotion.Dt);
                ticks++;
            }
            Assert.That(ticks, Is.InRange(150, 301), "_bot_pick_t = _rng.randf_range(2.5, 5.0)");
            string gun = arena.PickedWeapon;
            Assert.That(Weapons.PICKABLE, Does.Contain(gun), "_bot_choice(): one of the free guns");
            Assert.That(gun, Is.Not.EqualTo("ar"), "never one that rests");
            Assert.That(arena.Picks[3], Is.EqualTo(gun));
            Assert.That(arena.PickNote, Is.EqualTo(arena.Bot.DisplayName + " PICKED: " + Weapons.DEFS[gun].Name));
            HoldTheGun(arena, gun);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(arena.PrepLeft, Is.EqualTo(RoundRules.PICK_SEEN_S + Arena.PREP_SHORT - FighterMotion.Dt).Within(1e-9),
                "nobody waits out the rest of the pick's time");

            // the fight: the pick was the bot's, so nothing is closed or taken for this player
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(hud.Calls, Does.Not.Contain("CloseWeaponPick"));
            Assert.That(arena.PickedWeapon, Is.EqualTo(gun));
            HoldTheGun(arena, gun);
        }
    }
}
