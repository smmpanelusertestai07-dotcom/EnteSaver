// What INBOX and SUPPORT draw by code, new in Unity (OWNER CHANGE 23 Dec): the envelope of the lobby's button (there is no such
// picture among Godot's icons), the red counts, a question's state pill and the eight topics' marks. Kept here: no screen but
// theirs shows them.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Server;

namespace WolfArena.UI
{
    public static class InboxDraw
    {
        // the callbacks' scratch (one thread)
        static readonly PolyCanvas canvas = new PolyCanvas();
        static readonly Vector2[] flap = new Vector2[3];
        static readonly Vector2[] four = new Vector2[4];
        static readonly Vector2[] leaf = new Vector2[20];

        /// <summary>An envelope `w` wide centred on `c`, its folds cut in `cut`.</summary>
        public static void Envelope(PolyCanvas ci, Vector2 c, float w, Color col, Color cut)
        {
            float h = w * 0.7f;
            float x = c.x - w * 0.5f, y = c.y - h * 0.5f, line = w * 0.075f;
            four[0] = new Vector2(x, y);
            four[1] = new Vector2(x + w, y);
            four[2] = new Vector2(x + w, y + h);
            four[3] = new Vector2(x, y + h);
            ci.DrawColoredPolygon(four, col);
            flap[0] = new Vector2(x, y + line * 0.4f);
            flap[1] = new Vector2(c.x, y + h * 0.6f);
            flap[2] = new Vector2(x + w, y + line * 0.4f);
            ci.DrawPolyline(flap, cut, line, true);
            ci.DrawLine(new Vector2(x, y + h - line * 0.4f), new Vector2(c.x - w * 0.17f, y + h * 0.47f), cut, line, true);
            ci.DrawLine(new Vector2(x + w, y + h - line * 0.4f), new Vector2(c.x + w * 0.17f, y + h * 0.47f), cut, line, true);
        }

        /// <summary>The lobby's button for the INBOX page: the top bar's tile (UiKit.GlyphButton) with the envelope, in the tile's
        /// own glyph colours (cream, light teal while held).</summary>
        public static UiButton EnvelopeButton(float size)
        {
            UiButton b = UiKit.GlyphButton("v_mail", size);        // (no such picture: the tile alone)
            b.Draw += mgc =>
            {
                UiButton.DrawMode mode = b.GetDrawMode();
                bool down = mode == UiButton.DrawMode.Pressed || mode == UiButton.DrawMode.HoverPressed;
                Color col = down ? UiKit.ACCENT_LINE : mode == UiButton.DrawMode.Hover ? Color.white : UiKit.TEXT;
                canvas.Clear();
                Envelope(canvas, b.Size * 0.5f, size * 0.58f, col, new Color(0.07f, 0.06f, 0.075f));
                canvas.Paint(mgc);
            };
            return b;
        }

        /// <summary>A round end's radius in a box `h` high whose ring is see-through: with the full half the ring's two arcs cross
        /// by a unit where they meet, and what is painted there more than once stands out as specks (StyleBoxFlat).</summary>
        static int RoundEnd(float h) => (int)(h * 0.5f) - 1;

        const float COUNT_H = 24f, STATE_H = 30f;

        /// <summary>The red circle of a count.</summary>
        public static StyleBoxFlat CountBox()
        {
            StyleBoxFlat box = UiKit.Box(UiKit.DANGER_FILL, RoundEnd(COUNT_H), 2, new Color(0f, 0f, 0f, 0.55f), 0f);
            box.ContentMarginLeft = 5f;
            box.ContentMarginRight = 5f;
            return box;
        }

