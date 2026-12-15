using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// The smallui lane's hooks (SmalluiHooks): the lobby's help content (lobby_dialogs.gd: HOW TO PLAY adds
    /// HowToPlay.page(), a mode's "?" ModeHelp.new(m)), and the effects' ELIMINATED tag and warm-up wall.
    /// </summary>
    public sealed class SmalluiHooksTests
    {
        UiFonts fonts;
        Func<GameObject> keepWarmUp;
        Action<EffectsRunner, Vector3> keepTag;

        [SetUp]
        public void RegisterTheFonts()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            keepWarmUp = Effects.WarmUpExtra;
            keepTag = Effects.EliminatedTag;
        }

        [TearDown]
        public void DropTheFonts()
        {
            Effects.WarmUpExtra = keepWarmUp;
            Effects.EliminatedTag = keepTag;
            Services.Reset();
            fonts.Dispose();
        }

        [Test]
        public void TheEffectsGetTheTagAndTheWall()
        {
            Effects.WarmUpExtra = null;
            Effects.EliminatedTag = null;
            SmalluiHooks.Install();
            Assert.That(Effects.EliminatedTag, Is.Not.Null, "eliminated()'s ELIMINATED tag");
            Assert.That(Effects.EliminatedTag.Method.DeclaringType, Is.EqualTo(typeof(EliminatedTags)));
            Assert.That(Effects.EliminatedTag.Method.Name, Is.EqualTo(nameof(EliminatedTags.Show)));
            Assert.That(Effects.WarmUpExtra, Is.Not.Null, "warm_up()'s shield wall");
            GameObject wall = Effects.WarmUpExtra();
            try
            {
                Assert.That(wall, Is.Not.Null);
                Assert.That(wall.transform.parent, Is.Null, "parented by Effects.WarmUp, as add_child(warm_up_node())");
                Assert.That(wall.GetComponent<MeshRenderer>(), Is.Not.Null, "the wall's mesh in the ice material");
                Assert.That(wall.transform.childCount, Is.EqualTo(1), "and under it the mesh in the ghost material");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void TheLobbysHelpIsThePageOrTheModesPictures()
        {
            Assert.That(SmalluiHooks.HelpContent(""), Is.InstanceOf<UiScroll>(), "\"\": HOW TO PLAY's page");
            Assert.That(SmalluiHooks.HelpContent("").name, Is.EqualTo("HowToScroll"));
            Assert.That(SmalluiHooks.HelpContent(null).name, Is.EqualTo("HowToScroll"));
            var training = SmalluiHooks.HelpContent("training") as ModeHelp;
            Assert.That(training, Is.Not.Null, "a mode: its picture help");
            Assert.That(training.Mode, Is.EqualTo("training"));
            Assert.That(training.Page, Is.Zero);
            Assert.That(((ModeHelp)SmalluiHooks.HelpContent("lonewolf")).Mode, Is.EqualTo("lonewolf"));
            Assert.That(((ModeHelp)SmalluiHooks.HelpContent("duo")).Mode, Is.EqualTo("lonewolf"), "an unknown mode: LONE WOLF's, as ModeHelp.new");
        }
    }
}
