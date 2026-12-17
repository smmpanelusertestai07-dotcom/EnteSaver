using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// The smallui lane's hooks (SmalluiHooks): the lobby's help content (lobby_dialogs.gd: HOW TO PLAY adds
    /// HowToPlay.page(), a mode's "?" ModeHelp.new(m)), the effects' ELIMINATED tag and warm-up wall, and when the
    /// licence notice is printed (game.gd: only when autotest is "").
    /// </summary>
    public sealed class SmalluiHooksTests
    {
        UiFonts fonts;
        Func<GameObject> keepWarmUp;
        Action<EffectsRunner, Vector3> keepTag;
        Func<string, VisualElement> keepHelp;
        Func<Transform, IHud> keepNewHud;
        Func<IHud, bool> keepHudShown;
        Action<IHud, bool> keepShowHud;
        Action<ICanvas2D, Rect> keepDrawLayout;

        [SetUp]
        public void RegisterTheFonts()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            keepWarmUp = Effects.WarmUpExtra;
            keepTag = Effects.EliminatedTag;
            keepHelp = LobbyHooks.HelpContent;
            keepNewHud = HudEditor.NewHud;
            keepHudShown = PauseMenu.HudShown;
            keepShowHud = PauseMenu.ShowHud;
            keepDrawLayout = SettingsPanel.DrawLayout;
        }

        [TearDown]
        public void DropTheFonts()
        {
            Effects.WarmUpExtra = keepWarmUp;
            Effects.EliminatedTag = keepTag;
            LobbyHooks.HelpContent = keepHelp;
            HudEditor.NewHud = keepNewHud;
            PauseMenu.HudShown = keepHudShown;
            PauseMenu.ShowHud = keepShowHud;
            SettingsPanel.DrawLayout = keepDrawLayout;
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

        /// <summary>hud_editor.gd: HUD.new() in its editor mode with HudNet's preview; pause_menu.gd _hide_match_hud and
        /// _restore_match_hud: the match HUD's visible.</summary>
        [Test]
        public void TheHudEditorAndTheMenuGetTheHud()
        {
            HudEditor.NewHud = null;
            PauseMenu.HudShown = null;
            PauseMenu.ShowHud = null;
            SmalluiHooks.Install();
            Assert.That(HudEditor.NewHud, Is.Not.Null, "the HUD editor's HUD");
            Assert.That(PauseMenu.HudShown, Is.Not.Null, "the in-match menu reads the HUD's visible");
            Assert.That(PauseMenu.ShowHud, Is.Not.Null, "and sets it");
            Assert.That(PauseMenu.HudShown(null), Is.False, "no HUD: none shown");
            Assert.DoesNotThrow(() => PauseMenu.ShowHud(null, true), "no HUD: nothing to show");
        }

        /// <summary>settings_panel.gd draw_layout: SETTINGS' MY HUD picture draws the player's own layout with the HUD's
        /// drawing (HUD.DrawLayout); before, nothing set it and the picture showed the arena alone.</summary>
        [Test]
        public void SettingsMyHudPictureGetsTheHudsDrawing()
        {
            SettingsPanel.DrawLayout = null;
            SmalluiHooks.Install();
            Assert.That(SettingsPanel.DrawLayout, Is.Not.Null, "the HUD page's picture draws the layout");
            // (no GameState registered: the default layout with the default settings' buttons)
            var rec = new RecordingCanvas { Size = new Vector2(760f, 457.5f) };
            SettingsPanel.DrawHudTile(rec, null);
            int textures = 0;
            foreach (CanvasCall c in rec.Calls)
                if (c.Op == "draw_texture_rect")
                    textures++;
            Assert.That(textures, Is.GreaterThan(10), "the buttons' glyphs, the weapon and the minimap's arrow over the plate");
        }

        [Test]
        public void TheLobbyGetsItsHelp()
        {
            LobbyHooks.HelpContent = null;
            SmalluiHooks.Install();
            Assert.That(LobbyHooks.HelpContent, Is.Not.Null, "the lobby's HOW TO PLAY page and each mode's \"?\"");
            Assert.That(LobbyHooks.HelpContent.Method.DeclaringType, Is.EqualTo(typeof(SmalluiHooks)));
            Assert.That(LobbyHooks.HelpContent.Method.Name, Is.EqualTo(nameof(SmalluiHooks.HelpContent)));
        }

        /// <summary>game.gd: `if autotest == "": Licences.publish.call_deferred()`. The app's own run prints the notice;
        /// a run with no game of its own (a test), a game that names an automated run, or the Editor in batch mode
        /// (uwrun's test runs and screenshots) does not.</summary>
        [Test]
        public void TheNoticeIsPrintedUnlessTheRunIsAutomated()
        {
            Assert.That(SmalluiHooks.PrintsTheNotice(), Is.False, "no AutoGraphics: the app's services never started");
            string folder = PlatformTestKit.NewFolder();
            try
            {
                var game = new GameState(new FileStore(folder, new Log()), null, null, null);
                var auto = new AutoGraphics(game, () => { }, () => 1) { Autotest = "unit" };
                Services.Register(auto);
                Assert.That(SmalluiHooks.PrintsTheNotice(), Is.False, "an automated run (game.gd autotest)");
                auto.Autotest = "";
                Assert.That(SmalluiHooks.PrintsTheNotice(), Is.EqualTo(!Application.isBatchMode),
                    "the game's own run: printed, but by the Editor in batch mode");
            }
            finally
            {
                PlatformTestKit.RemoveFolder(folder);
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
