using System.Collections.Generic;
using System.Linq;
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
    /// TRY IT (the page GUNS): the training starts with that gun in hand, without the gun pick, once, and the player's own
    /// last pick stays what it was. Without one, or with a name no gun has, everything is as ever.
    /// </summary>
    public class ArenaTryGunTests
    {
        GameObject parent;
        Camera camera;
        GameState game;
        MatchHud hud;
        float scale3D;

        static List<string> Guns => Weapons.GunIds();

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            scale3D = GraphicsLevels.Scale3D;
            game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            game.LoadAll();
            game.Settings["last_pick"] = "smg";
            Services.Register(game);
            Services.Register<IAudio>(new MatchAudio());
            hud = new MatchHud();
            parent = new GameObject("ArenaTryGunTests");
            camera = new GameObject("ArenaTryGunTests camera", typeof(Camera)).GetComponent<Camera>();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
        }

        Arena NewArena(bool practice)
        {
            hud.Calls.Clear();
            return Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, practice);
        }

        static bool Panel(MatchHud h) => h.Calls.Any(c => c.Contains("WeaponPick") && !c.StartsWith("Close"));

        [TestCaseSource(nameof(Guns))]
        public void TheTrainingStartsWithTheGunInHand(string id)
        {
            game.TryGun = id;
            Arena arena = NewArena(true);
            Assert.That(Panel(hud), Is.False, "no gun pick");
            Assert.That(arena.Player.Gun().Def.Id, Is.EqualTo(id), "in the player's hands");
            Assert.That(arena.Bot.Gun().Def.Id, Is.EqualTo(id), "the dummy holds the same");
            Assert.That(arena.RoundGun(), Is.EqualTo(id), "CHANGE GUN opens on it");
            Assert.That(arena.PickNote, Is.EqualTo("WEAPON: " + Weapons.DEFS[id].Name));
            Assert.That(arena.PrepLeft, Is.EqualTo(RoundRules.PICK_SEEN_S).Within(1e-9), "the gate opens as after a pick");
            Assert.That(game.TryGun, Is.Empty, "used once");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("smg"), "the own pick stays");
            for (int k = 0; k < 600 && arena.Phase != ArenaPhase.Fight; k++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "and the fight begins");
            Assert.That(arena.Player.Gun().Def.Id, Is.EqualTo(id));
        }

        [Test]
        public void TheNextTrainingStartsWithTheGunPick()
        {
            game.TryGun = "sniper";
            Object.DestroyImmediate(NewArena(true).gameObject);
            Arena arena = NewArena(true);
            Assert.That(Panel(hud), Is.True, "the panel is back");
            Assert.That(arena.PreselectedPick(), Is.EqualTo("smg"), "on the player's own gun");
        }

        [TestCase("")]
        [TestCase("no_such_gun")]
        [TestCase("fists")]
        [TestCase(null)]
        public void WithoutAGunToTryTheTrainingIsAsEver(string id)
        {
            game.TryGun = id;
            Arena arena = NewArena(true);
            Assert.That(Panel(hud), Is.True, "the gun pick opens");
            Assert.That(arena.PickedWeapon, Is.Empty);
            Assert.That(game.TryGun, Is.Empty);
        }

        [Test]
        public void AMatchNeverTakesIt()
        {
            game.TryGun = "sniper";
            Arena arena = NewArena(false);
            Assert.That(Panel(hud), Is.True, "a match's own gun pick opens");
            Assert.That(arena.PickedWeapon, Is.Empty);
            Assert.That(arena.Player.Gun().Def.Id, Is.EqualTo("smg"));
            Assert.That(game.TryGun, Is.Empty, "and nothing is left for a later training");
        }
    }
}
