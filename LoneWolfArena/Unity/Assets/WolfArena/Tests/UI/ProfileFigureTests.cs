// The player's own figure on PROFILE (UI/Screens/Social/ProfileFigure.cs, SocialProfile): the room between CAREER's words and the name
// card on short and long screens, what the page asks of the lobby's stage, and the finger that turns him there.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class ProfileFigureTests
    {
        /// <summary>The lobby's stage, recorded: where he was last asked to stand, and whether the page has let go of him.</summary>
        sealed class RecordingFigure : IFigureStage
        {
            public double At = -1.0;
            public int Shown, Left;

            public void ShowFigure(double at)
            {
                At = at;
                Shown++;
            }

            public void LeaveFigure() => Left++;
        }

        SocialTestKit kit;
        Lobby lobby;
        SocialLobby social;
        RecordingFigure stage;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            lobby = new Lobby();
            stage = new RecordingFigure();
            ProfileFigure.Of = l => l == lobby ? stage : null;
            social = new SocialLobby(kit.Game, kit.Link, new SocialDialogs(lobby), kit.Env.Env);
            social.Ready();
        }

        [TearDown]
        public void Drop()
        {
            social.Exit();
            ProfileFigure.Of = null;
            kit.Dispose();
        }

        T Find<T>(string name) where T : VisualElement => lobby.Q<T>(name);

        static string Text(float v) => v.ToString("0", CultureInfo.InvariantCulture);

        [Test]
        public void HeStandsBetweenTheWordsAndTheCard([Values(1280, 1440, 1600)] int w)
        {
            kit.Env.Env.ViewportWidth = () => w;
            using var window = new GodotWindow(kit.Fonts, w);
            window.Show(lobby);
            social.Profile.Open();
            window.LayOut();
            social.Process(0.016);
            float right = Find<UiScroll>("ProfileBody").worldBound.xMax, left = Find<UiBox>("NameCard").worldBound.xMin;
            Assert.That(left - right, Is.GreaterThan(236f), "room for a figure: from " + Text(right) + " to " + Text(left));
            Assert.That(ProfileFigure.Across.x * w, Is.EqualTo(right).Within(1f));
            Assert.That(ProfileFigure.Across.y * w, Is.EqualTo(left).Within(1f));
            Assert.That(stage.At * w, Is.EqualTo((left + right) * 0.5f).Within(1.0), "in the middle of it");

            // a tab that needs the width: up to the card
            social.Profile.ShowTab("history");
            window.LayOut();
            Assert.That(Find<UiScroll>("ProfileBody").worldBound.xMax, Is.EqualTo(left - 24f).Within(1f));
            Assert.That(ProfileFigure.Across, Is.EqualTo(Vector2.zero), "he is not seen");
        }

        [Test]
        public void TheWordsFitTheirPlates([Values(1280, 1600)] int w)
        {
            kit.Env.Env.ViewportWidth = () => w;
            GDict p = kit.Game.Profile;
            p["matches"] = 12345L;
            p["wins"] = 5432L;
            p["kills"] = 123456L;
            p["deaths"] = 12345L;
            p["hits"] = 234567L;
            p["headshots"] = 23456L;
            p["shots"] = 1234567L;
            p["damage"] = 12345678L;
            foreach (object mode in ((GDict)p["modes"]).Values())
                foreach (string k in GameState.MODE_COUNTERS)
                    ((GDict)mode)[k] = 12345L;
            using var window = new GodotWindow(kit.Fonts, w);
            window.Show(lobby);
            social.Profile.Open();
            window.LayOut();
            var body = Find<UiScroll>("ProfileBody").worldBound;
            var wrong = new List<string>();
            social.Profile.List.Query<Label>().ForEach(l =>
            {
                Rect at = l.worldBound, plate = l.GetFirstAncestorOfType<UiPanel>()?.worldBound ?? body;
                Vector2 needs = l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                if (at.xMin < plate.xMin || at.xMin + needs.x > plate.xMax + 0.5f || at.width + 1f < needs.x || plate.xMax > body.xMax + 0.5f)
                    wrong.Add(l.text + ": " + Text(needs.x) + " px in " + Text(at.xMin) + ".." + Text(at.xMax) + " on " + Text(plate.xMin) + ".." + Text(plate.xMax));
                if (l.resolvedStyle.fontSize < 12f)
                    wrong.Add(l.text + ": letters of " + Text(l.resolvedStyle.fontSize) + " px");
            });
            Assert.That(wrong, Is.Empty);
        }

        /// <summary>How dark the page's ground is at a share of its width (-1: it has none).</summary>
        float Dark(float at)
        {
            foreach (VisualElement e in Find<VisualElement>("Profile").Children())
                if (e is UiTextureRect ground && ground.Gradient != null && UiLayout.IsVisible(ground))
                {
                    GradientTexture2D ramp = ground.Gradient;
                    int i = 1;
                    while (i < ramp.Offsets.Length - 1 && ramp.Offsets[i] < at)
                        i++;
                    return Mathf.Lerp(ramp.Colors[i - 1].a, ramp.Colors[i].a, Mathf.InverseLerp(ramp.Offsets[i - 1], ramp.Offsets[i], at));
                }
            return -1f;
        }

        [Test]
        public void TheGroundIsClearWhereHeStandsAndDarkUnderTheWords([Values(1280, 1600)] int w)
        {
            kit.Env.Env.ViewportWidth = () => w;
            social.Profile.Open();
            Vector2 seen = ProfileFigure.Across;
            float middle = (seen.x + seen.y) * 0.5f;
            Assert.That(Dark(middle), Is.Zero);
            foreach (float at in new[] { 0f, SocialTexts.WORDS_LEFT / w, seen.x - 80f / w })
                Assert.That(Dark(at), Is.GreaterThan(0.89f), "under the words, at " + Text(at * w));
            Assert.That(Dark(1f), Is.EqualTo(1f), "the arrow to the friends waits under the page at the screen's edge");
            social.Profile.ShowTab("history");
            foreach (float at in new[] { 0f, seen.x, middle, seen.y, 1f })
                Assert.That(Dark(at), Is.GreaterThan(0.96f), "a tab lies over him, at " + Text(at * w));
        }

        [Test]
        public void TheStageIsAskedEachFrameAndLetGoOnce()
        {
            social.Profile.Open("namecard");
            for (int i = 0; i < 3; i++)
                social.Process(0.016);
            Assert.That((stage.Shown, stage.Left), Is.EqualTo((3, 0)), "on every tab: the camera does not travel between them");
            social.Profile.Close();
            social.Process(0.016);
            Assert.That((stage.Shown, stage.Left), Is.EqualTo((3, 1)));
            social.Profile.Close();
            Assert.That(stage.Left, Is.EqualTo(1));
        }

        [Test]
        public void AFingerTurnsHimWhereHeIsSeen()
        {
            var vs = new Vector2(1280f, 720f);
            var drag = new HeroDrag();
            Vector2 On(float x) => new Vector2(x * vs.x, 0.5f * vs.y);
            social.Profile.Open();
            Vector2 seen = ProfileFigure.Across;
            float middle = (seen.x + seen.y) * 0.5f;
            Assert.That(drag.Down(lobby, 1, On(seen.x - 0.02f), vs), Is.False, "the words");
            Assert.That(drag.Down(lobby, 1, On(seen.y + 0.02f), vs), Is.False, "the card");
            Assert.That(drag.Down(lobby, 1, On(middle), vs), Is.True);
            Assert.That(drag.Move(1, On(middle) + new Vector2(40f, 3f)), Is.EqualTo(40f));
            drag.Up(1);
            lobby.Dialogs.Notice("A POPUP", "over the page");
            Assert.That(drag.Down(lobby, 1, On(middle), vs), Is.False, "under a popup");
            lobby.Dialogs.CloseModal();
            social.Profile.ShowTab("blocked");
            Assert.That(drag.Down(lobby, 1, On(middle), vs), Is.False, "a tab over him");
            social.Profile.ShowTab("career");
            Assert.That(drag.Down(lobby, 1, On(middle), vs), Is.True);
            drag.Up(1);
            social.Profile.Close();
            Assert.That(ProfileFigure.Seen(lobby), Is.False);
        }
    }
}
