// scripts/mode_help.gd (main b2353d6; the file's last commit 0095dab), all of it: a mode's short picture help, its
// pages and the pictures we draw for them (smallui lane).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// mode_help.gd, class ModeHelp (a VBoxContainer): "The short picture help of a mode (the "?" on its SELECT MODE card
    /// opens it in a popup: LobbyDialogs.mode_help): a few pages, each a picture we draw ourselves from the game's own
    /// shapes and icons (the two fighters and the score to 5, the shared gun pick with the chosen gun and a resting one,
    /// the two-stage clock and the closing zone, the kit with SWITCH, LONE WOLF's team types as the TEAM box's tiles,
    /// the bot levels and the dummy) over a title and one or two lines of text. The page dots under it show where the
    /// reader is; the arrows either side (HelpPrev, HelpNext), a swipe across the picture, or a tap on a dot turns the
    /// page; the popup's X and Android back close it. HOW TO PLAY in SETTINGS stays the full text
    /// (scripts/how_to_play.gd)." Node names: ModeHelp, HelpPicture, HelpTitle, HelpText, HelpDots (HelpDot_&lt;i&gt;),
    /// HelpPrev, HelpNext. The lobby shows it through LobbyHooks.HelpContent(mode) (SmalluiHooks).
    /// </summary>
    public sealed class ModeHelp : UiBox
    {
        /// <summary>One page: [picture, title, text] (pictures: DrawPicture).</summary>
        public readonly struct HelpPage
        {
            public readonly string Picture, Title, Text;

            public HelpPage(string picture, string title, string text)
            {
                Picture = picture;
                Title = title;
                Text = text;
            }
        }

        /// <summary>mode_help.gd PAGES: "Each mode's pages: [picture, title, text]" (lonewolf, then training).</summary>
        public static readonly ReadOnlyDictionary<string, ReadOnlyCollection<HelpPage>> PAGES =
            new ReadOnlyDictionary<string, ReadOnlyCollection<HelpPage>>(new Dictionary<string, ReadOnlyCollection<HelpPage>>(StringComparer.Ordinal)
            {
                ["lonewolf"] = Array.AsReadOnly(new[]
                {
                    new HelpPage("duel", "ONE ON ONE", "You against another player on CARGO CAGE. Knock them out and the round is yours; whoever takes 5 rounds first wins the match."),
                    new HelpPage("pick", "ONE GUN FOR BOTH", "Every 2 rounds one of you picks the gun you both fight with, taking turns. A gun picked rests for the next 4 rounds."),
                    new HelpPage("clock", "TWO STAGES, ONE FLOOD", "A round runs 20 s, then 90 s more (2 minutes in SQUAD) while the flood closes in. Stay on dry ground: in the water you lose HP, faster the longer you stay; at time-out the higher HP wins."),
                    new HelpPage("types", "SOLO, DUEL, DUO, SQUAD", "SOLO: a random player. DUEL: 1 VS 1 with the friend in your team. DUO and SQUAD: your team against real players. Pick one on the mode card's team icon."),
                }),
                ["training"] = Array.AsReadOnly(new[]
                {
                    new HelpPage("bot", "PRACTISE YOUR WAY", "Fight a bot at EASY, NORMAL or HARD, round by round as online; DUO and SQUAD put bot teammates beside you. TRAINING on the mode page: the dummy, nothing counted."),
                    new HelpPage("pick", "ONE GUN FOR BOTH", "Every 2 rounds one side picks the gun both fight with, taking turns. A gun picked rests for the next 4 rounds."),
                    new HelpPage("clock", "TWO STAGES, ONE FLOOD", "A round runs 20 s, then 90 s more (2 minutes in SQUAD) while the flood closes in. Stay on dry ground: in the water you lose HP, faster the longer you stay; at time-out the higher HP wins."),
                    new HelpPage("kit", "YOUR KIT", "Every round: the gun picked, the WREN 9 sidearm and your fists. SWITCH beside RELOAD goes from gun to sidearm and back; a tap on a slot of the weapon panel draws that one."),
                }),
            });

        /// <summary>"A swipe this far across the picture (px) turns the page."</summary>
        public const double SWIPE_PX = 60.0;
        public const float PIC_H = 300f;

        static readonly ReadOnlyCollection<HelpPage> NoPages = Array.AsReadOnly(new HelpPage[0]);

        readonly Canvas2D picture;
        readonly Label title, text;
        readonly UiBox dots;
        readonly UiButton prev, next;
        double pressX = double.NaN;

        /// <summary>"The mode whose pages these are".</summary>
        public string Mode { get; }

        /// <summary>"the page shown (0-based)".</summary>
        public int Page { get; private set; }

        public Canvas2D Picture => picture;
        public Label Title => title;
        public Label Text => text;
        public UiBox Dots => dots;
        public UiButton Prev => prev;
        public UiButton Next => next;

        /// <summary>mode_help.gd pages_of: "The mode's pages, [] for an unknown mode."</summary>
        public static ReadOnlyCollection<HelpPage> PagesOf(string m)
            => m != null && PAGES.TryGetValue(m, out var list) ? list : NoPages;

        /// <summary>mode_help.gd turned: "The page a turn by `step` (-1 back, +1 on) lands on: it stops at the first and
        /// the last."</summary>
        public static int Turned(int at, int step, int count) => Math.Min(Math.Max(at + step, 0), Math.Max(count - 1, 0));

        /// <summary>mode_help.gd swipe_step: "What a finished drag across the picture does: -1 (it went right: back), +1
        /// (left: on), 0."</summary>
        public static int SwipeStep(double dx)
        {
            if (dx <= -SWIPE_PX)
                return 1;
            if (dx >= SWIPE_PX)
                return -1;
            return 0;
        }

        /// <summary>mode_help.gd _init: an unknown mode shows LONE WOLF's pages.</summary>
        public ModeHelp(string m = "lonewolf") : base(true)
        {
            Mode = m != null && PAGES.ContainsKey(m) ? m : "lonewolf";
            name = "ModeHelp";
            Separation = 8;
            var row = new UiBox(false);
            row.Separation = 10;
            AddChild(row);
            prev = Arrow("HelpPrev", false);
            row.AddChild(prev);
            picture = new Canvas2D { name = "HelpPicture" };
            picture.style.position = StyleKeyword.Null;     // a Control in the row: not the canvas's full-parent place
            picture.style.left = StyleKeyword.Null;
            picture.style.top = StyleKeyword.Null;
            picture.style.right = StyleKeyword.Null;
            picture.style.bottom = StyleKeyword.Null;
            UiLayout.SetCustomMinimumSize(picture, new Vector2(760f, PIC_H));
            UiLayout.SetSizeFlagsHorizontal(picture, UiLayout.SIZE_EXPAND_FILL);
            picture.style.overflow = Overflow.Hidden;       // clip_contents
            UiLayout.SetMouseFilter(picture, UiLayout.MOUSE_FILTER_STOP);
            picture.Draw += ci => DrawPicture(ci, picture.Size, PagesOf(Mode)[Page].Picture);
            picture.RegisterCallback<PointerDownEvent>(OnPictureDown);
            picture.RegisterCallback<PointerUpEvent>(OnPictureUp);
            row.AddChild(picture);
            next = Arrow("HelpNext", true);
            row.AddChild(next);
            title = UiKit.Label("", 24, UiKit.TEXT, "heavy");
            title.name = "HelpTitle";
            title.style.unityTextAlign = TextAnchor.UpperCenter;     // HORIZONTAL_ALIGNMENT_CENTER
            AddChild(title);
            text = UiKit.Label("", 17, UiKit.TEXT, "semi");
            text.name = "HelpText";
            text.style.whiteSpace = WhiteSpace.Normal;              // autowrap_mode WORD_SMART
            text.style.unityTextAlign = TextAnchor.UpperCenter;
            UiLayout.SetCustomMinimumSize(text, new Vector2(820f, 50f));
            AddChild(text);
            dots = new UiBox(false) { name = "HelpDots", Alignment = AlignmentMode.Center };
            dots.Separation = 0;
            AddChild(dots);
            for (int i = 0; i < PagesOf(Mode).Count; i++)
            {
                int at = i;
                var d = new UiButton { name = "HelpDot_" + i.ToString(CultureInfo.InvariantCulture) };
                d.focusable = false;                                // focus_mode FOCUS_NONE
                d.CustomMinimumSize = new Vector2(44f, 32f);
                foreach (var st in DOT_STYLES)
                    d.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
                var paint = new ButtonCanvas();
                Action<ICanvas2D, Vector2> draw = (ci, size) => DrawDot(ci, size, at == Page);
                d.Draw += mgc => paint.Paint(d, mgc, draw);
                d.Pressed += () => ShowPage(at);
                dots.AddChild(d);
            }
            ShowPage(0);
        }

        static readonly string[] DOT_STYLES = { "normal", "hover", "pressed", "hover_pressed", "focus" };
        static readonly string[] ARROW_STYLES = { "normal", "hover", "pressed", "hover_pressed", "focus", "disabled" };

        /// <summary>mode_help.gd show_page: "Shows page `i` (kept in range): picture, title, text, the lit dot, the arrows
        /// dimmed at the ends."</summary>
        public void ShowPage(int i)
        {
            var list = PagesOf(Mode);
            Page = Math.Min(Math.Max(i, 0), list.Count - 1);
            title.text = string.Format(CultureInfo.InvariantCulture, "{0}   {1} / {2}", list[Page].Title, Page + 1, list.Count);
            text.text = list[Page].Text;
            prev.Disabled = Page == 0;
            next.Disabled = Page == list.Count - 1;
            picture.QueueRedraw();
            for (int d = 0; d < dots.childCount; d++)
                dots[d].MarkDirtyRepaint();
        }

        /// <summary>mode_help.gd turn: "One page on (+1) or back (-1)." (a click when it turns.)</summary>
        public void Turn(int step)
        {
            int to = Turned(Page, step, PagesOf(Mode).Count);
            if (to != Page)
            {
                UiKit.Play("ui_click", -6.0);
                ShowPage(to);
            }
        }

        // mode_help.gd _arrow: a bare arrow in a ring, either side of the picture (its redraws on hover and press are
        // UiButton's own: it repaints at each change of its draw mode)
        UiButton Arrow(string nodeName, bool right)
        {
            var b = new UiButton { name = nodeName };
            b.focusable = false;
            b.CustomMinimumSize = new Vector2(UiKit.TOUCH_MIN, PIC_H);
            foreach (var st in ARROW_STYLES)
                b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            var paint = new ButtonCanvas();
            Action<ICanvas2D, Vector2> draw = (ci, size) => DrawArrow(ci, size, right, b.Disabled, b.IsHovered() || b.IsPressed());
            b.Draw += mgc => paint.Paint(b, mgc, draw);
            b.Pressed += () => Turn(right ? 1 : -1);
            return b;
        }

        /// <summary>mode_help.gd _on_picture_input: "A swipe across the picture: a touch (or a real mouse; an emulated one
        /// from the touch is skipped) pressed and let go SWIPE_PX or more to the side." `x` in the picture's own
        /// pixels. (UI Toolkit hands a touch and a mouse alike as pointer events, and makes no mouse of a touch.)</summary>
        public void PictureInput(bool down, double x)
        {
            if (down)
            {
                pressX = x;
            }
            else if (!double.IsNaN(pressX))
            {
                int step = SwipeStep(x - pressX);
                pressX = double.NaN;
                if (step != 0)
                    Turn(step);
            }
        }

        void OnPictureDown(PointerDownEvent e)
        {
            if (e.button != 0)
                return;                         // MOUSE_BUTTON_LEFT (a touch is button 0)
            picture.CapturePointer(e.pointerId);    // (the release comes back here, as Godot's gui_input has it)
            PictureInput(true, e.localPosition.x);
        }

        void OnPictureUp(PointerUpEvent e)
        {
            if (e.button != 0)
                return;
            if (picture.HasPointerCapture(e.pointerId))
                picture.ReleasePointer(e.pointerId);
            PictureInput(false, e.localPosition.x);
        }

        // ------------------------------------------------------------------ the dots and the arrows

        /// <summary>A page dot's drawing (its button's draw): the shown page's a short accent bar, the others a faint
        /// round dot, in the middle of the button.</summary>
        public static void DrawDot(ICanvas2D ci, Vector2 size, bool lit)
        {
            Vector2 c = size * 0.5f;
            if (lit)
                ci.DrawRect(new Rect(c - new Vector2(11f, 4f), new Vector2(22f, 8f)), UiKit.ACCENT);
            else
                ci.DrawCircle(c, 4.5f, UiColor.WithAlpha(UiKit.LINE, 0.34f), true, -1f, true);
        }

        static readonly Vector2[] arrow3 = new Vector2[3];

        /// <summary>An arrow's drawing (its button's draw): a dark disc with a thin ring and the accent chevron; faint
        /// while disabled, full while hovered or pressed (`hot`).</summary>
        public static void DrawArrow(ICanvas2D ci, Vector2 size, bool right, bool disabled, bool hot)
        {
            Vector2 c = size * 0.5f;
            double a = disabled ? 0.18 : (hot ? 1.0 : 0.8);
            ci.DrawCircle(c, 24f, new Color(0f, 0f, 0f, (float)(0.55f * a)), true, -1f, true);
            ci.DrawCircle(c, 24f, UiColor.WithAlpha(UiKit.LINE, (float)(0.18f * a)), false, 1.5f, true);
            double s = right ? 1.0 : -1.0;
            arrow3[0] = c + V(-5 * s, -10);
            arrow3[1] = c + V(5 * s, 0);
            arrow3[2] = c + V(-5 * s, 10);
            ci.DrawPolyline(arrow3, UiColor.WithAlpha(UiKit.LINE, 0.34f * ((float)a)), 3.5f, true);
        }

        // ------------------------------------------------------------------ the pictures

        static Vector2 V(double x, double y) => new Vector2((float)x, (float)y);

        static readonly Vector2[] poly3 = new Vector2[3], poly4 = new Vector2[4], poly5 = new Vector2[5];
        static readonly string[] NUMBERS = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

        /// <summary>mode_help.gd _draw_picture: "Draws picture `kind` into `ci` (its whole rect): a dark plate with a
        /// hazard edge, then the diagram." `s` is the picture's size.</summary>
        public static void DrawPicture(ICanvas2D ci, Vector2 s, string kind)
        {
            double sx = s.x, sy = s.y;
            ci.DrawRect(new Rect(Vector2.zero, s), UiColor.WithAlpha(UiKit.INK, 0.96f));
            for (int i = 1; i < 12; i++)                // the arena floor's slab joints
                ci.DrawLine(V(sx * i / 12.0, 0), V(sx * i / 12.0, sy), UiColor.WithAlpha(UiKit.LINE, 0.09f), 1f);
            for (int i = 1; i < 5; i++)
                ci.DrawLine(V(0, sy * i / 5.0), V(sx, sy * i / 5.0), UiColor.WithAlpha(UiKit.LINE, 0.09f), 1f);
            HudQuestion.DrawHazard(ci, new Rect(0f, (float)(sy - 8), s.x, 8f), 8f);
            switch (kind)
            {
                case "duel": PicDuel(ci, s); break;
                case "pick": PicPick(ci, s); break;
                case "clock": PicClock(ci, s); break;
                case "types": PicTypes(ci, s); break;
                case "bot": PicBot(ci, s); break;
                case "kit": PicKit(ci, s); break;
            }
            ci.DrawRect(new Rect(new Vector2(0.5f, 0.5f), s - new Vector2(1f, 1f)), UiColor.WithAlpha(UiKit.LINE, 0.18f), false, 1f);
        }

        /// <summary>mode_help.gd _fighter: "A fighter seen from the front in our flat style: head, shoulders, body, legs;
        /// `face` -1 / +1 turns the gun arm to that side (0: none)."</summary>
        static void Fighter(ICanvas2D ci, Vector2 foot, double h, Color col, int face = 0)
        {
            double w = h * 0.36;
            Color dark = UiColor.Darkened(col, 0.45f);
            ci.DrawRect(new Rect(foot + V(-w * 0.38, -h * 0.4), V(w * 0.3, h * 0.4)), dark);
            ci.DrawRect(new Rect(foot + V(w * 0.08, -h * 0.4), V(w * 0.3, h * 0.4)), dark);
            poly4[0] = foot + V(-w * 0.5, -h * 0.78);
            poly4[1] = foot + V(w * 0.5, -h * 0.78);
            poly4[2] = foot + V(w * 0.4, -h * 0.38);
            poly4[3] = foot + V(-w * 0.4, -h * 0.38);
            ci.DrawColoredPolygon(poly4, col);
            ci.DrawCircle(foot + V(0, -h * 0.88), (float)(h * 0.11), UiColor.Lightened(col, 0.15f), true, -1f, true);
            if (face != 0)
            {
                Vector2 sh = foot + V(w * 0.4 * face, -h * 0.7);
                ci.DrawLine(sh, sh + V(w * 0.75 * face, h * 0.06), dark, (float)(h * 0.07));
                ci.DrawLine(sh + V(w * 0.5 * face, h * 0.02), sh + V(w * 1.15 * face, h * 0.02), UiKit.INK, (float)(h * 0.06));
            }
        }

        static readonly string FIRST_TO = GStr.Format("FIRST TO %d", (long)GameState.ROUNDS_TO_WIN);

        // mode_help.gd _pic_duel, with the match's own score strip in place of his two boxes (Tools/ported_from/look.txt)
        static void PicDuel(ICanvas2D ci, Vector2 s)
        {
            double sx = s.x, sy = s.y;
            double g = sy * 0.88;
            Fighter(ci, V(sx * 0.3, g), sy * 0.56, UiKit.OURS, 1);
            Fighter(ci, V(sx * 0.7, g), sy * 0.56, UiKit.THEIRS, -1);
            HudDraw.Text(ci, "VS", V(sx * 0.5, g - sy * 0.3), (int)(sy * 0.14), UiKit.TEXT, 1, 4, "heavy");
            // The score strip: 3 rounds to 4, first to 5.
            HudDraw.StripPicture(ci, new Rect(V(sx * 0.5 - 180.0, sy * 0.05), new Vector2(360f, 52f)), "1:05", 3, 4, GameState.ROUNDS_TO_WIN);
            HudDraw.Text(ci, FIRST_TO, V(sx * 0.5, sy * 0.05 + 70.0), 16, UiKit.TEXT, 1, 2, "bold");
            HudDraw.Text(ci, "YOU", V(sx * 0.3, g + 0.0 - sy * 0.62), 16, UiColor.Lightened(UiKit.OURS, 0.3f), 1, 2, "heavy");
            HudDraw.Text(ci, "THEM", V(sx * 0.7, g - sy * 0.62), 16, UiColor.Lightened(UiKit.THEIRS, 0.2f), 1, 2, "heavy");
        }

        static readonly string[] PICK_GUNS = { "ar", "smg", "sg", "sniper" };

        // mode_help.gd _pic_pick's place, with the gun pick as it is in the match (Unity: HudPanels.DrawCard): the guns with their
        // names, the chosen one in teal with its tick, a resting one dim with its word.
        static void PicPick(ICanvas2D ci, Vector2 s)
        {
            double sx = s.x, sy = s.y;
            double cw = sx * 0.15;
            double ch = sy * 0.5, foot = ch * 0.24;
            for (int i = 0; i < PICK_GUNS.Length; i++)
            {
                var r = new Rect(V(sx * 0.08 + i * (cw + 12), sy * 0.18), V(cw, ch));
                bool resting = i == 2, picked = i == 1;
                HudDraw.CutPlate(ci, r, 10.0, resting ? UiKit.INK : UiKit.CARD);
                if (picked)
                {
                    HudDraw.CutPlate(ci, r, 10.0, UiColor.WithAlpha(UiKit.LINE, 0.34f));
                    ci.DrawRect(new Rect(r.x, (float)(r.yMax - foot), r.width, (float)foot), UiColor.WithAlpha(UiKit.LINE, 0.34f));
                }
                GunsPage.Picture(ci, PICK_GUNS[i], new Rect(r.x + 6f, r.y + 8f, r.width - 12f, (float)(ch - foot - 14.0)), resting ? 0.28f : 1f);
                HudDraw.Text(ci, Weapons.DefOrDefault(PICK_GUNS[i]).Name, new Vector2(r.center.x, (float)(r.yMax - foot * 0.5)), 17,
                    picked ? UiKit.INK : resting ? UiKit.TEXT_DIM : UiKit.TEXT, 1, 0, "bold");
                if (resting)
                    HudDraw.Text(ci, "RESTING", new Vector2(r.center.x, (float)(r.y + (ch - foot) * 0.5)), 17, UiKit.TEXT, 1, 0, "bold");
                if (!picked)
                    continue;
                HudDraw.CutEdge(ci, r, 10.0, UiKit.ACCENT_LINE, 3.0);
                var tick = new Vector2(r.x + 16f, r.y + 16f);
                HudDraw.Disk(ci, tick, 10.0, UiKit.ACCENT_LINE);
                HudDraw.Icon(ci, HudDraw.Tex("v_tick"), tick, new Vector2(13f, 13f), UiKit.INK);
            }
            // The pick goes to both fighters: the gun over the two of them.
            Vector2 from = V(sx * 0.08 + (cw + 12) + cw * 0.5, sy * 0.18 + ch);
            Fighter(ci, V(sx * 0.84, sy * 0.9), sy * 0.4, UiKit.OURS);
            Fighter(ci, V(sx * 0.94, sy * 0.9), sy * 0.4, UiKit.THEIRS);
            Vector2 gun = V(sx * 0.89, sy * 0.3);
            double lane = sx * 0.77;
            double bottom = from.y + 22.0;
            poly5[0] = from + new Vector2(0f, 6f);
            poly5[1] = V(from.x, bottom);
            poly5[2] = V(lane, bottom);
            poly5[3] = V(lane, gun.y);
            poly5[4] = V(gun.x - 44.0, gun.y);
            ci.DrawPolyline(poly5, UiColor.WithAlpha(UiKit.LINE, 0.34f), 3f, true);
            poly3[0] = V(gun.x - 36.0, gun.y);
            poly3[1] = V(gun.x - 46.0, gun.y - 7.0);
            poly3[2] = V(gun.x - 46.0, gun.y + 7.0);
            ci.DrawColoredPolygon(poly3, UiColor.WithAlpha(UiKit.LINE, 0.34f));
            GunsPage.Picture(ci, PICK_GUNS[1], new Rect(gun - new Vector2(36f, 23f), new Vector2(72f, 46f)), 1f);
            HudDraw.Text(ci, "BOTH", gun + new Vector2(0f, 28f), 15, UiKit.TEXT, 1, 2, "heavy");
        }

        static readonly Rect[] HALL_BLOCKS =
        {
            new Rect(0.1f, 0.18f, 0.18f, 0.1f), new Rect(0.62f, 0.7f, 0.2f, 0.1f), new Rect(0.45f, 0.3f, 0.06f, 0.32f),
            new Rect(0.2f, 0.66f, 0.12f, 0.12f),
        };

        // mode_help.gd _pic_clock
        static void PicClock(ICanvas2D ci, Vector2 s)
        {
            double sx = s.x, sy = s.y;
            // The top clock: stage 1 then stage 2.
            Vector2 c1 = V(sx * 0.16, sy * 0.3);
            Vector2 c2 = V(sx * 0.16, sy * 0.68);
            ClockPair(ci, c1, "00:20", "STAGE 1", Color.white);
            ClockPair(ci, c2, "01:30", "STAGE 2", Color.white);
            ci.DrawLine(c1 + new Vector2(0f, 30f), c2 + new Vector2(0f, -58f), UiColor.WithAlpha(UiKit.LINE, 0.34f), 3f);
            poly3[0] = c2 + new Vector2(0f, -50f);
            poly3[1] = c2 + new Vector2(-7f, -62f);
            poly3[2] = c2 + new Vector2(7f, -62f);
            ci.DrawColoredPolygon(poly3, UiColor.WithAlpha(UiKit.LINE, 0.34f));
            // The hall from above and the closing zone: outside tinted, the circle shrinking to its last spot.
            var hall = new Rect(V(sx * 0.36, sy * 0.1), V(sx * 0.56, sy * 0.76));
            ci.DrawRect(hall, UiColor.WithAlpha(UiKit.GLASS, 0.88f));
            Vector2 zc = hall.center + V(hall.size.x * 0.08, -hall.size.y * 0.06);
            double zr = hall.size.y * 0.42;
            ci.DrawCircle(zc, (float)zr, UiKit.INK, true, -1f, true);
            foreach (var blk in HALL_BLOCKS)
                ci.DrawRect(new Rect(hall.position + Vector2.Scale(blk.position, hall.size), Vector2.Scale(blk.size, hall.size)),
                    UiColor.WithAlpha(UiKit.LINE, 0.2f));
            ci.DrawArc(zc, (float)zr, 0f, (float)GMath.TAU, 72, Color.white, 2f, true);
            ci.DrawArc(zc, (float)(zr * 0.55), 0f, (float)GMath.TAU, 56, UiColor.WithAlpha(UiKit.LINE, 0.34f), 1.5f, true);
            ci.DrawArc(zc, (float)(zr * 0.18), 0f, (float)GMath.TAU, 32, UiColor.WithAlpha(UiKit.LINE, 0.18f), 1.5f, true);
            for (int a = 0; a < 6; a++)
            {
                float ang = (float)(GMath.TAU * a / 6.0 + 0.3);     // Vector2.from_angle (a real_t angle)
                var d = new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang));
                Vector2 p0 = zc + d * (float)zr * 0.94f;
                Vector2 p1 = zc + d * (float)zr * 0.66f;
                ci.DrawLine(p0, p1, UiColor.WithAlpha(UiKit.LINE, 0.34f), 2.5f);
                var o = new Vector2(d.y, -d.x);                     // d.orthogonal()
                poly3[0] = p1 - d * 6f;
                poly3[1] = p1 + o * 5f + d * 3f;
                poly3[2] = p1 - o * 5f + d * 3f;
                ci.DrawColoredPolygon(poly3, UiColor.WithAlpha(UiKit.LINE, 0.34f));
            }
            ci.DrawRect(hall, UiColor.WithAlpha(UiKit.LINE, 0.55f), false, 1.5f);
            HudDraw.Text(ci, "OUTSIDE: HP DRAINS", hall.position + V(10, hall.size.y - 18.0), 14, UiKit.BAD, 0, 2, "bold");
        }

        static void ClockPair(ICanvas2D ci, Vector2 c, string time, string stage, Color col)
        {
            ci.DrawRect(new Rect(c - new Vector2(78f, 26f), new Vector2(156f, 52f)), UiColor.WithAlpha(UiKit.GLASS, 0.62f));
            HudDraw.Text(ci, time, c, 34, col, 1, 2, "number");
            HudDraw.Text(ci, stage, c + new Vector2(0f, -40f), 14, UiKit.TEXT_DIM, 1, 0, "bold");
        }

        /// <summary>_pic_types' tiles: [team type, word, what it plays].</summary>
        static readonly string[,] TYPES =
        {
            { "solo", "SOLO", "1 VS 1  ·  RANDOM" }, { "duel", "DUEL", "1 VS 1  ·  FRIEND" }, { "duo", "DUO", "2 VS 2" },
            { "squad", "SQUAD", "4 VS 4" },
        };
        static readonly string[] TYPE_ICONS = TypeIcons();

        static string[] TypeIcons()
        {
            var names = new string[TYPES.GetLength(0)];
            for (int i = 0; i < names.Length; i++)
                names[i] = "v_team_" + TYPES[i, 0];
            return names;
        }

        /// <summary>mode_help.gd _pic_types: "LONE WOLF's team types as the mode card's TEAM box shows them: a square tile
        /// each, our figure icon over the word and what it plays; DUEL framed yellow (the friend in the group)."</summary>
        static void PicTypes(ICanvas2D ci, Vector2 s)
        {
            double sx = s.x, sy = s.y;
            double side = Math.Min(sy * 0.62, sx * 0.19);
            double gap = side * 0.12;
            double x0 = (sx - side * 4.0 - gap * 3.0) * 0.5;
            double y0 = sy * 0.12;
            for (int i = 0; i < TYPE_ICONS.Length; i++)
            {
                var r = new Rect(V(x0 + i * (side + gap), y0), V(side, side));
                bool lit = i == 1;
                ci.DrawRect(r, UiColor.WithAlpha(UiKit.GLASS, 0.88f));
                ci.DrawRect(lit ? Grow(r, -1.5f) : r, lit ? UiKit.ACCENT : UiColor.WithAlpha(UiKit.LINE, 0.18f), false, lit ? 3f : 1f);
                HudDraw.Icon(ci, HudDraw.Tex(TYPE_ICONS[i]), r.position + V(side * 0.5, side * 0.4), V(side, side) * 0.52f, Color.white);
                HudDraw.Text(ci, TYPES[i, 1], r.position + V(side * 0.5, side * 0.82), 20, UiKit.TEXT, 1, 0, "heavy");
                HudDraw.Text(ci, TYPES[i, 2], r.center + V(0, side * 0.5 + 18), 14, lit ? UiKit.TEXT : UiKit.TEXT_DIM, 1, 2, "bold");
            }
        }

        /// <summary>Rect2.grow: each edge moved out by `by` (in by a negative one).</summary>
        static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);

        static readonly string[] LEVELS = { "EASY", "NORMAL", "HARD" };

        // mode_help.gd _pic_bot
        static void PicBot(ICanvas2D ci, Vector2 s)
        {
            double sx = s.x, sy = s.y;
            double g = sy * 0.86;
            Fighter(ci, V(sx * 0.18, g), sy * 0.56, UiKit.OURS, 1);
            Fighter(ci, V(sx * 0.48, g), sy * 0.56, UiColor.WithAlpha(UiKit.LINE, 0.62f), -1);
            HudDraw.Text(ci, "BOT", V(sx * 0.48, g - sy * 0.59), 16, Color.white, 1, 2, "heavy");
            for (int i = 0; i < 3; i++)
            {
                var r = new Rect(V(sx * 0.3 + i * 92.0, sy * 0.08), new Vector2(84f, 34f));
                ci.DrawRect(r, i == 1 ? UiKit.ACCENT : UiColor.WithAlpha(UiKit.GLASS, 0.62f));
                HudDraw.Text(ci, LEVELS[i], r.center, 14, i == 1 ? UiKit.TEXT : Color.white, 1, 0, "bold");
            }
            // The target dummy: a post with rings, and an aim reticle on it.
            Vector2 d = V(sx * 0.8, g);
            ci.DrawRect(new Rect(d + V(-5, -sy * 0.5), V(10, sy * 0.5)), UiColor.WithAlpha(UiKit.LINE, 0.42f));
            Vector2 tc = d + V(0, -sy * 0.5);
            for (int k = 0; k < 3; k++)
                ci.DrawCircle(tc, (float)(40.0 - k * 13.0), k % 2 == 0 ? Color.white : UiKit.THEIRS, true, -1f, true);
            HudDraw.Ring(ci, tc, 52.0, UiColor.WithAlpha(UiKit.LINE, 0.8f), 2.0);
            ci.DrawLine(tc + new Vector2(-64f, 0f), tc + new Vector2(-44f, 0f), Color.white, 2f);
            ci.DrawLine(tc + new Vector2(44f, 0f), tc + new Vector2(64f, 0f), Color.white, 2f);
            HudDraw.Text(ci, "DUMMY", tc + new Vector2(0f, -68f), 16, UiKit.TEXT, 1, 2, "heavy");
            HudDraw.Text(ci, "OR", V(sx * 0.64, sy * 0.5), 20, UiKit.TEXT_DIM, 1, 2, "heavy");
        }

        /// <summary>_pic_kit's slots: [icon, caption, rounds] in the panel's order.</summary>
        static readonly string[,] SLOTS = { { "weapon_ar", "GUN", "30" }, { "weapon_sidearm", "WREN 9", "12" }, { "v_fist", "FISTS", "" } };

        // mode_help.gd _pic_kit
        static void PicKit(ICanvas2D ci, Vector2 s)
        {
            double sx = s.x, sy = s.y;
            // The weapon panel's three slots, the one in hand lit; the arrows are SWITCH's way: from the gun to the sidearm and back.
            double sw = sy * 0.34;
            double y = sy * 0.2;
            for (int i = 0; i < 3; i++)
            {
                var r = new Rect(V(sx * 0.1 + i * (sw + 40), y), V(sw, sw));
                ci.DrawRect(r, UiColor.WithAlpha(HudDraw.SLOT_BG, 0.88f));
                ci.DrawRect(r, i == 1 ? HudDraw.GOLD : UiColor.WithAlpha(UiKit.LINE, 0.18f), false, i == 1 ? 3f : 1f);
                HudDraw.Icon(ci, HudDraw.Tex(SLOTS[i, 0]), r.center - V(0, sw * 0.08), r.size * 0.7f, Color.white);
                HudDraw.Text(ci, SLOTS[i, 1], r.center + V(0, sw * 0.62), 15, Color.white, 1, 2, "bold");
                if (SLOTS[i, 2].Length > 0)
                    HudDraw.Text(ci, SLOTS[i, 2], r.center + V(0, sw * 0.36), 14, UiKit.TEXT, 1, 2, "number");
                if (i < 1)
                {
                    Vector2 a = V(r.xMax + 6.0, r.center.y);
                    ci.DrawLine(a, a + new Vector2(26f, 0f), UiColor.WithAlpha(UiKit.LINE, 0.34f), 3f);
                    poly3[0] = a + new Vector2(32f, 0f);
                    poly3[1] = a + new Vector2(24f, -6f);
                    poly3[2] = a + new Vector2(24f, 6f);
                    ci.DrawColoredPolygon(poly3, UiColor.WithAlpha(UiKit.LINE, 0.34f));
                }
            }
            // Back to the gun, and the SWITCH button with its cycle.
            Vector2 l = V(sx * 0.1 + sw * 0.5, y + sw + 44);
            Vector2 rr = V(sx * 0.1 + sw + 40 + sw * 0.5, y + sw + 44);
            poly4[0] = rr + new Vector2(0f, -6f);
            poly4[1] = rr + new Vector2(0f, 14f);
            poly4[2] = l + new Vector2(0f, 14f);
            poly4[3] = l + new Vector2(0f, -2f);
            ci.DrawPolyline(poly4, UiColor.WithAlpha(UiKit.LINE, 0.34f), 2.5f, true);
            poly3[0] = l + new Vector2(0f, -8f);
            poly3[1] = l + new Vector2(-6f, 2f);
            poly3[2] = l + new Vector2(6f, 2f);
            ci.DrawColoredPolygon(poly3, UiColor.WithAlpha(UiKit.LINE, 0.34f));
            Vector2 bc = V(sx * 0.84, sy * 0.42);
            HudDraw.Button(ci, bc, sy * 0.17, HudDraw.Tex("weapon_sidearm"), 1.0, false, false, true, 0.8);   // (SWITCH shows the one it goes to)
            HudDraw.Text(ci, "SWITCH", bc + V(0, sy * 0.26), 18, Color.white, 1, 3, "heavy");
        }
    }

    /// <summary>A Godot Button's own drawing (its draw signal: draw_circle, draw_polyline, ...) in Godot's geometry: the
    /// drawing runs on a GeometryCanvas and its meshes go into the button's MeshGenerationContext, over its StyleBox
    /// (UiButton.Draw). No text (the help's dots and arrows draw none). Nothing is allocated once its buffers grew.</summary>
    sealed class ButtonCanvas
    {
        readonly GeometryCanvas canvas = new GeometryCanvas();

        public CanvasGeometry Geometry => canvas.Geometry;

        public void Paint(UiButton b, MeshGenerationContext mgc, Action<ICanvas2D, Vector2> draw)
        {
            float ppp = b.panel != null && b.scaledPixelsPerPoint > 0f ? b.scaledPixelsPerPoint : 1f;
            Vector2 size = b.Size;
            if (float.IsNaN(size.x) || float.IsNaN(size.y))
                return;
            canvas.Size = size;
            canvas.HairlineWidth = 1f / ppp;
            canvas.Clear();
            draw(canvas, size);
            canvas.ResetTransform();
            var g = canvas.Geometry;
            for (int i = 0; i < g.Commands.Count; i++)
            {
                var c = g.Commands[i];
                if (c.Kind != CanvasCommandKind.Mesh || c.IndexCount == 0)
                    continue;
                var w = mgc.Allocate(c.VertexCount, c.IndexCount, c.Texture);
                if (w.vertexCount == 0)
                    continue;       // UI Toolkit ran out of memory for it
                for (int v = c.VertexStart, end = c.VertexStart + c.VertexCount; v < end; v++)
                    w.SetNextVertex(Canvas2D.ToVertex(g.Positions[v], g.Colors[v], g.Uvs[v]));
                for (int k = c.IndexStart, end = c.IndexStart + c.IndexCount; k < end; k++)
                    w.SetNextIndex(g.Indices[k]);
            }
        }
    }
}
