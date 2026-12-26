// Social lane: the small parts the social screens share, as Godot's ui.gd, lobby.gd, lobby_friends.gd, lobby_profile.gd
// and lobby_net.gd make them: a top tab, a yellow link, an empty list's look, the search and pencil buttons, the text
// field, a player's list row (picture, name on their banner, status, fixed columns), the CHAT button, the unread
// badge, another player's CAREER block and the lobby's notices at the top (toasts). Kept here, not in UiKit, so the
// kit stays the ui lane's.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The social screens' shared parts.</summary>
    public static class SocialKit
    {
        static readonly PolyCanvas canvas = new PolyCanvas();     // the draw callbacks' scratch (one thread)
        static readonly UiMesh labelBoxMesh = new UiMesh();       // LabelBox's repaint scratch (one thread)
        static readonly string[] BR = { "br" };

        /// <summary>Label.add_theme_stylebox_override("normal", box) for any StyleBox (UiKit.SetLabelStyle takes square,
        /// borderless boxes only): the box drawn under the text (Godot's order: the style box, then the text), its
        /// content margins the text's padding.</summary>
        public static void LabelBox(Label l, StyleBox box)
        {
            UiKit.SetPadding(l, box);
            l.style.backgroundColor = Color.clear;
            var text = l.generateVisualContent;
            l.generateVisualContent = mgc =>
            {
                Vector2 size = l.layout.size;
                if (box == null || !(size.x > 0f) || !(size.y > 0f))
                    return;
                box.Draw(labelBoxMesh, new Rect(Vector2.zero, size));
                labelBoxMesh.Paint(mgc);
            };
            if (text != null)
                l.generateVisualContent += text;
        }

        /// <summary>ui.gd top_tab: a tab along the top of a panel: the open one a cream plate with the house cut and dark text, the
        /// wave down its right edge; the others plain caps.</summary>
        public static UiButton TopTab(string text, bool on, int size = 22, Vector2? minSize = null)
        {
            var b = new UiButton { text = text, focusable = false };
            b.CustomMinimumSize = minSize ?? new Vector2(150f, 56f);
            b.AddThemeFontOverride("heavy");
            b.AddThemeFontSizeOverride(size);
            var st = UiKit.Chamfer(on ? UiKit.LIGHT : Color.clear, 8, 0, Color.clear, 12f);
            var hv = (StyleBoxFlat)st.Duplicate();
            if (!on)
                hv.BgColor = UiColor.WithAlpha(UiKit.LINE, 0.08f);
            var held = (StyleBoxFlat)st.Duplicate();
            held.BgColor = on ? UiColor.Darkened(UiKit.LIGHT, 0.16f) : UiColor.WithAlpha(UiKit.CARD, UiKit.TAB_HELD);
            b.AddThemeStyleboxOverride("normal", st);
            foreach (string s in new[] { "pressed", "hover_pressed" })
                b.AddThemeStyleboxOverride(s, held);
            b.AddThemeStyleboxOverride("hover", hv);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            Color fg = on ? UiKit.TEXT : UiKit.TEXT_DIM;
            foreach (string c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(c, fg);
            if (on)
            {
                b.Draw += mgc =>
                {
                    UiKit.DrawHazard(canvas, new Rect(b.Size.x - 8f, 0f, 8f, b.Size.y), 4f, UiColor.WithAlpha(UiKit.GLASS, 0.88f), UiKit.ACCENT);
                    canvas.Paint(mgc);
                };
            }
            b.Pressed += () => UiKit.Play("ui_select", -6.0);
            return b;
        }

        /// <summary>ui.gd link_button: a yellow underlined link ending in " &gt;&gt;" on a 56 px touch strip.</summary>
        public static UiButton LinkButton(string text, int size = 20)
        {
            var b = new UiButton { text = text + " >>", focusable = false };
            b.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(size);
            foreach (string s in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(s, new StyleBoxEmpty());
            foreach (string c in new[] { "font_color", "font_hover_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(c, UiKit.TEXT);
            b.AddThemeColorOverride("font_pressed_color", UiColor.Lightened(UiKit.TEXT, 0.3f));
            b.Draw += mgc =>
            {
                float w = UiKit.StringWidth("bold", b.text, size);
                float x0 = (b.Size.x - w) * 0.5f;
                float y = b.Size.y * 0.5f + size * 0.62f;
                canvas.DrawLine(new Vector2(x0, y), new Vector2(x0 + w, y), UiKit.TEXT, 1.5f);
                canvas.Paint(mgc);
            };
            b.Pressed += () => UiKit.Play("ui_click", -4.0);
            return b;
        }

        /// <summary>ui.gd empty_state: an empty list's look: a small block of hatched stripes, the grey caps line under
        /// it and, with `linkText`, a yellow link (its button is the box's meta "link").</summary>
        public static UiBox EmptyState(string text, string linkText = "")
        {
            var v = new UiBox(true) { name = "EmptyState", Alignment = UiBox.AlignmentMode.Center };
            v.Separation = 10;
            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(mark, new Vector2(0f, 54f));
            mark.generateVisualContent += mgc =>
            {
                var r = new Rect(mark.layout.width * 0.5f - 34f, 4f, 68f, 46f);
                UiKit.DrawHazard(canvas, r, 6f, UiColor.WithAlpha(UiKit.LINE, 0.16f), UiColor.WithAlpha(UiKit.LINE, 0.04f));
                canvas.DrawRect(r, UiColor.WithAlpha(UiKit.LINE, 0.18f), false, 1.5f);
                canvas.Paint(mgc);
            };
            v.AddChild(mark);
            var l = UiKit.Label(text, 20, UiKit.TEXT_DIM, "bold");
            l.name = "EmptyText";
            l.style.unityTextAlign = TextAnchor.UpperCenter;
            l.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(l);
            if (!string.IsNullOrEmpty(linkText))
            {
                var b = LinkButton(linkText);
                b.name = "EmptyLink";
                UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_SHRINK_CENTER);
                v.AddChild(b);
                UiLayout.SetMeta(v, "link", b);
            }
            return v;
        }

        /// <summary>ui.gd search_button: a white square with a dark magnifier.</summary>
        public static UiButton SearchButton(float size = 52f)
        {
            var b = new UiButton { focusable = false };
            b.CustomMinimumSize = new Vector2(size, size);
            b.AddThemeStyleboxOverride("normal", UiKit.Box(new Color(0.92f, 0.92f, 0.92f), 0, 0, null, 0f));
            b.AddThemeStyleboxOverride("hover", UiKit.Box(Color.white, 0, 0, null, 0f));
            b.AddThemeStyleboxOverride("pressed", UiKit.Box(UiKit.ACCENT, 0, 0, null, 0f));
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.Draw += mgc =>
            {
                Vector2 c = b.Size * 0.5f - new Vector2(3f, 3f);
                float r = b.Size.y * 0.2f;
                var ring = new Vector2[29];
                for (int i = 0; i <= 28; i++)
                {
                    float a = Mathf.PI * 2f * i / 28f;
                    ring[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                }
                canvas.DrawPolyline(ring, UiKit.TEXT, 3f, true);
                Vector2 d = new Vector2(1f, 1f).normalized;
                canvas.DrawLine(c + d * (r + 1f), c + d * (r + b.Size.y * 0.2f), UiKit.TEXT, 4f, true);
                canvas.Paint(mgc);
            };
            b.Pressed += () => UiKit.Play("ui_click", -4.0);
            return b;
        }

        /// <summary>lobby.gd _pencil_button: EDIT as a pencil on a small plate (56 px touch area).</summary>
        public static UiButton PencilButton(Vector2? plate = null)
        {
            Vector2 pl = plate ?? new Vector2(56f, 56f);
            var b = new UiButton { focusable = false };
            b.CustomMinimumSize = new Vector2(56f, 56f);
            foreach (string s in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(s, new StyleBoxEmpty());
            b.Draw += mgc =>
            {
                var mode = b.GetDrawMode();
                bool down = mode == UiButton.DrawMode.Pressed || mode == UiButton.DrawMode.HoverPressed;
                Color fill = down ? UiColor.WithAlpha(UiKit.ACCENT, 0.4f) : mode == UiButton.DrawMode.Hover ? UiColor.WithAlpha(UiKit.LINE, 0.16f) : UiColor.WithAlpha(UiKit.LINE, 0.08f);
                Color edge = down ? UiKit.ACCENT : mode == UiButton.DrawMode.Hover ? UiColor.WithAlpha(UiKit.LINE, 0.34f) : UiColor.WithAlpha(UiKit.LINE, 0.2f);
                Vector2 ps = Vector2.Min(pl, b.Size);
                var r = new Rect(new Vector2((float)GMath.Roundf((b.Size.x - ps.x) * 0.5f), (float)GMath.Roundf((b.Size.y - ps.y) * 0.5f)), ps);
                var pts = UiKit.ChamferPoints(r, 4f, BR);
                canvas.DrawColoredPolygon(pts, fill);
                var loop = new Vector2[pts.Length + 1];
                Array.Copy(pts, loop, pts.Length);
                loop[pts.Length] = pts[0];
                canvas.DrawPolyline(loop, edge, 1f);
                Vector2 c = b.Size * 0.5f;
                Vector2 d = new Vector2(1f, -1f).normalized;
                Vector2 n = new Vector2(1f, 1f).normalized;
                const float k = 1.25f;
                Vector2 a = c - d * 7f * k;
                Vector2 e = c + d * 6f * k;
                canvas.DrawColoredPolygon(new[] { a + n * 2.2f * k, e + n * 2.2f * k, e - n * 2.2f * k, a - n * 2.2f * k }, UiKit.TEXT);
                canvas.DrawColoredPolygon(new[] { a + n * 2.2f * k, a - n * 2.2f * k, a - d * 4f * k }, UiKit.TEXT);
                canvas.Paint(mgc);
            };
            b.Pressed += () => UiKit.Play("ui_click", -4.0);
            return b;
        }

        /// <summary>lobby_friends.gd _text_field: a text field (bold 24, the dark chamfered box, yellow when focused); `digitsOnly`: for a
        /// number (DigitsOnly).</summary>
        public static UiLineEdit TextField(string placeholder, int maxLen, int fontSize = 24, bool digitsOnly = false)
        {
            var le = new UiLineEdit { PlaceholderText = placeholder, MaxLength = maxLen };
            UiLayout.SetSizeFlagsHorizontal(le, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetCustomMinimumSize(le, new Vector2(150f, 56f));
            le.AddThemeFontOverride("bold");
            le.AddThemeFontSizeOverride(fontSize);
            le.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 14f, BR));
            le.AddThemeStyleboxOverride("focus", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 2, UiKit.TEXT, 14f, BR));
            le.AddThemeColorOverride("font_color", UiKit.TEXT);
            le.AddThemeColorOverride("caret_color", UiKit.TEXT);
            return digitsOnly ? DigitsOnly(le) : le;
        }

        /// <summary>_text_field's digits_only (a room's ID, a password): the phone's number keyboard, and of what is typed or pasted only
        /// 0-9 stays; `changed` hears what stayed.</summary>
        public static UiLineEdit DigitsOnly(UiLineEdit le, Action<string> changed = null)
        {
            le.keyboardType = TouchScreenKeyboardType.NumberPad;
            le.TextChanged += t =>
            {
                string d = RoomTexts.Digits(t);
                if (d != t)
                {
                    le.Text = d;
                    le.CaretColumn = d.Length;
                }
                changed?.Invoke(d);
            };
            return le;
        }

        // ---------------------------------------------------------------- a player's row

        /// <summary>The art of a profile picture (Login.avatar_texture; anything unknown is the emblem's).</summary>
        public static Sprite AvatarArt(string avatar, GameState game)
        {
            return Login.AvatarTexture(GameState.ShownAvatar(game != null ? avatar : null));
        }

        /// <summary>The art of a name card (Login.banner_texture; the first banner's for an unknown one).</summary>
        public static Sprite BannerArt(string id) => Login.BannerTexture(id ?? "") ?? Login.BannerTexture(GameState.BANNERS[0]);

        /// <summary>LobbyProfile.draw_avatar into a square of `r`.</summary>
        public static void DrawAvatar(PolyCanvas ci, Sprite art, Rect r)
        {
            if (art != null)
                ci.DrawTextureRectRegion(art.texture, r, Login.UvOf(art, new Rect(Vector2.zero, art.rect.size)), Color.white);
        }

        /// <summary>LobbyFriends.plain_row: a list row in the reference look: a dark translucent plate with a cut corner,
        /// the player's picture (from their card) in a white-edged square at its left; the caller adds the rest.</summary>
        public static UiBox PlainRow(string id, ISocialLink link, GameState game)
        {
            var row = new UiBox(false);
            row.Separation = 12;
            UiLayout.SetCustomMinimumSize(row, new Vector2(0f, 64f));
            row.generateVisualContent += mgc =>
            {
                Vector2 s = row.layout.size;
                canvas.DrawColoredPolygon(UiKit.ChamferPoints(new Rect(Vector2.zero, s), 10f, BR), UiKit.ROW);
                canvas.DrawRect(new Rect(0f, s.y - 1f, s.x - 10f, 1f), UiColor.WithAlpha(UiKit.LINE, 0.04f));
                canvas.Paint(mgc);
            };
            GDict card = link?.Directory.Get(id) as GDict;
            string avatar = GV.Str(card != null ? card.Get("avatar", GameState.DEFAULT_PROFILE["avatar"]) : GameState.DEFAULT_PROFILE["avatar"]);
            Sprite art = AvatarArt(avatar, game);
            long level = card != null ? SocialTexts.Num(card.Get("level", 0L), 0) : 0L;
            var av = new VisualElement { name = "RowAvatar", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(av, new Vector2(60f, 64f));
            av.generateVisualContent += mgc =>
            {
                var r = new Rect(6f, 5f, 54f, 54f);
                if (LevelFrame.Has(level))
                {
                    var room = new Rect(2f, 1f, 62f, 62f);
                    DrawAvatar(canvas, art, LevelFrame.Opening(room));
                    LevelFrame.Draw(canvas, level, room);
                    canvas.Paint(mgc);
                    return;
                }
                canvas.DrawRect(r, UiKit.INK);
                DrawAvatar(canvas, art, new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f));
                canvas.DrawRect(r, UiColor.WithAlpha(UiKit.TEXT, 0.85f), false, 2f);
                canvas.Paint(mgc);
            };
            UiLayout.SetMeta(av, "avatar", avatar);
            row.AddChild(av);
            return row;
        }

        /// <summary>LobbyProfile.player_button: a player's name in a list as a flat button (Player_&lt;code&gt;) over a faint
        /// plate with a "&gt;" at its end; the caller adds what a tap does (it opens the player card).</summary>
        public static UiButton PlayerButton(string id, string text)
        {
            var b = new UiButton { text = text, focusable = false, name = "Player_" + SocialTexts.FriendCode(id) };
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.CustomMinimumSize = new Vector2(0f, 56f);
            b.ClipText = true;
            b.style.unityTextAlign = TextAnchor.MiddleLeft;
            b.style.textOverflow = TextOverflow.Ellipsis;
            b.AddThemeFontOverride("heavy");
            b.AddThemeFontSizeOverride(24);
            foreach (string c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(c, UiKit.TEXT);
            var normal = UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.04f), 6, 0, null, 14f, BR);
            normal.ContentMarginRight = 40f;
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = UiColor.WithAlpha(UiKit.LINE, 0.13f);
            var down = (StyleBoxFlat)normal.Duplicate();
            down.BgColor = UiColor.WithAlpha(UiKit.LINE, 0.16f);
            b.AddThemeStyleboxOverride("normal", normal);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("pressed", down);
            b.AddThemeStyleboxOverride("hover_pressed", down);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.Draw += mgc =>
            {
                Vector2 c = new Vector2(b.Size.x - 20f, b.Size.y * 0.5f);
                canvas.DrawPolyline(new[] { c + new Vector2(-4f, -8f), c + new Vector2(4f, 0f), c + new Vector2(-4f, 8f) },
                    b.IsHovered() || b.IsPressed() ? UiKit.TEXT : UiColor.WithAlpha(UiKit.LINE, 0.62f), 2.5f, true);
                canvas.Paint(mgc);
            };
            b.Pressed += () => UiKit.Play("ui_click", -4.0);
            return b;
        }

        /// <summary>banner_cell's banner by the button's state: how bright it is, for the name over it.</summary>
        static readonly (string state, float shade)[] BANNER_SHADES = { ("normal", 0.55f), ("hover", 0.7f), ("pressed", 0.4f), ("hover_pressed", 0.4f) };

        /// <summary>LobbyFriends.banner_cell: the row's name cell over the player's banner (the band of a 3:1 banner,
        /// darkened for the text: 0.55, 0.7 under the pointer, 0.4 held) with "LV n" in its bottom-right corner. The banner is
        /// the button's StyleBox, as in Godot: what a Draw handler paints lies over the button's text.</summary>
        public static void BannerCell(UiButton b, GDict card)
        {
            card ??= new GDict();
            Sprite art = BannerArt(GV.Str(card.Get("banner", "")));
            long lv = SocialTexts.Num(card.Get("level", 0L), 0);
            if (art != null)
            {
                Vector2 ts = art.rect.size;
                Rect band = Login.UvOf(art, new Rect(0f, ts.y * 0.25f, ts.x, ts.y * 0.5f));
                foreach (var (state, shade) in BANNER_SHADES)
                    b.AddThemeStyleboxOverride(state, new StyleBoxTexture
                    {
                        Texture = art.texture, Region = band, ModulateColor = new Color(shade, shade, shade),
                        ContentMarginLeft = 14f, ContentMarginRight = 40f,
                    });
            }
            UiLayout.SetMeta(b, "banner", GV.Str(card.Get("banner", "")));
            UiLayout.SetMeta(b, "level", lv);
            string lvText = lv > 0 ? GStr.Format("LV %d", lv) : "";
            if (lvText != "")
                b.Draw += mgc =>
                {
                    float w = UiKit.StringWidth("heavy", lvText, 17);
                    var r = new Rect(b.Size.x - 40f - w - 10f, b.Size.y - 24f, w + 10f, 22f);
                    canvas.DrawRect(r, UiColor.WithAlpha(UiKit.GLASS, 0.62f));
                    canvas.Paint(mgc);
                };
            if (lvText != "")
            {
                var l = UiKit.Label(lvText, 17, UiKit.TEXT, "heavy");
                l.name = "RowLevel";
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                float w = UiKit.StringWidth("heavy", lvText, 17);
                UiKit.Anchor(l, 1f, 1f, 1f, 1f, -40f - w - 10f, -24f, -40f, -2f);
                b.Add(l);
            }
        }

        /// <summary>LobbyFriends.column: a row's fixed-width column: the control at that width, or an empty spacer of it
        /// ("ColumnGap").</summary>
        public static VisualElement Column(VisualElement c, float w)
        {
            if (c == null)
                c = new VisualElement { name = "ColumnGap", pickingMode = PickingMode.Ignore };
            c.style.minWidth = w;
            UiLayout.SetSizeFlagsHorizontal(c, UiLayout.SIZE_SHRINK_END);
            return c;
        }

        /// <summary>LobbyFriends.status_label: a row's status column: ONLINE / IN A MATCH (STATUS_ON) or when the player was
        /// last seen (grey), 170 px, centred, cut with "...".</summary>
        public static Label StatusLabel(string tag)
        {
            string text = SocialTexts.StatusText(tag);
            var l = UiKit.Ellipsis(UiKit.Label(text, 17, SocialTexts.StatusOn(text) ? UiKit.STATUS_ON : UiKit.TEXT_DIM, "bold"));
            l.name = "RowStatus";
            l.style.minWidth = 170f;
            l.style.width = 170f;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiLayout.SetSizeFlagsVertical(l, UiLayout.SIZE_FILL);
            return l;
        }

        /// <summary>LobbyNet.chat_button: a friend's CHAT button with the unread count ("CHAT 2", yellow while some wait).</summary>
        public static UiButton ChatButton(ISocialLink link, SocialEnv env, string id, string who, string back, float width = 130f)
        {
            long n = link != null ? link.Unread(id) : 0;
            var b = UiKit.Button(n > 0 ? GStr.Format("CHAT %d", n) : "CHAT", 17, n > 0 ? "primary" : "light", new Vector2(width, 56f));
            b.name = "FriendChat";
            b.Pressed += () => env?.OpenChat?.Invoke(id, who, back);
            return b;
        }

        /// <summary>LobbyNet.set_badge: the unread count on a lobby row: a small red badge ("UnreadBadge"), hidden at 0,
        /// "9+" over nine.</summary>
        public static Label SetBadge(VisualElement row, long n)
        {
            var badge = UiKit.Child(row, "UnreadBadge") as Label;
            if (badge == null)
            {
                badge = UiKit.Label("", 17, UiKit.TEXT, "heavy");
                badge.name = "UnreadBadge";
                badge.style.unityTextAlign = TextAnchor.MiddleCenter;
                LabelBox(badge, InboxDraw.CountBox());
                UiLayout.SetCustomMinimumSize(badge, new Vector2(24f, 24f));
                badge.style.position = Position.Absolute;
                badge.style.left = 40f;
                badge.style.top = 1f;
                row.Add(badge);
            }
            UiLayout.SetVisible(badge, n > 0);
            badge.text = n > 9 ? "9+" : GStr.Format("%d", n);
            return badge;
        }

        /// <summary>LobbyNet.career_block: the CAREER block of a player card (`card`: their Cloud.directory entry), w px
        /// wide: null for a card from a build before v3, a line when the player hides it.</summary>
        public static UiBox CareerBlock(GDict card, float w)
        {
            if (card == null || SocialTexts.Num(card.Get("v", 0L), 0) < 3)
                return null;
            var box = new UiBox(true) { name = "PlayerCareer" };
            box.Separation = 4;
            box.AddChild(UiKit.Label("CAREER", 17, UiKit.TEXT_DIM, "bold"));
            var career = card.Get("career") as GDict ?? new GDict();
            if (career.IsEmpty())
            {
                var l = UiKit.Label(SocialTexts.CAREER_HIDDEN, 18, UiKit.TEXT_DIM, "semi");
                l.name = "CareerHidden";
                box.AddChild(l);
                return box;
            }
            var row = new UiBox(false);
            row.Separation = 8;
            box.AddChild(row);
            string[] values = SocialTexts.CareerValues(career, SocialTexts.Num(card.Get("level", 1L), 1));
            float cellW = (w - 8f * (values.Length - 1)) / values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                var p = new UiPanel();
                var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.04f), 6, 0, null, 8f, BR);
                st.ContentMarginTop = 4f;
                st.ContentMarginBottom = 4f;
                p.AddThemeStyleboxOverride("panel", st);
                UiLayout.SetCustomMinimumSize(p, new Vector2(cellW, 0f));
                var c = new UiBox(true);
                c.Separation = -2;
                p.Add(c);
                var cap = UiKit.Label(SocialTexts.CAREER_CAPTIONS[i], 17, UiKit.TEXT_DIM, "bold");
                cap.style.unityTextAlign = TextAnchor.MiddleCenter;
                c.AddChild(cap);
                var val = UiKit.Label(values[i], 24, UiKit.TEXT, "number");
                val.name = GStr.Format("PlayerCareer_%d", i);
                val.style.unityTextAlign = TextAnchor.MiddleCenter;
                c.AddChild(val);
                row.AddChild(p);
            }
            return box;
        }

        // ---------------------------------------------------------------- notices at the top (LobbyNet.toast)

        public const float TOAST_S = 4f;
        public const float TOAST_W = 660f;
        public const float TOAST_H = 64f;
        public const float TOAST_TOP = 10f;

        /// <summary>lobby_net.gd toast: the notices' CanvasLayer.layer ("over the lobby's ui (popups, settings); the match
        /// loading is 100"), and ask_toast's, over them.</summary>
        public const int NOTICE_LAYER = 20, ASK_LAYER = 21;

        const float SLIDE_S = 0.22f;
        const float FADE_S = 0.3f;

        /// <summary>
        /// LobbyNet.toast: a notice at the top of the lobby (LobbyToast in the NoticeLayer over the popups): an icon,
        /// `text` (cut with "..." when too long) and a small `caption` on the right; it slides in down to `top`, stays
        /// TOAST_S seconds and fades (slot.Step moves it, every frame). A tap closes it and runs onTap. A newer notice
        /// takes its place.
        /// </summary>
        public static UiButton Toast(ToastSlot slot, VisualElement host, string text, string caption, Action onTap,
            string iconName = "v_player", float top = TOAST_TOP)
        {
            var layer = UiKit.Child(host, "NoticeLayer");
            if (layer == null)
            {
                layer = new VisualElement { name = "NoticeLayer", pickingMode = PickingMode.Ignore };
                UiKit.FullRect(layer);
                UiLayout.MarkCanvasLayer(layer, NOTICE_LAYER);      // (it covers no SETTINGS)
                host.Add(layer);
            }
            UiLayout.KeepCanvasLayers(host);        // (over a popup opened since, under an ask and a match's loading)
            layer.Clear();
            var b = new UiButton { name = "LobbyToast", focusable = false };
            var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.88f), 12, 2, UiColor.WithAlpha(UiKit.LINE, 0.18f), 14f, new[] { "tl", "br" });
            foreach (string s in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(s, st);
            UiKit.Anchor(b, 0.5f, 0f, 0.5f, 0f, -TOAST_W * 0.5f, -TOAST_H - 8f, TOAST_W * 0.5f, -8f);
            b.style.top = -TOAST_H - 8f;           // (the slide moves `top`: no offset under it)
            b.style.marginTop = 0f;
            var row = new UiBox(false) { pickingMode = PickingMode.Ignore };
            row.Separation = 12;
            UiKit.FullRect(row);
            row.style.left = 20f;
            row.style.right = 18f;
            b.Add(row);
            var icon = UiKit.Icon(iconName, 28f, UiKit.TEXT);
            icon.pickingMode = PickingMode.Ignore;
            UiLayout.SetSizeFlagsVertical(icon, UiLayout.SIZE_SHRINK_CENTER);
            row.AddChild(icon);
            var l = UiKit.Ellipsis(UiKit.Label(text, 20, UiKit.TEXT, "semi"));
            l.name = "ToastText";
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
            l.style.flexBasis = 0f;                // (an ellipsis label's minimum width is 0 in Godot: a long text is cut)
            UiLayout.SetSizeFlagsVertical(l, UiLayout.SIZE_FILL);
            row.AddChild(l);
            var cap = UiKit.Label(caption, 17, UiKit.TEXT, "bold");
            cap.name = "ToastCaption";
            cap.style.unityTextAlign = TextAnchor.MiddleRight;
            UiLayout.SetSizeFlagsVertical(cap, UiLayout.SIZE_FILL);
            row.AddChild(cap);
            layer.Add(b);
            slot.Show(b, top);
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                slot.Drop();
                onTap?.Invoke();
            };
            return b;
        }

        /// <summary>The lobby's one notice at the top and its time: it slides in (0.22 s, cubic out), stays TOAST_S
        /// seconds, fades (0.3 s) and goes.</summary>
        public sealed class ToastSlot
        {
            public UiButton Button { get; private set; }
            public double Age { get; private set; }
            float top;

            public void Show(UiButton b, float toTop)
            {
                Drop();
                Button = b;
                Age = 0.0;
                top = toTop;
            }

            /// <summary>The notice goes now (a tap, a newer one).</summary>
            public void Drop()
            {
                Button?.RemoveFromHierarchy();
                Button = null;
            }

            /// <summary>`delta` seconds on (the lobby's frame; nothing is allocated).</summary>
            public void Step(double delta)
            {
                if (Button == null)
                    return;
                if (Button.parent == null)
                {
                    Button = null;
                    return;
                }
                double before = Age;
                Age += delta;
                if (before <= SLIDE_S)
                {
                    float from = -TOAST_H - 8f;
                    float t = Mathf.Clamp01((float)(Age / SLIDE_S));
                    float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                    Button.style.top = from + (top - from) * eased;
                    Button.style.bottom = StyleKeyword.Auto;
                    Button.style.height = TOAST_H;
                }
                double fadeFrom = SLIDE_S + TOAST_S;
                if (Age >= fadeFrom)
                    Button.style.opacity = Mathf.Clamp01(1f - (float)((Age - fadeFrom) / FADE_S));
                if (Age >= fadeFrom + FADE_S)
                    Drop();
            }
        }

        // ---------------------------------------------------------------- small builders

        public static UiBox HBox(int sep = 10)
        {
            var b = new UiBox(false);
            b.Separation = sep;
            return b;
        }

        public static UiBox VBox(int sep = 8)
        {
            var b = new UiBox(true);
            b.Separation = sep;
            return b;
        }

        public static VisualElement Gap()
        {
            var g = new VisualElement { pickingMode = PickingMode.Ignore };
            UiLayout.SetSizeFlagsHorizontal(g, UiLayout.SIZE_EXPAND_FILL);
            return g;
        }

        public static Label Wrapped(string text, int size, Color color, string kind, float minW = 0f)
        {
            var t = UiKit.Label(text, size, color, kind);
            t.style.whiteSpace = WhiteSpace.Normal;
            if (minW > 0f)
                UiLayout.SetCustomMinimumSize(t, new Vector2(minW, 0f));
            return t;
        }

        /// <summary>A scroll in the pages' look ("NetScroll"-style): vertical only, filling its column.</summary>
        public static UiScroll Scroll(string name)
        {
            var sc = new UiScroll { name = name };
            UiLayout.SetSizeFlagsVertical(sc, UiLayout.SIZE_EXPAND_FILL);
            UiKit.StyleScroll(sc);
            return sc;
        }

        /// <summary>The children of `parent` (and theirs) named `name`.</summary>
        public static List<VisualElement> Named(VisualElement parent, string name)
        {
            var found = new List<VisualElement>();
            parent?.Query<VisualElement>(name).ForEach(found.Add);
            return found;
        }
    }
}
