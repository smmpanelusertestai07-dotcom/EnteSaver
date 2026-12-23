using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>scripts/lobby.gd _build_top_bar, _pencil_button, _build_bottom_bar and _bar_button: the lobby's top and
    /// bottom bars.</summary>
    public sealed partial class Lobby
    {
        public UiButton PlayerCard { get; private set; }
        public Label PlayerName { get; private set; }
        public Label PlayerLevel { get; private set; }
        public UiButton EditName { get; private set; }
        public VisualElement WalletBar { get; private set; }
        public UiButton NoticeLine { get; private set; }
        public UiTextureRect Logo { get; private set; }

        /// <summary>The logo's centre: this share of the width (its anchor); logoW its width (48 px tall).</summary>
        const float LOGO_X = 0.755f;
        float logoW;

        /// <summary>The envelope of the INBOX and SUPPORT, left of FRIENDS (new in Unity: InboxButton).</summary>
        public InboxButton Letters { get; private set; }

        /// <summary>The logo on a top bar `w` wide: at LOGO_X, or beside the envelope while that stands there
        /// (InboxButton.LogoPlace). Returns where it is (x, width).</summary>
        Vector2 PlaceLogo(float w)
        {
            float x = w * LOGO_X - logoW * 0.5f;
            Vector2 at = InboxButton.LogoPlace(w, x, logoW, Letters != null && Letters.Shown);
            float from = -logoW * 0.5f + (at.x - x);        // (0 more where it stays)
            UiKit.Anchor(Logo, LOGO_X, 0f, LOGO_X, 0f, from, 6f, from + at.y, 54f);
            return at;
        }

        public UiButton FriendsButton { get; private set; }
        public UiButton SettingsButton { get; private set; }
        public UiPanel BottomBar { get; private set; }

        static readonly Vector2[] cardPts =
        {
            new Vector2(0f, 0f), new Vector2(300f, 0f), new Vector2(286f, 62f), new Vector2(0f, 62f),
        };
        static readonly Color[] cardCols = new Color[4];

        /// <summary>
        /// _build_top_bar: "Player card: profile picture with level badge, name + EDIT, level and a thin XP line. The
        /// whole card is a button that opens PROFILE (a big touch target); the pencil opens the name editor." Then the
        /// two wallets right of the card (LobbyWallets: COINS and DIAMONDS; a tap: the COINS page) over the server's
        /// one-line notice, the logo centred at about 0.75 of the width, and FRIENDS, the gear and the ping chip
        /// (PingChip: the relay's round trip) top right.
        /// </summary>
        void BuildTopBar(VisualElement root)
        {
            var game = Game;
            PlayerCard = DrawnButton("PlayerCard", DrawPlayerCard);
            Place(PlayerCard, 0f, 0f, 300f, 62f);
            PlayerCard.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                OpenProfile();
            };
            root.Add(PlayerCard);
            // ellipsis first, then the size: an unclipped label would keep its full text width
            PlayerName = UiKit.Ellipsis(UiKit.Label(game != null ? GV.Str(game.Profile.Get("name", "")) : "", 24, UiKit.TEXT, "bold"));
            PlayerName.name = "PlayerName";
            PlayerName.style.unityTextAlign = TextAnchor.UpperLeft;    // a Label's own (left, top), not the card button's centre
            Place(PlayerName, 72f, 4f, 166f, 30f);
            PlayerCard.Add(PlayerName);
            // The pencil: a 56 px touch target (a near miss would open PROFILE instead) around a plate that fits next
            // to the name.
            EditName = PencilButton(new Vector2(44f, 38f));
            EditName.name = "EditName";
            Place(EditName, 238f, 0f, 56f, 56f);
            EditName.Pressed += () => Dialogs.EditName();
            PlayerCard.Add(EditName);
            int level = game != null ? game.Level() : 1;
            PlayerLevel = UiKit.Label(GStr.Format("LV %d", (long)level), 14, UiKit.ACCENT, "bold");
            PlayerLevel.name = "PlayerLevel";
            PlayerLevel.style.unityTextAlign = TextAnchor.UpperLeft;
            Place(PlayerLevel, 72f, 34f, -1f, -1f);
            PlayerCard.Add(PlayerLevel);
            // The two wallets and the notice line under them.
            WalletBar = LobbyWallets.Pill(this);
            Place(WalletBar, LobbyRules.BAR_X, 3f, LobbyRules.BAR_W, UiKit.TOUCH_MIN);
            root.Add(WalletBar);
            NoticeLine = LobbyWallets.NoticeLine(this);
            Place(NoticeLine, LobbyRules.BAR_X, 60f, LobbyRules.NoticeW(null), UiKit.TOUCH_MIN);
            root.Add(NoticeLine);
            // Logo wordmark centred at about 0.75 W (the reference's place), 48 px tall.
            var lg = UiKit.Texture("logo.png");
            if (lg != null)
            {
                Logo = new UiTextureRect { name = "Logo", pickingMode = PickingMode.Ignore };
                Logo.Texture = lg;
                Logo.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT_CENTERED;
                float lw = 48f * lg.width / lg.height;
                logoW = lw;
                UiKit.Anchor(Logo, LOGO_X, 0f, LOGO_X, 0f, -lw * 0.5f, 6f, lw * 0.5f, 54f);
                root.Add(Logo);
            }
            var topRight = new UiBox(false) { name = "TopRight", pickingMode = PickingMode.Ignore };
            topRight.Alignment = UiBox.AlignmentMode.End;
            topRight.Separation = 8;
            UiKit.Anchor(topRight, 1f, 0f, 1f, 0f, -220f, 6f, -6f, 6f + UiKit.TOUCH_MIN);
            root.Add(topRight);
            // FRIENDS (the FRIENDS tab of the ONLINE window) and the gear.
            FriendsButton = UiKit.GlyphButton("v_friends", UiKit.TOUCH_MIN, "FR");
            FriendsButton.name = "FriendsButton";
            FriendsButton.Pressed += () => OpenFriends("friends");
            topRight.AddChild(FriendsButton);
            SettingsButton = UiKit.GlyphButton("v_settings", UiKit.TOUCH_MIN, "SET");
            SettingsButton.name = "SettingsButton";
            SettingsButton.Pressed += OpenSettings;
            topRight.AddChild(SettingsButton);
            Ping = new PingChip();      // the round trip to the relay, rightmost (net_ping.gd lobby_chip)
            topRight.AddChild(Ping);
            Letters = new InboxButton(() => LobbyHooks.OpenInbox?.Invoke(this, ""));
            Letters.ShownChanged += () => PlaceTopTabs(true);       // (the logo makes room for it)
            root.Add(Letters);
        }

        /// <summary>The relay's round trip at the right end of the top bar (NetPing.lobby_chip).</summary>
        public PingChip Ping { get; private set; }

        /// <summary>The player card's draw: the dark plate cut at its lower right with the yellow line under it, the
        /// profile picture in its yellow frame with the level badge, and the XP line after "LV n".</summary>
        void DrawPlayerCard(ICanvas2D ci, UiButton card)
        {
            var game = Game;
            float a = card.IsPressed() ? 0.9f : 0.78f;
            cardCols[0] = new Color(0f, 0f, 0f, a);
            cardCols[1] = new Color(0.1f, 0.1f, 0.12f, 0.55f);
            cardCols[2] = new Color(0.1f, 0.1f, 0.12f, 0.55f);
            cardCols[3] = new Color(0f, 0f, 0f, a);
            ci.DrawPolygon(cardPts, cardCols);
            ci.DrawRect(new Rect(0f, 60f, 286f, 2f), UiColor.WithAlpha(UiKit.ACCENT, 0.9f));
            // the picture's panel: (8, 5), 52 px, a 2 px yellow border; the picture inside it (3 px in)
            ci.DrawRect(new Rect(8f, 5f, 52f, 52f), new Color(0.1f, 0.1f, 0.12f));
            DrawAvatar(ci, game != null ? GV.Str(game.Profile.Get("avatar", "")) : "", new Rect(11f, 8f, 46f, 46f));
            ci.DrawRect(new Rect(9f, 6f, 50f, 50f), UiKit.ACCENT, false, 2f);
            // the level badge: the level in ink on a small yellow box at (42, 40), at least 22 x 18 (a PanelContainer
            // with UI.box(ACCENT, 0, 0, TRANSPARENT, 3.0): margins 3 beside and 1.8 over and under the 14 px label)
            string lv = UiKit.IntText(game != null ? game.Level() : 1);
            float lw = Mathf.Max(22f, ci.StringWidth("heavy", lv, 14) + 6f);
            float lh = Mathf.Max(18f, ci.FontAscent("heavy", 14) + ci.FontDescent("heavy", 14) + 3.6f);
            ci.DrawRect(new Rect(42f, 40f, lw, lh), UiKit.ACCENT);
            HudDraw.Text(ci, lv, new Vector2(42f + lw * 0.5f, 40f + lh * 0.5f), 14, UiKit.INK, 1, 0, "heavy");
            // the XP line starts after the measured "LV n" label (LV 100 is wider than LV 1)
            float lvW = ci.StringWidth("bold", GStr.Format("LV %d", (long)(game != null ? game.Level() : 1)), 14);
            float xpX = Mathf.Max(110f, 72f + lvW + 8f);
            var xp = new Rect(xpX, 42f, 234f - xpX, 4f);
            ci.DrawRect(xp, new Color(1f, 1f, 1f, 0.15f));
            float k = game != null ? (float)game.LevelProgress() : 0f;
            ci.DrawRect(new Rect(xp.x, xp.y, xp.width * k, xp.height), UiKit.ACCENT);
        }

        /// <summary>LobbyProfile.draw_avatar: the profile picture (the emblem for an id the game does not know)
        /// stretched over `r`.</summary>
        public static void DrawAvatar(ICanvas2D ci, string avatar, Rect r)
        {
            var game = Game;
            string id = avatar;
            if (game == null || string.IsNullOrEmpty(id) || !game.AvatarIds().Contains(id))
                id = GV.Str(GameState.DEFAULT_PROFILE["avatar"]);
            var sprite = Login.AvatarTexture(id);
            if (sprite == null || sprite.texture == null)
                return;
            var part = sprite.rect;     // pixels from the texture's bottom-left corner; Godot's region from its top-left
            var src = new Rect(part.x, sprite.texture.height - part.yMax, part.width, part.height);
            ci.DrawTextureRectRegion(sprite.texture, r, src, Color.white);
        }

        /// <summary>refresh_player_card: "The player card top-left follows the profile (PROFILE picks the picture, the
        /// editor the name)."</summary>
        public void RefreshPlayerCard()
        {
            var game = Game;
            if (game == null)
                return;
            PlayerName.text = GV.Str(game.Profile.Get("name", ""));
            PlayerLevel.text = GStr.Format("LV %d", (long)game.Level());
            RedrawOf(PlayerCard);
        }

        static readonly Vector2[] pencilBody = new Vector2[4];
        static readonly Vector2[] pencilTip = new Vector2[3];
        static readonly System.Collections.Generic.List<Vector2> plateFrame = new System.Collections.Generic.List<Vector2>(8);

        /// <summary>_pencil_button: "The pencil (EDIT) button: a 56 px touch target (the 720 px canvas) with its plate
        /// drawn in the middle, `plate` px": the plate light while hovered and yellow while held, the pencil in the
        /// text colour with a yellow point. A tap plays "ui_click".</summary>
        UiButton PencilButton(Vector2 plate)
        {
            var b = DrawnButton("Pencil", (ci, btn) =>
            {
                var mode = btn.GetDrawMode();
                Color fill = new Color(1f, 1f, 1f, 0.08f), edge = new Color(1f, 1f, 1f, 0.25f);
                if (mode == UiButton.DrawMode.Pressed || mode == UiButton.DrawMode.HoverPressed)
                {
                    fill = UiColor.WithAlpha(UiKit.ACCENT, 0.4f);
                    edge = UiKit.ACCENT;
                }
                else if (mode == UiButton.DrawMode.Hover)
                {
                    fill = new Color(1f, 1f, 1f, 0.16f);
                    edge = new Color(1f, 1f, 1f, 0.4f);
                }
                var size = ci.Size;
                var ps = Vector2.Min(plate, size);
                var pr = new Rect(new Vector2(Mathf.Round((size.x - ps.x) * 0.5f), Mathf.Round((size.y - ps.y) * 0.5f)), ps);
                var pts = UiKit.ChamferPoints(pr, 4f, new[] { "br" });
                ci.DrawColoredPolygon(pts, fill);
                plateFrame.Clear();
                plateFrame.AddRange(pts);
                plateFrame.Add(pts[0]);
                ci.DrawPolyline(plateFrame, edge, 1f);
                var c = size * 0.5f;
                var d = new Vector2(1f, -1f).normalized;
                var n = new Vector2(1f, 1f).normalized;
                const float k = 1.25f;
                var a = c - d * 7f * k;
                var e = c + d * 6f * k;
                pencilBody[0] = a + n * 2.2f * k;
                pencilBody[1] = e + n * 2.2f * k;
                pencilBody[2] = e - n * 2.2f * k;
                pencilBody[3] = a - n * 2.2f * k;
                ci.DrawColoredPolygon(pencilBody, UiKit.TEXT);
                pencilTip[0] = a + n * 2.2f * k;
                pencilTip[1] = a - n * 2.2f * k;
                pencilTip[2] = a - d * 4f * k;
                ci.DrawColoredPolygon(pencilTip, UiKit.ACCENT);
            });
            b.CustomMinimumSize = new Vector2(56f, 56f);
            b.Pressed += () => UiKit.Play("ui_click", -4.0);
            return b;
        }

        /// <summary>
        /// _build_bottom_bar: "The bar of main buttons bottom-left, as the reference lobby's: WARDROBE and PROFILE, a
        /// glyph and a caption each with a thin divider between, on a dark translucent strip." (BottomBar: 12 px from
        /// the left and the bottom, as big as its buttons.)
        /// </summary>
        void BuildBottomBar(VisualElement root)
        {
            BottomBar = new UiPanel { name = "BottomBar" };
            var st = UiKit.Chamfer(new Color(0.02f, 0.02f, 0.025f, 0.62f), 12, 1, new Color(1f, 1f, 1f, 0.14f), 0f, new[] { "tr" });
            st.ContentMarginLeft = 6f;
            st.ContentMarginRight = 16f;
            BottomBar.AddThemeStyleboxOverride("panel", st);
            BottomBar.style.position = Position.Absolute;
            BottomBar.style.left = 12f;
            BottomBar.style.bottom = 12f;
            root.Add(BottomBar);
            var row = new UiBox(false) { name = "BottomRow" };
            row.Separation = 4;
            BottomBar.Add(row);
            row.AddChild(BarButton("WARDROBE", "v_wardrobe", "BundlesButton", OpenWardrobe));
            var line = new UiColorRect { Color = new Color(1f, 1f, 1f, 0.22f) };
            line.pickingMode = PickingMode.Ignore;
            UiLayout.SetCustomMinimumSize(line, new Vector2(1f, 26f));
            UiLayout.SetSizeFlagsVertical(line, UiLayout.SIZE_SHRINK_CENTER);
            row.AddChild(line);
            row.AddChild(BarButton("PROFILE", "v_profile", "ProfileButton", OpenProfile));
        }

        /// <summary>_bar_button: a flat button of the bottom bar: its glyph (28 px at most) and caption (bold 22, an
        /// outline), lit a little while hovered or held, the caption and glyph yellow while held; a tap plays
        /// "ui_click", then `action`.</summary>
        static UiButton BarButton(string text, string iconName, string nodeName, Action action)
        {
            var b = new UiButton { name = nodeName };
            b.focusable = false;
            b.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            b.text = text;
            b.Icon = UiKit.IconTexture(iconName);
            b.AddThemeConstantOverride("icon_max_width", 28);     // (not expanded: its width counts in the button's)
            b.AddThemeConstantOverride("h_separation", 10);
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(22);
            var flat = UiKit.Box(new Color(0f, 0f, 0f, 0f), 0, 0, Color.clear, 0f);
            flat.ContentMarginLeft = 16f;
            flat.ContentMarginRight = 16f;
            var lit = UiKit.Box(new Color(1f, 1f, 1f, 0.08f), 0, 0, Color.clear, 0f);
            lit.ContentMarginLeft = 16f;
            lit.ContentMarginRight = 16f;
            b.AddThemeStyleboxOverride("normal", flat);
            b.AddThemeStyleboxOverride("focus", flat);
            b.AddThemeStyleboxOverride("hover", lit);
            b.AddThemeStyleboxOverride("pressed", lit);
            b.AddThemeStyleboxOverride("hover_pressed", lit);
            b.AddThemeColorOverride("font_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_hover_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_pressed_color", UiKit.ACCENT);
            b.AddThemeColorOverride("font_hover_pressed_color", UiKit.ACCENT);
            b.AddThemeConstantOverride("outline_size", 3);
            b.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.5f));
            b.AddThemeColorOverride("icon_normal_color", UiKit.TEXT);
            b.AddThemeColorOverride("icon_hover_color", UiKit.TEXT);
            b.AddThemeColorOverride("icon_pressed_color", UiKit.ACCENT);
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                action();
            };
            return b;
        }

        /// <summary>A control's position and size (Godot's position / size in its parent); a size below 0 is left to
        /// the element (its content's).</summary>
        public static void Place(VisualElement e, float x, float y, float w, float h)
        {
            e.style.position = Position.Absolute;
            e.style.left = x;
            e.style.top = y;
            if (w >= 0f)
                e.style.width = w;
            if (h >= 0f)
                e.style.height = h;
        }
    }
}
