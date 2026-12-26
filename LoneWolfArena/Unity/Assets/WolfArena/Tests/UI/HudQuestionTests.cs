using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// smallui STEP 1: scripts/hud_question.gd (main b2353d6), all of it, with ui.gd's draw_dialog_band and draw_hazard
    /// on the band's canvas, against Goldens/UI/smallui_help.json (make_smallui.gd: Godot 4.7.2 built the band, answered
    /// it each way and recorded its drawing), and run_tests.gd's _test_in_match_question: the settings in a match ask
    /// with the band (QUIT MATCH, RESET), CANCEL and back only close it, the yes runs once, the caller's column takes a
    /// line (pause_menu.gd's host warning).
    /// </summary>
    public sealed class HudQuestionTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);
        const string QUIT_TEXT = "Quit this match? It counts as a defeat and shows as LEFT in HISTORY.";

        SmalluiServices services;

        static Dictionary<string, object> G() => SmalluiGolden.Part("hud_question");

        [SetUp]
        public void RegisterTheServices()
        {
            services = new SmalluiServices();
        }

        [TearDown]
        public void DropTheServices()
        {
            services.Dispose();
        }

        [Test]
        public void TheConstantsAreGodots()
        {
            var c = Golden.Obj(G()["constants"]);
            Assert.That(HudQuestion.BAND_TOP, Is.EqualTo(Golden.F(c["BAND_TOP"])));
            Assert.That(HudQuestion.BAND_BOTTOM, Is.EqualTo(Golden.F(c["BAND_BOTTOM"])));
            Assert.That(HudQuestion.TEXT_X, Is.EqualTo(Golden.F(c["TEXT_X"])));
            Assert.That(HudQuestion.BUTTON, Is.EqualTo(CanvasGolden.V(c["BUTTON"])));
            Assert.That(HudQuestion.FADE, Is.EqualTo(26f), "_draw_band's soft shadow");
        }

        /// <summary>The band as Godot built it (QUIT MATCH on a 1280 x 720 screen): the dimmed layer, the band across the
        /// middle, the column with the title, its bar and the question, CANCEL and the yes at its lower right.</summary>
        [Test]
        public void TheQuestionIsGodots()
        {
            var q = HudQuestion.Create("QUIT MATCH", QUIT_TEXT, "QUIT");
            ScreenTree.AssertNode(q, Golden.Obj(G()["tree"]), "hud_question.gd");
            Assert.That(q.Q("Column"), Is.SameAs(q.Column), "`column`");
            Assert.That(q.Q("Band"), Is.SameAs(q.Band));
            Assert.That(q.Column.parent, Is.SameAs(q.Band), "the column is in the band");
            Assert.That(q.Q("ConfirmOk").parent, Is.Not.SameAs(q.Column), "the buttons are not in the column");
            Assert.That(q.Done, Is.False);
            var band = CanvasGolden.V(G()["band_size_1280x720"]);
            Assert.That((HudQuestion.BAND_BOTTOM - HudQuestion.BAND_TOP) * VIEW.y, Is.EqualTo(band.y).Within(1e-3f),
                "the band's height on a 1280 x 720 screen");
            Assert.That(band.x, Is.EqualTo(VIEW.x), "full width");
        }

        /// <summary>The yes, CANCEL, dismiss() and back each answer once (back after an answer: nothing); an answered
        /// question is renamed, hidden and gone.</summary>
        [Test]
        public void EachAnswerIsGodots()
        {
            var answers = Golden.Obj(G()["answers"]);
            Assert.That(answers.Keys, Is.EquivalentTo(new[] { "ok", "cancel", "dismiss", "back", "ok then dismiss" }));
            foreach (var pair in answers)
            {
                var holder = new VisualElement { name = "Holder" };
                var q = HudQuestion.Create("RESET DISPLAY", "Put every DISPLAY setting back to its default?", "RESET");
                holder.Add(q);
                var got = new List<bool>();
                q.Answered += yes => got.Add(yes);
                var ok = (UiButton)q.Q("ConfirmOk");
                var cancel = (UiButton)q.Q("ConfirmCancel");
                switch (pair.Key)
                {
                    case "ok":
                        ok.EmitPressed();
                        break;
                    case "cancel":
                        cancel.EmitPressed();
                        break;
                    case "dismiss":
                        q.Dismiss();
                        break;
                    case "back":
                        Assert.That(q.GoBack(), Is.True, "back answers it");
                        break;
                    case "ok then dismiss":
                        ok.EmitPressed();
                        q.Dismiss();
                        Assert.That(q.GoBack(), Is.False, "back after the answer: nothing");
                        break;
                }
                var g = Golden.Obj(pair.Value);
                var want = new List<bool>();
                foreach (var a in Golden.List(g["answered"]))
                    want.Add((bool)a);
                Assert.That(got, Is.EqualTo(want), pair.Key + ": answered");
                Assert.That(q.name, Is.EqualTo((string)g["name"]), pair.Key + ": the name");
                Assert.That(UiLayout.IsVisible(q), Is.EqualTo((bool)g["visible"]), pair.Key + ": visible");
                Assert.That(q.hierarchy.parent == null, Is.EqualTo((bool)g["queued_for_deletion"]), pair.Key + ": gone (queue_free)");
                Assert.That(q.Done, Is.True, pair.Key);
            }
        }

        /// <summary>_notification's back: only a question in the tree, shown and not answered.</summary>
        [Test]
        public void BackAnswersOnlyAShownQuestion()
        {
            var alone = HudQuestion.Create("QUIT MATCH", QUIT_TEXT, "QUIT");
            Assert.That(alone.GoBack(), Is.False, "not in the tree");
            Assert.That(alone.Done, Is.False);
            var holder = new VisualElement();
            var hidden = HudQuestion.Create("QUIT MATCH", QUIT_TEXT, "QUIT");
            holder.Add(hidden);
            UiLayout.SetVisible(hidden, false);
            Assert.That(hidden.GoBack(), Is.False, "hidden");
            Assert.That(hidden.Done, Is.False);
            UiLayout.SetVisible(hidden, true);
            int no = 0;
            hidden.Answered += yes => no += yes ? 100 : 1;
            Assert.That(hidden.GoBack(), Is.True, "shown: CANCEL");
            Assert.That(no, Is.EqualTo(1));
        }

        /// <summary>_draw_band (its soft shadows, then ui.gd's draw_dialog_band) at both of Godot's sizes: Godot's calls, in
        /// Godot's order, without the seven slanted streaks at its right.</summary>
        [Test]
        public void TheBandDrawsWhatGodotDrew()
        {
            var draws = Golden.List(G()["band_draw"]);
            Assert.That(draws.Count, Is.EqualTo(2));
            foreach (var o in draws)
            {
                var c = Golden.Obj(o);
                var size = CanvasGolden.V(c["size"]);
                var rec = SmalluiGolden.Canvas(size);
                HudQuestion.DrawBand(rec, size);
                var calls = new List<object>(Golden.List(c["calls"]));
                Assert.That(calls.RemoveAll(x => (string)Golden.Obj(x)["op"] == "draw_line"), Is.EqualTo(7), "the streaks");
                SmalluiGolden.AssertCalls(rec.Calls, calls, "_draw_band at " + size);
            }
        }

        /// <summary>The band draws on its own canvas at its size (the geometry layer takes every call).</summary>
        [Test]
        public void TheBandDrawsOnItsCanvas()
        {
            var q = HudQuestion.Create("QUIT MATCH", QUIT_TEXT, "QUIT");
            q.Band.Size = CanvasGolden.V(G()["band_size_1280x720"]);
            q.Band.Rebuild();
            Assert.That(q.Band.Errors, Is.Zero);
            Assert.That(q.Band.Geometry.Commands.Count, Is.GreaterThan(0), "drawn");
        }

        /// <summary>run_tests.gd _test_in_match_question: "Every question in a match is one component, the full-width band
        /// (HudQuestion): the settings in a match ask with it (QUIT MATCH, RESET), CANCEL and back only close it (back
        /// answers it first, the settings stay), the yes runs once, and the caller's column takes an extra line".</summary>
        [Test]
        public void InAMatchTheSettingsAskWithTheBand()
        {
            var lobby = new VisualElement { name = "Lobby" };
            var p = new SettingsPanel();
            p.Ready(VIEW, true);
            lobby.Add(p);
            int hits = 0;
            Action yes = () => hits++;
            var col = p.Ask("QUIT MATCH", "Leave the match?", "QUIT", yes, true);
            var q = p.Question as HudQuestion;
            Assert.That(q, Is.Not.Null, "in a match a question is the full-width band");
            var ok = (UiButton)q.Q("ConfirmOk");
            Assert.That(q.name, Is.EqualTo("Confirm"));
            Assert.That(col, Is.SameAs(q.Column));
            Assert.That(ok, Is.Not.Null);
            Assert.That(ok.text, Is.EqualTo("QUIT"));
            Assert.That(q.Q("ConfirmCancel"), Is.Not.Null);
            var bandNode = Golden.Obj(Golden.List(Golden.Obj(G()["tree"])["children"])[1]);
            Assert.That((string)bandNode["name"], Is.EqualTo("Band"));
            ScreenTree.AssertPlace(q.Band, Golden.Obj(bandNode["props"]), "the band: BAND_TOP to BAND_BOTTOM, the full width");
            ((UiButton)q.Q("ConfirmCancel")).EmitPressed();
            Assert.That(p.Question, Is.Null, "CANCEL closes it");
            Assert.That(hits, Is.Zero, "nothing done");
            Assert.That(q.name, Is.EqualTo("ConfirmClosed"));
            Assert.That(UiLayout.IsVisible(q), Is.False);
            p.Ask("QUIT MATCH", "Leave the match?", "QUIT", yes, true);
            p.GoBack();
            Assert.That(p.Question, Is.Null, "back closes the question first");
            Assert.That(hits, Is.Zero);
            Assert.That(p.hierarchy.parent, Is.SameAs(lobby), "the settings stay");
            p.AskReset();
            Assert.That(p.Question, Is.InstanceOf<HudQuestion>(), "RESET in a match asks with the band too");
            var reset = (HudQuestion)p.Question;
            p.CloseAsk();
            Assert.That(p.Question, Is.Null);
            Assert.That(reset.Done && reset.hierarchy.parent == null, Is.True, "closed as CANCEL");
            col = p.Ask("QUIT MATCH", "Leave the match?", "QUIT", yes, true);
            col.AddChild(UiKit.Label("warning"));
            ((UiButton)p.Question.Q("ConfirmOk")).EmitPressed();
            ((UiButton)q.Q("ConfirmOk")).EmitPressed();                 // (an answered one: nothing)
            Assert.That(p.Question, Is.Null);
            Assert.That(hits, Is.EqualTo(1), "the yes runs once");
        }

        /// <summary>pause_menu.gd _on_quit in a match: the host's warning goes under the question in the band's column
        /// (the buttons are below it, in their own row).</summary>
        [Test]
        public void TheHostsWarningGoesUnderTheQuestion()
        {
            services.Game.TeamMatch = new GDict { { "online", true }, { "coop", true }, { "host", true } };
            var root = new VisualElement { name = "Match" };
            var menu = new PauseMenu();
            root.Add(menu);
            int left = 0;
            menu.Ready(VIEW, () => new PauseMenu.QuitState("duo", true, false, true), () => { }, () => left++);
            menu.Quit.EmitPressed();
            var q = menu.Settings.Question as HudQuestion;
            Assert.That(q, Is.Not.Null, "the band");
            var warning = q.Q<Label>("QuitWarning");
            Assert.That(warning, Is.Not.Null);
            Assert.That(warning.text, Is.EqualTo(PauseMenu.HOST_WARNING));
            Assert.That(warning.parent, Is.SameAs(q.Column));
            Assert.That(q.Column.IndexOf(warning), Is.EqualTo(q.Column.childCount - 1), "last in the column");
            Assert.That(q.Column.IndexOf(q.Q("Question")), Is.EqualTo(q.Column.childCount - 2), "under the question");
            Assert.That(left, Is.Zero, "asked first");
        }
    }
}
