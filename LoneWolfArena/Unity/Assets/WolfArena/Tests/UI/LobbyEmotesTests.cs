// The emotes in the lobby (Lobby.Emotes.cs): the button beside the own man's feet, the wheel it opens, a tap on a field
// plays on him, a tap beside it or back closes it, a friend's emote on the friend's figure; no button without a stage that
// can, none while WARDROBE covers him.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyEmotesTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        class PlainStage : ILineupStage
        {
            public Vector2 Feet = new Vector2(640f, 640f);
            public void ShowMembers(IReadOnlyList<(string id, int slot, string bundle)> others) { }
            public int MemberCount => 0;
            public void SyncLineup(bool on, bool force) { }
            public void StepLineup(double delta, bool groupShown) { }
            public void FrameMainView() { }

            public bool PlatePoints(string id, float r, IPanel panel, out Vector2 lifted, out Vector2 feet, out Vector2 rim)
            {
                lifted = feet = rim = Feet;
                return id == null;
            }
        }

        sealed class DanceStage : PlainStage, IEmoteStage
        {
            public readonly List<string> Made = new List<string>();
            public bool Can = true;

            public bool PlayEmote(string id, int emote)
            {
                Made.Add((id ?? "me") + ":" + emote);
                return Can;
            }
        }

        SocialTestKit kit;
        GameObject host;
        Lobby view;

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            foreach (var pair in GameState.FIXED_SETTINGS)
                kit.Game.Settings[pair.Key] = pair.Value;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(kit.Game, null, () => 1) { Autotest = "unit" });
        }

        [TearDown]
        public void Drop()
        {
            view?.RemoveFromHierarchy();
            view = null;
            if (host != null)
                UnityEngine.Object.DestroyImmediate(host);
            host = null;
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            kit.Dispose();
        }

        void Make(ILineupStage stage)
        {
            view = new Lobby { Lineup = stage };
            view.Ready(VIEW);
            host = new GameObject("LobbyEmotesHost");
            UiRoot.Create(host.transform, kit.Fonts).rootVisualElement.Add(view);
            view.style.width = VIEW.x;
            view.style.height = VIEW.y;
            view.style.right = StyleKeyword.Auto;
            view.style.bottom = StyleKeyword.Auto;
            ScreenTree.LayOut(view);
            view.ProcessLineup(0.016);
            ScreenTree.LayOut(view);
        }

        static void Tap(EmoteWheelView wheel, int field)
        {
            Vector2 at = EmoteWheelDraw.At(new Vector2(wheel.Radius, wheel.Radius), wheel.Radius, field);
            Assert.That(wheel.Press(at), Is.True);
            wheel.Release(at);
        }

        [Test]
        public void ATapOnTheButtonOpensTheWheelAndAFieldPlaysOnHim()
        {
            var stage = new DanceStage();
            Make(stage);
            var said = new List<int>();
            view.EmoteMade += said.Add;
            Assert.That(view.EmoteButton, Is.Not.Null);
            Rect b = view.EmoteButton.worldBound;
            Assert.That(Vector2.Distance(b.center, view.MainUi.worldBound.position + stage.Feet), Is.LessThan(180f), "at his feet");
            Assert.That(b.width, Is.GreaterThanOrEqualTo(44f), "a finger wide");
            Assert.That(view.EmoteWheelOpen, Is.Null);
            view.EmoteButton.EmitPressed();
            Assert.That(view.EmoteWheelOpen, Is.Not.Null);
            ScreenTree.LayOut(view);
            Rect w = view.EmoteWheelOpen.worldBound;
            Assert.That(w.xMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(w.yMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(w.yMax, Is.LessThanOrEqualTo(VIEW.y));
            Assert.That(w.xMax, Is.LessThan(stage.Feet.x), "beside him, not over him");
            Tap(view.EmoteWheelOpen, 5);
            Assert.That(stage.Made, Is.EqualTo(new[] { "me:" + Emotes.Dhol }));
            Assert.That(said, Is.EqualTo(new[] { Emotes.Dhol }), "the friends hear of it");
            Assert.That(view.EmoteWheelOpen, Is.Null, "and it is closed");
            stage.Can = false;
            view.OpenEmotes();
            Tap(view.EmoteWheelOpen, 0);
            Assert.That(said.Count, Is.EqualTo(1), "one he did not make is not told");
        }

        void Frames(double seconds)
        {
            for (int i = (int)Math.Round(seconds / 0.02); i > 0; i--)
                view.ProcessLineup(0.02);
        }

        [Test]
        public void PulledTheButtonOpensTheWheelAndTheFingersWayPicks()
        {
            var stage = new DanceStage();
            Make(stage);
            Vector2 at = view.EmoteButton.worldBound.center;
            view.EmoteDown(3, at);
            view.EmoteMove(3, at + new Vector2(0f, (float)-EmoteWheel.PULL));
            Assert.That(view.EmoteWheelOpen, Is.Null, "a finger that trembles taps");
            view.EmoteMove(4, at + new Vector2(300f, 0f));
            Assert.That(view.EmoteWheelOpen, Is.Null, "another finger");
            view.EmoteMove(3, at + new Vector2(0f, -30f));
            Assert.That(view.EmoteWheelOpen, Is.Not.Null);
            Assert.That(view.EmoteWheelOpen.Lit, Is.EqualTo(Emotes.None), "open, not yet far enough for a field");
            view.EmoteMove(3, at + new Vector2(0f, -90f));
            Assert.That(view.EmoteWheelOpen.Lit, Is.EqualTo(0), "straight up: the first");
            view.EmoteMove(3, at + new Vector2(90f, 0f));
            Assert.That(view.EmoteWheelOpen.Lit, Is.EqualTo(2), "to the right: the third");
            view.EmoteUp(3);
            Assert.That(stage.Made, Is.EqualTo(new[] { "me:" + Emotes.Clap }));
            Assert.That(view.EmoteWheelOpen, Is.Null);
            view.EmoteButton.EmitPressed();
            Assert.That(view.EmoteWheelOpen, Is.Null, "the button's own click after it opens nothing");
            Frames(0.02);
            view.EmoteButton.EmitPressed();
            Assert.That(view.EmoteWheelOpen, Is.Not.Null, "the next tap is a tap");
        }

        [Test]
        public void HeldTheButtonOpensItAndLettingGoInTheMiddlePlaysNothing()
        {
            var stage = new DanceStage();
            Make(stage);
            Vector2 at = view.EmoteButton.worldBound.center;
            view.EmoteDown(1, at);
            Frames(EmoteWheel.HOLD_S - 0.04);
            Assert.That(view.EmoteWheelOpen, Is.Null, "a tap so far");
            Frames(0.08);
            Assert.That(view.EmoteWheelOpen, Is.Not.Null);
            view.EmoteMove(1, at + new Vector2(-90f, 0f));
            view.EmoteMove(1, at + new Vector2(4f, 6f));
            view.EmoteUp(1);
            Assert.That(view.EmoteWheelOpen, Is.Null, "back in the middle: closed");
            Assert.That(stage.Made, Is.Empty);
        }

        [Test]
        public void ARealPressHoldsSlidesAndLetsGo()
        {
            var stage = new DanceStage();
            Make(stage);
            Vector2 at = view.EmoteButton.worldBound.center;
            void To(Vector2 p)
            {
                using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = p, button = 0 }))
                    view.panel.visualTree.SendEvent(move);
            }

            Press.Down(view, at, false);
            Frames(0.02);
            To(at + new Vector2(30f, 0f));
            Assert.That(view.EmoteWheelOpen, Is.Not.Null, "the button hears where the finger goes");
            ScreenTree.LayOut(view);
            To(at + new Vector2(90f, 0f));
            Press.Up(view, at + new Vector2(90f, 0f), false);
            Assert.That(stage.Made, Is.EqualTo(new[] { "me:" + Emotes.Clap }));
            Assert.That(view.EmoteWheelOpen, Is.Null);
            Frames(0.02);
            Press.Tap(view, at, false);
            Assert.That(view.EmoteWheelOpen, Is.Not.Null, "and a tap is a tap again");
        }

        [Test]
        public void ASlowTapIsATap()
        {
            var stage = new DanceStage();
            Make(stage);
            Vector2 at = view.EmoteButton.worldBound.center;
            view.EmoteDown(1, at);
            Frames(0.4);
            view.EmoteMove(1, at + new Vector2(3f, 2f));
            view.EmoteUp(1);
            view.EmoteButton.EmitPressed();
            Frames(0.04);
            Assert.That(view.EmoteWheelOpen, Is.Not.Null, "he only held it: the wheel stays for his next tap");
            Tap(view.EmoteWheelOpen, 5);
            Assert.That(stage.Made, Is.EqualTo(new[] { "me:" + Emotes.Dhol }));
        }

        [Test]
        public void AFingerTheSystemTakesAwayPlaysNothing()
        {
            var stage = new DanceStage();
            Make(stage);
            Vector2 at = view.EmoteButton.worldBound.center;
            view.EmoteDown(1, at);
            view.EmoteMove(1, at + new Vector2(-90f, 0f));
            Assert.That(view.EmoteWheelOpen, Is.Not.Null);
            view.EmoteGone(1);
            Assert.That(view.EmoteWheelOpen, Is.Null);
            view.EmoteUp(1);
            Assert.That(stage.Made, Is.Empty);

            Frames(0.02);
            view.EmoteDown(2, at);
            view.EmoteMove(2, at + new Vector2(-90f, 0f));
            view.Dialogs.ConfirmQuit();
            Frames(0.02);
            Assert.That(view.EmoteWheelOpen, Is.Null, "something comes over him");
            view.EmoteUp(2);
            Assert.That(stage.Made, Is.Empty);
        }

        [Test]
        public void BackClosesTheWheelAndNothingElse()
        {
            Make(new DanceStage());
            view.EmoteButton.EmitPressed();
            view.GoBack();
            Assert.That(view.EmoteWheelOpen, Is.Null);
            Assert.That(view.Dialogs.Modal, Is.Null, "no question about leaving yet");
        }

        [Test]
        public void ItIsAwayWhileHeIsCoveredAndWithoutSuchAStage()
        {
            var stage = new DanceStage();
            Make(stage);
            Assert.That(UiLayout.IsVisible(view.EmoteButton), Is.True);
            view.OpenEmotes();
            view.Dialogs.ConfirmQuit();
            view.ProcessLineup(0.016);
            Assert.That(UiLayout.IsVisible(view.EmoteButton), Is.False);
            Assert.That(view.EmoteWheelOpen, Is.Null, "what comes over it closes it");
            Drop();
            Fresh();
            Make(new PlainStage());
            Assert.That(view.EmoteButton, Is.Null);
        }

        [Test]
        public void AFriendsEmoteIsOnTheFriendsFigure()
        {
            var stage = new DanceStage();
            Make(stage);
            view.ShowEmote("friend", Emotes.Clap);
            view.ShowEmote("friend", 99);
            view.ShowEmote("friend", Emotes.None);
            view.ShowEmote("", Emotes.Clap);
            view.ShowEmote(null, Emotes.Clap);
            Assert.That(stage.Made, Is.EqualTo(new[] { "friend:" + Emotes.Clap }));
        }

        [Test]
        public void TheGroupSeesHisAndHeSeesTheirs()
        {
            var stage = new DanceStage();
            Make(stage);
            var link = new FakeSocialLink(kit.Game);
            SocialLobby social = SocialOnLobby.Build(view, kit.Game, link);
            view.OpenEmotes();
            Tap(view.EmoteWheelOpen, 2);
            Assert.That(link.SentEmotes, Is.EqualTo(new long[] { Emotes.Clap }));
            link.FireGroupEmote(Emotes.Salute, "friend");
            Assert.That(stage.Made, Is.EqualTo(new[] { "me:" + Emotes.Clap, "friend:" + Emotes.Salute }));
            SocialOnLobby.Leave(social);
            link.FireGroupEmote(Emotes.Salute, "friend");
            view.OpenEmotes();
            Tap(view.EmoteWheelOpen, 2);
            Assert.That(link.SentEmotes.Count, Is.EqualTo(1), "the lobby is left: nothing more either way");
            Assert.That(stage.Made.Count, Is.EqualTo(3));
        }
    }
}
