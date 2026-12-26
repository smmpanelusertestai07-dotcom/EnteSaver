using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/login.gd (pin 19eeff1), class Login: "The guest login and the first profile setup
    /// (scenes/login.tscn). Game.goto_login() starts a session here until the player has passed it
    /// (profile.guest_ok); returning players go straight to the lobby.
    /// 1. GUEST LOGIN: the key art with a slow push-in and the logo, where the boot screen has them (the logo ours: large in the
    ///    middle of the sky), PLAY AS GUEST, the note that guest progress lives only on this phone, and the consent
    ///    line whose Terms of Use and Privacy Policy open as in-game popups (no web links; nothing on this screen
    ///    goes online). The version small in the top-left corner (the only screen that shows it).
    /// 2. CREATE PROFILE (first time only): the name [...], a profile picture [...], a name card [...], a live
    ///    preview of the card and the player ID, made on the phone (Cloud.prepare_identity). CONFIRM writes name,
    ///    name_set, guest_ok, avatar and banner (create_profile), shows WELCOME and goes to the lobby [...]
    /// Android back closes a popup, takes the profile step back to the guest step and on the guest step asks before
    /// quitting. [...]" The two texts are this game's own, not Godot's (Login.Papers.cs, made of LoneWolfArena/legal/): they say
    /// what this game and its servers do, and LoginTests holds them to it.
    /// Built in code by the Login scene's entry (App LoginEntry), which calls Process once a frame. This file is the
    /// guest login (step 1) with its popups (the Terms of Use, the Privacy Policy, the quit dialog:
    /// LobbyDialogs.QuitPopup); Login.Profile.cs is the profile step (step 2: _open_profile through _welcome, CONFIRM
    /// and create_profile), Login.Papers.cs the two texts. LOADING opens this screen once the lobby, where the login goes on to, is in too
    /// (GameScenes.WayOnFromLoading). Node names as login.gd's: GuestButton, TermsLink, PrivacyLink, Modal, Close,
    /// ModalOk, DocScroll, QuitDialog, QuitCancel, QuitConfirm; ProfileStep, ProfileBox, BackButton, NameField,
    /// NameRandom, NameHint, PickTabs (TabPictures, TabCards), Avatars (Avatar_&lt;id&gt;), Banners (Banner_&lt;id&gt;),
    /// NameCard, PlayerId, GuestBadge, ConfirmButton, Welcome. Log markers (GameMarks): "login ready", "ui guest",
    /// "profile setup", "ui name_field", "ui confirm", "profile created", "profile restored".
    /// </summary>
    public sealed partial class Login : VisualElement
    {
        // Under PLAY AS GUEST, in this game's own words (Godot's: "Guest progress ... comes back"): what a guest has is on this
        // phone. The game's server keeps an encrypted restore copy of the name, the look and the level (DeviceRestore: Android 8 or
        // newer, the build allows it), which a reinstall on the same phone finds; the coins are the account's, and only its recovery
        // code brings them to a new install (no word of diamonds: nothing speaks of money while its parts are switched off). One line
        // each at 18 px in the 780 px column.
        public const string GUEST_NOTE = "Your progress is only on this phone: uninstalling loses it. Coins come back with your recovery code.";
        public const string GUEST_NOTE_BACK = "A reinstall on this phone can bring back name, look and level. Coins come back with your recovery code.";
        // (Godot's: "Other players see it in matches."; it is on the player card, which everybody online can open)
        public const string NAME_HINT = "Up to 14 letters or digits (spaces and . _ - too). Everybody sees it: not your real name.";
        /// What a reinstall brought back (WELCOME BACK, here and as the lobby's toast) and what it did not. Godot's: "YOUR PROGRESS
        /// WAS RESTORED".
        public const string BACK_LINE = "NAME, LOOK AND LEVEL ARE BACK. COINS: TYPE YOUR RECOVERY CODE";
        public const string NAME_EMPTY = "TYPE A NAME OR TAP RANDOM";
        // An outfit portrait's head and shoulders (bundle_<id>.png is 300 x 400; from its top-left corner, as
        // Godot's Rect2): a profile picture that has no drawn art of its own.
        public static readonly Rect PORTRAIT_CROP = new Rect(88f, 2f, 104f, 104f);
        public const float COL_W = 576f;                                 // the profile step's left column (name, pictures, cards)
        public static readonly Vector2 CARD = new Vector2(600f, 200f);   // the name card preview (the banners' 3:1)
        public const float BOX_H = 720f;
        public static readonly Vector2 TILE = new Vector2(86f, 86f);           // a profile picture (6 a row fill COL_W)
        public static readonly Vector2 BANNER_TILE = new Vector2(186f, 62f);   // a name card (3 a row)

        /// <summary>_ready's cut in: the near-black Fade over the screen, its color:a tweened from 1 to 0 over 0.35 s.</summary>
        public static readonly Color FADE_COLOR = Palette.ClearColor;
        public const float FADE_S = 0.35f;

        /// <summary>_build_guest: the guest step comes in after 0.12 s, its modulate:a from 0 to 1 over 0.3 s.</summary>
        public const float GUEST_DELAY_S = 0.12f;
        public const float GUEST_FADE_S = 0.3f;

        /// <summary>_open_doc's fade in: modulate:a from 0 to 1 over 0.15 s.</summary>
        public const float DOC_FADE_S = 0.15f;

        /// <summary>_process: "the boot screen's slow push-in on the hero": the key art grows by 3.5 % over 12 s
        /// about 36 % across and 42 % down it, then stays.</summary>
        public const double PUSH_IN = 0.035;
        public const double PUSH_IN_S = 12.0;
        public static readonly Vector2 PUSH_PIVOT = new Vector2(0.36f, 0.42f);

        /// <summary>_ready: Audio.play_music("lobby_music", -4.0).</summary>
        public const string MUSIC = "lobby_music";
        public const double MUSIC_DB = -4.0;

        /// <summary>_confirm_quit's line under QUIT THE GAME?</summary>
        public const string QUIT_TEXT = "Come back any time to create your profile.";

        string step = "guest";            // "guest", "profile", "welcome"
        VisualElement modal;              // the open popup (Terms, Privacy, the quit dialog)
        double t;
        float zoom = 1f;                  // the key art's scale now (set again only when it changes)
        bool started;
        Vector2 viewport;
        UiTextureRect keyart;
        UiColorRect fade;
        VisualElement guestUi;
        UiButton guestBtn;

        /// <summary>get_tree().quit(): QUIT in the quit dialog (Application.Quit; tests put their own here).</summary>
        public Action QuitGame = Application.Quit;

        /// <summary>"guest", "profile" or "welcome" (_step).</summary>
        public string Step => step;

        /// <summary>The open popup (the Terms of Use, the Privacy Policy or the quit dialog); null: none.</summary>
        public VisualElement Modal => modal;

        /// <summary>The key art (null without its picture).</summary>
        public UiTextureRect KeyArt => keyart;

        /// <summary>The dark cut in over everything ("Fade"); not seen when the page follows the boot screen.</summary>
        public UiColorRect Fade => fade;

        /// <summary>The guest step ("GuestStep").</summary>
        public VisualElement GuestStep => guestUi;

        /// <summary>PLAY AS GUEST ("GuestButton").</summary>
        public UiButton GuestButton => guestBtn;

        // ---------------------------------------------------------------- the scene

        /// <summary>
        /// _ready for a canvas of `viewport` (get_viewport_rect().size: UiRoot.CanvasSize): full screen, taking the
        /// touches (mouse_filter STOP), the backdrop and the guest step, the dark Fade over them going clear
        /// over 0.35 s (none after the boot screen: Loading.TakeBoot), and the lobby's music. "login ready" and where PLAY AS GUEST is ("ui guest") are logged on
        /// the first frame, once it is laid out (Process).
        /// </summary>
        public void Ready(Vector2 viewport)
        {
            this.viewport = viewport;
            name = "Login";
            var p = Profile();
            avatar = p != null ? GV.Str(p.Get("avatar")) : GV.Str(GameState.DEFAULT_PROFILE["avatar"]);
            banner = p != null ? GV.Str(p.Get("banner")) : GV.Str(GameState.DEFAULT_PROFILE["banner"]);
            UiKit.FullRect(this);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);
            BuildBackdrop();
            BuildGuest();
            fade = new UiColorRect { name = "Fade", Color = FADE_COLOR };
            fade.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(fade);
            Add(fade);
            if (Loading.TakeBoot())
                fade.style.display = DisplayStyle.None;
            else
                UiKit.FadeOut(fade, FADE_S);
            if (Services.TryGet<IAudio>(out var audio))
                audio.PlayMusic(MUSIC, MUSIC_DB);
        }

        /// <summary>_mark_guest: "login ready", then where PLAY AS GUEST is (its middle), once laid out.</summary>
        void MarkGuest()
        {
            GameMarks.Mark("login ready");
            MarkUiLaidOut("guest", guestBtn);
        }

        /// <summary>game.gd mark_ui(what, c, c.size / 2.0) once `c` is laid out (at once when it is).</summary>
        static void MarkUiLaidOut(string what, VisualElement c)
        {
            var size = c.layout.size;
            if (size.x > 0f && size.y > 0f)
            {
                GameMarks.MarkUi(what, c, size * 0.5f);
                return;
            }
            EventCallback<GeometryChangedEvent> laidOut = null;
            laidOut = e =>
            {
                var s = e.newRect.size;
                if (!(s.x > 0f && s.y > 0f))
                    return;
                c.UnregisterCallback(laidOut);
                GameMarks.MarkUi(what, c, s * 0.5f);
            };
            c.RegisterCallback(laidOut);
        }

        /// <summary>_process: one frame of `delta` seconds: the key art's push-in (the scale is set again only while
        /// it grows), the player ID past the guest step (_update_id), then the screen's tweens (Godot steps a tree's
        /// tweens after its nodes' _process). The first frame logs the markers (_mark_guest), the first one after
        /// PLAY AS GUEST the profile step's (_mark_profile). Allocates nothing.</summary>
        public void Process(double delta)
        {
            if (!started)
            {
                started = true;
                MarkGuest();
            }
            if (markProfile)
            {
                markProfile = false;
                MarkProfile();
            }
            t += delta;
            if (keyart != null)
            {
                // the boot screen's slow push-in on the hero
                float z = (float)(1.0 + PUSH_IN * Clamp01(t / PUSH_IN_S));
                if (z != zoom)
                {
                    zoom = z;
                    keyart.style.scale = new Scale(new Vector2(z, z));
                }
            }
            if (step != "guest")
                UpdateId(delta);
            tweens.Step(delta);
        }

        /// <summary>The key art's scale now (_keyart.scale.x).</summary>
        public float KeyArtZoom => zoom;

        /// <summary>Android back (_notification NOTIFICATION_WM_GO_BACK_REQUEST): "closes the popup, goes from the
        /// profile step back to the guest step and asks before quitting on the guest step."</summary>
        public void GoBack()
        {
            if (modal != null)
                CloseModal();
            else if (step == "profile")
                BackToGuest();
            else if (step == "guest")
                ConfirmQuit();
        }

        void BuildBackdrop()
        {
            var bg = new UiColorRect { Color = new Color(0.06f, 0.05f, 0.08f) };
            bg.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(bg);
            Add(bg);
            var tex = UiKit.Texture("keyart_clean.jpg");
            if (tex != null)
            {
                keyart = UiKit.Cover(tex);
                // pivot_offset = size * (0.36, 0.42): where the push-in grows from
                keyart.style.transformOrigin = new TransformOrigin(Length.Percent(PUSH_PIVOT.x * 100f), Length.Percent(PUSH_PIVOT.y * 100f), 0f);
                Add(keyart);
            }
            var shade = UiKit.GradientRect(new[]
            {
                (0f, new Color(0f, 0f, 0f, 0.55f)), (0.26f, new Color(0f, 0f, 0f, 0f)), (0.5f, new Color(0f, 0f, 0f, 0f)),
                (0.76f, new Color(0f, 0f, 0f, 0.62f)), (1f, new Color(0f, 0f, 0f, 0.92f)),
            });
            UiKit.FullRect(shade);
            Add(shade);
        }

        // ---------------------------------------------------------------- guest login

        void BuildGuest()
        {
            guestUi = new VisualElement { name = "GuestStep", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(guestUi);
            Add(guestUi);
            // the boot screen's logo, at its place and size
            var lg = Loading.MakeBigLogo("Logo", viewport);
            if (lg != null)
                guestUi.Add(lg);
            // "GuestColumn": 780 px wide in the middle, its foot 8 px over the screen's bottom edge, as tall as it
            // needs (anchors 0.5 / 1, offsets -390 / -8 / 390 / -8, grow_vertical BEGIN: it grows upwards)
            var col = new UiBox(true) { name = "GuestColumn", Alignment = UiBox.AlignmentMode.End };
            col.Separation = 8;
            UiKit.Anchor(col, 0.5f, 1f, 0.5f, 1f, -390f, -8f, 390f, -8f);
            col.style.top = StyleKeyword.Auto;
            col.style.marginTop = StyleKeyword.Null;
            col.pickingMode = PickingMode.Ignore;
            guestUi.Add(col);
            guestBtn = MakeGuestButton();
            col.AddChild(guestBtn);
            col.AddChild(UiKit.Spacer(4f));
            bool restore = Services.TryGet<IRestoreLink>(out var link) && link.Enabled();
            var note = UiKit.Shadowed(UiKit.Label(restore ? GUEST_NOTE_BACK : GUEST_NOTE, 18, new Color(1f, 1f, 1f, 0.88f), "semi"),
                new Vector2(0f, 2f), new Color(0f, 0f, 0f, 0.7f));
            note.name = "GuestNote";
            note.style.whiteSpace = WhiteSpace.Normal;              // autowrap_mode WORD_SMART
            note.style.unityTextAlign = TextAnchor.UpperCenter;     // horizontal_alignment CENTER
            col.AddChild(note);
            var consent = new UiBox(false) { name = "Consent", Alignment = UiBox.AlignmentMode.Center };
            consent.Separation = 0;
            consent.pickingMode = PickingMode.Ignore;
            consent.AddChild(Plain("By playing you accept the "));
            consent.AddChild(Link("Terms of Use", "TermsLink", () => OpenDoc("TERMS OF USE", TermsSections())));
            consent.AddChild(Plain(". The "));
            consent.AddChild(Link("Privacy Policy", "PrivacyLink", () => OpenDoc("PRIVACY POLICY", PrivacySections())));
            consent.AddChild(Plain(" says what we keep."));
            col.AddChild(consent);
            // The version, small in the top-left corner on a little dark plate (the only screen that shows it): the one this
            // app is installed with, as it tells its server (BuildInfo.Reported). A release shows its own, a test build its
            // name with the mark at its end ("1.14.1-unity.2", "...-LIVETEST" [sp-release], "...-TESTWORLD").
            var ver = UiKit.Label("v" + BuildInfo.Reported, 14, new Color(1f, 1f, 1f, 0.9f), "semi");
            ver.name = "Version";
            var plate = new StyleBoxFlat
            {
                BgColor = new Color(0.05f, 0.07f, 0.12f, 0.72f),
                ContentMarginLeft = 8f, ContentMarginRight = 8f, ContentMarginTop = 2f, ContentMarginBottom = 2f,
            };
            UiKit.SetLabelStyle(ver, plate);
            ver.style.position = Position.Absolute;   // position = (14, 10), as big as its text
            ver.style.left = 14f;
            ver.style.top = 10f;
            var corner = new VisualElement { name = "VersionCorner", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(corner);
            corner.Add(ver);
            guestUi.Add(corner);
            UiKit.KeepClearOfCutout(corner);
            UiKit.FadeIn(guestUi, GUEST_FADE_S, GUEST_DELAY_S);
        }

        /// <summary>_guest_button: "PLAY AS GUEST: the big yellow slab with the guest glyph before the caption
        /// (centred as one)."</summary>
        UiButton MakeGuestButton()
        {
            const string text = "PLAY AS GUEST";
            const int sizePx = 36;
            var b = UiKit.HeroButton(text, sizePx, new Vector2(480f, 84f));
            b.name = "GuestButton";
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_SHRINK_CENTER);
            b.Pressed += OpenProfile;
            var glyph = UiKit.Icon("v_guest", 46f, UiKit.INK);
            var cap = (Label)UiKit.Child(b, "Caption");
            float x0 = GuestGlyphX(UiKit.StringWidth("heavy", text, sizePx));
            UiKit.Anchor(glyph, 0f, 0f, 0f, 0f, x0, 19f, x0 + 46f, 19f + 46f);   // position (x0, 19), size 46
            b.Add(glyph);
            cap.style.unityTextAlign = TextAnchor.MiddleLeft;   // horizontal_alignment LEFT
            cap.style.left = x0 + 60f;                          // offset_left = x0 + 60
            return b;
        }

        /// <summary>Where the guest glyph starts in PLAY AS GUEST for a caption `textW` px wide: the glyph (46 px),
        /// 14 px and the caption centred as one in the slab left of its chevrons (480 - 84 * 0.25 px), roundf.</summary>
        public static float GuestGlyphX(float textW)
        {
            double avail = 480.0 - 84.0 * 0.25;
            return (float)Math.Round((avail - (46.0 + 14.0 + textW)) * 0.5, MidpointRounding.AwayFromZero);
        }

        /// <summary>_plain: the consent line's own words: 18 px semi, light, a dark shadow, a touch target tall.</summary>
        static Label Plain(string text)
        {
            var l = UiKit.Shadowed(UiKit.Label(text, 18, new Color(1f, 1f, 1f, 0.8f), "semi"), new Vector2(0f, 2f), new Color(0f, 0f, 0f, 0.7f));
            l.style.unityTextAlign = TextAnchor.MiddleLeft;    // vertical_alignment CENTER
            l.style.whiteSpace = WhiteSpace.Pre;               // one line, its last space kept before the link (NoWrap drops it)
            UiLayout.SetCustomMinimumSize(l, new Vector2(0f, UiKit.TOUCH_MIN));
            return l;
        }

        static readonly PolyCanvas linkCanvas = new PolyCanvas();

        /// <summary>_link: "A link in the consent line: accent text with an underline, a full touch target tall." A tap
        /// plays "ui_click" and opens `open`.</summary>
        static UiButton Link(string text, string nodeName, Action open)
        {
            var b = new UiButton { name = nodeName };
            b.text = text;
            b.focusable = false;   // focus_mode = FOCUS_NONE
            b.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(18);
            foreach (var st in new[] { "font_color", "font_hover_color", "font_focus_color" })
                b.AddThemeColorOverride(st, UiKit.ACCENT);
            foreach (var st in new[] { "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(st, new Color(1f, 0.9f, 0.6f));
            b.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.6f));
            b.AddThemeConstantOverride("outline_size", 3);
            foreach (var st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            float w = UiKit.StringWidth("bold", text, 18);
            float height = UiKit.Ascent("bold", 18) + UiKit.Descent("bold", 18);
            float descent = UiKit.Descent("bold", 18);
            b.Draw += mgc =>
            {
                var size = b.Size;
                DrawUnderline(linkCanvas, size, w, height, descent);
                linkCanvas.Paint(mgc);
            };
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                open();
            };
            return b;
        }

        /// <summary>The link's draw: a 1.5 px line in the accent (85 %) under the text, `w` wide and centred, 3 px under
        /// the baseline of a line `height` tall (its `descent` under the baseline) centred in a button of `size`.</summary>
        public static void DrawUnderline(PolyCanvas ci, Vector2 size, float w, float height, float descent)
        {
            float y = (size.y + height) * 0.5f - descent + 3f;
            float x = (size.x - w) * 0.5f;
            ci.DrawLine(new Vector2(x, y), new Vector2(x + w, y), UiColor.WithAlpha(UiKit.ACCENT, 0.85f), 1.5f);
        }

        // ---------------------------------------------------------------- the popups

        /// <summary>_open_doc: "Terms of Use / Privacy Policy: the lobby's popup look (light header strip with the X,
        /// the dark body), the text scrolling in the body, OK under it."</summary>
        public void OpenDoc(string title, List<(string title, string text)> sections)
        {
            CloseModal();
            modal = new VisualElement { name = "Modal" };
            UiLayout.SetMouseFilter(modal, UiLayout.MOUSE_FILTER_STOP);
            UiKit.FullRect(modal);
            Add(modal);
            fade.BringToFront();     // move_child(_fade, -1)
            var shade = new UiColorRect { Color = new Color(0f, 0f, 0f, 0.74f) };
            shade.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(shade);
            modal.Add(shade);
            var vs = viewport;
            float w = Mathf.Min(1000f, vs.x - 64f);
            float h = Mathf.Min(660f, vs.y - 40f);
            var frame = new UiBox(true);
            frame.Separation = 0;
            UiKit.Anchor(frame, 0.5f, 0.5f, 0.5f, 0.5f, -w * 0.5f, -h * 0.5f, w * 0.5f, h * 0.5f);
            modal.Add(frame);
            var head = UiKit.PopupHeader(title, 26, 54f);
            ((UiButton)UiKit.Child(head, "Close")).Pressed += CloseModal;
            frame.AddChild(head);
            var body = UiKit.PopupBody();
            UiLayout.SetSizeFlagsVertical(body, UiLayout.SIZE_EXPAND_FILL);
            frame.AddChild(body);
            var v = new UiBox(true);
            v.Separation = 12;
            body.AddChild(v);
            var scroll = new UiScroll { name = "DocScroll" };   // horizontal_scroll_mode DISABLED (the port's only mode)
            UiLayout.SetSizeFlagsVertical(scroll, UiLayout.SIZE_EXPAND_FILL);
            UiKit.StyleScroll(scroll);
            v.AddChild(scroll);
            var text = new UiBox(true);
            UiLayout.SetSizeFlagsHorizontal(text, UiLayout.SIZE_EXPAND_FILL);
            text.Separation = 6;
            scroll.Add(text);
            AddDocSections(text, sections);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(200f, 56f));
            ok.name = "ModalOk";
            ok.Pressed += CloseModal;
            row.AddChild(ok);
            v.AddChild(row);
            UiKit.FadeIn(modal, DOC_FADE_S);
        }

        /// <summary>A document's [title, text] sections in its column `text` (_open_doc's loop, and the settings'
        /// open_doc's): a titled one under a 4 px spacer and its section header (19), each text wrapped in semi 18 (a
        /// titled one's white at 0.9, an untitled one's dim). Each line of a text is a paragraph of its own (not in Godot,
        /// whose sections are one each: LegalTexts).</summary>
        internal static void AddDocSections(UiBox text, List<(string title, string text)> sections)
        {
            foreach (var s in sections)
            {
                if (s.title != "")
                {
                    text.AddChild(UiKit.Spacer(4f));
                    text.AddChild(UiKit.Section(s.title, 19));
                }
                foreach (string paragraph in s.text.Split('\n'))
                {
                    var l = UiKit.Label(paragraph, 18, s.title != "" ? new Color(1f, 1f, 1f, 0.9f) : UiKit.TEXT_DIM, "semi");
                    l.style.whiteSpace = WhiteSpace.Normal;     // autowrap_mode WORD_SMART
                    UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
                    text.AddChild(l);
                }
            }
        }

        /// <summary>_close_modal: the open popup goes.</summary>
        public void CloseModal()
        {
            if (modal == null)
                return;
            modal.RemoveFromHierarchy();
            modal = null;
        }

        /// <summary>_confirm_quit: "QUIT THE GAME?" in the normal popup frame, as in the lobby
        /// (LobbyDialogs.QuitPopup). Back, its X or CANCEL closes it; QUIT quits the game (QuitGame).</summary>
        public void ConfirmQuit()
        {
            CloseModal();
            modal = LobbyDialogs.QuitPopup(this, CloseModal, () => QuitGame?.Invoke(), QUIT_TEXT);
            fade.BringToFront();     // move_child(_fade, -1)
        }

        static double Clamp01(double v) => v < 0.0 ? 0.0 : v > 1.0 ? 1.0 : v;
    }
}
