using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// PLAY, the big button in the brightest teal that starts what is chosen, with the reason on its lower part when that cannot start now: one
    /// stands in the lobby's foot (StartButton, StartReason), one on the mode page (ModePlay, ModePlayReason). lobby.gd
    /// _show_gate: dimmed it can still be tapped, and shows the way on.
    /// </summary>
    internal sealed class PlayPlate
    {
        /// <summary>GATE_DIM: how much of a dimmed plate's light is left (Godot's self_modulate Color(0.47, 0.47, 0.47)).</summary>
        public const float GATE_DIM = 0.47f;

        /// <summary>The caption's size over a reason, as a share of its own; how far the reason's line stands over the lower edge.</summary>
        const float SMALLER = 0.77f, REASON_FOOT = 8f;

        /// <summary>What stays free at each side of the caption: a longer one is written smaller, down to CAPTION_LEAST.</summary>
        const float SIDE = 16f;
        const int CAPTION_LEAST = 22;

        public readonly UiButton Button;
        public readonly Label Reason;

        static readonly PolyCanvas canvas = new PolyCanvas();
        static readonly Vector2[] plate = new Vector2[5];
        readonly int size;
        string shown = "";

        public PlayPlate(string name, string reasonName, int captionSize, Vector2 minSize)
        {
            size = captionSize;
            Button = UiKit.HeroButton(LobbyRules.PLAY, captionSize, minSize, UiKit.HERO_PLAY);
            Button.name = name;
            // (a dimmed plate: a shade over the big button's own drawing)
            Button.Draw += mgc =>
            {
                if (shown.Length == 0)
                    return;
                var r = new Rect(Vector2.zero, Button.Size);
                canvas.Clear();
                UiKit.HeroPoints(r, UiKit.HeroCut(r.height), plate);     // (drawn every frame: no new array)
                canvas.DrawColoredPolygon(plate, new Color(0f, 0f, 0f, 1f - GATE_DIM));
                canvas.Paint(mgc);
            };
            Reason = UiKit.Outlined(UiKit.Label("", 17, UiKit.TEXT, "heavy"), 3, new Color(0f, 0f, 0f, 0.45f));
            Reason.name = reasonName;
            Reason.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiKit.Anchor(Reason, 0f, 1f, 1f, 1f, 4f, -REASON_FOOT - 20f, -4f, -REASON_FOOT);
            Reason.pickingMode = PickingMode.Ignore;
            UiLayout.SetVisible(Reason, false);
            Button.Add(Reason);
            Button.RegisterCallback<GeometryChangedEvent>(_ => Fit());
        }

        /// <summary>The plate sleeps: a match is looked for (UiKit.DrawHero's "waiting").</summary>
        public bool Waiting
        {
            get => string.Equals(Button.HeroStyle, "waiting", StringComparison.Ordinal);
            set
            {
                if (value == Waiting)
                    return;
                Button.HeroStyle = value ? "waiting" : UiKit.HERO_PLAY;
                Button.MarkDirtyRepaint();
            }
        }

        /// <summary>The button's caption ("PLAY", "IN ROOM", "LOADING", "MATCHING").</summary>
        public string Caption
        {
            get => UiKit.Child(Button, "Caption") is Label cap ? cap.text : "";
            set
            {
                if (string.Equals(Caption, value, StringComparison.Ordinal))
                    return;
                UiKit.SetCaption(Button, value);
                Fit();
            }
        }

        // The caption as large as the button lets it be: its own size, smaller over a reason and where it would touch the sides.
        void Fit()
        {
            if (!(UiKit.Child(Button, "Caption") is Label cap))
                return;
            int s = shown.Length != 0 ? Mathf.RoundToInt(size * SMALLER) : size;
            float room = Mathf.Max(Button.Size.x, Button.CustomMinimumSize.x) - 2f * SIDE;
            while (s > CAPTION_LEAST && UiKit.StringWidth("heavy", cap.text, s) > room)
                s -= 2;
            if (cap.style.fontSize.value.value != s)
                cap.style.fontSize = s;
        }

        /// <summary>_show_gate: the plate dimmed with `why` on its lower part, the caption smaller over it and in cream (ink does
        /// not read there); "" gives the bright plate back. Asked 4 times a second: nothing is set again while it stays the
        /// same.</summary>
        public void Show(string why)
        {
            why ??= "";
            if (UiKit.Child(Button, "Caption") is Label cap)
            {
                Color want = why.Length != 0 ? UiKit.TEXT : UiKit.HeroWord(Button.HeroStyle, Button.Disabled);
                if (cap.style.color.value != want)
                    cap.style.color = want;
                if (!string.Equals(shown, why, StringComparison.Ordinal))
                    cap.style.bottom = why.Length != 0 ? REASON_FOOT + 16f : (float)(Button.CustomMinimumSize.y * UiKit.HERO_WATER * 0.5);
            }
            if (string.Equals(shown, why, StringComparison.Ordinal))
                return;
            shown = why;
            Fit();
            Reason.text = why;
            UiLayout.SetVisible(Reason, why.Length != 0);
            Button.MarkDirtyRepaint();
        }
    }
}
