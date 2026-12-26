// The warm-up behind a page that is seen (Scripts/Game/World/ShaderWarmup.Gentle.cs), Unity's own: its work spread over the page's
// frames, then the same twelve pictures and the same materials kept as from the one that does everything at once.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using WolfArena.Game.World;
using ShaderWarmup = WolfArena.Game.World.ShaderWarmup;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public partial class ShaderWarmupTests
    {
        static bool Seen(Renderer r) => r.enabled && !r.forceRenderingOff && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly;

        static List<Material> MaterialsOf(IEnumerable<Renderer> of) =>
            of.SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct().ToList();

        // a frame of the page: Update, then LateUpdate
        static void Frame(ShaderWarmup w)
        {
            w.Tick();
            w.Draw();
        }

        [Test]
        public void Gently_AFrameMakesTheProgramsOfOneThing()
        {
            RunFrames();
            List<string> keptAtOnce = ShaderWarmup.Kept.Select(m => m.name).OrderBy(n => n, StringComparer.Ordinal).ToList();
            foreach (Material m in ShaderWarmup.Kept)
                if (!AssetDatabase.Contains(m))
                    UnityEngine.Object.DestroyImmediate(m);
            ShaderWarmup.Kept.Clear();
            List<Drawn> atOnce = drawn.ToList();
            drawn.Clear();
            marks.Clear();

            int told = 0;
            var pictures = new List<List<Renderer>>();
            var materials = new List<List<Material>>();
            var shadows = new List<int>();
            var unseen = new List<int>();
            ShaderWarmup.Render = (cam, rt) =>
            {
                Record(cam, rt);
                Renderer[] there = warm.Stage.GetComponentsInChildren<Renderer>();
                pictures.Add(there.Where(Seen).ToList());
                unseen.Add(there.Count(r => r.enabled && !Seen(r)));
                materials.Add(MaterialsOf(pictures[pictures.Count - 1]));
                shadows.Add(there.Count(r => r.enabled && !r.forceRenderingOff && r.shadowCastingMode != ShadowCastingMode.Off));
            };
            warm = ShaderWarmup.CreateGently(() =>
            {
                told++;
                Assert.That(warm.Map, Is.Not.Null, "the hall is built");
                Assert.That(MapLook.IsOn, Is.True, "and its look has come on");
                Assert.That(drawn, Is.Empty, "before any picture");
            });
            Assert.That(ShaderWarmup.Running, Is.SameAs(warm), "whoever needs the programs waits for it");
            ShaderWarmup w = warm;
            Frame(w);
            Assert.That((told, drawn.Count), Is.EqualTo((1, 0)), "the first frame builds the hall");
            int frame = 1;
            for (; frame < 1000 && !w.Finished; frame++)
                Frame(w);
            Assert.That(w.Finished, Is.True, "it comes to its end");
            Assert.That(told, Is.EqualTo(1), "told once");

            int ones = pictures.Count - 12;
            Assert.That(ones, Is.GreaterThan(5), "pictures before the twelve");
            Assert.That(pictures[0], Is.Empty, "the first has the sky and the shadows");
            for (int i = 1; i < ones; i++)
                Assert.That(pictures[i].Count, Is.EqualTo(1), "picture " + i + ": one thing");
            Assert.That(materials.Take(ones).SelectMany(m => m).Distinct(), Is.EquivalentTo(materials[ones]), "each material has been drawn by then");
            // (said by what is not seen, and not by how many things there are: the hall is joined into fewer and fewer pieces)
            Assert.That(unseen.Skip(ones), Is.All.Zero, "the twelve have everything");
            Assert.That(pictures.Take(ones).SelectMany(p => p).Except(pictures[ones]), Is.Empty, "and each of the things that were alone");
            Assert.That(pictures.Skip(ones).Select(p => p.Count).Distinct().Single(), Is.GreaterThanOrEqualTo(ones - 1), "nothing was alone twice");
            Assert.That(shadows.Distinct().Count(), Is.EqualTo(1), "every shadow is in every picture: " + string.Join(" ", shadows.Distinct()));
            Assert.That(drawn.All(d => d.LightsOn && d.SunIsMain && !d.Fog && d.IntoTheTarget && d.MapsSky), Is.True, "all as in the twelve");
            for (int i = 0; i < ones; i++)
                Assert.That((drawn[i].Origin - atOnce[8].Origin).magnitude, Is.LessThan(1e-4f), "picture " + i + ": from above");
            Assert.That(atOnce.Count, Is.EqualTo(12));
            for (int i = 0; i < 12; i++)
                Assert.That((drawn[ones + i].Frames, (drawn[ones + i].Origin - atOnce[i].Origin).magnitude < 1e-4f,
                    (drawn[ones + i].Z - atOnce[i].Z).magnitude < 1e-4f), Is.EqualTo((atOnce[i].Frames, true, true)), "the twelve: " + i);
            Assert.That(ShaderWarmup.Kept.Select(m => m.name).OrderBy(n => n, StringComparer.Ordinal), Is.EqualTo(keptAtOnce), "the same are kept");
            Assert.That(marks.Count, Is.EqualTo(1));
            Assert.That(marks[0], Does.StartWith("shader warm-up: " + keptAtOnce.Count + " materials in "));
            Assert.That(MapLook.IsOn, Is.EqualTo(lookBefore), "the hall's look is off again");
        }

        [Test]
        public void Gently_OnceThePageIsHiddenTheRestIsDoneAtOnce([Values(0, 1, 9)] int framesBefore)
        {
            ShaderWarmup.HasAGpu = () => true;
            ShaderWarmup.NothingIsMade();
            warm = ShaderWarmup.CreateGently();
            ShaderWarmup w = warm;
            for (int i = 0; i < framesBefore; i++)
                Frame(w);
            Assert.That(ShaderWarmup.IsMissing(), Is.False, "they are being made");
            int before = drawn.Count;
            Assert.That(ShaderWarmup.Prepare(), Is.False, "a match's card asks for them");
            Assert.That(ShaderWarmup.Running, Is.SameAs(w), "the same one goes on");
            Assert.That(w.Stage.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !Seen(r)).Select(r => r.name), Is.Empty, "everything is seen again");
            for (int i = 0; i < 12; i++)
            {
                Assert.That(w.Finished, Is.False, "picture " + i);
                Frame(w);
            }
            Assert.That(drawn.Count - before, Is.EqualTo(12), "the twelve pictures are what is left");
            Frame(w);
            Assert.That(w.Finished, Is.True);
            Assert.That(ShaderWarmup.Prepare(), Is.True, "the match may begin");
        }

        [Test]
        public void Gently_AHallThatCannotBeBuiltRemovesTheWarmup()
        {
            ShaderWarmup.TicksMsec = () => throw new InvalidOperationException("ShaderWarmupTests: no clock");
            warm = ShaderWarmup.CreateGently(() => Assert.Fail("no hall"));
            ShaderWarmup w = warm;
            LogAssert.Expect(LogType.Error, new Regex("^WolfArena: the shader warm-up could not build its stage.*no clock"));
            Frame(w);
            Assert.That(w.Finished, Is.True, "finished");
            Assert.That(warm == null, Is.True, "gone");
            Assert.That(ShaderWarmup.Running, Is.Null, "nobody waits for it");
            Assert.That(MapLook.IsOn, Is.EqualTo(lookBefore), "the look off");
            Frame(w);
            w.DoTheRest();
            Assert.That(drawn, Is.Empty, "nothing drawn");
            LogAssert.NoUnexpectedReceived();
        }
    }
}
