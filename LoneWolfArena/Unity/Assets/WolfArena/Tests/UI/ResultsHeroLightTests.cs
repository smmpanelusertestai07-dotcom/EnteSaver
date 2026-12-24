// The results' hero is filmed over the match he comes from (HeroView.cs), whose graphics level has a short program for the hall:
// one that knows no lamps. His own camera, as the page makes it, must not draw with it.
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Game.World;

namespace WolfArena.UI.Tests
{
    public sealed class ResultsHeroLightTests
    {
        [Test]
        public void HisCameraDrawsWithHisLamps([Values(0, 1, 2, 3)] int level)
        {
            int levelWas = MapLook.Level;
            var stage = new GameObject("ResultsHeroLightTests stage");
            object[] film = { stage, null };
            MapLook.Apply();
            try
            {
                MapLook.SetLevel(level);
                var camera = (Camera)typeof(CapsuleHeroView).GetMethod("Film", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, film);
                Assert.That(GraphicsLevels.HasLampsOfItsOwn(camera), Is.True);
                StageLight.Follow(camera);
                foreach (string shortProgram in WorldShort.KEYWORDS)
                    Assert.That(Shader.IsKeywordEnabled(shortProgram), Is.False, shortProgram);
                camera.targetTexture = null;
            }
            finally
            {
                Object.DestroyImmediate(stage);
                Object.DestroyImmediate((RenderTexture)film[1]);
                MapLook.Clear();
                MapLook.SetLevel(levelWas);
                StageLight.Follow();
            }
        }
    }
}
