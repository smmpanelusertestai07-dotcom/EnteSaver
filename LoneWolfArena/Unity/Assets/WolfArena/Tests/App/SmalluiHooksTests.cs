using NUnit.Framework;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// The smallui lane's hooks (SmalluiHooks): the lobby's help content (lobby_dialogs.gd: HOW TO PLAY adds
    /// HowToPlay.page(), a mode's "?" ModeHelp.new(m)).
    /// </summary>
    public sealed class SmalluiHooksTests
    {
        UiFonts fonts;

        [SetUp]
        public void RegisterTheFonts()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
        }

        [TearDown]
        public void DropTheFonts()
        {
            Services.Reset();
            fonts.Dispose();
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