        /// <summary>The unread count as a red circle on `host`'s top right corner (SocialKit.SetBadge's look), `x` and `y` its place
        /// there from that corner; hidden at 0 (and below: a part switched off).</summary>
        public static Label Count(VisualElement host, int n, float x, float y)
        {
            var badge = UiKit.Child(host, "UnreadBadge") as Label;
            if (badge == null)
            {
                badge = UiKit.Label("", 17, UiKit.TEXT, "heavy");
                badge.name = "UnreadBadge";
                badge.pickingMode = PickingMode.Ignore;
                badge.style.unityTextAlign = TextAnchor.MiddleCenter;
                SocialKit.LabelBox(badge, CountBox());
                UiLayout.SetCustomMinimumSize(badge, new Vector2(COUNT_H, COUNT_H));
                badge.style.position = Position.Absolute;
                badge.style.right = x;
                badge.style.top = y;
                host.Add(badge);
            }
            UiLayout.SetVisible(badge, n > 0);
            badge.text = NotesRules.CountText(n);
            return badge;
        }

        /// <summary>A question's state: ANSWERED green, WAITING FOR US light teal, CLOSED grey.</summary>
        public static Color StateColor(string state) =>
            state == SupportRules.ANSWERED ? CoinsDraw.GREEN : state == SupportRules.CLOSED ? UiKit.TEXT_DIM : UiKit.ACCENT_LINE;

        /// <summary>The pill of a state in its colour.</summary>
        public static StyleBoxFlat StateBox(Color col)
        {
            StyleBoxFlat box = UiKit.Box(UiColor.WithAlpha(col, 0.16f), RoundEnd(STATE_H), 2, UiColor.WithAlpha(col, 0.9f), 12f);
            box.ContentMarginTop = 0f;
            box.ContentMarginBottom = 0f;
            return box;
        }

        /// <summary>Its words in a rounded pill of that colour (node "SupportState").</summary>
        public static Label StatePill(string state)
        {
            Color col = StateColor(state);
            Label l = UiKit.Label(SupportRules.StateWord(state), 17, UiColor.Lightened(col, 0.2f), "heavy");
            l.name = "SupportState";
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            SocialKit.LabelBox(l, StateBox(col));
            UiLayout.SetCustomMinimumSize(l, new Vector2(154f, STATE_H));
            UiLayout.SetSizeFlagsVertical(l, UiLayout.SIZE_SHRINK_CENTER);
            return l;
        }

