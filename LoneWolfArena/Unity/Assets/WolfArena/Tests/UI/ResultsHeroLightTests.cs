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
            MethodInfo films = typeof(CapsuleHeroView).GetMethod("Film", BindingFlags.Static | BindingFlags.NonPublic);
            ParameterInfo[] size = films.GetParameters();                    // (the last two: the film's own width and height)
            object[] film = { stage, null, size[2].DefaultValue, size[3].DefaultValue };
            MapLook.Apply();
            try
            {
                MapLook.SetLevel(level);
                var camera = (Camera)films.Invoke(null, film);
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
