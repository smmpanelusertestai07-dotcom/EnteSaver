using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/squad STEP 1): the eliminated player's camera in the Arena scene's own frame loop (player.gd
    /// _process on main 46a80e5): eliminated by the bot, the camera first looks down at the own body (the rig sinking to
    /// 0.6 m, the view easing to -38 degrees, the spring to 4.5 m), then after the 1 s wait cuts once to the killer and
    /// follows it from behind its shoulder (its eye height, CAM_DIST); KitAtDeath holds what the player carried.
    /// </summary>
    public class ArenaEliminatedCameraTests
    {
        ArenaEntry entry;
        Player player;
        Bot bot;

        // No HUD (ArenaEntry.NewHud null): these tests drive the player themselves (its touch driver off), as
        // ArenaCameraTests do; the match's HUD comes back after each.
        [TearDown]
        public void TheHudBack() => ArenaEntry.NewHud = ArenaEntry.MatchHud;

        [UnitySetUp]
        public IEnumerator LoadTheArenaScene()
        {
            ArenaEntry.NewHud = null;
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the TRAINING GROUND");
                yield return null;
            }
            player = entry.Arena.Player;
            bot = entry.Arena.Bot;
            entry.Driver.enabled = false;
        }

        static IEnumerator For(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end)
                yield return null;
        }

        [UnityTest]
        public IEnumerator TheCameraLooksDownAtTheBodyThenCutsToTheKiller()
        {
            yield return For(0.5f);
            int walls = player.Shields, frags = player.Grenades, medkits = player.Medkits;
            player.Die(bot, false);
            Assert.That(player.IsAlive, Is.False);
            Assert.That(GV.Int(player.KitAtDeath["walls"]), Is.EqualTo(walls));
            Assert.That(GV.Int(player.KitAtDeath["frags"]), Is.EqualTo(frags));
            Assert.That(GV.Int(player.KitAtDeath["medkits"]), Is.EqualTo(medkits));
            yield return For(0.8f);
            Assert.That(player.Rig.Watched, Is.Null, "the fall first");
            Assert.That(player.Rig.OutView, Is.True, "the eliminated view");
            Assert.That(Camera.main.transform.forward.y, Is.LessThan(-0.4f), "the camera looks down at the body");
            Assert.That(player.Rig.CamY, Is.EqualTo(0.6).Within(0.05), "the rig sinks to the body");
            Assert.That(player.Rig.SpringLength, Is.EqualTo(PlayerCamera.OUT_DIST).Within(0.05f), "4.5 m with nobody watched");
            yield return For(0.5f);
            Assert.That(player.SpectatingNow(), Is.SameAs(bot), "after 1 s: the killer");
            var hud = (IHudPlayerView)player;
            Assert.That(hud.SpectatingNow(), Is.SameAs(bot), "the HUD's spectating_now: the killer (SPECTATING card)");
            Assert.That(GV.Int(hud.KitAtDeath["frags"]), Is.EqualTo(frags), "the HUD's kit_at_death");
            Assert.That(player.Rig.Watched, Is.SameAs(bot), "one cut to the killer");
            Assert.That(player.Rig.CamY, Is.EqualTo(bot.EyeHeightNow + 0.02).Within(1e-4), "at its eye height");
            Assert.That(player.Rig.SpringLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-4f), "CAM_DIST behind it");
            Assert.That(Vector3.Distance(player.Rig.RigPosition, bot.transform.position + Vector3.up * (float)player.Rig.CamY),
                Is.LessThan(0.05f), "following it");
        }
    }
}
