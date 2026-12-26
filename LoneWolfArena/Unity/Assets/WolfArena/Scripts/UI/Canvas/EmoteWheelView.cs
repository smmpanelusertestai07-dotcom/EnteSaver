// The emotes' wheel as something to tap on a page (the lobby's, WARDROBE > EMOTES): drawn by EmoteWheelDraw, a tap on a
// field says which one. Redrawn only when it changes.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Character;

namespace WolfArena.UI
{
    public sealed class EmoteWheelView : VisualElement
    {
        readonly Canvas2D canvas;
        readonly float radius;
        readonly int nameFont;
        int[] wheel = EmoteWheel.Read("");
        int marked = Emotes.None, pressed = Emotes.None;

        /// A field was tapped.
        public event Action<int> Picked;

        public EmoteWheelView(float r, int font)
        {
            name = "EmoteWheel";
            radius = r;
            nameFont = font;
            style.width = style.height = r * 2f;
            canvas = new Canvas2D { name = "EmoteWheelDraw", pickingMode = PickingMode.Ignore };
            canvas.Draw += DrawOn;
            Add(canvas);
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (!Press(e.localPosition))
                    return;
                this.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                if (!this.HasPointerCapture(e.pointerId))
                    return;
                int was = pressed;
                this.ReleasePointer(e.pointerId);
                pressed = was;
                Release(e.localPosition);
                e.StopPropagation();
            });
            RegisterCallback<PointerCaptureOutEvent>(_ => Press(new Vector2(-1f, -1f)));
        }

        /// The emote of each field.
        public int[] Wheel
        {
            get => wheel;
            set
            {
                wheel = value ?? EmoteWheel.Read("");
                canvas.QueueRedraw();
            }
        }

        /// The field shown as chosen while no finger is on it (Emotes.None: none).
        public int Marked
        {
            get => marked;
            set
            {
                if (marked == value)
                    return;
                marked = value;
                canvas.QueueRedraw();
            }
        }

        public float Radius => radius;

        /// The field at a point of this element (Emotes.None: the middle, or beside the wheel).
        public int FieldAt(Vector2 at)
        {
            Vector2 d = at - new Vector2(radius, radius);
            return d.magnitude <= radius ? EmoteWheel.FieldAt(d.x, d.y, radius * EmoteWheelDraw.MIDDLE) : Emotes.None;
        }

        /// Field `f` lights up for a thumb that is not on the wheel itself: it held the button that opened it (Emotes.None: none).
        public void Light(int f)
        {
            if (f == pressed)
                return;
            pressed = f;
            canvas.QueueRedraw();
        }

        /// The field that is lit up.
        public int Lit => pressed;

        /// A finger goes down at `at`: the field under it lights up. False: there is none.
        public bool Press(Vector2 at)
        {
            int f = FieldAt(at);
            if (f != pressed)
            {
                pressed = f;
                canvas.QueueRedraw();
            }
            return f != Emotes.None;
        }

        /// It lifts at `at`: still on the same field, that one is picked.
        public void Release(Vector2 at)
        {
            int f = pressed;
            bool on = f != Emotes.None && FieldAt(at) == f;
            pressed = Emotes.None;
            canvas.QueueRedraw();
            if (on)
                Picked?.Invoke(f);
        }

        public override bool ContainsPoint(Vector2 at) => (at - new Vector2(radius, radius)).magnitude <= radius;

        /// The picture (a test's RecordingCanvas too).
        public void DrawOn(ICanvas2D ci) =>
            EmoteWheelDraw.Wheel(ci, new Vector2(radius, radius), radius, wheel, pressed != Emotes.None ? pressed : marked, nameFont);
    }
}
