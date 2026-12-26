using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Game.World;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the frames in which a match warms its effects up (Effects.WarmUp: 0.6 s, a camera of its own into a small
    /// picture with the samples the match is drawn with). On no level may one of them be an error, on a phone (the test app) as in
    /// the Editor of the tests, which has no graphics device: a picture has one sample there, whatever it was asked for.
    /// </summary>
    public class EffectsWarmUpTests
    {
        GameObject match;
        EffectsRunner effects;
        int levelWas;

        [SetUp]
        public void AMatch()
        {
            levelWas = MapLook.Level;
            match = new GameObject("EffectsWarmUpTests match");
            effects = Effects.Scene(match.transform);
        }

        [UnityTearDown]
        public IEnumerator TheMatchEnds()
        {
            ThisPhone.AskTheDevice();
            MapLook.SetLevel(levelWas);
            effects.Release();
            Object.Destroy(effects.gameObject);
            Object.Destroy(match);
            yield return null;
        }

        /// A phone sold with 4 GB draws HIGH without smooth edges (PhoneHolds.Samples), and so does the warm-up.
        [UnityTest]
        public IEnumerator ItHasTheSamplesThatThePhoneDrawsWith()
        {
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => 3700;
            ThisPhone.Gpu = () => "Mali-G52";
            MapLook.SetLevel(2);
            Effects.WarmUp(match.transform);
            Assert.That(effects.GetComponentsInChildren<Camera>().Last().targetTexture.antiAliasing, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator NoFrameOfTheWarmUpIsAnError([Values(0, 1, 2, 3)] int level)
        {
            MapLook.SetLevel(level);                        // (ArenaSetup.Begin: before the warm-up)
            Effects.WarmUp(match.transform);
            Camera camera = effects.GetComponentsInChildren<Camera>().Last();
            Assert.That(camera.targetTexture.antiAliasing, Is.EqualTo(GraphicsLevels.ViewTarget(64, 64, ArenaLookRules.Msaa(level)).msaaSamples),
                "the match's samples");
            bool draws = camera.isActiveAndEnabled;
            for (int i = 0; i < 3; i++)
                yield return null;                          // (an error in the log fails the test)
            Assert.That(draws, Is.EqualTo(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null), "it draws where there is something to draw with");
        }
    }
}
