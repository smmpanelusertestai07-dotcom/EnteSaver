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
        float radius, apart;            // apart: how far each half is from the middle (0: a whole wheel)
        readonly int nameFont;
        int[] wheel = EmoteWheel.Read("");
        int marked = Emotes.None, pressed = Emotes.None;

        /// A field was tapped.
        public event Action<int> Picked;

        /// The word in the first field of a wheel in halves.
        public string Word { get; set; } = "";

        public EmoteWheelView(float r, int font, float halves = 0f)
        {
            name = "EmoteWheel";
            nameFont = font;
            canvas = new Canvas2D { name = "EmoteWheelDraw", pickingMode = PickingMode.Ignore };
            canvas.Draw += DrawOn;
            Add(canvas);
            Size(r, halves);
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

        /// How far each half is from its middle (0: it is whole).
        public float Apart => apart;

        /// Its size from now on.
        public void Size(float r, float halves)
        {
            radius = r;
            apart = halves;
            style.width = (r + halves) * 2f;
            style.height = r * 2f;
            canvas.QueueRedraw();
        }

        Vector2 Middle => new Vector2(radius + apart, radius);

        /// A field's own middle on this element.
        public Vector2 PlaceOf(int f) => apart > 0f ? EmoteWheelDraw.HalfAt(Middle, radius, apart, f) : EmoteWheelDraw.At(Middle, radius, f);

        /// The field at a point of this element (Emotes.None: the middle, or beside the wheel).
        public int FieldAt(Vector2 at)
        {
            Vector2 d = at - Middle;
            if (apart > 0f)
            {
                bool right = d.x >= 0f;
                d.x += right ? -apart : apart;
                if (right ? d.x < 0f : d.x >= 0f)
                    return Emotes.None;                 // between the halves
                return d.magnitude <= radius ? EmoteWheel.FieldAt(d.x, d.y, radius * EmoteWheelDraw.HALF_MIDDLE) : Emotes.None;
            }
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

        public override bool ContainsPoint(Vector2 at) => apart > 0f ? FieldAt(at) != Emotes.None : (at - Middle).magnitude <= radius;

        /// The picture (a test's RecordingCanvas too).
        public void DrawOn(ICanvas2D ci)
        {
            int lit = pressed != Emotes.None ? pressed : marked;
            if (apart > 0f)
                EmoteWheelDraw.Halves(ci, Middle, radius, apart, wheel, lit, Word, 17);
            else
                EmoteWheelDraw.Wheel(ci, Middle, radius, wheel, lit, nameFont);
        }
    }
}
