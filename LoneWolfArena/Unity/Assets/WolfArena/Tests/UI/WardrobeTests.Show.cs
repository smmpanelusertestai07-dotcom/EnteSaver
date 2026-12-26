// WARDROBE > OUTFIT: what he does by himself (WardrobeActs on the page and its stage), this game's own. An outfit he has just
// put on he shows; a touch cuts it.
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public partial class WardrobeTests
    {
        /// <summary>`seconds` of WARDROBE's frames; what he was told meanwhile.</summary>
        string[] Frames(Wardrobe w, double seconds, double frame = 1.0 / 60.0)
        {
            stage.Acts.Clear();
            for (int i = 1; i * frame <= seconds + 1e-9; i++)
                w.Step(frame);
            return stage.Acts.ToArray();
        }

        [Test]
        public void HeShowsTheOutfitHeHasJustPutOn()
        {
            var (_, w) = Open();
            Assert.That(Frames(w, 2.5), Is.Empty, "nothing put on: he stands as he was");
            stage.Calls.Clear();
            Item(w, "Bundle_blaze").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:blaze" }), "on him at once, the stage dressed once");
            Assert.That(stage.Acts, Is.EqualTo(new[] { "stand@0.3" }), "he stands in it");
            Assert.That(Frames(w, 1.1), Is.Empty);
            Assert.That(Frames(w, 0.2), Is.EqualTo(new[] { "look@0.3" }), "after 1.2 s he looks at himself");
            Assert.That(Frames(w, 1.0), Is.Empty);
            Assert.That(Frames(w, 0.2), Is.EqualTo(new[] { "stand@0.3" }), "after 2.4 s he stands again");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:blaze" }), "nothing else is asked of the stage");

            // the shown card again: he shows it again, and it is not put on him twice
            Item(w, "Bundle_blaze").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:blaze" }));
            Assert.That(Frames(w, 1.3), Is.EqualTo(new[] { "look@0.3" }));

            // another one meanwhile: from the start
            Item(w, "Bundle_neon").EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:blaze", "wear:neon" }));
            Assert.That(Frames(w, 1.1), Is.Empty);
            Assert.That(Frames(w, 0.2), Is.EqualTo(new[] { "look@0.3" }));
        }

        [Test]
        public void AFrameThatLoadsABodyTakesNothingOfHisShow()
        {
            var (_, w) = Open();
            Item(w, "Bundle_strike").EmitPressed();
            Assert.That(Frames(w, 1.5, 1.5), Is.Empty, "one frame of a second and a half: he has only just put it on");
            Assert.That(Frames(w, 1.0), Is.Empty);
            Assert.That(Frames(w, 0.2), Is.EqualTo(new[] { "look@0.3" }));
        }

        [Test]
        public void ATouchCutsHisShow()
        {
            var (view, w) = Open();
            var drag = new HeroDrag();
            Item(w, "Bundle_blaze").EmitPressed();
            Frames(w, 1.5);
            // a finger on him: he stands at once, and looks no more while it turns him or after
            stage.Acts.Clear();
            Assert.That(drag.Down(view, 1, At(0.8f, 0.4f), VIEW), Is.True);
            Assert.That(stage.Acts, Is.EqualTo(new[] { "stand@0.15" }));
            Assert.That(Frames(w, 1.0), Is.Empty);
            drag.Up(1);
            Assert.That(Frames(w, 1.5), Is.Empty);
            // a finger on the page (a card, the list, a tab): the same
            Item(w, "Bundle_blaze").EmitPressed();
            Frames(w, 1.5);
            stage.Acts.Clear();
            using (PointerDownEvent down = PointerDownEvent.GetPooled())
            {
                down.target = Item(w, "Bundle_neon");
                w.Layer.panel?.visualTree.SendEvent(down);
            }
            w.Touched();
            Assert.That(stage.Acts, Is.EqualTo(new[] { "stand@0.15" }), "once");
            // before he looks there is nothing to cut, but he looks no more
            Item(w, "Bundle_blaze").EmitPressed();
            Frames(w, 1.0);
            w.Touched();
            Assert.That(Frames(w, 1.0), Is.Empty);
        }

        [Test]
        public void HisShowIsOutfitsAloneAndEndsUnderAPopupOrWithThePage()
        {
            var (view, w) = Open();
            Item(w, "Bundle_blaze").EmitPressed();
            Frames(w, 1.5);
            stage.Acts.Clear();
            w.ShowKind("lobby");
            Assert.That(stage.Acts, Is.EqualTo(new[] { "stand@0.15" }), "another list: his look is over");
            Assert.That(Frames(w, 2.0), Is.Empty);
            Item(w, "Pose_lobby_hip").EmitPressed();
            Assert.That(Frames(w, 3.0), Is.Empty, "a pose is seen as the lobby plays it");
            stage.Acts.Clear();
            w.ShowKind("outfit");
            Assert.That(stage.Acts, Is.EqualTo(new[] { "stand@0.3" }), "from the pose he stands again");
            stage.Acts.Clear();
            w.ShowKind("outfit");
            Assert.That(stage.Acts, Is.Empty, "the same list again: nothing");
            // a popup over WARDROBE
            Item(w, "Bundle_neon").EmitPressed();
            Frames(w, 1.0);
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            Assert.That(Frames(w, 2.0), Is.Empty);
            view.Dialogs.CloseModal();
            Assert.That(Frames(w, 1.5), Is.Empty, "it is not taken up again");
            // the page closed
            Item(w, "Bundle_royal").EmitPressed();
            w.Leave();
            double stepped = stage.Stepped;
            Assert.That(Frames(w, 3.0), Is.Empty);
            Assert.That(stage.Stepped, Is.EqualTo(stepped), "a closed WARDROBE asks nothing of the stage");
        }

        [Test]
        public void LeftAloneHeMovesByHimself()
        {
            var (view, w) = Open();
            var drag = new HeroDrag();
            Assert.That(Frames(w, 10.8), Is.EqualTo(new[] { "lobby_hip@0.3", "stand@0.3", "lobby_shift@0.3", "stand@0.3" }), "3 s after the page opened, then every 5 s");
            Assert.That(Frames(w, 3.0), Is.EqualTo(new[] { "lobby_look@0.3" }));
            // cut at once by a drag
            stage.Acts.Clear();
            Assert.That(drag.Down(view, 1, At(0.8f, 0.4f), VIEW), Is.True);
            Assert.That(stage.Acts, Is.EqualTo(new[] { "stand@0.15" }));
            drag.Up(1);
            Assert.That(Frames(w, 2.9), Is.Empty);
            Assert.That(Frames(w, 0.2), Is.EqualTo(new[] { "lobby_hip@0.3" }));
            // and by a tap on a card
            stage.Calls.Clear();
            Item(w, "Bundle_blaze").EmitPressed();
            Assert.That(Frames(w, 5.6), Is.EqualTo(new[] { "look@0.3", "stand@0.3", "lobby_shift@0.3" }), "the outfit's show first");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "wear:blaze" }), "nothing else of the stage is asked for it");
            // a pose is seen as the lobby plays it
            w.ShowKind("lobby");
            Assert.That(Frames(w, 12.0), Is.Empty);
            w.ShowKind("victory");
            Assert.That(Frames(w, 12.0), Is.Empty);
        }

        [Test]
        public void HisFramesAllocateNothing()
        {
            var (_, w) = Open();
            stage.Quiet = true;
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 10; i++)
                    w.Step(1.0 / 60.0);
            }, "ten frames of WARDROBE", w.Touched);
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 60; i++)
                    w.Step(0.1);
            }, "six seconds with a small act in them", w.Touched);
        }
    }
}
