// The lobby's one invitation (new in Unity: Tools/ported_from/pages.txt; Godot had a window over the blurred lobby for a GROUP INVITE
// and a line at the top for a room's): a card at the right edge over PLAY. It slides in, the lobby around it takes every touch, and a
// thin line says how long it stays. A friend's team: SocialGroup.ShowGroupInvite; a friend's custom room: SocialGroup.ShowRoomInvite.
// Node names: GroupInvitePopup or RoomInviteCard; GroupInviteText, DeclineButton, AcceptButton, InviteQuiet, InviteMore,
// GroupInviteBlock.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    public sealed class InviteCard : VisualElement
    {
        public const string TEAM = "GroupInvitePopup", ROOM = "RoomInviteCard";

        /// <summary>Its size and its place from the top: over PLAY, which begins at 605.</summary>
        public const float W = 558f, H = 248f, TOP = 330f, EDGE = 12f;
        /// <summary>Over the lobby and its pages, under the notices at the top (UiLayout.KeepCanvasLayers).</summary>
        public const int LAYER = SocialKit.NOTICE_LAYER - 1;

        public const double SLIDE_S = 0.16;

        /// <summary>How long a room's card stays (its ticket is in the chat for longer).</summary>
        public const double ROOM_S = 10.0;

        /// <summary>QUIET FOR 5 MINUTES: this long no invitation shows.</summary>
        public const long QUIET_S = 300;

        const float HEAD = 50f, PICTURE = 57f, PAD = 20f, LINE = 4f, BOX = 26f;
        static readonly float[] TORN = { 0f, 4f, 1f, 6f, 2f, 5f, 0f, 7f, 3f, 6f, 1f, 4f, 2f, 7f, 0f, 5f, 3f };      // its head's lower edge
        static readonly Color GROUND = UiColor.WithAlpha(UiKit.INK, 0.96f);

        static long quietUntil;                      // (unix time; of this phone and this run of the app: nobody is told)

        public static bool Quiet(long now) => now < quietUntil;

        public static void SetQuiet(bool on, long now) => quietUntil = on ? now + QUIET_S : 0L;

        readonly double lasts;
        readonly VisualElement line;
        double shown, sinceIn;
        float slid = -1f, full = -1f;

        /// <summary>The time it has left is over (a team's invitation ends with the word of the online service instead).</summary>
        public bool Over => shown >= lasts;

        /// <summary>`left` of the `lasts` seconds are still to go.</summary>
        public InviteCard(string kind, string title, Sprite art, string text, string small, string yes, double lasts, double left, Func<long> now,
            string who, Action accept, Action decline, Action block)
        {
            name = kind;
            this.lasts = lasts;
            shown = Math.Max(0.0, lasts - left);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);
            style.position = Position.Absolute;
            style.right = EDGE;
            style.top = TOP;
            style.width = W;
            style.height = H;
            style.backgroundColor = GROUND;
            usageHints = UsageHints.DynamicTransform;
            UiLayout.MarkCanvasLayer(this, LAYER);                      // (a notice: it covers no SETTINGS, whose Android back goes on working)
            var paper = SocialTeam.Drawn("InvitePaper", new Vector2(W, H), ci => DrawPaper(ci, title, art));
            At(paper, 0f, 0f);
            float x = PAD + PICTURE + 16f;
            var words = SocialKit.VBox(2);
            var t = SocialKit.Wrapped(text, 22, UiKit.TEXT, "heavy", W - x - PAD);
            t.name = "GroupInviteText";
            words.AddChild(t);
            var s = UiKit.Ellipsis(UiKit.Label(small, 17, UiKit.TEXT_DIM, "semi"));
            s.name = "InviteSmall";
            words.AddChild(s);
            At(words, x, HEAD + 14f).style.width = W - x - PAD;

            float row = H - LINE - 12f - UiKit.TOUCH_MIN;
            VisualElement tick = SocialTeam.Drawn("InviteTick", new Vector2(176f, UiKit.TOUCH_MIN), ci => DrawQuiet(ci, Quiet(now())));
            Drawn("InviteQuiet", tick, 176f, PAD - 6f, row).Pressed += () =>
            {
                SetQuiet(!Quiet(now()), now());
                tick.Q<Canvas2D>().QueueRedraw();
            };
            Word("DeclineButton", "NOT NOW", "light", 142f, W - PAD - 160f - 10f - 142f, row, decline);
            Word("AcceptButton", yes, "primary", 160f, W - PAD - 160f, row, accept);

            // BLOCK is nothing one taps by mistake: behind the three dots, and asked first
            var no = UiKit.Button(GStr.Format("BLOCK %s", who), 17, "dark", new Vector2(220f, UiKit.TOUCH_MIN));
            no.name = "GroupInviteBlock";
            no.ClipText = true;
            no.Pressed += () =>
            {
                UiLayout.SetVisible(no, false);
                block();
            };
            Drawn("InviteMore", SocialTeam.Drawn("InviteDots", new Vector2(64f, UiKit.TOUCH_MIN), DrawDots), 64f, W - 64f, -3f).Pressed +=
                () => UiLayout.SetVisible(no, !UiLayout.IsVisible(no));
            At(no, W - PAD - 220f, HEAD + 6f).style.width = 220f;
            UiLayout.SetVisible(no, false);

            line = new UiColorRect { name = "InviteLine", Color = UiKit.TEXT, pickingMode = PickingMode.Ignore };
            line.usageHints = UsageHints.DynamicTransform;
            line.style.transformOrigin = new TransformOrigin(0f, 0f);
            At(line, 0f, H - LINE).style.width = W;
            line.style.height = LINE;
            Step(0.0);
        }

        VisualElement At(VisualElement e, float x, float y)
        {
            e.style.position = Position.Absolute;
            e.style.left = x;
            e.style.top = y;
            if (e.parent == null)
                Add(e);
            return e;
        }

        void Word(string node, string word, string look, float wide, float x, float y, Action tap)
        {
            var b = UiKit.Button(word, 19, look, new Vector2(wide, UiKit.TOUCH_MIN));
            b.name = node;
            b.Pressed += tap;
            At(b, x, y);
        }

        /// <summary>A button that is only its drawing.</summary>
        UiButton Drawn(string node, VisualElement drawing, float wide, float x, float y)
        {
            var b = new UiButton { name = node, focusable = false };
            foreach (string look in UiButton.STYLE_NAMES)
                b.AddThemeStyleboxOverride(look, new StyleBoxEmpty());
            b.CustomMinimumSize = new Vector2(wide, UiKit.TOUCH_MIN);
            b.Add(drawing);
            At(b, x, y).style.width = wide;
            b.style.height = UiKit.TOUCH_MIN;
            return b;
        }

        /// <summary>Every frame: it slides in, and its line empties (the styles are set only when they change by a pixel).</summary>
        public void Step(double delta)
        {
            sinceIn += delta;
            shown += delta;
            float k = Mathf.Clamp01((float)(sinceIn / SLIDE_S));
            float at = Mathf.Round((W + EDGE) * Mathf.Pow(1f - k, 3f));
            if (at != slid)
            {
                slid = at;
                style.translate = new Translate(at, 0f);
            }
            float part = Mathf.Ceil(W * Mathf.Clamp01((float)(1.0 - shown / lasts))) / W;
            if (part != full)
            {
                full = part;
                line.style.scale = new Scale(new Vector3(part, 1f, 1f));
            }
        }

        static void DrawPaper(ICanvas2D ci, string title, Sprite art)
        {
            var head = new List<Vector2> { new Vector2(0f, 0f), new Vector2(W, 0f) };
            for (int i = TORN.Length - 1; i >= 0; i--)
                head.Add(new Vector2(W * i / (TORN.Length - 1), HEAD - TORN[i]));
            ci.DrawColoredPolygon(head, UiColor.WithAlpha(UiKit.CARD, 0.92f));
            HudDraw.Text(ci, title, new Vector2(PAD, 26f), 24, UiKit.TEXT, 0, 0, "heavy");
            var r = new Rect(PAD, HEAD + 14f, PICTURE, PICTURE);
            ci.DrawRect(r, UiKit.PAGE_BOTTOM);
            if (art != null)
                ci.DrawTextureRectRegion(art.texture, r, Login.RegionOf(art), Color.white);
            ci.DrawRect(r, UiColor.WithAlpha(UiKit.LINE, 0.34f), false, 2f);
        }

        static void DrawQuiet(ICanvas2D ci, bool on)
        {
            float y = (ci.Size.y - BOX) * 0.5f;
            var r = new Rect(6f, y, BOX, BOX);
            ci.DrawRect(r, on ? UiKit.ACCENT : UiKit.PAGE_BOTTOM);
            ci.DrawRect(r, UiKit.TEXT_DIM, false, 2f);
            if (on)
            {
                ci.DrawLine(new Vector2(12f, y + 13f), new Vector2(17f, y + 19f), UiKit.ON_ACCENT, 3f);
                ci.DrawLine(new Vector2(17f, y + 19f), new Vector2(27f, y + 7f), UiKit.ON_ACCENT, 3f);
            }
            HudDraw.Text(ci, "QUIET FOR", new Vector2(42f, y + 2f), 17, UiKit.TEXT, 0, 0, "bold");
            HudDraw.Text(ci, "5 MINUTES", new Vector2(42f, y + 22f), 17, UiKit.TEXT, 0, 0, "bold");
        }

        static void DrawDots(ICanvas2D ci)
        {
            Vector2 c = ci.Size * 0.5f;
            for (int i = -1; i <= 1; i++)
                ci.DrawCircle(new Vector2(c.x + i * 11f, c.y - 2f), 3.5f, UiKit.TEXT);
        }
    }
}
