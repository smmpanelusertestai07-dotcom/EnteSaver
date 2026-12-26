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
        public VisualElement WalletBar { get; private set; }
        public UiButton NoticeLine { get; private set; }

        /// <summary>The envelope of the INBOX and SUPPORT, between FRIENDS and the gear (new in Unity: InboxButton).</summary>
        public InboxButton Letters { get; private set; }

        public UiButton FriendsButton { get; private set; }
        public UiButton SettingsButton { get; private set; }
        public UiPanel BottomBar { get; private set; }

        /// <summary>
        /// _build_top_bar, on one thin dark strip instead of framed plates (LobbyPlaces): the player's picture with his level in its corner,
        /// his name and the line of his experience (the whole of it one button that opens PROFILE, where the name is changed), then the two
        /// wallets (LobbyWallets: COINS and DIAMONDS; a tap: the COINS page). At the upper right four bare signs: friends, the letters, the
        /// gear and the relay's round trip (PingChip). No logo (Tools/ported_from/look.txt: it is on the boot screen, the login and every
        /// loading page).
        /// </summary>
        void BuildTopBar(VisualElement root)
        {
            var game = Game;
            strip = new Canvas2D { name = "TopStrip", pickingMode = PickingMode.Ignore };
            strip.Draw += DrawStrip;
            root.Add(strip);
            PlayerCard = DrawnButton("PlayerCard", DrawPlayerCard);
            Place(PlayerCard, 0f, 0f, LobbyPlaces.CARD_W, UiKit.TOUCH_MIN);
            PlayerCard.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                OpenProfile();
            };
            root.Add(PlayerCard);
            // ellipsis first, then the size: an unclipped label would keep its full text width
            PlayerName = UiKit.Ellipsis(UiKit.Label(game != null ? GV.Str(game.Profile.Get("name", "")) : "", LobbyPlaces.NAME_SIZE, UiKit.TEXT, "bold"));
            PlayerName.name = "PlayerName";
            PlayerName.style.unityTextAlign = TextAnchor.UpperLeft;    // a Label's own (left, top), not the card button's centre
            Place(PlayerName, LobbyPlaces.NAME_X, LobbyPlaces.NAME_Y, LobbyPlaces.NAME_W, 26f);
            PlayerCard.Add(PlayerName);
            WalletBar = LobbyWallets.Pill(this);
            Place(WalletBar, LobbyRules.BAR_X, 0f, LobbyRules.BAR_W, UiKit.TOUCH_MIN);
            root.Add(WalletBar);
            FitStrip();
            NoticeLine = LobbyWallets.NoticeLine(this);
            UiKit.Anchor(NoticeLine, 1f, 1f, 1f, 1f, -LobbyPlaces.R_MODE - LobbyPlaces.MODE_W, -LobbyPlaces.F_SAID - LobbyPlaces.SAID_H,
                -LobbyPlaces.R_MODE, -LobbyPlaces.F_SAID);
            root.Add(NoticeLine);
            var topRight = new UiBox(false) { name = "TopRight", pickingMode = PickingMode.Ignore };
            topRight.Alignment = UiBox.AlignmentMode.End;
            topRight.Separation = 0;
            UiKit.Anchor(topRight, 1f, 0f, 1f, 0f, -4f * LobbyPlaces.SIGN_STEP - LobbyPlaces.R_SIGNS, 0f, -LobbyPlaces.R_SIGNS, UiKit.TOUCH_MIN);
            root.Add(topRight);
            // FRIENDS (the FRIENDS tab of the ONLINE window), the letters and the gear.
            FriendsButton = SignButton("FriendsButton", "v_friends", () => OpenFriends("friends"));
            topRight.AddChild(FriendsButton);
            Letters = new InboxButton(() => LobbyHooks.OpenInbox?.Invoke(this, ""));
            topRight.AddChild(Letters);
            SettingsButton = SignButton("SettingsButton", "v_settings", OpenSettings);
            topRight.AddChild(SettingsButton);
            Ping = new PingChip();      // the round trip to the relay, rightmost (net_ping.gd lobby_chip)
            topRight.AddChild(Ping);
            if (LobbyHooks.Today)
                root.Add(new LobbyToday(this));
            // (one place under TODAY: the two doors, or the next cup's own line)
            if (LobbyHooks.Doors)
                root.Add(Doors = new LobbyDoors(this));
            else if (LobbyHooks.Today)
                root.Add(new LobbyTonight(this));
        }

        // the strip runs on to the screen's edge beside a camera cutout
        const float STRIP_ON = 120f;
        static readonly Color STRIP = new Color(0.03f, 0.03f, 0.04f, LobbyPlaces.STRIP_DARK);
        static readonly Vector2[] stripPts = new Vector2[5];
        Canvas2D strip;
        float stripW = -1f;

        /// <summary>The strip ends behind what stands on it: the coins alone, or the diamonds too (LobbyWallets.FollowMoney).</summary>
        public void FitStrip()
        {
            if (strip == null || WalletBar == null)
                return;
            bool gems = UiKit.Child(WalletBar, "GemPill") is UiButton g && UiLayout.IsVisible(g);
            float w = LobbyRules.BAR_X + (gems ? LobbyRules.BAR_W : LobbyRules.PILL_W) + LobbyPlaces.STRIP_END;
            if (w == stripW)
                return;
            stripW = w;
            Place(strip, -STRIP_ON, 0f, w + STRIP_ON, LobbyPlaces.STRIP_H);
            strip.QueueRedraw();
        }

        static void DrawStrip(ICanvas2D ci)
        {
            float w = ci.Size.x, h = ci.Size.y;
            stripPts[0] = Vector2.zero;
            stripPts[1] = new Vector2(w, 0f);
            stripPts[2] = new Vector2(w, h - LobbyPlaces.STRIP_CUT);
            stripPts[3] = new Vector2(w - LobbyPlaces.STRIP_CUT, h);
            stripPts[4] = new Vector2(0f, h);
            ci.DrawColoredPolygon(stripPts, STRIP);
        }

        /// <summary>A sign without a plate in the top bar, a finger's height round it: white, the accent while held; a tap plays "ui_click",
        /// then `action`.</summary>
        UiButton SignButton(string node, string icon, Action action)
        {
            UiButton b = DrawnButton(node, (ci, btn) => HudDraw.Icon(ci, UiKit.IconTexture(icon), new Vector2(ci.Size.x * 0.5f, LobbyPlaces.SIGN_Y),
                new Vector2(LobbyPlaces.SIGN, LobbyPlaces.SIGN), btn.IsPressed() ? UiKit.ACCENT : UiKit.TEXT));
            b.CustomMinimumSize = new Vector2(LobbyPlaces.SIGN_STEP, UiKit.TOUCH_MIN);
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                action();
            };
            return b;
        }

        /// <summary>CUPS and ROOMS under the TODAY card (LobbyDoors); null without the app.</summary>
        public LobbyDoors Doors { get; private set; }

        /// <summary>The relay's round trip at the right end of the top bar (NetPing.lobby_chip).</summary>
        public PingChip Ping { get; private set; }

        /// <summary>The player's part of the strip: his picture in a thin white frame (a level's own frame in its stead, LevelFrame) with his
        /// level in its lower corner, and the line of his experience along the strip's foot.</summary>
        void DrawPlayerCard(ICanvas2D ci, UiButton card)
        {
            var game = Game;
            var r = new Rect(LobbyPlaces.PICTURE_X, 0f, LobbyPlaces.STRIP_H, LobbyPlaces.STRIP_H);
            bool framed = game != null && LevelFrame.Has(game.Level());
            float inside = framed ? r.height * 0.075f : 1.5f;
            ci.DrawRect(r, new Color(0.1f, 0.1f, 0.12f));
            DrawAvatar(ci, game != null ? GV.Str(game.Profile.Get("avatar", "")) : "",
                new Rect(r.x + inside, r.y + inside, r.width - 2f * inside, r.height - 2f * inside));
            if (framed)
                LevelFrame.Draw(ci, game.Level(), r);
            else
                ci.DrawRect(new Rect(r.x + 0.75f, r.y + 0.75f, r.width - 1.5f, r.height - 1.5f), card.IsPressed() ? UiKit.ACCENT : UiKit.TEXT, false, 1.5f);
            string level = GStr.Format("%d", (long)(game != null ? game.Level() : 1));
            float w = Mathf.Max(18f, ci.StringWidth("bold", level, LobbyPlaces.LEVEL_SIZE) + 6f);
            var at = new Rect(r.xMax - inside - w, r.yMax - inside - 16f, w, 16f);
            ci.DrawRect(at, new Color(0f, 0f, 0f, 0.8f));
            HudDraw.Text(ci, level, at.center, LobbyPlaces.LEVEL_SIZE, UiKit.TEXT, 1, 0, "bold");
            var xp = new Rect(LobbyPlaces.XP_X, LobbyPlaces.STRIP_H - LobbyPlaces.XP_H, LobbyPlaces.CARD_W - LobbyPlaces.XP_X, LobbyPlaces.XP_H);
            ci.DrawRect(xp, new Color(0f, 0f, 0f, 0.6f));
            float k = game != null ? (float)game.LevelProgress() : 0f;
            ci.DrawRect(new Rect(xp.x, xp.y, xp.width * k, xp.height), UiColor.WithAlpha(UiKit.TEXT, 0.8f));
        }

        /// <summary>LobbyProfile.draw_avatar: the profile picture (the emblem for an id the game does not know)
        /// stretched over `r`.</summary>
        public static void DrawAvatar(ICanvas2D ci, string avatar, Rect r)
        {
            var sprite = Login.AvatarTexture(GameState.ShownAvatar(Game != null ? avatar : null));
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
            RedrawOf(PlayerCard);
        }

        /// <summary>
        /// _build_bottom_bar: "The bar of main buttons bottom-left [...] a glyph and a caption each with a thin divider between, on a dark
        /// translucent strip." BottomBar: a low plate with a thin dark edge (LobbyPlaces), its doors all as wide, each a finger high. Unity's
        /// own: GUNS stands where Godot has PROFILE, whose door is the player's own card at the top left.
        /// </summary>
        void BuildBottomBar(VisualElement root)
        {
            const float over = (UiKit.TOUCH_MIN - LobbyPlaces.BAR_H) * 0.5f;
            BottomBar = new UiPanel { name = "BottomBar" };
            BottomBar.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
            BottomBar.style.position = Position.Absolute;
            BottomBar.style.left = LobbyPlaces.BAR_X;
            BottomBar.style.bottom = LobbyPlaces.F_BAR - over;
            root.Add(BottomBar);
            var plate = new Canvas2D { name = "BottomPlate", pickingMode = PickingMode.Ignore };
            plate.Draw += DrawBottomPlate;
            UiKit.Anchor(plate, 0f, 0f, 1f, 1f, 0f, over, 0f, -over);
            BottomBar.Add(plate);
            var row = new UiBox(false) { name = "BottomRow" };
            row.Separation = 0;
            BottomBar.Add(row);
            row.AddChild(BarButton("WARDROBE", "v_wardrobe", "BundlesButton", OpenWardrobe));
            row.AddChild(BarButton(GunsPage.TITLE, GunsPage.ICON, "GunsButton", OpenGuns));
        }

        static readonly Color BAR_PLATE = new Color(0.04f, 0.055f, 0.08f, 0.42f), BAR_EDGE = new Color(0f, 0f, 0f, 0.75f);

        static void DrawBottomPlate(ICanvas2D ci)
        {
            var s = ci.Size;
            ci.DrawRect(new Rect(Vector2.zero, s), BAR_PLATE);
            ci.DrawRect(new Rect(0.5f, 0.5f, s.x - 1f, s.y - 1f), BAR_EDGE, false, 1f);
            for (float x = LobbyPlaces.BAR_DOOR; x < s.x - 1f; x += LobbyPlaces.BAR_DOOR)
                ci.DrawRect(new Rect(x - 1f, s.y * 0.5f - 6f, 2f, 12f), UiColor.WithAlpha(UiKit.TEXT, 0.35f));
        }

        /// <summary>_bar_button: a flat button of the bottom bar, BAR_DOOR wide: its glyph (30 px at most) and caption in its middle, lit a
        /// little while hovered or held, the caption and glyph in the accent while held; a tap plays "ui_click", then `action`.</summary>
        static UiButton BarButton(string text, string iconName, string nodeName, Action action)
        {
            var b = new UiButton { name = nodeName };
            b.focusable = false;
            b.CustomMinimumSize = new Vector2(LobbyPlaces.BAR_DOOR, UiKit.TOUCH_MIN);
            b.text = text;
            b.Icon = UiKit.IconTexture(iconName);
            b.AddThemeConstantOverride("icon_max_width", 30);     // (not expanded: its width counts in the button's)
            b.AddThemeConstantOverride("h_separation", 10);
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(LobbyPlaces.BAR_SIZE);
            foreach (var st in UiButton.STYLE_NAMES)
                b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            b.AddThemeColorOverride("font_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_hover_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_pressed_color", UiKit.ACCENT);
            b.AddThemeColorOverride("font_hover_pressed_color", UiKit.ACCENT);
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