        /// <summary>A small mark at the end of a row that opens something.</summary>
        public static VisualElement Chevron(float size = 22f)
        {
            var e = new VisualElement { name = "Chevron", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(e, new Vector2(size, size));
            UiLayout.SetSizeFlagsVertical(e, UiLayout.SIZE_SHRINK_CENTER);
            e.generateVisualContent += mgc =>
            {
                Vector2 c = e.layout.size * 0.5f;
                canvas.Clear();
                flap[0] = c + new Vector2(-4f, -8f);
                flap[1] = c + new Vector2(4f, 0f);
                flap[2] = c + new Vector2(-4f, 8f);
                canvas.DrawPolyline(flap, UiKit.ACCENT_LINE, 2.5f, true);
                canvas.Paint(mgc);
            };
            return e;
        }

        // ---------------------------------------------------------------- the topics' marks

        /// <summary>A topic's mark, `px` square: our coin and gem for the two about money, the game's own icons where one fits, and
        /// drawn ones for a bug, the player's data and an idea.</summary>
        public static VisualElement TopicMark(string topic, float px)
        {
            VisualElement mark;
            switch (topic)
            {
                case "payment": mark = CoinsDraw.CoinIcon(px); break;
                case "withdraw": mark = CoinsDraw.GemIcon(px); break;
                case "room": mark = UiKit.Icon("v_trophy", px); break;
                case "account": mark = UiKit.Icon("v_player", px); break;
                case "bug": mark = CoinsDraw.Drawn(px, Bug); break;
                case "privacy": mark = CoinsDraw.Drawn(px, Lock); break;
                case "idea": mark = CoinsDraw.Drawn(px, Bulb); break;
                default: mark = CoinsDraw.Drawn(px, Question); break;
            }
            mark.name = "TopicMark";
            UiLayout.SetSizeFlagsVertical(mark, UiLayout.SIZE_SHRINK_CENTER);
            return mark;
        }

        static void Bug(ICanvas2D ci, Vector2 s)
        {
            Vector2 c = s * 0.5f + new Vector2(0f, s.y * 0.07f);
            float u = s.x / 40f;
            foreach (float side in Sides)
            {
                for (int i = -1; i <= 1; i++)
                {
                    Vector2 hip = c + new Vector2(side * 7f, i * 6f) * u;
                    ci.DrawLine(hip, hip + new Vector2(side * 7f, i * 3.5f) * u, UiKit.TEXT, 2.4f * u, true);
                }
                ci.DrawLine(c + new Vector2(side * 2.5f, -13f) * u, c + new Vector2(side * 6f, -18f) * u, UiKit.TEXT, 2f * u, true);
            }
            Oval(ci, c, new Vector2(8.5f, 12f) * u, UiKit.TEXT);
            ci.DrawLine(c + new Vector2(-8f, -5f) * u, c + new Vector2(8f, -5f) * u, UiKit.INK, 2f * u, true);
            ci.DrawLine(c + new Vector2(0f, -5f) * u, c + new Vector2(0f, 11f) * u, UiKit.INK, 2f * u, true);
        }

        static readonly float[] Sides = { -1f, 1f };

        static void Lock(ICanvas2D ci, Vector2 s)
        {
            Vector2 c = s * 0.5f;
            float u = s.x / 40f;
            ci.DrawArc(c + new Vector2(0f, -4f) * u, 7.5f * u, Mathf.PI, Mathf.PI * 2f, 16, UiKit.TEXT, 3.4f * u, true);
            ci.DrawRect(new Rect(c + new Vector2(-12f, -4f) * u, new Vector2(24f, 18f) * u), UiKit.TEXT);
            ci.DrawCircle(c + new Vector2(0f, 3f) * u, 2.8f * u, UiKit.INK);
            ci.DrawLine(c + new Vector2(0f, 3f) * u, c + new Vector2(0f, 9f) * u, UiKit.INK, 2.6f * u, true);
        }

        static void Bulb(ICanvas2D ci, Vector2 s)
        {
            Vector2 c = s * 0.5f + new Vector2(0f, -s.y * 0.05f);
            float u = s.x / 40f;
            ci.DrawCircle(c, 10f * u, UiKit.TEXT);
            ci.DrawRect(new Rect(c + new Vector2(-4.5f, 7f) * u, new Vector2(9f, 6f) * u), UiKit.TEXT);
            ci.DrawLine(c + new Vector2(-4.5f, 15.5f) * u, c + new Vector2(4.5f, 15.5f) * u, UiKit.TEXT, 2.2f * u, true);
            for (int i = 0; i < 5; i++)
            {
                float a = Mathf.PI * (1.0f + i * 0.25f);
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                ci.DrawLine(c + d * 13f * u, c + d * 17f * u, UiKit.TEXT, 2.2f * u, true);
            }
        }

        static void Question(ICanvas2D ci, Vector2 s)
        {
            int fs = Mathf.RoundToInt(s.y * 0.86f);
            float y = s.y * 0.5f + (ci.FontAscent("heavy", fs) - ci.FontDescent("heavy", fs)) * 0.5f;
            ci.DrawString("heavy", new Vector2(0f, y), "?", HAlign.Center, s.x, fs, UiKit.TEXT);
        }

        static void Oval(ICanvas2D ci, Vector2 c, Vector2 r, Color col)
        {
            for (int i = 0; i < leaf.Length; i++)
            {
                float a = Mathf.PI * 2f * i / leaf.Length;
                leaf[i] = c + new Vector2(Mathf.Cos(a) * r.x, Mathf.Sin(a) * r.y);
            }
            ci.DrawColoredPolygon(leaf, col);
        }
    }
}
