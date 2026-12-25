// WARDROBE's closer view, this game's own: a tap on the hero brings the camera to his head and chest, another one, another outfit
// or another list takes it back; a drag still turns him and is no tap.
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public partial class WardrobeTests
    {
        /// <summary>The camera's ways he asked for so far.</summary>
        string[] Ways() => stage.Calls.Where(c => c.StartsWith("camera:", System.StringComparison.Ordinal)).ToArray();

        /// <summary>One frame of a finger as Poll hands it on (LobbyEntry's), `delta` s long.</summary>
        void Frame(HeroDrag drag, Lobby view, TouchPhase phase, Vector2 at, double delta = 1.0 / 60.0)
        {
            drag.Hold(delta);
            drag.Touches(view, new[] { Finger(1, phase, at) }, 1, VIEW);
        }

        void Tap(HeroDrag drag, Lobby view, Vector2 at, double held = 0.1)
        {
            Frame(drag, view, TouchPhase.Began, at);
            Frame(drag, view, TouchPhase.Ended, at, held);
        }

        [Test]
        public void ATapOnHimBringsTheCameraCloserAndAnotherOneBack()
        {
            var (view, w) = Open();
            var drag = new HeroDrag();
            Assert.That(w.Closer, Is.False);
            Tap(drag, view, At(0.8f, 0.4f));
            Assert.That(w.Closer, Is.True);
            Tap(drag, view, At(0.75f, 0.2f));
            Assert.That(w.Closer, Is.False);
            Assert.That(Ways(), Is.EqualTo(new[] { "camera:wardrobe", "camera:closer", "camera:whole" }));
            // the cards are no part of him
            Tap(drag, view, At(0.4f, 0.4f));
            Assert.That(w.Closer, Is.False);
            // nor is he touched through a popup
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            Tap(drag, view, At(0.8f, 0.4f));
            Assert.That(w.Closer, Is.False);
            view.Dialogs.CloseModal();
            Tap(drag, view, At(0.8f, 0.4f));
            Assert.That(w.Closer, Is.True);
        }

        /// <summary>The magnifier beside him goes through the three views of him, one a tap, and a touch on it is no touch on him.</summary>
        [Test]
        public void TheMagnifierShowsHimWholeThenNearThenHisShoes()
        {
            var (view, w) = Open();
            var button = w.Layer.Q<UiButton>("WardView");
            Assert.That(button, Is.Not.Null);
            button.EmitPressed();
            Assert.That((w.Closer, w.AtShoes), Is.EqualTo((true, false)), "his head and chest");
            button.EmitPressed();
            Assert.That((w.Closer, w.AtShoes), Is.EqualTo((false, true)), "his shoes");
            button.EmitPressed();
            Assert.That((w.Closer, w.AtShoes), Is.EqualTo((false, false)), "the whole of him");
            Assert.That(Ways(), Is.EqualTo(new[] { "camera:wardrobe", "camera:closer", "camera:shoes", "camera:whole" }));
            // a finger on it is not one on him: HeroDrag, which reads the screen's touches itself, leaves it alone
            var on = new Vector2(VIEW.x + WardrobeRules.VIEW_OFFSETS.center.x * VIEW.y / 720f, VIEW.y + WardrobeRules.VIEW_OFFSETS.center.y * VIEW.y / 720f);
            var drag = new HeroDrag();
            Assert.That(drag.Down(view, 1, new Vector2(on.x, VIEW.y - on.y), VIEW), Is.False);
            // a tap on him from the view of his shoes, another outfit and another list lead back to the whole of him
            button.EmitPressed();
            button.EmitPressed();
            stage.Calls.Clear();
            Tap(drag, view, At(0.8f, 0.4f));
            Assert.That((w.Closer, w.AtShoes), Is.EqualTo((false, false)));
            Assert.That(Ways(), Is.EqualTo(new[] { "camera:whole" }));
            button.EmitPressed();
            button.EmitPressed();
            Item(w, "Bundle_blaze").EmitPressed();
            Assert.That(w.AtShoes, Is.False, "another outfit is seen from head to foot");
            button.EmitPressed();
            button.EmitPressed();
            w.ShowKind("lobby");
            Assert.That(w.AtShoes, Is.False, "a pose is the whole of him");
            // not through a popup
            view.Dialogs.Confirm("QUIT?", "Leave the game?", "QUIT", () => { });
            stage.Calls.Clear();
            button.EmitPressed();
            Assert.That(Ways(), Is.Empty);
            view.Dialogs.CloseModal();
            button.EmitPressed();
            button.EmitPressed();
            stage.Calls.Clear();
            w.Leave();
            Assert.That((w.Closer, w.AtShoes), Is.EqualTo((false, false)));
            Assert.That(Ways(), Is.EqualTo(new[] { "camera:main" }), "home in one way");
        }

        [Test]
        public void ADragStillTurnsHimAndIsNoTap()
        {
            var (view, w) = Open();
            var drag = new HeroDrag();
            Vector2 at = At(0.8f, 0.4f);
            // a thumb is never quite still: a little way is a tap yet
            Frame(drag, view, TouchPhase.Began, at);
            Frame(drag, view, TouchPhase.Moved, at + new Vector2(5f, -4f) * VIEW.y / 720f);
            Frame(drag, view, TouchPhase.Ended, at + new Vector2(5f, -4f) * VIEW.y / 720f);
            Assert.That(w.Closer, Is.True);
            w.TapHero();
            stage.Calls.Clear();
            // there and back: a drag
            Frame(drag, view, TouchPhase.Began, at);
            var turned = drag.Touches(view, new[] { Finger(1, TouchPhase.Moved, at + new Vector2(40f, 0f)) }, 1, VIEW);
            Assert.That(turned, Is.EqualTo(40f), "it turns him");
            Frame(drag, view, TouchPhase.Moved, at);
            Frame(drag, view, TouchPhase.Ended, at);
            Assert.That(w.Closer, Is.False);
            // a long hold
            Tap(drag, view, at, 0.5);
            Assert.That(w.Closer, Is.False);
            // the finger taken from the game (a call), or gone without a lift
            Frame(drag, view, TouchPhase.Began, at);
            Frame(drag, view, TouchPhase.Canceled, at);
            Frame(drag, view, TouchPhase.Began, at);
            drag.Touches(view, new Touch[0], 0, VIEW);
            Assert.That(w.Closer, Is.False);
            Assert.That(Ways(), Is.Empty);
        }

        [Test]
        public void AnotherOutfitAListOrTheLobbyEndsTheCloserView()
        {
            var (view, w) = Open();
            var drag = new HeroDrag();
            Tap(drag, view, At(0.8f, 0.4f));
            stage.Calls.Clear();
            Item(w, "Bundle_default").EmitPressed();
            w.ShowKind("outfit");
            Assert.That(w.Closer, Is.True, "the one he wears: as near as before");
            Assert.That(Ways(), Is.Empty);
            Item(w, "Bundle_blaze").EmitPressed();
            Assert.That(w.Closer, Is.False, "another outfit is seen from head to foot");
            Assert.That(Ways(), Is.EqualTo(new[] { "camera:whole" }));
            w.LookFrom(true);
            stage.Calls.Clear();
            w.ShowKind("lobby");
            Assert.That(w.Closer, Is.False, "a pose is the whole of him");
            Assert.That(Ways(), Is.EqualTo(new[] { "camera:whole" }));
            Tap(drag, view, At(0.8f, 0.4f));
            stage.Calls.Clear();
            w.Leave();
            Assert.That(w.Closer, Is.False);
            Assert.That(Ways(), Is.EqualTo(new[] { "camera:main" }), "home in one way");
            Tap(drag, view, At(0.5f, 0.4f));
            Assert.That(Ways(), Is.EqualTo(new[] { "camera:main" }), "a tap on him in the lobby is not WARDROBE's");
        }
    }
}
